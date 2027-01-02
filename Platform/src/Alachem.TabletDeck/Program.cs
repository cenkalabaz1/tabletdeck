// TabletDeck — PC kontrol paneli ve tablet/telefon uzaktan paneli (eski Python TabletDeck'in .NET sürümü).
//   dotnet run --project src/Alachem.TabletDeck     → http://0.0.0.0:8765 (bu bilgisayar; ağdan yalnız Tailscale üzerinden, aynı hesapla bağlanan cihazlar)
// Bütün veri Veriler klasöründeki dosyalardadır (belgeler.json); PostgreSQL ve sunucu gerekmez. 1.0.1'in veritabanındaki ayarlar ulaşılabilirse bir kez alınır.
// PostgreSQL yalnız isteğe bağlı yerel hesap (giriş) içindir; bu bilgisayarın pencereleri pairing.key ile, uzak cihazlar kendi anahtarlarıyla girer (UzakCihaz.cs).
// Komutlar: --kur (veritabanı/rol/geçiş; süper kullanıcı) · --aktar [eski veri klasörü] · --dogrula [eski veri klasörü | yedek.zip] · --background · --check
//   --kapat (açık programdan kapanmasını ister) · --bekle <süreç> (o süreç kapanınca açılır)
// Ortam: TABLETDECK_PORT, TABLETDECK_HOST (varsayılan 0.0.0.0), TABLETDECK_DATA, TABLETDECK_NO_BROWSER, TABLETDECK_SKIP_AUTOSTART, TABLETDECK_ISCISIZ (testler),
//   veritabanı: TABLETDECK_ENV (gizli dosya), TABLETDECK_DB, TABLETDECK_DB_ADI, TABLETDECK_DB_KLASORU, TABLETDECK_PG_PORT, TABLETDECK_PGPASS (eski KISISEL_* ve ALACHEM_PG* adları da okunur).
using System.Runtime.InteropServices;
using Alachem.TabletDeck;

Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args.Length > 0 && args[0] == "--kur")
{
    try { await DeckGecis.KurAsync(null, Console.Out, args.Contains("--parola-yenile")); }
    catch (Exception e) when (e is InvalidOperationException or IOException or Npgsql.NpgsqlException) { Console.Error.WriteLine("Kurulum yapılamadı: " + e.Message); Environment.ExitCode = 1; }
    return;
}

if (args.Length > 0 && args[0] == "--kapat") { Environment.ExitCode = KapanmaIstegi.Iste(); return; }
// Geri yüklemeden sonra eski süreç kapanınca açılır
if (args is ["--bekle", var eskiNo, ..] && int.TryParse(eskiNo, out var eski))
    try { using var p = System.Diagnostics.Process.GetProcessById(eski); if (p.ProcessName == "Alachem.TabletDeck") p.WaitForExit(20_000); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }

// Bütün kartlar dinlenir (Tailscale sonradan açılabilir); Tailscale dışından gelen her istek Uclar.Koru'da reddedilir.
if (Environment.GetEnvironmentVariable("TABLETDECK_BIND") is null)
    Environment.SetEnvironmentVariable("TABLETDECK_BIND", Environment.GetEnvironmentVariable("TABLETDECK_HOST") is { Length: > 0 } h ? h : "0.0.0.0");
var ayar = new WebAyar(8765, GovdeSiniri: 3_000_000);
var b = DeckWeb.Olustur(args, ayar);
DeckWeb.Hizmetler(b, Uclar.YasalSurum);
b.Services.AddSingleton<Aktarim>();
b.Host.ConfigureHostOptions(o => o.ShutdownTimeout = TimeSpan.FromSeconds(3));
var app = b.Build();

if (args.Length > 0 && args[0] is "--aktar" or "--dogrula")
{
    // Ayar dosyasının tek yazarı vardır: program açıkken aktarılmaz
    Veri.Hazirla(); using var acik = new Mutex(true, KapanmaIstegi.KopyaAdi, out var yalniz); if (!yalniz) { Console.Error.WriteLine("TabletDeck açık. Önce kapat."); Environment.ExitCode = 1; return; }
    await new Depo(app.Services.GetRequiredService<DeckKimlik>()).YukleAsync();
    var kaynak = args.Length > 1 ? args[1] : Veri.Klasor;
    var a = app.Services.GetRequiredService<Aktarim>();
    if (args[0] == "--aktar") a.Aktar(kaynak, Console.Out);
    Environment.ExitCode = a.Dogrula(kaynak, Console.Out) ? 0 : 1;
    return;
}
if (args.Contains("--check")) { Console.WriteLine($"ok TabletDeck {Uclar.Surum} · veri {Veri.Klasor}"); return; }

if (Environment.GetEnvironmentVariable("TABLETDECK_ISCISIZ") != "1") Environment.CurrentDirectory = Environment.SystemDirectory; // açtığımız programlar program klasörünü çalışma klasörü olarak devralıp kilitlemesin
var arkaPlan = args.Contains("--background");
var tarayicisiz = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TABLETDECK_NO_BROWSER"));
Uclar.Port = ayar.Port;
Veri.Hazirla();
Uclar.AnahtarHazirla();

// Tek kopya: veri klasörü başına bir süreç. Zaten açıksa onun penceresi öne getirilir.
using var tekKopya = new Mutex(true, KapanmaIstegi.KopyaAdi, out var ilk);
if (!ilk)
{
    if (!tarayicisiz) Masaustu.VarOlaniAc(ayar.Port, Uclar.Anahtar);
    return;
}

// Eski veritabanı kapalıysa beklenmez; arka planda yeniden denenir (Depo.Isci)
var depo = new Depo(app.Services.GetRequiredService<DeckKimlik>());
await depo.YukleAsync();
await SunucuYedek.BekleyeniUygulaAsync(depo);
Kutuphane.Yukle();
Depo.Yenilendi = () => { Masa.Unut(); Oyuncu.Unut(); Kutuphane.Yukle(); };

Uclar.Koru(app);
DeckWeb.HesapUclari(app);
HesapVerisi.Bagla(app);
Uclar.Bagla(app);

try { await app.StartAsync(); }
catch (IOException)
{
    if (!tarayicisiz && !Masaustu.VarOlaniAc(ayar.Port, Uclar.Anahtar))
        Pencere.Mesaj("TabletDeck bağlantı noktası başka bir süreçte. Eski uygulamayı kapatıp yeniden dene. Windows temizleme işlemi bekliyorsa önce onu tamamla.", "TabletDeck · Bağlantı açılamadı");
    return;
}

KapanmaIstegi.Dinle(app.Lifetime.StopApplication);
Kasa.Hazirla();
Kapanis.Hazirla(arkaPlan);
// Testler (TABLETDECK_ISCISIZ=1) donanım/OS yoklayan arka plan işlerini başlatmaz.
Dur.Is("belge", depo.Isci);
var iscisiz = Environment.GetEnvironmentVariable("TABLETDECK_ISCISIZ") == "1";
if (!iscisiz) _ = Task.Run(Medya.Ana.IsciAsync);
if (!iscisiz) foreach (var (ad, is_) in new (string, Action)[]
{
    ("ses-olcer", SesOlcer.Ana.Isci), ("cihazlar", Cihazlar.Ana.Isci), ("kurulum", Kurulum.Isci), ("masa", Masa.Isci), ("oyun", OyunTanima.Isci),
    ("isik", Isik.Isci), ("katman", Katman.Isci), ("telemetri", Isciler.Telemetri), ("sensorler", Isciler.Sensorler), ("kare", Isciler.Kare), ("ses-studyosu", () => SesStudyosu.Baslat()),
    ("guncelleme", Isciler.Guncellemeler), ("ses", Isciler.SesDurumu), ("ekran", Isciler.Ekran), ("spotify", Isciler.Spotify), ("otobaslat", Isciler.OtomatikBaslat), ("izleyici", Izleyici.Isci), ("cekmece", Cekmece.Isci), ("sunucu-yedek", SunucuYedek.Isci), ("baglanti-durumu", BaglantiDurumu.Isci), ("oyunmodu", OyunModu.Isci), ("kisayollar", Kisayollar.Isci),
})
    Dur.Is(ad, () => { try { is_(); } catch (Exception e) when (!Dur.Istendi) { app.Logger.LogError(e, "İş parçacığı durdu: {Ad}", ad); } });
try { Kutuphane.GerekliYaz(); } catch (Exception e) { app.Logger.LogWarning(e, "Gerekli uygulamalar dosyası yazılamadı"); }

if (!tarayicisiz)
{
    Masaustu.Hazirla();
    if (!Masaustu.PanelAc(Uclar.PanelAdresi, arkaPlan) && !arkaPlan) Surec.Ac(Uclar.PanelAdresi + "#token=" + Uclar.Anahtar);
}

app.Lifetime.ApplicationStopping.Register(() =>
{
    Dur.Kaynak.Cancel(); Depolama.Durdur(); Temizlik.Durdur(); Kasa.IptalEt();
    try { Oyuncu.Kaydet(); } catch { }
    Surec.Kapat(); NvidiaAkis.Ana.Duraklat();
    // WinRT/COM geri çağrıları yerel iş parçacıklarını tutabilir; yardımcılara süre tanıyıp yalnız bu süreci bitir.
    if (!iscisiz) new Timer(_ => Environment.Exit(0), null, 4000, Timeout.Infinite);   // testte süreç test programınındır
});
await app.WaitForShutdownAsync();

public partial class Program;

static partial class Pencere
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(IntPtr h, string metin, string baslik, uint tur);
    public static void Mesaj(string metin, string baslik) => MessageBoxW(IntPtr.Zero, metin, baslik, 0x10);
}
