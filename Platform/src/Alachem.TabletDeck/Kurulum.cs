using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Alachem.TabletDeck;

/// <summary>Tek başlangıç envanteri ve isteğe bağlı salt okunur WinGet sürüm sorgusu; asla kurulum yapmaz (setup_apps.py).</summary>
public static partial class Kurulum
{
    public sealed record Ogesi(string Id, string Ad, string Grup, string Ozellik, string Url, string[] Exe, string[] Yollar, string? Winget, string Desen);
    static Ogesi O(string id, string ad, string grup, string ozellik, string url, string[]? exe = null, string[]? yollar = null, string? winget = null, string? desen = null) =>
        new(id, ad, grup, ozellik, url, exe ?? [], yollar ?? [], winget, desen ?? Regex.Escape(ad));

    public static readonly Ogesi[] Katalog =
    [
        O("webview", "Microsoft Edge WebView2", "core", "PC uygulamasının arayüzü", "https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download-section", winget: "Microsoft.EdgeWebView2Runtime"),
        O("dotnet", ".NET 10 Desktop Runtime", "core", "Masaüstü pencere ve RTSS yardımcısı", "https://dotnet.microsoft.com/en-us/download/dotnet/10.0", winget: "Microsoft.DotNet.DesktopRuntime.10"),
        O("rtss", "RivaTuner Statistics Server", "fps", "FPS ve oyun içi gösterge", "https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/", ["RTSS.exe"], ["RivaTuner Statistics Server/RTSS.exe"], "Guru3D.RTSS", "RivaTuner|^RTSS"),
        O("equalizerapo", "Equalizer APO", "optional", "Ses stüdyosu motoru: sistem geneli ekolayzır (kurulumda ses aygıtını seç, bir kez yeniden başlat)", "https://sourceforge.net/projects/equalizerapo/", ["Editor.exe"], ["EqualizerAPO/Editor.exe"], null, "Equalizer ?APO"),
        O("gg", "SteelSeries GG", "optional", "Klavye ışığı, kayıtlı profiller ve Sonar", "https://steelseries.com/gg/download", ["SteelSeriesGG.exe"], ["SteelSeries/GG/SteelSeriesGG.exe"], "SteelSeries.GG", "SteelSeries.*GG"),
        O("dsx", "DSX", "optional", "İsteğe bağlı sanal kumanda ve gelişmiş profiller", "https://store.steampowered.com/app/1812620/DSX/", ["DSX.exe"], [], null, @"^DSX(?:\s|$)"),
        O("spotify", "Spotify", "optional", "Müzik, kaydetme ve cihaz geçişi; diğer medya uygulamaları da desteklenir", "https://www.spotify.com/download/windows/", ["Spotify.exe"], ["Spotify/Spotify.exe"], "Spotify.Spotify"),
        O("nvidia", "NVIDIA App", "optional", "NVIDIA sürücü raporları; GPU ölçümü için uygulamanın açık olması gerekmez", "https://www.nvidia.com/en-us/software/nvidia-app/", ["NVIDIA app.exe"], ["NVIDIA Corporation/NVIDIA app/CEF/NVIDIA app.exe"], "Nvidia.NVIDIAApp", @"^NVIDIA App(?:\s+\d|$)"),
        O("winget", "Windows App Installer / WinGet", "optional", "Uygulama sürümlerini Microsoft kataloğuyla karşılaştırma", "https://apps.microsoft.com/detail/9NBLGGH4NNS1", ["winget.exe"], [], null, "App Installer|Uygulama Yükleyici"),
    ];

    static readonly object Kilit = new();
    static JsonObject? durum; static bool yerelMesgul, surumMesgul; static volatile bool surumIptal;
    const double Omur = 12 * 3600;

    static JsonObject D()
    {
        lock (Kilit)
        {
            if (durum is not null) return durum;
            var onbellek = Veri.Oku("setup-versions.json") as JsonObject ?? [];
            if (onbellek.ContainsKey("apps") && onbellek["apps"] is not JsonObject) onbellek["apps"] = new JsonObject();
            if (!J.SayiMi(onbellek["checked"])) onbellek["checked"] = null;
            durum = new JsonObject
            {
                ["checked"] = null, ["apps"] = new JsonArray(), ["checking"] = false, ["versionsChecking"] = false, ["versionsChecked"] = J.K(onbellek["checked"]),
                ["versions"] = J.K(onbellek["apps"]) ?? new JsonObject(), ["versionMessage"] = "Sürüm kontrolü bekleniyor", ["versionSource"] = "WinGet / Microsoft kataloğu",
            };
            return durum;
        }
    }

    static List<Dictionary<string, string>> KayitDefteri()
    {
        var satirlar = new List<Dictionary<string, string>>();
        foreach (var kovan in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var gorunum in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                try
                {
                    using var taban = RegistryKey.OpenBaseKey(kovan, gorunum);
                    using var k = taban.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (k is null) continue;
                    foreach (var ad in k.GetSubKeyNames())
                        try
                        {
                            using var alt = k.OpenSubKey(ad); if (alt is null) continue;
                            var s = new Dictionary<string, string>();
                            foreach (var n in new[] { "DisplayName", "DisplayVersion", "InstallLocation", "DisplayIcon" })
                                if (alt.GetValue(n) is { } v) s[n] = v is string[] a ? string.Join(" ", a) : v.ToString() ?? "";
                            if (!string.IsNullOrEmpty(s.GetValueOrDefault("DisplayName"))) satirlar.Add(s);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return satirlar;
    }

    [GeneratedRegex(@"\d+(?:\.\d+){1,4}")] private static partial Regex SurumRe();
    static string DosyaSurumu(string yol)
    {
        try
        {
            var i = FileVersionInfo.GetVersionInfo(yol);
            if (!string.IsNullOrEmpty(i.ProductVersion) && SurumRe().Match(i.ProductVersion) is { Success: true } m) return m.Value;
            int[] v = [i.FileMajorPart, i.FileMinorPart, i.FileBuildPart, i.FilePrivatePart];
            return v.Any(x => x != 0) ? string.Join('.', v) : "";
        }
        catch { return ""; }
    }

    static string? Nerede(string exe)
    {
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            try { var p = Path.Combine(d.Trim('"'), exe); if (File.Exists(p)) return p; } catch (ArgumentException) { }
        var la = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (la is not null && File.Exists(Path.Combine(la, "Microsoft", "WindowsApps", exe))) return Path.Combine(la, "Microsoft", "WindowsApps", exe);
        return null;
    }

    static JsonObject Algila(Ogesi s, List<Dictionary<string, string>> kayitlar, List<(string Ad, string? Exe)> surecler, List<JsonObject> uygulamalar)
    {
        var kokler = new[] { "ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA", "APPDATA" }.Select(Environment.GetEnvironmentVariable).Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).ToList();
        var desen = new Regex(s.Desen, RegexOptions.IgnoreCase);
        var eslesen = kayitlar.Where(r => desen.IsMatch(r.GetValueOrDefault("DisplayName", ""))).ToList();
        var adli = uygulamalar.Where(a => desen.IsMatch(J.S(a["name"]) ?? "")).ToList();
        var exeler = s.Exe.Select(x => x.ToLowerInvariant()).ToHashSet();
        var adaylar = kokler.SelectMany(k => s.Yollar.Select(r => Path.Combine(k, r))).ToList();
        foreach (var r in eslesen)
        {
            var konum = r.GetValueOrDefault("InstallLocation", "").Trim('"', ' ');
            if (konum.Length > 0) adaylar.AddRange(s.Exe.Select(n => Path.Combine(konum, n)));
            var m = Regex.Match(r.GetValueOrDefault("DisplayIcon", ""), "^\"?(.+?\\.exe)(?:\"|,|$)", RegexOptions.IgnoreCase);
            if (m.Success && exeler.Contains(Path.GetFileName(m.Groups[1].Value).ToLowerInvariant())) adaylar.Add(m.Groups[1].Value);
        }
        foreach (var a in adli)
            foreach (var k in new[] { "exe", "target" })
                if (J.S(a[k]) is { Length: > 0 } v && Path.GetExtension(v).ToLowerInvariant() is ".exe" or ".lnk") adaylar.Add(v);
        adaylar.AddRange(surecler.Where(p => p.Exe is not null && exeler.Contains(p.Ad.ToLowerInvariant())).Select(p => p.Exe!));
        if (s.Id == "winget" && Nerede("winget.exe") is { } w) adaylar.Add(w);
        if (s.Id == "webview")
            foreach (var k in kokler)
            {
                var d = Path.Combine(k, "Microsoft", "EdgeWebView", "Application");
                if (Directory.Exists(d)) foreach (var alt in Directory.GetDirectories(d)) adaylar.Add(Path.Combine(alt, "msedgewebview2.exe"));
            }
        if (s.Id == "dotnet")
        {
            var tabanlar = new List<string> { Path.Combine(Veri.Uygulama, "runtime"), Path.Combine(Veri.Uygulama, "dotnet") }; if (kokler.Count > 0) tabanlar.Add(Path.Combine(kokler[0], "dotnet"));
            var klasorler = tabanlar.Select(b => Path.Combine(b, "shared", "Microsoft.WindowsDesktop.App")).Where(Directory.Exists)
                .SelectMany(b => Directory.GetDirectories(b, "10.*")).Where(p => File.Exists(Path.Combine(p, "WindowsBase.dll"))).ToList();
            var en = klasorler.OrderByDescending(p => SurumDizisi(Path.GetFileName(p)) ?? [], Karsilastirici.Ornek).FirstOrDefault();
            return new JsonObject { ["installed"] = en is not null, ["version"] = en is null ? "" : Path.GetFileName(en), ["running"] = false, ["openable"] = false };
        }
        var yol = adaylar.FirstOrDefault(File.Exists);
        var katalog = adli.FirstOrDefault(a => !string.IsNullOrEmpty(J.S(a["target"])) && J.S(a["kind"]) is "uri" or "aumid" or "shortcut" or "uwp" or "shell");
        var kurulu = yol is not null || katalog is not null;
        var surum = kurulu ? eslesen.Select(r => r.GetValueOrDefault("DisplayVersion", "")).FirstOrDefault(v => v.Length > 0) ?? "" : "";
        if (surum.Length == 0 && yol is not null) surum = DosyaSurumu(yol);
        if (s.Id == "dsx" && surum is "1.0" or "1.0.0" or "1.0.0.0") surum = "";
        var calisiyor = surecler.Any(p => exeler.Contains(p.Ad.ToLowerInvariant()));
        return new JsonObject { ["installed"] = kurulu, ["version"] = surum, ["running"] = calisiyor, ["openable"] = kurulu && s.Id is not ("webview" or "winget"), ["_exe"] = yol, ["_app"] = J.K(katalog?["id"]) };
    }

    sealed class Karsilastirici : IComparer<int[]>
    {
        public static readonly Karsilastirici Ornek = new();
        public int Compare(int[]? a, int[]? b)
        {
            a ??= []; b ??= [];
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++) if (a[i] != b[i]) return a[i].CompareTo(b[i]);
            return a.Length.CompareTo(b.Length);
        }
    }

    public static bool YerelYenile()
    {
        lock (Kilit) { var s = D(); if (yerelMesgul) return false; yerelMesgul = true; s["checking"] = true; }
        try
        {
            var kayitlar = KayitDefteri(); var surecler = Yerel.Surecler(false).Select(p => (p.Ad, (string?)(string.IsNullOrEmpty(p.Exe) ? null : p.Exe))).ToList();
            List<JsonObject> uyg; lock (Kutuphane.Mutex) uyg = Kutuphane.Katalog.Values.Select(v => (JsonObject)v.DeepClone()).ToList();
            var satirlar = new JsonArray();
            foreach (var sp in Katalog)
            {
                var o = new JsonObject { ["id"] = sp.Id, ["name"] = sp.Ad, ["group"] = sp.Grup, ["feature"] = sp.Ozellik, ["url"] = sp.Url, ["winget"] = sp.Winget };
                foreach (var (k, v) in Algila(sp, kayitlar, surecler, uyg)) o[k] = v?.DeepClone();
                satirlar.Add(o);
            }
            lock (Kilit) { D()["apps"] = satirlar; D()["checked"] = J.Simdi(); }
            return true;
        }
        finally { lock (Kilit) { yerelMesgul = false; D()["checking"] = false; } }
    }

    [GeneratedRegex(@"^[vV]?(\d{1,9}(?:\.\d{1,9}){1,4})(?:[-+][A-Za-z0-9.]+)?$")] private static partial Regex SurumDiziRe();
    public static int[]? SurumDizisi(string? deger)
    {
        if (deger is null) return null;
        var m = SurumDiziRe().Match(deger);
        if (!m.Success) return null;
        var n = m.Groups[1].Value.Split('.').Select(int.Parse).ToList();
        while (n.Count < 5) n.Add(0);
        return [.. n];
    }

    [GeneratedRegex(@"\x1b\[[0-?]*[ -/]*[@-~]")] private static partial Regex AnsiRe();
    public static JsonObject WingetCoz(string metin)
    {
        metin = AnsiRe().Replace(metin, ""); var sonuc = new JsonObject();
        foreach (var s in Katalog)
        {
            if (s.Winget is null) continue;
            var m = Regex.Match(metin, @"(?mi)^.*?\s" + Regex.Escape(s.Winget) + @"\s+([^\r\n]+)");
            if (!m.Success) continue;
            var degerler = m.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var kurulu = degerler.Length > 0 ? degerler[0] : ""; var mevcut = degerler.Length > 1 && SurumDizisi(degerler[1]) is not null ? degerler[1] : null;
            var a = SurumDizisi(kurulu); var b = SurumDizisi(mevcut);
            sonuc[s.Id] = new JsonObject { ["installed"] = kurulu, ["available"] = mevcut, ["status"] = a is not null && b is not null && Karsilastirici.Ornek.Compare(b, a) > 0 ? "update" : a is not null && mevcut is null ? "no-update" : "unknown" };
        }
        return sonuc;
    }

    public static bool SurumleriDenetle()
    {
        lock (Kilit)
        {
            var s = D();
            if (surumMesgul) return false;
            if (surumIptal) { s["versionMessage"] = "Sürüm kontrolü durduruldu"; return false; }
            surumMesgul = true; s["versionsChecking"] = true; s["versionMessage"] = "Microsoft kataloğu kontrol ediliyor";
        }
        try
        {
            var exe = Nerede("winget.exe") ?? throw new DeckHatasi("Sürüm kontrolü için WinGet kurulu olmalı; kurulum kontrolü çalışmaya devam eder.");
            // list salt okunurdur: kurulum/yükseltme bayrağı, kaynak onayı veya yükseltme yok.
            var r = Surec.Calistir(exe, ["list", "--source", "winget", "--disable-interactivity"], 35);
            if (surumIptal) throw new DeckHatasi("Sürüm kontrolü durduruldu");
            var metin = new UTF8Encoding(false).GetString([.. r.Cikti, .. r.Hata]).TrimStart('﻿');
            if (r.Kod != 0) throw new DeckHatasi("WinGet kataloğuna ulaşılamadı veya kaynak onayı gerekiyor. WinGet’i PC’de açıp kontrol et; otomatik onay verilmedi.");
            var surumler = WingetCoz(metin); var simdi = J.Simdi();
            lock (Kilit)
            {
                var s = D(); s["versions"] = surumler; s["versionsChecked"] = simdi; s["versionMessage"] = "Kontrol tamamlandı · Microsoft kataloğu";
                Veri.Yaz("setup-versions.json", new JsonObject { ["checked"] = simdi, ["apps"] = surumler.DeepClone() });
            }
            return true;
        }
        catch (Exception e)
        {
            lock (Kilit) D()["versionMessage"] = e is DeckHatasi ? e.Message : "Sürüm kontrolü tamamlanamadı; önceki sonuçlar korunuyor.";
            return false;
        }
        finally { lock (Kilit) { surumMesgul = false; D()["versionsChecking"] = false; } }
    }

    static JsonObject GuncellemeBilgisi(JsonObject satir, JsonObject surumler)
    {
        var sonuc = surumler[J.S(satir["id"])!]?.DeepClone() as JsonObject ?? new JsonObject { ["status"] = "unknown" };
        var yerel = SurumDizisi(J.S(satir["version"])); var mevcut = SurumDizisi(J.S(sonuc["available"]));
        if (J.Dogru(satir["installed"]) && yerel is not null && mevcut is not null && Karsilastirici.Ornek.Compare(yerel, mevcut) >= 0) { sonuc["status"] = "no-update"; sonuc["available"] = null; }
        return sonuc;
    }

    public static JsonObject Anlik()
    {
        JsonObject deger; lock (Kilit) deger = (JsonObject)D().DeepClone();
        var surumler = deger["versions"] as JsonObject ?? []; deger.Remove("versions");
        var satirlar = J.Dizi(deger["apps"]).OfType<JsonObject>().ToList();
        foreach (var r in satirlar)
        {
            foreach (var k in r.Select(kv => kv.Key).Where(k => k.StartsWith('_')).ToList()) r.Remove(k);
            var g = GuncellemeBilgisi(r, surumler); r["update"] = g;
            r["canDownload"] = !J.Dogru(r["installed"]); r["canUpdate"] = J.Dogru(r["installed"]) && J.S(g["status"]) == "update";
        }
        deger["coreReady"] = satirlar.Count > 0 && satirlar.Where(r => J.S(r["group"]) == "core").All(r => J.Dogru(r["installed"]));
        deger["sensorReady"] = AgTrafik.Kurulu;   // sensörleri ALACHEM yönetici yardımcısı okur (MSI Afterburner gerekmez)
        deger["helperInstalled"] = AgTrafik.Kurulu;
        deger["installedCount"] = satirlar.Count(r => J.Dogru(r["installed"]));
        return deger;
    }

    public static JsonObject Eylem(JsonObject body)
    {
        var op = J.S(body["action"]);
        if (op is "refresh" or "versions")
        {
            if (!Kapi.Acik("requirements")) throw new DeckHatasi("Önce Gerekli uygulamalar modülünü çalıştır.");
            Dur.Is("kurulum", op == "refresh" ? () => YerelYenile() : () => SurumleriDenetle());
            return Anlik();
        }
        var sp = Katalog.FirstOrDefault(r => r.Id == J.S(body["id"])) ?? throw new DeckHatasi("Bilinmeyen uygulama");
        JsonObject satir; JsonObject surumler;
        lock (Kilit) { satir = (JsonObject?)J.Dizi(D()["apps"]).OfType<JsonObject>().FirstOrDefault(r => J.S(r["id"]) == sp.Id)?.DeepClone() ?? []; surumler = (JsonObject)D()["versions"]!.DeepClone(); }
        if (op == "site")
        {
            if (J.Dogru(satir["installed"]) && J.S(GuncellemeBilgisi(satir, surumler)["status"]) != "update") throw new DeckHatasi("Uygulama kurulu; indirme düğmesi yalnızca eksik kurulum veya bilinen güncelleme için kullanılabilir.");
            Surec.Ac(sp.Url); return new JsonObject { ["opened"] = true };
        }
        if (op == "install")
        {
            // winget kimliği olan eksik uygulamayı sessiz kurar; kurulum programı gerekirse Windows izni ister.
            if (J.Dogru(satir["installed"])) throw new DeckHatasi("Uygulama zaten kurulu.");
            if (sp.Winget is not { Length: > 0 } kimlik) throw new DeckHatasi("Bu uygulama otomatik kurulamıyor; indirme sitesini kullan.");
            var exe = Nerede("winget.exe") ?? throw new DeckHatasi("Otomatik kurulum için WinGet gerekli; indirme sitesini kullan.");
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "install", "--id", kimlik, "-e", "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity" } })
                ?? throw new DeckHatasi("Kurulum başlatılamadı.");
            _ = Task.Run(() => { try { p.WaitForExit(15 * 60 * 1000); } catch { } finally { p.Dispose(); YerelYenile(); } });
            return new JsonObject { ["installing"] = true };
        }
        if (op == "open")
        {
            if (!J.Dogru(satir["installed"]) || !J.Dogru(satir["openable"])) throw new DeckHatasi("Bu uygulama doğrudan açılamıyor");
            if (J.S(satir["_app"]) is { Length: > 0 } app) Kutuphane.Baslat(app);
            else if (J.S(satir["_exe"]) is { Length: > 0 } exe && File.Exists(exe)) Surec.Ac(exe);
            else throw new DeckHatasi("Dosya artık bulunamıyor; kurulum durumunu yenile");
            return new JsonObject { ["opened"] = true };
        }
        throw new DeckHatasi("Bilinmeyen kurulum işlemi");
    }

    public static void Duraklat()
    {
        surumIptal = true; Surec.Iptal("winget.exe");
        lock (Kilit) D()["versionMessage"] = "Kontrol durduruldu";
    }
    public static void Devam() => surumIptal = false;

    public static void Isci()
    {
        if (!Kapi.Acik("requirements")) return;
        YerelYenile(); var onbellek = J.Sayi(D()["versionsChecked"]);
        if (onbellek is double c && c != 0 && J.Simdi() - c is >= 0 and < Omur)
        {
            lock (Kilit) D()["versionMessage"] = "Son sürüm kontrolü önbellekten · 12 saat";
            return;
        }
        if (Dur.Bekle(5)) return;
        while (!Dur.Istendi && Kapi.Acik("requirements"))
        {
            if (Durum.OyunAcik)
            {
                lock (Kilit) D()["versionMessage"] = "Oyun açık · otomatik internet kontrolü oyun sonrasına ertelendi";
                Dur.Bekle(20); continue;
            }
            SurumleriDenetle(); return;
        }
    }
}
