using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alachem.TabletDeck;

/// <summary>Sınırlı, elle başlatılan yerel oyun kaydı yedekleri; asıl dosyalara asla yazılmaz (save_vault.py).
/// Klasör ve yedek listesi "kasa" belgesinde, arşivler veri klasöründeki SaveVault\*.zip.</summary>
public static partial class Kasa
{
    static readonly object Kilit = new();
    static CancellationTokenSource iptal = new();
    static readonly JsonObject Is = new() { ["status"] = "idle" };
    public const long AzamiBayt = 512L * 1024 * 1024, AzamiToplam = 2L * 1024 * 1024 * 1024; public const int AzamiDosya = 5000;

    [GeneratedRegex("^[0-9a-f]{32}\\.part$")] private static partial Regex ParcaRe();
    [GeneratedRegex("^[0-9a-f]{32}$")] private static partial Regex KimlikRe();
    [GeneratedRegex("^[A-Za-z]:$")] private static partial Regex SurucuRe();

    public static void Hazirla()
    {
        var kasa = Veri.Yol("SaveVault");
        if (!Directory.Exists(kasa) || Veri.Bagli(kasa)) return;
        foreach (var f in Directory.GetFiles(kasa, "*.part"))
            try { if (ParcaRe().IsMatch(Path.GetFileName(f)) && !Veri.Bagli(f) && J.Simdi() - Dosya.Mtime(new FileInfo(f)) > 3600) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    static string Kok()
    {
        var p = Veri.Yol("SaveVault");
        if (Veri.Bagli(p)) throw new DeckHatasi("Yedek kasası bir bağlantı olamaz");
        Directory.CreateDirectory(p); return p;
    }

    static JsonObject Yukle()
    {
        var d = Depo.Ana.Nesne("kasa");
        return new JsonObject { ["folders"] = J.K(d["folders"]) ?? new JsonArray(), ["backups"] = J.K(d["backups"]) ?? new JsonArray() };
    }

    public static JsonObject Anlik()
    {
        lock (Kilit) { var o = Yukle(); o["job"] = Is.DeepClone(); o["maxBytes"] = AzamiBayt; o["maxTotal"] = AzamiToplam; return o; }
    }

    public static bool Mesgul() { lock (Kilit) return J.S(Is["status"]) is "queued" or "waiting-game" or "running" or "verifying"; }
    public static void IptalEt() => iptal.Cancel();

    static void IsGuncelle(JsonObject d) { lock (Kilit) foreach (var (k, v) in d) Is[k] = v?.DeepClone(); }

    public static string KaynakKlasor(JsonNode? deger)
    {
        var s = J.S(deger);
        if (s is null || s.Length > 1024 || s.StartsWith(@"\\") || s.StartsWith("//")) throw new DeckHatasi("Yerel bir kayıt klasörü seç");
        var yol = s.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(yol) || !SurucuRe().IsMatch(Path.GetPathRoot(yol)!.TrimEnd('\\', '/'))) throw new DeckHatasi("C:\\ gibi yerel bir klasör yolu gerekli");
        var tam = Dosya.Tam(yol.Replace('/', '\\'));
        if (Veri.Bagli(tam) || Dosya.Coz(tam) != tam || !Directory.Exists(tam)) throw new DeckHatasi("Var olan, bağlantı olmayan bir klasör seç");
        var windir = Environment.GetEnvironmentVariable("WINDIR") ?? @"C:\Windows";
        string[] ayrilmis = [Path.GetPathRoot(tam)!, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), windir, Veri.Klasor,
            Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", Environment.GetEnvironmentVariable("APPDATA") ?? ""];
        if (ayrilmis.Where(a => a.Length > 0).Any(a => string.Equals(Dosya.Tam(a), tam, StringComparison.OrdinalIgnoreCase)) || Dosya.Altinda(tam, windir) || Dosya.Altinda(tam, Veri.Klasor) || Dosya.Altinda(Kok(), tam))
            throw new DeckHatasi("Bir ana dizin yerine oyunun kayıt alt klasörünü seç");
        return tam;
    }

    static JsonArray Oneriler()
    {
        var ev = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); var cikti = new JsonArray();
        foreach (var temel in new[] { Path.Combine(ev, "Saved Games"), Path.Combine(ev, "Documents", "My Games") })
        {
            if (!Directory.Exists(temel) || Veri.Bagli(temel)) continue;
            foreach (var p in Directory.GetFileSystemEntries(temel).OrderBy(x => x, StringComparer.Ordinal).Take(80))
                if (Directory.Exists(p) && !Veri.Bagli(p)) cikti.Add(new JsonObject { ["name"] = Path.GetFileName(p), ["path"] = p });
        }
        return J.DiziYap(cikti.Take(80).Select(x => x!.DeepClone()));
    }

    static (string Dosya, JsonObject Oge) Arsiv(JsonNode? kimlik)
    {
        var id = J.S(kimlik);
        if (id is null || !KimlikRe().IsMatch(id)) throw new DeckHatasi("Geçersiz yedek");
        var oge = J.Dizi(Yukle()["backups"]).OfType<JsonObject>().FirstOrDefault(b => J.S(b["id"]) == id) ?? throw new DeckHatasi("Yedek bulunamadı");
        var kok = Kok(); var f = Path.Combine(kok, id + ".zip");
        if (!File.Exists(f) || Veri.Bagli(f) || !string.Equals(Path.GetDirectoryName(Dosya.Coz(f)), Dosya.Coz(kok), StringComparison.OrdinalIgnoreCase)) throw new DeckHatasi("Yedek dosyası bulunamadı veya değişti");
        return (f, oge);
    }

    sealed class IptalHatasi() : Exception("Yedekleme iptal edildi");

    static void Hazir(double baslangic, CancellationToken t)
    {
        while (true)
        {
            if (t.IsCancellationRequested || Dur.Istendi || !Kapi.Acik("vault")) throw new IptalHatasi();
            var oyun = Durum.Oyun();
            if (J.Dogru(oyun["checked"]) && (J.Sayi(oyun["updated"]) ?? 0) >= baslangic && !J.Dogru(oyun["active"])) { IsGuncelle(new() { ["status"] = "running" }); return; }
            IsGuncelle(new() { ["status"] = "waiting-game" });
            t.WaitHandle.WaitOne(500);
        }
    }

    static void YedekOlustur(JsonObject klasor, double baslangic, CancellationToken t)
    {
        string? gecici = null;
        try
        {
            Hazir(baslangic, t);
            var kaynak = KaynakKlasor(klasor["path"]); var dosyalar = new List<(string Yol, long Boyut, long Mtime)>(); long toplam = 0; int klasorler = 0;
            var bekleyen = new Stack<string>(); bekleyen.Push(kaynak);
            while (bekleyen.Count > 0)
            {
                var d = bekleyen.Pop(); klasorler++;
                if (klasorler > 1500) throw new DeckHatasi("Kayıt klasöründe çok fazla alt klasör var");
                var bilgi = new DirectoryInfo(d);
                foreach (var a in bilgi.GetDirectories().Reverse()) if (!Veri.Bagli(a.FullName)) bekleyen.Push(a.FullName);
                foreach (var f in bilgi.GetFiles())
                {
                    if (Veri.Bagli(f.FullName) || f.Extension.ToLowerInvariant() is ".exe" or ".dll" or ".sys") continue;
                    toplam += f.Length; dosyalar.Add((f.FullName, f.Length, Dosya.MtimeNs(f)));
                    if (dosyalar.Count > AzamiDosya || toplam > AzamiBayt) throw new DeckHatasi("Bir yedek en fazla 5000 dosya / 512 MB içerebilir");
                }
                Hazir(baslangic, t);
            }
            if (dosyalar.Count == 0) throw new DeckHatasi("Yedeklenecek kayıt dosyası bulunamadı");
            var kasa = Kok(); var kullanilan = Directory.GetFiles(kasa, "*.zip").Where(p => !Veri.Bagli(p)).Sum(p => new FileInfo(p).Length);
            if (J.Dizi(Yukle()["backups"]).Count >= 100) throw new DeckHatasi("Kasa en fazla 100 yedek tutabilir; eski bir yedeği kaldır");
            if (kullanilan + toplam > AzamiToplam || new DriveInfo(kasa).AvailableFreeSpace < Math.Max(toplam * 2, 64L * 1024 * 1024)) throw new DeckHatasi("Yedek kasasında veya diskte yeterli boş alan yok");
            var id = Guid.NewGuid().ToString("N"); gecici = Path.Combine(kasa, id + ".part"); var bildirim = new JsonArray();
            IsGuncelle(new() { ["totalFiles"] = dosyalar.Count, ["totalBytes"] = toplam, ["files"] = 0, ["bytes"] = 0 });
            using (var zip = new ZipArchive(new FileStream(gecici, FileMode.CreateNew), ZipArchiveMode.Create))
            {
                var tampon = new byte[256 * 1024];
                foreach (var (p, boyut, mtime) in dosyalar)
                {
                    Hazir(baslangic, t);
                    if (Dosya.Coz(p) != p || Veri.Bagli(p)) throw new DeckHatasi("Kayıt dosyası yedekleme sırasında değişti");
                    var goreli = Path.GetRelativePath(kaynak, p).Replace('\\', '/'); using var ozet = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long okunan = 0;
                    using (var girdi = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var cikti = zip.CreateEntry("files/" + goreli, CompressionLevel.Fastest).Open())
                    {
                        int n;
                        while (true)
                        {
                            Hazir(baslangic, t);
                            if ((n = girdi.Read(tampon)) == 0) break;
                            okunan += n;
                            if (okunan > boyut || okunan > AzamiBayt) throw new DeckHatasi("Kayıt dosyası yedekleme sırasında değişti");
                            ozet.AppendData(tampon, 0, n); cikti.Write(tampon, 0, n);
                            lock (Kilit) Is["bytes"] = (long)J.Sayi(Is["bytes"])! + n;
                        }
                    }
                    var simdi = new FileInfo(p);
                    if (Dosya.MtimeNs(simdi) != mtime || simdi.Length != boyut) throw new DeckHatasi("Kayıt yazılıyor; oyundan çıktıktan sonra yeniden dene");
                    bildirim.Add(new JsonObject { ["path"] = goreli, ["size"] = okunan, ["sha256"] = Convert.ToHexStringLower(ozet.GetHashAndReset()) });
                    lock (Kilit) Is["files"] = (long)J.Sayi(Is["files"])! + 1;
                }
                using var m = new StreamWriter(zip.CreateEntry("alachem-manifest.json", CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
                m.Write(new JsonObject { ["format"] = "Alachem-save-v1", ["files"] = bildirim }.ToJsonString(J.Yaz));
            }
            var son = Path.Combine(kasa, id + ".zip");
            if (kullanilan + new FileInfo(gecici).Length > AzamiToplam) throw new DeckHatasi("Yedek kasasının 2 GB sınırına ulaşıldı");
            File.Move(gecici, son, true); gecici = son;   // listeye yazılamazsa arşiv de silinir: görünmeyen dosya kasayı doldurmasın
            lock (Kilit)
            {
                var veri = Yukle();
                veri["backups"]!.AsArray().Insert(0, new JsonObject { ["id"] = id, ["folderId"] = J.K(klasor["id"]), ["name"] = J.K(klasor["name"]), ["created"] = J.Simdi(), ["files"] = dosyalar.Count, ["bytes"] = toplam, ["archiveBytes"] = new FileInfo(son).Length });
                Depo.Ana.Kaydet("kasa", veri); gecici = null;
                Is["status"] = "complete"; Is["message"] = "Yedek oluşturuldu. Asıl kayıt dosyaları korunuyor.";
            }
        }
        catch (Exception e) { IsGuncelle(new() { ["status"] = e is IptalHatasi ? "cancelled" : "error", ["message"] = J.Kisalt(e.Message, 200) }); }
        finally { if (gecici is not null) try { File.Delete(gecici); } catch { } }
    }

    public static JsonObject Eylem(JsonNode? govde)
    {
        if (govde is not JsonObject body) throw new DeckHatasi("Geçersiz yedek isteği");
        var op = J.S(body["action"]);
        if (op == "verify")
        {
            lock (Kilit)
            {
                if (Mesgul()) throw new DeckHatasi("Önce mevcut yedek işinin bitmesini bekle");
                iptal = new CancellationTokenSource(); Is["status"] = "verifying"; Is["message"] = "Yedek doğrulanıyor";
            }
            try
            {
                var sonuc = Dogrula(body["id"], iptal.Token);
                IsGuncelle(new() { ["status"] = "complete", ["message"] = "Yedek bütünlüğü doğrulandı." });
                return sonuc;
            }
            catch (Exception e)
            {
                IsGuncelle(new() { ["status"] = "error", ["message"] = J.Kisalt(e.Message, 200) });
                throw new DeckHatasi("Yedek doğrulanamadı: " + J.Kisalt(e.Message, 160));
            }
        }
        lock (Kilit)
        {
            var veri = Yukle(); var klasorler = veri["folders"]!.AsArray();
            JsonObject? Klasor() => klasorler.OfType<JsonObject>().FirstOrDefault(v => J.Esit(v["id"], body["id"]));
            switch (op)
            {
                case "suggest": return new JsonObject { ["folders"] = Oneriler() };
                case "folder-add":
                {
                    var yol = KaynakKlasor(body["path"]); var adN = body["name"];
                    var ad = Dolu(adN) ? J.S(adN) : Path.GetFileName(yol);
                    if (ad is null || ad.Trim().Length == 0 || ad.Length > 60) throw new DeckHatasi("Kayıt klasörüne bir ad ver");
                    if (klasorler.Count >= 20) throw new DeckHatasi("En fazla 20 kayıt klasörü eklenebilir");
                    if (!klasorler.OfType<JsonObject>().Any(v => string.Equals(J.S(v["path"]), yol, StringComparison.OrdinalIgnoreCase)))
                        klasorler.Add(new JsonObject { ["id"] = Guid.NewGuid().ToString("N"), ["name"] = ad.Trim(), ["path"] = yol });
                    break;
                }
                case "folder-remove":
                    veri["folders"] = J.DiziYap(klasorler.Where(v => !J.Esit(v!["id"], body["id"])).Select(v => v!.DeepClone()));
                    break;
                case "folder-open":
                {
                    var k = Klasor() ?? throw new DeckHatasi("Kayıt klasörü bulunamadı");
                    Surec.Ac(KaynakKlasor(k["path"])); return new JsonObject { ["opened"] = true };
                }
                case "backup":
                {
                    if (Mesgul()) throw new DeckHatasi("Önce mevcut yedek işinin bitmesini bekle");
                    var k = Klasor() ?? throw new DeckHatasi("Kayıt klasörü bulunamadı");
                    KaynakKlasor(k["path"]); iptal = new CancellationTokenSource(); var t = iptal.Token; var baslangic = J.Simdi();
                    Is.Clear(); Is["status"] = "queued"; Is["name"] = J.K(k["name"]); Is["files"] = 0; Is["bytes"] = 0;
                    var kopya = (JsonObject)k.DeepClone();
                    new Thread(() => YedekOlustur(kopya, baslangic, t)) { IsBackground = true, Name = "Alachem-save-backup" }.Start();
                    return Anlik();
                }
                case "cancel": IptalEt(); return Anlik();
                case "archive-open" or "backup-remove":
                {
                    // Arşivi elle silinmiş yedek de listeden kaldırılabilir; yoksa 100 yedek sınırında kalıcı yer tutar
                    var id = J.S(body["id"]);
                    if (op == "backup-remove" && J.Dogru(body["confirm"]) && id is not null && KimlikRe().IsMatch(id) && !File.Exists(Path.Combine(Kok(), id + ".zip")))
                    {
                        veri["backups"] = J.DiziYap(J.Dizi(veri["backups"]).Where(v => J.S(v!["id"]) != id).Select(v => v!.DeepClone()));
                        break;
                    }
                    var (f, oge) = Arsiv(body["id"]);
                    if (op == "archive-open") { Surec.Ac(f); return new JsonObject { ["opened"] = true }; }
                    if (!J.Dogru(body["confirm"])) throw new DeckHatasi("Yedek silme onayı gerekli");
                    Yerel.GeriDonusumeTasi(f);
                    veri["backups"] = J.DiziYap(J.Dizi(veri["backups"]).Where(v => J.S(v!["id"]) != J.S(oge["id"])).Select(v => v!.DeepClone()));
                    break;
                }
                default: throw new DeckHatasi("Geçersiz yedek işlemi");
            }
            Depo.Ana.Kaydet("kasa", veri);
            return Anlik();
        }
    }
    static bool Dolu(JsonNode? n) => n is not null && !(J.Metin(n) && J.S(n)!.Length == 0) && !J.Yanlis(n) && !(J.SayiMi(n) && J.Sayi(n) == 0);

    public static JsonObject Dogrula(JsonNode? kimlik, CancellationToken t)
    {
        string f; lock (Kilit) (f, _) = Arsiv(kimlik);
        if (Durum.OyunAcik) throw new DeckHatasi("Yedek doğrulamasını oyun kapalıyken çalıştır");
        using var z = ZipFile.OpenRead(f);
        var m0 = z.GetEntry("alachem-manifest.json") ?? throw new DeckHatasi("\"There is no item named 'alachem-manifest.json' in the archive\"");
        if (m0.Length > 8L * 1024 * 1024) throw new DeckHatasi("Yedek bildirimi çok büyük");
        JsonNode? m; using (var s = m0.Open()) m = JsonNode.Parse(s);
        if (m is not JsonObject mo || J.S(mo["format"]) != "Alachem-save-v1" || mo["files"] is not JsonArray girdiler || girdiler.Count > AzamiDosya) throw new DeckHatasi("Yedek biçimi geçersiz");
        var uyeler = z.Entries.Select(e => e.FullName).ToList();
        var beklenen = new List<string> { "alachem-manifest.json" }; beklenen.AddRange(girdiler.Select(e => "files/" + J.S(e?["path"])));
        if (uyeler.Count != uyeler.Distinct().Count() || beklenen.Count != beklenen.Distinct().Count() || !uyeler.ToHashSet().SetEquals(beklenen)) throw new DeckHatasi("Yedekte beklenmeyen dosya var");
        long toplam = 0; var tampon = new byte[256 * 1024];
        foreach (var e in girdiler.OfType<JsonObject>())
        {
            var ad = J.S(e["path"]);
            if (ad is null || ad.Length > 1024 || ad.Contains(':') || ad.Contains('\\') || ad.StartsWith('/') || ad.Split('/').Contains("..")) throw new DeckHatasi("Yedek içeriği geçersiz");
            var giris = z.GetEntry("files/" + ad)!;
            if (giris.Length > AzamiBayt) throw new DeckHatasi("Yedek içeriği geçersiz");
            using var ozet = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long boyut = 0;
            using (var s = giris.Open())
            {
                int n;
                while ((n = s.Read(tampon)) > 0)
                {
                    boyut += n; toplam += n;
                    if (boyut > AzamiBayt || toplam > AzamiBayt) throw new DeckHatasi("Yedek boyutu geçersiz");
                    if (t.IsCancellationRequested || Dur.Istendi || !Kapi.Acik("vault") || Durum.OyunAcik) throw new DeckHatasi("Doğrulama durduruldu");
                    ozet.AppendData(tampon, 0, n);
                }
            }
            if (Convert.ToHexStringLower(ozet.GetHashAndReset()) != J.S(e["sha256"]) || !J.Tam(e["size"], out var bb) || bb != boyut) throw new DeckHatasi("Yedek bütünlük kontrolü başarısız");
        }
        return new JsonObject { ["verified"] = true, ["files"] = girdiler.Count };
    }
}
