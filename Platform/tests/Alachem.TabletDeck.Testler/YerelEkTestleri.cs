using System.Diagnostics;
using System.Formats.Tar;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Alachem.TabletDeck.Imza;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Alachem.TabletDeck.Testler;

/// <summary>Ortam değişkeni ve Depo.Ana süreç genelidir: öbür testlerle aynı anda çalışmaz.</summary>
[CollectionDefinition("yerel-ek", DisableParallelization = true)]
public sealed class YerelEkKoleksiyon;

/// <summary>Veritabanı istemez: ulaşılamayan sunucu, kilitli dosya, silinmiş arşiv ve paket.</summary>
[Collection("yerel-ek")]
public sealed class YerelEkTestleri : IDisposable
{
    readonly string klasor = Path.Combine(Path.GetTempPath(), "td-yerel-" + Guid.NewGuid().ToString("N")[..8]);
    readonly Dictionary<string, string?> eski = new[] { "TABLETDECK_DATA", "TABLETDECK_DB" }.ToDictionary(x => x, Environment.GetEnvironmentVariable);

    public YerelEkTestleri()
    {
        Environment.SetEnvironmentVariable("TABLETDECK_DATA", klasor);
        Environment.SetEnvironmentVariable("TABLETDECK_DB", "postgresql://deneme:deneme@127.0.0.2:1/deneme");   // kapalı uzak sunucu
        Veri.Hazirla();
    }
    public void Dispose()
    {
        foreach (var (ad, v) in eski) Environment.SetEnvironmentVariable(ad, v);
        try { Directory.Delete(klasor, true); } catch (IOException) { }
    }
    static DeckKimlik Kimlik(string dsn) => new(new Veritabani(dsn), Uclar.YasalSurum);

    [Fact]
    public async Task Yanit_vermeyen_eski_veritabani_ayar_okumayi_ve_yazmayi_dondurmaz()
    {
        using var sessiz = new TcpListener(IPAddress.Loopback, 0); sessiz.Start();   // bağlanır, hiç yanıt vermez
        Veri.Yaz("belgeler-yerel.json", new JsonObject { ["belgeler"] = new JsonObject { ["masa"] = new JsonObject { ["a"] = 1 } } });
        var d = new Depo(Kimlik($"Host=127.0.0.1;Port={((IPEndPoint)sessiz.LocalEndpoint).Port};Username=x;Password=x;Database=x;Timeout=3;Pooling=false"), false);
        var sure = Stopwatch.StartNew(); await d.YukleAsync(); var gec = Task.Run(d.GecAsync); await Task.Delay(300); Assert.False(gec.IsCompleted);
        Assert.Equal(1, (int)d.Nesne("masa")["a"]!); d.Kaydet("masa", new JsonObject { ["a"] = 2 }); Assert.True(sure.ElapsedMilliseconds < 1500, $"{sure.ElapsedMilliseconds} ms");
        Assert.False(await gec); Assert.False(d.Gecti);
    }

    /// <summary>Yeni bilgisayar: PostgreSQL yok, sunucu yok. Panel tam çalışır, ayar kalıcıdır, hesap ekranı hata vermez.</summary>
    [Fact]
    public async Task Postgresql_hic_yokken_tam_calisir_ayar_kalicidir()
    {
        foreach (var (ad, v) in new[] { ("TABLETDECK_NO_BROWSER", "1"), ("TABLETDECK_ISCISIZ", "1"), ("TABLETDECK_SKIP_AUTOSTART", "1"), ("TABLETDECK_DB", null), ("TABLETDECK_ENV", Path.Combine(klasor, "yok.env")) }) { eski.TryAdd(ad, Environment.GetEnvironmentVariable(ad)); Environment.SetEnvironmentVariable(ad, v); }
        await File.WriteAllTextAsync(Veri.Yol("pairing.key"), "anahtar"); Assert.Null(DeckOrtam.Adres());
        async Task<JsonNode> Oku(HttpClient c, string yol, object? g = null) { var r = g is null ? await c.GetAsync(yol) : await c.PostAsJsonAsync(yol, g); var m = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, yol + " " + m); return JsonNode.Parse(m)!; }
        for (var acilis = 0; acilis < 2; acilis++)
        {
            TestDb.KopyaKapansin(); await using var f = new WebApplicationFactory<Program>(); var c = f.CreateClient(new() { BaseAddress = new Uri("http://localhost") }); c.DefaultRequestHeaders.Add("X-Deck-Token", "anahtar");
            var h = await Oku(c, "/api/hesap/durum"); Assert.Null(h["me"]); Assert.False((bool)h["accounts"]!); foreach (var y in new[] { "/api/status", "/api/library", "/api/yedek" }) await Oku(c, y);
            if (acilis == 0) { Assert.False(J.Dogru((await Oku(c, "/api/library"))["config"]!["onboardingComplete"])); await Oku(c, "/api/widgets", new { action = "note", text = "kalıcı" }); await Oku(c, "/api/config", new { modules = new { mixer = true } }); }
            else { Assert.Equal("kalıcı", J.S((await Oku(c, "/api/widgets"))["note"])); Assert.True(J.Dogru((await Oku(c, "/api/library"))["config"]!["modules"]!["mixer"])); }
        }
    }

    [Fact]
    public async Task Okunmakta_olan_dosyaya_yazma_kaybolmaz()
    {
        Veri.Yaz("deneme.json", new JsonObject { ["a"] = 1 });
        var okuyan = new FileStream(Veri.Yol("deneme.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
        var birak = Task.Run(async () => { await Task.Delay(60); okuyan.Dispose(); });
        Veri.Yaz("deneme.json", new JsonObject { ["a"] = 2 }, kalici: true); await birak;
        Assert.Equal(2, (int)Veri.OkuNesne("deneme.json")["a"]!);
    }

    [Fact]
    public async Task Veritabani_yokken_program_acilir_hata_bildirimi_dosyaya_yazilir()
    {
        foreach (var (ad, v) in new[] { ("TABLETDECK_NO_BROWSER", "1"), ("TABLETDECK_ISCISIZ", "1"), ("TABLETDECK_SKIP_AUTOSTART", "1"), ("TABLETDECK_RAPOR_KLASORU", klasor), ("TABLETDECK_TASLAK_AC", "0") }) { eski.TryAdd(ad, Environment.GetEnvironmentVariable(ad)); Environment.SetEnvironmentVariable(ad, v); }
        await File.WriteAllTextAsync(Veri.Yol("pairing.key"), "anahtar");
        TestDb.KopyaKapansin(); await using var f = new WebApplicationFactory<Program>(); var c = f.CreateClient(new() { BaseAddress = new Uri("http://localhost") }); c.DefaultRequestHeaders.Add("X-Deck-Token", "anahtar"); c.DefaultRequestHeaders.Add("Cookie", DeckKimlik.Cerez + "=eski-oturum");
        async Task<(int, JsonNode)> Gonder(string yol, object g) { var r = await c.PostAsJsonAsync(yol, g); return ((int)r.StatusCode, JsonNode.Parse(await r.Content.ReadAsStringAsync())!); }
        var s = JsonNode.Parse(await c.GetStringAsync("/api/status"))!; Assert.False((bool)s["server"]!["connected"]!);
        var (kod, rapor) = await Gonder("/api/destek/bildir", new { category = "Öneri", title = "Veritabanı yok" }); Assert.Equal(200, kod); Assert.Contains("Veritabanı yok", await File.ReadAllTextAsync(Path.Combine(klasor, J.S(rapor["file"])!)));
        Assert.Equal(200, (await Gonder("/api/widgets", new { action = "note", text = "bekleyen" })).Item1);
        // Ulaşılamayan veritabanı bir kez beklenir, sonraki düğmeler hemen çalışır
        var sure = Stopwatch.StartNew(); for (var i = 0; i < 5; i++) await Gonder("/api/widgets", new { action = "note", text = "n" + i }); Assert.True(sure.ElapsedMilliseconds < 1500, $"{sure.ElapsedMilliseconds} ms");
        Assert.Equal("n4", J.S(JsonNode.Parse(await c.GetStringAsync("/api/widgets"))!["note"]));
        var h = await c.GetAsync("/api/hesap/durum"); Assert.Equal(503, (int)h.StatusCode);
    }

    [Fact]
    public void Geri_alinamayan_oyun_modu_ayari_notta_yazar()
    {
        _ = new Depo(Kimlik("Host=127.0.0.2;Port=1;Username=x;Password=x;Database=x;Timeout=2"));
        OyunModu.GeriYukle("gecersiz-plan", null, [], []); Assert.Contains("Geri alınamadı: güç planı", J.S(OyunModu.Anlik()["note"]));
        Assert.Equal("gecersiz-plan", J.S(Veri.OkuNesne("oyun-modu.json")["previousPlan"]));
    }

    [Fact]
    public void Arsivi_elle_silinmis_yedek_listeden_kaldirilir()
    {
        var d = new Depo(Kimlik("Host=127.0.0.2;Port=1;Username=x;Password=x;Database=x;Timeout=2")); var id = new string('a', 32);
        d.Kaydet("kasa", new JsonObject { ["folders"] = new JsonArray(), ["backups"] = new JsonArray(new JsonObject { ["id"] = id }) });
        Assert.Throws<DeckHatasi>(() => Kasa.Eylem(new JsonObject { ["action"] = "backup-remove", ["id"] = id }));   // onaysız olmaz
        Kasa.Eylem(new JsonObject { ["action"] = "backup-remove", ["id"] = id, ["confirm"] = true });
        Assert.Empty(d.Nesne("kasa")["backups"]!.AsArray());
    }

    [Fact]
    public async Task Inen_paket_silinmisse_yeniden_indirme_istenir()
    {
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256); var (anahtar, baslat) = (Guncelleme.Anahtar, Guncelleme.SahteBaslat); var basladi = false;
        try
        {
            Guncelleme.Sifirla(); Guncelleme.Anahtar = () => Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()); Guncelleme.SahteBaslat = _ => { basladi = true; return null; };
            byte[] exe = [1, 2, 3]; var ozet = Convert.ToHexStringLower(SHA256.HashData(exe)); const string ad = "TabletDeck-Kur-99.0.0.exe";
            var imza = Convert.ToBase64String(PaketImza.Imzala(k, PaketImza.Metin("99.0.0", ad, 3, ozet, "2026-12-30", ["x"])));
            var pc = new JsonObject { ["surum"] = "99.0.0", ["dosya"] = ad, ["boy"] = 3, ["sha256"] = ozet, ["tarih"] = "2026-12-30", ["notlar"] = new JsonArray("x"), ["imza"] = imza };
            using var ms = new MemoryStream();
            using (var t = new TarWriter(ms, TarEntryFormat.Ustar, true))
                foreach (var (n, b) in new[] { ("pc.json", Encoding.UTF8.GetBytes(pc.ToJsonString())), (ad, exe) }) t.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, n) { DataStream = new MemoryStream(b) });
            ms.Position = 0; await Guncelleme.DosyadanAsync(ms, default);
            File.Delete(Path.Combine(Guncelleme.Klasor, ad));
            Assert.Contains("Yeniden indir", Assert.Throws<DeckHatasi>(Guncelleme.Kur).Message);
            Assert.Contains("Önce güncellemeyi indir", Assert.Throws<DeckHatasi>(Guncelleme.Kur).Message); Assert.False(basladi);
        }
        finally { Guncelleme.Anahtar = anahtar; Guncelleme.SahteBaslat = baslat; Guncelleme.Sifirla(); }
    }
}
