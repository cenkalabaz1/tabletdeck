using System.Diagnostics;
using System.Formats.Tar;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Alachem.TabletDeck.Imza;

namespace Alachem.TabletDeck;

/// <summary>Güncelleme: GitHub'daki açık yayının imzalı paketi ya da elle seçilen imzalı paket dosyası (TabletDeck-PC-....tar).
/// Kaynak kişisel sunucu değil GitHub'dır: program sunucusuz da güncellenir. İstekte hesap, anahtar, çerez ve kişisel bilgi gitmez; güven adrese değil imzaya dayanır.
/// İmza, boy ve özet burada da denetlenir; yalnız daha yeni sürüm alınır. Kullanıcı basmadan hiçbir şey kurulmaz.
/// Kurmayı TabletDeck-Kur yapar: programı kapatır, dosyaları değiştirir, yeniden açar; olmazsa eskisini geri açar. Veriler etkilenmez.</summary>
public static partial class Guncelleme
{
    public const long EnFazlaPaket = 300L << 20;
    public sealed record Bilgi(string Surum, string Dosya, long Boy, string Sha256, string Tarih, string[] Notlar, string Imza);

    static readonly SemaphoreSlim Kilit = new(1, 1);
    static readonly JsonSerializerOptions Okuma = new() { PropertyNameCaseInsensitive = true, AllowDuplicateProperties = false };
    static Bilgi? son, hazir;
    static string? durum, sonHata; static int yuzde; static bool denetlendi;   // durum: null, iniyor, kuruluyor, hata

    /// <summary>Uygulamanın kendi deposunun yayınları. Testte sahte adres verilir.</summary>
    internal static Uri Kaynak = new("https://github.com/cenkalabaz1/tabletdeck/releases/");
    /// <summary>Yönlendirme izlenir (GitHub dosyayı başka adresten verir), çerez tutulmaz.</summary>
    static readonly HttpClient Ag = new(new SocketsHttpHandler { UseCookies = false, ActivityHeadersPropagator = null, ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>İmzanın açık anahtarı (derlemeye gömülür: tools\tabletdeck-pc-kurulum\pc-acik.pem; yoksa boş, güncelleme kapalı) ve setup'ı başlatma; testte geçici anahtar ve sahte başlatma verilir.</summary>
    internal static Func<string> Anahtar = () => typeof(Guncelleme).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "AcikAnahtar")?.Value ?? "";
    internal static Func<ProcessStartInfo, Process?>? SahteBaslat;
    internal static void Sifirla() { son = hazir = null; durum = sonHata = null; yuzde = 0; denetlendi = false; }

    /// <summary>Üst çubuktaki güncelleme yeri (/api/status ile her cihaza gider). İstek çıkarmaz, son bilineni verir.</summary>
    public static JsonObject Durum() => new() { ["current"] = Uclar.Surum, ["version"] = son?.Surum ?? hazir?.Surum, ["state"] = durum, ["percent"] = yuzde, ["checked"] = denetlendi };

    static async Task<HttpResponseMessage> AlAsync(string yol, CancellationToken iptal)
    {
        using var m = new HttpRequestMessage(HttpMethod.Get, new Uri(Kaynak, yol)); m.Headers.TryAddWithoutValidation("User-Agent", "TabletDeck");
        return await Ag.SendAsync(m, HttpCompletionOption.ResponseHeadersRead, iptal);
    }
    /// <summary>Kur programı olmadıysa nedenini dosyaya bırakır; bir kez alınır.</summary>
    static void SonucAl() { if (!File.Exists(SonucYolu)) return; (durum, sonHata) = ("hata", "Son güncelleme kurulamadı: " + File.ReadAllText(SonucYolu).Trim()); File.Delete(SonucYolu); }

    public static string Klasor => Veri.Yol("updates");
    static string SonucYolu => Path.Combine(Klasor, "sonuc.txt");
    /// <summary>Geliştirme derlemesi (bin\Debug, bin\Release) güncellenmez.</summary>
    static bool GelistirmeDerlemesi => Veri.Uygulama.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}\z")] private static partial Regex SurumDeseni();
    [GeneratedRegex(@"^[0-9a-f]{64}\z")] private static partial Regex OzetDeseni();

    /// <summary>Biçimi ve imzası doğru bilgi; değilse hata.</summary>
    public static Bilgi Coz(string json)
    {
        Bilgi? b; try { b = JsonSerializer.Deserialize<Bilgi>(json, Okuma); } catch (JsonException) { b = null; }
        if (b is null || b.Surum is null || !SurumDeseni().IsMatch(b.Surum) || b.Dosya != $"TabletDeck-Kur-{b.Surum}.exe" || b.Boy is <= 0 or > EnFazlaPaket || !OzetDeseni().IsMatch(b.Sha256 ?? "") || b.Tarih is null || b.Notlar is null || b.Imza is null)
            throw new DeckHatasi("Bu bir TabletDeck güncellemesi değil; alınmadı.");
        using var acik = PaketImza.Oku(Anahtar()) ?? throw new DeckHatasi("Bu kopyada güncelleme anahtarı yok; yeni setup'ı elle kur.");
        var imza = new byte[200];
        if (!Convert.TryFromBase64String(b.Imza, imza, out var n) || !PaketImza.Dogru(acik, PaketImza.Metin(b.Surum, b.Dosya, b.Boy, b.Sha256!, b.Tarih, b.Notlar), imza[..n])) throw new DeckHatasi("Güncellemenin imzası doğru değil; alınmadı.");
        return b;
    }

    public static bool Yeni(string surum, string? kurulu = null) => Version.Parse(surum) > Version.Parse(kurulu ?? Uclar.Surum);

    /// <summary>GET /api/destek/guncelleme: kurulu sürüm, varsa yeni sürüm. Yayın yoksa (404) yeni sürüm yoktur.</summary>
    public static async Task<JsonObject> DenetleAsync()
    {
        SonucAl(); var hata = sonHata;
        try
        {
            using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(20)); using var y = await AlAsync("latest/download/pc.json", sure.Token);
            Bilgi? b = null;
            if (y.StatusCode == HttpStatusCode.OK)
            {
                await using var g = await y.Content.ReadAsStreamAsync(sure.Token); var ham = new byte[(256 << 10) + 1]; var n = await g.ReadAtLeastAsync(ham, ham.Length, false, sure.Token);
                b = Coz(Encoding.UTF8.GetString(ham, 0, n));
            }
            else if (y.StatusCode != HttpStatusCode.NotFound) throw new HttpRequestException();
            son = b is not null && Yeni(b.Surum) ? b : null; denetlendi = true;
        }
        catch (DeckHatasi e) { son = null; hata ??= e.Message; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { hata ??= "GitHub'a ulaşılamadı; güncelleme denetlenemedi."; }   // bilinen yeni sürüm silinmez
        return new JsonObject { ["current"] = Uclar.Surum, ["update"] = son is { } v ? Ozetle(v) : null, ["error"] = hata, ["ready"] = hazir?.Surum, ["whatsNew"] = GecisOku(), ["app"] = Durum() };
    }
    static JsonObject Ozetle(Bilgi b) => new() { ["version"] = b.Surum, ["notes"] = string.Join('\n', b.Notlar), ["date"] = b.Tarih, ["size"] = b.Boy };

    /// <summary>POST /api/destek/guncelleme/indir: son denetlenen sürümü indirir ve doğrular.</summary>
    public static async Task<JsonObject> IndirAsync()
    {
        if (son is not { } b) throw new DeckHatasi("Önce güncellemeleri denetle; yeni sürüm yok.");
        return await Tek(async () =>
        {
            using var sure = new CancellationTokenSource(TimeSpan.FromMinutes(10)); using var y = await AlAsync($"download/v{b.Surum}/{b.Dosya}", sure.Token);
            if (!y.IsSuccessStatusCode) throw new DeckHatasi($"Paket indirilemedi ({(int)y.StatusCode}).");
            await using var kaynak = await y.Content.ReadAsStreamAsync(sure.Token); await YerlestirAsync(kaynak, b, sure.Token); return b;
        });
    }

    /// <summary>POST /api/destek/guncelleme/dosya: elle seçilen .tar (önce pc.json, sonra setup, başka hiçbir şey).</summary>
    public static Task<JsonObject> DosyadanAsync(Stream govde, CancellationToken iptal) => Tek(async () =>
    {
        async Task<TarEntry> Siradaki(TarReader t, string? ad) => await t.GetNextEntryAsync(false, iptal) is { EntryType: TarEntryType.RegularFile or TarEntryType.V7RegularFile } g && g.Name == ad ? g : throw new DeckHatasi("Bu bir TabletDeck güncelleme paketi değil (TabletDeck-PC-sürüm.tar).");
        await using var t = new TarReader(govde, leaveOpen: true);
        var j = await Siradaki(t, "pc.json"); if (j.Length is 0 or > 64 << 10) throw new DeckHatasi("Bu bir TabletDeck güncelleme paketi değil.");
        var ham = new byte[j.Length]; await j.DataStream!.ReadExactlyAsync(ham, iptal); var b = Coz(Encoding.UTF8.GetString(ham));
        if (!Yeni(b.Surum)) throw new DeckHatasi($"Seçilen sürüm ({b.Surum}) kurulu olandan ({Uclar.Surum}) yeni değil.");
        var s = await Siradaki(t, b.Dosya); await YerlestirAsync(s.DataStream!, b, iptal);
        if (await t.GetNextEntryAsync(false, iptal) is not null) { File.Delete(Path.Combine(Klasor, b.Dosya)); throw new DeckHatasi("Pakette fazladan dosya var; alınmadı."); }
        return b;
    });

    static async Task<JsonObject> Tek(Func<Task<Bilgi>> al)
    {
        if (!await Kilit.WaitAsync(0)) throw new DeckHatasi("İndirme sürüyor.");
        var (once, onceki) = (durum, sonHata);
        try { hazir = null; (durum, sonHata, yuzde) = ("iniyor", null, 0); var b = await al(); hazir = b; durum = null; var o = Ozetle(b); o["ok"] = true; return o; }
        catch (DeckHatasi) { (durum, sonHata) = (once, onceki); throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException or FormatException) { (durum, sonHata) = (once, onceki); throw new DeckHatasi("Paket alınamadı; yarım geldi ya da okunamadı."); }
        finally { Kilit.Release(); }
    }

    static async Task YerlestirAsync(Stream kaynak, Bilgi b, CancellationToken iptal)
    {
        var hedef = Path.Combine(Klasor, b.Dosya); var yarim = hedef + ".yarim";
        Directory.CreateDirectory(Klasor); foreach (var e in Directory.GetFiles(Klasor, "TabletDeck-Kur-*")) File.Delete(e);
        try
        {
            using var ozet = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); long toplam = 0;
            await using (var f = File.Create(yarim))
            {
                var tampon = new byte[1 << 17];
                for (int n; (n = await kaynak.ReadAsync(tampon, iptal)) > 0;)
                {
                    if ((toplam += n) > b.Boy) throw new DeckHatasi("Paketin boyu tutmuyor; alınmadı.");
                    ozet.AppendData(tampon, 0, n); await f.WriteAsync(tampon.AsMemory(0, n), iptal); yuzde = (int)(toplam * 100 / b.Boy);
                }
            }
            if (toplam != b.Boy || Convert.ToHexStringLower(ozet.GetHashAndReset()) != b.Sha256) throw new DeckHatasi("Paket eksik ya da bozuk; alınmadı.");
            File.Move(yarim, hedef, true);
        }
        finally { try { File.Delete(yarim); } catch (IOException) { } }
    }

    /// <summary>POST /api/destek/guncelleme/kur: setup'ı başlatır. Setup hazır olunca bu programdan kapanmasını ister (KapanmaIstegi).</summary>
    public static JsonObject Kur()
    {
        if (hazir is not { } b) throw new DeckHatasi("Önce güncellemeyi indir.");
        if (GelistirmeDerlemesi && SahteBaslat is null) throw new DeckHatasi("Geliştirme derlemesi güncellenmez; kurulu sürümü kullan.");
        var yol = Path.Combine(Klasor, b.Dosya);
        // Denetimden başlatmaya kadar dosya açık tutulur: arada değiştirilemez
        FileStream ac; try { ac = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.Read); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { hazir = null; throw new DeckHatasi("İnen paket açılamadı; virüs programı kaldırmış olabilir. Yeniden indir."); }
        using var f = ac;
        if (f.Length != b.Boy || Convert.ToHexStringLower(SHA256.HashData(f)) != b.Sha256) { hazir = null; throw new DeckHatasi("İnen paket değişmiş; kurulmadı."); }
        File.WriteAllText(GecisDosyasi, new JsonObject { ["from"] = Uclar.Surum, ["to"] = b.Surum, ["notes"] = string.Join('\n', b.Notlar) }.ToJsonString(), new UTF8Encoding(false));
        var p = new ProcessStartInfo(yol) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
        foreach (var a in new[] { "--guncelle", "--sonuc", SonucYolu }) p.ArgumentList.Add(a);
        durum = "kuruluyor"; Process? s;
        try { s = (SahteBaslat ?? Process.Start)(p); } catch (System.ComponentModel.Win32Exception) { durum = "hata"; throw; }
        // Kurulum yolundaysa bu programı kapatır; program açıkken bittiyse olmamıştır
        if (s is not null) _ = Task.Run(async () => { using (s) await s.WaitForExitAsync(); await Task.Delay(2000); durum = "hata"; SonucAl(); });
        return new JsonObject { ["ok"] = true, ["version"] = b.Surum };
    }

    // ---- Yenilikler: kurulumdan önce yazılır, yeni sürümün ilk açılışında bir kez gösterilir
    static string GecisDosyasi => Path.Combine(Klasor, "gecis.json");
    static JsonObject? GecisOku() => Veri.Oku(Path.Combine("updates", "gecis.json")) is JsonObject o && J.S(o["to"]) == Uclar.Surum ? o : null;
    /// <summary>POST /api/destek/guncelleme/gecis-goruldu.</summary>
    public static JsonObject GecisGoruldu() { if (GecisOku() is not null) File.Delete(GecisDosyasi); return new JsonObject { ["ok"] = true }; }
}

/// <summary>Setup'ın açık programdan kapanmasını istemesi (--kapat). Ad veri klasörüne bağlıdır: deneme kopyası kurulu programı kapatamaz.</summary>
public static class KapanmaIstegi
{
    static string Iz => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Veri.Klasor.ToLowerInvariant())))[..16];
    public static string KopyaAdi => @"Local\Alachem.TabletDeck." + Iz;
    static string OlayAdi => @"Local\Alachem.TabletDeck.Kapat." + Iz;

    public static void Dinle(Action kapat)
    {
        var o = new EventWaitHandle(false, EventResetMode.AutoReset, OlayAdi); ThreadPool.RegisterWaitForSingleObject(o, (_, _) => kapat(), null, Timeout.Infinite, true);
    }

    static bool Acik() { if (!Mutex.TryOpenExisting(KopyaAdi, out var m)) return false; m.Dispose(); return true; }

    /// <summary>0: açık değildi. 10: kapandı. 4: kapanmadı ya da kapatma isteğini tanımayan eski sürüm (1.0.0, 2.0.0) açık.</summary>
    public static int Iste()
    {
        if (!Acik()) return 0;
        if (!EventWaitHandle.TryOpenExisting(OlayAdi, out var o)) return 4;
        using (o) o.Set();
        for (var i = 0; i < 150; i++) { if (!Acik()) return 10; Thread.Sleep(200); }
        return 4;
    }
}
