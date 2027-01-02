using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Alachem.TabletDeck;

/// <summary>RTSS tabanlı FPS ve oyun içi gösterge ayarları (overlay.py). Ayarlar 'gosterge' belgesinde.</summary>
public static partial class Katman
{
    public static readonly Dictionary<string, (string Ad, string Birim)> Olculer = new()
    {
        ["fps"] = ("FPS", ""), ["frameTime"] = ("Kare süresi", "ms"), ["fpsLow"] = ("%1 düşük", "FPS"), ["fpsLow01"] = ("%0.1 düşük", "FPS"), ["gpu"] = ("GPU", "%"),
        ["gpuClock"] = ("GPU frekans", "MHz"), ["temperature"] = ("GPU sıcaklık", "°C"), ["gpuPower"] = ("GPU güç", "W"), ["gpuVoltage"] = ("GPU voltaj", "V"),
        ["memoryClock"] = ("VRAM frekans", "MHz"), ["vramUsed"] = ("VRAM", "GB"), ["fanPercent"] = ("GPU fan", "%"), ["cpu"] = ("CPU", "%"), ["cpuClockLive"] = ("CPU frekans", "MHz"),
        ["cpuTemperature"] = ("CPU sıcaklık", "°C"), ["cpuPower"] = ("CPU güç", "W"), ["ram"] = ("RAM", "%"), ["ramUsed"] = ("RAM kullanım", "GB"), ["latency"] = ("Render gecikmesi", "ms"),
    };
    /// <summary>Oyun içi gösterge bu bilgisayarın diliyle yazar (DeckHost'un PC penceresinden yazdığı dil.json); kullanıcının verdiği adlar değişmez.</summary>
    static readonly Dictionary<string, string> Ingilizce = new()
    {
        ["frameTime"] = "Frame time", ["fpsLow"] = "1% low", ["fpsLow01"] = "0.1% low", ["gpuClock"] = "GPU clock", ["temperature"] = "GPU temp", ["gpuPower"] = "GPU power draw", ["gpuVoltage"] = "GPU voltage",
        ["memoryClock"] = "VRAM clock", ["cpuClockLive"] = "CPU clock", ["cpuTemperature"] = "CPU temp", ["cpuPower"] = "CPU power draw", ["ramUsed"] = "RAM used", ["latency"] = "Render latency",
    };
    public static JsonObject Varsayilan() => new()
    {
        ["enabled"] = false, ["size"] = 14, ["opacity"] = 60, ["color"] = "#E8EEF8", ["background"] = "#0F1116", ["corner"] = "top-right", ["monitor"] = -1, ["layout"] = "compact",
        ["marginX"] = 10, ["marginY"] = 8, ["wrap"] = 0, ["labels"] = new JsonObject(), ["metrics"] = J.DiziYap(["fps", "frameTime", "gpu", "gpuClock", "temperature", "cpu", "cpuTemperature"]),
        ["hotkey"] = new JsonObject { ["enabled"] = false, ["modifiers"] = 3, ["key"] = 121 }, ["hideUnavailable"] = true,
    };
    static readonly object Kilit = new();
    static Process? kopru;

    public static JsonObject Ayarlar() => J.Birlestir(Varsayilan(), Depo.Ana.Nesne("gosterge"));

    public static JsonObject Baglanti()
    {
        var v = Veri.OkuNesne("rtss-live.json");
        var gecen = J.Simdi() - (J.Sayi(v["updated"]) ?? 0);
        var d = gecen is >= 0 and < 8 ? (JsonObject)v.DeepClone()
            : new JsonObject { ["available"] = false, ["applications"] = new JsonArray(), ["reason"] = "RTSS bağlantısı bekleniyor" };
        d["installed"] = RtssKurulu(); d["helper"] = AgTrafik.Kurulu;
        d["running"] = J.Dogru(d["available"]) || System.Diagnostics.Process.GetProcessesByName("RTSS").Length > 0;
        return d;
    }

    static (long An, bool Var) rtssOnbellek = (long.MinValue, false);
    /// <summary>RTSS kurulu mu (kayıt defteri / varsayılan klasör; 30 sn önbellek).</summary>
    public static bool RtssKurulu()
    {
        if (Environment.TickCount64 - rtssOnbellek.An < 30_000) return rtssOnbellek.Var;
        bool var = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "RivaTuner Statistics Server", "RTSS.exe"));
        if (!var)
            foreach (var kok in new[] { @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(kok);
                if (k?.GetSubKeyNames().Any(a => { using var x = k.OpenSubKey(a); return x?.GetValue("DisplayName") is string g && g.StartsWith("RivaTuner Statistics Server", StringComparison.OrdinalIgnoreCase); }) == true) { var = true; break; }
            }
        rtssOnbellek = (Environment.TickCount64, var);
        return var;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex RenkRe();
    [GeneratedRegex(@"[<>\x00-\x1f\x7f]")] private static partial Regex EtiketRe();

    public static JsonObject Degistir(JsonObject body) { lock (Kilit) return Degistir0(body); }
    public static JsonObject Ac_Kapat() { lock (Kilit) return Degistir0(new JsonObject { ["enabled"] = !J.Dogru(Ayarlar()["enabled"]) }); }

    static JsonObject Degistir0(JsonObject body)
    {
        var deger = Ayarlar(); var vars = Varsayilan();
        foreach (var k in body.Select(kv => kv.Key)) if (!vars.ContainsKey(k)) throw new DeckHatasi("Geçersiz gösterge ayarı");
        if (body.ContainsKey("enabled") && !J.Mantik(body["enabled"])) throw new DeckHatasi("Geçersiz açma ayarı");
        if (body.ContainsKey("hideUnavailable") && !J.Mantik(body["hideUnavailable"])) throw new DeckHatasi("Geçersiz eksik veri seçimi");
        if (body.ContainsKey("hotkey"))
        {
            if (body["hotkey"] is not JsonObject h || h.Count != 3 || !h.ContainsKey("enabled") || !h.ContainsKey("modifiers") || !h.ContainsKey("key") || !J.Mantik(h["enabled"])
                || !J.Tam(h["modifiers"], out var m) || m is < 1 or > 7 || (m & 3) == 0 || !J.Tam(h["key"], out var t) || !(t is >= 48 and <= 57 or >= 65 and <= 90 or >= 112 and <= 135) || t == 123)
                throw new DeckHatasi("Ctrl veya Alt ile bir harf, sayı veya F tuşu seç. F12 Windows tarafından ayrılmıştır.");
        }
        foreach (var (k, alt, ust) in new (string, long, long)[] { ("size", 10, 36), ("opacity", 0, 100), ("monitor", -1, 15), ("marginX", 0, 300), ("marginY", 0, 300), ("wrap", 0, Olculer.Count) })
            if (body.ContainsKey(k) && (!J.Tam(body[k], out var v) || v < alt || v > ust)) throw new DeckHatasi("Gösterge değeri aralık dışında");
        foreach (var k in new[] { "color", "background" })
            if (body.ContainsKey(k) && !RenkRe().IsMatch(body[k] is JsonValue ? body[k]!.ToString() : "")) throw new DeckHatasi("Geçersiz renk");
        if (body.ContainsKey("corner") && J.S(body["corner"]) is not ("top-left" or "top-center" or "top-right" or "bottom-left" or "bottom-center" or "bottom-right")) throw new DeckHatasi("Geçersiz köşe");
        if (body.ContainsKey("layout") && J.S(body["layout"]) is not ("compact" or "detailed" or "strip")) throw new DeckHatasi("Geçersiz gösterge düzeni");
        if (body.ContainsKey("labels") && (body["labels"] is not JsonObject lo || lo.Any(kv => !Olculer.ContainsKey(kv.Key) || J.S(kv.Value) is not { } s || s.Trim().Length == 0 || s.Length > 24 || EtiketRe().IsMatch(s))))
            throw new DeckHatasi("Veri adı geçersiz; en fazla 24 karakter, komut veya satır sonu içeremez");
        if (body.ContainsKey("metrics") && (body["metrics"] is not JsonArray mo || mo.Count == 0 || mo.Count > Olculer.Count || mo.Any(x => !Olculer.ContainsKey(J.S(x) ?? "")) || mo.Select(J.S).Distinct().Count() != mo.Count))
            throw new DeckHatasi("Gösterilecek verileri seç");
        foreach (var (k, v) in body) deger[k] = v?.DeepClone();
        Depo.Ana.Kaydet("gosterge", deger);
        var c = Kutuphane.Config;
        if (J.Dogru(deger["enabled"]) && (J.Yanlis(J.Nesne(c["modules"])["fps"]) || J.Metinler(c["pausedModules"]).Contains("fps")))
            Kutuphane.AyarDegistir(new JsonObject { ["modules"] = new JsonObject { ["fps"] = true }, ["pausedModules"] = J.DiziYap(J.Metinler(c["pausedModules"]).Where(k => k != "fps")) });
        return deger;
    }

    public static JsonArray OlcuSatirlari(JsonObject config, JsonObject veri)
    {
        var satirlar = new JsonArray(); var etiketler = J.Nesne(config["labels"]); bool en = J.S(Veri.OkuNesne("dil.json")["dil"]) == "en";
        foreach (var k in J.Metinler(config["metrics"]))
        {
            if (!Olculer.TryGetValue(k, out var tanim)) continue;
            var gecerli = J.Sayi(veri[k], out var sayi);
            if (!gecerli && J.Dogru(config["hideUnavailable"])) continue;
            string deger;
            if (gecerli)
            {
                if (k == "ramUsed") sayi /= 1024.0 * 1024 * 1024; else if (k == "vramUsed") sayi /= 1024;
                int basamak = k == "gpuVoltage" ? 3 : k is "frameTime" or "latency" or "cpuPower" or "gpuPower" or "ramUsed" or "vramUsed" ? 1 : 0;
                deger = PyYuvarla(sayi, basamak) + (tanim.Birim.Length > 0 ? " " + tanim.Birim : "");
            }
            else deger = "—";
            satirlar.Add(new JsonObject { ["key"] = k, ["label"] = etiketler.ContainsKey(k) ? etiketler[k]!.DeepClone() : en && Ingilizce.TryGetValue(k, out var ad) ? ad : tanim.Ad, ["value"] = deger, ["customLabel"] = etiketler.ContainsKey(k) });
        }
        return satirlar;
    }

    /// <summary>Python f'{x:.Nf}' (yarıda çifte yuvarlama).</summary>
    static string PyYuvarla(double x, int n) => Math.Round(x, n, MidpointRounding.ToEven).ToString("F" + n, CultureInfo.InvariantCulture);

    /// <summary>Bir sonraki turda yeniden denenecek hata. Yardımcı overlay-live.json'ı okurken File.Move IOException değil
    /// UnauthorizedAccessException verir; yakalanmazsa iş parçacığı ölür, FPS ve sensörler program kapanana dek durur.</summary>
    internal static bool Gecici(Exception e) => e is IOException or UnauthorizedAccessException or FormatException or System.ComponentModel.Win32Exception;

    public static void Isci()
    {
        var yol = Veri.Yol("overlay-live.json");
        var exe = Path.Combine(Veri.Uygulama, "helpers", "OverlayBridge", "OverlayBridge.exe");
        try
        {
            while (!Dur.Istendi)
            {
                try
                {
                    var config = Ayarlar(); var veri = Durum.Kopya(); var oyun = J.Dogru(J.Nesne(veri["gameDetection"])["active"]);
                    var isteniyor = Kapi.Etkilesimli || oyun;
                    if (!Kapi.Acik("fps") || !oyun) config["enabled"] = false;
                    var gecmis = Kapi.Acik("smoothness") && Kapi.Etkilesimli;
                    var kopruGerek = Kapi.Acik("fps") || Kapi.Acik("system") || gecmis;
                    var yuk = new JsonObject
                    {
                        ["updated"] = J.Simdi(), ["settings"] = config, ["rows"] = OlcuSatirlari(config, veri), ["game"] = veri["fpsName"]?.DeepClone() ?? "",
                        ["bridgeEnabled"] = kopruGerek, ["fpsEnabled"] = Kapi.Acik("fps") || gecmis, ["frameHistoryEnabled"] = gecmis,
                        ["systemEnabled"] = Izleyici.Gerekli || isteniyor && (Kapi.Acik("system") || (Kapi.Acik("fps") && oyun)), ["monitorWanted"] = isteniyor, ["gameActive"] = oyun,
                    };
                    Veri.Yaz("overlay-live.json", yuk);
                    if (kopruGerek && (kopru is null || kopru.HasExited) && File.Exists(exe))
                        kopru = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { Environment.ProcessId.ToString(CultureInfo.InvariantCulture), yol } });
                }
                catch (Exception e) when (Gecici(e)) { }
                if (Dur.Bekle(Kapi.Etkilesimli || Durum.OyunAcik ? 1 : 3)) break;
            }
        }
        finally
        {
            if (kopru is { HasExited: false })
                try
                {
                    var v = Veri.OkuNesne("overlay-live.json"); v["bridgeEnabled"] = false; Veri.Yaz("overlay-live.json", v);
                    if (!kopru.WaitForExit(3500)) kopru.Kill();
                }
                catch { try { kopru.Kill(); } catch { } }
        }
    }
}

/// <summary>Yerel masaüstü penceresi (DeckHost), kullanıcı başlangıcı ve iPad/yerel ağ kipi (desktop_app.py). Ayarlar 'masaustu' belgesinde.</summary>
public static class Masaustu
{
    static readonly object Kilit = new();
    static Process? surec; static string kip = "desktop"; static long sonUzak = long.MinValue / 2; static long sira;
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Onay = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static JsonObject Ayarlar() => J.Birlestir(new JsonObject { ["autoRemote"] = true }, Depo.Ana.Nesne("masaustu"));
    static bool OtoUzak => !J.Yanlis(Ayarlar()["autoRemote"]);

    static void Kontrol(bool gizle, string? gorunum = null)
    {
        lock (Kilit)
        {
            sira = Math.Max(sira + 1, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            Veri.Yaz("desktop-control.json", new JsonObject { ["sequence"] = sira, ["hide"] = gizle, ["view"] = gorunum }, true);
        }
    }

    static string Exe => Environment.ProcessPath ?? Path.Combine(Veri.Uygulama, "Alachem.TabletDeck.exe");

    public static bool BaslangicAcik()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Run);
            if (k?.GetValue("TabletDeck") is not string komut) return false;
            using (var o = Registry.CurrentUser.OpenSubKey(Onay)) if (o?.GetValue("TabletDeck") is byte[] b && b.Length > 0 && b[0] is 3 or 7) return false;
            return komut.Contains(Exe, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static bool BaslangicDegistir(JsonNode? etkin)
    {
        if (!J.Mantik(etkin)) throw new DeckHatasi("Geçersiz başlangıç seçimi");
        if (!string.Equals(Path.GetFileName(Exe), "Alachem.TabletDeck.exe", StringComparison.OrdinalIgnoreCase)) throw new DeckHatasi("Başlangıç ayarını kurulu EXE’den değiştir.");
        using (var k = Registry.CurrentUser.CreateSubKey(Run))
            if (J.Dogru(etkin)) k.SetValue("TabletDeck", "\"" + Exe + "\" --background", RegistryValueKind.String);
            else k.DeleteValue("TabletDeck", false);
        if (J.Dogru(etkin)) using (var k = Registry.CurrentUser.CreateSubKey(Onay)) k.SetValue("TabletDeck", new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        return BaslangicAcik();
    }

    public static void Hazirla()
    {
        var a = Ayarlar();
        if (!J.Dogru(a["initialized"])) { a["initialized"] = true; Depo.Ana.Kaydet("masaustu", a); }
        HostAyarYaz();
    }

    /// <summary>Pencere kapatılınca ne olsun: "ask" (her seferinde sor, varsayılan), "quit" (tamamen kapat) ya da "background" (arka planda çalışmaya devam et).</summary>
    public static string KapatmaDavranisi => J.S(Ayarlar()["closeAction"]) is "quit" or "background" ? J.S(Ayarlar()["closeAction"])! : "ask";

    // DeckHost penceresi kapatma ayarını bu dosyadan okur.
    static void HostAyarYaz() => Veri.Yaz("host-settings.json", new JsonObject { ["closeAction"] = KapatmaDavranisi });

    /// <summary>POST /api/desktop-settings: closeAction (ask|quit|background), dropPanel (hızlı panel açık/kapalı).</summary>
    public static JsonObject AyarDegistir(JsonObject body)
    {
        lock (Kilit)
        {
            var a = Ayarlar();
            foreach (var (k, v) in body)
            {
                switch (k)
                {
                    case "closeAction": if (J.S(v) is not ("ask" or "quit" or "background")) throw new DeckHatasi("Geçersiz kapatma seçimi"); a[k] = J.S(v); break;
                    case "dropPanel": if (!J.Mantik(v)) throw new DeckHatasi("Geçersiz hızlı panel seçimi"); a[k] = J.Dogru(v); break;
                    case "dropSide": if (J.S(v) is not ("right" or "left" or "top")) throw new DeckHatasi("Geçersiz hızlı panel yeri"); a[k] = J.S(v); break;
                    default: throw new DeckHatasi("Geçersiz masaüstü ayarı");
                }
            }
            Depo.Ana.Kaydet("masaustu", a);
            HostAyarYaz();
        }
        Cekmece.Esitle();
        return Anlik();
    }

    public static JsonObject KipDegistir(JsonNode? yeni)
    {
        if (J.S(yeni) is not ("desktop" or "ipad")) throw new DeckHatasi("Geçersiz çalışma modu");
        kip = J.S(yeni)!;
        if (kip == "desktop") Kontrol(false);
        return Anlik();
    }

    public static void UzakEtkin(string? adres)
    {
        if (adres is null or "127.0.0.1" or "::1" or "::ffff:127.0.0.1" || !OtoUzak) return;
        var simdi = Environment.TickCount64;
        lock (Kilit)
        {
            var yeniOturum = simdi - sonUzak > 15_000; sonUzak = simdi;
            if (yeniOturum) { kip = "ipad"; Kontrol(true); }
        }
    }

    public static JsonObject Anlik() => new() { ["mode"] = kip, ["startup"] = BaslangicAcik(), ["autoRemote"] = OtoUzak, ["closeAction"] = KapatmaDavranisi, ["dropPanel"] = Cekmece.Istendi, ["dropSide"] = Cekmece.Yan, ["dropOpen"] = Cekmece.Acik, ["native"] = Veri.OkuNesne("desktop-status.json") };

    /// <summary>Eşleştirme anahtarı değişti: pencere yenisiyle yeniden açılır.</summary>
    public static void Yenile()
    {
        lock (Kilit) { if (surec is not { HasExited: false }) return; try { surec.Kill(); surec.WaitForExit(3000); } catch { } surec = null; }
        PanelAc(Uclar.PanelAdresi);
    }

    /// <summary>adres anahtarsızdır: anahtar komut satırında görünmesin diye ortam değişkeniyle verilir.</summary>
    public static bool PanelAc(string adres, bool arkaPlan = false, string? gorunum = null)
    {
        if (!arkaPlan) Kapanis.Uyan();
        kip = "desktop"; Kontrol(arkaPlan, gorunum);
        lock (Kilit)
        {
            if (surec is { HasExited: false }) return true;
            var exe = Path.Combine(Veri.Uygulama, "helpers", "DeckHost", "DeckHost.exe");
            if (!File.Exists(exe)) return false;
            try
            {
                surec = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, Environment = { ["TABLETDECK_ANAHTAR"] = Uclar.Anahtar }, ArgumentList = { Environment.ProcessId.ToString(CultureInfo.InvariantCulture), adres, arkaPlan ? "background" : "visible", Veri.Klasor } });
                return true;
            }
            catch (System.ComponentModel.Win32Exception) { Veri.Yaz("desktop-status.json", new JsonObject { ["native"] = false, ["error"] = "Masaüstü penceresi başlatılamadı" }); }
        }
        return false;
    }

    /// <summary>Uygulama zaten açıksa onun penceresini öne getirir.</summary>
    public static bool VarOlaniAc(int port, string anahtar)
    {
        try
        {
            using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            using var r = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/desktop-open") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            r.Headers.Add("X-Deck-Token", anahtar);
            return h.Send(r).IsSuccessStatusCode;
        }
        catch { return false; }
    }
}

/// <summary>Oturum açmış masaüstü uygulamalarına dar köprü (UiBridge): Spotify cihaz/çalma listesi, NVIDIA App yenileme. Kimlik bilgisi okunmaz.</summary>
public static class Kopru
{
    static readonly object Kilit = new();
    static readonly HashSet<string> Izinli = ["spotify-status", "spotify-devices", "spotify-device", "spotify-playlists", "spotify-add", "spotify-cancel", "nvidia-refresh"];

    public static JsonObject Cagir(string eylem, JsonObject? govde = null)
    {
        if (!Izinli.Contains(eylem)) throw new DeckHatasi("Desteklenmeyen uygulama komutu");
        var yardimci = Environment.GetEnvironmentVariable("TABLETDECK_UI_BRIDGE") is { Length: > 0 } e ? e : Path.Combine(Veri.Uygulama, "helpers", "UiBridge", "UiBridge.exe");
        lock (Kilit)
        {
            Surec.Sonuc r;
            try { r = Surec.Calistir(yardimci, [eylem], 18, (govde ?? []).ToJsonString()); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or TimeoutException) { throw new DeckHatasi("Masaüstü okuyucusu yanıt vermedi. Spotify / NVIDIA App’i PC’de aç."); }
            JsonObject d;
            try { d = JsonNode.Parse(r.Metin) as JsonObject ?? throw new FormatException(); }
            catch (Exception) { throw new DeckHatasi("Masaüstü okuyucusu yanıt vermedi. Spotify / NVIDIA App’i PC’de aç."); }
            if (J.S(d["error"]) is { Length: > 0 } h) throw new DeckHatasi(h);
            return d;
        }
    }

    public static JsonObject SpotifyDurum()
    {
        try { var d = Cagir("spotify-status"); d["updated"] = J.Simdi(); return d; }
        catch (Exception e) { return new JsonObject { ["available"] = false, ["devices"] = new JsonArray(), ["reason"] = J.Kisalt(e.Message, 180) }; }
    }
}

/// <summary>Yalnız yerel üretici raporlarını okur; sürücü indirmez/kurmaz (updates.py).</summary>
public static partial class Raporlar
{
    static Dictionary<string, string> Alanlar(XElement e) => e.Elements().GroupBy(c => c.Name.LocalName).ToDictionary(g => g.Key, g => g.Last().Value.Trim());
    static string MetinOku(string yol)
    {
        var ham = File.ReadAllBytes(yol);
        if (ham.Length >= 2 && ((ham[0] == 0xFF && ham[1] == 0xFE) || (ham[0] == 0xFE && ham[1] == 0xFF))) return (ham[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(ham, 2, ham.Length - 2);
        return Encoding.UTF8.GetString(ham).TrimStart('\uFEFF');
    }

    public static JsonObject Intel(string? kok = null)
    {
        kok ??= @"C:\ProgramData\Intel\DSA\Data"; var yol = Path.Combine(kok, "session.xml");
        var s = new JsonObject { ["installed"] = Directory.Exists(kok), ["available"] = false, ["source"] = "Intel DSA yerel raporu", ["items"] = new JsonArray(), ["history"] = new JsonArray(), ["checked"] = null };
        if (!File.Exists(yol)) { s["reason"] = "Intel DSA tarama raporu bulunamadı"; return s; }
        try
        {
            var kokE = XDocument.Load(yol).Root!; var ust = Alanlar(kokE);
            s["checked"] = ust.GetValueOrDefault("BackgroundUpdateLastCheck") is { Length: > 0 } b ? b : ust.GetValueOrDefault("LastRun");
            s["reportModified"] = new DateTimeOffset(File.GetLastWriteTimeUtc(yol)).ToUnixTimeMilliseconds() / 1000.0;
            var guncel = kokE.Elements().FirstOrDefault(n => n.Name.LocalName == "Updates");
            var ogeler = (JsonArray)s["items"]!;
            if (guncel is not null)
                foreach (var n in guncel.DescendantsAndSelf())
                {
                    var f = Alanlar(n);
                    if (string.IsNullOrEmpty(f.GetValueOrDefault("Name")) || string.IsNullOrEmpty(f.GetValueOrDefault("Version")) || string.IsNullOrEmpty(f.GetValueOrDefault("DownloadUrl"))) continue;
                    ogeler.Add(new JsonObject
                    {
                        ["name"] = f["Name"], ["version"] = f["Version"], ["installedVersion"] = f.GetValueOrDefault("TelemetryInstalledVersion", ""), ["date"] = f.GetValueOrDefault("ReleaseDate", ""),
                        ["status"] = f.GetValueOrDefault("InstallationStatus", ""), ["hidden"] = f.GetValueOrDefault("IsHidden") == "true", ["blocked"] = f.GetValueOrDefault("IsBlocked") == "true",
                        ["size"] = long.TryParse(f.GetValueOrDefault("Size"), out var sz) ? sz : 0,
                    });
                }
            var gecmis = Path.Combine(kok, "install-history.json");
            if (File.Exists(gecmis))
                foreach (var r in J.Dizi(JsonNode.Parse(MetinOku(gecmis))).TakeLast(5).OfType<JsonObject>())
                    ((JsonArray)s["history"]!).Add(new JsonObject(new[] { "Name", "Version", "Status", "Timestamp" }.Select(k => KeyValuePair.Create(k, r[k]?.DeepClone()))));
            s["available"] = true; s["count"] = ogeler.OfType<JsonObject>().Count(i => !J.Dogru(i["hidden"]) && !J.Dogru(i["blocked"]));
        }
        catch (Exception e) { s["reason"] = "Intel raporu okunamadı: " + J.Kisalt(e.Message, 100); }
        return s;
    }

    [GeneratedRegex(@"(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d).*?Callback ssFinish")] private static partial Regex BitisRe();
    [GeneratedRegex(@"ValidDrvCount\s*=\s*(\d+)")] private static partial Regex SayiRe();
    [GeneratedRegex(@"ssProScan\s*\[dev/drv\s*:\s*\d+/(\d+)\]")] private static partial Regex ProRe();

    public static JsonObject Booster(string? kok = null)
    {
        kok ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IObit", "Driver Booster");
        var s = new JsonObject { ["installed"] = Directory.Exists(kok), ["available"] = false, ["source"] = "Driver Booster son tamamlanan tarama kaydı", ["count"] = null, ["proCount"] = null, ["checked"] = null, ["reason"] = "" };
        var klasor = Path.Combine(kok, "Logs", "Scan");
        if (Directory.Exists(klasor))
            foreach (var yol in Directory.EnumerateFiles(klasor, "*.log").OrderByDescending(Path.GetFileName, StringComparer.Ordinal))
            {
                try
                {
                    var metin = MetinOku(yol);
                    if (!metin.Contains("Callback ssFinish")) continue;
                    var es = BitisRe().Matches(metin);
                    if (es.Count == 0) continue;
                    var bolum = metin[..(es[^1].Index + es[^1].Length)];
                    var std = SayiRe().Matches(bolum); var pro = ProRe().Matches(bolum);
                    if (std.Count == 0) continue;
                    s["available"] = true; s["count"] = int.Parse(std[^1].Groups[1].Value, CultureInfo.InvariantCulture); s["proCount"] = pro.Count > 0 ? int.Parse(pro[^1].Groups[1].Value, CultureInfo.InvariantCulture) : null;
                    s["checked"] = es[^1].Groups[1].Value; s["reason"] = "Son kayıt · canlı tarama değildir";
                    break;
                }
                catch (IOException) { }
            }
        if (!J.Dogru(s["available"])) s["reason"] = "Tamamlanmış, okunabilir Driver Booster tarama sonucu bulunamadı";
        return s;
    }

    [GeneratedRegex(@"^\d{3}\.\d{2}$")] private static partial Regex SurumRe();

    public static JsonObject Nvidia(string? oneriler = null)
    {
        var kok = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NVIDIA Corporation", "NVIDIA App", "UpdateFramework", "status");
        var s = new JsonObject { ["installed"] = Directory.Exists(kok), ["available"] = Directory.Exists(kok), ["driverPackage"] = null, ["appPackage"] = null, ["checked"] = null, ["source"] = "NVIDIA App yerel güncelleme önbelleği" };
        foreach (var (bilesen, anahtar) in new[] { ("grd", "driverPackage"), ("nvapp", "appPackage") })
        {
            var yol = Path.Combine(kok, bilesen, "download.json");
            try
            {
                if (JsonNode.Parse(MetinOku(yol)) is JsonArray satirlar && satirlar.Count > 0 && satirlar[^1] is JsonObject son)
                {
                    s[anahtar] = new JsonObject { ["version"] = J.K(son["version"]), ["percent"] = J.K(son["percentComplete"]), ["downloaded"] = J.K(son["downloadedBytes"]), ["total"] = J.K(son["totalBytes"]) };
                    s["checked"] = Math.Max(J.Sayi(s["checked"]) ?? 0, new DateTimeOffset(File.GetLastWriteTimeUtc(yol)).ToUnixTimeMilliseconds() / 1000.0);
                }
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { }
        }
        var oneriYolu = oneriler ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NVIDIA Corporation", "NVIDIA App", "NvBackend", "DriverRecommendations.dat");
        s["updates"] = new JsonArray(); s["recommendationsRead"] = false; s["checkTime"] = null;
        try
        {
            var rapor = JsonNode.Parse(MetinOku(oneriYolu)) as JsonObject ?? [];
            s["recommendationsRead"] = true; s["checkTime"] = J.K(rapor["checkTime"]);
            s["updates"] = J.DiziYap(J.Dizi(rapor["updates"]).OfType<JsonObject>().Where(r => SurumRe().IsMatch(r["version"] is JsonValue ? r["version"]!.ToString() : ""))
                .Select(r => (JsonNode?)new JsonObject(new[] { "name", "version", "releaseDateTime", "isBeta", "driverType" }.Select(k => KeyValuePair.Create(k, r[k]?.DeepClone()))))) ;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { }
        s["note"] = "NVIDIA App sürücü önerisi otomatik okunur. Yeni çevrimiçi kontrol ve kurulum NVIDIA App içinde yapılır.";
        return s;
    }

    public static JsonObject Oku() => new() { ["intel"] = Intel(), ["booster"] = Booster(), ["nvidia"] = Nvidia(), ["refreshed"] = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.ffffffzzz", CultureInfo.InvariantCulture) };
}
