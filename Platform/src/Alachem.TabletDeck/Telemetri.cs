using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Canlı panel durumu (server.py STATE) ve onu dolduran arka plan işleri.</summary>
public static class Durum
{
    public static readonly object Kilit = new();
    public static readonly JsonObject S = new()
    {
        ["cpu"] = null, ["ram"] = null, ["gpu"] = null, ["temperature"] = null, ["cpuTemperature"] = null, ["fps"] = null, ["fpsLow"] = null, ["latency"] = null, ["pcLatency"] = null,
        ["sensors"] = new JsonArray(), ["applications"] = new JsonArray(), ["frameview"] = "Başlatılıyor", ["updated"] = null, ["catalogStatus"] = "Taranıyor",
    };
    public static JsonObject Kopya() { lock (Kilit) return (JsonObject)S.DeepClone(); }
    public static void Yaz(string k, JsonNode? v) { lock (Kilit) S[k] = v; }
    public static void Guncelle(JsonObject d) { lock (Kilit) foreach (var (k, v) in d) S[k] = v?.DeepClone(); }
    public static JsonObject Oyun() { lock (Kilit) return S["gameDetection"]?.DeepClone() as JsonObject ?? []; }
    public static bool OyunAcik => J.Dogru(Oyun()["active"]);
}

/// <summary>NVIDIA tek okuyucu (gpu_feed.py): panel veya oyun gerekmiyorsa nvidia-smi durdurulur.</summary>
public sealed class NvidiaAkis
{
    public static readonly NvidiaAkis Ana = new();
    static readonly string[] Anahtarlar = ["gpuName", "gpu", "temperature", "gpuClock", "memoryClock", "vramUsed", "vramTotal", "gpuPower", "gpuPowerLimit", "fanPercent", "driver"];
    const string Alanlar = "name,utilization.gpu,temperature.gpu,clocks.gr,clocks.mem,memory.used,memory.total,power.draw,power.limit,fan.speed,driver_version";
    readonly object kilit = new();
    Process? surec; JsonObject deger = []; long damga, baslangic, yeniden; readonly Dictionary<string, double> kapasite = []; long kapasiteYeniden;

    public static JsonObject Coz(string satir)
    {
        var parca = satir.Split(',');
        if (parca.Length != Anahtarlar.Length) throw new FormatException("Eksik GPU ölçümü");
        var o = new JsonObject();
        for (int i = 0; i < parca.Length; i++)
        {
            var v = parca[i].Trim(); var k = Anahtarlar[i];
            if (k is "gpuName" or "driver") { o[k] = v; continue; }
            o[k] = double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : null;
        }
        return o;
    }

    public double? Kapasite(string? ad)
    {
        if (string.IsNullOrEmpty(ad)) return null;
        lock (kilit)
        {
            if (kapasite.TryGetValue(ad, out var v)) return v;
            if (Environment.TickCount64 < kapasiteYeniden) return null;
            kapasiteYeniden = Environment.TickCount64 + 300_000;
        }
        try
        {
            var r = Surec.Calistir("nvidia-smi", ["--query-gpu=name,memory.total", "--format=csv,noheader,nounits"], 3);
            if (r.Kod == 0)
                foreach (var satir in r.Metin.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = satir.Split(',');
                    if (p.Length == 2 && double.TryParse(p[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) && d is > 0 and < 1048576)
                        lock (kilit) kapasite[p[0].Trim()] = d;
                }
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or TimeoutException or InvalidOperationException) { }
        lock (kilit) return kapasite.TryGetValue(ad, out var x) ? x : null;
    }

    public JsonObject Ornek()
    {
        lock (kilit)
        {
            // Uykudan ya da sürücü güncellemesinden sonra nvidia-smi açık kalıp ölçüm vermeyebilir; 30 sn susarsa yenilenir.
            if (surec is { } eski && (eski.HasExited || Environment.TickCount64 - Math.Max(damga, baslangic) > 30_000)) { surec = null; Kapat(eski); }
            if (surec is null && !Dur.Kaynak.IsCancellationRequested && Environment.TickCount64 >= yeniden)
            {
                yeniden = Environment.TickCount64 + 15_000;
                try
                {
                    // Çalışma klasörü program klasörü olursa açık kalan nvidia-smi güncellemeyi kilitler
                    var b = new ProcessStartInfo("nvidia-smi") { WorkingDirectory = Path.GetTempPath(), UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    foreach (var a in new[] { "--id=0", "--query-gpu=" + Alanlar, "--format=csv,noheader,nounits", "--loop-ms=3000" }) b.ArgumentList.Add(a);
                    var p = Process.Start(b)!; surec = p; baslangic = Environment.TickCount64;
                    p.ErrorDataReceived += (_, _) => { }; p.BeginErrorReadLine();
                    new Thread(() => Oku(p)) { IsBackground = true, Name = "NVIDIA-vendor-reader" }.Start();
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { surec = null; }
            }
            if (Environment.TickCount64 - damga < 9000) return (JsonObject)deger.DeepClone();
            var o = new JsonObject();
            foreach (var k in Anahtarlar) o[k] = k is "gpuName" or "driver" or "vramTotal" ? deger[k]?.DeepClone() : null;
            return o;
        }
    }

    void Oku(Process p)
    {
        try
        {
            string? satir;
            while ((satir = p.StandardOutput.ReadLine()) is not null)
            {
                JsonObject v; try { v = Coz(satir); } catch (FormatException) { continue; }
                lock (kilit) if (ReferenceEquals(surec, p)) { deger = v; damga = Environment.TickCount64; }
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
    }

    public void Duraklat()
    {
        Process? p;
        lock (kilit) { p = surec; surec = null; yeniden = 0; damga = 0; }
        if (p is not null) Kapat(p);
    }

    static void Kapat(Process p)
    {
        try { if (!p.HasExited) { p.Kill(); p.WaitForExit(1000); } } catch { } finally { p.Dispose(); }
    }
}

/// <summary>Donanım sensörleri: ALACHEM yönetici yardımcısı (Alachem.AgIzleyici, LibreHardwareMonitorLib) donanim-live.json'a
/// MSI Afterburner MAHM yayınıyla aynı şemada (aynı ölçüm kimlikleri) yazar. MSI Afterburner gerekmez.</summary>
public static class Afterburner
{
    public static JsonObject Anlik()
    {
        var v = Veri.OkuNesne(Veri.KokYol("donanim-live.json"));
        var gecen = J.Simdi() - (J.Sayi(v["updated"]) ?? 0);
        return gecen is >= 0 and < 10 ? v : new JsonObject { ["available"] = false, ["sensors"] = new JsonArray() };
    }

    public static JsonObject Olcumler(JsonObject v)
    {
        if (!J.Dogru(v["available"])) return [];
        var satirlar = J.Dizi(v["sensors"]).OfType<JsonObject>().Where(r => J.SayiMi(r["value"])).ToList();
        var gpular = J.Dizi(v["gpus"]).OfType<JsonObject>().ToList();
        var gpu = gpular.FirstOrDefault(g => (J.S(g["identity"]) ?? "").Contains("VEN_10DE") || (J.S(g["name"]) ?? "").Contains("nvidia", StringComparison.OrdinalIgnoreCase)) ?? gpular.FirstOrDefault() ?? [];
        var indeks = J.Sayi(gpu["index"]) ?? 0;
        double? Oku(long kimlik, bool cpu = false)
        {
            var bulunan = satirlar.Where(r => J.Sayi(r["id"]) == kimlik && (cpu || J.Sayi(r["gpu"]) == indeks)).ToList();
            if (bulunan.Count == 0) return null;
            if (cpu)
            {
                var tam = bulunan.FirstOrDefault(r => (J.S(r["name"]) ?? "").ToLowerInvariant() is "cpu temperature" or "cpu usage" or "cpu clock" or "cpu power");
                if (tam is not null) return J.Sayi(tam["value"]);
                if (kimlik == 0x80) return bulunan.Max(r => J.Sayi(r["value"])!.Value);
                if (kimlik is 0x90 or 0xa0) return bulunan.Average(r => J.Sayi(r["value"])!.Value);
                return null;
            }
            return J.Sayi(bulunan[0]["value"]);
        }
        var s = new JsonObject();
        if (J.S(gpu["name"]) is { Length: > 0 } ad) s["gpuName"] = ad;
        if (J.Sayi(gpu["memoryMB"]) is double mb && mb != 0) s["vramTotal"] = mb;
        foreach (var (k, id) in new (string, long)[] { ("gpu", 0x30), ("temperature", 0), ("gpuClock", 0x20), ("memoryClock", 0x22), ("vramUsed", 0x31), ("gpuPower", 0x61), ("fanPercent", 0x10) })
            if (Oku(id) is double d) s[k] = d;
        foreach (var (k, id) in new (string, long)[] { ("cpuTemperature", 0x80), ("cpu", 0x90), ("cpuClockLive", 0xa0), ("cpuPower", 0x100) })
            if (Oku(id, true) is double d) s[k] = d;
        var volt = satirlar.FirstOrDefault(r => J.Sayi(r["id"]) == 0x40 && J.Sayi(r["gpu"]) == indeks);
        if (volt is not null && (J.S(volt["unit"]) ?? "").ToLowerInvariant() is "v" or "mv")
            s["gpuVoltage"] = J.Sayi(volt["value"])!.Value / ((J.S(volt["unit"]) ?? "").ToLowerInvariant() == "mv" ? 1000 : 1);
        return s;
    }

    static readonly Dictionary<long, string> Turler = new() { [0] = "Temperature", [0x80] = "Temperature", [0x20] = "Clock", [0x22] = "Clock", [0xa0] = "Clock", [0x30] = "Load", [0x90] = "Load", [0x61] = "Power", [0x100] = "Power", [0x11] = "Fan" };
    public static JsonArray SensorSatirlari(JsonObject v)
    {
        var a = new JsonArray(); int i = 0;
        foreach (var r in J.Dizi(v["sensors"]))
        {
            if (r is JsonObject o && J.Tam(o["id"], out var id) && Turler.TryGetValue(id, out var tur))
                a.Add(new JsonObject { ["Name"] = J.K(o["name"]), ["HardwareName"] = "ALACHEM sensörleri", ["SensorType"] = tur, ["Value"] = J.K(o["value"]), ["Parent"] = "/alachem/" + (id is 0x80 or 0x90 or 0xa0 or 0x100 ? "cpu" : "gpu"), ["Identifier"] = "/alachem/" + i });
            i++;
        }
        return a;
    }
}

/// <summary>Açık LibreHardwareMonitor / OpenHardwareMonitor WMI yayınını okur (sensor_provider.py).</summary>
public static class WmiSensor
{
    static ManagementScope? baglanti; static long yeniden;
    public static JsonArray Oku()
    {
        try
        {
            var onbellek = Veri.OkuNesne("sensors.json");
            if (J.Simdi() - (J.Sayi(onbellek["updated"]) ?? 0) < 12 && onbellek["sensors"] is JsonArray a) return (JsonArray)a.DeepClone();
        }
        catch { }
        if (baglanti is null)
        {
            if (Environment.TickCount64 < yeniden) return [];
            yeniden = Environment.TickCount64 + 30_000;
            foreach (var ns in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
                try { var s = new ManagementScope(ns); s.Connect(); baglanti = s; break; } catch { }
        }
        if (baglanti is null) return [];
        try
        {
            var l = new JsonArray();
            using var ara = new ManagementObjectSearcher(baglanti, new ObjectQuery("SELECT Name,SensorType,Value,Parent,Identifier FROM Sensor"));
            foreach (ManagementObject s in ara.Get())
                using (s)
                {
                    double? v = s["Value"] is { } x ? Convert.ToDouble(x, CultureInfo.InvariantCulture) : null;
                    l.Add(new JsonObject { ["Name"] = s["Name"]?.ToString(), ["SensorType"] = s["SensorType"]?.ToString(), ["Value"] = J.D(v), ["Parent"] = s["Parent"]?.ToString(), ["Identifier"] = s["Identifier"]?.ToString() });
                }
            return l;
        }
        catch { baglanti = null; return []; }
    }
}

/// <summary>Windows ölçümleri (psutil karşılıkları).</summary>
public static class Olcum
{
    static InstanceDataCollection? onceki; static PerformanceCounter? performans; static double? azamiMhz; static bool hizHazir;
    static readonly object kilit = new();

    /// <summary>Toplam ve çekirdek yükleri tek okumayla: ayrı sayaçların her biri bütün kategoriyi yeniden okur (16 çekirdekte 78 ms, böyle 3 ms).
    /// Windows sayaçları bozuksa boş döner, öteki ölçümler sürer.</summary>
    public static (double? Toplam, JsonArray Cekirdekler) Islemci()
    {
        lock (kilit)
            try
            {
                var eski = onceki; var yeni = onceki = new PerformanceCounterCategory("Processor").ReadCategory()["% Processor Time"];
                double? Oran(string ad) => eski?[ad] is { } a && yeni?[ad] is { } b ? Math.Round(Math.Clamp(CounterSample.Calculate(a.Sample, b.Sample), 0, 100), 1) : null;
                return (Oran("_Total"), J.DiziYap(Enumerable.Range(0, Environment.ProcessorCount).Select(i => Oran(i.ToString(CultureInfo.InvariantCulture))).Where(x => x is not null).Select(J.D)));
            }
            catch { onceki = null; return (null, []); }
    }

    public static double? CpuMhz()
    {
        lock (kilit)
        {
            if (!hizHazir)
            {
                hizHazir = true;
                try { performans = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total"); performans.NextValue(); } catch { performans = null; }
                try { using var s = new ManagementObjectSearcher("SELECT MaxClockSpeed FROM Win32_Processor"); foreach (ManagementObject o in s.Get()) using (o) { azamiMhz = Convert.ToDouble(o["MaxClockSpeed"], CultureInfo.InvariantCulture); break; } } catch { }
            }
            try { return azamiMhz is double m && performans is not null ? Math.Round(m * performans.NextValue() / 100) : azamiMhz; } catch { return azamiMhz; }
        }
    }

    public static JsonArray Diskler()
    {
        var l = new JsonArray();
        foreach (var d in DriveInfo.GetDrives())
        {
            if (d.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
            try
            {
                if (!d.IsReady || string.IsNullOrEmpty(d.DriveFormat)) continue;
                long toplamB = d.TotalSize, bos = d.TotalFreeSpace, kullanilan = toplamB - bos;
                l.Add(new JsonObject { ["path"] = d.Name, ["total"] = toplamB, ["used"] = kullanilan, ["free"] = bos, ["percent"] = toplamB > 0 ? Math.Round(kullanilan * 100.0 / toplamB, 1) : 0, ["type"] = d.DriveFormat });
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return l;
    }

    /// <summary>Bağdaştırıcı başına bayt sayaçları. Windows her süzgeç sürücüsünü ("…-QoS Packet Scheduler-0000") aynı sayaçla ayrı bağdaştırıcı
    /// listeler, tünel trafiği de fiziksel karttan ikinci kez geçer; bunlar toplanırsa hız kat kat fazla görünür.</summary>
    public static Dictionary<string, (long A, long G)> Ag()
    {
        var l = new Dictionary<string, (long A, long G)>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            try
            {
                if (!AgSayilir(n.NetworkInterfaceType, n.Description)) continue;
                var mac = n.GetPhysicalAddress().ToString(); var k = mac.Length > 0 ? mac : n.Id;   // Hyper-V anahtarı kartın adresini paylaşır
                var s = n.GetIPStatistics(); var o = l.GetValueOrDefault(k); l[k] = (Math.Max(o.A, s.BytesReceived), Math.Max(o.G, s.BytesSent));
            }
            catch { }
        return l;
    }

    internal static bool AgSayilir(NetworkInterfaceType tur, string aciklama) =>
        tur is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or (NetworkInterfaceType)53)   // 53: sanal (Tailscale, WireGuard)
        && !System.Text.RegularExpressions.Regex.IsMatch(aciklama, @"-\d{4}$");

    /// <summary>İki okuma arasındaki bayt. Yeni takılan kart ve sıfırlanan sayaç (uyku, çıkarıp takma) sıçrama ya da eksi hız üretmez.</summary>
    internal static (long A, long G) AgFarki(Dictionary<string, (long A, long G)> eski, Dictionary<string, (long A, long G)> yeni)
    {
        long a = 0, g = 0;
        foreach (var (k, y) in yeni)
            if (eski.TryGetValue(k, out var e)) { a += Math.Max(0, y.A - e.A); g += Math.Max(0, y.G - e.G); }
        return (a, g);
    }
}

/// <summary>server.py iş parçacıkları.</summary>
public static class Isciler
{
    public static void Telemetri()
    {
        Dictionary<string, (long A, long G)>? eskiAg = null; long son = Environment.TickCount64; Olcum.Islemci();
        while (!Dur.Istendi)
        {
            var oyun = Durum.OyunAcik; bool izle = Izleyici.Gerekli, sistem = Kapi.Acik("system") || izle, ag = Kapi.Acik("network") || izle, disk = Kapi.Acik("storage") || izle, fps = Kapi.Acik("fps") && oyun;
            if (!(sistem || ag || disk || fps) || (!Kapi.Etkilesimli && !oyun && !izle)) { NvidiaAkis.Ana.Duraklat(); eskiAg = null; if (Dur.Bekle(2)) return; continue; }
            try
            {
                var simdi = Environment.TickCount64; var d = new JsonObject { ["updated"] = J.Simdi() };
                if (sistem || fps)
                {
                    var (top, bos) = Yerel.Bellek();
                    var (yuk, cekirdek) = Olcum.Islemci(); d["cpu"] = J.D(yuk); d["ram"] = Math.Round((top - bos) * 100.0 / top, 1); d["ramUsed"] = (double)(top - bos); d["ramTotal"] = (double)top;
                    if (sistem) { d["cores"] = cekirdek; d["cpuClock"] = J.D(Olcum.CpuMhz()); }
                    // Kaynak değişince ya da yardımcı durunca eski kaynağın son değeri ekranda donmasın.
                    foreach (var k in new[] { "gpu", "temperature", "gpuClock", "memoryClock", "vramUsed", "vramTotal", "gpuPower", "gpuPowerLimit", "gpuVoltage", "fanPercent" }) d[k] = null;
                    var paylasim = Afterburner.Anlik(); var esle = Afterburner.Olcumler(paylasim);
                    try
                    {
                        if (!new[] { "gpu", "temperature", "gpuClock", "gpuPower" }.All(esle.ContainsKey)) foreach (var (k, v) in NvidiaAkis.Ana.Ornek()) d[k] = v?.DeepClone();
                        else NvidiaAkis.Ana.Duraklat();
                    }
                    catch { }
                    foreach (var (k, v) in esle) d[k] = v?.DeepClone();
                    d["sensorSource"] = esle.Count > 0 ? "ALACHEM sensörleri" : "Windows / yerel sensörler";
                    if (J.Sayi(d["vramTotal"]) is null or 0)
                    {
                        string? ad = J.S(d["gpuName"]); if (string.IsNullOrEmpty(ad)) lock (Durum.Kilit) ad = J.S(Durum.S["gpuName"]);
                        d["vramTotal"] = J.D(NvidiaAkis.Ana.Kapasite(ad));
                    }
                }
                else NvidiaAkis.Ana.Duraklat();
                if (ag)
                {
                    var n = Olcum.Ag(); var sure = Math.Max(.1, (simdi - son) / 1000.0);
                    var fark = eskiAg is null ? default : Olcum.AgFarki(eskiAg, n);
                    d["download"] = fark.A / sure; d["upload"] = fark.G / sure;
                    eskiAg = n; son = simdi;
                }
                else eskiAg = null;
                if (disk) d["disks"] = Olcum.Diskler();
                lock (Durum.Kilit)
                {
                    foreach (var (k, v) in d) Durum.S[k] = v?.DeepClone();
                    if (ag)
                    {
                        var gecmis = Durum.S["networkHistory"] as JsonArray ?? [];
                        gecmis.Add(new JsonObject { ["time"] = J.Simdi(), ["download"] = d["download"]!.DeepClone(), ["upload"] = d["upload"]!.DeepClone() });
                        while (gecmis.Count > 450) gecmis.RemoveAt(0);
                        Durum.S["networkHistory"] = gecmis;
                    }
                }
            }
            catch (Exception) when (!Dur.Istendi) { Durum.Yaz("updated", null); }
            if (Dur.Bekle(Kapi.Aralik(2, 4))) return;
        }
    }

    public static void Sensorler()
    {
        while (!Dur.Istendi)
        {
            var oyun = Durum.OyunAcik; var izle = Izleyici.Gerekli;
            if (!(Kapi.Acik("system") || izle || (Kapi.Acik("fps") && oyun)) || (!Kapi.Etkilesimli && !oyun && !izle)) { if (Dur.Bekle(2)) return; continue; }
            JsonObject paylasim = [], esle = [];
            try
            {
                paylasim = Afterburner.Anlik(); esle = Afterburner.Olcumler(paylasim);
                if (new[] { "cpuTemperature", "cpuPower", "cpuClockLive" }.All(esle.ContainsKey))
                {
                    lock (Durum.Kilit) { Durum.S["sensors"] = Afterburner.SensorSatirlari(paylasim); foreach (var k in new[] { "cpuTemperature", "cpuPower", "cpuClockLive" }) Durum.S[k] = esle[k]!.DeepClone(); }
                    if (Dur.Bekle(4)) return; continue;
                }
                var satirlar = WmiSensor.Oku().OfType<JsonObject>().ToList();
                bool Cpu(JsonObject s) => (J.S(s["Parent"]) ?? "").Contains("cpu", StringComparison.OrdinalIgnoreCase);
                var sicak = satirlar.Where(s => J.S(s["SensorType"]) == "Temperature" && Cpu(s) && J.SayiMi(s["Value"])).ToList();
                double? paket = sicak.FirstOrDefault(s => (J.S(s["Name"]) ?? "").Contains("package", StringComparison.OrdinalIgnoreCase)) is { } p ? J.Sayi(p["Value"]) : sicak.Count > 0 ? sicak.Max(s => J.Sayi(s["Value"])) : null;
                var guc = satirlar.FirstOrDefault(s => J.S(s["SensorType"]) == "Power" && Cpu(s) && (J.S(s["Name"]) ?? "").Contains("package", StringComparison.OrdinalIgnoreCase)) is { } g ? J.Sayi(g["Value"]) : null;
                var saat = satirlar.Where(s => J.S(s["SensorType"]) == "Clock" && Cpu(s) && (J.S(s["Name"]) ?? "").Contains("core", StringComparison.OrdinalIgnoreCase) && J.SayiMi(s["Value"])).Select(s => J.Sayi(s["Value"])!.Value).ToList();
                var tum = Afterburner.SensorSatirlari(paylasim); foreach (var s in satirlar) tum.Add(s.DeepClone());
                lock (Durum.Kilit)
                {
                    Durum.S["sensors"] = tum;
                    Durum.S["cpuTemperature"] = esle.ContainsKey("cpuTemperature") ? esle["cpuTemperature"]!.DeepClone() : J.D(paket);
                    Durum.S["cpuPower"] = esle.ContainsKey("cpuPower") ? esle["cpuPower"]!.DeepClone() : J.D(guc);
                    Durum.S["cpuClockLive"] = esle.ContainsKey("cpuClockLive") ? esle["cpuClockLive"]!.DeepClone() : J.D(saat.Count > 0 ? saat.Average() : null);
                }
            }
            catch (Exception) when (!Dur.Istendi)
            {
                lock (Durum.Kilit) { Durum.S["sensors"] = Afterburner.SensorSatirlari(paylasim); foreach (var k in new[] { "cpuTemperature", "cpuPower", "cpuClockLive" }) Durum.S[k] = esle[k]?.DeepClone(); }
            }
            if (Dur.Bekle(4)) return;
        }
    }

    public static JsonObject? FpsUygulamasi(List<JsonObject> uyg, long? secili, long? on, long? onceki)
    {
        foreach (var pid in new[] { secili, on, onceki })
            if (pid is not null && uyg.FirstOrDefault(a => J.Sayi(a["pid"]) == pid) is { } m) return m;
        return uyg.OrderByDescending(a => J.Sayi(a["fps"]) ?? 0).FirstOrDefault();
    }

    /// <summary>FPS yalnız bağlı RTSS uygulama kaydından gelir.</summary>
    public static void Kare()
    {
        long? onceki = null;
        while (!Dur.Istendi)
        {
            var oyun = Durum.Oyun(); JsonObject? aktif = null; var uyg = new List<JsonObject>(); var mesaj = "Oyun bekleniyor · RTSS ölçümü duraklatıldı";
            if (!(Kapi.Acik("fps") || Kapi.Acik("smoothness"))) mesaj = "RTSS FPS modülü kapalı";
            else if (J.Dogru(oyun["active"]))
            {
                var v = Katman.Baglanti();
                if (J.Dogru(v["available"]))
                {
                    var pidler = J.Dizi(oyun["games"]).OfType<JsonObject>().Select(g => J.Sayi(g["pid"])).ToHashSet();
                    uyg = J.Dizi(v["applications"]).OfType<JsonObject>().Where(a => pidler.Contains(J.Sayi(a["pid"]))).ToList();
                    var o = oyun["game"] as JsonObject;
                    long? secili = o is not null && J.Dogru(o["manual"]) ? (long?)J.Sayi(o["pid"]) : null;
                    aktif = FpsUygulamasi(uyg, secili, Yerel.OndekiPid(), onceki);
                    if (aktif is not null) onceki = (long?)J.Sayi(aktif["pid"]);
                    mesaj = aktif is not null ? "RTSS · canlı ölçüm" : "RTSS açık · oyundan kare verisi bekleniyor";
                }
                else mesaj = J.S(v["reason"]) is { Length: > 0 } r ? r : "RTSS PC üzerinde açık olmalı";
            }
            lock (Durum.Kilit)
            {
                Durum.S["applications"] = J.DiziYap(uyg.Select(u => (JsonNode?)u.DeepClone())); Durum.S["frameview"] = mesaj;
                Durum.S["fpsSource"] = aktif is not null ? "RTSS" : null; Durum.S["fpsName"] = aktif?["name"]?.DeepClone() ?? (aktif is null ? "Oyun bekleniyor" : null);
                if (aktif is not null && !aktif.ContainsKey("name")) Durum.S["fpsName"] = "Oyun bekleniyor";
                foreach (var k in new[] { "fps", "fpsLow", "fpsLow01", "latency", "pcLatency", "frameTime" }) Durum.S[k] = aktif?[k]?.DeepClone();
                Durum.S["fpsDetails"] = new JsonObject(new[] { "lowSource", "frameSamples", "latencySource", "frameHistory" }.Select(k => KeyValuePair.Create(k, aktif?[k]?.DeepClone())));
            }
            if (Dur.Bekle(1)) return;
        }
    }

    public static void Kesif()
    {
        try { var n = Kutuphane.Tara(); Durum.Yaz("catalogStatus", $"{n} uygulama ve oyun bulundu"); }
        catch (Exception e) { Durum.Yaz("catalogStatus", "Uygulama taraması tamamlanamadı: " + J.Kisalt(e.Message, 150)); }
    }

    public static void Guncellemeler()
    {
        while (!Dur.Istendi)
        {
            if (!Kapi.Etkilesimli || !Kapi.Acik("updates")) { if (Dur.Bekle(2)) return; continue; }
            try { Durum.Yaz("updates", Raporlar.Oku()); } catch { Durum.Yaz("updates", new JsonObject { ["error"] = "Yerel güncelleme raporları okunamadı" }); }
            if (Dur.Bekle(Kapi.Aralik(30, 120))) return;
        }
    }

    public static void Spotify()
    {
        while (!Dur.Istendi)
        {
            if (!Kapi.Etkilesimli || !Kapi.Acik("music")) { if (Dur.Bekle(2)) return; continue; }
            Durum.Yaz("spotifyDesktop", Kopru.SpotifyDurum());
            if (Dur.Bekle(Kapi.Aralik(8, 20))) return;
        }
    }

    public static void SesDurumu()
    {
        while (!Dur.Istendi)
        {
            if (!Kapi.Etkilesimli) { if (Dur.Bekle(2)) return; continue; }
            if (!Kapi.Acik("music")) { if (Dur.Bekle(Kapi.Aralik(2, 6))) return; continue; }
            JsonObject d; try { d = Ses.Durum(); } catch (Exception e) { d = new JsonObject { ["available"] = false, ["devices"] = new JsonArray(), ["error"] = J.Kisalt(e.Message, 120) }; }
            Durum.Yaz("audioControl", d);
            if (Dur.Bekle(Kapi.Aralik(2, 6))) return;
        }
    }

    public static void Ekran()
    {
        while (!Dur.Istendi)
        {
            if (!Kapi.Etkilesimli) { if (Dur.Bekle(2)) return; continue; }
            bool donanimVar; lock (Durum.Kilit) donanimVar = Durum.S["hardware"] is JsonObject;
            bool ekran = Kapi.Acik("display"), kimlik = Kapi.Acik("system") && !donanimVar;
            if (!(ekran || kimlik)) { if (Dur.Bekle(2)) return; continue; }
            JsonObject d = [];
            try
            {
                if (!donanimVar) try { d["hardware"] = JsonNode.Parse(Surec.PowerShell("$c=Get-CimInstance Win32_ComputerSystem; $p=Get-CimInstance Win32_Processor | Select-Object -First 1; @{cpu=$p.Name;manufacturer=$c.Manufacturer;model=$c.Model} | ConvertTo-Json -Compress")); } catch { }   // PowerShell gecikse de ekranlar okunsun
                if (ekran) { d["displays"] = PcKontrol.Ekranlar(); d["gpuMode"] = PcKontrol.GpuModu(); d["powerPlan"] = PcKontrol.GucPlanlari(null); }
            }
            catch { d = new JsonObject { ["displays"] = new JsonArray(), ["gpuMode"] = new JsonObject { ["label"] = "GPU modu okunamadı" } }; }
            Durum.Guncelle(d);
            if (Dur.Bekle(Kapi.Aralik(30, 120))) return;
        }
    }

    public static void OtomatikBaslat()
    {
        Kesif();
        if (Environment.GetEnvironmentVariable("TABLETDECK_SKIP_AUTOSTART") is { Length: > 0 } || J.Yanlis(Kutuphane.Config["onboardingComplete"])) return;
        foreach (var id in J.Metinler(Kutuphane.ConfigKopya()["autolaunch"]))
            try
            {
                JsonObject? app; lock (Kutuphane.Mutex) app = Kutuphane.Katalog.GetValueOrDefault(id);
                var exe = Path.GetFileName(J.S(app?["exe"]) ?? "");
                if (exe.Length > 0 && Yerel.AdlaAcik(exe)) continue;
                Kutuphane.Baslat(id);
            }
            catch { }
    }

    public static void KisayolTusu(string? ad)
    {
        byte[] tuslar = ad switch { "overlay" => [0x12, 0x5A], "performance" => [0x12, 0x52], _ => throw new DeckHatasi("Bilinmeyen kısayol") };
        Yerel.Tuslar(tuslar);
    }
}

/// <summary>Oyun süreçlerini grafik kancası veya ağ trafiği olmadan tanır (game_detection.py).</summary>
public static class OyunTanima
{
    static readonly string[] Haric = ["launcher", "crashreport", "crashpad", "crashhandler", "unins", "setup", "redist", "steamwebhelper", "eadesktop", "easyanticheat", "battleye"];

    public static bool OyunMu(string ad, string yol, ICollection<string> bilinen)
    {
        ad = ad.ToLowerInvariant(); yol = yol.Replace('\\', '/').ToLowerInvariant();
        if (Haric.Any(ad.Contains)) return false;
        return bilinen.Contains(ad) || ad.Contains("-shipping.exe") || new[] { "/steamapps/common/", "/xboxgames/", "/epic games/" }.Any(yol.Contains);
    }

    /// <summary>Elle seçim, yalnız PID değil süreç oluşturma zamanına da bağlıdır.</summary>
    public static bool Secili(long pid, string ad, double olusma, JsonObject config)
    {
        var k = J.Nesne(config["fpsIdentity"]);
        return k.Count > 0 && J.Sayi(k["pid"]) == pid && string.Equals(ad, J.S(k["name"]), StringComparison.OrdinalIgnoreCase) && Math.Abs(olusma - (J.Sayi(k["created"]) ?? -1)) < .01;
    }

    public static JsonObject? Aktif(List<JsonObject> oyunlar, long on, long? onceki) =>
        oyunlar.FirstOrDefault(g => J.Dogru(g["manual"])) ?? oyunlar.FirstOrDefault(g => J.Sayi(g["pid"]) == on) ?? oyunlar.FirstOrDefault(g => J.Sayi(g["pid"]) == onceki) ?? oyunlar.FirstOrDefault();

    public static void Isci()
    {
        long? onceki = null;
        while (!Dur.Istendi)
        {
            if (!new[] { "system", "fps", "sessions", "latency", "smoothness" }.Any(Kapi.Acik) && !Kasa.Mesgul())
            {
                Durum.Yaz("gameDetection", new JsonObject { ["active"] = false, ["games"] = new JsonArray(), ["game"] = null });
                if (Dur.Bekle(6)) return; continue;
            }
            var on = Yerel.OndekiPid();
            HashSet<string> bilinen;
            lock (Kutuphane.Mutex) bilinen = Kutuphane.Katalog.Values.Where(a => J.S(a["category"]) == "Oyun" && !string.IsNullOrEmpty(J.S(a["exe"]))).Select(a => Path.GetFileName(J.S(a["exe"])!).ToLowerInvariant()).ToHashSet();
            var config = Kutuphane.ConfigKopya(); var oyunlar = new List<JsonObject>();
            foreach (var s in Yerel.Surecler(false))
            {
                var elle = Secili(s.Pid, s.Ad, s.Olusma, config);
                if (OyunMu(s.Ad, s.Exe ?? "", bilinen) || elle) oyunlar.Add(new JsonObject { ["pid"] = s.Pid, ["name"] = s.Ad, ["created"] = s.Olusma, ["manual"] = elle });
            }
            var aktif = Aktif(oyunlar, on, onceki); onceki = aktif is null ? null : (long?)J.Sayi(aktif["pid"]);
            bool rtss; lock (Durum.Kilit) rtss = J.S(Durum.S["fpsSource"]) == "RTSS" && Durum.S["fps"] is not null;
            var yuk = new JsonObject { ["updated"] = J.Simdi(), ["checked"] = true, ["active"] = aktif is not null, ["game"] = aktif?.DeepClone(), ["games"] = J.DiziYap(oyunlar.Select(o => (JsonNode?)o)), ["rtssActive"] = rtss };
            Durum.Yaz("gameDetection", yuk.DeepClone());
            try { Veri.Yaz("game-state.json", yuk); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // köprü okurken taşıma "erişim engellendi" verir
            if (Dur.Bekle(3)) return;
        }
    }
}
