using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace Alachem.TabletDeck.Testler;

/// <summary>Hesap kuralları: son yönetici, eşzamanlı parola denemesi, düzey koruması, denetim yetkisi, kurulumun çalışan rolü bozmaması, eski ayar adları.</summary>
[Collection("db")]
public class KimlikTestleri(TestDb db) : IDisposable
{
    // Her Veritabani kendi havuzudur; açık kalırsa rolün 20 bağlantı sınırı sonraki testlerde dolar.
    readonly List<Veritabani> havuzlar = [];
    public void Dispose() => havuzlar.ForEach(v => v.Dispose());

    const string P = "Mavi-Kapi-7-Bulut";
    /// <summary>Her çağrı ayrı kapıdır: veritabanı kilidi tek başına denenir.</summary>
    DeckKimlik Yeni() { var v = new Veritabani(DeckOrtam.Dsn(db.Ad)); havuzlar.Add(v); return new(v, Uclar.YasalSurum); }
    async Task<Hesap> Ac(DeckKimlik k, string ad, bool yonetici)
    {
        await k.KayitAsync(ad, "Deneme " + ad, P);
        if (yonetici) await db.Super("UPDATE kimlik.hesaplar SET duzey='yonetici' WHERE kullanici_adi=$1", ad);
        return await k.OturumAsync(await k.GirisAsync(ad, P));
    }
    async Task<long> Say(string sql, params object?[] p) => Convert.ToInt64((await db.Sorgu(sql, p)).Single()["n"]);
    Task<long> Yonetici() => Say("SELECT count(*) n FROM kimlik.hesaplar WHERE duzey='yonetici' AND durum='etkin'");
    static async Task<bool> Oldu(Task t) { try { await t; return true; } catch (Exception e) when (e is KimlikHatasi or Yetkisiz or Cakisma) { return false; } }

    [Fact]
    public async Task Ayni_anda_kapatilan_iki_yoneticiden_biri_kalir()
    {
        await db.Sifirla(); var k1 = Yeni(); var k2 = Yeni();
        var a = await Ac(k1, "ayse", true); var b = await Ac(k1, "burak", true);
        for (var i = 0; i < 15; i++)
        {
            // Birbirini kapatma
            var s = await Task.WhenAll(Oldu(k1.HesapKararAsync(a, b.Id, "kapali")), Oldu(k2.HesapKararAsync(b, a.Id, "kapali")));
            Assert.Single(s, x => x); Assert.Equal(1, await Yonetici());
            await db.Super("UPDATE kimlik.hesaplar SET durum='etkin'");
            // Kendi hesabını kapatma
            s = await Task.WhenAll(Oldu(k1.HesabimiKapatAsync(a, P)), Oldu(k2.HesabimiKapatAsync(b, P)));
            Assert.Single(s, x => x); Assert.Equal(1, await Yonetici());
            await db.Super("UPDATE kimlik.hesaplar SET durum='etkin'");
        }
    }

    [Fact]
    public async Task Eszamanli_denemeler_siniri_asamaz()
    {
        await db.Sifirla(); var k = Yeni(); await Ac(k, "ayse", true);
        // Aynı hesap, 16 ayrı cihaz, aynı an
        var s = await Task.WhenAll(Enumerable.Range(1, 16).Select(i => Oldu(k.GirisAsync("ayse", "yanlis-parola", IPAddress.Parse("10.0.0." + i)))));
        Assert.DoesNotContain(true, s);
        Assert.Equal(5, await Say("SELECT count(*) n FROM kimlik.giris_denemeleri WHERE NOT basarili"));
        await Assert.ThrowsAsync<Yetkisiz>(() => k.GirisAsync("ayse", P));
    }

    [Fact]
    public async Task Parola_degistirirken_yanlis_eski_parola_da_sayilir()
    {
        await db.Sifirla(); var k = Yeni(); await k.KayitAsync("ayse", "Ayşe", P);
        var anahtar = await k.GirisAsync("ayse", P); var h = await k.OturumAsync(anahtar);
        for (var i = 0; i < 5; i++) await Assert.ThrowsAsync<KimlikHatasi>(() => k.ParolaDegistirAsync(h, anahtar, "yanlis", "Yeni-Parola-52!"));
        await Assert.ThrowsAsync<Yetkisiz>(() => k.ParolaDegistirAsync(h, anahtar, P, "Yeni-Parola-52!"));
        await db.Super("DELETE FROM kimlik.giris_denemeleri");
        await k.ParolaDegistirAsync(h, anahtar, P, "Yeni-Parola-52!");
        await k.GirisAsync("ayse", "Yeni-Parola-52!");
    }

    [Fact]
    public async Task Yonetici_olmayan_karar_veremez_duzey_bu_uygulamadan_degismez()
    {
        await db.Sifirla(); var k = Yeni(); var y = await Ac(k, "ayse", true); var u = await Ac(k, "burak", false);
        await Assert.ThrowsAnyAsync<Exception>(() => k.HesapKararAsync(u, y.Id, "kapali"));
        // Yetkisi istek sürerken alınan eski oturum da karar veremez
        await db.Super("UPDATE kimlik.hesaplar SET duzey='kullanici' WHERE id=$1", y.Id);
        await Assert.ThrowsAsync<Yetkisiz>(() => k.HesapKararAsync(y, u.Id, "kapali"));
        await db.Super("UPDATE kimlik.hesaplar SET duzey='yonetici' WHERE id=$1", y.Id);

        await using var f = new WebApplicationFactory<Program>();
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), HandleCookies = true });
        c.DefaultRequestHeaders.Add("X-Deck-Token", TestDb.Anahtar);
        var r = await c.PostAsJsonAsync("/api/hesap/giris", new { username = "ayse", password = P });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("tabletdeck_oturum=", r.Headers.GetValues("Set-Cookie").Single());   // ad değişirse açık oturumlar düşer
        r = await c.PostAsJsonAsync("/api/hesap/hesaplar/" + y.Id, new { level = "kullanici" });
        Assert.False(r.IsSuccessStatusCode); Assert.Equal(1, await Yonetici());
    }

    [Fact]
    public async Task Uygulama_rolu_denetimi_degistiremez_havuz_rol_sinirinin_altinda()
    {
        await db.Sifirla(); var k = Yeni(); await Ac(k, "ayse", true);
        await using var c = await k.AcAsync();
        foreach (var sql in new[] { "DELETE FROM kimlik.denetim", "UPDATE kimlik.denetim SET olay='x'", "TRUNCATE deck.belgeler", "TRUNCATE kimlik.hesaplar CASCADE" })
            Assert.Equal("42501", (await Assert.ThrowsAsync<PostgresException>(() => c.CalistirAsync(sql))).SqlState);
        Assert.True(new NpgsqlConnectionStringBuilder(DeckOrtam.Dsn()).MaxPoolSize < await Say("SELECT rolconnlimit n FROM pg_roles WHERE rolname='app_tabletdeck'"));
    }

    [Fact]
    public async Task Kurulum_kayitsiz_rolun_parolasini_degistirmez_eski_adlar_okunur()
    {
        await db.Sifirla(); var adres = DeckOrtam.Adres()!; var dsn = DeckOrtam.Dsn(db.Ad) + ";Pooling=false";
        string[] adlar = ["TABLETDECK_ENV", "KISISEL_ENV", "TABLETDECK_DB", "KISISEL_DB_TABLETDECK"];
        var once = adlar.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (var a in adlar) Environment.SetEnvironmentVariable(a, null);
            var yeni = Path.Combine(db.Klasor, "bos.env"); Environment.SetEnvironmentVariable("TABLETDECK_ENV", yeni);
            Assert.Null(DeckOrtam.Adres());   // yol açıkça verildi: kurulu sistemin dosyasına bakılmaz
            var h = await Assert.ThrowsAsync<InvalidOperationException>(() => DeckGecis.KurAsync(db.Ad));
            Assert.Contains("--parola-yenile", h.Message); Assert.False(File.Exists(yeni));
            await using (var c = new NpgsqlConnection(dsn)) await c.OpenAsync();   // eski parola hâlâ geçerli

            // Eski kurulumun dosyası, eski anahtar adıyla
            var eski = Path.Combine(db.Klasor, "kisisel.env"); File.WriteAllLines(eski, ["KISISEL_DB_MISSINGBRICK=postgresql://x:y@localhost:1/z", "KISISEL_DB_TABLETDECK=" + adres]);
            Environment.SetEnvironmentVariable("TABLETDECK_ENV", null); Environment.SetEnvironmentVariable("KISISEL_ENV", eski);
            var icerik = File.ReadAllText(eski);
            Assert.Equal(adres, DeckOrtam.Adres()); Assert.Empty(await DeckGecis.KurAsync(db.Ad)); Assert.Equal(icerik, File.ReadAllText(eski));
        }
        finally { for (var i = 0; i < adlar.Length; i++) Environment.SetEnvironmentVariable(adlar[i], once[i]); }
    }
}
