using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Alachem.TabletDeck.Testler;

/// <summary>TabletDeck hesabı ve uzaktan bağlanma: hesapsız bu bilgisayarda çalışır, ağdan kimse giremez; hesapla yalnız bilet alıp burada onaylanan cihaz kendi anahtarıyla girer.</summary>
[Collection("db")]
public class UzakTestleri(TestDb db) : IAsyncLifetime
{
    const string Pc = "100.100.1.1", Telefon = "100.100.1.2"; static readonly string Bilet = new('b', 43);
    WebApplicationFactory<Program> f = null!; HttpClient c = null!; SahteSunucu s = null!; int yeniden;
    public async Task InitializeAsync()
    {
        await db.Sifirla(); foreach (var d in Directory.GetFiles(db.Klasor)) if (Path.GetFileName(d) != "pairing.key") File.Delete(d); if (Directory.Exists(Path.Combine(db.Klasor, "hesaplar"))) Directory.Delete(Path.Combine(db.Klasor, "hesaplar"), true);
        Environment.SetEnvironmentVariable("TABLETDECK_GELISTIRME", "1"); SunucuYedek.YenidenAc = _ => yeniden++; UzakCihaz.TailscaleBul = () => [Pc]; UzakCihaz.Sifirla(); BaglantiDurumu.Sifirla(); s = await new SahteSunucu().Ac(); Ac();
    }
    void Ac() { TestDb.KopyaKapansin(); f = new(); c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost") }); c.DefaultRequestHeaders.Add("X-Deck-Token", TestDb.Anahtar); }
    async Task YenidenAcilis() { await f.DisposeAsync(); UzakCihaz.Sifirla(); Ac(); Depo.Yenilendi!(); await Al("/api/status"); }   // gerçekte süreç yeniden başlar; aynı süreçteki bellek kopyaları da boşalmalı
    public async Task DisposeAsync()
    {
        await SunucuBaglantisi.CikisAsync(); await f.DisposeAsync(); await s.DisposeAsync(); Environment.SetEnvironmentVariable("TABLETDECK_GELISTIRME", null); UzakCihaz.TailscaleBul = () => []; UzakCihaz.Sifirla();
        foreach (var d in new[] { "hesap.json", "sunucu.json" }) File.Delete(Path.Combine(db.Klasor, d)); Veri.Hazirla();
    }

    static async Task<JsonNode> Oku(HttpResponseMessage r, int kod) { var m = await r.Content.ReadAsStringAsync(); Assert.True((int)r.StatusCode == kod, $"{r.RequestMessage?.RequestUri}: {(int)r.StatusCode} [{m}]"); return JsonNode.Parse(m)!; }
    async Task<JsonNode> Al(string yol, int kod = 200) => await Oku(await c.GetAsync(yol), kod);
    async Task<JsonNode> Gonder(string yol, object g, int kod = 200) => await Oku(await c.PostAsJsonAsync(yol, g), kod);
    Task<JsonNode> Gir(string kim = "ayse") { s.Kisi = kim; return Gonder("/api/yedek/baglan", new { adres = s.Adres, username = kim, password = "dogru-parola" }); }

    /// <summary>Ağdan gelen istek: uzak adres, geldiği yerel adres ve Host ayrı ayrı verilir.</summary>
    async Task<(int Kod, string Metin)> Ag(string yol, object? govde = null, string? anahtar = null, string uzak = Telefon, string burasi = Pc, string? host = null, string? origin = null)
    {
        var y = await f.Server.SendAsync(x =>
        {
            x.Connection.RemoteIpAddress = IPAddress.Parse(uzak); x.Connection.LocalIpAddress = IPAddress.Parse(burasi); x.Request.Scheme = "http"; x.Request.Host = new(host ?? $"{Pc}:{Uclar.Port}"); x.Request.Path = yol; x.Request.Method = govde is null ? "GET" : "POST";
            if (anahtar is not null) x.Request.Headers["X-Deck-Token"] = anahtar; if (origin is not null) x.Request.Headers.Origin = origin;
            if (govde is not null) { var b = Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(govde)); x.Request.Body = new MemoryStream(b); x.Request.ContentLength = b.Length; x.Request.ContentType = "application/json"; }
        });
        using var o = new StreamReader(y.Response.Body); return (y.Response.StatusCode, await o.ReadToEndAsync());
    }
    async Task<JsonNode> Bagla(string uzak = Telefon) { s.Biletler[Bilet] = UzakCihaz.Kimlik(SunucuBaglantisi.AcikHesap!); var (k, m) = await Ag("/api/bagla", new { bilet = Bilet }, uzak: uzak); Assert.True(k == 200, m); return JsonNode.Parse(m)!; }
    async Task<JsonNode> Sonuc(JsonNode i, string uzak = Telefon) => JsonNode.Parse((await Ag("/api/bagla/durum", new { istek = (string?)i["istek"] }, uzak: uzak)).Metin)!;
    async Task<string> BagliCihaz(string uzak = Telefon) { var i = await Bagla(uzak); await Gonder("/api/uzaktan/onay", new { id = (string?)UzakCihaz.Bekleyenler()[^1]!["id"], kabul = true }); return (string)(await Sonuc(i, uzak))["anahtar"]!; }

    [Fact]
    public async Task Hesapsiz_bu_bilgisayarda_calisir_atlama_hatirlanir_agdan_hicbir_sey_acilmaz()
    {
        Assert.True((bool)(await Al("/api/giris"))["goster"]!); Assert.Empty(s.Istekler); await Al("/api/status"); await Gonder("/api/widgets", new { action = "note", text = "hesapsız not" });
        await Gonder("/api/giris/atla", new { }); await YenidenAcilis(); Assert.False((bool)(await Al("/api/giris"))["goster"]!); Assert.Equal("hesapsız not", (string?)(await Al("/api/widgets"))["note"]); Assert.Empty(s.Istekler);
        var u = await Al("/api/uzaktan"); Assert.False((bool)u["giris"]!); Assert.Null(u["qr"]); Assert.Null(u["sayfa"]);
        foreach (var yol in new[] { "/", "/app.js", "/api/status", "/api/pair", "/api/uzaktan", "/api/giris" }) foreach (var a in new[] { null, TestDb.Anahtar }) Assert.Equal(403, (await Ag(yol, anahtar: a)).Kod);
        foreach (var yol in new[] { "/api/bagla", "/api/bagla/durum", "/api/quit", "/api/yedek/baglan", "/api/giris/atla" }) Assert.Equal(403, (await Ag(yol, new { bilet = Bilet }, TestDb.Anahtar)).Kod);
    }

    [Fact]
    public async Task Giris_uzaktan_baglanmayi_acar_biletsiz_ve_onaysiz_kimse_giremez()
    {
        await Gir(); Assert.False((bool)(await Al("/api/giris"))["goster"]!); Assert.Equal(200, (await Ag("/app.js")).Kod);
        foreach (var a in new[] { null, TestDb.Anahtar, new string('x', 43) }) Assert.Equal(401, (await Ag("/api/status", anahtar: a)).Kod);   // pairing.key ağdan geçmez
        Assert.Equal(400, (await Ag("/api/bagla", new { bilet = Bilet })).Kod);   // sunucunun tanımadığı bilet
        var i = await Bagla(); Assert.Matches("^[0-9]{6}$", (string?)i["kod"]); Assert.Equal("bekliyor", (string?)(await Sonuc(i))["durum"]); Assert.Equal(400, (await Ag("/api/bagla", new { bilet = Bilet }, uzak: "100.100.1.9")).Kod);   // aynı bilet ikinci kez
        var b = (await Al("/api/status"))["uzakBekleyen"]!.AsArray().Single()!; Assert.Equal((string?)i["kod"], (string?)b["kod"]); Assert.Equal(Telefon, (string?)b["ip"]); Assert.Equal("iPhone · Safari", (string?)b["ad"]);
        Assert.Equal("bitti", (string?)(await Sonuc(i, "100.100.1.9"))["durum"]);   // isteği başka cihaz alamaz
        await Gonder("/api/uzaktan/onay", new { id = (string?)b["id"], kabul = true }); var r = await Sonuc(i); var anahtar = (string)r["anahtar"]!; Assert.Equal("bitti", (string?)(await Sonuc(i))["durum"]);   // anahtar bir kez verilir
        var (kod, metin) = await Ag("/api/status", anahtar: anahtar); Assert.Equal(200, kod); Assert.DoesNotContain("uzakBekleyen", metin); Assert.DoesNotContain(anahtar, File.ReadAllText(Path.Combine(db.Klasor, "uzak-cihazlar.json")));
        // Bağlı cihaz hesabı ve öbür cihazları yönetemez
        foreach (var yol in new[] { "/api/uzaktan", "/api/yedek", "/api/giris", "/API/uzaktan" }) Assert.Equal(403, (await Ag(yol, anahtar: anahtar)).Kod);
        foreach (var yol in new[] { "/api/uzaktan/onay", "/api/uzaktan/kaldir", "/api/yedek/cik", "/api/yedek/baglan" }) Assert.Equal(403, (await Ag(yol, new { id = "x" }, anahtar)).Kod);
        Assert.Equal(401, (await Oku401(anahtar)));   // cihaz anahtarı bu bilgisayarın penceresi yerine geçmez
        // Reddedilen cihaz giremez
        var ikinci = await Bagla("100.100.1.3"); await Gonder("/api/uzaktan/onay", new { id = (string?)UzakCihaz.Bekleyenler()[0]!["id"], kabul = false }); r = await Sonuc(ikinci, "100.100.1.3"); Assert.Equal("red", (string?)r["durum"]); Assert.Null(r["anahtar"]);
        // Kaldırılan cihaz giremez
        var cihaz = (await Al("/api/uzaktan"))["cihazlar"]!.AsArray().Single()!; await Gonder("/api/uzaktan/kaldir", new { id = (string?)cihaz["id"] }); Assert.Equal(401, (await Ag("/api/status", anahtar: anahtar)).Kod);
    }
    async Task<int> Oku401(string anahtar) { var i = new HttpRequestMessage(HttpMethod.Get, "http://localhost/api/status"); i.Headers.Add("X-Deck-Token", anahtar); using var x = f.CreateClient(new() { BaseAddress = new("http://localhost") }); return (int)(await x.SendAsync(i)).StatusCode; }

    [Fact]
    public async Task Ag_kapisi_yalniz_tailscale_karti_ve_dogru_adres()
    {
        await Gir(); var a = await BagliCihaz(); Assert.Equal(200, (await Ag("/api/status", anahtar: a)).Kod);
        foreach (var (uzak, burasi, host) in new[] { ("192.168.1.5", "192.168.1.4", "192.168.1.4:8765"), ("192.168.1.5", Pc, null), (Telefon, "192.168.1.4", null), (Telefon, "100.100.7.7", "100.100.7.7:8765"), (Telefon, Pc, "kotu.example:8765"), (Telefon, Pc, "localhost:8765"), (Telefon, Pc, Pc), ("8.8.8.8", Pc, null), ("::ffff:192.168.1.5", Pc, null) })
            Assert.True((await Ag("/api/status", anahtar: a, uzak: uzak, burasi: burasi, host: host)).Kod == 403, $"{uzak} {burasi} {host}");
        Assert.Equal(200, (await Ag("/api/status", anahtar: a, uzak: "::ffff:" + Telefon, burasi: "::ffff:" + Pc)).Kod);
        // Bu bilgisayarın tarayıcısında açılan yabancı site (DNS rebinding) ve yabancı kaynak
        foreach (var h in new[] { "kotu.example:8765", "127.0.0.1.kotu.example:8765", "100.100.1.1:8765" }) Assert.Equal(403, (await Ag("/api/status", anahtar: TestDb.Anahtar, uzak: "127.0.0.1", burasi: "127.0.0.1", host: h)).Kod);
        Assert.Equal(200, (await Ag("/api/status", anahtar: TestDb.Anahtar, uzak: "127.0.0.1", burasi: "127.0.0.1", host: "127.0.0.1:8765")).Kod);
        Assert.Equal(403, (await Ag("/api/scan-stop", new { }, a, origin: "http://kotu.example")).Kod); Assert.Equal(200, (await Ag("/api/scan-stop", new { }, a, origin: $"http://{Pc}:{Uclar.Port}")).Kod);
        // Deneme sınırı
        var k = 0; for (var i = 0; i < 8; i++) k = (await Ag("/api/bagla", new { bilet = new string('z', 43) })).Metin.Contains("Çok sık") ? k + 1 : k; Assert.True(k >= 2);
    }

    [Fact]
    public async Task Sunucu_kapaliyken_hesap_ve_bagli_cihaz_calisir_cikista_cihaz_giremez()
    {
        await Gir(); var a = await BagliCihaz(); await s.Kapat(); await YenidenAcilis(); Assert.False((bool)(await Al("/api/giris"))["goster"]!); Assert.NotNull(SunucuBaglantisi.AcikHesap); Assert.Equal(200, (await Ag("/api/status", anahtar: a)).Kod);
        await Gonder("/api/yedek/cik", new { }); Assert.Equal(403, (await Ag("/api/status", anahtar: a)).Kod); await Al("/api/status");   // bu bilgisayar çalışmaya devam eder
    }

    [Fact]
    public async Task Ilk_hesap_veriyi_alir_baska_hesap_gormez_donunce_yerindedir()
    {
        await Gonder("/api/widgets", new { action = "note", text = "ayşenin notu" }); Assert.Null((await Gir())["yeniden"]); Assert.Equal(0, yeniden); var a = await BagliCihaz();
        var d = await Gir("burak"); Assert.True((bool)d["yeniden"]!); Assert.Equal(1, yeniden); Assert.Null(SunucuBaglantisi.AcikHesap); Assert.Equal(403, (await Ag("/api/status", anahtar: a)).Kod); await Gonder("/api/yedek/simdi", new { }, 400); Assert.Empty(s.Yedekler);   // yeniden açılana dek kimse giremez
        await YenidenAcilis(); Assert.NotEqual(Veri.Kok, Veri.Klasor); Assert.DoesNotContain("ayşenin", (await Al("/api/widgets")).ToJsonString()); await Gonder("/api/widgets", new { action = "note", text = "burakın notu" });
        string Belge(string k) => Oku(File.ReadAllText(Path.Combine(k, "belgeler.json"))); static string Oku(string m) => JsonNode.Parse(m)!["belgeler"]!["masa"]!["note"]!.ToString();
        Assert.Equal("ayşenin notu", Belge(Veri.Kok)); Assert.Equal("burakın notu", Belge(Veri.Klasor));   // diskte de ayrı
        Assert.Equal(401, (await Ag("/api/status", anahtar: a)).Kod); Assert.Empty((await Al("/api/uzaktan"))["cihazlar"]!.AsArray());   // ayşenin cihazı burak'a giremez
        await Gir(); Assert.Equal(2, yeniden); await YenidenAcilis(); Assert.Equal(Veri.Kok, Veri.Klasor); Assert.Equal("ayşenin notu", (string?)(await Al("/api/widgets"))["note"]); Assert.Equal(200, (await Ag("/api/status", anahtar: a)).Kod);
        await Gonder("/api/yedek/hesap-sil", new { password = "dogru-parola" }); Assert.DoesNotContain("iPhone", File.ReadAllText(Path.Combine(db.Klasor, "uzak-cihazlar.json")));
    }

    [Fact]
    public async Task Onceki_surumun_oturumu_taninir_gecersizse_yeniden_giris_ister()
    {
        await Gir(); SunucuBaglantisi.AyarYaz(x => { x.Remove("hesap"); x["kullanici"] = "ayse@ornek.com"; }); File.Delete(Path.Combine(db.Klasor, "hesap.json")); Assert.Null(SunucuBaglantisi.AcikHesap); Assert.Equal(403, (await Ag("/api/status", anahtar: "x")).Kod);
        Assert.True(await BaglantiDurumu.AdimAsync()); Assert.NotNull(SunucuBaglantisi.AcikHesap); Assert.Equal(Pc, (string?)s.Baglantilar[^1]["adres"]); Assert.Equal(Uclar.Port, (int)s.Baglantilar[^1]["kapi"]!);
        SunucuBaglantisi.AyarYaz(x => x.Remove("hesap")); s.OturumBitti = true; await BaglantiDurumu.AdimAsync(); Assert.False(SunucuBaglantisi.OturumVar); Assert.True((bool)(await Al("/api/giris"))["goster"]!);
    }

    [Fact]
    public async Task Kayit_yasal_onay_ister_sunucu_aranir_neden_soylenir()
    {
        object K(string? onay) => new { adres = s.Adres, username = "ayse", name = "Ayşe", password = "dogru-parola", consent = onay };
        await Gonder("/api/yedek/kayit", K(null), 400); Assert.False(SunucuBaglantisi.OturumVar); Assert.True((bool)(await Gonder("/api/yedek/kayit", K(Uclar.YasalSurum)))["bagli"]!);
        Assert.Equal("hazir", (string?)(await Gonder("/api/giris/ara", new { adres = s.Adres }))["durum"]); await Gonder("/api/giris/ara", new { adres = "http://192.168.1.4" }, 400);
        await Gonder("/api/yedek/cik", new { }); await s.Kapat(); Assert.Equal("ulasilamadi", (string?)(await Gonder("/api/giris/ara", new { adres = "" }))["durum"]);
        Assert.Contains($"'{Uclar.YasalSurum}'", File.ReadAllText(Path.Combine(Veri.Uygulama, "kaynaklar", "yasal.js")));
    }
}
