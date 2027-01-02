using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Sunucuya giriş yapılmışsa bağlantı durumunu bildirir: bilgisayar adı, rastgele kimliği, Tailscale adresi ve kapısı, uzaktan bağlantı hazır mı, kaç cihaz bağlı. Başka hiçbir şey gönderilmez.
/// Giriş yoksa istek çıkmaz. Cihaz adresleri yalnız saymak için bellekte, bir dakika durur.</summary>
public static class BaglantiDurumu
{
    const int Pencere = 60_000, Aralik = 300_000, EnFazlaCihaz = 100;
    static readonly ConcurrentDictionary<IPAddress, long> gorulen = new();
    static (string Oturum, string? Adres, int Cihaz, long Zaman)? son; static string? susan;

    /// <summary>Eşleşmiş cihazdan istek geldi. Bu bilgisayarın kendisi (kendi ağ adresiyle açılsa da) sayılmaz.</summary>
    public static void Goruldu(HttpContext c) => Goruldu(c.Ip(), c.Connection.LocalIpAddress);
    internal static void Goruldu(IPAddress? ip, IPAddress? burasi)
    {
        if (ip is null || IPAddress.IsLoopback(ip) || ip.Equals(burasi is { IsIPv4MappedToIPv6: true } ? burasi.MapToIPv4() : burasi)) return;
        gorulen[ip] = Environment.TickCount64;
    }

    internal static int CihazSay()
    {
        var sinir = Environment.TickCount64 - Pencere; foreach (var x in gorulen) if (x.Value < sinir) gorulen.TryRemove(x);
        return Math.Min(gorulen.Count, EnFazlaCihaz);
    }

    /// <summary>Durum değiştiyse ya da 5 dakika geçtiyse yollar. Olmazsa değişiklikte ya da 5 dakika sonra yeniden dener; ucu bilmeyen eski sunucuya (404) bu oturumda bir daha sormaz.</summary>
    internal static async Task<bool> AdimAsync()
    {
        var cihaz = CihazSay();
        if (SunucuBaglantisi.Oturum() is not { } o) { son = null; return false; }
        if (o == susan) return false;
        await SunucuBaglantisi.TaniAsync(); if (SunucuBaglantisi.AcikHesap is not { } hesap) return false;
        var adres = UzakCihaz.TailscaleAdresleri().FirstOrDefault(); var simdi = Environment.TickCount64;
        if (son is { } s && s.Oturum == o && s.Adres == adres && s.Cihaz == cihaz && simdi - s.Zaman < Aralik) return false;
        son = (o, adres, cihaz, simdi);
        if (await SunucuBaglantisi.BildirAsync("/api/baglanti", new JsonObject { ["bilgisayar"] = Environment.MachineName, ["hazir"] = adres is not null, ["cihaz"] = cihaz, ["kimlik"] = UzakCihaz.Kimlik(hesap), ["adres"] = adres, ["kapi"] = Uclar.Port }) == 404) susan = o;
        return true;
    }
    public static void Isci() { while (!Dur.Bekle(15)) try { AdimAsync().GetAwaiter().GetResult(); } catch (Exception) { } }   // sessiz: sunucu olmadan da program çalışır

    /// <summary>Testler için.</summary>
    internal static void Sifirla() { gorulen.Clear(); son = null; susan = null; }
}
