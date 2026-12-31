using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Alachem.TabletDeck;

/// <summary>Uygulama/oyun kütüphanesi, panel ayarları (ayarlar belgesi) ve Windows başlangıç kayıtları (library.py).</summary>
public static partial class Kutuphane
{
    public static readonly object Mutex = new();
    static JsonObject config = [];
    public static readonly Dictionary<string, JsonObject> Katalog = [];

    /// <summary>Canlı ayarlar (salt okunur kopya değil; değiştirmek için Kaydet).</summary>
    public static JsonObject Config { get { lock (Mutex) return config; } }
    public static JsonObject ConfigKopya() { lock (Mutex) return (JsonObject)config.DeepClone(); }

    public static void Yukle()
    {
        lock (Mutex)
        {
            var depo = Depo.Ana;
            var vardi = depo.Var("ayarlar");
            config = vardi ? depo.Nesne("ayarlar") : new JsonObject { ["slots"] = new JsonArray(), ["autolaunch"] = new JsonArray(), ["custom"] = new JsonArray() };
            if (!config.ContainsKey("onboardingComplete")) config["onboardingComplete"] = vardi || depo.Eksik && DeckOrtam.Adres() is not null;   // ayarlar henüz okunamadıysa kurulum baştan sorulmaz
            if (config["modules"] is not JsonObject m) config["modules"] = m = [];
            foreach (var y in Sema.YeniModuller) if (!m.ContainsKey(y)) m[y] = false;
            depo.Baslangic("ayarlar", config);
            Katalog.Clear();
            foreach (var n in J.Dizi(Veri.Oku("catalog.json"))) if (n is JsonObject o && J.S(o["id"]) is { } id) Katalog[id] = (JsonObject)o.DeepClone();
        }
    }

    public static void Kaydet() { lock (Mutex) Depo.Ana.Kaydet("ayarlar", config); }

    public static string Kimlik(string hedef) => J.Sha(hedef, 20);

    [GeneratedRegex(@"steam|epic|xbox|ubisoft|discord|spotify|nvidia|obs|msi|razer|gog|battle|ea app|ea desktop|riot|dsx|afterburner|hwinfo", RegexOptions.IgnoreCase)]
    private static partial Regex OyuncuAraciRe();

    /// <summary>Başlat menüsü + masaüstü kısayolları, Steam ve Epic oyunları, özel EXE'ler.</summary>
    public static int Tara()
    {
        var betik = Path.Combine(Veri.Uygulama, "betikler", "windows_apps.ps1");
        var ham = Surec.PowerShell("& '" + betik.Replace("'", "''") + "'", 60);
        var dugum = string.IsNullOrWhiteSpace(ham) ? new JsonArray() : JsonNode.Parse(ham);
        var ogeler = new List<JsonObject>();
        if (dugum is JsonArray a) ogeler.AddRange(a.OfType<JsonObject>().Select(x => (JsonObject)x.DeepClone()));
        else if (dugum is JsonObject tek) ogeler.Add(tek);

        // Steam başka diske kurulmuş olabilir; yerini kendi kaydı söyler.
        var steam = @"C:\Program Files (x86)\Steam";
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"); if (k?.GetValue("SteamPath") is string { Length: > 0 } sp) steam = Path.GetFullPath(sp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException) { }
        var kutuphaneler = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steam };
        try
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\""))
                kutuphaneler.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        foreach (var k in kutuphaneler)
        {
            var d = Path.Combine(k, "steamapps");
            if (!Directory.Exists(d)) continue;
            foreach (var mf in Directory.EnumerateFiles(d, "appmanifest_*.acf"))
                try
                {
                    var raw = File.ReadAllText(mf);
                    var appid = Regex.Match(raw, "\"appid\"\\s+\"(\\d+)\""); var ad = Regex.Match(raw, "\"name\"\\s+\"([^\"]+)\"");
                    if (appid.Success && ad.Success)
                        ogeler.Add(new JsonObject { ["name"] = ad.Groups[1].Value, ["target"] = "steam://rungameid/" + appid.Groups[1].Value, ["kind"] = "uri", ["exe"] = "", ["icon"] = "", ["category"] = "Oyun" });
                }
                catch (IOException) { }
        }
        var epic = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests";
        if (Directory.Exists(epic))
            foreach (var mf in Directory.EnumerateFiles(epic, "*.item"))
                try
                {
                    var g = JsonNode.Parse(File.ReadAllText(mf)) as JsonObject;
                    if (J.S(g?["AppName"]) is { } app && J.S(g?["DisplayName"]) is { } ad)
                        ogeler.Add(new JsonObject { ["name"] = ad, ["target"] = $"com.epicgames.launcher://apps/{app}?action=launch&silent=true", ["kind"] = "uri", ["exe"] = "", ["icon"] = "", ["category"] = "Oyun" });
                }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { }
        lock (Mutex) ogeler.AddRange(J.Dizi(config["custom"]).OfType<JsonObject>().Select(x => (JsonObject)x.DeepClone()));
        foreach (var (ad, yol) in new[] { ("NVIDIA App", @"C:\Program Files\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe") })
            if (File.Exists(yol) && !ogeler.Any(i => string.Equals(J.S(i["name"]), ad, StringComparison.OrdinalIgnoreCase)))
                ogeler.Add(new JsonObject { ["name"] = ad, ["target"] = yol, ["kind"] = "file", ["exe"] = yol, ["icon"] = "" });

        var kat = new Dictionary<string, JsonObject>();
        foreach (var o in ogeler)
        {
            var id = Kimlik(J.S(o["target"]) ?? ""); o["id"] = id;
            if (!o.ContainsKey("icon")) o["icon"] = "";
            if (!o.ContainsKey("category")) o["category"] = OyuncuAraciRe().IsMatch(J.S(o["name"]) ?? "") ? "Oyuncu araçları" : "Uygulama";
            kat[id] = o;
        }
        lock (Mutex)
        {
            Katalog.Clear(); foreach (var (k, v) in kat) Katalog[k] = v;
            if (!J.Dogru(config["initialized"]))
            {
                var secilen = new List<string>();
                foreach (var kelime in new[] { "Steam", "Epic Games Launcher", "Xbox", "Ubisoft Connect", "Spotify", "Discord", "NVIDIA App", "OBS Studio" })
                    if (kat.Values.FirstOrDefault(i => string.Equals(J.S(i["name"]), kelime, StringComparison.OrdinalIgnoreCase)) is { } m) secilen.Add(J.S(m["id"])!);
                config["slots"] = J.DiziYap(secilen.Take(10)); config["initialized"] = true; Kaydet();
            }
            Veri.Yaz("catalog.json", J.DiziYap(kat.Values.Select(v => (JsonNode?)v.DeepClone())), true);
        }
        GerekliYaz();
        return kat.Count;
    }

    public static void Baslat(string? id)
    {
        JsonObject? app;
        lock (Mutex) app = id is not null && Katalog.TryGetValue(id, out var a) ? a : null;
        if (app is null) throw new DeckHatasi("Uygulama bulunamadı; kütüphaneyi yenile.");
        var hedef = J.S(app["target"]) ?? "";
        if (J.S(app["kind"]) == "shell") Surec.Ac("explorer.exe", "\"shell:AppsFolder\\" + hedef + "\"");
        else
        {
            // Kaldırılmış programın kısayolu kalmışsa Windows yalnız bilgisayarda pencere açar, tablet "açıldı" sanırdı.
            if (J.S(app["kind"]) is "file" or "shortcut" && (!Path.Exists(hedef) || J.S(app["exe"]) is { Length: > 0 } exe && !Path.Exists(exe)))
                throw new DeckHatasi((J.S(app["name"]) ?? "Uygulama") + " bu bilgisayarda bulunamadı; kaldırılmış olabilir. Kütüphaneyi yenile.");
            Surec.Ac(hedef);
        }
    }

    [GeneratedRegex(@"[\x00-\x1f\x7f]")] private static partial Regex DenetimKarakteriRe();

    public static JsonObject AyarDegistir(JsonObject body)
    {
        lock (Mutex)
        {
            var adNode = body.ContainsKey("profileName") ? body["profileName"] : config["profileName"] ?? "";
            if (!J.Metin(adNode) || J.S(adNode)!.Length > 40 || DenetimKarakteriRe().IsMatch(J.S(adNode)!)) throw new DeckHatasi("Profil adı geçersiz");
            var ad = J.S(adNode)!;
            var izinli = Sema.Moduller.ToHashSet();
            var modules = body.ContainsKey("modules") ? body["modules"] : config["modules"] ?? new JsonObject();
            var performance = body.ContainsKey("performance") ? body["performance"] : config["performance"] ?? new JsonObject();
            if (modules is not JsonObject mo || mo.Any(kv => !izinli.Contains(kv.Key) || !J.Mantik(kv.Value))) throw new DeckHatasi("Geçersiz modül seçimi");
            var yeniModul = J.Birlestir(J.Nesne(config["modules"]), mo);
            var paused = body.ContainsKey("pausedModules") ? body["pausedModules"] : config["pausedModules"] ?? new JsonArray();
            if (paused is not JsonArray pa || pa.Any(k => !J.Metin(k) || !Sema.Durdurulabilir.Contains(J.S(k))) || pa.Select(J.S).Distinct().Count() != pa.Count) throw new DeckHatasi("Geçersiz durdurma seçimi");
            if (performance is not JsonObject pe || pe.Any(kv => kv.Key != "economical" || !J.Mantik(kv.Value))) throw new DeckHatasi("Geçersiz performans ayarı");
            var yeni = (JsonObject)config.DeepClone();
            if (body.ContainsKey("appearance"))
            {
                if (body["appearance"] is not JsonObject a || J.S(a["theme"]) is not ("dark" or "light") || J.S(a["columns"]) is not ("auto" or "1" or "2")) throw new DeckHatasi("Geçersiz görünüm");
                var sizes = a.ContainsKey("sizes") ? a["sizes"] : new JsonObject(); var collapsed = a.ContainsKey("collapsed") ? a["collapsed"] : new JsonArray(); var heights = a.ContainsKey("heights") ? a["heights"] : new JsonObject();
                if (sizes is not JsonObject so || so.Any(kv => !izinli.Contains(kv.Key) || J.S(kv.Value) is not ("auto" or "half" or "full"))) throw new DeckHatasi("Geçersiz kart boyutu");
                if (collapsed is not JsonArray co || co.Any(k => !izinli.Contains(J.S(k) ?? "") || J.S(k) == "music")) throw new DeckHatasi("Geçersiz daraltma");
                if (heights is not JsonObject ho || ho.Any(kv => kv.Key != "network" || J.S(kv.Value) is not ("compact" or "normal" or "tall"))) throw new DeckHatasi("Geçersiz kart yüksekliği");
                yeni["appearance"] = new JsonObject { ["theme"] = J.K(a["theme"]), ["columns"] = J.K(a["columns"]), ["sizes"] = so.DeepClone(), ["collapsed"] = J.DiziYap(co.Select(J.S).Distinct()!), ["heights"] = ho.DeepClone() };
            }
            if (body.ContainsKey("layout"))
            {
                if (body["layout"] is not JsonArray l || l.Count != izinli.Count || l.Any(v => !J.Metin(v)) || !l.Select(J.S).ToHashSet().SetEquals(izinli)) throw new DeckHatasi("Geçersiz ekran düzeni");
                yeni["layout"] = l.DeepClone();
            }
            foreach (var key in new[] { "slots", "autolaunch" })
            {
                if (!body.ContainsKey(key)) continue;
                if (body[key] is not JsonArray ham || SecimAyikla(ham, J.Dizi(config[key])) is not { } v) throw new DeckHatasi("Geçersiz uygulama seçimi");
                if (key == "slots" && v.Count > 20) throw new DeckHatasi("En fazla 20 kısayol eklenebilir");
                yeni[key] = J.DiziYap(v);
            }
            if (body.ContainsKey("weatherCity"))
            {
                // Karşılama satırındaki hava durumu için şehir (boş bırakılırsa hava durumu alınmaz).
                if (!J.Metin(body["weatherCity"]) || J.S(body["weatherCity"])!.Trim().Length > 60 || DenetimKarakteriRe().IsMatch(J.S(body["weatherCity"])!)) throw new DeckHatasi("Şehir adı geçersiz");
                yeni["weatherCity"] = J.S(body["weatherCity"])!.Trim();
            }
            yeni["modules"] = yeniModul; yeni["performance"] = pe.DeepClone(); yeni["pausedModules"] = pa.DeepClone(); yeni["profileName"] = ad.Trim();
            config = yeni; Kaydet();
        }
        GerekliYaz();
        return ConfigKopya();
    }

    /// <summary>Uygulama seçimi. Önceden seçilmiş ama artık kurulu olmayan uygulama listeden düşer (yoksa hiçbir seçim kaydedilemezdi);
    /// hiç bilinmeyen kimlik geçersizdir (null).</summary>
    internal static List<string>? SecimAyikla(JsonArray secim, JsonArray eski)
    {
        var onceki = J.Metinler(eski).ToHashSet();
        if (secim.Any(x => !J.Metin(x) || !Katalog.ContainsKey(J.S(x)!) && !onceki.Contains(J.S(x)!))) return null;
        return [.. J.Metinler(secim).Where(Katalog.ContainsKey).Distinct()];
    }

    public static JsonObject OzelEkle(string? ad, string? yol)
    {
        if (string.IsNullOrEmpty(yol) || !Path.IsPathFullyQualified(yol) || !File.Exists(yol) || Path.GetExtension(yol).ToLowerInvariant() is not (".exe" or ".lnk"))
            throw new DeckHatasi("Var olan bir EXE veya LNK dosyasının tam yolunu gir.");
        var tam = Path.GetFullPath(yol);
        var ad2 = string.IsNullOrEmpty(ad) ? Path.GetFileNameWithoutExtension(tam) : ad;
        var oge = new JsonObject { ["name"] = J.Kisalt(ad2, 100), ["target"] = tam, ["exe"] = tam, ["kind"] = "file", ["icon"] = "", ["category"] = "Özel", ["id"] = Kimlik(tam) };
        lock (Mutex)
        {
            var liste = J.Dizi(config["custom"]).OfType<JsonObject>().Where(i => J.S(i["id"]) != J.S(oge["id"])).Select(i => (JsonNode?)i.DeepClone()).ToList();
            liste.Add(oge.DeepClone()); config["custom"] = J.DiziYap(liste); Katalog[J.S(oge["id"])!] = oge; Kaydet();
        }
        return (JsonObject)oge.DeepClone();
    }

    // ---------------------------------------------------------------- Windows başlangıç kayıtları
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Kapali = @"Software\TabletDeck\DisabledRun";
    const string Onay = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    static Dictionary<string, string> KayitOgeleri(RegistryKey kok, string yol)
    {
        var d = new Dictionary<string, string>();
        try
        {
            using var k = kok.OpenSubKey(yol);
            if (k is null) return d;
            foreach (var ad in k.GetValueNames())
                if (k.GetValueKind(ad) is RegistryValueKind.String or RegistryValueKind.ExpandString && k.GetValue(ad, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string s) d[ad] = s;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return d;
    }

    public static JsonArray BaslangicListesi()
    {
        var sonuc = new JsonArray();
        foreach (var (kok, kapsam, yol, etkin) in new[] { (Registry.CurrentUser, "user", Run, true), (Registry.CurrentUser, "disabled", Kapali, false), (Registry.LocalMachine, "machine", Run, true) })
            foreach (var (ad, komut) in KayitOgeleri(kok, yol))
            {
                var aktif = etkin;
                if (etkin)
                    try { using var o = kok.OpenSubKey(Onay); if (o?.GetValue(ad) is byte[] ham && ham.Length > 0 && ham[0] is 3 or 7) aktif = false; } catch { }
                sonuc.Add(new JsonObject { ["id"] = kapsam + ":" + ad, ["name"] = ad, ["command"] = komut, ["enabled"] = aktif, ["editable"] = kapsam != "machine", ["scope"] = kapsam });
            }
        foreach (var (klasor, kapsam) in new[] { (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs\Startup"), "folder"),
                                                (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs\Startup"), "common") })
        {
            if (!Directory.Exists(klasor)) continue;
            foreach (var f in Directory.EnumerateFileSystemEntries(klasor))
            {
                var ad = Path.GetFileName(f);
                if (ad.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                sonuc.Add(new JsonObject { ["id"] = kapsam + ":" + ad, ["name"] = Path.GetFileNameWithoutExtension(f), ["command"] = f, ["enabled"] = true, ["editable"] = false, ["scope"] = kapsam });
            }
        }
        return sonuc;
    }

    public static void BaslangicDegistir(string? kimlik, bool etkin)
    {
        if (kimlik is null || !kimlik.Contains(':')) throw new DeckHatasi("Başlangıç kaydı değişti; listeyi yenile");
        var (kapsam, ad) = (kimlik[..kimlik.IndexOf(':')], kimlik[(kimlik.IndexOf(':') + 1)..]);
        if (kapsam is not ("user" or "disabled")) throw new DeckHatasi("Bu kayıt Windows ayarlarından yönetilir");
        var kaynak = kapsam == "disabled" ? Kapali : Run;
        var degerler = KayitOgeleri(Registry.CurrentUser, kaynak);
        if (!degerler.ContainsKey(ad)) throw new DeckHatasi("Başlangıç kaydı değişti; listeyi yenile");
        var hedef = etkin ? Run : Kapali;
        lock (Mutex)
        {
            var yedek = new JsonObject
            {
                ["enabled"] = new JsonObject(KayitOgeleri(Registry.CurrentUser, Run).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
                ["disabled"] = new JsonObject(KayitOgeleri(Registry.CurrentUser, Kapali).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            };
            Veri.Yaz("startup-backup.json", yedek, true);
            if (hedef != kaynak) KayitTasi(Registry.CurrentUser, kaynak, hedef, ad, ustuneYaz: !etkin);
            if (etkin) using (var k = Registry.CurrentUser.CreateSubKey(Onay)) k.SetValue(ad, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        }
    }

    /// <summary>Kaydı türüyle taşır: %ProgramFiles% gibi değişken içeren kayıt düz metne dönerse Windows programı bulamaz.
    /// Geri açarken program bu arada kendi yeni kaydını yazmışsa eski yol onun üstüne yazılmaz.</summary>
    internal static void KayitTasi(RegistryKey kok, string kaynak, string hedef, string ad, bool ustuneYaz)
    {
        using var k = kok.OpenSubKey(kaynak, true) ?? throw new DeckHatasi("Başlangıç kaydı değişti; listeyi yenile");
        var deger = k.GetValue(ad, null, RegistryValueOptions.DoNotExpandEnvironmentNames) ?? throw new DeckHatasi("Başlangıç kaydı değişti; listeyi yenile");
        using (var h = kok.CreateSubKey(hedef)) if (ustuneYaz || h.GetValue(ad) is null) h.SetValue(ad, deger, k.GetValueKind(ad));
        k.DeleteValue(ad, false);
    }

    public static void BaslangicaEkle(string? id)
    {
        JsonObject app;
        lock (Mutex) { if (id is null || !Katalog.TryGetValue(id, out var a)) throw new DeckHatasi("Uygulama bulunamadı"); app = a; }
        var hedef = J.S(app["kind"]) == "shell" ? "shell:AppsFolder\\" + J.S(app["target"]) : J.S(app["target"]) ?? "";
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        static string Tirnak(string s) => s.Contains(' ') || s.Contains('\t') || s.Length == 0 ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;
        using var k = Registry.CurrentUser.CreateSubKey(Run);
        k.SetValue("TabletDeck - " + J.S(app["name"]), Tirnak(explorer) + " " + Tirnak(hedef), RegistryValueKind.String);
    }

    public static void GerekliYaz()
    {
        List<string> adlar;
        lock (Mutex) adlar = J.Metinler(config["autolaunch"]).Where(Katalog.ContainsKey).Select(i => J.S(Katalog[i]["name"]) ?? "").ToList();
        var metin = "TABLETDECK — GEREKLİ BİLEŞENLER\n\nTemel panel: ek program gerekmez, .NET 10 programın içindedir.\nGPU verileri: Kurulu NVIDIA sürücüsü / nvidia-smi.\n" +
                    "FPS ve oyun içi gösterge: RivaTuner Statistics Server (RTSS). PC üzerinde açık olmalı. FPS, kare süresi ve RTSS istatistik verileri kullanılır; başka FPS kaynağına geçilmez.\n" +
                    "CPU sıcaklığı ve fanlar: ALACHEM yönetici yardımcısı (LibreHardwareMonitor kütüphanesi, bilgisayardaki PawnIO sürücüsü). Yeni sürücü kurulmaz. Masaüstü pencere: Microsoft Edge WebView2 Runtime.\n" +
                    "Müzik: Windows medya oturumu sağlayan Spotify / tarayıcı / medya uygulaması.\nEkolayzır: Ses stüdyosu kartı (motor: Equalizer APO).\n\nTabletDeck açılınca başlatılacak uygulamalar:\n" +
                    (adlar.Count > 0 ? string.Join("\n", adlar) : "(Seçilmedi)") + "\n\nBu liste bilgi amaçlıdır. Seçimleri uygulamadaki Başlangıçlar düğmesinden değiştir.\n" +
                    "\nKurulum ve sürüm durumları: Ana ekran → Gerekli uygulamalar. Eksik bileşenlerin resmî indirme sitelerini buradan açabilirsin.\n";
        try { File.WriteAllText(Veri.Yol("Gerekli-uygulamalar.txt"), metin, new UTF8Encoding(true)); } catch (IOException) { }
    }
}
