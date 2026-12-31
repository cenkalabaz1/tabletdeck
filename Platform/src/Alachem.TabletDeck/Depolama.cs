using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Dosya sistemi yardımcıları (Python Path.stat/resolve karşılıkları).</summary>
public static class Dosya
{
    static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    /// <summary>st_mtime_ns (Windows'ta 100 ns hassasiyet).</summary>
    public static long MtimeNs(FileSystemInfo f) => (f.LastWriteTimeUtc - Epoch).Ticks * 100;
    public static double Mtime(FileSystemInfo f) => (f.LastWriteTimeUtc - Epoch).Ticks / 1e7;
    /// <summary>Her bağlantı ReparsePoint taşır. LinkTarget sorulmaz: her dosya için tanıtıcı açar (4.795 dosyada 3,6 sn; öznitelik 0,5 ms).</summary>
    public static bool Bag(FileSystemInfo f) { try { return f.Exists && f.Attributes.HasFlag(FileAttributes.ReparsePoint); } catch { return false; } }
    /// <summary>Dosya taramadan beri değişmemiş mi. mtime (ns) double'a sığmaz; J.Sayi ile karşılaştırınca değişmemiş dosya da değişmiş görünür.</summary>
    internal static bool Ayni(FileInfo f, JsonObject satir) =>
        J.Tam(satir["size"], out var boyut) && J.Tam(satir["mtime"], out var mtime) && f.Length == boyut && MtimeNs(f) == mtime;
    public static bool Bag(string yol) => Bag(Directory.Exists(yol) ? new DirectoryInfo(yol) : new FileInfo(yol));
    public static string Tam(string yol) { var t = Path.GetFullPath(yol); return t.Length > 3 ? Path.TrimEndingDirectorySeparator(t) : t; }
    /// <summary>Bağlantıları çözerek tam yol (Path.resolve).</summary>
    public static string Coz(string yol)
    {
        var tam = Tam(yol);
        try
        {
            var i = Directory.Exists(tam) ? (FileSystemInfo)new DirectoryInfo(tam) : new FileInfo(tam);
            if (i.LinkTarget is not null && i.ResolveLinkTarget(true) is { } h) return Tam(h.FullName);
        }
        catch { }
        return tam;
    }
    public static bool Altinda(string yol, string kok)
    {
        var y = Tam(yol); var k = Tam(kok);
        return string.Equals(y, k, StringComparison.OrdinalIgnoreCase) || y.StartsWith(Path.TrimEndingDirectorySeparator(k) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Büyük dosya taraması (storage.py). Sonuçlar scan.json önbelleğinde.</summary>
public static class Depolama
{
    static readonly object Kilit = new();
    static JsonObject durum = Ilk();
    public static readonly CancellationTokenSource[] Iptal = [new()];
    static CancellationToken T => Iptal[0].Token;
    public static void Durdur() { lock (Kilit) Iptal[0].Cancel(); }

    static JsonObject Ilk()
    {
        var s = Veri.Oku("scan.json") as JsonObject ?? new JsonObject { ["status"] = "idle", ["files"] = new JsonArray(), ["count"] = 0, ["skipped"] = 0, ["current"] = "", ["finished"] = null };
        if (J.S(s["status"]) == "running") s["status"] = "interrupted";
        return s;
    }

    static readonly string Ev = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly string[] Guvenli = ["Downloads", "Videos", "Documents", "Pictures", "Music", "Desktop"];
    static readonly string[] Yasak = [".exe", ".dll", ".sys", ".lnk", ".msi", ".bat", ".cmd", ".ps1"];
    public static bool Kaldirilabilir(string p) =>
        Guvenli.Any(a => Dosya.Altinda(p, Dosya.Coz(Path.Combine(Ev, a)))) && !Yasak.Contains(Path.GetExtension(p).ToLowerInvariant()) && !Dosya.Altinda(p, Veri.Klasor);

    public static JsonObject Anlik() { lock (Kilit) return (JsonObject)durum.DeepClone(); }

    public static JsonObject Baslat(JsonNode? secili)
    {
        if (!Kapi.Acik("storage")) throw new DeckHatasi("Önce Depolama modülünü çalıştır.");
        var mevcut = Olcum.Diskler().OfType<JsonObject>().ToList();
        if (secili is not null)
        {
            var yollar = mevcut.Select(d => J.S(d["path"])).ToHashSet();
            if (secili is not JsonArray l || l.Count == 0 || l.Any(p => !J.Metin(p) || !yollar.Contains(J.S(p)))) throw new DeckHatasi("Geçerli bir disk seç.");
            var s = J.Metinler(l).ToHashSet();
            mevcut = mevcut.Where(d => s.Contains(J.S(d["path"])!)).ToList();
        }
        lock (Kilit)
        {
            if (J.S(durum["status"]) == "running") return Anlik();
            var tutulan = J.Dizi(durum["files"]).OfType<JsonObject>()
                .Where(f => secili is not null && !mevcut.Any(d => J.S(f["path"])!.StartsWith(J.S(d["path"])!, StringComparison.OrdinalIgnoreCase))).Select(f => (JsonNode?)f.DeepClone());
            Iptal[0] = new CancellationTokenSource();
            durum["status"] = "running"; durum["files"] = J.DiziYap(tutulan); durum["count"] = 0; durum["skipped"] = 0; durum["current"] = ""; durum["finished"] = null;
            durum["drives"] = J.DiziYap(mevcut.Select(d => (JsonNode?)d));
        }
        Dur.Is("tarama", Tara);
        return Anlik();
    }

    static void Tara()
    {
        List<JsonObject> hepsi; List<string> suruculer;
        lock (Kilit) { hepsi = J.Dizi(durum["files"]).OfType<JsonObject>().Select(f => (JsonObject)f.DeepClone()).ToList(); suruculer = J.Dizi(durum["drives"]).OfType<JsonObject>().Select(d => J.S(d["path"])!).ToList(); }
        long sayi = 0, atlanan = 0; var hatalar = new List<string>(); var t = T;
        try
        {
            foreach (var disk in suruculer)
            {
                var yigin = new PriorityQueue<JsonObject, (long, string)>();
                var kok = Dosya.Coz(disk);
                var bekleyen = new Stack<string>(); bekleyen.Push(kok);
                while (bekleyen.Count > 0 && !t.IsCancellationRequested)
                {
                    var klasor = bekleyen.Pop();
                    FileSystemInfo[] ogeler;
                    try { ogeler = new DirectoryInfo(klasor).GetFileSystemInfos(); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { atlanan++; if (hatalar.Count < 10) hatalar.Add(klasor); continue; }
                    var altlar = new List<string>();
                    foreach (var o in ogeler.OfType<DirectoryInfo>())
                    {
                        try
                        {
                            if (Dosya.Bag(o) || o.Name is "$Recycle.Bin" or "System Volume Information") atlanan++;
                            else altlar.Add(o.FullName);
                        }
                        catch { atlanan++; }
                    }
                    for (int i = altlar.Count - 1; i >= 0; i--) bekleyen.Push(altlar[i]);
                    lock (Kilit) { durum["count"] = sayi; durum["skipped"] = atlanan; durum["current"] = klasor; }
                    foreach (var f in ogeler.OfType<FileInfo>())
                    {
                        if (t.IsCancellationRequested) break;
                        try
                        {
                            if (Dosya.Bag(f)) continue;
                            var boyut = f.Length; sayi++;
                            if (boyut < 100L * 1024 * 1024) continue;
                            var yol = Dosya.Coz(f.FullName);
                            if (!Dosya.Altinda(yol, kok)) continue;
                            var oge = new JsonObject { ["id"] = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12)), ["name"] = f.Name, ["path"] = yol, ["size"] = boyut, ["mtime"] = Dosya.MtimeNs(f), ["removable"] = Kaldirilabilir(yol) };
                            var anahtar = (boyut, J.S(oge["id"])!);
                            if (yigin.Count < 500) yigin.Enqueue(oge, anahtar);
                            else if (yigin.TryPeek(out _, out var en) && Kiyas(anahtar, en) > 0) yigin.EnqueueDequeue(oge, anahtar);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { atlanan++; }
                    }
                    if (sayi % 500 < 30) Thread.Sleep(2);
                }
                var liste = new List<(JsonObject O, (long, string) K)>();
                while (yigin.TryDequeue(out var o, out var k)) liste.Add((o, k));
                liste.Sort((a, b) => Kiyas(b.K, a.K));
                hepsi.AddRange(liste.Select(x => x.O));
                if (t.IsCancellationRequested) break;
            }
            lock (Kilit)
            {
                durum["status"] = t.IsCancellationRequested ? "cancelled" : "complete"; durum["count"] = sayi; durum["skipped"] = atlanan; durum["current"] = "";
                durum["files"] = J.DiziYap(hepsi.OrderByDescending(f => (long)J.Sayi(f["size"])!).Select(f => (JsonNode?)f));
                durum["finished"] = J.Simdi(); durum["errors"] = J.DiziYap(hatalar);
                Veri.Yaz("scan.json", durum);
            }
        }
        catch (Exception e) { lock (Kilit) { durum["status"] = "error"; durum["error"] = e.Message; } }
    }

    static int Kiyas((long, string) a, (long, string) b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : string.CompareOrdinal(a.Item2, b.Item2);

    public static string DogrulanmisDosya(string? kimlik)
    {
        JsonObject? oge;
        lock (Kilit) oge = J.Dizi(durum["files"]).OfType<JsonObject>().FirstOrDefault(f => J.S(f["id"]) == kimlik)?.DeepClone() as JsonObject;
        if (oge is null) throw new DeckHatasi("Tarama sonucu artık geçerli değil");
        var p = J.S(oge["path"])!;
        if (!J.Dogru(oge["removable"]) || !Kaldirilabilir(p)) throw new DeckHatasi("Sistem ve uygulama dosyaları uygulamanın kaldırma menüsünden yönetilir");
        var f = new FileInfo(p);
        if (Dosya.Bag(f) || !string.Equals(Dosya.Coz(p), p, StringComparison.Ordinal)) throw new DeckHatasi("Dosya yolu değişmiş; yeniden tara");
        if (!f.Exists) throw new FileNotFoundException("Dosya bulunamadı", p);
        if (!Dosya.Ayni(f, oge)) throw new DeckHatasi("Dosya değişmiş; yeniden tara");
        return p;
    }

    public static void SonucuKaldir(string? kimlik)
    {
        lock (Kilit)
        {
            durum["files"] = J.DiziYap(J.Dizi(durum["files"]).Where(f => J.S(f!["id"]) != kimlik).Select(f => f!.DeepClone()));
            Veri.Yaz("scan.json", durum);
        }
    }

    // ---- file_actions.py ----
    static string TaranmisDosya(string? kimlik)
    {
        var oge = J.Dizi(Anlik()["files"]).OfType<JsonObject>().FirstOrDefault(r => J.S(r["id"]) == kimlik) ?? throw new DeckHatasi("Tarama sonucu değişti; listeyi yenile");
        var p = J.S(oge["path"])!;
        if (!File.Exists(p) && !Directory.Exists(p) || Dosya.Coz(p) != p || Dosya.Bag(p)) throw new DeckHatasi("Dosya yolu artık geçerli değil");
        return p;
    }

    public static JsonObject Tanimla(JsonObject satir)
    {
        var p = J.S(satir["path"])!; var kucuk = p.ToLowerInvariant(); JsonObject? baslatici = null;
        foreach (var (metin, desen) in new[] { ("steamapps", "steam"), ("epic games", "epic"), ("xboxgames", "xbox"), ("ubisoft", "ubisoft") })
            if (kucuk.Contains(metin))
            {
                lock (Kutuphane.Mutex) baslatici = Kutuphane.Katalog.Values.FirstOrDefault(a => (J.S(a["name"]) ?? "").ToLowerInvariant().Contains(desen) && J.S(a["category"]) != "Oyun");
                break;
            }
        var uzanti = Path.GetExtension(p);
        var tur = MimeTuru(uzanti) ?? (uzanti.Length > 0 ? uzanti.ToUpperInvariant().TrimStart('.') + " dosyası" : "Dosya");
        var o = (JsonObject)satir.DeepClone();
        o["fileType"] = tur; o["associated"] = Yerel.IliskiliUygulama(uzanti);
        o["launcherId"] = J.K(baslatici?["id"]); o["launcherName"] = J.K(baslatici?["name"]);
        return o;
    }

    static readonly Dictionary<string, string> Mime = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = "video/mp4", [".mkv"] = "video/x-matroska", [".avi"] = "video/x-msvideo", [".mov"] = "video/quicktime", [".webm"] = "video/webm", [".wmv"] = "video/x-ms-wmv",
        [".mp3"] = "audio/mpeg", [".wav"] = "audio/x-wav", [".flac"] = "audio/flac", [".zip"] = "application/zip", [".rar"] = "application/vnd.rar", [".7z"] = "application/x-7z-compressed",
        [".iso"] = "application/x-iso9660-image", [".pdf"] = "application/pdf", [".txt"] = "text/plain", [".csv"] = "text/csv", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp", [".gif"] = "image/gif", [".json"] = "application/json", [".exe"] = "application/x-msdownload", [".msi"] = "application/x-msi", [".dll"] = "application/x-msdownload",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document", [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation", [".tar"] = "application/x-tar", [".gz"] = "application/gzip", [".vhdx"] = null!,
    };
    static string? MimeTuru(string uzanti) => Mime.TryGetValue(uzanti, out var m) ? m : null;

    public static void Goster(string? kimlik) => Surec.Ac(Path.GetDirectoryName(TaranmisDosya(kimlik))!);

    public static void DiskAc(string? yol)
    {
        if (!Olcum.Diskler().OfType<JsonObject>().Any(d => J.S(d["path"]) == yol)) throw new DeckHatasi("Disk artık bağlı değil");
        Surec.Ac(yol!);
    }

    static readonly string[] Belgeler = [".pdf", ".txt", ".csv", ".png", ".jpg", ".jpeg", ".webp", ".mp4", ".mkv", ".mp3", ".wav", ".flac", ".docx", ".xlsx", ".pptx"];
    public static void BelgeAc(string? kimlik)
    {
        var p = TaranmisDosya(kimlik);
        if (!Belgeler.Contains(Path.GetExtension(p).ToLowerInvariant())) throw new DeckHatasi("Bu dosya türü için konumu açıp ilgili uygulamayı kullan");
        if (Yerel.IliskiliUygulama(Path.GetExtension(p)).Length == 0) throw new DeckHatasi("Bu dosya türüne atanmış uygulama yok");
        Surec.Ac(p);
    }
}

/// <summary>Muhafazakâr eski çöp keşfi (junk.py). Kurallar "temizlik" belgesinde.</summary>
public static class Temizlik
{
    static readonly object Kilit = new();
    static readonly Dictionary<string, string> Kokler = new()
    {
        ["temp"] = Environment.GetEnvironmentVariable("TEMP") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local", "Temp"),
        ["crash"] = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local"), "CrashDumps"),
    };
    static JsonArray Varsayilan() =>
    [
        new JsonObject { ["id"] = "temp", ["name"] = "Eski geçici dosyalar (.tmp, .temp)", ["enabled"] = true, ["days"] = 14 },
        new JsonObject { ["id"] = "crash", ["name"] = "Eski uygulama çökme dökümleri (.dmp)", ["enabled"] = true, ["days"] = 30 },
    ];
    static bool calisiyor; static List<JsonObject> dosyalar = [];
    static CancellationTokenSource iptal = new();
    public static void Durdur() { lock (Kilit) iptal.Cancel(); }

    public static JsonArray Kurallar()
    {
        try { return Dogrula(Depo.Ana.Al("temizlik")); }
        catch (Exception e) when (e is DeckHatasi or InvalidOperationException) { return Varsayilan(); }
    }

    public static JsonArray Dogrula(JsonNode? satirlar)
    {
        var temel = Varsayilan();
        if (satirlar is not JsonArray l || l.Count != temel.Count) throw new DeckHatasi("Geçersiz temizlik kuralları");
        var cikti = new JsonArray();
        foreach (var b in temel.OfType<JsonObject>())
        {
            var r = l.OfType<JsonObject>().FirstOrDefault(r => J.S(r["id"]) == J.S(b["id"]));
            if (r is null || !J.Tam(r["days"], out var gun) || gun is < 7 or > 365 || !J.Mantik(r["enabled"])) throw new DeckHatasi("Yaş sınırı 7–365 gün olmalı");
            var o = (JsonObject)b.DeepClone(); o["days"] = gun; o["enabled"] = J.Dogru(r["enabled"]); cikti.Add(o);
        }
        return cikti;
    }

    static bool GuvenliYol(string yol, string kok)
    {
        try
        {
            if (Dosya.Bag(yol)) return false;
            var c = Dosya.Coz(yol);
            if (!Dosya.Altinda(c, Dosya.Coz(kok))) return false;
            if (Dosya.Altinda(c, Dosya.Coz(Veri.Klasor))) return false;
            var ust = Path.GetDirectoryName(Dosya.Tam(kok));
            for (var d = Path.GetDirectoryName(Dosya.Tam(yol)); d is not null; d = Path.GetDirectoryName(d))
            {
                if (string.Equals(d, ust, StringComparison.OrdinalIgnoreCase)) break;
                if (Dosya.Bag(d)) return false;
            }
            return true;
        }
        catch { return false; }
    }

    public static JsonObject Anlik()
    {
        lock (Kilit) return new JsonObject { ["running"] = calisiyor, ["files"] = J.DiziYap(dosyalar.Select(f => (JsonNode?)f.DeepClone())), ["rules"] = Kurallar() };
    }

    public static JsonObject Baslat(JsonNode? satirlar)
    {
        if (!Kapi.Acik("storage")) throw new DeckHatasi("Önce Depolama modülünü çalıştır.");
        var denetli = Dogrula(satirlar);
        CancellationToken t;
        lock (Kilit)
        {
            if (calisiyor) throw new DeckHatasi("Tarama zaten çalışıyor");
            Depo.Ana.Kaydet("temizlik", denetli);
            calisiyor = true; dosyalar = []; iptal = new CancellationTokenSource(); t = iptal.Token;
        }
        Dur.Is("temizlik", () =>
        {
            var bulunan = new List<JsonObject>(); var son = Environment.TickCount64 + 90_000;
            bool Doldu() => bulunan.Count >= 10000 || Environment.TickCount64 > son;
            try
            {
                foreach (var kural in denetli.OfType<JsonObject>())
                {
                    if (t.IsCancellationRequested) break;
                    if (!J.Dogru(kural["enabled"])) continue;
                    var id = J.S(kural["id"])!; var kok = Kokler[id]; var gun = (long)J.Sayi(kural["days"])!;
                    if (!Directory.Exists(kok) || Dosya.Bag(kok)) continue;
                    string[] uzantilar = id == "temp" ? [".tmp", ".temp"] : [".dmp"];
                    var bekleyen = new Stack<string>(); bekleyen.Push(kok);
                    while (bekleyen.Count > 0)
                    {
                        if (t.IsCancellationRequested || Environment.TickCount64 > son) break;
                        var klasor = bekleyen.Pop(); FileSystemInfo[] ogeler;
                        try { ogeler = new DirectoryInfo(klasor).GetFileSystemInfos(); } catch { continue; }
                        foreach (var d in ogeler.OfType<DirectoryInfo>().Reverse()) if (GuvenliYol(d.FullName, kok)) bekleyen.Push(d.FullName);
                        foreach (var f in ogeler.OfType<FileInfo>())
                        {
                            if (t.IsCancellationRequested) break;
                            if (!uzantilar.Contains(f.Extension.ToLowerInvariant()) || !GuvenliYol(f.FullName, kok)) continue;
                            try
                            {
                                f.Refresh(); var simdi = J.Simdi(); var mt = Dosya.Mtime(f);
                                if (mt > simdi - gun * 86400 || f.Length == 0) continue;
                                var mtns = Dosya.MtimeNs(f); var kimlik = f.FullName + "|" + f.Length + "|" + mtns;
                                bulunan.Add(new JsonObject
                                {
                                    ["id"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(kimlik))), ["path"] = f.FullName, ["size"] = f.Length, ["mtime"] = mtns, ["rule"] = id,
                                    ["reason"] = J.S(kural["name"]) + " · " + (long)((simdi - mt) / 86400) + " gündür değişmemiş",
                                });
                            }
                            catch (IOException) { continue; }
                            if (Doldu()) break;
                        }
                        if (Doldu()) break;
                    }
                }
                lock (Kilit) dosyalar = bulunan.OrderByDescending(r => (long)J.Sayi(r["size"])!).ToList();
            }
            finally { lock (Kilit) calisiyor = false; }
        });
        return Anlik();
    }

    public static JsonObject Sil(JsonNode? kimlikler, JsonNode? onay)
    {
        if (!J.Dogru(onay)) throw new DeckHatasi("Silme onayı gerekli");
        if (kimlikler is not JsonArray l || l.Count is 0 or > 1000 || l.Select(x => x?.ToJsonString()).Distinct().Count() != l.Count) throw new DeckHatasi("1–1000 benzersiz dosya seç");
        lock (Kilit)
        {
            var satirlar = dosyalar.ToDictionary(r => J.S(r["id"])!); var yollar = new List<(string, string)>();
            foreach (var n in l)
            {
                var k = J.S(n);
                if (k is null || !satirlar.TryGetValue(k, out var r)) throw new DeckHatasi("Tarama sonucunu yenile");
                var p = J.S(r["path"])!;
                if (!GuvenliYol(p, Kokler[J.S(r["rule"])!])) throw new DeckHatasi("Dosya yolu değişti");
                var f = new FileInfo(p);
                if (!f.Exists) throw new FileNotFoundException("Dosya bulunamadı", p);
                if (!Dosya.Ayni(f, r)) throw new DeckHatasi("Dosya değişti; yeniden tara");
                yollar.Add((k, p));
            }
            int sayi = 0;
            foreach (var (k, p) in yollar) { Yerel.GeriDonusumeTasi(p); dosyalar.RemoveAll(r => J.S(r["id"]) == k); sayi++; }
            return new JsonObject { ["count"] = sayi };
        }
    }
}
