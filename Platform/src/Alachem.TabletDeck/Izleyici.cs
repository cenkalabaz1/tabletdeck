using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Sistem izleyici (Advanced SystemCare'in performans izleyicisi gibi): panoda "monitor" kartı ve isteğe bağlı
/// masaüstü widget'ı. Widget, DeckHost'un "widget" kipidir: sağ üstte, hep üstte, görev çubuğunda görünmeyen küçük pencere;
/// /widget.html sayfasını gösterir. Ayarlar "masaustu" belgesinin "monitor" alanında: masaüstünde göster, gösterilecek ölçüler, konum.
/// "RAM'i boşalt" ALACHEM yönetici yardımcısına gider (süreçlerin kullanılmayan belleği bırakılır).</summary>
public static class Izleyici
{
    static readonly object Kilit = new();
    static Process? surec;
    public static readonly string[] Olculer = ["cpu", "ram", "gpu", "disk", "net", "cpuTemperature", "temperature", "cpuPower", "gpuPower", "vram", "fps"];

    static JsonObject Varsayilan() => new()
    {
        ["desktop"] = false, ["metrics"] = J.DiziYap(["cpu", "ram", "gpu", "cpuTemperature", "temperature", "net"]), ["x"] = null, ["y"] = null,
    };

    // Ayar "masaustu" belgesinin "monitor" alanında durur (deck.belgeler ad listesi değişmesin diye).
    public static JsonObject Ayar() => J.Birlestir(Varsayilan(), Depo.Ana.Nesne("masaustu")["monitor"] as JsonObject ?? []);

    public static bool MasaustuAcik { get { lock (Kilit) return surec is { HasExited: false }; } }

    /// <summary>Telemetri ve sensörler, widget açıkken ya da kart görünürken ölçüm yapsın.</summary>
    public static bool Gerekli => MasaustuAcik || (Kapi.Acik("monitor") && Kapi.Etkilesimli);

    public static JsonObject Anlik()
    {
        var s = Durum.Kopya(); var a = Ayar();
        double? disk = null;
        var sistem = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        foreach (var d in J.Dizi(s["disks"]).OfType<JsonObject>())
            if (string.Equals(J.S(d["path"]), sistem, StringComparison.OrdinalIgnoreCase)) disk = J.Sayi(d["percent"]);
        if (disk is null)
            try { var d = new DriveInfo(sistem); disk = Math.Round((d.TotalSize - d.TotalFreeSpace) * 100.0 / d.TotalSize, 1); } catch { }
        double? vram = J.Sayi(s["vramUsed"]) is double vu && J.Sayi(s["vramTotal"]) is double vt && vt > 0 ? Math.Round(vu * 100 / vt, 1) : null;
        return new JsonObject
        {
            ["settings"] = a, ["desktopOpen"] = MasaustuAcik, ["helper"] = AgTrafik.Kurulu, ["updated"] = s["updated"]?.DeepClone(),
            ["cpu"] = s["cpu"]?.DeepClone(), ["ram"] = s["ram"]?.DeepClone(), ["ramUsed"] = s["ramUsed"]?.DeepClone(), ["ramTotal"] = s["ramTotal"]?.DeepClone(),
            ["gpu"] = s["gpu"]?.DeepClone(), ["gpuName"] = s["gpuName"]?.DeepClone(), ["vram"] = vram,
            ["cpuTemperature"] = s["cpuTemperature"]?.DeepClone(), ["temperature"] = s["temperature"]?.DeepClone(),
            ["cpuPower"] = s["cpuPower"]?.DeepClone(), ["gpuPower"] = s["gpuPower"]?.DeepClone(),
            ["download"] = s["download"]?.DeepClone(), ["upload"] = s["upload"]?.DeepClone(), ["disk"] = disk,
            ["fps"] = s["fps"]?.DeepClone(), ["sensorSource"] = s["sensorSource"]?.DeepClone(),
        };
    }

    public static JsonObject Degistir(JsonObject body)
    {
        if (J.S(body["action"]) == "boost")
        {
            if (!AgTrafik.Kurulu) throw new DeckHatasi("RAM boşaltma ALACHEM yardımcısıyla yapılır; önce yardımcıyı kur.");
            return new JsonObject { ["message"] = AgTrafik.Komut("ram-trim", "") };
        }
        var a = Ayar();
        foreach (var (k, v) in body)
        {
            switch (k)
            {
                case "desktop": if (!J.Mantik(v)) throw new DeckHatasi("Geçersiz seçim"); a[k] = v!.DeepClone(); break;
                case "metrics":
                    var l = J.Metinler(v).ToList();
                    if (v is not JsonArray || l.Count is < 1 or > 8 || l.Any(x => !Olculer.Contains(x)) || l.Distinct().Count() != l.Count) throw new DeckHatasi("1 ile 8 arası ölçü seç.");
                    a[k] = J.DiziYap(l); break;
                case "x" or "y":
                    if (!J.Tam(v, out var n) || n is < -20000 or > 20000) throw new DeckHatasi("Geçersiz konum");
                    a[k] = n; break;
                default: throw new DeckHatasi("Geçersiz izleyici ayarı");
            }
        }
        lock (Kilit) { var m = Depo.Ana.Nesne("masaustu"); m["monitor"] = a.DeepClone(); Depo.Ana.Kaydet("masaustu", m); }
        Esitle();
        return Anlik();
    }

    /// <summary>Eşleştirme anahtarı değişti: pencere yenisiyle yeniden açılır.</summary>
    public static void Yenile() { lock (Kilit) { try { surec?.Kill(); } catch { } surec = null; } Esitle(); }

    /// <summary>Ayar "masaüstünde göster" ise widget penceresini açar, değilse kapatır. Uygulama açılışında ve her ayar değişiminde.</summary>
    public static void Esitle()
    {
        var a = Ayar(); bool iste = J.Dogru(a["desktop"]) && !Kapanis.Sessiz;
        lock (Kilit)
        {
            if (iste && surec is not { HasExited: false })
            {
                var exe = Path.Combine(Veri.Uygulama, "helpers", "DeckHost", "DeckHost.exe");
                if (!File.Exists(exe)) return;
                var q = J.Tam(a["x"], out var x) && J.Tam(a["y"], out var y) ? $"?x={x.ToString(CultureInfo.InvariantCulture)}&y={y.ToString(CultureInfo.InvariantCulture)}" : "";
                var adres = $"http://127.0.0.1:{Uclar.Port}/widget.html{q}";
                try { surec = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, Environment = { ["TABLETDECK_ANAHTAR"] = Uclar.Anahtar }, ArgumentList = { Environment.ProcessId.ToString(CultureInfo.InvariantCulture), adres, "widget", Veri.Klasor } }); }
                catch (System.ComponentModel.Win32Exception) { surec = null; }
            }
            else if (!iste && surec is { HasExited: false } p)
            {
                try { p.Kill(); } catch { }
                surec = null;
            }
        }
    }

    /// <summary>Arka plan işi: widget kapanırsa (çökme vb.) ayar açıkken yeniden açar.</summary>
    public static void Isci()
    {
        Esitle();
        while (!Dur.Istendi)
        {
            if (Dur.Bekle(5)) break;
            try { Esitle(); } catch { }
        }
        lock (Kilit) { try { if (surec is { HasExited: false }) surec.Kill(); } catch { } }
    }
}
