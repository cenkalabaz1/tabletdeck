using System.Diagnostics;
using System.Formats.Tar;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Alachem.TabletDeck.Imza;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Alachem.TabletDeck.Testler;

/// <summary>TabletDeck sunucusunun (giriş, yedek uçları) ve GitHub yayınının (/yayin) yerine geçer. Kapıyı işletim sistemi seçer.</summary>
sealed class SahteSunucu : IAsyncDisposable
{
    readonly WebApplication _a; public string Adres = ""; public readonly List<string> Istekler = []; public readonly List<JsonObject> Yedekler = []; public JsonObject? Pc; public byte[] Paket = []; public int YayinKodu = 404; public readonly List<string> YayinBasliklari = []; public bool OturumBitti, Bozuk; public readonly List<JsonObject> Baglantilar = []; public int BaglantiKodu = 200; public readonly List<JsonObject> Sifreler = []; public bool EskiSunucu;
    public SahteSunucu()
    {
        var b = WebApplication.CreateSlimBuilder(); b.WebHost.UseUrls("http://127.0.0.1:0"); _a = b.Build();
        _a.Use(async (c, next) =>
        {
            lock (Istekler) Istekler.Add(c.Request.Method + " " + c.Request.Path);
            if (c.Request.Path.StartsWithSegments("/yayin")) { lock (Istekler) YayinBasliklari.AddRange(c.Request.Headers.Select(h => h.Key)); await next(); return; }
            if (c.Request.Headers["X-TabletDeck"] != "1") { c.Response.StatusCode = 403; return; }
            if ((c.Request.Path.StartsWithSegments("/api/yedek") || c.Request.Path.StartsWithSegments("/api/baglanti")) && (OturumBitti || c.Request.Cookies["tabletdeck_sunucu"] != "oturum-1")) { c.Response.StatusCode = 401; await c.Response.WriteAsJsonAsync(new { error = "Giriş yapın." }); return; }
            await next();
        });
        _a.MapPost("/api/hesap/giris", async (HttpContext c) =>
        {
            var g = (JsonObject)(await JsonNode.ParseAsync(c.Request.Body))!; if ((string?)g["password"] != "dogru-parola" || (bool?)g["remember"] != true) return Results.Json(new { error = "Kullanıcı adı ya da parola yanlış." }, statusCode: 400);
            c.Response.Cookies.Append("tabletdeck_sunucu", "oturum-1", new CookieOptions { HttpOnly = true }); return Results.Json(new { ok = true });
        });
        _a.MapPost("/api/sifre/{uc}", async (HttpContext c, string uc) =>
        {
            if (EskiSunucu) return Results.NotFound(); var g = (JsonObject)(await JsonNode.ParseAsync(c.Request.Body))!; Sifreler.Add(g);
            return uc == "yenile" && (string?)g["code"] != "AB2C-D3EF" ? Results.Json(new { error = "Kod yanlış ya da süresi geçmiş." }, statusCode: 400) : Results.Json(new { ok = true });
        });
        _a.MapGet("/api/hesap/oturumlar", (HttpContext c) => EskiSunucu ? Results.NotFound() : Results.Json(new { list = new[] { new { id = "a", bu = true, tarayici = c.Request.Headers.UserAgent.ToString() } } }));
        _a.MapPost("/api/hesap/kapat", async (HttpContext c) => (string?)(await JsonNode.ParseAsync(c.Request.Body))!["password"] switch
        {
            "dogru-parola" => Results.Json(new { ok = true }), "cok" => Results.Json(new { error = "Çok sayıda hatalı deneme yapıldı; 15 dakika sonra tekrar deneyin." }, statusCode: 401), _ => Results.Json(new { error = "Parola hatalı." }, statusCode: 400),
        });
        _a.MapPost("/api/hesap/cikis", () => Results.Json(new { ok = true }));
        _a.MapGet("/api/yedek", () => Results.Json(new { yedekler = Yedekler.Select((y, i) => new { id = i + 1, sha256 = (string?)y["sha256"] }) }));
        _a.MapPost("/api/yedek", async (HttpContext c) => { Yedekler.Add((JsonObject)(await JsonNode.ParseAsync(c.Request.Body))!); return Results.Json(new { ok = true, id = Yedekler.Count, ayni = false }); });
        _a.MapPost("/api/baglanti", async (HttpContext c) => { Baglantilar.Add((JsonObject)(await JsonNode.ParseAsync(c.Request.Body))!); return Results.StatusCode(BaglantiKodu); });
        _a.MapGet("/api/yedek/{id:int}", (int id) => Results.Json(new { sha256 = (string?)Yedekler[id - 1]["sha256"], veri = (string?)Yedekler[id - 1]["veri"] + (Bozuk ? " " : "") }));
        // GitHub gibi: dosya başka adrese yönlendirilir ve çerez verilir
        _a.MapGet("/yayin/latest/download/pc.json", (HttpContext c) => { c.Response.Cookies.Append("izleme", "1", new CookieOptions { Path = "/" }); return Pc is null ? Results.StatusCode(YayinKodu) : Results.Redirect("/yayin/depo/pc.json"); });
        _a.MapGet("/yayin/depo/pc.json", () => Results.Text(Pc!.ToJsonString(), "application/octet-stream"));
        _a.MapGet("/yayin/download/v{surum}/{dosya}", (string surum, string dosya) => Pc is null || (string?)Pc["surum"] != surum || (string?)Pc["dosya"] != dosya ? Results.NotFound() : Results.Redirect("/yayin/depo/paket"));
        _a.MapGet("/yayin/depo/paket", () => Results.Bytes(Paket));
    }
    public async Task<SahteSunucu> Ac() { await _a.StartAsync(); Adres = _a.Urls.Single().Replace("127.0.0.1", "localhost"); return this; }
    public Task Kapat() => _a.StopAsync();
    public ValueTask DisposeAsync() => _a.DisposeAsync();
}

/// <summary>Sunucuya yedekleme, geri yükleme ve imzalı güncelleme. Program yeniden açılmaz, setup çalışmaz: ikisi de sahtedir.</summary>
[Collection("db")]
public class YedekTestleri(TestDb db) : IAsyncLifetime
{
    WebApplicationFactory<Program> f = null!; HttpClient c = null!; SahteSunucu s = null!; int yeniden; readonly ECDsa k = ECDsa.Create(ECCurve.NamedCurves.nistP256); ProcessStartInfo? kurulan;
    public async Task InitializeAsync()
    {
        await db.Sifirla(); foreach (var d in Directory.GetFiles(db.Klasor)) if (Path.GetFileName(d) != "pairing.key") File.Delete(d);
        foreach (var d in new[] { "yedek", "updates" }) if (Directory.Exists(Path.Combine(db.Klasor, d))) Directory.Delete(Path.Combine(db.Klasor, d), true);
        Environment.SetEnvironmentVariable("TABLETDECK_GELISTIRME", "1"); SunucuYedek.YenidenAc = _ => yeniden++; Guncelleme.Sifirla(); Guncelleme.Anahtar = () => Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()); Guncelleme.SahteBaslat = p => { kurulan = p; return null; };
        s = await new SahteSunucu().Ac(); Guncelleme.Kaynak = new(s.Adres + "/yayin/"); Ac();
    }
    void Ac() { TestDb.KopyaKapansin(); f = new(); c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), HandleCookies = true }); c.DefaultRequestHeaders.Add("X-Deck-Token", TestDb.Anahtar); }
   
    public async Task DisposeAsync() { await SunucuBaglantisi.CikisAsync(); await f.DisposeAsync(); await s.DisposeAsync(); k.Dispose(); Environment.SetEnvironmentVariable("TABLETDECK_GELISTIRME", null); Guncelleme.SahteBaslat = null; Guncelleme.Kaynak = TestDb.Yok; Guncelleme.Sifirla(); }

    static async Task<JsonNode> Oku(HttpResponseMessage r, int kod) { var m = await r.Content.ReadAsStringAsync(); Assert.True((int)r.StatusCode == kod, $"{r.RequestMessage?.RequestUri}: {(int)r.StatusCode} [{m}]"); return JsonNode.Parse(m)!; }
    async Task<JsonNode> Al(string yol, int kod = 200) => await Oku(await c.GetAsync(yol), kod);
    async Task<JsonNode> Gonder(string yol, object g, int kod = 200) => await Oku(await c.PostAsJsonAsync(yol, g), kod);
    Task<JsonNode> Baglan(string parola = "dogru-parola", int kod = 200) => Gonder("/api/yedek/baglan", new { adres = s.Adres, username = "ayse", password = parola }, kod);
    static void Yaz(string ad, string json) => Depo.Ana.Kaydet(ad, JsonNode.Parse(json)!);

    [Fact]
    public async Task Kapali_baslar_sunucuya_istek_cikmaz_sunucu_yokken_program_calisir()
    {
        var d = await Al("/api/yedek"); Assert.False((bool)d["bagli"]!); Assert.False((bool)d["otomatik"]!); Assert.False(await SunucuYedek.AdimAsync()); Assert.Empty(s.Istekler);
        await Gonder("/api/yedek/simdi", new { }, 400); await Gonder("/api/yedek/baglan", new { adres = "http://192.168.1.4:49754", username = "a", password = "b" }, 400); Assert.Empty(s.Istekler);
        await Baglan(); await s.Kapat(); var h = await Gonder("/api/yedek/simdi", new { }, 400); Assert.Contains("ulaşılamadı", (string?)h["error"]); await Al("/api/status"); Assert.True((bool)(await Al("/api/yedek"))["bagli"]!);
    }

    [Fact]
    public async Task Hesap_silinince_oturum_gider_deneme_siniri_oturumu_dusurmez_eski_sunucu_anlasilir()
    {
        await Baglan(); Assert.StartsWith("TabletDeck (Windows; ", (string?)(await Al("/api/yedek/oturumlar"))["list"]![0]!["tarayici"]);
        s.EskiSunucu = true; Assert.Contains("güncellenmesi", (string?)(await Al("/api/yedek/oturumlar", 400))["error"]);
        foreach (var p in new[] { "", "yanlis", "cok" }) { await Gonder("/api/yedek/hesap-sil", new { password = p }, 400); Assert.True((bool)(await Al("/api/yedek"))["bagli"]!); }
        var d = await Gonder("/api/yedek/hesap-sil", new { password = "dogru-parola" }); Assert.False((bool)d["bagli"]!); Assert.Equal(s.Adres, (string?)d["adres"]); Assert.False(File.Exists(Path.Combine(db.Klasor, "sunucu-oturum.dpapi")));
    }

    [Fact]
    public async Task Parola_yazilmaz_oturum_sifreli_durur_yanlis_parola_reddedilir_bitmis_oturum_silinir()
    {
        var oturum = Path.Combine(db.Klasor, "sunucu-oturum.dpapi"); await Baglan("yanlis", 400); Assert.False(File.Exists(oturum)); await Baglan(); Assert.True(File.Exists(oturum));
        foreach (var y in Directory.GetFiles(db.Klasor)) { var m = Encoding.UTF8.GetString(File.ReadAllBytes(y)); Assert.DoesNotContain("dogru-parola", m); Assert.DoesNotContain("oturum-1", m); }
        s.OturumBitti = true; Assert.Contains("Yeniden giriş", (string?)(await Gonder("/api/yedek/simdi", new { }, 400))["error"]); Assert.False((bool)(await Al("/api/yedek"))["bagli"]!);
        s.OturumBitti = false; await Baglan(); Assert.False((bool)(await Gonder("/api/yedek/cik", new { }))["bagli"]!); Assert.False(File.Exists(oturum));
    }

    [Fact]
    public async Task Yedekte_gizli_alan_yok_otomatik_gunde_bir()
    {
        await Baglan(); Yaz("ayarlar", """{"profileName":"Ayşe","apiKey":"gizli-1","ic":[{"token":"gizli-2","ad":"kalır"}]}""");
        await Gonder("/api/yedek/otomatik", new { enabled = true }); Assert.True(await SunucuYedek.AdimAsync()); Assert.False(await SunucuYedek.AdimAsync()); var y = Assert.Single(s.Yedekler);
        var m = (string)y["veri"]!; Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(m))), (string?)y["sha256"]); Assert.Contains("Ayşe", m); Assert.Contains("kalır", m);
        foreach (var g in new[] { "gizli-1", "gizli-2", TestDb.Anahtar, "oturum-1", "scrypt" }) Assert.DoesNotContain(g, m);
        SunucuBaglantisi.AyarYaz(a => { a["sonYedek"] = J.Simdi() - 90_000; a["sonDeneme"] = J.Simdi() - 90_000; }); await s.Kapat(); Assert.True(await SunucuYedek.AdimAsync()); Assert.Contains("ulaşılamadı", (string?)(await Al("/api/yedek"))["sonHata"]); Assert.False(await SunucuYedek.AdimAsync());
    }

    [Fact]
    public async Task Geri_yukleme_onay_ister_once_yerel_yedek_alir_acilista_uygulanir()
    {
        async Task<JsonNode> YenidenAcilis() { await f.DisposeAsync(); Ac(); return await Al("/api/yedek"); }
        await Baglan(); Yaz("masa", """{"note":"eski"}"""); await Gonder("/api/yedek/simdi", new { }); Yaz("masa", """{"note":"yeni"}""");
        await Gonder("/api/yedek/geri", new { id = 1 }, 400); s.Bozuk = true; Assert.Contains("bozuk", (string?)(await Gonder("/api/yedek/geri", new { id = 1, confirm = true }, 400))["error"]); s.Bozuk = false; Assert.Equal(0, yeniden); Assert.False(Directory.Exists(Path.Combine(db.Klasor, "yedek")));
        var yerel = (string)(await Gonder("/api/yedek/geri", new { id = 1, confirm = true }))["yerel"]!; Assert.Equal(1, yeniden); Assert.Contains("yeni", File.ReadAllText(Path.Combine(db.Klasor, "yedek", yerel)));
        await YenidenAcilis(); Assert.Equal("eski", J.S(Depo.Ana.Nesne("masa")["note"])); Assert.False(File.Exists(Path.Combine(db.Klasor, "geri-yukle.json")));
        // Yanlış yedek seçildiyse önceki hâle dönülür
        await Gonder("/api/yedek/geri", new { yerel = "..\\pairing.key", confirm = true }, 400); await Gonder("/api/yedek/geri", new { yerel, confirm = true });
        await YenidenAcilis(); Assert.Equal("yeni", J.S(Depo.Ana.Nesne("masa")["note"]));
        // Bozuk bekleyen dosya açılışı durdurmaz, ayarı değiştirmez
        File.WriteAllText(Path.Combine(db.Klasor, "geri-yukle.json"), "{bozuk"); Assert.Contains("tamamlanmadı", (string?)(await YenidenAcilis())["sonHata"]); Assert.Equal("yeni", J.S(Depo.Ana.Nesne("masa")["note"]));
    }

    [Fact]
    public async Task Sifremi_unuttum_sunucuya_gider_oturum_acmaz_eski_sunucuda_soyler()
    {
        Task<JsonNode> Unuttum(int kod = 200) => Gonder("/api/yedek/sifre-unuttum", new { adres = s.Adres, username = " ayse " }, kod); Task<JsonNode> Yenile(string code, int kod = 200) => Gonder("/api/yedek/sifre-yenile", new { adres = s.Adres, username = "ayse", code, password = "Yepyeni-Soz-52!" }, kod);
        foreach (var g in new object[] { new { adres = "http://192.168.1.4:49754", username = "ayse" }, new { adres = s.Adres, username = " " } }) await Gonder("/api/yedek/sifre-unuttum", g, 400); await Yenile("", 400); Assert.Empty(s.Istekler);
        await Unuttum(); Assert.Equal("ayse", (string?)Assert.Single(s.Sifreler)["username"]); Assert.Equal("Kod yanlış ya da süresi geçmiş.", (string?)(await Yenile("ZZZZ-ZZZZ", 400))["error"]); await Yenile("AB2C-D3EF");
        Assert.Equal("Yepyeni-Soz-52!", (string?)s.Sifreler[^1]["password"]); Assert.False(SunucuBaglantisi.OturumVar); Assert.False(File.Exists(Path.Combine(db.Klasor, "sunucu.json")));
        foreach (var y in Directory.GetFiles(db.Klasor)) { var m = Encoding.UTF8.GetString(File.ReadAllBytes(y)); Assert.DoesNotContain("Yepyeni-Soz", m); Assert.DoesNotContain("AB2C-D3EF", m); }
        s.EskiSunucu = true; foreach (var y in new[] { await Unuttum(400), await Yenile("AB2C-D3EF", 400) }) Assert.Equal("Sunucunun güncellenmesi gerekiyor.", (string?)y["error"]);
        await Baglan(); await s.Kapat(); Assert.Contains("ulaşılamadı", (string?)(await Unuttum(400))["error"]);
    }

    // ---- Bağlantı durumu
    [Fact]
    public async Task Baglanti_durumu_girissiz_cikmaz_yalniz_uc_alan_degisince_gider()
    {
        BaglantiDurumu.Sifirla(); System.Net.IPAddress A(string x) => System.Net.IPAddress.Parse(x); BaglantiDurumu.Goruldu(A("100.100.1.2"), null);
        Assert.False(await BaglantiDurumu.AdimAsync()); Assert.Empty(s.Istekler);
        await Baglan(); Assert.True(await BaglantiDurumu.AdimAsync()); Assert.False(await BaglantiDurumu.AdimAsync()); var g = Assert.Single(s.Baglantilar);
        Assert.Equal(["bilgisayar", "cihaz", "hazir"], g.Select(x => x.Key).Order()); Assert.Equal(Environment.MachineName, (string?)g["bilgisayar"]); Assert.Equal(1, (int)g["cihaz"]!); Assert.Equal(Uclar.Adresler().Any(Uclar.TailscaleMi), (bool)g["hazir"]!);
        // Aynı cihaz, bu bilgisayarın kendisi ve kendi ağ adresi sayıyı değiştirmez; ikinci cihaz değiştirir
        foreach (var (ip, burasi) in new[] { ("100.100.1.2", "0.0.0.0"), ("127.0.0.1", "127.0.0.1"), ("::1", "::1"), ("192.168.1.5", "::ffff:192.168.1.5") }) BaglantiDurumu.Goruldu(A(ip), A(burasi));
        await Al("/api/status"); Assert.False(await BaglantiDurumu.AdimAsync()); BaglantiDurumu.Goruldu(A("192.168.1.6"), A("192.168.1.5"));
        Assert.True(await BaglantiDurumu.AdimAsync()); Assert.Equal(2, (int)s.Baglantilar[1]["cihaz"]!);
        await Gonder("/api/yedek/cik", new { }); BaglantiDurumu.Goruldu(A("192.168.1.7"), null); Assert.False(await BaglantiDurumu.AdimAsync()); Assert.Equal(2, s.Baglantilar.Count);
    }

    [Fact]
    public async Task Uzaktan_yalniz_ayni_tailscale_hesabi_girer()
    {
        string ben = """{"BackendState":"Running","Self":{"UserID":7},"User":{"7":{"LoginName":"ben@ornek.com"}}}"""; var sorulan = 0;
        void Kur(string? durum) { TailscaleKimlik.Sifirla(); TailscaleKimlik.Sor = k => { if (k[0] == "status") return Task.FromResult(durum); sorulan++; return Task.FromResult(k[2] switch { "100.100.0.1" => """{"Node":{"User":7}}""", "100.100.0.2" => """{"Node":{"User":8}}""", "100.100.0.3" => """{"Node":{"User":7,"Tags":["tag:x"]}}""", "100.100.0.4" => "bozuk", _ => null }); }; }
        async Task<bool> Girer(string ip) { var c = new Microsoft.AspNetCore.Http.DefaultHttpContext(); c.Connection.RemoteIpAddress = System.Net.IPAddress.Parse(ip); return await Uclar.GirebilirAsync(c); }
        try
        {
            Kur(ben); Assert.Equal(("7", "ben@ornek.com"), await TailscaleKimlik.BenAsync());
            Assert.True(await Girer("100.100.0.1")); Assert.True(await Girer("::ffff:100.100.0.1")); Assert.Equal(1, sorulan);   // yanıt hatırlanır
            foreach (var x in new[] { "100.100.0.2", "::ffff:100.100.0.2", "100.100.0.3", "100.100.0.4", "100.100.0.5" }) Assert.False(await Girer(x), x);
            foreach (var x in new[] { "127.0.0.1", "192.168.1.5", "100.1.2.3" }) Assert.True(await Girer(x), x);   // ev ağı: eskisi gibi yalnız anahtar
            foreach (var d in new[] { null, "bozuk", """{"BackendState":"Stopped","Self":{"UserID":7}}""", """{"BackendState":"Running","Self":{"UserID":7,"Tags":["tag:x"]}}""", """{"BackendState":"Running","Self":{}}""" }) { Kur(d); Assert.Null(await TailscaleKimlik.BenAsync()); Assert.False(await Girer("100.100.0.1"), d); }
            var u = await Al("/api/uzaktan"); Assert.Null(u["baglanti"]); Assert.Null(u["qr"]); Assert.Null(u["hesap"]);
        }
        finally { TailscaleKimlik.Sifirla(); }
    }

    [Fact]
    public async Task Baglanti_durumu_eski_sunucuda_susar_bitmis_oturumda_durur()
    {
        BaglantiDurumu.Sifirla(); await Baglan(); s.BaglantiKodu = 404; Assert.True(await BaglantiDurumu.AdimAsync());
        BaglantiDurumu.Goruldu(System.Net.IPAddress.Parse("192.168.1.6"), null); Assert.False(await BaglantiDurumu.AdimAsync()); Assert.Single(s.Baglantilar); Assert.True((bool)(await Al("/api/yedek"))["bagli"]!);
        BaglantiDurumu.Sifirla(); s.OturumBitti = true; Assert.True(await BaglantiDurumu.AdimAsync()); Assert.False(SunucuBaglantisi.OturumVar); Assert.False(await BaglantiDurumu.AdimAsync());
    }

    [Theory, InlineData("bozuk"), InlineData("""{"tur":"baska","duzen":1,"belgeler":{}}"""), InlineData("""{"tur":"tabletdeck-yedek","duzen":2,"belgeler":{}}"""), InlineData("""{"tur":"tabletdeck-yedek","duzen":1,"belgeler":{"yabanci":{}}}"""), InlineData("""{"tur":"tabletdeck-yedek","duzen":1,"belgeler":{"masa":[]}}""")]
    public void Uygunsuz_yedek_reddedilir(string m) => Assert.Throws<DeckHatasi>(() => SunucuYedek.Coz(m));

    // ---- Güncelleme
    static readonly byte[] Exe = Encoding.UTF8.GetBytes("sahte setup " + new string('x', 200_000));
    JsonObject Bilgi(string surum, ECDsa? a = null)
    {
        var ad = $"TabletDeck-Kur-{surum}.exe"; var oz = Convert.ToHexStringLower(SHA256.HashData(Exe)); string[] n = ["Bir", "İki"];
        return (JsonObject)JsonSerializer.SerializeToNode(new { surum, dosya = ad, boy = Exe.Length, sha256 = oz, tarih = "2026-12-25", notlar = n, imza = Convert.ToBase64String(PaketImza.Imzala(a ?? k, PaketImza.Metin(surum, ad, Exe.Length, oz, "2026-12-25", n))) })!;
    }
    static byte[] Tar(params (string Ad, byte[] Icerik)[] d) { var ms = new MemoryStream(); using (var w = new TarWriter(ms, TarEntryFormat.Ustar, true)) foreach (var (ad, i) in d) w.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, ad) { DataStream = new MemoryStream(i) }); return ms.ToArray(); }
    async Task<JsonNode> Dosya(byte[] p, int kod = 400) => await Oku(await c.PostAsync("/api/destek/guncelleme/dosya", new ByteArrayContent(p)), kod);

    [Fact]
    public async Task Githubdaki_yeni_surum_kullanici_basinca_iner_ve_setup_baslar()
    {
        // Sunucuya bağlanılmamıştır: güncelleme yalnız açık yayından gelir. 404 = yeni sürüm yok, hata değil
        async Task<(string?, string?, bool)> Hap() { var a = (await Al("/api/status"))["appUpdate"]!; return ((string?)a["state"], (string?)a["version"], (bool)a["checked"]!); }
        Assert.Equal((null, null, false), await Hap()); var ilk = await Al("/api/destek/guncelleme"); Assert.Null(ilk["update"]); Assert.Null(ilk["error"]); Assert.Equal((null, null, true), await Hap());
        s.Pc = Bilgi("9.0.1"); s.Paket = Exe; var d = await Al("/api/destek/guncelleme"); Assert.Equal(("9.0.1", "Bir\nİki"), ((string)d["update"]!["version"]!, (string)d["update"]!["notes"]!)); Assert.DoesNotContain("GET /yayin/depo/paket", s.Istekler); Assert.Equal((null, "9.0.1", true), await Hap());
        await Gonder("/api/destek/guncelleme/kur", new { }, 400); await Gonder("/api/destek/guncelleme/indir", new { }); Assert.Null(kurulan); await Gonder("/api/destek/guncelleme/kur", new { });
        Assert.Equal(("kuruluyor", "9.0.1", true), await Hap()); foreach (var b in new[] { "Cookie", "Authorization", "X-TabletDeck", "X-Deck-Token", "traceparent" }) Assert.DoesNotContain(b, s.YayinBasliklari);
        Assert.EndsWith("TabletDeck-Kur-9.0.1.exe", kurulan!.FileName); Assert.Contains("--guncelle", kurulan.ArgumentList); Assert.Equal(Exe, File.ReadAllBytes(kurulan.FileName));
        File.AppendAllText(kurulan.FileName, "x"); kurulan = null; await Gonder("/api/destek/guncelleme/kur", new { }, 400); Assert.Null(kurulan);   // indikten sonra değişen dosya kurulmaz
    }

    [Fact]
    public async Task Yayin_yanit_vermezse_bilinen_surum_silinmez_kurulamayan_guncelleme_hapta_yazar()
    {
        s.Pc = Bilgi("9.0.1"); Assert.NotNull((await Al("/api/destek/guncelleme"))["update"]);
        s.Pc = null; s.YayinKodu = 503; var d = await Al("/api/destek/guncelleme"); Assert.Contains("ulaşılamadı", (string?)d["error"]); Assert.Equal("9.0.1", (string?)d["app"]!["version"]);
        Directory.CreateDirectory(Guncelleme.Klasor); File.WriteAllText(Path.Combine(Guncelleme.Klasor, "sonuc.txt"), "Disk dolu"); s.Pc = Bilgi("9.0.1"); s.Paket = Exe;
        for (var i = 0; i < 2; i++) { d = await Al("/api/destek/guncelleme"); Assert.Contains("Disk dolu", (string?)d["error"]); Assert.Equal("hata", (string?)d["app"]!["state"]); Assert.NotNull(d["update"]); }
        await Gonder("/api/destek/guncelleme/indir", new { }); Assert.Null((await Al("/api/destek/guncelleme"))["error"]);
    }

    [Fact]
    public async Task Eski_surum_yanlis_imza_ve_bozuk_paket_alinmaz()
    {
        s.Paket = Exe; foreach (var v in new[] { "1.0.0", Uclar.Surum }) { s.Pc = Bilgi(v); var d = await Al("/api/destek/guncelleme"); Assert.Null(d["update"]); Assert.Null(d["error"]); }
        using var baska = ECDsa.Create(ECCurve.NamedCurves.nistP256); s.Pc = Bilgi("9.0.1", baska); Assert.Contains("imzası", (string?)(await Al("/api/destek/guncelleme"))["error"]); await Gonder("/api/destek/guncelleme/indir", new { }, 400);
        s.Pc = Bilgi("9.0.1"); await Al("/api/destek/guncelleme"); foreach (var p in new byte[][] { Exe[..1000], [.. Exe, 1], [.. Exe[..^1], 0] }) { s.Paket = p; await Gonder("/api/destek/guncelleme/indir", new { }, 400); }
        Assert.Empty(Directory.GetFiles(Guncelleme.Klasor)); await Gonder("/api/destek/guncelleme/kur", new { }, 400);
        Guncelleme.Anahtar = () => ""; Assert.Contains("anahtarı yok", (string?)(await Al("/api/destek/guncelleme"))["error"]);
    }

    [Fact]
    public async Task Sunucusuz_paket_dosyasi_elle_secilir()
    {
        byte[] B(string v, ECDsa? a = null) => Encoding.UTF8.GetBytes(Bilgi(v, a).ToJsonString()); const string Ad = "TabletDeck-Kur-9.0.2.exe"; using var baska = ECDsa.Create(ECCurve.NamedCurves.nistP256); var iyi = Tar(("pc.json", B("9.0.2")), (Ad, Exe));
        foreach (var p in new[] { Exe, Tar(("pc.json", B("9.0.2", baska)), (Ad, Exe)), Tar(("pc.json", B("9.0.2")), (Ad, Exe[..500])), Tar(("pc.json", B("9.0.2")), (Ad, Exe), ("x", [1])), Tar(("pc.json", B("9.0.2")), ("../" + Ad, Exe)), Tar((Ad, Exe)), iyi[..5000], Tar(("pc.json", B("1.0.0")), ("TabletDeck-Kur-1.0.0.exe", Exe)) })
        { await Dosya(p); await Gonder("/api/destek/guncelleme/kur", new { }, 400); }
        Assert.Null(kurulan); Assert.Equal("9.0.2", (string?)(await Dosya(iyi, 200))["version"]); Assert.Equal("9.0.2", (string?)(await Al("/api/destek/guncelleme"))["ready"]); await Gonder("/api/destek/guncelleme/kur", new { }); Assert.NotNull(kurulan); Assert.DoesNotContain(s.Istekler, x => x.Contains("/api/"));
    }
}
