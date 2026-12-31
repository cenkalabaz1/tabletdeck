using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Eski Python TabletDeck veri klasöründen (settings.json, desk-widgets.json …) Depo'ya aktarım ve kayıt kayıt doğrulama.
/// Kaynak dosyalara dokunulmaz; aktarımdan önce bütün klasör %LOCALAPPDATA%\Alachem\Yedek altına zip olarak yedeklenir.</summary>
public sealed class Aktarim
{
    /// <summary>Klasör ya da zip yedeği: belge adı → JSON (yalnız var olan dosyalar).</summary>
    static Dictionary<string, JsonNode?> KaynakOku(string kaynak, TextWriter o)
    {
        var sonuc = new Dictionary<string, JsonNode?>();
        ZipArchive? zip = null;
        try
        {
            if (File.Exists(kaynak) && kaynak.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) zip = ZipFile.OpenRead(kaynak);
            else if (!Directory.Exists(kaynak)) throw new DirectoryNotFoundException("Kaynak bulunamadı: " + kaynak);
            foreach (var (ad, dosya) in Depo.EskiDosya)
            {
                byte[]? ham = null;
                if (zip is not null)
                {
                    if (zip.GetEntry(dosya) is { } e) { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); ham = ms.ToArray(); }
                }
                else if (File.Exists(Path.Combine(kaynak, dosya))) ham = File.ReadAllBytes(Path.Combine(kaynak, dosya));
                if (ham is null) continue;
                try { sonuc[ad] = JsonNode.Parse(Encoding.UTF8.GetString(ham).TrimStart('﻿')); }
                catch (JsonException e) { o.WriteLine($"UYARI: {dosya} okunamadı ({e.Message}); Python sürümü de bu dosyayı varsayılanla açardı."); }
            }
        }
        finally { zip?.Dispose(); }
        return sonuc;
    }

    public static string Yedekle(string klasor, TextWriter o)
    {
        var hedefKlasor = Environment.GetEnvironmentVariable("TABLETDECK_YEDEK_KLASORU") is { Length: > 0 } y ? y : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "alachem yedek", "Veritabani-yedekleri");   // bütün ALACHEM yedekleri tek yerde
        Directory.CreateDirectory(hedefKlasor);
        var hedef = Path.Combine(hedefKlasor, $"TabletDeck-Veriler-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        int sayi = 0, atlanan = 0;
        using (var zip = new ZipArchive(new FileStream(hedef, FileMode.CreateNew), ZipArchiveMode.Create))
            foreach (var f in Directory.EnumerateFiles(klasor, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true }))
                try
                {
                    using var girdi = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var cikti = zip.CreateEntry(Path.GetRelativePath(klasor, f).Replace('\\', '/'), CompressionLevel.Optimal).Open();
                    girdi.CopyTo(cikti); sayi++;
                }
                catch (IOException) { atlanan++; }
        o.WriteLine($"yedek: {hedef} ({sayi} dosya{(atlanan > 0 ? $", {atlanan} kilitli dosya atlandı" : "")})");
        return hedef;
    }

    public string? Aktar(string kaynak, TextWriter o, bool yedekle = true)
    {
        string? yedek = yedekle && Directory.Exists(kaynak) ? Yedekle(kaynak, o) : null;
        foreach (var (ad, veri) in KaynakOku(kaynak, o))
        {
            if (veri is not (JsonObject or JsonArray)) { o.WriteLine($"{Depo.EskiDosya[ad]}: nesne/dizi değil; atlandı."); continue; }
            if (Depo.Ana.Var(ad)) { o.WriteLine(Esit(Depo.Ana.Al(ad), veri) ? $"{ad}: zaten aktarılmış; atlandı." : $"{ad}: farklı bir sürüm var (uygulama kullanılmış); üzerine yazılmadı."); continue; }
            Depo.Ana.Kaydet(ad, veri); o.WriteLine($"{ad} ← {Depo.EskiDosya[ad]} aktarıldı.");
        }
        return yedek;
    }

    /// <summary>Kaynak ile hedefi belge belge, alan alan karşılaştırır (anahtar sırası yok sayılır). Fark yoksa true.</summary>
    public bool Dogrula(string kaynak, TextWriter o)
    {
        bool tamam = true;
        var belgeler = KaynakOku(kaynak, o); var db = Depo.Adlar.Where(Depo.Ana.Var).ToDictionary(x => x, Depo.Ana.Al);
        foreach (var (ad, veri) in belgeler)
        {
            if (!db.TryGetValue(ad, out var hedef)) { tamam = false; o.WriteLine($"FARK: {ad} ({Depo.EskiDosya[ad]}) aktarılmamış."); continue; }
            var farklar = new List<string>(); Karsilastir(veri, hedef, "$", farklar);
            if (farklar.Count == 0) o.WriteLine($"{ad}: aynı ({Say(veri)} alan).");
            else { tamam = false; foreach (var f in farklar.Take(20)) o.WriteLine($"FARK: {ad} {f}"); }
        }
        foreach (var ad in db.Keys.Where(k => !belgeler.ContainsKey(k))) o.WriteLine($"bilgi: {ad} yalnız burada (kaynakta {Depo.EskiDosya[ad]} yok).");
        o.WriteLine(tamam ? "Doğrulama: fark yok." : "Doğrulama: FARK VAR.");
        return tamam;
    }

    static int Say(JsonNode? n) => n switch { JsonObject ob => ob.Sum(kv => 1 + Say(kv.Value)), JsonArray a => a.Sum(Say), _ => 0 };

    public static bool Esit(JsonNode? a, JsonNode? b) { var f = new List<string>(); Karsilastir(a, b, "$", f); return f.Count == 0; }

    static void Karsilastir(JsonNode? a, JsonNode? b, string yol, List<string> farklar)
    {
        switch (a)
        {
            case JsonObject oa when b is JsonObject ob:
                foreach (var (k, v) in oa)
                    if (!ob.ContainsKey(k)) farklar.Add($"{yol}.{k}: hedefte yok");
                    else Karsilastir(v, ob[k], yol + "." + k, farklar);
                foreach (var (k, _) in ob) if (!oa.ContainsKey(k)) farklar.Add($"{yol}.{k}: kaynakta yok");
                return;
            case JsonArray aa when b is JsonArray ab:
                if (aa.Count != ab.Count) { farklar.Add($"{yol}: {aa.Count} ↔ {ab.Count} öğe"); return; }
                for (int i = 0; i < aa.Count; i++) Karsilastir(aa[i], ab[i], $"{yol}[{i}]", farklar);
                return;
            case JsonValue va when b is JsonValue vb:
                var ta = va.GetValueKind(); var tb = vb.GetValueKind();
                if (ta == JsonValueKind.Number && tb == JsonValueKind.Number)
                {
                    if (decimal.Parse(va.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture) != decimal.Parse(vb.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture))
                        farklar.Add($"{yol}: {va.ToJsonString()} ↔ {vb.ToJsonString()}");
                    return;
                }
                if (ta != tb || va.ToJsonString() != vb.ToJsonString()) farklar.Add($"{yol}: {J.Kisalt(va.ToJsonString(), 80)} ↔ {J.Kisalt(vb.ToJsonString(), 80)}");
                return;
            case null when b is null: return;
            default: farklar.Add($"{yol}: tür farklı"); return;
        }
    }
}
