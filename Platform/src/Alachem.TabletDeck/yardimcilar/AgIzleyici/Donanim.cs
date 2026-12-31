// Donanım sensörleri ve RTSS (MSI Afterburner'ın yerine). Ayrı iş parçacığında çalışır; ağ zamanlayıcısını hiç beklemez.
//   • TabletDeck overlay-live.json'da sistem ölçümü isterse (systemEnabled, son 8 sn) LibreHardwareMonitorLib ile CPU/GPU
//     sıcaklık, yük, saat, güç, fan ve VRAM okunur; donanim-live.json'a MSI Afterburner yayınıyla aynı şemada
//     (aynı MAHM ölçüm kimlikleri) yazılır. CPU sensörleri bilgisayarda kurulu PawnIO sürücüsünü kullanır; sürücü kurulmaz.
//   • FPS modülü açıksa (fpsEnabled) ve RTSS kurulu ama kapalıysa RTSS yönetici yetkisiyle başlatılır (en çok dakikada bir deneme).
//   • "ram-trim" komutu: süreçlerin çalışma kümesini boşaltır (Advanced SystemCare'deki RAM temizleme gibi).
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace Alachem.AgIzleyici;

sealed class Donanim(string veri)
{
    readonly string istekYolu = Path.Combine(veri, "overlay-live.json");
    readonly string cikti = Path.Combine(veri, "donanim-live.json");
    Computer? bilgisayar;
    long sonRtssDenemesi = -120_000;

    public void Calistir()
    {
        while (true)
        {
            var (sistem, fps) = Istek();
            try { if (sistem) Oku(); else Kapat(); }
            catch (Exception e) { Gunluk.Yaz(veri, "Sensörler: " + e.Message); Kapat(); Thread.Sleep(10_000); }
            try { if (fps) RtssBaslat(); }
            catch (Exception e) { Gunluk.Yaz(veri, "RTSS: " + e.Message); }
            Thread.Sleep(sistem ? 1000 : 3000);
        }
    }

    (bool Sistem, bool Fps) Istek()
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(istekYolu)) is not JsonObject o) return (false, false);
            var taze = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - (o["updated"]?.GetValue<double>() ?? 0) < 8;
            bool B(string k) => o[k] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
            return (taze && B("systemEnabled"), taze && B("fpsEnabled"));
        }
        catch { return (false, false); }
    }

    void Kapat()
    {
        if (bilgisayar is null) return;
        try { bilgisayar.Close(); } catch { }
        bilgisayar = null;
    }

    void Oku()
    {
        if (bilgisayar is null)
        {
            bilgisayar = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
            bilgisayar.Open();
        }
        var sensorler = new JsonArray(); var gpular = new JsonArray();
        void Ekle(string ad, string birim, float? deger, int kimlik, int gpu = 0)
        {
            if (deger is float d && float.IsFinite(d)) sensorler.Add(new JsonObject { ["name"] = ad, ["unit"] = birim, ["value"] = Math.Round(d, 2), ["id"] = kimlik, ["gpu"] = gpu });
        }
        int gpuNo = 0;
        foreach (var hw in bilgisayar.Hardware)
        {
            hw.Update();
            foreach (var alt in hw.SubHardware) alt.Update();
            var s = hw.Sensors.Concat(hw.SubHardware.SelectMany(a => a.Sensors)).ToList();
            float? Bul(SensorType tur, params string[] adlar)
            {
                foreach (var ad in adlar)
                    if (s.FirstOrDefault(x => x.SensorType == tur && x.Name.Equals(ad, StringComparison.OrdinalIgnoreCase) && x.Value is not null) is { } x) return x.Value;
                return null;
            }
            if (hw.HardwareType == HardwareType.Cpu)
            {
                Ekle("CPU temperature", "°C", Bul(SensorType.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core Max", "Core Average", "CPU Cores"), 0x80);
                Ekle("CPU usage", "%", Bul(SensorType.Load, "CPU Total"), 0x90);
                var saatler = s.Where(x => x.SensorType == SensorType.Clock && x.Name.Contains("Core #", StringComparison.OrdinalIgnoreCase) && x.Value > 0).Select(x => x.Value!.Value).ToList();
                Ekle("CPU clock", "MHz", saatler.Count > 0 ? saatler.Average() : null, 0xa0);
                Ekle("CPU power", "W", Bul(SensorType.Power, "CPU Package", "Package"), 0x100);
            }
            else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
            {
                int i = gpuNo++;
                Ekle("GPU temperature", "°C", Bul(SensorType.Temperature, "GPU Core", "GPU Hot Spot"), 0, i);
                Ekle("GPU usage", "%", Bul(SensorType.Load, "GPU Core", "D3D 3D"), 0x30, i);
                Ekle("Core clock", "MHz", Bul(SensorType.Clock, "GPU Core"), 0x20, i);
                Ekle("Memory clock", "MHz", Bul(SensorType.Clock, "GPU Memory"), 0x22, i);
                Ekle("Memory usage", "MB", Bul(SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used"), 0x31, i);
                Ekle("Power", "W", Bul(SensorType.Power, "GPU Package", "GPU Power", "GPU Core"), 0x61, i);
                Ekle("Fan speed", "%", Bul(SensorType.Control, "GPU Fan", "GPU Fan 1"), 0x10, i);
                Ekle("Core voltage", "V", Bul(SensorType.Voltage, "GPU Core"), 0x40, i);
                var toplam = Bul(SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");
                gpular.Add(new JsonObject
                {
                    ["index"] = i, ["name"] = hw.Name, ["memoryMB"] = toplam ?? 0,
                    ["identity"] = hw.HardwareType == HardwareType.GpuNvidia ? "VEN_10DE" : hw.HardwareType == HardwareType.GpuAmd ? "VEN_1002" : "VEN_8086",
                });
            }
        }
        var anlik = new JsonObject
        {
            ["updated"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000d, ["available"] = sensorler.Count > 0,
            ["source"] = "ALACHEM sensörleri", ["sensors"] = sensorler, ["gpus"] = gpular,
        };
        var gecici = cikti + ".tmp";
        // TabletDeck dosyayı okurken yazma reddedilir: sensörler kapatılmaz, bir sonraki saniye yazılır.
        try { File.WriteAllText(gecici, anlik.ToJsonString(), new UTF8Encoding(false)); File.Move(gecici, cikti, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ---------- RTSS ----------
    public static string? RtssYolu()
    {
        foreach (var kok in new[] { @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            using var k = Registry.LocalMachine.OpenSubKey(kok);
            if (k is null) continue;
            foreach (var ad in k.GetSubKeyNames())
            {
                using var a = k.OpenSubKey(ad);
                if (a?.GetValue("DisplayName") is not string g || !g.StartsWith("RivaTuner Statistics Server", StringComparison.OrdinalIgnoreCase)) continue;
                if (a.GetValue("UninstallString") is string u && Path.GetDirectoryName(u.Trim('"')) is { } klasor && File.Exists(Path.Combine(klasor, "RTSS.exe"))) return Path.Combine(klasor, "RTSS.exe");
            }
        }
        var varsayilan = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "RivaTuner Statistics Server", "RTSS.exe");
        return File.Exists(varsayilan) ? varsayilan : null;
    }

    void RtssBaslat()
    {
        if (Process.GetProcessesByName("RTSS").Length > 0) return;
        if (Environment.TickCount64 - sonRtssDenemesi < 60_000) return;
        sonRtssDenemesi = Environment.TickCount64;
        if (RtssYolu() is not { } yol) return;
        Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(yol)!, WindowStyle = ProcessWindowStyle.Minimized })?.Dispose();
        Gunluk.Yaz(veri, "RTSS başlatıldı (FPS modülü açık).");
    }

    // ---------- RAM boşaltma ----------
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct Bellek { public uint Boy, Yuk; public ulong Toplam, Bos, SayfaT, SayfaB, SanalT, SanalB, Ek; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Bellek b);
    static ulong BosMb() { var b = new Bellek { Boy = (uint)Marshal.SizeOf<Bellek>() }; return GlobalMemoryStatusEx(ref b) ? b.Bos / 1048576 : 0; }

    public static string RamBosalt()
    {
        var once = BosMb(); int n = 0;
        foreach (var p in Process.GetProcesses())
        {
            try { if (p.Id > 4 && p.SessionId == Process.GetCurrentProcess().SessionId && EmptyWorkingSet(p.Handle)) n++; }
            catch { }
            finally { p.Dispose(); }
        }
        Thread.Sleep(500);
        var sonra = BosMb();
        var kazanc = sonra > once ? sonra - once : 0;
        return $"{n} uygulamanın kullanılmayan belleği bırakıldı; {kazanc:N0} MB boşaldı.";
    }
}
