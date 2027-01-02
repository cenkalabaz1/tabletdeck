using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Alachem.TabletDeck.Testler;

/// <summary>HTTP uçları: eşleştirme anahtarı, özgün güvenlik başlıkları ve CSP, gzip, istek boyutu ve kaynak denetimi, ayar belgelerinin
/// dosyaya yazılması, hesapsız kullanım ve eski veri klasörünün kayıt kayıt aktarılıp doğrulanması.</summary>
[Collection("db")]
public class WebTestleri(TestDb db) : IAsyncLifetime
{
    WebApplicationFactory<Program> f = null!;

    public async Task InitializeAsync()
    {
        await db.Sifirla();
        foreach (var d in Directory.GetFiles(db.Klasor)) if (Path.GetFileName(d) != "pairing.key") File.Delete(d);
        f = new WebApplicationFactory<Program>();
    }

    public async Task DisposeAsync() => await f.DisposeAsync();

    HttpClient Istemci(string? anahtar = TestDb.Anahtar)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), HandleCookies = true });
        if (anahtar is not null) c.DefaultRequestHeaders.Add("X-Deck-Token", anahtar);
        return c;
    }

    static async Task<JsonNode> Oku(HttpResponseMessage r, HttpStatusCode beklenen = HttpStatusCode.OK)
    {
        var metin = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == beklenen, $"{r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {(int)r.StatusCode} [{metin}]");
        return JsonNode.Parse(metin)!;
    }
    static async Task<JsonNode> Al(HttpClient c, string yol, HttpStatusCode b = HttpStatusCode.OK) => await Oku(await c.GetAsync(yol), b);
    static async Task<JsonNode> Gonder(HttpClient c, string yol, object govde, HttpStatusCode b = HttpStatusCode.OK) => await Oku(await c.PostAsJsonAsync(yol, govde), b);
    static JsonNode Belge(string ad) => Veri.OkuSaglam("belgeler.json")!["belgeler"]![ad]!;

    [Fact]
    public async Task Eslestirme_anahtari_zorunlu()
    {
        await Al(Istemci(null), "/api/status", HttpStatusCode.Unauthorized);
        await Al(Istemci("yanlis"), "/api/status", HttpStatusCode.Unauthorized);
        foreach (var y2 in new[] { "/API/pair", "/Api/status", "/API/hesap/durum" }) await Al(Istemci(null), y2, HttpStatusCode.Unauthorized);   // yol büyük harfle de korunur
        var e = await Gonder(Istemci(null), "/api/scan-stop", new { }, HttpStatusCode.Unauthorized);
        Assert.Equal("Eşleştirme gerekli", J.S(e["error"]));
        var s = await Al(Istemci(), "/api/status");
        Assert.Equal(Environment.ProcessId, (int)J.Sayi(s["serverPid"])!);
        Assert.NotNull(s["modules"]);
        // Arayüz dosyaları anahtarsız açılır (anahtar adres çubuğundaki #token ile gelir).
        var r = await Istemci(null).GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("text/html", r.Content.Headers.ContentType!.ToString());
        // Gizlilik ve yasal sayfası da anahtarsız açılır.
        var y = await Istemci(null).GetStringAsync("/yasal.html");
        Assert.Contains("/yasal.js", y);
        Assert.Equal(HttpStatusCode.OK, (await Istemci(null).GetAsync("/yasal.js")).StatusCode);
    }

    [Fact]
    public async Task Eslestirme_anahtari_yenilenince_eskisi_gecmez()
    {
        try
        {
            var yeni = J.S((await Gonder(Istemci(), "/api/pair-yenile", new { }))["token"])!;
            Assert.NotEqual(TestDb.Anahtar, yeni); Assert.Equal(yeni, File.ReadAllText(Veri.Yol("pairing.key")));
            await Al(Istemci(), "/api/status", HttpStatusCode.Unauthorized);
            Assert.DoesNotContain(TestDb.Anahtar, (await Al(Istemci(yeni), "/api/pair")).ToJsonString());
        }
        finally { File.WriteAllText(Veri.Yol("pairing.key"), TestDb.Anahtar); Uclar.AnahtarHazirla(); }
    }

    [Fact]
    public async Task Ozgun_guvenlik_basliklari_ve_gzip()
    {
        var c = Istemci();
        var r = await c.GetAsync("/app.js");
        Assert.Equal("default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; object-src 'none'",
                     r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("no-store", r.Headers.CacheControl!.ToString());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
        var istek = new HttpRequestMessage(HttpMethod.Get, "/app.js"); istek.Headers.AcceptEncoding.ParseAdd("gzip");
        var z = await c.SendAsync(istek);
        Assert.Contains("gzip", z.Content.Headers.ContentEncoding);
        var kucuk = new HttpRequestMessage(HttpMethod.Get, "/api/destek/guncelleme"); kucuk.Headers.AcceptEncoding.ParseAdd("gzip");
        Assert.Empty((await c.SendAsync(kucuk)).Content.Headers.ContentEncoding);
        await Al(c, "/ui/yok.js", HttpStatusCode.NotFound);
        await Al(c, "/assets/prompts/..%2Fapp.js", HttpStatusCode.NotFound);
        foreach (var g in Directory.GetFiles(Path.Combine(Veri.Uygulama, "kaynaklar", "assets", "gorsel"), "*.svg"))
        {
            var s = await c.GetAsync("/assets/gorsel/" + Path.GetFileName(g));
            Assert.Equal((HttpStatusCode.OK, "image/svg+xml"), (s.StatusCode, s.Content.Headers.ContentType?.MediaType));
        }
        await Al(c, "/assets/gorsel/..%2Ficon.svg", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Kapatma_secimi_sorar_ve_hatirlar()
    {
        var c = Istemci();
        foreach (var s in new[] { "quit", "background", "ask" }) Assert.Equal(s, J.S((await Gonder(c, "/api/desktop-settings", new { closeAction = s }))["closeAction"]));
        await Gonder(c, "/api/desktop-settings", new { closeAction = "baska" }, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Istek_boyutu_nesne_ve_kaynak_denetimi()
    {
        var c = Istemci();
        var buyuk = new StringContent("{\"id\":\"" + new string('a', 20000) + "\"}", Encoding.UTF8, "application/json");
        Assert.Equal("Geçersiz istek boyutu", J.S((await Oku(await c.PostAsync("/api/launch", buyuk), HttpStatusCode.BadRequest))["error"]));
        Assert.Equal("İstek bir nesne olmalı", J.S((await Oku(await c.PostAsync("/api/launch", new StringContent("[1]", Encoding.UTF8, "application/json")), HttpStatusCode.BadRequest))["error"]));
        Assert.Equal("'id'", J.S((await Gonder(c, "/api/launch", new { }, HttpStatusCode.BadRequest))["error"]));
        var yabanci = new HttpRequestMessage(HttpMethod.Post, "/api/scan-stop") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        yabanci.Headers.Add("Origin", "http://kotu.example");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.SendAsync(yabanci)).StatusCode);
        await Gonder(c, "/api/yok", new { }, HttpStatusCode.NotFound);
        await Gonder(c, "/api/sensors", new { }, HttpStatusCode.Gone);
    }

    [Fact]
    public async Task Masa_araclari_dosyaya_yazilir_ve_denetlenir()
    {
        var c = Istemci();
        await Gonder(c, "/api/widgets", new { action = "note", text = "Oyun notum · ğüşiöç" });
        var s = await Gonder(c, "/api/widgets", new { action = "task-add", text = "Kayıtları yedekle" });
        var gorev = J.S(s["tasks"]![0]!["id"]);
        await Gonder(c, "/api/widgets", new { action = "task-toggle", id = gorev });
        var veri = Belge("masa");
        Assert.Equal("Oyun notum · ğüşiöç", J.S(veri["note"]));
        Assert.True(J.Dogru(veri["tasks"]![0]!["done"]));
        Assert.Empty(await db.Sorgu("SELECT ad FROM deck.belgeler"));   // eski veritabanına yazılmaz
        foreach (var hatali in new object[] { new { action = "note", text = new string('a', 12001) }, new { action = "focus-start", minutes = true }, new { action = "focus-start", minutes = 181 }, new { action = "bilinmez" } })
            await Gonder(c, "/api/widgets", hatali, HttpStatusCode.BadRequest);
        await Gonder(c, "/api/widgets", new { action = "profile-import", profile = new { view = new { }, modules = new { }, command = "cmd.exe" } }, HttpStatusCode.BadRequest);
        // Yeniden başlatma sonrası (yeni süreç gibi) bellek dosyadan yüklenir.
        await f.DisposeAsync(); TestDb.KopyaKapansin(); f = new WebApplicationFactory<Program>();
        var y = await Al(Istemci(), "/api/widgets");
        Assert.Equal("Oyun notum · ğüşiöç", J.S(y["note"]));
    }

    [Fact]
    public async Task Ayarlar_ve_oyuncu_araclari()
    {
        var c = Istemci();
        await Gonder(c, "/api/config", new { modules = new { zzz = true } }, HttpStatusCode.BadRequest);
        var a = await Gonder(c, "/api/config", new { modules = new { mixer = true }, pausedModules = new[] { "fps" } });
        Assert.True(J.Dogru(a["modules"]!["mixer"])); Assert.Equal("fps", J.S(a["pausedModules"]![0]));
        Assert.True(J.Dogru((Belge("ayarlar"))["modules"]!["mixer"]));
        await Gonder(c, "/api/player-tools", new { tariff = 2.5, holdSeconds = 30 });
        await Gonder(c, "/api/player-tools", new { tariff = 5000 }, HttpStatusCode.BadRequest);
        await Gonder(c, "/api/player-tools", new { command = "x" }, HttpStatusCode.BadRequest);
        var o = Belge("oyuncu");
        Assert.Equal(2.5, J.Sayi(o["tariff"])); Assert.Equal(30, J.Sayi(o["holdSeconds"]));
        await Gonder(c, "/api/vault", new { action = "suggest" }, HttpStatusCode.BadRequest); // kasa modülü kapalı
        await Gonder(c, "/api/lighting", new { color = "red" }, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Oyun_modu_profilleri_ve_kisayollar_denetlenir()
    {
        var c = Istemci();
        // Yalnız ayarlar: "active" gönderilmez (gerçek güç planına dokunmasın).
        var g = await Gonder(c, "/api/game-mode", new { closeList = new[] { "Chrome.exe", "discord", "chrome" }, profiles = new Dictionary<string, object> { ["VALORANT-Win64-Shipping.exe"] = new { volume = 40, muteOthers = true, allowAudio = new[] { "Discord" }, powerPlan = (bool?)null } } });
        Assert.Equal(["chrome", "discord"], J.Metinler(g["settings"]!["closeList"]).ToArray());
        var p = g["settings"]!["profiles"]!["valorant-win64-shipping"]!;
        Assert.Equal(40, J.Sayi(p["volume"])); Assert.True(J.Dogru(p["muteOthers"])); Assert.Equal("discord", J.S(p["allowAudio"]![0]));
        Assert.False(J.Dogru(g["active"]));
        await Gonder(c, "/api/game-mode", new { closeList = new[] { "a/b" } }, HttpStatusCode.BadRequest);
        await Gonder(c, "/api/game-mode", new { profiles = new Dictionary<string, object> { ["x"] = new { volume = 200 } } }, HttpStatusCode.BadRequest);
        await Gonder(c, "/api/game-mode", new { profiles = new Dictionary<string, object> { ["x"] = new { bilinmeyen = 1 } } }, HttpStatusCode.BadRequest);
        Assert.Equal("discord", J.S((Belge("masaustu"))["gameMode"]!["closeList"]![1]));

        var h = (await Al(c, "/api/status"))["hotkeys"]!;
        Assert.Equal(0x47, J.Sayi(h["gameMode"]!["key"])); Assert.Equal(3, J.Sayi(h["gameMode"]!["modifiers"]));
        await Gonder(c, "/api/hotkeys", new { focus = new { modifiers = 3, key = 0x47 } }, HttpStatusCode.BadRequest); // gameMode ile aynı
        await Gonder(c, "/api/hotkeys", new { focus = new { modifiers = 0 } }, HttpStatusCode.BadRequest);
        await Gonder(c, "/api/hotkeys", new { focus = new { key = 0x11 } }, HttpStatusCode.BadRequest);
        var y = await Gonder(c, "/api/hotkeys", new { focus = new { modifiers = 6, key = 0x70 }, quickPanel = new { enabled = false } });
        Assert.Equal(0x70, J.Sayi(y["focus"]!["key"])); Assert.False(J.Dogru(y["quickPanel"]!["enabled"]));
        Assert.Equal(6, J.Sayi((Belge("masaustu"))["hotkeys"]!["focus"]!["modifiers"]));
        Assert.True((await Al(c, "/api/status"))["focus"] is JsonObject);
    }

    [Fact]
    public async Task Hesapsiz_kullanim_ve_hata_bildirimi()
    {
        var c = Istemci();
        var d = await Al(c, "/api/hesap/durum");
        Assert.False(J.Dogru(d["required"])); Assert.Equal("tabletdeck", J.S(d["app"]));
        var k = await Al(c, "/api/destek/kategoriler");
        Assert.Contains("Öneri", J.Metinler(k["categories"]));
        var r = await Gonder(c, "/api/destek/bildir", new { category = "Öneri", title = "Deneme", description = "Açıklama" });
        Assert.True(File.Exists(Path.Combine(db.Klasor, J.S(r["file"])!)));
        Assert.Contains(await db.Sorgu("SELECT olay FROM kimlik.denetim"), x => x.Metin("olay") == "hata_bildirimi");
        await Gonder(c, "/api/destek/guncelleme/kur", new { }, HttpStatusCode.BadRequest);   // önce indirilmeli
        // GitHub'a ulaşılamıyorsa program etkilenmez: sürüm yine yazar, yeni sürüm yok sayılır
        var g = await Al(c, "/api/destek/guncelleme"); Assert.Contains("ulaşılamadı", J.S(g["error"])); Assert.Null(g["update"]); Assert.False(J.Dogru(g["app"]!["checked"]));
        Assert.Equal(Uclar.Surum, J.S((await Al(c, "/api/status"))["appUpdate"]!["current"]));
        await Gonder(c, "/api/destek/guncelleme/indir", new { }, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Hesap_kisisellestirmesi_kaydedilir_ve_yalniz_sahibine_gorunur()
    {
        var a = Istemci();
        await Al(a, "/api/hesap/veri", HttpStatusCode.Unauthorized);                       // girişsiz yok
        await Al(Istemci(null), "/api/hesap/veri", HttpStatusCode.Unauthorized);           // eşleştirme anahtarı da gerekli
        await Gonder(a, "/api/hesap/kayit", new { username = "ali", name = "Ali", password = "Mavi-Kapi-7-Bulut" }, HttpStatusCode.BadRequest);   // yasal onay yok
        Assert.Equal("etkin", J.S((await Gonder(a, "/api/hesap/kayit", new { username = "ali", name = "Ali", password = "Mavi-Kapi-7-Bulut", consent = Uclar.YasalSurum }))["status"]));
        Assert.Null((await Al(a, "/api/hesap/veri"))["data"]);

        var veri = new { view = new { theme = "light", accent = "rose" }, slots = new[] { "steam" }, note = "Not", tasks = new[] { new { id = "1", text = "İş", done = false } },
                         modules = new { mixer = true }, apps = new[] { "x" } };   // modules/apps hesaba alınmaz
        Assert.True(J.Dogru((await Gonder(a, "/api/hesap/veri", new { data = veri }))["changed"]));
        Assert.False(J.Dogru((await Gonder(a, "/api/hesap/veri", new { data = veri }))["changed"]));
        var g = await Al(a, "/api/hesap/veri");
        Assert.Equal("light", J.S(g["data"]!["view"]!["theme"]));
        Assert.Null(g["data"]!["modules"]); Assert.Null(g["data"]!["apps"]);
        Assert.NotEqual("Not", J.S((await Al(a, "/api/widgets"))["note"]));                // panel belgeleri değişmedi
        await Gonder(a, "/api/hesap/veri", new { data = "metin" }, HttpStatusCode.BadRequest);
        await Gonder(a, "/api/hesap/veri", new { data = new { note = new string('a', 300_000) } }, HttpStatusCode.BadRequest);

        // İki cihaz: eskisini bilen cihaz yenisini ezemez
        var hash = J.S(g["hash"]); var y1 = await Gonder(a, "/api/hesap/veri", new { data = new { note = "PC" }, knownHash = hash });
        await Gonder(a, "/api/hesap/veri", new { data = new { note = "iPad" }, knownHash = hash }, HttpStatusCode.Conflict);
        await Gonder(a, "/api/hesap/veri", new { data = new { note = "iPad" }, knownHash = (string?)null }, HttpStatusCode.Conflict);
        Assert.False(J.Dogru((await Gonder(a, "/api/hesap/veri", new { data = new { note = "PC" }, knownHash = hash }))["changed"]));   // aynı içerik çakışma değildir
        Assert.Equal("PC", J.S((await Al(a, "/api/hesap/veri"))["data"]!["note"]));
        await Gonder(a, "/api/hesap/veri", new { data = new { note = "iPad" }, knownHash = J.S(y1["hash"]) });

        // İkinci kişi onaysız, hemen kullanıcı olarak açılır; kendi (boş) kaydını görür.
        var b = Istemci();
        Assert.Equal("etkin", J.S((await Gonder(b, "/api/hesap/kayit", new { username = "ayse", name = "Ayşe", password = "Mavi-Kapi-7-Bulut", consent = Uclar.YasalSurum }))["status"]));
        await Gonder(b, "/api/hesap/giris", new { username = "ayse", password = "Mavi-Kapi-7-Bulut", remember = true });
        Assert.Null((await Al(b, "/api/hesap/veri"))["data"]);
        await Gonder(b, "/api/hesap/veri", new { data = new { note = "Ayşe" }, knownHash = (string?)null });

        // Sil yalnız kendi satırını siler; yanlış parolayla hesap kapanmaz, doğru parolayla kapanır ve kaydı silinir.
        await Gonder(a, "/api/hesap/veri/sil", new { });
        Assert.Null((await Al(a, "/api/hesap/veri"))["data"]);
        Assert.Equal("Ayşe", J.S((await Al(b, "/api/hesap/veri"))["data"]!["note"]));
        await Gonder(b, "/api/hesap/veri/hesabi-kapat", new { password = "yanlis-parola-123" }, HttpStatusCode.BadRequest);
        await Gonder(b, "/api/hesap/veri/hesabi-kapat", new { password = "Mavi-Kapi-7-Bulut" });
        Assert.Null(HesapVerisi.Kayit("ayse")); Assert.Empty(await db.Sorgu("SELECT hesap_id FROM deck.hesap_verisi"));
        await Al(b, "/api/hesap/veri", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Eski_veri_klasoru_aktarilir_ve_dogrulanir()
    {
        var eski = Path.Combine(db.Klasor, "eski-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(eski);
        File.WriteAllText(Path.Combine(eski, "settings.json"), "﻿{\n  \"slots\": [\"a\"],\n  \"onboardingComplete\": true,\n  \"modules\": {\"mixer\": false, \"fps\": true},\n  \"performance\": {\"economical\": true},\n  \"fpsIdentity\": {\"pid\": 9, \"created\": 1764000000.25}\n}");
        File.WriteAllText(Path.Combine(eski, "desk-widgets.json"), "{\"version\": 2, \"note\": \"çğ\", \"tasks\": [{\"id\": \"x\", \"text\": \"t\", \"done\": false}]}");
        File.WriteAllText(Path.Combine(eski, "player-tools.json"), "{\"tariff\": 0, \"energy\": {\"day\": \"2026-12-01\", \"kwh\": 0.000123, \"seconds\": 10.5}}");
        File.WriteAllText(Path.Combine(eski, "catalog.json"), "[]");
        var a = new Aktarim(); var cikti = new StringWriter(); await new Depo(f.Services.GetRequiredService<DeckKimlik>()).YukleAsync(); foreach (var ad in Directory.GetFiles(db.Klasor, "belgeler*")) File.Delete(ad);
        await new Depo(f.Services.GetRequiredService<DeckKimlik>()).YukleAsync();   // --aktar gibi: ayarı olmayan yeni depo
        a.Aktar(eski, cikti, yedekle: false);
        Assert.True(a.Dogrula(eski, cikti), cikti.ToString());
        Assert.Equal(3, Depo.Adlar.Count(Depo.Ana.Var));
        // İkinci aktarım kullanılmış ayarın üzerine yazmaz; doğrulama farkı bildirir.
        var m = Depo.Ana.Nesne("masa"); m["note"] = "değişti"; Depo.Ana.Kaydet("masa", m); a.Aktar(eski, cikti, yedekle: false); Assert.Equal("değişti", J.S(Belge("masa")["note"]));
        var c2 = new StringWriter();
        Assert.False(a.Dogrula(eski, c2));
        Assert.Contains("FARK: masa $.note", c2.ToString());
        // Zip yedeğinden de doğrulanabilir.
        var zip = Aktarim.Yedekle(eski, new StringWriter());
        try
        {
            var w = new StringWriter(); a.Dogrula(zip, w);
            Assert.Contains("FARK: masa $.note", w.ToString()); Assert.Contains("ayarlar: aynı", w.ToString());
        }
        finally { File.Delete(zip); }
    }
}
