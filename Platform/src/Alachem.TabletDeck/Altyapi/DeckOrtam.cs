namespace Alachem.TabletDeck;

/// <summary>Veritabanı bağlantı ayarları. Parola kodda değil, kullanıcıya özel gizli dosyadadır.
/// Yeni kurulum: %LOCALAPPDATA%\Alachem\Deck\gizli\tabletdeck.env, satır TABLETDECK_DB=postgresql://... (TABLETDECK_ENV ile değişir).
/// Eski kurulumun kisisel.env dosyası, KISISEL_* ve ALACHEM_PG* adları yedek olarak okunur; bu dosyalar değiştirilmez.</summary>
public static class DeckOrtam
{
    const string Anahtar = "TABLETDECK_DB", EskiAnahtar = "KISISEL_DB_TABLETDECK";

    static string? Degisken(string ad, string? eski = null) =>
        Environment.GetEnvironmentVariable(ad) is { Length: > 0 } y ? y : eski is not null && Environment.GetEnvironmentVariable(eski) is { Length: > 0 } e ? e : null;
    static string Yerel(params string[] yol) => Path.Combine([Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Alachem", .. yol]);

    /// <summary>--kur'un yazdığı gizli dosya.</summary>
    public static string EnvYolu() => Degisken("TABLETDECK_ENV", "KISISEL_ENV") ?? Yerel("Deck", "gizli", "tabletdeck.env");

    /// <summary>Okunan dosyalar, öncelik sırasıyla. Yol açıkça verildiyse yalnız o okunur: deneme kopyası kurulu sistemin bağlantısını bulamaz.</summary>
    static string[] EnvYollari() => Degisken("TABLETDECK_ENV", "KISISEL_ENV") is { } p ? [p] : [EnvYolu(), Yerel("PostgreSQL", "gizli", "kisisel.env")];

    static string? DosyadanOku(string yol, string anahtar)
    {
        if (!File.Exists(yol)) return null;
        string? sonuc = null;
        foreach (var ham in File.ReadAllLines(yol))
        {
            var s = ham.Trim().TrimStart('\uFEFF');
            if (s.StartsWith(anahtar + "=", StringComparison.Ordinal) && s[(anahtar.Length + 1)..].Trim() is { Length: > 0 } v) sonuc = v;
        }
        return sonuc;
    }

    /// <summary>Uygulama rolünün kayıtlı bağlantı adresi (postgresql://...); yoksa null.</summary>
    public static string? Adres() => Degisken(Anahtar, EskiAnahtar)
        ?? EnvYollari().Select(y => DosyadanOku(y, Anahtar) ?? DosyadanOku(y, EskiAnahtar)).FirstOrDefault(a => a is not null);

    /// <summary>Kayıtlı bağlantının parolası; kayıt yoksa null.</summary>
    public static string? KayitliParola() => Adres() is null ? null : new Npgsql.NpgsqlConnectionStringBuilder(Dsn()).Password;

    public static void Yaz(string adres)
    {
        var p = EnvYolu();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(p))!);
        var satirlar = File.Exists(p) ? File.ReadAllLines(p).Where(l => !l.TrimStart().StartsWith(Anahtar + "=", StringComparison.Ordinal)).ToList()
                                      : ["# TabletDeck veritabanı bağlantısı. Bu dosyayı paylaşmayın."];
        satirlar.Add($"{Anahtar}={adres}");
        File.WriteAllLines(p, satirlar);
    }

    /// <summary>Veritabanı adı (testte geçici ad verilebilir).</summary>
    public static string DbAdi => Degisken("TABLETDECK_DB_ADI", "KISISEL_DB_ADI_TABLETDECK") ?? "tabletdeck";

    /// <summary>Veritabanı başka bir cihazda mı (Pi)?</summary>
    public static bool Uzak { get { try { return new Npgsql.NpgsqlConnectionStringBuilder(Dsn()).Host is not ("localhost" or "127.0.0.1" or "::1"); } catch (InvalidOperationException) { return false; } } }

    /// <summary>Uygulama rolünün bağlantı dizesi. db verilirse veritabanı değişir (testler).</summary>
    public static string Dsn(string? db = null)
    {
        var u = new Uri(Adres() ?? throw new InvalidOperationException($"{Anahtar} tanımlı değil ({EnvYolu()}). Kurulum: --kur"));
        var kp = u.UserInfo.Split(':', 2);
        return new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = u.Host, Port = u.Port > 0 ? u.Port : 5432,
            Username = Uri.UnescapeDataString(kp[0]), Password = kp.Length > 1 ? Uri.UnescapeDataString(kp[1]) : null,
            Database = db ?? DbAdi, Timeout = 5, CommandTimeout = 30, MaxPoolSize = 16,   // rolün sınırı 20 (DeckGecis): fazla istek hata almaz, sırada bekler
        }.ConnectionString;
    }

    /// <summary>Süper kullanıcı (yalnız kurulum/geçiş/test). Parola pgpass dosyasından; Npgsql okur.</summary>
    public static string SuperDsn(string db = "postgres") => $"Host=localhost;Port={PgKapi};Username=postgres;Database={db};Timeout=5;Passfile={PgPass()}";

    /// <summary>PostgreSQL kapısı (5432 başka bir programdaysa ve testlerde değişir).</summary>
    public static int PgKapi => int.TryParse(Degisken("TABLETDECK_PG_PORT", "ALACHEM_PG_PORT"), out var p) && p is > 0 and < 65536 ? p : 5432;

    static string PgPass() => Degisken("TABLETDECK_PGPASS", "ALACHEM_PGPASS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "postgresql", "pgpass.conf");
}
