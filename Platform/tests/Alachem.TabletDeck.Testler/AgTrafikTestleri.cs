using System.Text.Json.Nodes;
using Alachem.TabletDeck;
using Microsoft.Data.Sqlite;
namespace Alachem.TabletDeck.Testler;
using Xunit;

/// <summary>Ağ izleyicisi raporları: yardımcının yazdığı şemayla geçici bir ag.db üzerinde (canlı veriye dokunmaz).</summary>
public class AgTrafikTestleri : IDisposable
{
    readonly string klasor = Path.Combine(Path.GetTempPath(), "ag-test-" + Guid.NewGuid().ToString("N")[..8]);
    readonly long simdi = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public AgTrafikTestleri()
    {
        Directory.CreateDirectory(klasor);
        using var c = new SqliteConnection("Data Source=" + Path.Combine(klasor, "ag.db") + ";Pooling=False"); c.Open();
        using var k = c.CreateCommand();
        long dk = simdi / 60 * 60, sa = simdi / 3600 * 3600, gun = simdi / 86400 * 86400;
        k.CommandText = $"""
            CREATE TABLE app(id INTEGER PRIMARY KEY, path TEXT UNIQUE NOT NULL, name TEXT NOT NULL, first INTEGER NOT NULL, last INTEGER NOT NULL);
            CREATE TABLE minute(app INTEGER NOT NULL, t INTEGER NOT NULL, rx INTEGER NOT NULL, tx INTEGER NOT NULL, PRIMARY KEY(app, t));
            CREATE TABLE hour(app INTEGER NOT NULL, t INTEGER NOT NULL, rx INTEGER NOT NULL, tx INTEGER NOT NULL, active INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(app, t));
            CREATE TABLE host(app INTEGER NOT NULL, day INTEGER NOT NULL, ip TEXT NOT NULL, name TEXT, lan INTEGER NOT NULL, rx INTEGER NOT NULL, tx INTEGER NOT NULL, PRIMARY KEY(app, day, ip));
            CREATE TABLE event(id INTEGER PRIMARY KEY, t INTEGER NOT NULL, kind TEXT NOT NULL, app INTEGER, text TEXT NOT NULL, seen INTEGER NOT NULL DEFAULT 0);
            INSERT INTO app VALUES (1, 'C:\Oyun\oyun.exe', 'Oyun', {simdi - 86400 * 3}, {simdi}), (2, 'C:\Windows\System32\svchost.exe', 'Windows hizmetleri (svchost)', {simdi - 3600}, {simdi});
            INSERT INTO minute VALUES (1, {dk - 600}, 100000, 2000), (1, {dk - 540}, 50000, 1000), (1, {dk - 120}, 30000, 0), (2, {dk - 60}, 1000, 500);
            INSERT INTO hour VALUES (1, {sa}, 180000, 3000, 3), (2, {sa}, 1000, 500, 0), (1, {sa - 86400 * 2}, 5000000, 1000, 40);
            INSERT INTO host VALUES (1, {gun}, '1.2.3.4', 'oyun.example', 0, 170000, 3000), (1, {gun}, '192.168.1.5', NULL, 1, 10000, 0);
            INSERT INTO event VALUES (1, {simdi - 100}, 'first', 1, 'Oyun ilk kez ağa çıktı', 0);
            """;
        k.ExecuteNonQuery();
        AgTrafik.TestKlasoru = klasor;
    }

    public void Dispose() { AgTrafik.TestKlasoru = null; SqliteConnection.ClearAllPools(); try { Directory.Delete(klasor, true); } catch (IOException) { } }

    [Fact]
    public void Rapor_uygulama_oturum_ve_ag_ayrimini_hesaplar()
    {
        var r = AgTrafik.Rapor(24);
        Assert.Equal(181000, (long)r["down"]!);
        Assert.InRange(((JsonArray)r["series"]!).Count, 96, 97);
        var oyun = ((JsonArray)r["apps"]!)[0]!.AsObject();
        Assert.Equal("Oyun", (string?)oyun["name"]);
        Assert.Equal(180000, (long)oyun["down"]!);
        Assert.Equal(3, (long)oyun["activeMinutes"]!);              // 2 KB üstü 3 dakika
        Assert.Equal(2, (int)oyun["sessions"]!);                     // 10 → 9 dk önce bir oturum, 2 dk önce ayrı oturum
        Assert.False((bool)oyun["system"]!);
        Assert.True((bool)((JsonArray)r["apps"]!)[1]!["system"]!);
        Assert.Equal(10000, (long)r["lan"]!["local"]!);
        Assert.Equal(173000, (long)r["lan"]!["internet"]!);
        Assert.Throws<DeckHatasi>(() => AgTrafik.Rapor(5));
    }

    [Fact]
    public void Uygulama_ayrintisi_harita_ve_siteleri_verir()
    {
        var a = AgTrafik.Uygulama(1, 720);
        var harita = (JsonArray)a["heatmap"]!;
        Assert.Equal(7, harita.Count); Assert.Equal(24, ((JsonArray)harita[0]!).Count);
        Assert.Equal(5000000 + 1000 + 180000 + 3000, harita.SelectMany(g => (JsonArray)g!).Sum(v => (long)v!));
        Assert.Equal(43, (long)a["month"]!["activeMinutes"]!);
        Assert.Equal("oyun.example", (string?)((JsonArray)a["hosts"]!)[0]!["host"]);
        Assert.True((bool)a["canBlock"]!);
        Assert.False((bool)AgTrafik.Uygulama(2, 24)["canBlock"]!);  // Windows bileşeni engellenemez
        Assert.Single((JsonArray)AgTrafik.Olaylar()["events"]!);
    }
}
