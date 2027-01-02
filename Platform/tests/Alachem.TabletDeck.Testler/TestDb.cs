using Npgsql;

namespace Alachem.TabletDeck.Testler;

/// <summary>Test çalıştırması başına geçici `alachem_test_*` veritabanı (000_kimlik + tabletdeck geçişleri) ve geçici veri klasörü (TABLETDECK_DATA).
/// Canlı `tabletdeck` veritabanına ve %LOCALAPPDATA%\Alachem\Deck\Veriler'e dokunmaz; sonunda silinir.</summary>
public sealed class TestDb : IAsyncLifetime
{
    public const string Anahtar = "test-eslestirme-anahtari";
    /// <summary>Kimsenin dinlemediği adres: güncelleme kaynağı kapalı.</summary>
    public static readonly Uri Yok = new("http://127.0.0.1:9/");
    /// <summary>Veri.Klasor ilk dokunuşta hesaplanır: hiçbir test, veritabanı kurulmadan önce bile kullanıcının gerçek klasörünü görmez.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Yalit() { var k = Path.Combine(Path.GetTempPath(), "td-test-" + Environment.ProcessId); Directory.CreateDirectory(k); Environment.SetEnvironmentVariable("TABLETDECK_DATA", k); SunucuBaglantisi.SunucuBul = () => null; UzakCihaz.TailscaleBul = () => [];   // testler gerçek sunucuyu ve ağı aramaz
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(k, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }; }
    public string Ad { get; private set; } = "";
    public string Klasor { get; } = Path.Combine(Path.GetTempPath(), "td-test-" + Guid.NewGuid().ToString("N")[..8]);

    public async Task InitializeAsync()
    {
        // Gerçek gizli dosyaya ve canlı kapıya hiçbir koşulda dokunulmaz (LOCALAPPDATA değiştirmek .NET'te yetmez)
        if (Environment.GetEnvironmentVariable("TABLETDECK_PG_PORT") is not { Length: > 0 } kapi || kapi == "5432") throw new InvalidOperationException("Testler canlı kapıda (5432) çalışmaz; TABLETDECK_PG_PORT ile geçici küme verin.");
        Guncelleme.Kaynak = Yok;   // testler GitHub'a sormaz
        Directory.CreateDirectory(Klasor); Environment.SetEnvironmentVariable("TABLETDECK_ENV", Klasor + ".env");
        await using (var c = new NpgsqlConnection(DeckOrtam.SuperDsn())) { await c.OpenAsync(); await c.CalistirAsync("DROP ROLE IF EXISTS app_tabletdeck"); }
        Ad = await DeckGecis.TestDbOlusturAsync();
        Environment.SetEnvironmentVariable("TABLETDECK_DB_ADI", Ad);
        Directory.CreateDirectory(Klasor);
        File.WriteAllText(Path.Combine(Klasor, "pairing.key"), Anahtar);
        Environment.SetEnvironmentVariable("TABLETDECK_DATA", Klasor);
        Environment.SetEnvironmentVariable("TABLETDECK_NO_BROWSER", "1");
        Environment.SetEnvironmentVariable("TABLETDECK_ISCISIZ", "1");
        Environment.SetEnvironmentVariable("TABLETDECK_SKIP_AUTOSTART", "1");
        Environment.SetEnvironmentVariable("TABLETDECK_RAPOR_KLASORU", Klasor);
        Environment.SetEnvironmentVariable("TABLETDECK_TASLAK_AC", "0");
        Environment.SetEnvironmentVariable("TABLETDECK_YEDEK_KLASORU", Klasor);
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        if (Ad.Length > 0) await DeckGecis.TestDbSilAsync(Ad);
        try { File.Delete(Klasor + ".env"); Directory.Delete(Klasor, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public async Task Super(string sql, params object?[] p)
    {
        await using var c = new NpgsqlConnection(DeckOrtam.SuperDsn(Ad)); await c.OpenAsync();
        await c.CalistirAsync(sql, p);
    }

    public async Task<List<Satir>> Sorgu(string sql, params object?[] p)
    {
        await using var c = new NpgsqlConnection(DeckOrtam.SuperDsn(Ad)); await c.OpenAsync();
        return await c.SatirlarAsync(sql, p);
    }

    /// <summary>Kapanan programın "tek kopya" kilidi, DisposeAsync döndükten biraz sonra bırakılabilir; o arada açılan ikinci kopya hemen çıkar.</summary>
    public static void KopyaKapansin() => Assert.True(SpinWait.SpinUntil(() => { if (!Mutex.TryOpenExisting(KapanmaIstegi.KopyaAdi, out var m)) return true; m.Dispose(); Thread.Sleep(20); return false; }, 15_000), "Önceki kopya kapanmadı.");

    public Task Sifirla() { KopyaKapansin(); return Super("TRUNCATE deck.belgeler, kimlik.oturumlar, kimlik.giris_denemeleri, kimlik.denetim, kimlik.hesaplar RESTART IDENTITY CASCADE"); }
}

[CollectionDefinition("db")]
public sealed class DbKoleksiyon : ICollectionFixture<TestDb>;
