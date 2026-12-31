using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alachem.TabletDeck;

/// <summary>Güç planları, ekranlar, GPU modu, kullanıcı uygulamaları (pc_controls.py).</summary>
public static partial class PcKontrol
{
    [DllImport("kernel32.dll")] static extern uint GetOEMCP();
    [GeneratedRegex(@"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")] private static partial Regex GuidRe();
    [GeneratedRegex(@"\((.*)\)")] private static partial Regex ParantezRe();

    static string Powercfg(params string[] a)
    {
        var r = Surec.Calistir("powercfg", a, 5);
        try { return new UTF8Encoding(false, true).GetString(r.Cikti); }
        catch (DecoderFallbackException) { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding((int)GetOEMCP()).GetString(r.Cikti); }
    }

    public static JsonObject GucPlanlari(string? secilen)
    {
        var aktif = Powercfg("/getactivescheme"); var m = GuidRe().Match(aktif); var simdiki = m.Success ? m.Value.ToLowerInvariant() : "";
        var planlar = new JsonArray();
        foreach (var satir in Powercfg("/list").Split('\n'))
        {
            var g = GuidRe().Match(satir);
            if (!g.Success) continue;
            var et = ParantezRe().Match(satir);
            planlar.Add(new JsonObject { ["id"] = g.Value.ToLowerInvariant(), ["name"] = et.Success ? et.Groups[1].Value : g.Value });
        }
        if (secilen is not null)
        {
            if (!planlar.OfType<JsonObject>().Any(p => J.S(p["id"]) == secilen)) throw new DeckHatasi("Geçerli bir güç planı seç.");
            if (Surec.Calistir("powercfg", ["/setactive", secilen], 5).Kod != 0) throw new DeckHatasi("Windows güç planını değiştiremedi.");
            simdiki = secilen;
        }
        return new JsonObject { ["id"] = simdiki, ["name"] = planlar.OfType<JsonObject>().FirstOrDefault(p => J.S(p["id"]) == simdiki)?["name"]?.DeepClone() ?? "Okunamadı", ["plans"] = planlar };
    }

    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr kok, in Guid plan);

    /// <summary>Oyun modunun geri dönüşü: planı doğrudan Windows çağrısıyla seçer. Plan silinmişse (2) yapılacak bir şey kalmamıştır.</summary>
    public static bool PlanaDon(string plan) => Guid.TryParse(plan, out var g) && PowerSetActiveScheme(IntPtr.Zero, g) is 0 or 2;

    public static JsonArray Ekranlar()
    {
        var monitorler = new List<JsonObject>();
        try
        {
            monitorler = J.Dizi(JsonNode.Parse(Surec.PowerShell("ConvertTo-Json -InputObject @(Get-CimInstance -Namespace root/wmi -Class WmiMonitorID | Where-Object Active | ForEach-Object { [PSCustomObject]@{id=$_.InstanceName;name=(-join ($_.UserFriendlyName | Where-Object {$_ -ne 0} | ForEach-Object {[char]$_}))} }) -Compress")))
                .OfType<JsonObject>().ToList();
        }
        catch { }
        var sonuc = new JsonArray();
        foreach (var e in Yerel.Ekranlar())
        {
            var parca = e.AygitKimligi.Split('\\'); var donanim = parca.Length > 1 ? parca[1].ToLowerInvariant() : "";
            var ad = monitorler.FirstOrDefault(x => !string.IsNullOrEmpty(J.S(x["name"])) && donanim.Length > 0 && (J.S(x["id"]) ?? "").ToLowerInvariant().Contains(donanim)) is { } mm ? J.S(mm["name"]) : e.AygitAdi;
            sonuc.Add(new JsonObject { ["name"] = string.IsNullOrEmpty(ad) ? e.Aygit : ad, ["device"] = e.Aygit, ["hz"] = e.Hz, ["width"] = e.Genislik, ["height"] = e.Yukseklik, ["primary"] = e.Birincil });
        }
        return sonuc;
    }

    public static JsonObject GpuModu()
    {
        var adlar = J.Metinler(JsonNode.Parse(Surec.PowerShell("ConvertTo-Json -InputObject @(Get-CimInstance Win32_VideoController | Select-Object -ExpandProperty Name) -Compress") is { Length: > 0 } s ? s : "[]")).ToList();
        var gercek = adlar.Where(n => !new[] { "virtual", "remote", "basic display" }.Any(n.ToLowerInvariant().Contains)).ToList();
        bool nv = gercek.Any(n => n.Contains("nvidia", StringComparison.OrdinalIgnoreCase));
        bool hibrit = gercek.Any(n => n.Contains("intel", StringComparison.OrdinalIgnoreCase) || n.Contains("radeon", StringComparison.OrdinalIgnoreCase)) && nv;
        return new JsonObject { ["label"] = hibrit ? "Hibrit GPU algılandı" : nv ? "Ayrık GPU algılandı" : "GPU modu doğrulanamadı", ["adapters"] = J.DiziYap(gercek), ["note"] = "Windows adaptörlerine göre algılama; BIOS/MUX ayarını değiştirmez." };
    }

    static readonly HashSet<string> Korunan = new(["codex.exe", "uibridge.exe", "tabletdeck.exe", "alachem.tabletdeck.exe", "deckhost.exe", "overlaybridge.exe", "nvidia-smi.exe", "sensorbridge.exe", "presentmon.exe", "explorer.exe", "winlogon.exe", "csrss.exe", "lsass.exe", "services.exe", "svchost.exe", "dwm.exe", "sihost.exe", "fontdrvhost.exe", "taskhostw.exe", "runtimebroker.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe", "securityhealthsystray.exe", "searchhost.exe", "applicationframehost.exe"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Kapatilabilir = new(["steam.exe", "epicgameslauncher.exe", "ubisoftconnect.exe", "upc.exe", "goggalaxy.exe", "galaxyclient.exe", "eadesktop.exe", "ealauncher.exe", "riotclientservices.exe", "battle.net.exe", "discord.exe", "spotify.exe", "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "brave.exe", "vlc.exe", "obs64.exe", "obs32.exe", "whatsapp.exe", "telegram.exe", "xboxpcapp.exe", "gamingapp.exe"], StringComparer.OrdinalIgnoreCase);
    static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static bool Altinda(string yol, string kok) => Path.GetFullPath(yol).StartsWith(Path.TrimEndingDirectorySeparator(kok) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Oyun modunun kapatmayacağı süreçler: sistem/TabletDeck süreçleri ve Windows klasöründekiler.</summary>
    public static bool KorunanMi(string yol) => Korunan.Contains(Path.GetFileName(yol)) || Altinda(yol, Windows) || Path.GetFileName(yol).StartsWith("Alachem", StringComparison.OrdinalIgnoreCase);
    public static bool KapatilabilirMi(string yol) { var ad = Path.GetFileName(yol); return Kapatilabilir.Contains(ad) && !Korunan.Contains(ad) && !Altinda(yol, Windows); }

    static readonly object Kilit = new();
    static readonly Dictionary<string, (double Zaman, JsonObject Grup, List<(int Pid, double Olusma)> Uyeler)> Onbellek = [];
    static readonly Dictionary<(int, double), (long, double)> CpuOrnekleri = [];

    public static JsonArray SurecListesi()
    {
        var pencereler = Yerel.GorunurPencereler(); var gruplar = new Dictionary<string, (JsonObject G, List<(int, double)> U, double? Cpu)>();
        var simdi = J.Simdi(); var an = Environment.TickCount64; var taze = new Dictionary<(int, double), (long, double)>();
        var (toplamBellek, _) = Yerel.Bellek(); var mantiksal = Math.Max(1, Environment.ProcessorCount);
        foreach (var s in Yerel.Surecler())
        {
            if (s.Pid == Environment.ProcessId || Korunan.Contains(s.Ad) || string.IsNullOrEmpty(s.Exe) || !s.BenimMi) continue;
            if (Altinda(s.Exe, Windows)) continue;
            var anahtar = J.Sha(s.Exe.ToLowerInvariant(), 24);
            if (!gruplar.TryGetValue(anahtar, out var g))
                g = (new JsonObject { ["id"] = anahtar, ["name"] = Path.GetFileNameWithoutExtension(s.Exe), ["path"] = s.Exe, ["pids"] = new JsonArray(), ["members"] = new JsonArray(), ["windows"] = new JsonArray(), ["memory"] = 0L }, [], null);
            var kapat = KapatilabilirMi(s.Exe);
            g.G["closable"] = kapat; g.G["closeReason"] = kapat ? "Kullanıcı uygulaması · seçerek kapat" : "Sistem / donanım / güvenlik veya sınıflandırılmamış süreç · korunuyor";
            ((JsonArray)g.G["pids"]!).Add(s.Pid); ((JsonArray)g.G["members"]!).Add(new JsonArray(s.Pid, s.Olusma)); g.U.Add((s.Pid, s.Olusma));
            if (pencereler.TryGetValue(s.Pid, out var pl)) foreach (var (h, t) in pl) ((JsonArray)g.G["windows"]!).Add(new JsonObject { ["hwnd"] = h, ["title"] = t });
            g.G["memory"] = (long)g.G["memory"]!.GetValue<long>() + s.Bellek;
            var kimlik = (s.Pid, s.Olusma); taze[kimlik] = (an, s.CpuSn);
            if (CpuOrnekleri.TryGetValue(kimlik, out var onceki) && an > onceki.Item1)
                g.Cpu = (g.Cpu ?? 0) + Math.Max(0, (s.CpuSn - onceki.Item2) / ((an - onceki.Item1) / 1000.0) / mantiksal * 100);
            gruplar[anahtar] = g;
        }
        CpuOrnekleri.Clear(); foreach (var (k, v) in taze) CpuOrnekleri[k] = v;
        foreach (var (_, g) in gruplar)
        {
            g.G["memoryPercent"] = toplamBellek > 0 ? Math.Min(100, g.G["memory"]!.GetValue<long>() * 100.0 / toplamBellek) : null;
            if (g.Cpu is double c) g.G["cpuPercent"] = Math.Min(100, c);
        }
        lock (Kilit) foreach (var (k, g) in gruplar) Onbellek[k] = (simdi, (JsonObject)g.G.DeepClone(), g.U);
        return J.DiziYap(gruplar.Values.Select(g => g.G).OrderBy(g => ((JsonArray)g["windows"]!).Count == 0).ThenBy(g => J.S(g["name"])!.ToLowerInvariant(), StringComparer.Ordinal).Select(x => (JsonNode?)x));
    }

    static (JsonObject Grup, List<(int Pid, double Olusma)> Uyeler) Bilinen(string? kimlik)
    {
        lock (Kilit)
            if (kimlik is null || !Onbellek.TryGetValue(kimlik, out var o) || J.Simdi() - o.Zaman > 120) throw new DeckHatasi("Uygulama listesi değişti; yenile");
            else return (o.Grup, o.Uyeler);
    }

    public static JsonArray Kapat(JsonNode? kimlikler, bool zorla)
    {
        if (kimlikler is not JsonArray l || l.Count is 0 or > 100) throw new DeckHatasi("Uygulama seç");
        var sonuc = new JsonArray();
        foreach (var kimlik in l.Select(J.S).Distinct())
        {
            var (app, uyeler) = Bilinen(kimlik); var yol = J.S(app["path"])!; var ad = J.S(app["name"]);
            if (!KapatilabilirMi(yol)) throw new DeckHatasi("Korunan veya sınıflandırılmamış süreç kapatılamaz");
            var mevcut = Yerel.Surecler(false).ToDictionary(s => s.Pid);
            bool Gecerli(int pid, double olusma) => mevcut.TryGetValue(pid, out var s) && Math.Abs(s.Olusma - olusma) < 1e-6 && string.Equals(s.Exe, yol, StringComparison.OrdinalIgnoreCase);
            if (!uyeler.Any(u => Gecerli(u.Pid, u.Olusma))) { sonuc.Add(ad + ": zaten kapanmış"); continue; }
            if (zorla)
            {
                bool engel = false;
                foreach (var (pid, olusma) in uyeler)
                {
                    if (!Gecerli(pid, olusma)) continue;
                    try { using var p = Process.GetProcessById(pid); p.Kill(); }
                    catch (ArgumentException) { }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { engel = true; }
                }
                if (engel) { sonuc.Add(ad + ": erişim engellendi"); continue; }
            }
            else
            {
                var pencereler = J.Dizi(app["windows"]).OfType<JsonObject>().ToList();
                if (pencereler.Count == 0) { sonuc.Add(ad + ": arka plan uygulaması; zorla kapatma gerekir"); continue; }
                var gecerli = uyeler.Where(u => Gecerli(u.Pid, u.Olusma)).Select(u => u.Pid).ToHashSet(); bool gonderildi = false;
                foreach (var w in pencereler)
                {
                    var h = (long)J.Sayi(w["hwnd"])!.Value;
                    if (gecerli.Contains(Yerel.PencerePid(h))) gonderildi = Yerel.KapatIstegi(h) || gonderildi;
                }
                if (!gonderildi) { sonuc.Add(ad + ": Windows kapatma isteğini kabul etmedi"); continue; }
            }
            sonuc.Add(ad + ": kapatma isteği gönderildi");
        }
        return sonuc;
    }

    public static void YenidenAc(string? kimlik)
    {
        var (app, _) = Bilinen(kimlik); var yol = J.S(app["path"])!;
        if (Korunan.Contains(Path.GetFileName(yol)) || !File.Exists(yol)) throw new DeckHatasi("Bu uygulama açılamaz");
        Surec.Ac(yol);
    }

    public static readonly Dictionary<string, string> Ayarlar = new()
    {
        ["startup"] = "ms-settings:startupapps", ["apps"] = "ms-settings:appsfeatures", ["sound"] = "ms-settings:sound", ["graphics"] = "ms-settings:display-advancedgraphics",
        ["bluetooth"] = "ms-settings:bluetooth", ["display"] = "ms-settings:display", ["game-mode"] = "ms-settings:gaming-gamemode", ["captures"] = "ms-settings:gaming-gamedvr",
    };
}
