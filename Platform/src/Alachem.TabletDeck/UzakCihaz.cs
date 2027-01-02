using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Tablet ve telefonun bu bilgisayara bağlanması. Cihaz, sunucunun sayfasında aynı TabletDeck hesabıyla girip tek kullanımlık bilet alır; bilet burada sunucuya doğrulatılır,
/// sonra bu bilgisayarın ekranında onay istenir (iki ekranda aynı kod). Onaylanan cihaz kendi rastgele anahtarını alır, burada yalnız özeti durur (Veriler\uzak-cihazlar.json).
/// Ağdan istek yalnız Tailscale kartının adresine, aynı hesapla giriş açıkken kabul edilir; pairing.key ağdan geçmez (Uclar.Koru). Kararların nedeni: denetim/tabletdeck-hesapla-baglanti.md.</summary>
public static class UzakCihaz
{
    public const int EnFazlaCihaz = 20, EnFazlaBekleyen = 3, OnaySuresi = 120_000, BostaGun = 90;
    sealed class Istek { public required string Id, Ozet, Kod, Ad, Hesap; public required IPAddress Ip; public long Bitis; public bool? Karar; }
    static readonly Lock Kilit = new();
    static readonly List<Istek> bekleyen = []; static readonly Dictionary<IPAddress, int> deneme = []; static long dakika;
    static JsonObject? veri; static string? veriYolu;
    static string Dosya => Veri.KokYol("uzak-cihazlar.json");

    // ---- Tailscale
    static (string[] Adres, long Zaman)? kart;
    /// <summary>Testler değiştirir.</summary>
    internal static Func<string[]> TailscaleBul = () => [.. NetworkInterface.GetAllNetworkInterfaces().Where(k => k.OperationalStatus == OperationalStatus.Up && k.Description.StartsWith("Tailscale", StringComparison.OrdinalIgnoreCase)).SelectMany(k => k.GetIPProperties().UnicastAddresses).Select(a => a.Address.ToString()).Where(Uclar.TailscaleMi)];
    public static bool TailscaleKurulu => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe"));
    /// <summary>Bu bilgisayarın Tailscale adresleri; 5 saniye hatırlanır.</summary>
    public static string[] TailscaleAdresleri()
    {
        lock (Kilit) { if (kart is { } k && Environment.TickCount64 - k.Zaman < 5000) return k.Adres; var a = TailscaleBul(); kart = (a, Environment.TickCount64); return a; }
    }
    /// <summary>İstek gerçekten Tailscale'den, bu bilgisayarın Tailscale adresine mi geldi? Host da o adres olmalı: başka sitenin adı bu adrese çevrilemez (DNS rebinding).</summary>
    public static bool AgTamam(IPAddress uzak, IPAddress? burasi, HostString host)
    {
        var b = (burasi is { IsIPv4MappedToIPv6: true } ? burasi.MapToIPv4() : burasi)?.ToString() ?? "";
        return Uclar.TailscaleMi(uzak.ToString()) && Uclar.TailscaleMi(b) && host.Host == b && (host.Port ?? 80) == Uclar.Port && TailscaleAdresleri().Contains(b);
    }

    // ---- Kayıt
    static JsonObject Oku() { if (veri is null || veriYolu != Dosya) { veriYolu = Dosya; veri = Veri.OkuSaglam(Dosya) ?? []; } return veri; }
    static IEnumerable<JsonObject> Cihazlar() => (Oku()["cihazlar"] as JsonArray ?? []).OfType<JsonObject>();
    static void Yaz() => Veri.YazSaglam(Dosya, Oku());
    static void Sil(Func<JsonObject, bool> hangi) { var l = Cihazlar().Where(hangi).ToList(); if (l.Count == 0) return; foreach (var x in l) ((JsonArray)Oku()["cihazlar"]!).Remove(x); Yaz(); }
    static string Ozet(string s) => J.Sha(s, 64);
    static string Rastgele() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Bu bilgisayarın bu hesaptaki rastgele kimliği. Gizli değildir; hesaplar arasında eşleştirilemesin diye her hesapta başkadır.</summary>
    public static string Kimlik(string hesap)
    {
        lock (Kilit) { var v = Oku(); if (J.S(v["bilgisayar"]) is not { Length: 32 } b) { v["bilgisayar"] = b = RandomNumberGenerator.GetHexString(32, true); Yaz(); } return J.Sha(b + "\n" + hesap, 32); }
    }

    /// <summary>Ağdan gelen anahtar, açık hesabın bağlı cihazı mı? 90 gün kullanılmayan cihaz silinir.</summary>
    public static bool Taninan(string anahtar)
    {
        if (anahtar.Length != 43 || SunucuBaglantisi.AcikHesap is not { } hesap) return false;
        lock (Kilit)
        {
            var simdi = J.Simdi(); var oz = Ozet(anahtar);
            if (Cihazlar().FirstOrDefault(x => J.S(x["ozet"]) == oz && J.S(x["hesap"]) == hesap) is not { } c) return false;
            var son = J.Sayi(c["son"]) ?? 0;
            if (simdi - son > BostaGun * 86400) { Sil(x => ReferenceEquals(x, c)); return false; }
            if (simdi - son > 600) { c["son"] = simdi; Yaz(); }
            return true;
        }
    }
    public static void HesabiSil(string hesap) { lock (Kilit) { bekleyen.Clear(); Sil(x => J.S(x["hesap"]) == hesap); } }

    // ---- Uzak cihazın uçları
    static IEnumerable<Istek> Acik(string? hesap) { var simdi = Environment.TickCount64; bekleyen.RemoveAll(x => x.Bitis <= simdi); return bekleyen.Where(x => x.Hesap == hesap); }

    /// <summary>Bilet doğruysa onay bekleyen istek açar. Döner: cihazın kendi isteğini sorduğu gizli ve iki ekranda görünen kod.</summary>
    public static async Task<JsonObject> BaslatAsync(IPAddress ip, string? bilet)
    {
        var hesap = SunucuBaglantisi.AcikHesap ?? throw new DeckHatasi("Uzaktan bağlanmak için bilgisayarda TabletDeck hesabına giriş yapılmalı.");
        lock (Kilit)
        {
            var d = Environment.TickCount64 / 60_000; if (d != dakika) { dakika = d; deneme.Clear(); }
            if ((deneme[ip] = deneme.GetValueOrDefault(ip) + 1) > 6 || deneme.Values.Sum() > 20) throw new DeckHatasi("Çok sık denendi. Bir dakika sonra yeniden dene.");
            if (Acik(hesap).Count(x => x.Karar is null) >= EnFazlaBekleyen) throw new DeckHatasi("Bilgisayarda onay bekleyen cihazlar var. Önce onlara yanıt ver.");
        }
        if (bilet is not { Length: 43 }) throw new DeckHatasi("Bağlantı bileti geçersiz ya da süresi doldu. Telefonundan yeniden dene.");
        var y = await SunucuBaglantisi.CagirAsync(HttpMethod.Post, "/api/bilet/dogrula", new JsonObject { ["bilet"] = bilet, ["pc"] = Kimlik(hesap) });
        var gizli = Rastgele(); var ad = new string([.. (J.S(y["cihaz"]) ?? "").Where(x => !char.IsControl(x))]).Trim();
        var i = new Istek { Id = RandomNumberGenerator.GetHexString(16, true), Ozet = Ozet(gizli), Kod = RandomNumberGenerator.GetInt32(1_000_000).ToString("000000"), Ad = ad.Length == 0 ? "Cihaz" : J.Kisalt(ad, 60), Hesap = hesap, Ip = ip, Bitis = Environment.TickCount64 + OnaySuresi };
        lock (Kilit) { bekleyen.RemoveAll(x => x.Ip.Equals(ip)); bekleyen.Add(i); }
        if (Environment.GetEnvironmentVariable("TABLETDECK_NO_BROWSER") is not { Length: > 0 }) Masaustu.PanelAc(Uclar.PanelAdresi);
        return new JsonObject { ["istek"] = gizli, ["kod"] = i.Kod };
    }

    /// <summary>Cihaz sonucu sorar. Onaylandıysa anahtar bir kez verilir.</summary>
    public static JsonObject Sonuc(IPAddress ip, string? gizli)
    {
        lock (Kilit)
        {
            var oz = Ozet(gizli ?? ""); var i = Acik(SunucuBaglantisi.AcikHesap).FirstOrDefault(x => x.Ozet == oz && x.Ip.Equals(ip));
            if (i is null) return new JsonObject { ["durum"] = "bitti" };
            if (i.Karar is null) return new JsonObject { ["durum"] = "bekliyor" };
            bekleyen.Remove(i); if (i.Karar == false) return new JsonObject { ["durum"] = "red" };
            var anahtar = Rastgele(); var simdi = J.Simdi(); var v = Oku(); if (v["cihazlar"] is not JsonArray l) v["cihazlar"] = l = [];
            l.Add(new JsonObject { ["id"] = i.Id, ["hesap"] = i.Hesap, ["ad"] = i.Ad, ["ozet"] = Ozet(anahtar), ["eklendi"] = simdi, ["son"] = simdi });
            foreach (var x in Cihazlar().Where(x => J.S(x["hesap"]) == i.Hesap).OrderByDescending(x => J.Sayi(x["son"]) ?? 0).Skip(EnFazlaCihaz).ToList()) l.Remove(x);
            Yaz(); return new JsonObject { ["durum"] = "tamam", ["anahtar"] = anahtar };
        }
    }

    // ---- Bu bilgisayarın ekranı
    public static JsonArray Bekleyenler() { lock (Kilit) return J.DiziYap(Acik(SunucuBaglantisi.AcikHesap).Where(x => x.Karar is null).Select(x => (JsonNode?)new JsonObject { ["id"] = x.Id, ["ad"] = x.Ad, ["kod"] = x.Kod, ["ip"] = x.Ip.ToString() })); }
    public static void Karar(string? id, bool kabul)
    {
        lock (Kilit) (Acik(SunucuBaglantisi.AcikHesap).FirstOrDefault(x => x.Id == id && x.Karar is null) ?? throw new DeckHatasi("Bu isteğin süresi doldu. Telefonundan yeniden dene.")).Karar = kabul;
    }
    public static void Kaldir(string? id) { var h = SunucuBaglantisi.AcikHesap; lock (Kilit) Sil(x => J.S(x["id"]) == id && J.S(x["hesap"]) == h); }

    public static JsonObject Anlik()
    {
        var hesap = SunucuBaglantisi.AcikHesap; var hazir = TailscaleAdresleri().Length > 0;
        // Telefon sunucuyu dış adresinden açar; sunucu bu bilgisayardaysa da
        var sunucu = SunucuBaglantisi.Adres is { } a && a.StartsWith("https", StringComparison.Ordinal) ? a : SunucuBaglantisi.SunucuBul();
        var sayfa = hesap is null || sunucu is null ? null : sunucu + "/#pc=" + Kimlik(hesap);
        lock (Kilit)
            return new JsonObject
            {
                ["giris"] = hesap is not null, ["oturum"] = SunucuBaglantisi.OturumVar, ["tailscale"] = hazir ? "hazir" : TailscaleKurulu ? "kapali" : "yok", ["sayfa"] = sayfa is null ? null : sunucu, ["qr"] = sayfa is null || !hazir ? null : Qr.Svg(sayfa), ["bekleyen"] = Bekleyenler(),
                ["cihazlar"] = J.DiziYap(hesap is null ? [] : Cihazlar().Where(x => J.S(x["hesap"]) == hesap).Select(x => (JsonNode?)new JsonObject { ["id"] = J.S(x["id"]), ["ad"] = J.S(x["ad"]), ["eklendi"] = J.Sayi(x["eklendi"]), ["son"] = J.Sayi(x["son"]) })),
            };
    }

    /// <summary>Testler için.</summary>
    internal static void Sifirla() { lock (Kilit) { bekleyen.Clear(); deneme.Clear(); veri = null; kart = null; } }
}
