using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alachem.TabletDeck;

/// <summary>İsteğe bağlı TabletDeck sunucusu: yalnız sistem yedekleri için (güncelleme GitHub'dan gelir). Program buna bağlı çalışmaz; sunucu kapalıyken hiçbir şey değişmez.
/// Ayar: Veriler\sunucu.json. Oturum: Veriler\sunucu-oturum.dpapi, bu Windows hesabına bağlı şifreli; parola hiçbir yere yazılmaz.</summary>
public static partial class SunucuBaglantisi
{
    public const string Yerel = "http://localhost:49754", Kural = "Adres https://ad.ağ.ts.net:49754 biçiminde olmalı. Sunucu bu bilgisayardaysa: " + Yerel;
    const string AyarDosyasi = "sunucu.json", OturumDosyasi = "sunucu-oturum.dpapi", Cerez = "tabletdeck_sunucu";
    static readonly byte[] Baglam = "TabletDeck sunucu oturumu"u8.ToArray();
    static readonly object Kilit = new();

    [GeneratedRegex(@"^https://(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.){2}ts\.net(?::([1-9][0-9]{0,4}))?\z")] private static partial Regex Uzak();
    [GeneratedRegex(@"^http://localhost:[0-9]{1,5}\z")] private static partial Regex Deneme();

    /// <summary>Yönlendirme izlenmez, çerez kavanozu yoktur: oturum yalnız kayıtlı adrese gider.</summary>
    static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(8) }) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Adresin tek yazılışı; kurala uymuyorsa null. Başka kapıdaki localhost yalnız denemede (TABLETDECK_GELISTIRME=1).</summary>
    public static string? AdresCoz(string? yazi)
    {
        var s = (yazi ?? "").Trim().TrimEnd('/').ToLowerInvariant(); if (s.Length > 0 && !s.Contains("://")) s = "https://" + s;
        if (s == Yerel || Environment.GetEnvironmentVariable("TABLETDECK_GELISTIRME") == "1" && Deneme().IsMatch(s)) return s;
        return Uzak().Match(s) is { Success: true } m && (!m.Groups[1].Success || int.Parse(m.Groups[1].Value) < 65536) ? s : null;
    }

    // ---- Ayar ve oturum
    public static JsonObject Ayar() { lock (Kilit) return Veri.OkuNesne(AyarDosyasi); }
    public static void AyarYaz(Action<JsonObject> degistir) { lock (Kilit) { var a = Veri.OkuNesne(AyarDosyasi); degistir(a); Veri.Yaz(AyarDosyasi, a, true, kalici: true); } }
    /// <summary>Kendi sunucumuz, adres kutusunda dolu gelir: bağlı Tailscale ağındaki "tabletdeck" servisi. Ağın adı koda yazılmaz, Tailscale kartından okunur; başka kartın söylediği ada güvenilmez.</summary>
    public static string? Sunucumuz() => Sunucumuz(System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(k => k.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up).Select(k => (k.Description, k.GetIPProperties().DnsSuffix)));
    internal static string? Sunucumuz(IEnumerable<(string Kart, string Ek)> kartlar) => kartlar.FirstOrDefault(k => k.Kart.StartsWith("Tailscale", StringComparison.OrdinalIgnoreCase) && k.Ek.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase)).Ek is { } e ? AdresCoz("https://tabletdeck." + e) : null;
    public static string? Adres => AdresCoz(J.S(Ayar()["adres"]));

    internal static string? Oturum()
    {
        try
        {
            var p = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Veri.Yol(OturumDosyasi)), Baglam, DataProtectionScope.CurrentUser)).Split('\n');
            return p.Length == 2 && p[0] == Adres ? p[1] : null;   // başka adresin oturumu kullanılmaz
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { return null; }
    }
    public static bool OturumVar => Oturum() is not null;
    static void OturumSil() { try { File.Delete(Veri.Yol(OturumDosyasi)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    // ---- Üst çubuktaki ışık
    static volatile bool bagli; static long sorulacak;
    /// <summary>Durum penceresindeki "Yeniden dene": 30 saniyeyi beklemeden yoklatır.</summary>
    public static void Sor() => Interlocked.Exchange(ref sorulacak, 0);
    /// <summary>Giriş yapılmış sunucu yanıt veriyor mu? Beklemeden son bilineni döndürür; en çok 30 saniyede bir arka planda yoklar. Bağlanılmadıysa istek çıkmaz.</summary>
    public static bool Isik()
    {
        var simdi = Environment.TickCount64; var s = Interlocked.Read(ref sorulacak);
        if (simdi >= s && Interlocked.CompareExchange(ref sorulacak, simdi + 30_000, s) == s)
            _ = Task.Run(async () =>
            {
                try
                {
                    if (Adres is not { } a || !OturumVar) { bagli = false; return; }
                    var (y, v) = await YollaAsync(Istek(HttpMethod.Get, a, "/api/saglik")); using (y) bagli = y.IsSuccessStatusCode && J.S(v["app"]) == "tabletdeck";
                }
                catch (Exception) { bagli = false; }
            });
        return bagli;
    }

    // ---- İstekler
    static HttpRequestMessage Istek(HttpMethod m, string adres, string yol, JsonObject? govde = null, string? oturum = null)
    {
        var r = new HttpRequestMessage(m, adres + yol); r.Headers.Add("X-TabletDeck", "1");
        r.Headers.TryAddWithoutValidation("User-Agent", "TabletDeck (Windows; " + new string([.. Environment.MachineName.Where(char.IsAsciiLetterOrDigit)]) + ")");   // açık oturumlar listesinde cihazın adı
        if (oturum is not null) r.Headers.Add("Cookie", CerezAdi(adres) + "=" + oturum);
        if (govde is not null) r.Content = new StringContent(govde.ToJsonString(J.Yaz), Encoding.UTF8, "application/json");
        return r;
    }
    static string CerezAdi(string adres) => adres.StartsWith("https", StringComparison.Ordinal) ? "__Host-" + Cerez : Cerez;

    static async Task<(HttpResponseMessage Yanit, JsonObject Veri)> YollaAsync(HttpRequestMessage istek)
    {
        using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            var y = await Http.SendAsync(istek, HttpCompletionOption.ResponseHeadersRead, sure.Token);
            // Önceki sunucu sürümünde bu uçlar yoktur
            if (y.StatusCode == HttpStatusCode.NotFound && istek.RequestUri!.AbsolutePath is var u && (u.StartsWith("/api/sifre/", StringComparison.Ordinal) || u.StartsWith("/api/hesap/", StringComparison.Ordinal))) { y.Dispose(); throw new DeckHatasi("Sunucunun güncellenmesi gerekiyor."); }
            var metin = await y.Content.ReadAsStringAsync(sure.Token); JsonObject? v = null; try { v = JsonNode.Parse(metin) as JsonObject; } catch (JsonException) { }
            return v is null ? throw new DeckHatasi($"Bu adresteki TabletDeck sunucusu yanıt vermiyor ({(int)y.StatusCode}).") : (y, v);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { throw new DeckHatasi("Sunucuya ulaşılamadı. TabletDeck bundan etkilenmez."); }
    }

    /// <summary>Oturumlu istek. Oturum bittiyse silinir ve yeniden giriş istenir.</summary>
    public static async Task<JsonObject> CagirAsync(HttpMethod m, string yol, JsonObject? govde = null)
    {
        var adres = Adres; var o = Oturum(); if (adres is null || o is null) throw new DeckHatasi("Önce sunucuya giriş yap.");
        var (y, v) = await YollaAsync(Istek(m, adres, yol, govde, o));
        using (y)
        {
            // Parolası yeniden sorulan işlemde deneme sınırı da 401 döner; oturum bitmemiştir
            if (y.StatusCode == HttpStatusCode.Unauthorized && J.S(v["error"]) is { } s && s.StartsWith("Çok sayıda", StringComparison.Ordinal)) throw new DeckHatasi(s);
            if (y.StatusCode == HttpStatusCode.Unauthorized) { OturumSil(); throw new DeckHatasi("Sunucudaki oturumun bitti. Yeniden giriş yap."); }
            return y.IsSuccessStatusCode ? v : throw new DeckHatasi(J.S(v["error"]) ?? $"Sunucu işlemi yapmadı ({(int)y.StatusCode}).");
        }
    }

    /// <summary>Oturumlu, yanıtı okunmayan bildirim. Döner: HTTP kodu, giriş yoksa 0. Ulaşılamazsa hata atar; kullanıcıya gösterilmez.</summary>
    internal static async Task<int> BildirAsync(string yol, JsonObject govde)
    {
        var adres = Adres; var o = Oturum(); if (adres is null || o is null) return 0;
        using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(45)); using var istek = Istek(HttpMethod.Post, adres, yol, govde, o);
        using var y = await Http.SendAsync(istek, HttpCompletionOption.ResponseHeadersRead, sure.Token);
        if (y.StatusCode == HttpStatusCode.Unauthorized && Oturum() == o) OturumSil();   // bu sırada yeniden giriş yapıldıysa yenisine dokunulmaz
        return (int)y.StatusCode;
    }

    /// <summary>Girer ve null döner; iki adımlı giriş kodu gerekiyorsa girmez, sunucunun iletisini döndürür.</summary>
    public static async Task<string?> GirisAsync(string? adresYazisi, string? kullanici, string? parola, string? yerelHesap, string? kod = null)
    {
        var adres = AdresCoz(adresYazisi) ?? throw new DeckHatasi(Kural);
        if (string.IsNullOrWhiteSpace(kullanici) || string.IsNullOrEmpty(parola)) throw new DeckHatasi("Kullanıcı adı ve parola gerekli.");
        var (y, v) = await YollaAsync(Istek(HttpMethod.Post, adres, "/api/hesap/giris", new JsonObject { ["username"] = kullanici.Trim(), ["password"] = parola, ["remember"] = true, ["code"] = string.IsNullOrWhiteSpace(kod) ? null : kod.Trim() }));
        using (y)
        {
            if (!y.IsSuccessStatusCode && v["kod"] is JsonValue k && k.TryGetValue<bool>(out var iste) && iste) return J.S(v["error"]) ?? "Doğrulama kodunu yaz.";
            if (!y.IsSuccessStatusCode) throw new DeckHatasi(J.S(v["error"]) ?? $"Giriş yapılamadı ({(int)y.StatusCode}).");
            var on = CerezAdi(adres) + "=";
            var o = y.Headers.TryGetValues("Set-Cookie", out var l) ? l.FirstOrDefault(x => x.StartsWith(on, StringComparison.Ordinal))?[on.Length..].Split(';')[0] : null;
            if (string.IsNullOrEmpty(o)) throw new DeckHatasi("Sunucu oturum vermedi.");
            await CikisAsync();
            // Başka sunucuya ya da hesaba geçince eski yedek durumu taşınmaz
            AyarYaz(a => { if (J.S(a["adres"]) != adres || J.S(a["kullanici"]) != kullanici.Trim()) a.Clear(); a["adres"] = adres; a["kullanici"] = kullanici.Trim(); a["yerelHesap"] = yerelHesap; a.Remove("sonHata"); });
            bagli = true;
            File.WriteAllBytes(Veri.Yol(OturumDosyasi), ProtectedData.Protect(Encoding.UTF8.GetBytes(adres + "\n" + o), Baglam, DataProtectionScope.CurrentUser));
        }
        return null;
    }

    // ---- Şifremi unuttum: oturumsuz; kod ve şifre yazılmaz, saklanmaz
    public static Task SifreUnuttumAsync(string? adres, string? kullanici) => SifreAsync(adres, kullanici, "unuttum", []);
    public static Task SifreYenileAsync(string? adres, string? kullanici, string? kod, string? sifre)
    {
        if (string.IsNullOrWhiteSpace(kod) || string.IsNullOrEmpty(sifre)) throw new DeckHatasi("Kod ve yeni şifre gerekli.");
        return SifreAsync(adres, kullanici, "yenile", new JsonObject { ["code"] = kod.Trim(), ["password"] = sifre });
    }
    static async Task SifreAsync(string? adresYazisi, string? kullanici, string uc, JsonObject govde)
    {
        var adres = AdresCoz(adresYazisi) ?? throw new DeckHatasi(Kural);
        if (string.IsNullOrWhiteSpace(kullanici)) throw new DeckHatasi("Kullanıcı adı gerekli.");
        govde["username"] = kullanici.Trim(); var (y, v) = await YollaAsync(Istek(HttpMethod.Post, adres, "/api/sifre/" + uc, govde));
        using (y) if (!y.IsSuccessStatusCode) throw new DeckHatasi(J.S(v["error"]) ?? $"Sunucu işlemi yapmadı ({(int)y.StatusCode}).");
    }

    /// <summary>Sunucudaki hesabı ve bütün verisini siler; bu bilgisayardaki ayarlar kalır.</summary>
    public static async Task HesapSilAsync(string? parola)
    {
        if (string.IsNullOrEmpty(parola)) throw new DeckHatasi("Parolanı yaz.");
        await CagirAsync(HttpMethod.Post, "/api/hesap/kapat", new JsonObject { ["password"] = parola });
        OturumSil(); bagli = false; AyarYaz(a => { var adres = J.S(a["adres"]); a.Clear(); a["adres"] = adres; });
    }

    /// <summary>Oturumu sunucuda da kapatmayı dener; sunucu kapalıysa buradaki yine silinir.</summary>
    public static async Task CikisAsync()
    {
        var adres = Adres; var o = Oturum(); OturumSil(); bagli = false; if (adres is null || o is null) return;
        try { (await YollaAsync(Istek(HttpMethod.Post, adres, "/api/hesap/cikis", [], o))).Yanit.Dispose(); } catch (DeckHatasi) { }
    }
}
