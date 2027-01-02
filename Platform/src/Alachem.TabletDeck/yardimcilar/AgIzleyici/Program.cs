// ALACHEM ağ izleyicisi (TabletDeck yardımcısı).
// Oturum açılışında yönetici yetkisiyle çalışır (zamanlanmış görev "ALACHEM ağ izleyici"; kurulum: C:\Program Files\Alachem\AgIzleyici).
// Ne yapar:
//   • Windows çekirdek ağ olaylarını (ETW: TCP/UDP gönder-al) dinler; her baytı süreç yoluna göre sayar.
//   • DNS istemci olaylarından IP → alan adı eşlemesi çıkarır (hangi siteye bağlandığı).
//   • Dakika / saat / gün kovalarına toplayıp kullanıcının veri klasöründeki ag.db'ye (SQLite, WAL) yazar.
//   • Her saniye anlik.json yazar: şu an hangi uygulama ne hızda indiriyor / yüklüyor, kaç bağlantısı var.
//   • İlk kez ağa çıkan uygulama için olay kaydı (uyarı) bırakır.
//   • TabletDeck'in ag-komut.json isteğiyle bir uygulamanın internetini engeller / engeli kaldırır (Windows Filtering Platform filtreleri, sağlayıcı "ALACHEM").
//   • Donanım sensörlerini (CPU/GPU sıcaklık, güç, saat) okur ve RTSS'i başlatır: Donanim.cs (MSI Afterburner gerekmez).
// İçerik okunmaz: yalnız bayt sayısı, uzak adres ve alan adı. Veri bilgisayardan çıkmaz.
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace Alachem.AgIzleyici;

static class Program
{
    public const string Surum = "1.1.2";

    // MTA: ana iş parçacığı ETW dinlerken mesaj pompalamaz; STA olsaydı güvenlik duvarı COM çağrıları ona yönlenip kilitlenirdi (1.0.2/1.0.3 takılması).
    [MTAThread]
    static int Main(string[] args)
    {
        var i = Array.IndexOf(args, "--veri");
        var veri = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Alachem", "Deck", "Veriler");
        if (args.Contains("--temizle")) { Engeller.HepsiniSil(); return 0; }   // kaldırırken: bütün ALACHEM filtrelerini sil
        Directory.CreateDirectory(veri);
        // Yetkili süreç kullanıcı klasörüne yazar: bağlantı (junction, sembolik) başka yere yazdırmasın
        if (new DirectoryInfo(veri).EnumerateFiles("ag*").Cast<FileSystemInfo>().Append(new DirectoryInfo(veri)).Any(f => f.Attributes.HasFlag(FileAttributes.ReparsePoint))) return 3;
        using var tek = new Mutex(true, @"Global\ALACHEM-AgIzleyici", out bool yeni);
        if (!yeni) return 0;
        if (TraceEventSession.IsElevated() != true) { Gunluk.Yaz(veri, "Yönetici yetkisi yok; ETW açılamaz."); return 2; }
        new Izleyici(veri).Calistir();
        return 0;
    }
}

static class Gunluk
{
    static readonly object K = new();
    public static void Yaz(string veri, string m)
    {
        try
        {
            lock (K)
            {
                var p = Path.Combine(veri, "ag-izleyici.log");
                if (File.Exists(p) && new FileInfo(p).Length > 256_000) File.Move(p, p + ".1", true);
                File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + m + Environment.NewLine);
            }
        }
        catch { }
    }
}

sealed class Izleyici(string veri)
{
    readonly string dbYolu = Path.Combine(veri, "ag.db");
    readonly string anlikYolu = Path.Combine(veri, "ag-anlik.json");
    readonly string komutYolu = Path.Combine(veri, "ag-komut.json");
    readonly string sonucYolu = Path.Combine(veri, "ag-komut-sonuc.json");

    // Birikenler (her 10 sn veritabanına): (yol, dakika) → [alınan, gönderilen]; (yol, gün, uzak ip) → [alınan, gönderilen]
    readonly ConcurrentDictionary<(string, long), long[]> dakika = new();
    readonly ConcurrentDictionary<(string, long, string), long[]> uzak = new();
    // Canlı: yol → [bu saniye al, bu saniye gönder, önceki al, önceki gönder]; yol → uzak ip → son görülme
    readonly ConcurrentDictionary<string, long[]> canli = new();
    readonly ConcurrentDictionary<string, ConcurrentDictionary<string, long>> baglanti = new();
    readonly ConcurrentDictionary<string, string> dns = new();          // ip → alan adı
    readonly ConcurrentDictionary<int, (string Yol, string Ad, long Zaman)> surecler = new();
    HashSet<string> yerel = [];
    long yerelZaman;
    volatile List<string> engelli = [];
    readonly DateTime baslangic = DateTime.UtcNow;

    public void Calistir()
    {
        VeritabaniHazirla();
        engelli = Engeller.Listele();
        new Thread(Zamanlayici) { IsBackground = true, Name = "ag-zamanlayici" }.Start();
        new Thread(Bekci) { IsBackground = true, Name = "ag-bekci" }.Start();
        new Thread(new Donanim(veri).Calistir) { IsBackground = true, Name = "donanim" }.Start();
        while (true)
        {
            try { Dinle(); }
            catch (Exception e) { Gunluk.Yaz(veri, "ETW: " + e.Message); }
            Thread.Sleep(10_000);
        }
    }

    // ---------- ETW ----------
    void Dinle()
    {
        using var oturum = new TraceEventSession("ALACHEM-AgIzleyici") { StopOnDispose = true };
        oturum.EnableKernelProvider(KernelTraceEventParser.Keywords.NetworkTCPIP);
        try { oturum.EnableProvider("Microsoft-Windows-DNS-Client"); } catch (Exception e) { Gunluk.Yaz(veri, "DNS olayları açılamadı: " + e.Message); }
        var k = oturum.Source.Kernel;
        k.TcpIpRecv += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, true);
        k.TcpIpSend += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, false);
        k.TcpIpRecvIPV6 += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, true);
        k.TcpIpSendIPV6 += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, false);
        k.UdpIpRecv += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, true);
        k.UdpIpSend += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, false);
        k.UdpIpRecvIPV6 += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, true);
        k.UdpIpSendIPV6 += d => Say(d.ProcessID, d.size, d.daddr, d.saddr, false);
        oturum.Source.Dynamic.All += DnsOlayi;
        Gunluk.Yaz(veri, "Dinleme başladı (sürüm " + Program.Surum + ").");
        oturum.Source.Process();
    }

    void DnsOlayi(TraceEvent e)
    {
        if ((int)e.ID != 3008) return;   // QueryCompleted
        try
        {
            var ad = e.PayloadByName("QueryName") as string; var sonuc = e.PayloadByName("QueryResults") as string;
            if (string.IsNullOrEmpty(ad) || string.IsNullOrEmpty(sonuc)) return;
            foreach (var parca in sonuc.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var p = parca.StartsWith("::ffff:", StringComparison.OrdinalIgnoreCase) ? parca[7..] : parca;
                if (IPAddress.TryParse(p, out var ip)) dns[ip.ToString()] = ad.TrimEnd('.').ToLowerInvariant();
            }
        }
        catch { }
    }

    void Say(int pid, int boyut, IPAddress hedef, IPAddress kaynak, bool alinan)
    {
        if (boyut <= 0 || pid <= 0) return;
        if (IPAddress.IsLoopback(hedef) && IPAddress.IsLoopback(kaynak)) return;
        var yerelIp = Yerel();
        var uzakIp = yerelIp.Contains(hedef.ToString()) ? kaynak : hedef;
        if (IPAddress.IsLoopback(uzakIp)) return;
        if (CokluYayin(uzakIp)) return;   // SSDP/mDNS vb.: aynı paket dinleyen her sokete ayrı olay olarak düşer, sayılırsa trafik katlanır
        var (yol, _) = Surec(pid);
        long simdi = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), dk = simdi / 60 * 60, gun = simdi / 86400 * 86400;
        int i = alinan ? 0 : 1;
        Interlocked.Add(ref dakika.GetOrAdd((yol, dk), _ => new long[2])[i], boyut);
        var ip = uzakIp.ToString();
        Interlocked.Add(ref uzak.GetOrAdd((yol, gun, ip), _ => new long[2])[i], boyut);
        Interlocked.Add(ref canli.GetOrAdd(yol, _ => new long[4])[i], boyut);
        baglanti.GetOrAdd(yol, _ => new())[ip] = simdi;
    }

    public static bool CokluYayin(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6) return a.IsIPv6Multicast;
        var b = a.GetAddressBytes();
        return b[0] >= 224 || (b[0] == 255 && b[1] == 255 && b[2] == 255 && b[3] == 255);
    }

    HashSet<string> Yerel()
    {
        var s = Environment.TickCount64;
        if (s - yerelZaman < 30_000) return yerel;
        try
        {
            yerel = NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address.ToString()).ToHashSet();
        }
        catch { }
        yerelZaman = s; return yerel;
    }

    // ---------- Süreç adı ----------
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint erisim, bool miras, int pid);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int bayrak, StringBuilder ad, ref int boy);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    (string Yol, string Ad) Surec(int pid)
    {
        long s = Environment.TickCount64;
        if (surecler.TryGetValue(pid, out var c) && s - c.Zaman < (c.Yol.StartsWith('?') ? 2_000 : 30_000)) return (c.Yol, c.Ad);   // çözülemeyen ad kısa süre sonra yeniden denenir
        string yol, ad;
        if (pid == 4) { yol = "System"; ad = "Windows çekirdeği (System)"; }
        else
        {
            yol = "";
            var h = OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
            if (h != IntPtr.Zero)
            {
                try { var sb = new StringBuilder(1024); int n = sb.Capacity; if (QueryFullProcessImageName(h, 0, sb, ref n)) yol = sb.ToString(0, n); }
                finally { CloseHandle(h); }
            }
            if (yol.Length == 0) { try { yol = "?" + System.Diagnostics.Process.GetProcessById(pid).ProcessName; } catch { yol = "?bilinmeyen"; } }
            ad = Path.GetFileNameWithoutExtension(yol.TrimStart('?'));
            if (ad.Equals("svchost", StringComparison.OrdinalIgnoreCase)) ad = "Windows hizmetleri (svchost)";
            else if (yol.Length > 1 && yol[0] != '?')
            {
                try { var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(yol); if (!string.IsNullOrWhiteSpace(v.FileDescription)) ad = v.FileDescription.Trim(); } catch { }
            }
        }
        surecler[pid] = (yol, ad, s);
        adlar[yol] = ad;
        return (yol, ad);
    }
    readonly ConcurrentDictionary<string, string> adlar = new();

    // ---------- Zamanlayıcı: canlı dosya (1 sn), veritabanı (10 sn), komutlar (1 sn), temizlik (saatlik) ----------
    void Zamanlayici()
    {
        long sayac = 0;
        while (true)
        {
            Thread.Sleep(1000); sayac++;
            Adim("canlı"); try { CanliYaz(); } catch (Exception e) { if (sayac % 60 == 0) Gunluk.Yaz(veri, "Canlı: " + e.Message); }
            Adim("komut"); try { KomutBak(); } catch (Exception e) { Gunluk.Yaz(veri, "Komut: " + e.Message); }
            Adim("veritabanı"); if (sayac % 10 == 0) try { Bosalt(); } catch (Exception e) { Gunluk.Yaz(veri, "Veritabanı: " + e.Message); }
            Adim("temizlik"); if (sayac % 3600 == 5) try { Temizle(); } catch (Exception e) { Gunluk.Yaz(veri, "Temizlik: " + e.Message); }
            Adim("bekleme");
        }
    }

    // Bekçi: zamanlayıcı bir adımda takılırsa günlüğe yazar; 45 sn'yi aşarsa süreci kapatır (zamanlanmış görev yeniden başlatır).
    volatile string adim = "başlangıç"; long adimZaman = Environment.TickCount64;
    void Adim(string a) { adim = a; Interlocked.Exchange(ref adimZaman, Environment.TickCount64); }
    void Bekci()
    {
        bool yazildi = false;
        while (true)
        {
            Thread.Sleep(5000);
            var gecen = (Environment.TickCount64 - Interlocked.Read(ref adimZaman)) / 1000;
            if (gecen < 10) { yazildi = false; continue; }
            if (!yazildi) { Gunluk.Yaz(veri, $"Zamanlayıcı '{adim}' adımında {gecen} sn'dir bekliyor."); yazildi = true; }
            if (gecen >= 45) { Gunluk.Yaz(veri, $"Zamanlayıcı '{adim}' adımında takıldı; yeniden başlatılıyor."); Environment.Exit(3); }
        }
    }

    void CanliYaz()
    {
        long simdi = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var liste = new JsonArray(); long topAl = 0, topGon = 0;
        foreach (var (yol, v) in canli)
        {
            long al = Interlocked.Exchange(ref v[0], 0), gon = Interlocked.Exchange(ref v[1], 0);
            long hizAl = (al + v[2]) / 2, hizGon = (gon + v[3]) / 2; v[2] = al; v[3] = gon;   // son 2 saniye ortalaması
            int bag = 0;
            if (baglanti.TryGetValue(yol, out var b)) { foreach (var (ip, t) in b) { if (simdi - t <= 15) bag++; else b.TryRemove(ip, out _); } }
            if (hizAl == 0 && hizGon == 0 && bag == 0) { if (al == 0 && gon == 0 && v[2] == 0) canli.TryRemove(yol, out _); continue; }
            topAl += hizAl; topGon += hizGon;
            liste.Add(new JsonObject { ["path"] = yol, ["name"] = adlar.GetValueOrDefault(yol, Path.GetFileNameWithoutExtension(yol)), ["down"] = hizAl, ["up"] = hizGon, ["connections"] = bag });
        }
        var d = new JsonObject
        {
            ["version"] = Program.Surum, ["updated"] = simdi, ["started"] = new DateTimeOffset(baslangic).ToUnixTimeSeconds(),
            ["down"] = topAl, ["up"] = topGon, ["apps"] = liste, ["blocked"] = new JsonArray(engelli.Select(x => (JsonNode?)x).ToArray()),
        };
        var gecici = anlikYolu + ".tmp";
        File.WriteAllText(gecici, d.ToJsonString(), new UTF8Encoding(false));
        File.Move(gecici, anlikYolu, true);
    }

    // ---------- Veritabanı ----------
    SqliteConnection Ac()
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbYolu, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 5 }.ToString());
        c.Open(); return c;
    }

    void VeritabaniHazirla()
    {
        using var c = Ac(); using var k = c.CreateCommand();
        k.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS app(id INTEGER PRIMARY KEY, path TEXT UNIQUE NOT NULL, name TEXT NOT NULL, first INTEGER NOT NULL, last INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS minute(app INTEGER NOT NULL, t INTEGER NOT NULL, rx INTEGER NOT NULL, tx INTEGER NOT NULL, PRIMARY KEY(app, t));
            CREATE TABLE IF NOT EXISTS hour(app INTEGER NOT NULL, t INTEGER NOT NULL, rx INTEGER NOT NULL, tx INTEGER NOT NULL, active INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(app, t));
            CREATE TABLE IF NOT EXISTS host(app INTEGER NOT NULL, day INTEGER NOT NULL, ip TEXT NOT NULL, name TEXT, lan INTEGER NOT NULL, rx INTEGER NOT NULL, tx INTEGER NOT NULL, PRIMARY KEY(app, day, ip));
            CREATE TABLE IF NOT EXISTS event(id INTEGER PRIMARY KEY, t INTEGER NOT NULL, kind TEXT NOT NULL, app INTEGER, text TEXT NOT NULL, seen INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX IF NOT EXISTS minute_t ON minute(t);
            CREATE INDEX IF NOT EXISTS hour_t ON hour(t);
            CREATE INDEX IF NOT EXISTS host_day ON host(day);
            """;
        k.ExecuteNonQuery();
    }

    readonly Dictionary<string, long> uygulamaNo = new();

    long Uygulama(SqliteConnection c, SqliteTransaction tx, string yol, long t)
    {
        var ad = adlar.GetValueOrDefault(yol, Path.GetFileNameWithoutExtension(yol));
        if (uygulamaNo.TryGetValue(yol, out var id))
        {
            using var g = c.CreateCommand(); g.Transaction = tx; g.CommandText = "UPDATE app SET last=max(last,$t), name=$n WHERE id=$i"; g.Parameters.AddWithValue("$t", t); g.Parameters.AddWithValue("$n", ad); g.Parameters.AddWithValue("$i", id); g.ExecuteNonQuery();
            return id;
        }
        using (var s = c.CreateCommand())
        {
            s.Transaction = tx; s.CommandText = "SELECT id FROM app WHERE path=$p"; s.Parameters.AddWithValue("$p", yol);
            if (s.ExecuteScalar() is long var) { uygulamaNo[yol] = var; return Uygulama(c, tx, yol, t); }
        }
        using var e = c.CreateCommand(); e.Transaction = tx;
        e.CommandText = "INSERT INTO app(path,name,first,last) VALUES($p,$n,$t,$t); SELECT last_insert_rowid();";
        e.Parameters.AddWithValue("$p", yol); e.Parameters.AddWithValue("$n", ad); e.Parameters.AddWithValue("$t", t);
        id = (long)e.ExecuteScalar()!; uygulamaNo[yol] = id;
        using var o = c.CreateCommand(); o.Transaction = tx;
        o.CommandText = "INSERT INTO event(t,kind,app,text) VALUES($t,'first',$a,$m)";
        o.Parameters.AddWithValue("$t", t); o.Parameters.AddWithValue("$a", id); o.Parameters.AddWithValue("$m", ad + " ilk kez ağa bağlandı.");
        o.ExecuteNonQuery();
        return id;
    }

    void Bosalt()
    {
        if (dakika.IsEmpty && uzak.IsEmpty) return;
        var dk = new List<((string, long), long[])>(); foreach (var key in dakika.Keys.ToList()) if (dakika.TryRemove(key, out var v)) dk.Add((key, v));
        var uz = new List<((string, long, string), long[])>(); foreach (var key in uzak.Keys.ToList()) if (uzak.TryRemove(key, out var v)) uz.Add((key, v));
        using var c = Ac(); using var tx = c.BeginTransaction();
        foreach (var ((yol, t), v) in dk)
        {
            var id = Uygulama(c, tx, yol, t);
            using var m = c.CreateCommand(); m.Transaction = tx;
            m.CommandText = """
                INSERT INTO minute(app,t,rx,tx) VALUES($a,$t,$r,$x) ON CONFLICT(app,t) DO UPDATE SET rx=rx+$r, tx=tx+$x;
                INSERT INTO hour(app,t,rx,tx,active) VALUES($a,$h,$r,$x,0) ON CONFLICT(app,t) DO UPDATE SET rx=rx+$r, tx=tx+$x;
                UPDATE hour SET active=(SELECT count(*) FROM minute WHERE app=$a AND t>=$h AND t<$h+3600 AND rx+tx>=2048) WHERE app=$a AND t=$h;
                """;
            m.Parameters.AddWithValue("$a", id); m.Parameters.AddWithValue("$t", t); m.Parameters.AddWithValue("$h", t / 3600 * 3600);
            m.Parameters.AddWithValue("$r", v[0]); m.Parameters.AddWithValue("$x", v[1]);
            m.ExecuteNonQuery();
        }
        foreach (var ((yol, gun, ip), v) in uz)
        {
            var id = Uygulama(c, tx, yol, gun);
            using var m = c.CreateCommand(); m.Transaction = tx;
            m.CommandText = "INSERT INTO host(app,day,ip,name,lan,rx,tx) VALUES($a,$d,$i,$n,$l,$r,$x) ON CONFLICT(app,day,ip) DO UPDATE SET rx=rx+$r, tx=tx+$x, name=coalesce($n,name)";
            m.Parameters.AddWithValue("$a", id); m.Parameters.AddWithValue("$d", gun); m.Parameters.AddWithValue("$i", ip);
            m.Parameters.AddWithValue("$n", dns.TryGetValue(ip, out var ad) ? ad : DBNull.Value);
            m.Parameters.AddWithValue("$l", IPAddress.TryParse(ip, out var a) && Yerel(a) ? 1 : 0);
            m.Parameters.AddWithValue("$r", v[0]); m.Parameters.AddWithValue("$x", v[1]);
            m.ExecuteNonQuery();
        }
        tx.Commit();
    }

    /// <summary>Yerel ağ / özel adres mi (LAN, bağlantı yerel, çok noktaya yayın).</summary>
    public static bool Yerel(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (a.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = a.GetAddressBytes();
            return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || b[0] >= 224;
        }
        return a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || IPAddress.IsLoopback(a) || (a.GetAddressBytes()[0] & 0xFE) == 0xFC;
    }

    void Temizle()
    {
        long simdi = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using var c = Ac(); using var k = c.CreateCommand();
        k.CommandText = "DELETE FROM minute WHERE t<$m; DELETE FROM host WHERE day<$h; DELETE FROM hour WHERE t<$s; DELETE FROM event WHERE t<$e; PRAGMA wal_checkpoint(TRUNCATE);";
        k.Parameters.AddWithValue("$m", simdi - 3 * 86400); k.Parameters.AddWithValue("$h", simdi - 120 * 86400);
        k.Parameters.AddWithValue("$s", simdi - 400 * 86400); k.Parameters.AddWithValue("$e", simdi - 180 * 86400);
        k.ExecuteNonQuery();
    }

    // ---------- Komutlar (TabletDeck → yardımcı) ----------
    // Güvenlik duvarı işleri ayrı bir iş parçacığında yürür; zamanlayıcı (canlı veri) hiçbir zaman onu beklemez.
    Thread? isci; long isciBaslangic;
    void KomutBak()
    {
        if (isci is { IsAlive: true })
        {
            if (Environment.TickCount64 - isciBaslangic > 30_000) { Gunluk.Yaz(veri, "Güvenlik duvarı işlemi 30 sn'de bitmedi; yeniden başlatılıyor."); Environment.Exit(4); }
            return;   // komut dosyası sırada bekler
        }
        if (!File.Exists(komutYolu)) return;
        // TabletDeck yanıtı 6 sn bekler, sonra kullanıcıya "yanıt vermedi" der: ondan eski komut sonradan (örneğin ertesi açılışta) uygulanmaz.
        if (DateTime.UtcNow - File.GetLastWriteTimeUtc(komutYolu) > TimeSpan.FromSeconds(8)) { File.Delete(komutYolu); Gunluk.Yaz(veri, "Süresi geçmiş komut atlandı."); return; }
        JsonObject? k;
        try { k = JsonNode.Parse(File.ReadAllText(komutYolu)) as JsonObject; }
        catch (IOException) { return; }
        catch (JsonException) { File.Delete(komutYolu); throw; }   // bozuk dosya kalırsa sonraki komutların önünü keser
        File.Delete(komutYolu);
        var id = k?["id"]?.GetValue<string>() ?? ""; var islem = k?["action"]?.GetValue<string>(); var yol = k?["path"]?.GetValue<string>();
        isciBaslangic = Environment.TickCount64;
        isci = new Thread(() => KomutCalistir(id, islem, yol)) { IsBackground = true, Name = "ag-komut" };
        isci.SetApartmentState(ApartmentState.MTA);
        isci.Start();
    }

    void KomutCalistir(string id, string? islem, string? yol)
    {
        string mesaj; bool tamam = true;
        try
        {
            mesaj = islem switch
            {
                "block" => Engeller.Engelle(yol ?? ""),
                "unblock" => Engeller.Kaldir(yol ?? ""),
                "ping" => "Ağ izleyicisi çalışıyor.",
                "ram-trim" => Donanim.RamBosalt(),
                _ => throw new InvalidOperationException("Bilinmeyen komut"),
            };
            engelli = Engeller.Listele();
        }
        catch (Exception e) { tamam = false; mesaj = e.Message; }
        try { File.WriteAllText(sonucYolu, new JsonObject { ["id"] = id, ["ok"] = tamam, ["message"] = mesaj, ["blocked"] = new JsonArray(engelli.Select(x => (JsonNode?)x).ToArray()) }.ToJsonString(), new UTF8Encoding(false)); }
        catch (Exception e) { Gunluk.Yaz(veri, "Komut sonucu: " + e.Message); }
    }
}

/// <summary>İnternet engeli: Windows Filtering Platform (WFP) kalıcı filtreleri. Yalnız uygulama kimliği koşuluyla,
/// ALE bağlantı kur / bağlantı kabul katmanlarında (IPv4 + IPv6) engel. Bütün filtreler "ALACHEM" sağlayıcısına bağlıdır;
/// açıklamalarında uygulamanın tam yolu durur. (Windows Güvenlik Duvarı kuralı kullanılmaz: Kaspersky gibi başka bir duvar
/// kayıtlıyken Windows o kuralları uygulamaz.)</summary>
static class Engeller
{
    static readonly string[] Kritik = ["svchost.exe", "lsass.exe", "csrss.exe", "wininit.exe", "services.exe", "smss.exe", "winlogon.exe", "System", "Alachem.AgIzleyici.exe", "Alachem.TabletDeck.exe", "DeckHost.exe"];
    static readonly Guid Saglayici = new("7a1c4e52-3b8d-4f61-9c2e-a1c4e0d5b7f3");
    static readonly Guid AltKatman = new("7a1c4e52-3b8d-4f61-9c2e-a1c4e0d5b7f4");
    static readonly Guid UygulamaKimligi = new("d78e1e87-8644-4ea5-9437-d809ecefc971");     // FWPM_CONDITION_ALE_APP_ID
    static readonly Guid[] Katmanlar =
    [
        new("c38d57d1-05a7-4c33-904f-7fbceee60e82"),   // FWPM_LAYER_ALE_AUTH_CONNECT_V4 (giden)
        new("4a72393b-319f-44bc-84c3-ba54dcb3b6b4"),   // FWPM_LAYER_ALE_AUTH_CONNECT_V6
        new("e1cd9fe7-f4b5-4273-96c0-592e487b8650"),   // FWPM_LAYER_ALE_AUTH_RECV_ACCEPT_V4 (gelen)
        new("a3b42c97-9f04-4672-b87e-cee9c483257f"),   // FWPM_LAYER_ALE_AUTH_RECV_ACCEPT_V6
    ];
    const uint ZatenVar = 0x80320009, FiltreYok = 0x80320003;

    static string Dogrula(string yol)
    {
        if (string.IsNullOrWhiteSpace(yol) || !Path.IsPathFullyQualified(yol) || !yol.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(yol))
            throw new InvalidOperationException("Engellenecek uygulama dosyası bulunamadı.");
        if (Kritik.Contains(Path.GetFileName(yol), StringComparer.OrdinalIgnoreCase)) throw new InvalidOperationException("Bu Windows / ALACHEM bileşeni engellenemez.");
        return Path.GetFullPath(yol);
    }

    public static string Engelle(string yol)
    {
        yol = Dogrula(yol);
        using var m = new Motor();
        m.Hazirla();
        Kaldir(m, yol);
        Wfp.Kontrol(Wfp.FwpmGetAppIdFromFileName0(yol, out var kimlik), "uygulama kimliği");
        var eklenen = new List<ulong>();
        var tutulan = new List<IntPtr>();
        IntPtr T(IntPtr p) { tutulan.Add(p); return p; }
        try
        {
            // Koşulsuz bir engel filtresi bütün trafiği keserdi: kimlik boşsa hiç ekleme.
            if (kimlik == IntPtr.Zero || Marshal.ReadInt32(kimlik) == 0 || Marshal.ReadIntPtr(kimlik, 8) == IntPtr.Zero) throw new InvalidOperationException("Uygulama kimliği alınamadı.");
            var kosul = T(Marshal.AllocHGlobal(Marshal.SizeOf<Wfp.Kosul>()));
            Marshal.StructureToPtr(new Wfp.Kosul { Alan = UygulamaKimligi, Eslesme = 0 /* FWP_MATCH_EQUAL */, Tur = 12 /* FWP_BYTE_BLOB_TYPE */, Deger = kimlik }, kosul, false);
            var saglayici = T(Marshal.AllocHGlobal(16)); Marshal.StructureToPtr(Saglayici, saglayici, false);
            var ad = T(Marshal.StringToHGlobalUni("ALACHEM engel: " + Path.GetFileNameWithoutExtension(yol)));
            var aciklama = T(Marshal.StringToHGlobalUni(yol));
            foreach (var katman in Katmanlar)
            {
                var f = new Wfp.Filtre
                {
                    Anahtar = Guid.NewGuid(), Ad = ad, Aciklama = aciklama, Bayrak = 1 /* FWPM_FILTER_FLAG_PERSISTENT */, Saglayici = saglayici,
                    Katman = katman, AltKatman = AltKatman, AgirlikTur = 0 /* otomatik */, KosulSayisi = 1, Kosullar = kosul,
                    Eylem = 0x1001 /* FWP_ACTION_BLOCK */,
                };
                Wfp.Kontrol(Wfp.FwpmFilterAdd0(m.Tutamac, ref f, IntPtr.Zero, out var no), "filtre");
                eklenen.Add(no);
            }
        }
        catch
        {
            foreach (var no in eklenen) Wfp.FwpmFilterDeleteById0(m.Tutamac, no);
            throw;
        }
        finally
        {
            foreach (var p in tutulan) Marshal.FreeHGlobal(p);
            if (kimlik != IntPtr.Zero) Wfp.FwpmFreeMemory0(ref kimlik);
        }
        return Path.GetFileNameWithoutExtension(yol) + " için internet engellendi.";
    }

    public static string Kaldir(string yol)
    {
        using var m = new Motor();
        int n = Kaldir(m, yol);
        return n > 0 ? Path.GetFileNameWithoutExtension(yol) + " için engel kaldırıldı." : "Bu uygulama için ALACHEM engeli yoktu.";
    }

    static int Kaldir(Motor m, string yol)
    {
        int n = 0;
        foreach (var (no, y) in m.Filtreler())
            if (string.Equals(y, yol, StringComparison.OrdinalIgnoreCase) && Wfp.FwpmFilterDeleteById0(m.Tutamac, no) is 0 or FiltreYok) n++;
        return n;
    }

    public static List<string> Listele()
    {
        try
        {
            using var m = new Motor();
            return m.Filtreler().Select(x => x.Yol).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch { return []; }
    }

    /// <summary>Kaldırırken: bütün ALACHEM filtreleri, alt katmanı ve sağlayıcısı silinir.</summary>
    public static void HepsiniSil()
    {
        try
        {
            using var m = new Motor();
            foreach (var (no, _) in m.Filtreler()) Wfp.FwpmFilterDeleteById0(m.Tutamac, no);
            var a = AltKatman; Wfp.FwpmSubLayerDeleteByKey0(m.Tutamac, ref a);
            var s = Saglayici; Wfp.FwpmProviderDeleteByKey0(m.Tutamac, ref s);
        }
        catch { }
    }

    sealed class Motor : IDisposable
    {
        public readonly IntPtr Tutamac;
        public Motor() => Wfp.Kontrol(Wfp.FwpmEngineOpen0(null, 10 /* RPC_C_AUTHN_WINNT */, IntPtr.Zero, IntPtr.Zero, out Tutamac), "WFP bağlantısı");
        public void Dispose() => Wfp.FwpmEngineClose0(Tutamac);

        /// <summary>Kalıcı sağlayıcı ve alt katman yoksa ekler.</summary>
        public void Hazirla()
        {
            var ad = Marshal.StringToHGlobalUni("ALACHEM");
            var aciklama = Marshal.StringToHGlobalUni("TabletDeck ağ izleyicisi: uygulama interneti engelleri");
            var sk = Marshal.AllocHGlobal(16); Marshal.StructureToPtr(Saglayici, sk, false);
            try
            {
                var s = new Wfp.SaglayiciYapi { Anahtar = Saglayici, Ad = ad, Aciklama = aciklama, Bayrak = 1 /* PERSISTENT */ };
                var r = Wfp.FwpmProviderAdd0(Tutamac, ref s, IntPtr.Zero); if (r != ZatenVar) Wfp.Kontrol(r, "sağlayıcı");
                var a = new Wfp.AltKatmanYapi { Anahtar = AltKatman, Ad = ad, Aciklama = aciklama, Bayrak = 1 /* PERSISTENT */, Saglayici = sk, Agirlik = 0x8000 };
                r = Wfp.FwpmSubLayerAdd0(Tutamac, ref a, IntPtr.Zero); if (r != ZatenVar) Wfp.Kontrol(r, "alt katman");
            }
            finally { Marshal.FreeHGlobal(ad); Marshal.FreeHGlobal(aciklama); Marshal.FreeHGlobal(sk); }
        }

        /// <summary>ALACHEM sağlayıcısına bağlı bütün filtreler: (filtre no, açıklamadaki uygulama yolu).</summary>
        public List<(ulong No, string Yol)> Filtreler()
        {
            var sonuc = new List<(ulong, string)>();
            Wfp.Kontrol(Wfp.FwpmFilterCreateEnumHandle0(Tutamac, IntPtr.Zero, out var sayac), "filtre listesi");
            try
            {
                while (true)
                {
                    Wfp.Kontrol(Wfp.FwpmFilterEnum0(Tutamac, sayac, 512, out var dizi, out var n), "filtre listesi");
                    try
                    {
                        for (int i = 0; i < n; i++)
                        {
                            var f = Marshal.ReadIntPtr(dizi, i * IntPtr.Size);
                            var sk = Marshal.ReadIntPtr(f, 40);
                            if (sk == IntPtr.Zero || Marshal.PtrToStructure<Guid>(sk) != Saglayici) continue;
                            var ac = Marshal.ReadIntPtr(f, 24);
                            sonuc.Add(((ulong)Marshal.ReadInt64(f, 176), ac == IntPtr.Zero ? "" : Marshal.PtrToStringUni(ac) ?? ""));
                        }
                    }
                    finally { if (dizi != IntPtr.Zero) Wfp.FwpmFreeMemory0(ref dizi); }
                    if (n == 0) break;
                }
            }
            finally { Wfp.FwpmFilterDestroyEnumHandle0(Tutamac, sayac); }
            return sonuc;
        }
    }
}

/// <summary>fwpuclnt.dll (Windows Filtering Platform) çağrıları; yapılar x64 düzenine göredir.</summary>
static class Wfp
{
    public static void Kontrol(uint r, string ne) { if (r != 0) throw new InvalidOperationException($"Engelleme yapılamadı ({ne}: 0x{r:x8})."); }

    [StructLayout(LayoutKind.Explicit, Size = 64)]   // FWPM_PROVIDER0
    public struct SaglayiciYapi { [FieldOffset(0)] public Guid Anahtar; [FieldOffset(16)] public IntPtr Ad; [FieldOffset(24)] public IntPtr Aciklama; [FieldOffset(32)] public uint Bayrak; [FieldOffset(40)] public uint VeriBoy; [FieldOffset(48)] public IntPtr Veri; [FieldOffset(56)] public IntPtr Hizmet; }

    [StructLayout(LayoutKind.Explicit, Size = 72)]   // FWPM_SUBLAYER0
    public struct AltKatmanYapi { [FieldOffset(0)] public Guid Anahtar; [FieldOffset(16)] public IntPtr Ad; [FieldOffset(24)] public IntPtr Aciklama; [FieldOffset(32)] public uint Bayrak; [FieldOffset(40)] public IntPtr Saglayici; [FieldOffset(48)] public uint VeriBoy; [FieldOffset(56)] public IntPtr Veri; [FieldOffset(64)] public ushort Agirlik; }

    [StructLayout(LayoutKind.Explicit, Size = 40)]   // FWPM_FILTER_CONDITION0 (koşul değeri 8 bayta hizalı: tür 24, işaretçi 32)
    public struct Kosul { [FieldOffset(0)] public Guid Alan; [FieldOffset(16)] public uint Eslesme; [FieldOffset(24)] public uint Tur; [FieldOffset(32)] public IntPtr Deger; }

    [StructLayout(LayoutKind.Explicit, Size = 200)]   // FWPM_FILTER0
    public struct Filtre
    {
        [FieldOffset(0)] public Guid Anahtar;
        [FieldOffset(16)] public IntPtr Ad;
        [FieldOffset(24)] public IntPtr Aciklama;
        [FieldOffset(32)] public uint Bayrak;
        [FieldOffset(40)] public IntPtr Saglayici;
        [FieldOffset(48)] public uint VeriBoy;
        [FieldOffset(56)] public IntPtr Veri;
        [FieldOffset(64)] public Guid Katman;
        [FieldOffset(80)] public Guid AltKatman;
        [FieldOffset(96)] public uint AgirlikTur;
        [FieldOffset(104)] public IntPtr AgirlikDeger;
        [FieldOffset(112)] public uint KosulSayisi;
        [FieldOffset(120)] public IntPtr Kosullar;
        [FieldOffset(128)] public uint Eylem;
        [FieldOffset(132)] public Guid EylemTur;
        [FieldOffset(152)] public ulong Baglam;
        [FieldOffset(168)] public IntPtr Ayrilmis;
        [FieldOffset(176)] public ulong No;
    }

    const string D = "fwpuclnt.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern uint FwpmEngineOpen0(string? sunucu, uint kimlik, IntPtr kim, IntPtr oturum, out IntPtr motor);
    [DllImport(D)] public static extern uint FwpmEngineClose0(IntPtr motor);
    [DllImport(D, CharSet = CharSet.Unicode)] public static extern uint FwpmGetAppIdFromFileName0(string dosya, out IntPtr kimlik);
    [DllImport(D)] public static extern void FwpmFreeMemory0(ref IntPtr p);
    [DllImport(D)] public static extern uint FwpmProviderAdd0(IntPtr motor, ref SaglayiciYapi s, IntPtr sd);
    [DllImport(D)] public static extern uint FwpmProviderDeleteByKey0(IntPtr motor, ref Guid k);
    [DllImport(D)] public static extern uint FwpmSubLayerAdd0(IntPtr motor, ref AltKatmanYapi a, IntPtr sd);
    [DllImport(D)] public static extern uint FwpmSubLayerDeleteByKey0(IntPtr motor, ref Guid k);
    [DllImport(D)] public static extern uint FwpmFilterAdd0(IntPtr motor, ref Filtre f, IntPtr sd, out ulong no);
    [DllImport(D)] public static extern uint FwpmFilterDeleteById0(IntPtr motor, ulong no);
    [DllImport(D)] public static extern uint FwpmFilterCreateEnumHandle0(IntPtr motor, IntPtr sablon, out IntPtr sayac);
    [DllImport(D)] public static extern uint FwpmFilterEnum0(IntPtr motor, IntPtr sayac, uint istenen, out IntPtr dizi, out uint gelen);
    [DllImport(D)] public static extern uint FwpmFilterDestroyEnumHandle0(IntPtr motor, IntPtr sayac);
}
