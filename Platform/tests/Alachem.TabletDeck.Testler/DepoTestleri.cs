using System.Text.Json.Nodes;

namespace Alachem.TabletDeck.Testler;

/// <summary>Ayarların dosyası: 1.0.1'in PostgreSQL'inden tek seferlik geçiş, ulaşılamayan veritabanı, bozuk dosya, aynı anda yazma.</summary>
[Collection("db")]
public class DepoTestleri(TestDb db) : IAsyncLifetime
{
    static DeckKimlik Kimlik(Func<string> dsn) => new(new Veritabani(dsn), Uclar.YasalSurum);
    DeckKimlik Acik => Kimlik(() => DeckOrtam.Dsn(db.Ad));
    static DeckKimlik Yok => Kimlik(() => throw new InvalidOperationException("kayıtlı değil"));
    static JsonObject Json(string m) => (JsonObject)JsonNode.Parse(m)!;

    public async Task InitializeAsync()
    {
        await db.Sifirla(); Veri.Hazirla(); foreach (var d in Directory.GetFiles(db.Klasor)) if (Path.GetFileName(d) != "pairing.key") File.Delete(d);
        if (Directory.Exists(Path.Combine(db.Klasor, "yedek"))) Directory.Delete(Path.Combine(db.Klasor, "yedek"), true);
    }
    public Task DisposeAsync() { Depo.Yenilendi = null; Depo.Elle.Value = false; return Task.CompletedTask; }

    async Task EskiKur()
    {
        await db.Super("INSERT INTO deck.belgeler(ad, veri) VALUES ('masa', '{\"note\":\"eski not\",\"tasks\":[{\"id\":\"1\"}],\"view\":{\"theme\":\"dark\",\"accent\":\"rose\"}}'), ('oyuncu', '{\"tariff\":2.5}')");
        await db.Super("INSERT INTO kimlik.hesaplar(kullanici_adi, ad, parola_ozet, duzey, durum) VALUES ('ayse', 'Ayşe', 'x', 'kullanici', 'etkin')");
        await db.Super("INSERT INTO deck.hesap_verisi(hesap_id, icerik, ozet, bayt) SELECT id, '{\"note\":\"hesap notu\"}', repeat('a', 64), 10 FROM kimlik.hesaplar");
    }
    /// <summary>Eski veritabanının tamamı: geçişten sonra satır satır aynı kalmalı.</summary>
    async Task<string> Eskisi() => string.Join('\n', (await db.Sorgu("SELECT row_to_json(b)::text x FROM deck.belgeler b UNION ALL SELECT row_to_json(v)::text FROM deck.hesap_verisi v UNION ALL SELECT row_to_json(h)::text FROM kimlik.hesaplar h UNION ALL SELECT row_to_json(d)::text FROM kimlik.denetim d ORDER BY 1")).Select(x => x.Metin("x")));

    [Fact]
    public async Task Eski_veritabani_bir_kez_alinir_orada_hicbir_sey_degismez()
    {
        await EskiKur(); var once = await Eskisi();
        var d = new Depo(Acik, false); await d.YukleAsync(); Assert.True(d.Gecti); Assert.False(d.Eksik);
        Assert.Equal("eski not", J.S(d.Nesne("masa")["note"])); Assert.Equal(2.5, J.Sayi(d.Nesne("oyuncu")["tariff"])); Assert.Equal("hesap notu", J.S(HesapVerisi.Kayit("ayse")!["veri"]!["note"]));
        d.Kaydet("masa", Json("""{"note":"yeni"}""")); Assert.Equal(once, await Eskisi()); Assert.False(Directory.Exists(Path.Combine(db.Klasor, "yedek")));
        // İkinci açılış veritabanına bakmaz: orada sonradan değişen satır gelmez
        await db.Super("UPDATE deck.belgeler SET veri='{\"note\":\"geç kalan\"}'");
        d = new Depo(Acik, false); await d.YukleAsync(); await d.GecAsync(); Assert.Equal("yeni", J.S(d.Nesne("masa")["note"])); Assert.Equal(2.5, J.Sayi(d.Nesne("oyuncu")["tariff"]));
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task Veritabanina_ulasilamazsa_bos_acilir_sonra_alinir_kullanicinin_ayari_ezilmez(bool yenidenAcildi)
    {
        await EskiKur(); var hazir = false; var gec = Kimlik(() => hazir ? DeckOrtam.Dsn(db.Ad) : throw new InvalidOperationException("kayıtlı değil"));
        var d = new Depo(gec, false); await d.YukleAsync(); Assert.True(d.Eksik); Assert.False(d.Gecti); Assert.False(d.Var("masa"));
        // Program varsayılanla başlar ve kendisi de yazar; kullanıcı yalnız notu değiştirir
        d.Baslangic("masa", Json("""{"note":"","tasks":[],"view":{"theme":"dark","accent":"blue"}}""")); d.Kaydet("oyuncu", Json("""{"tariff":0}"""));
        Depo.Elle.Value = true; d.Kaydet("masa", Json("""{"note":"benim","tasks":[],"view":{"theme":"light","accent":"blue"}}""")); Depo.Elle.Value = false;
        Assert.False(await d.GecAsync()); Assert.False(d.Gecti);
        if (yenidenAcildi) { d = new Depo(gec, false); await d.YukleAsync(); Assert.Equal("benim", J.S(d.Nesne("masa")["note"])); }
        hazir = true; var haber = 0; Depo.Yenilendi = () => haber++; Assert.True(await d.GecAsync()); Assert.Equal(1, haber);
        d.Kaydet("oyuncu", Json("""{"tariff":0}"""));   // eskisini belleğinde tutan parça yenisini okumadan ezemez
        var m = d.Nesne("masa"); Assert.Equal(("benim", "light", "rose", 1), (J.S(m["note"]), J.S(m["view"]!["theme"]), J.S(m["view"]!["accent"]), m["tasks"]!.AsArray().Count)); Assert.Equal(2.5, J.Sayi(d.Nesne("oyuncu")["tariff"]));
        // Eskinin tamamı yerel yedeklerde de durur; istenirse dönülür
        var y = SunucuYedek.Coz(File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(db.Klasor, "yedek"))))); Assert.Equal("eski not", J.S(y["belgeler"]!["masa"]!["note"]));
        d = new Depo(Yok, false); await d.YukleAsync(); Assert.True(d.Gecti); Assert.Equal("benim", J.S(d.Nesne("masa")["note"]));
    }

    [Fact]
    public async Task Onceki_surumun_kopyasi_alinir_bekleyen_degisiklik_kaybolmaz()
    {
        await EskiKur(); Veri.Yaz("belgeler-yerel.json", Json("""{"eksik":false,"belgeler":{"masa":{"note":"bekleyen"},"oyuncu":{"tariff":1}},"bekleyen":["masa"]}"""));
        var d = new Depo(Acik, false); await d.YukleAsync(); Assert.False(d.Eksik); Assert.False(d.Gecti); Assert.Equal("bekleyen", J.S(d.Nesne("masa")["note"]));
        Assert.True(await d.GecAsync()); Assert.Equal("bekleyen", J.S(d.Nesne("masa")["note"])); Assert.Single(d.Nesne("masa")["tasks"]!.AsArray()); Assert.Equal(2.5, J.Sayi(d.Nesne("oyuncu")["tariff"]));
    }

    [Fact]
    public async Task Bozuk_dosyada_son_saglam_kopya_acilir()
    {
        var d = new Depo(Yok, false); await d.YukleAsync(); d.Kaydet("masa", Json("""{"a":1}""")); d.Kaydet("masa", Json("""{"a":2}"""));
        File.WriteAllText(Veri.Yol("belgeler.json"), "{\"belgeler\":{\"ma"); d = new Depo(Yok, false); await d.YukleAsync();
        Assert.Equal(1, J.Sayi(d.Nesne("masa")["a"])); Assert.True(File.Exists(Veri.Yol("belgeler.json.bozuk")));
        d.Kaydet("masa", Json("""{"a":3}""")); d = new Depo(Yok, false); await d.YukleAsync(); Assert.Equal(3, J.Sayi(d.Nesne("masa")["a"]));
        File.Delete(Veri.Yol("belgeler.json")); d = new Depo(Yok, false); await d.YukleAsync(); Assert.NotNull(J.Sayi(d.Nesne("masa")["a"]));   // değiştirme anında elektrik kesildi
    }

    [Fact]
    public async Task Ayni_anda_yazilan_belgeler_kaybolmaz()
    {
        var d = new Depo(Yok, false); await d.YukleAsync();
        await Task.WhenAll(Depo.Adlar.Select(ad => Task.Run(() => { for (var i = 1; i <= 15; i++) d.Kaydet(ad, new JsonObject { ["n"] = i }); })));
        d = new Depo(Yok, false); await d.YukleAsync(); foreach (var ad in Depo.Adlar) Assert.Equal(15, J.Sayi(d.Nesne(ad)["n"])); Assert.False(File.Exists(Veri.Yol("belgeler.json.tmp")));
    }
}
