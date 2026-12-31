using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace Alachem.TabletDeck;

/// <summary>
/// ALACHEM ağ izleyicisi (GlassWire'ın yerine): uygulama başına indirme/yükleme, bağlandığı siteler, ne zaman ve ne sıklıkla kullandığı,
/// şu an aktif olanlar, ilk kez ağa çıkan uygulama uyarıları ve internet engelleme.
/// Veriyi yönetici yetkisiyle çalışan yardımcı (yardimcilar\AgIzleyici) toplar; burada yalnız okunur (ag.db, ag-anlik.json) ve
/// engelleme istekleri ag-komut.json ile yardımcıya iletilir. Yardımcı kurulumu/kaldırması tek seferlik Windows izniyle yapılır.
/// </summary>
public static class AgTrafik
{
    public const string GorevAdi = "ALACHEM ag izleyici";
    public static string KurulumKlasoru => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Alachem", "AgIzleyici");
    static string KurulumExe => Path.Combine(KurulumKlasoru, "Alachem.AgIzleyici.exe");
    static string PaketKlasoru => Path.Combine(Veri.Uygulama, "helpers", "AgIzleyici");
    /// <summary>Testler için: veritabanı ve anlık dosya başka klasörden okunabilir.</summary>
    public static string? TestKlasoru { get; set; }
    static string Db => TestKlasoru is { } k ? Path.Combine(k, "ag.db") : Veri.Yol("ag.db");
    static string AnlikDosya => TestKlasoru is { } k ? Path.Combine(k, "ag-anlik.json") : Veri.Yol("ag-anlik.json");
    static readonly object Kilit = new();
    static JsonObject islem = new() { ["state"] = "idle" };

    // ---------- Durum ----------
    public static bool Kurulu => File.Exists(KurulumExe);

    static JsonObject? AnlikOku()
    {
        try { return JsonNode.Parse(File.ReadAllText(AnlikDosya, Encoding.UTF8)) as JsonObject; } catch { return null; }
    }

    static string? Surum(string exe) { try { return File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).ProductVersion?.Split('+')[0] : null; } catch { return null; } }

    static (double Zaman, JsonObject Veri) bugunOnbellek = (0, new JsonObject());

    /// <summary>Panel durumuna eklenen hafif özet: canlı hızlar, şu an aktif uygulamalar, bugünkü toplam, görülmemiş uyarı sayısı.</summary>
    public static JsonObject Anlik()
    {
        var a = AnlikOku();
        var guncel = a is not null && Math.Abs(J.Simdi() - (J.Sayi(a["updated"]) ?? 0)) < 8;
        var d = new JsonObject
        {
            ["installed"] = Kurulu,
            ["running"] = guncel,
            ["helperVersion"] = J.S(a?["version"]),
            ["updateAvailable"] = Kurulu && Surum(KurulumExe) is { } k && Surum(Path.Combine(PaketKlasoru, "Alachem.AgIzleyici.exe")) is { } p && k != p,
            ["down"] = guncel ? J.Sayi(a!["down"]) ?? 0 : 0,
            ["up"] = guncel ? J.Sayi(a!["up"]) ?? 0 : 0,
            ["apps"] = guncel ? J.K(a!["apps"]) : new JsonArray(),
            ["blocked"] = J.K(a?["blocked"]) ?? new JsonArray(),
            ["job"] = J.K(islem),
        };
        if (guncel) SiraliUygulamalar((JsonArray)d["apps"]!);
        if (File.Exists(Db))
        {
            // Okunamazsa da 20 sn beklenir: kilitli veritabanı her panel isteğini 3 sn bekletmesin.
            if (Math.Abs(J.Simdi() - bugunOnbellek.Zaman) > 20) { bugunOnbellek.Zaman = J.Simdi(); try { bugunOnbellek = (J.Simdi(), Bugun()); } catch { } }
            foreach (var (k2, v) in bugunOnbellek.Veri) d[k2] = J.K(v);
        }
        return d;
    }

    static void SiraliUygulamalar(JsonArray apps)
    {
        var s = apps.OfType<JsonObject>().OrderByDescending(x => (J.Sayi(x["down"]) ?? 0) + (J.Sayi(x["up"]) ?? 0)).Select(x => (JsonNode?)x.DeepClone()).ToArray();
        apps.Clear(); foreach (var x in s.Take(12)) apps.Add(x);
    }

    // ---------- Veritabanı okuma ----------
    static SqliteConnection Ac()
    {
        if (!File.Exists(Db)) throw new DeckHatasi("Henüz ağ verisi yok. Ağ izleyicisi kurulduktan birkaç dakika sonra burada görünür.");
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Db, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 3 }.ToString());
        c.Open(); return c;
    }

    static long Simdi => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static long YerelGunBasi(long t) { var y = DateTimeOffset.FromUnixTimeSeconds(t).ToLocalTime(); return new DateTimeOffset(y.Date, y.Offset).ToUnixTimeSeconds(); }

    static List<object?[]> Sorgu(SqliteConnection c, string sql, params (string, object)[] p)
    {
        using var k = c.CreateCommand(); k.CommandText = sql; foreach (var (a, v) in p) k.Parameters.AddWithValue(a, v);
        using var r = k.ExecuteReader(); var l = new List<object?[]>();
        while (r.Read()) { var s = new object?[r.FieldCount]; for (int i = 0; i < s.Length; i++) s[i] = r.IsDBNull(i) ? null : r.GetValue(i); l.Add(s); }
        return l;
    }
    static long L(object? o) => o is null ? 0 : Convert.ToInt64(o, CultureInfo.InvariantCulture);

    static JsonObject Bugun()
    {
        using var c = Ac();
        var bas = YerelGunBasi(Simdi);
        var t = Sorgu(c, "SELECT coalesce(sum(rx),0), coalesce(sum(tx),0) FROM minute WHERE t>=$s", ("$s", bas))[0];
        var ust = Sorgu(c, "SELECT a.name, sum(m.rx+m.tx) b FROM minute m JOIN app a ON a.id=m.app WHERE m.t>=$s GROUP BY a.id ORDER BY b DESC LIMIT 3", ("$s", bas));
        var gor = OkunduNo();
        var yeni = Sorgu(c, "SELECT count(*) FROM event WHERE id>$g", ("$g", gor))[0];
        return new JsonObject
        {
            ["todayDown"] = L(t[0]), ["todayUp"] = L(t[1]),
            ["todayTop"] = new JsonArray(ust.Select(r => (JsonNode?)new JsonObject { ["name"] = (string?)r[0], ["bytes"] = L(r[1]) }).ToArray()),
            ["alerts"] = L(yeni[0]),
        };
    }

    /// <summary>Dönem raporu: zaman çizelgesi, yerel ağ / internet ayrımı, en çok kullanılan siteler ve uygulama listesi
    /// (indirme, yükleme, aktif süre, oturum ya da kullanılan gün sayısı, ilk/son görülme).</summary>
    public static JsonObject Rapor(int saat)
    {
        if (saat is not (1 or 24 or 168 or 720)) throw new DeckHatasi("Geçersiz dönem");
        using var c = Ac();
        long simdi = Simdi, bas = simdi - saat * 3600L;
        bool ince = saat <= 24;                 // dakika tablosu 3 gün saklanır
        string tablo = ince ? "minute" : "hour";
        long kova = saat switch { 1 => 60, 24 => 900, 168 => 3600, _ => 86400 };
        long cizBas = saat == 720 ? YerelGunBasi(bas) : bas / kova * kova;

        var cizgi = Sorgu(c, $"SELECT (t-$c)/$k, sum(rx), sum(tx) FROM {tablo} WHERE t>=$c GROUP BY 1 ORDER BY 1", ("$c", cizBas), ("$k", kova));
        int adet = (int)Math.Ceiling((simdi - cizBas) / (double)kova);
        var seri = new JsonArray();
        var harita = cizgi.ToDictionary(r => L(r[0]), r => (L(r[1]), L(r[2])));
        for (int i = 0; i < adet; i++) { var (rx, tx) = harita.GetValueOrDefault(i); seri.Add(new JsonObject { ["t"] = cizBas + i * kova, ["down"] = rx, ["up"] = tx }); }

        var aktifSql = ince ? "sum(CASE WHEN m.rx+m.tx>=2048 THEN 1 ELSE 0 END)" : "sum(m.active)";
        var uyg = Sorgu(c, $"SELECT a.id, a.path, a.name, a.first, a.last, sum(m.rx), sum(m.tx), {aktifSql}, count(DISTINCT (m.t+$o)/86400) FROM {tablo} m JOIN app a ON a.id=m.app WHERE m.t>=$s GROUP BY a.id ORDER BY sum(m.rx+m.tx) DESC LIMIT 150",
            ("$s", bas), ("$o", (long)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalSeconds));
        Dictionary<long, int> oturum = ince ? Oturumlar(c, bas) : [];
        var engelli = J.Metinler(AnlikOku()?["blocked"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var liste = new JsonArray();
        foreach (var r in uyg)
        {
            var id = L(r[0]); var yol = (string)r[1]!;
            liste.Add(new JsonObject
            {
                ["id"] = id, ["path"] = yol, ["name"] = (string?)r[2], ["first"] = L(r[3]), ["last"] = L(r[4]),
                ["down"] = L(r[5]), ["up"] = L(r[6]), ["activeMinutes"] = L(r[7]), ["days"] = L(r[8]),
                ["sessions"] = oturum.TryGetValue(id, out var o) ? o : null, ["blocked"] = engelli.Contains(yol), ["system"] = Sistem(yol),
            });
        }
        long gunBas = bas / 86400 * 86400;
        var lan = Sorgu(c, "SELECT lan, sum(rx), sum(tx) FROM host WHERE day>=$d GROUP BY lan", ("$d", gunBas));
        var siteler = Sorgu(c, "SELECT coalesce(name, ip) h, max(lan), sum(rx), sum(tx), count(DISTINCT app) FROM host WHERE day>=$d GROUP BY h ORDER BY sum(rx+tx) DESC LIMIT 12", ("$d", gunBas));
        var top = Sorgu(c, $"SELECT coalesce(sum(rx),0), coalesce(sum(tx),0) FROM {tablo} WHERE t>=$s", ("$s", bas))[0];
        return new JsonObject
        {
            ["hours"] = saat, ["from"] = bas, ["to"] = simdi, ["bucket"] = kova,
            ["down"] = L(top[0]), ["up"] = L(top[1]), ["series"] = seri, ["apps"] = liste,
            ["lan"] = new JsonObject { ["local"] = lan.Where(x => L(x[0]) == 1).Sum(x => L(x[1]) + L(x[2])), ["internet"] = lan.Where(x => L(x[0]) == 0).Sum(x => L(x[1]) + L(x[2])) },
            ["hosts"] = new JsonArray(siteler.Select(h => (JsonNode?)new JsonObject { ["host"] = (string?)h[0], ["lan"] = L(h[1]) == 1, ["down"] = L(h[2]), ["up"] = L(h[3]), ["apps"] = L(h[4]) }).ToArray()),
        };
    }

    static bool Sistem(string yol) => yol == "System" || yol.StartsWith('?') || yol.Contains(@"\Windows\System32\", StringComparison.OrdinalIgnoreCase) || yol.Contains(@"\Windows\SysWOW64\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Oturum: 2 KB üstü trafik olan dakikalar; aralarında 5 dakikadan uzun boşluk yeni oturum başlatır.</summary>
    public static List<(long Bas, long Son, long Al, long Gon)> OturumBul(IEnumerable<(long T, long Al, long Gon)> dakikalar, long bosluk = 300)
    {
        var l = new List<(long, long, long, long)>();
        foreach (var (t, al, gon) in dakikalar.Where(x => x.Al + x.Gon >= 2048).OrderBy(x => x.T))
        {
            if (l.Count > 0 && t - l[^1].Item2 <= bosluk) { var s = l[^1]; l[^1] = (s.Item1, t, s.Item3 + al, s.Item4 + gon); }
            else l.Add((t, t, al, gon));
        }
        return l;
    }

    static Dictionary<long, int> Oturumlar(SqliteConnection c, long bas)
    {
        var d = new Dictionary<long, List<(long, long, long)>>();
        foreach (var r in Sorgu(c, "SELECT app, t, rx, tx FROM minute WHERE t>=$s", ("$s", bas)))
        {
            var a = L(r[0]); if (!d.TryGetValue(a, out var l)) d[a] = l = [];
            l.Add((L(r[1]), L(r[2]), L(r[3])));
        }
        return d.ToDictionary(x => x.Key, x => OturumBul(x.Value).Count);
    }

    /// <summary>Tek uygulama: zaman çizelgesi, bağlandığı siteler, son oturumlar, haftanın günü × saat kullanım haritası (son 30 gün), özet.</summary>
    public static JsonObject Uygulama(long id, int saat)
    {
        if (saat is not (1 or 24 or 168 or 720)) throw new DeckHatasi("Geçersiz dönem");
        using var c = Ac();
        var a = Sorgu(c, "SELECT id, path, name, first, last FROM app WHERE id=$i", ("$i", id)).FirstOrDefault() ?? throw new DeckHatasi("Uygulama bulunamadı");
        long simdi = Simdi, bas = simdi - saat * 3600L; bool ince = saat <= 24; string tablo = ince ? "minute" : "hour";
        long kova = saat switch { 1 => 60, 24 => 900, 168 => 3600, _ => 86400 };
        long cizBas = saat == 720 ? YerelGunBasi(bas) : bas / kova * kova;
        var cizgi = Sorgu(c, $"SELECT (t-$c)/$k, sum(rx), sum(tx) FROM {tablo} WHERE app=$i AND t>=$c GROUP BY 1", ("$c", cizBas), ("$k", kova), ("$i", id)).ToDictionary(r => L(r[0]), r => (L(r[1]), L(r[2])));
        int adet = (int)Math.Ceiling((simdi - cizBas) / (double)kova);
        var seri = new JsonArray(); for (int i = 0; i < adet; i++) { var (rx, tx) = cizgi.GetValueOrDefault(i); seri.Add(new JsonObject { ["t"] = cizBas + i * kova, ["down"] = rx, ["up"] = tx }); }

        var siteler = Sorgu(c, "SELECT ip, max(name), max(lan), sum(rx), sum(tx), max(day) FROM host WHERE app=$i AND day>=$d GROUP BY ip ORDER BY sum(rx+tx) DESC LIMIT 60", ("$i", id), ("$d", bas / 86400 * 86400));
        var dk = Sorgu(c, "SELECT t, rx, tx FROM minute WHERE app=$i AND t>=$s", ("$i", id), ("$s", simdi - 3 * 86400)).Select(r => (L(r[0]), L(r[1]), L(r[2])));
        var oturumlar = OturumBul(dk);
        var ofs = (long)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalSeconds;
        var isi = new long[7, 24]; long ay = simdi - 30 * 86400L;
        foreach (var r in Sorgu(c, "SELECT t, rx+tx, active FROM hour WHERE app=$i AND t>=$s", ("$i", id), ("$s", ay)))
        {
            var y = DateTimeOffset.FromUnixTimeSeconds(L(r[0])).ToOffset(TimeSpan.FromSeconds(ofs));
            isi[((int)y.DayOfWeek + 6) % 7, y.Hour] += L(r[1]);
        }
        var harita = new JsonArray(); for (int g = 0; g < 7; g++) { var s = new JsonArray(); for (int h = 0; h < 24; h++) s.Add(isi[g, h]); harita.Add(s); }
        var ozet = Sorgu(c, "SELECT coalesce(sum(rx),0), coalesce(sum(tx),0), coalesce(sum(active),0), count(DISTINCT (t+$o)/86400) FROM hour WHERE app=$i AND t>=$s AND rx+tx>0", ("$i", id), ("$s", ay), ("$o", ofs))[0];
        var donem = Sorgu(c, $"SELECT coalesce(sum(rx),0), coalesce(sum(tx),0) FROM {tablo} WHERE app=$i AND t>=$s", ("$i", id), ("$s", bas))[0];
        var yol = (string)a[1]!;
        var engelli = J.Metinler(AnlikOku()?["blocked"]).Contains(yol, StringComparer.OrdinalIgnoreCase);
        var canli = J.Dizi(AnlikOku()?["apps"]).OfType<JsonObject>().FirstOrDefault(x => string.Equals(J.S(x["path"]), yol, StringComparison.OrdinalIgnoreCase));
        return new JsonObject
        {
            ["id"] = id, ["path"] = yol, ["name"] = (string?)a[2], ["first"] = L(a[3]), ["last"] = L(a[4]), ["system"] = Sistem(yol),
            ["blocked"] = engelli, ["canBlock"] = !Sistem(yol) && yol.EndsWith(".exe", StringComparison.OrdinalIgnoreCase),
            ["live"] = canli?.DeepClone(), ["hours"] = saat, ["bucket"] = kova, ["down"] = L(donem[0]), ["up"] = L(donem[1]), ["series"] = seri,
            ["month"] = new JsonObject { ["down"] = L(ozet[0]), ["up"] = L(ozet[1]), ["activeMinutes"] = L(ozet[2]), ["days"] = L(ozet[3]) },
            ["heatmap"] = harita,
            ["sessions"] = new JsonArray(oturumlar.OrderByDescending(o => o.Bas).Take(25).Select(o => (JsonNode?)new JsonObject { ["start"] = o.Bas, ["end"] = o.Son + 60, ["down"] = o.Al, ["up"] = o.Gon }).ToArray()),
            ["hosts"] = new JsonArray(siteler.Select(h => (JsonNode?)new JsonObject { ["ip"] = (string?)h[0], ["host"] = (string?)h[1], ["lan"] = L(h[2]) == 1, ["down"] = L(h[3]), ["up"] = L(h[4]), ["last"] = L(h[5]) }).ToArray()),
        };
    }

    // ---------- Uyarılar ----------
    static long OkunduNo() => (long)(J.Sayi(Veri.OkuNesne("ag-goruldu.json")["last"]) ?? 0);

    public static JsonObject Olaylar()
    {
        using var c = Ac(); var gor = OkunduNo();
        var l = Sorgu(c, "SELECT e.id, e.t, e.kind, e.text, a.id, a.name, a.path FROM event e LEFT JOIN app a ON a.id=e.app ORDER BY e.id DESC LIMIT 60");
        return new JsonObject
        {
            ["events"] = new JsonArray(l.Select(r => (JsonNode?)new JsonObject { ["id"] = L(r[0]), ["t"] = L(r[1]), ["kind"] = (string?)r[2], ["text"] = (string?)r[3], ["app"] = r[4] is null ? null : L(r[4]), ["name"] = (string?)r[5], ["path"] = (string?)r[6], ["new"] = L(r[0]) > gor }).ToArray()),
        };
    }

    // ---------- İstekler ----------
    public static JsonObject Degistir(JsonObject body)
    {
        var a = J.S(body["action"]) ?? throw new DeckHatasi("'action'");
        switch (a)
        {
            case "install": YardimciIslem(true); break;
            case "uninstall": YardimciIslem(false); break;
            case "seen":
                {
                    using var c = Ac(); var son = L(Sorgu(c, "SELECT coalesce(max(id),0) FROM event")[0][0]);
                    Veri.Yaz("ag-goruldu.json", new JsonObject { ["last"] = son }); bugunOnbellek = (0, new JsonObject()); break;
                }
            case "block" or "unblock":
                {
                    var yol = J.S(body["path"]) ?? throw new DeckHatasi("Uygulama yolu gerekli");
                    if (!J.Dogru(body["confirm"]) && a == "block") throw new DeckHatasi("Engelleme onayı gerekli");
                    var sonuc = Komut(a, yol);
                    return new JsonObject { ["ok"] = true, ["message"] = sonuc, ["traffic"] = Anlik() };
                }
            default: throw new DeckHatasi("Bilinmeyen ağ işlemi");
        }
        return Anlik();
    }

    internal static string Komut(string islem, string yol)
    {
        if (!Kurulu || !J.Dogru(Anlik()["running"])) throw new DeckHatasi("Ağ izleyicisi çalışmıyor.");
        var id = Guid.NewGuid().ToString("N");
        lock (Kilit)
        {
            var sonucDosya = Veri.Yol("ag-komut-sonuc.json");
            try { File.Delete(sonucDosya); } catch { }
            Veri.Yaz("ag-komut.json", new JsonObject { ["id"] = id, ["action"] = islem, ["path"] = yol });
            for (int i = 0; i < 60; i++)
            {
                Thread.Sleep(100);
                try
                {
                    if (File.Exists(sonucDosya) && JsonNode.Parse(File.ReadAllText(sonucDosya)) is JsonObject s && J.S(s["id"]) == id)
                        return J.Dogru(s["ok"]) ? J.S(s["message"]) ?? "Tamam" : throw new DeckHatasi(J.S(s["message"]) ?? "İşlem yapılamadı");
                }
                catch (IOException) { }
            }
        }
        throw new DeckHatasi("Ağ izleyicisi yanıt vermedi.");
    }

    /// <summary>Kurulum / kaldırma: yönetici PowerShell betiği (Windows izin penceresi bir kez çıkar).
    /// Kurulum: paket → C:\Program Files\Alachem\AgIzleyici, oturum açılışında en yüksek yetkiyle çalışan zamanlanmış görev, hemen başlatma.
    /// Kaldırma: görev, klasör ve ALACHEM güvenlik duvarı kuralları silinir (toplanan veri kullanıcı klasöründe kalır).</summary>
    static void YardimciIslem(bool kur)
    {
        if (kur && !File.Exists(Path.Combine(PaketKlasoru, "Alachem.AgIzleyici.exe"))) throw new DeckHatasi("Ağ izleyicisi paketi bulunamadı (helpers\\AgIzleyici).");
        if (J.S(islem["state"]) == "running") throw new DeckHatasi("Önceki işlem sürüyor.");
        var kullanici = WindowsIdentity.GetCurrent().Name;
        string Q(string s) => "'" + s.Replace("'", "''") + "'";
        var betik = new StringBuilder();
        betik.AppendLine("$ErrorActionPreference='Stop'");
        betik.AppendLine($"$gorev={Q(GorevAdi)}; $hedef={Q(KurulumKlasoru)}");
        betik.AppendLine("Get-ScheduledTask -TaskName $gorev -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue");
        betik.AppendLine("Get-Process -Name 'Alachem.AgIzleyici' -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 600");
        if (kur)
        {
            betik.AppendLine("New-Item -ItemType Directory -Force $hedef | Out-Null");
            betik.AppendLine($"Copy-Item -Path (Join-Path {Q(PaketKlasoru)} '*') -Destination $hedef -Recurse -Force");
            betik.AppendLine($"$a=New-ScheduledTaskAction -Execute (Join-Path $hedef 'Alachem.AgIzleyici.exe') -Argument {Q("--veri \"" + Veri.Klasor + "\"")}");
            betik.AppendLine($"$t=New-ScheduledTaskTrigger -AtLogOn -User {Q(kullanici)}");
            betik.AppendLine($"$p=New-ScheduledTaskPrincipal -UserId {Q(kullanici)} -LogonType Interactive -RunLevel Highest");
            betik.AppendLine("$s=New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 5 -RestartInterval (New-TimeSpan -Minutes 1) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -Priority 7");
            betik.AppendLine("Register-ScheduledTask -TaskName $gorev -Action $a -Trigger $t -Principal $p -Settings $s -Description 'ALACHEM TabletDeck ağ izleyicisi: uygulama başına ağ trafiği ve internet engelleme.' -Force | Out-Null");
            betik.AppendLine("Start-ScheduledTask -TaskName $gorev");
        }
        else
        {
            betik.AppendLine("Unregister-ScheduledTask -TaskName $gorev -Confirm:$false -ErrorAction SilentlyContinue");
            betik.AppendLine("Get-NetFirewallRule -Group 'ALACHEM' -ErrorAction SilentlyContinue | Remove-NetFirewallRule");
            // Engeller WFP filtresi olarak durur (Kaspersky gibi bir duvar varken de işlesin diye); yardımcı kendisi siler.
            betik.AppendLine("$x=Join-Path $hedef 'Alachem.AgIzleyici.exe'; if(Test-Path $x){ Start-Process $x -ArgumentList '--temizle' -Wait -WindowStyle Hidden }");
            betik.AppendLine("Remove-Item -Recurse -Force $hedef -ErrorAction SilentlyContinue");
        }
        var dosya = Path.Combine(Path.GetTempPath(), "alachem-ag-" + (kur ? "kur" : "kaldir") + "-" + Guid.NewGuid().ToString("N")[..8] + ".ps1");
        File.WriteAllText(dosya, betik.ToString(), new UTF8Encoding(true));
        islem = new JsonObject { ["state"] = "running", ["action"] = kur ? "install" : "uninstall", ["message"] = "Windows izni bekleniyor…" };
        _ = Task.Run(() =>
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{dosya}\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })!;
                p.WaitForExit(120_000);
                var ok = p.HasExited && p.ExitCode == 0 && (kur ? Kurulu : !Kurulu);
                islem = new JsonObject { ["state"] = ok ? "done" : "error", ["action"] = kur ? "install" : "uninstall", ["message"] = ok ? (kur ? "Ağ izleyicisi kuruldu ve çalışıyor." : "Ağ izleyicisi kaldırıldı.") : "İşlem tamamlanamadı." };
            }
            catch (System.ComponentModel.Win32Exception) { islem = new JsonObject { ["state"] = "error", ["message"] = "Windows izni verilmedi." }; }
            catch (Exception e) { islem = new JsonObject { ["state"] = "error", ["message"] = J.Kisalt(e.Message, 140) }; }
            finally { try { File.Delete(dosya); } catch { } }
        });
    }
}
