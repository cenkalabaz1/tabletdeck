using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Kullanıcıya gösterilecek doğrulama hatası (Python sürümündeki ValueError) → 400.</summary>
public sealed class DeckHatasi(string mesaj) : Exception(mesaj);

/// <summary>JSON yardımcıları: Python'daki tür denetimleri (type(x) is int / bool) birebir.</summary>
public static class J
{
    public static readonly JsonSerializerOptions Yaz = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static readonly JsonSerializerOptions Girintili = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static JsonValueKind Tur(JsonNode? n) => n is null ? JsonValueKind.Null : n.GetValueKind();
    public static bool Mantik(JsonNode? n) => Tur(n) is JsonValueKind.True or JsonValueKind.False;
    public static bool Dogru(JsonNode? n) => Tur(n) == JsonValueKind.True;
    public static bool Yanlis(JsonNode? n) => Tur(n) == JsonValueKind.False;
    public static bool Metin(JsonNode? n) => Tur(n) == JsonValueKind.String;
    public static string? S(JsonNode? n) => Metin(n) ? n!.GetValue<string>() : null;

    /// <summary>Tam sayı mı (Python int; 5.0 değil, bool değil).</summary>
    public static bool Tam(JsonNode? n, out long v)
    {
        v = 0;
        if (n is not JsonValue jv || jv.GetValueKind() != JsonValueKind.Number) return false;
        if (jv.TryGetValue<JsonElement>(out var e)) return e.GetRawText().IndexOfAny(['.', 'e', 'E']) < 0 && e.TryGetInt64(out v);
        if (jv.TryGetValue<int>(out var i)) { v = i; return true; }
        if (jv.TryGetValue<long>(out var l)) { v = l; return true; }
        if (jv.TryGetValue<short>(out var s)) { v = s; return true; }
        if (jv.TryGetValue<byte>(out var b)) { v = b; return true; }
        if (jv.TryGetValue<uint>(out var u)) { v = u; return true; }
        return false;
    }
    public static bool Tam(JsonNode? n) => Tam(n, out _);

    /// <summary>Sayı mı (int ya da float; bool değil) ve sonlu mu.</summary>
    public static bool Sayi(JsonNode? n, out double v)
    {
        v = 0;
        if (n is not JsonValue jv || jv.GetValueKind() != JsonValueKind.Number) return false;
        if (jv.TryGetValue<JsonElement>(out var e)) { if (!e.TryGetDouble(out v)) return false; }
        else v = Convert.ToDouble(jv.GetValue<object>(), CultureInfo.InvariantCulture);
        return double.IsFinite(v);
    }
    public static double? Sayi(JsonNode? n) => Sayi(n, out var v) ? v : null;
    public static bool SayiMi(JsonNode? n) => Sayi(n, out _);

    public static JsonNode? D(double? v) => v is double d && double.IsFinite(d) ? JsonValue.Create(d) : null;
    public static JsonNode? K(JsonNode? n) => n?.DeepClone();
    public static JsonObject Nesne(JsonNode? n) => n as JsonObject ?? [];
    public static JsonArray Dizi(JsonNode? n) => n as JsonArray ?? [];
    public static IEnumerable<string> Metinler(JsonNode? n) => Dizi(n).Select(S).Where(x => x is not null)!;
    public static JsonArray DiziYap(IEnumerable<string> x) => new(x.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
    public static JsonArray DiziYap(IEnumerable<JsonNode?> x) => new(x.ToArray());

    /// <summary>Python dict birleştirmesi {**a, **b}.</summary>
    public static JsonObject Birlestir(JsonObject a, JsonObject b)
    {
        var o = (JsonObject)a.DeepClone();
        foreach (var (k, v) in b) o[k] = v?.DeepClone();
        return o;
    }
    public static bool Esit(JsonNode? a, JsonNode? b) => JsonNode.DeepEquals(a, b);
    public static double Simdi() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
    public static string Sha(string s, int n) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..n];
    public static string Sha(byte[] s, int n) => Convert.ToHexStringLower(SHA256.HashData(s))[..n];
    public static string Kisalt(string? s, int n) => s is null ? "" : s.Length > n ? s[..n] : s;
}

/// <summary>Veri klasörü: %LOCALAPPDATA%\Alachem\Deck\Veriler (TABLETDECK_DATA ile değişir). Eski sürümle aynı klasör.
/// Hesapsız kullanım ve ilk giren hesap bu klasörü (Kok) kullanır. Başka bir hesap girerse verisi Kok\hesaplar\&lt;özet&gt; içindedir: kimse öncekinin verisini görmez, hiçbir veri silinmez.</summary>
public static class Veri
{
    /// <summary>Bilgisayarın ortak dosyaları: anahtar, sunucu oturumu, bağlı cihazlar, güncelleme.</summary>
    public static string Kok { get; private set; } = Hesapla();
    public static string Klasor { get; private set; } = Kok;
    const string HesapDosyasi = "hesap.json";
    public static string Uygulama => AppContext.BaseDirectory;

    static string Hesapla()
    {
        var e = Environment.GetEnvironmentVariable("TABLETDECK_DATA");
        var yol = Path.GetFullPath(!string.IsNullOrWhiteSpace(e) ? e
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Alachem", "Deck", "Veriler"));
        return yol;
    }

    /// <summary>Klasörü hazırlar; bağlantı (junction/symlink) olamaz.</summary>
    public static void Hazirla()
    {
        Kok = Hesapla(); var h = OkuNesne(KokYol(HesapDosyasi)); Klasor = HesapKlasoru(J.S(h["acik"]), J.S(h["ilk"]));
        foreach (var k in new[] { Kok, Klasor }.Distinct())
        {
            var d = new DirectoryInfo(k);
            if (d.Exists && d.LinkTarget is not null) throw new IOException("Profil klasörü bir bağlantı olamaz");
            Directory.CreateDirectory(k);
            File.WriteAllText(Path.Combine(k, ".alachem-profile"), "AlachemDeck.Profile.1");
        }
    }

    static string HesapKlasoru(string? hesap, string? ilk) => hesap is { Length: 16 } && hesap != ilk && hesap.All(char.IsAsciiHexDigitLower) ? Path.Combine(Kok, "hesaplar", hesap) : Kok;
    /// <summary>Hesabın verisi şu an açık olan klasörde mi?</summary>
    public static bool HesapAcik(string hesap) { var h = OkuNesne(KokYol(HesapDosyasi)); return J.S(h["ilk"]) is { } ilk && HesapKlasoru(hesap, ilk) == Klasor; }
    /// <summary>Giriş yapan hesabı klasörüne bağlar; ilk hesap var olan veriyi alır. Döner: klasör değişti, program yeniden açılmalı.</summary>
    public static bool HesabaBagla(string hesap)
    {
        var h = OkuNesne(KokYol(HesapDosyasi)); var ilk = J.S(h["ilk"]) ?? hesap;
        if (J.S(h["ilk"]) != ilk || J.S(h["acik"]) != hesap) { h["ilk"] = ilk; h["acik"] = hesap; Yaz(KokYol(HesapDosyasi), h, kalici: true); }
        return HesapKlasoru(hesap, ilk) != Klasor;
    }

    public static string Yol(string ad) => Path.Combine(Klasor, ad);
    public static string KokYol(string ad) => Path.Combine(Kok, ad);
    public static bool Bagli(string yol) { try { var i = new FileInfo(yol); return i.Exists ? i.LinkTarget is not null : new DirectoryInfo(yol) is { Exists: true, LinkTarget: not null }; } catch { return false; } }

    public static JsonNode? Oku(string ad)
    {
        // Okurken açık duran dosyanın üstüne yazılamaz: okuma ve yazma aynı kilitte
        try { string metin; lock (Kilit) metin = File.ReadAllText(Yol(ad), Encoding.UTF8); return JsonNode.Parse(metin); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
    public static JsonObject OkuNesne(string ad) => Oku(ad) as JsonObject ?? [];

    static readonly object Kilit = new();
    /// <param name="kalici">Yeri doldurulamayan ayar: ad değişmeden önce diske işlenir, elektrik kesilirse boş dosya kalmaz. Sık yazılan canlı veride kullanılmaz (yavaş).</param>
    public static void Yaz(string ad, JsonNode? deger, bool girinti = false, bool kalici = false)
    {
        lock (Kilit)
        {
            var hedef = Yol(ad); var gecici = hedef + ".tmp";
            using (var f = File.Create(gecici)) { f.Write(Encoding.UTF8.GetBytes(deger?.ToJsonString(girinti ? J.Girintili : J.Yaz) ?? "null")); f.Flush(kalici); }
            // Yardımcı süreç ya da virüs tarayıcı hedefi o an okuyor olabilir: kısa süre yeniden denenir
            for (var i = 0; ; i++)
                try { File.Move(gecici, hedef, true); return; }
                catch (Exception e) when (i < 100 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(20); }
        }
    }

    /// <summary>Tek kopyası burada duran veri: yenisi diske işlenip yerine geçerken öncekisi .onceki olarak kalır.</summary>
    public static void YazSaglam(string ad, JsonObject deger)
    {
        lock (Kilit)
        {
            var hedef = Yol(ad); var gecici = hedef + ".tmp";
            using (var f = File.Create(gecici)) { f.Write(Encoding.UTF8.GetBytes(deger.ToJsonString(J.Yaz))); f.Flush(true); }
            for (var i = 0; ; i++)
                try { if (File.Exists(hedef)) File.Replace(gecici, hedef, hedef + ".onceki", true); else File.Move(gecici, hedef); return; }
                catch (Exception e) when (i < 100 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(20); }
        }
    }
    /// <summary>Asıl dosya bozuksa son sağlam kopya; bozuk olan .bozuk adıyla saklanır. İkisi de yoksa null.</summary>
    public static JsonObject? OkuSaglam(string ad)
    {
        lock (Kilit)
        {
            JsonObject? Coz(string yol)
            {
                for (var i = 0; ; i++)
                    try { return File.Exists(yol) ? JsonNode.Parse(File.ReadAllText(yol, Encoding.UTF8)) as JsonObject : null; }
                    catch (JsonException) { return null; }
                    catch (Exception e) when (i < 100 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(20); }
            }
            if (Coz(Yol(ad)) is { } o) return o;
            if (File.Exists(Yol(ad))) File.Move(Yol(ad), Yol(ad) + ".bozuk", true);
            return Coz(Yol(ad) + ".onceki");
        }
    }
}

/// <summary>Bu uygulamanın başlattığı salt okunur sorgu süreçleri (powershell, nvidia-smi, winget, powercfg). Kapanışta sonlandırılır.</summary>
public static class Surec
{
    static readonly object Kilit = new();
    static readonly HashSet<Process> Cocuklar = [];
    static bool Kapaniyor;

    public sealed record Sonuc(int Kod, byte[] Cikti, byte[] Hata)
    {
        public string Metin => Encoding.UTF8.GetString(Cikti).TrimStart('﻿');
    }

    public static Sonuc Calistir(string exe, IEnumerable<string> argumanlar, int zamanAsimiSn = 25, string? girdi = null)
    {
        var bilgi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = girdi is not null };
        foreach (var a in argumanlar) bilgi.ArgumentList.Add(a);
        Process p;
        lock (Kilit)
        {
            if (Kapaniyor) throw new InvalidOperationException("TabletDeck kapanıyor");
            p = Process.Start(bilgi) ?? throw new InvalidOperationException(exe + " başlatılamadı");
            Cocuklar.Add(p);
        }
        try
        {
            if (girdi is not null) { p.StandardInput.Write(girdi); p.StandardInput.Close(); }
            var cikti = new MemoryStream(); var hata = new MemoryStream();
            var t1 = p.StandardOutput.BaseStream.CopyToAsync(cikti); var t2 = p.StandardError.BaseStream.CopyToAsync(hata);
            if (!p.WaitForExit(zamanAsimiSn * 1000)) { try { p.Kill(true); } catch { } throw new TimeoutException(Path.GetFileName(exe) + " zaman aşımına uğradı"); }
            Task.WaitAll([t1, t2], 3000);
            return new Sonuc(p.ExitCode, cikti.ToArray(), hata.ToArray());
        }
        finally { lock (Kilit) Cocuklar.Remove(p); p.Dispose(); }
    }

    public static string PowerShell(string betik, int zamanAsimiSn = 25)
    {
        var r = Calistir("powershell", ["-NoProfile", "-NonInteractive", "-Command", "$OutputEncoding=[Console]::OutputEncoding=[Text.UTF8Encoding]::new(); " + betik], zamanAsimiSn);
        if (r.Kod != 0) { var h = Encoding.UTF8.GetString(r.Hata); throw new InvalidOperationException(h.Length > 500 ? h[^500..] : h); }
        return r.Metin.Trim();
    }

    public static void Kapat()
    {
        List<Process> liste;
        lock (Kilit) { Kapaniyor = true; liste = [.. Cocuklar]; }
        foreach (var p in liste) try { if (!p.HasExited) p.Kill(); } catch { }
    }

    /// <summary>Yalnız kendi kayıtlı sorgu sürecimizi iptal eder (ör. winget.exe), kullanıcının açtığı uygulamayı değil.</summary>
    public static void Iptal(string exeAdi)
    {
        List<Process> liste;
        lock (Kilit) liste = Cocuklar.Where(p => { try { return string.Equals(Path.GetFileName(p.StartInfo.FileName), exeAdi, StringComparison.OrdinalIgnoreCase); } catch { return false; } }).ToList();
        foreach (var p in liste) try { if (!p.HasExited) p.Kill(); } catch { }
    }

    /// <summary>Kabuk ile aç (os.startfile).</summary>
    public static void Ac(string hedef, string? arguman = null)
    {
        var b = new ProcessStartInfo(hedef) { UseShellExecute = true };
        if (arguman is not null) b.Arguments = arguman;
        using var _ = Process.Start(b);
    }
}

/// <summary>Modül kataloğu (deck_schema.py).</summary>
public static class Sema
{
    public static readonly string[] YeniModuller = ["mixer", "vault", "smoothness", "alerts", "energy"];
    public static readonly string[] Moduller = ["requirements", "favorites", "system", "music", "display", "controller", "keyboard", "network", "storage", "fps", "updates", "focus", "notes", "sessions", "latency", "folders", "routines", "studio", "monitor", .. YeniModuller];
    public static readonly string[] Durdurulabilir = ["requirements", "system", "music", "display", "controller", "keyboard", "network", "storage", "fps", "updates", "sessions", "latency", "studio", "monitor", .. YeniModuller];
    public static readonly string[] SistemOlculeri = ["gpu", "gpuClock", "temperature", "gpuPower", "gpuVoltage", "fanPercent", "vramUsed", "memoryClock", "cpu", "cpuTemperature", "cpuClockLive", "cpuPower", "fps", "frameTime", "fpsLow", "fpsLow01", "latency", "ram", "ramUsed"];
    public static JsonObject SistemVarsayilan() => new()
    {
        ["gauges"] = J.DiziYap(["cpu", "gpu", "ram", "vram"]),
        ["metrics"] = J.DiziYap(["gpu", "gpuClock", "temperature", "vramUsed", "memoryClock", "gpuPower", "cpuTemperature", "cpuClockLive", "cpuPower", "fps", "frameTime", "ramUsed"]),
        ["hideUnavailable"] = false,
    };
}

/// <summary>Ayar belgeleri: Veriler\belgeler.json. Bellekte durur, her değişiklik diske işlenir (Veri.YazSaglam); program veritabanı ve sunucu olmadan tam çalışır.
/// Neden dosya: tek bilgisayarın birkaç küçük belgesi için PostgreSQL kurulumu gerekmesin (kullanıcı kararı, 31.12.2026). Tek yazar: veri klasörü başına tek süreç (KapanmaIstegi.KopyaAdi), süreçte tek kilit.
/// 1.0.1'e kadar ayarlar PostgreSQL'deydi (deck.belgeler); ulaşılabildiği ilk an bir kez alınır (GecAsync).</summary>
public sealed class Depo
{
    public static readonly string[] Adlar = ["ayarlar", "masa", "gosterge", "oyuncu", "masaustu", "temizlik", "kasa", "isik"];
    /// <summary>Belge → eski Python dosyası.</summary>
    public static readonly Dictionary<string, string> EskiDosya = new()
    {
        ["ayarlar"] = "settings.json", ["masa"] = "desk-widgets.json", ["gosterge"] = "overlay-settings.json", ["oyuncu"] = "player-tools.json",
        ["masaustu"] = "desktop-settings.json", ["temizlik"] = "junk-rules.json", ["kasa"] = "save-vault.json", ["isik"] = "lighting.json",
    };

    const string Dosya = "belgeler.json", EskiKopya = "belgeler-yerel.json";   // ikincisi 1.0.1'in veritabanı kopyası: yalnız ilk açılışta okunur
    readonly DeckKimlik kimlik;
    readonly Dictionary<string, JsonNode> bellek = [];
    /// <summary>Eski veritabanı alınmadan kullanıcının değiştirdiği belgeler: ilk değişiklikten önceki hâl (bilinmiyorsa null).</summary>
    readonly Dictionary<string, JsonNode?> taban = [];
    readonly HashSet<string> okunmadi = [];
    readonly object kilit = new(); bool gecti, kopyasiz;

    public static Depo Ana { get; private set; } = null!;
    /// <summary>Değişikliği kullanıcı mı yaptı (panelden gelen istek)? Eski ayarlar alınırken programın kendi yazdığı varsayılanlardan ayrılır.</summary>
    public static readonly AsyncLocal<bool> Elle = new();
    /// <summary>Eski ayarlar geldi: belleğinde kopya tutanlar yeniden okur.</summary>
    public static Action? Yenilendi { get; set; }

    public Depo(DeckKimlik k) : this(k, true) { }
    internal Depo(DeckKimlik k, bool ana) { kimlik = k; if (ana) Ana = this; }
    /// <summary>Eski veritabanındaki ayarlar alındı mı?</summary>
    public bool Gecti { get { lock (kilit) return gecti; } }
    /// <summary>Kayıtlı ayarlar henüz hiç okunamadı: ne dosya ne eski veritabanı var. Yeni kurulumda da böyledir.</summary>
    public bool Eksik { get { lock (kilit) return !gecti && kopyasiz; } }

    internal static bool Ulasilamadi(Exception e) => e is TimeoutException or OperationCanceledException or System.Net.Sockets.SocketException
        || e is Npgsql.NpgsqlException n && (n is not Npgsql.PostgresException p || p.SqlState.StartsWith("57P", StringComparison.Ordinal) || p.SqlState is "53300" or "3D000" or "42P01" || p.SqlState.StartsWith("28", StringComparison.Ordinal));   // son üçü: kurulumu bitmemiş veritabanı

    static JsonObject Paket(IEnumerable<KeyValuePair<string, JsonNode?>> l) => new(l.Select(x => KeyValuePair.Create(x.Key, x.Value?.DeepClone())));
    void Yazdir() => Veri.YazSaglam(Dosya, new JsonObject { ["duzen"] = 1, ["gecti"] = gecti, ["kopyasiz"] = kopyasiz, ["belgeler"] = Paket(bellek!), ["taban"] = Paket(taban) });

    /// <summary>Açılış: dosyadan okur. Dosya ilk kez açılıyorsa 1.0.1'in kopyası, o da yoksa eski veritabanı denenir; hiçbiri yoksa boş başlar.</summary>
    public async Task YukleAsync()
    {
        var d = Veri.OkuSaglam(Dosya); var ilk = d is null;
        if (d is null)
        {
            var y = Veri.OkuNesne(EskiKopya); var eksikti = J.Dogru(y["eksik"]);
            d = new JsonObject { ["belgeler"] = y["belgeler"]?.DeepClone(), ["kopyasiz"] = eksikti || y["belgeler"] is not JsonObject { Count: > 0 } };
            // Veritabanına yazılmayı bekleyenler kullanıcının değişikliğidir. Eksik açılışta kaydedilenler ise programın varsayılanları
            if (!eksikti) d["taban"] = new JsonObject((y["bekleyen"] as JsonArray ?? []).Select(x => KeyValuePair.Create(x!.ToString(), (JsonNode?)null)));
        }
        lock (kilit)
        {
            bellek.Clear(); taban.Clear(); okunmadi.Clear(); gecti = J.Dogru(d["gecti"]) || Veri.Klasor != Veri.Kok;   // eski veritabanı ilk hesabındır; başka hesaba alınmaz
            kopyasiz = J.Dogru(d["kopyasiz"]);
            foreach (var (ad, v) in d["belgeler"] as JsonObject ?? []) if (Adlar.Contains(ad) && v is not null) bellek[ad] = v.DeepClone();
            foreach (var (ad, v) in d["taban"] as JsonObject ?? []) if (bellek.ContainsKey(ad)) taban[ad] = v?.DeepClone();
            if (ilk) Yazdir();
        }
        if (ilk && Eksik) await GecAsync();   // elde hiç ayar yok: yalnız ilk açılışta beklenir. Öbür durumlarda arka planda alınır (Isci)
    }

    /// <summary>Eski PostgreSQL'deki belgeleri ve hesap kişiselleştirmelerini bir kez alır. Orada hiçbir şey değişmez ve silinmez.
    /// Bu arada kullanıcı bir şey değiştirdiyse onunki kalır, dokunmadıkları eskiden gelir. Ulaşılamazsa false: sonra yeniden denenir.</summary>
    internal async Task<bool> GecAsync()
    {
        if (Gecti) return true;
        Dictionary<string, JsonNode> gelen; List<Satir> hesaplar = [];
        try
        {
            await using var c = await kimlik.AcAsync(); await using var tx = await c.BeginTransactionAsync(); await c.CalistirAsync("SET TRANSACTION READ ONLY");
            gelen = (await c.SatirlarAsync("SELECT ad, veri::text AS veri FROM deck.belgeler")).Where(s => Adlar.Contains(s.Metin("ad"))).ToDictionary(s => s.Metin("ad"), s => JsonNode.Parse(s.Metin("veri"))!);
            if (await c.DegerAsync<bool>("SELECT to_regclass('deck.hesap_verisi') IS NOT NULL"))
                hesaplar = await c.SatirlarAsync("SELECT h.kullanici_adi, v.icerik::text AS icerik, v.ozet FROM deck.hesap_verisi v JOIN kimlik.hesaplar h ON h.id=v.hesap_id WHERE h.durum='etkin'");
        }
        catch (Exception e) when (Ulasilamadi(e)) { return false; }
        var degisti = false;
        lock (kilit)
        {
            if (gecti) return true;
            // Kullanıcı bu arada ayar değiştirdiyse eskinin tamamı Ayarlar › Sunucuya yedekle listesine de konur: istediğine döner
            if (taban.Count > 0) SunucuYedek.EskiyiSakla(gelen);
            foreach (var (ad, onun) in gelen)
            {
                var yeni = taban.TryGetValue(ad, out var t) && bellek.TryGetValue(ad, out var benim) ? Birlestir(t, benim, onun)! : onun;
                if (bellek.TryGetValue(ad, out var eski) && JsonNode.DeepEquals(eski, yeni)) continue;
                bellek[ad] = yeni; okunmadi.Add(ad); degisti = true;   // eski hâli belleğinde tutan parça yenisini okuyana kadar yazamaz
            }
            HesapVerisi.EskileriAl(hesaplar.Select(h => (h.Metin("kullanici_adi"), h.Metin("icerik"), h.Metin("ozet"))));
            gecti = true; kopyasiz = false; taban.Clear(); Yazdir();
        }
        if (degisti) Yenilendi?.Invoke();
        return true;
    }

    /// <summary>Alan alan: tabandan bu yana benim değiştirdiğim benden, gerisi eskiden. Taban bilinmiyorsa bendeki her alan kalır.</summary>
    static JsonNode? Birlestir(JsonNode? t, JsonNode? benim, JsonNode? onun)
    {
        if (benim is JsonObject b && onun is JsonObject o && (t is null || t is JsonObject))
        {
            var s = new JsonObject();
            foreach (var k in b.Select(x => x.Key).Union(o.Select(x => x.Key)))
                if (t is null ? !b.ContainsKey(k) : JsonNode.DeepEquals(t[k], b[k])) { if (o.ContainsKey(k)) s[k] = o[k]?.DeepClone(); }
                else if (b.ContainsKey(k)) s[k] = (t?[k] is JsonObject ? Birlestir(t[k], b[k], o[k]) : b[k])?.DeepClone();
            return s;
        }
        return t is not null && JsonNode.DeepEquals(t, benim) ? onun : benim;
    }

    // İş parçacığından kaçan hata bütün programı kapatır. İlk iki dakika sık denenir: Windows açılışında PostgreSQL geç açılır
    public void Isci() { for (var i = 0; !Gecti && !Dur.Bekle(i < 24 ? 5 : 300); i++) try { GecAsync().GetAwaiter().GetResult(); } catch (Exception) { } }

    public bool Var(string ad) { lock (kilit) return bellek.ContainsKey(ad); }
    public JsonNode? Al(string ad) { lock (kilit) { okunmadi.Remove(ad); return bellek.TryGetValue(ad, out var v) ? v.DeepClone() : null; } }
    public JsonObject Nesne(string ad) => Al(ad) as JsonObject ?? [];
    /// <summary>Eski ayarlar alınana kadar kullanıcının neyi değiştirdiği, programın başladığı bu varsayılanla karşılaştırılarak bulunur.</summary>
    public void Baslangic(string ad, JsonNode varsayilan) { lock (kilit) if (!gecti) bellek.TryAdd(ad, varsayilan.DeepClone()); }

    /// <param name="kesin">Bütünü kullanıcının seçtiği hâl (geri yükleme): eski veritabanı hiçbir alanını değiştirmez.</param>
    public void Kaydet(string ad, JsonNode deger, bool kesin = false)
    {
        if (!Adlar.Contains(ad)) throw new ArgumentException(ad);
        var kopya = deger.DeepClone();
        lock (kilit)
        {
            if (okunmadi.Contains(ad)) return;
            if (!gecti && kesin) taban[ad] = null;
            else if (!gecti && Elle.Value && !taban.ContainsKey(ad)) taban[ad] = bellek.TryGetValue(ad, out var once) ? once.DeepClone() : null;
            if (bellek.TryGetValue(ad, out var eski) && JsonNode.DeepEquals(eski, kopya) && !kesin) return;
            bellek[ad] = kopya; Yazdir();
        }
    }
}

/// <summary>Arka plan işleri için ucuz özellik kapıları (deck_runtime.py).</summary>
public static class Kapi
{
    static long sonIstemci = Environment.TickCount64;
    public static void IstemciGordu() => Interlocked.Exchange(ref sonIstemci, Environment.TickCount64);
    public static bool Etkilesimli => Environment.TickCount64 - Interlocked.Read(ref sonIstemci) < 12_000;

    public static bool Acik(string ad)
    {
        var c = Kutuphane.Config;
        if (J.Yanlis(c["onboardingComplete"]) && ad is not ("requirements" or "favorites")) return false;
        var m = J.Nesne(c["modules"]);
        bool acik = m.ContainsKey(ad) ? !J.Yanlis(m[ad]) : !Sema.YeniModuller.Contains(ad);
        return acik && !J.Metinler(c["pausedModules"]).Contains(ad);
    }
    public static bool Ekonomik => !J.Yanlis(J.Nesne(Kutuphane.Config["performance"])["economical"]);
    public static TimeSpan Aralik(double normal, double hafif) => TimeSpan.FromSeconds(Ekonomik ? hafif : normal);
}

/// <summary>Uygulama genelinde durdurma sinyali.</summary>
public static class Dur
{
    public static readonly CancellationTokenSource Kaynak = new();
    public static CancellationToken T => Kaynak.Token;
    public static bool Istendi => Kaynak.IsCancellationRequested;
    /// <summary>STOP.wait(sn): durdurulduysa true.</summary>
    public static bool Bekle(TimeSpan s) => T.WaitHandle.WaitOne(s);
    public static bool Bekle(double sn) => Bekle(TimeSpan.FromSeconds(sn));
    public static void Is(string ad, Action eylem) => new Thread(() => { try { eylem(); } catch (Exception) when (Istendi) { } }) { IsBackground = true, Name = "TabletDeck-" + ad }.Start();
}
