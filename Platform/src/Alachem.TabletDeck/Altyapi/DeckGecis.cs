using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Npgsql;

namespace Alachem.TabletDeck;

/// <summary>TabletDeck veritabanının kurulumu ve geçişleri. Roller: tabletdeck_owner (nesnelerin sahibi, giriş yok),
/// app_tabletdeck (uygulama, yalnız veri işlemleri). SQL: 000_kimlik.sql ve NNN_ad.sql, hepsi TabletDeck'in kendi klasöründe. Kayıt: sistem.gecisler.</summary>
public static partial class DeckGecis
{
    const string Sahip = "tabletdeck_owner", Rol = "app_tabletdeck";
    const string Kilit = "SELECT pg_advisory_lock(7453002)";   // iki kurulum aynı anda çalışmasın; bağlantı kapanınca bırakılır
    /// <summary>Havuzsuz: havuza dönen bağlantı kapanmaz, kilidi elinde tutardı.</summary>
    static string KurDsn(string db = "postgres") => DeckOrtam.SuperDsn(db) + ";Pooling=false";

    /// <summary>SQL klasörü: TABLETDECK_DB_KLASORU; yoksa pakette db\tabletdeck, kaynakta Sunucu\db\kisisel\tabletdeck.</summary>
    public static string Klasor()
    {
        if (Environment.GetEnvironmentVariable("TABLETDECK_DB_KLASORU") is { Length: > 0 } e) return e;
        if (Environment.GetEnvironmentVariable("KISISEL_DB_KLASORU") is { Length: > 0 } eski && File.Exists(Path.Combine(eski, "tabletdeck", "000_kimlik.sql"))) return Path.Combine(eski, "tabletdeck");
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            foreach (var aday in new[] { Path.Combine(d.FullName, "db", "tabletdeck"), Path.Combine(d.FullName, "Sunucu", "db", "kisisel", "tabletdeck") })
                if (File.Exists(Path.Combine(aday, "000_kimlik.sql"))) return aday;
        throw new DirectoryNotFoundException("Veritabanı kurulum dosyaları (db\\tabletdeck) bulunamadı; TABLETDECK_DB_KLASORU ile verin.");
    }

    /// <summary>Kurulum (süper kullanıcı, bir kez; tekrar çalıştırmak güvenli): roller, veritabanı, geçişler, yetkiler, gizli dosya.</summary>
    /// <param name="parolaYenile">Rol var ama bağlantısı kayıtlı değilse parolasını yeniler. Çalışan bir kurulumun bağlantısını keser, bu yüzden ayrıca istenir.</param>
    public static async Task<List<string>> KurAsync(string? db = null, TextWriter? cikti = null, bool parolaYenile = false)
    {
        if (DeckOrtam.Uzak) throw new InvalidOperationException("Kayıtlı veritabanı başka bir cihazda; bu bilgisayarda kurulum yapılmadı.");
        if (DeckOrtam.Adres() is not null && new NpgsqlConnectionStringBuilder(DeckOrtam.Dsn()).Port is var kapi && kapi != DeckOrtam.PgKapi)
            throw new InvalidOperationException($"Kayıtlı bağlantı {kapi} kapısında, kurulum {DeckOrtam.PgKapi} için istendi; hiçbir şey değiştirilmedi. Ayrı bir kurulum için TABLETDECK_ENV ile başka bir dosya verin.");
        db ??= DeckOrtam.DbAdi;
        await using (var c = new NpgsqlConnection(KurDsn()))
        {
            await c.OpenAsync();
            await c.CalistirAsync(Kilit);
            try
            {
                if (!await c.VarMiAsync("SELECT 1 FROM pg_roles WHERE rolname=$1", Sahip))
                    await c.CalistirAsync($"CREATE ROLE \"{Sahip}\" NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT");
                var rolVar = await c.VarMiAsync("SELECT 1 FROM pg_roles WHERE rolname=$1", Rol);
                if (rolVar && DeckOrtam.Adres() is null && !parolaYenile)
                    throw new InvalidOperationException($"{Rol} rolü zaten var ama bağlantısı bu bilgisayarda kayıtlı değil ({DeckOrtam.EnvYolu()}). Başka bir kurulum kullanıyor olabilir; parolası değiştirilmedi. Yenilemek için: --kur --parola-yenile");
                if (!rolVar || DeckOrtam.Adres() is null)
                {
                    // Bağlantı kayıtlıysa (rol silinmiş ya da küme yenilenmiş) aynı parola kullanılır, dosyalar değişmez.
                    var kayitli = DeckOrtam.KayitliParola();
                    var parola = kayitli ?? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
                    await c.CalistirAsync((rolVar ? $"ALTER ROLE \"{Rol}\"" : $"CREATE ROLE \"{Rol}\" LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE CONNECTION LIMIT 20")
                                          + $" PASSWORD '{parola.Replace("'", "''")}'");
                    if (kayitli is null) DeckOrtam.Yaz($"postgresql://{Rol}:{parola}@localhost:{DeckOrtam.PgKapi}/tabletdeck");
                    cikti?.WriteLine($"rol hazır: {Rol}" + (kayitli is null ? $" (parola gizli dosyada: {DeckOrtam.EnvYolu()})" : ""));
                }
                if (!await c.VarMiAsync("SELECT 1 FROM pg_database WHERE datname=$1", db))
                {
                    await c.CalistirAsync($"CREATE DATABASE \"{db}\" OWNER \"{Sahip}\" ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'tr-TR' LOCALE 'C' TEMPLATE template0");
                    await c.CalistirAsync($"REVOKE ALL ON DATABASE \"{db}\" FROM PUBLIC");
                    await c.CalistirAsync($"GRANT CONNECT ON DATABASE \"{db}\" TO \"{Rol}\"");
                    cikti?.WriteLine("veritabanı oluşturuldu: " + db);
                }
            }
            finally { await c.CalistirAsync("SELECT pg_advisory_unlock(7453002)"); }
        }
        return await UygulaAsync(db, cikti);
    }

    static List<(int No, string Ad, string Yol)> Dosyalar(string klasor) => Directory.Exists(klasor)
        ? Directory.GetFiles(klasor, "*.sql").Select(p => (p, m: DosyaRe().Match(Path.GetFileName(p)))).Where(x => x.m.Success)
            .Select(x => (No: int.Parse(x.m.Groups[1].Value), Ad: Path.GetFileNameWithoutExtension(x.p), Yol: x.p)).Where(x => x.No > 0).OrderBy(x => x.No).ToList()
        : [];

    public static async Task<List<string>> UygulaAsync(string? db = null, TextWriter? cikti = null)
    {
        db ??= DeckOrtam.DbAdi;
        var yapilan = new List<string>();
        await using var c = new NpgsqlConnection(KurDsn(db)); await c.OpenAsync(); await c.CalistirAsync(Kilit);
        if (!await c.VarMiAsync("SELECT 1 FROM pg_namespace WHERE nspname='sistem'"))
        {
            await using var tx = await c.BeginTransactionAsync();
            await c.CalistirAsync("REVOKE ALL ON SCHEMA public FROM PUBLIC");
            await c.CalistirAsync($"ALTER DATABASE \"{db}\" SET statement_timeout = '60s'");
            await c.CalistirAsync($"ALTER DATABASE \"{db}\" SET idle_in_transaction_session_timeout = '60s'");
            await c.CalistirAsync($"ALTER DATABASE \"{db}\" SET timezone = 'Europe/Istanbul'");
            await c.CalistirAsync($"SET ROLE \"{Sahip}\"");
            await c.CalistirAsync(await File.ReadAllTextAsync(Path.Combine(Klasor(), "000_kimlik.sql")));
            await c.CalistirAsync("INSERT INTO sistem.gecisler(no, ad) VALUES (0, '000_kimlik')");
            await c.CalistirAsync("RESET ROLE");
            await tx.CommitAsync();
            yapilan.Add("000_kimlik"); cikti?.WriteLine("uygulandı: 000_kimlik");
        }
        var olan = (await c.SatirlarAsync("SELECT no FROM sistem.gecisler")).Select(r => Convert.ToInt32(r["no"])).ToHashSet();
        foreach (var (no, ad, yol) in Dosyalar(Klasor()))
        {
            if (olan.Contains(no)) continue;
            await using var tx = await c.BeginTransactionAsync();
            await c.CalistirAsync($"SET ROLE \"{Sahip}\"");
            await c.CalistirAsync(await File.ReadAllTextAsync(yol));
            await c.CalistirAsync("INSERT INTO sistem.gecisler(no, ad) VALUES ($1, $2)", no, ad);
            await c.CalistirAsync("RESET ROLE");
            await tx.CommitAsync();
            yapilan.Add(ad); cikti?.WriteLine("uygulandı: " + ad);
        }
        await YetkiVerAsync(c);
        return yapilan;
    }

    /// <summary>Uygulama rolü: bütün şemalarda veri işlemleri (sistem şeması salt okunur). Denetim kaydını değiştiremez, tablo boşaltamaz. Her kurulumda yeniden verilir.</summary>
    static async Task YetkiVerAsync(NpgsqlConnection c)
    {
        var semalar = (await c.SatirlarAsync("SELECT nspname FROM pg_namespace WHERE nspowner = (SELECT oid FROM pg_roles WHERE rolname=$1)", Sahip))
            .Select(r => r.Metin("nspname")).ToList();
        foreach (var s in semalar)
        {
            await c.CalistirAsync($"GRANT USAGE ON SCHEMA \"{s}\" TO \"{Rol}\"");
            if (s == "sistem") { await c.CalistirAsync($"GRANT SELECT ON ALL TABLES IN SCHEMA \"{s}\" TO \"{Rol}\""); continue; }
            await c.CalistirAsync($"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA \"{s}\" TO \"{Rol}\"");
            await c.CalistirAsync($"REVOKE TRUNCATE ON ALL TABLES IN SCHEMA \"{s}\" FROM \"{Rol}\"");
            if (s == "kimlik") await c.CalistirAsync($"REVOKE UPDATE, DELETE ON kimlik.denetim FROM \"{Rol}\"");   // denetim kaydı yalnız eklenir
            await c.CalistirAsync($"GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA \"{s}\" TO \"{Rol}\"");
        }
    }

    // ---------------------------------------------------------------- testler: geçici veritabanı (alachem_test_*)
    public static async Task<string> TestDbOlusturAsync()
    {
        var ad = "alachem_test_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        await KurAsync(ad);
        return ad;
    }

    public static async Task TestDbSilAsync(string ad)
    {
        if (!TestDbRe().IsMatch(ad)) throw new ArgumentException("Yalnız test veritabanı silinir.");
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(DeckOrtam.SuperDsn()); await c.OpenAsync();
        await c.CalistirAsync($"DROP DATABASE IF EXISTS \"{ad}\" WITH (FORCE)");
    }

    [GeneratedRegex(@"^(\d{3})_.+\.sql$")] private static partial Regex DosyaRe();
    [GeneratedRegex(@"^alachem_test_[0-9a-f]{8}$")] private static partial Regex TestDbRe();
}
