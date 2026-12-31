using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Oyun modu: bir oyun algılanınca (ya da elle açılınca) güç planını yüksek performansa alır, RAM'i boşaltır, hızlı
/// paneli gizler, seçilen arka plan uygulamalarını kapatır ve oyuna özel profil varsa ses ayarlarını uygular. Oyun bitince
/// (ya da elle kapatılınca) önceki güç planını ve ses seviyesini geri yükler, susturulan uygulamaların sesini açar, kapatılan
/// uygulamaları yeniden başlatır ve paneli geri açar.
/// Ayarlar "masaustu" belgesinin "gameMode" alanında: auto, powerPlan, ramTrim, hidePanel, closeApps (hepsi varsayılan açık),
/// closeList (kapatılacak süreç adları) ve profiles (oyun süreç adına göre: powerPlan, ramTrim, closeApps, volume, muteOthers, allowAudio).
/// Uygulama oyun modundayken kapanır ya da çökerse geri alınacaklar "oyun-modu.json" dosyasından bir sonraki açılışta geri yüklenir.</summary>
public static class OyunModu
{
    static readonly object Kilit = new();
    /// <summary>Açma, kapatma ve susturma sırayla yapılır: açılış sürerken gelen kapatma, geri alınacakları eksik görmesin.</summary>
    static readonly object Islem = new();
    const string Dosya = "oyun-modu.json";
    static bool aktif; static string neden = ""; static double baslangic; static string? oncekiPlan, oyunAdi, profilAnahtar; static string not_ = "";
    static int? oncekiSes, oyunPid;
    static readonly List<string> kapatilan = [], susturulan = [];
    static readonly HashSet<string> gorulenOturum = [];
    static HashSet<string> sesiKorunan = [];
    static bool sustur;
    // Kullanıcı otomatik açılan modu oyun sürerken kapatırsa o oyun bitene kadar yeniden açılmaz.
    static bool bastir;

    static readonly string[] Anahtarlar = ["auto", "powerPlan", "ramTrim", "hidePanel", "closeApps"];
    static readonly string[] ProfilAnahtarlari = ["powerPlan", "ramTrim", "closeApps"];

    public static JsonObject Ayar()
    {
        var a = J.Nesne(Masaustu.Ayarlar()["gameMode"]);
        var s = new JsonObject();
        foreach (var k in Anahtarlar) s[k] = !J.Yanlis(a[k]);
        s["closeList"] = a["closeList"] is JsonArray l ? l.DeepClone() : new JsonArray();
        s["profiles"] = a["profiles"] is JsonObject p ? p.DeepClone() : new JsonObject();
        return s;
    }

    public static bool Aktif { get { lock (Kilit) return aktif; } }
    /// <summary>Hızlı panel oyun modunda gizlensin mi?</summary>
    public static bool PaneliGizle { get { lock (Kilit) return aktif && J.Dogru(Ayar()["hidePanel"]); } }

    /// <summary>Süreç ya da exe adından profil anahtarı: uzantısız, küçük harf.</summary>
    public static string Anahtar(string ad) => Path.GetFileNameWithoutExtension(ad.Trim()).ToLowerInvariant();

    /// <summary>Profil seçimi için bilinen oyunlar: kütüphanedeki oyunlar, şu an algılananlar ve profili olanlar.</summary>
    static JsonArray Oyunlar(JsonObject profiller)
    {
        var l = new Dictionary<string, string>();
        foreach (var g in J.Dizi(Durum.Oyun()["games"]).OfType<JsonObject>()) if (J.S(g["name"]) is { Length: > 0 } ad) l.TryAdd(Anahtar(ad), Path.GetFileNameWithoutExtension(ad));
        lock (Kutuphane.Mutex)
            foreach (var a in Kutuphane.Katalog.Values)
                if (J.S(a["category"]) == "Oyun" && J.S(a["exe"]) is { Length: > 0 } exe) l.TryAdd(Anahtar(exe), J.S(a["name"]) ?? Path.GetFileNameWithoutExtension(exe));
        foreach (var (k, _) in profiller) l.TryAdd(k, k);
        return J.DiziYap(l.OrderBy(kv => kv.Value, StringComparer.CurrentCultureIgnoreCase).Select(kv => (JsonNode?)new JsonObject { ["key"] = kv.Key, ["name"] = kv.Value }));
    }

    public static JsonObject Anlik()
    {
        var ayar = Ayar();
        lock (Kilit)
            return new JsonObject
            {
                ["active"] = aktif, ["reason"] = neden, ["since"] = aktif ? baslangic : null, ["game"] = oyunAdi, ["profile"] = aktif ? profilAnahtar : null,
                ["note"] = not_, ["closed"] = kapatilan.Count, ["muted"] = susturulan.Count, ["settings"] = ayar, ["games"] = Oyunlar((JsonObject)ayar["profiles"]!),
            };
    }

    static readonly char[] YolKarakterleri = ['/', '\\', ':'];
    static bool AdGecerli(string s) => s.Length is > 0 and <= 80 && s.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or ' ' or '+');
    static JsonArray AdListesi(JsonNode? n, int sinir)
    {
        if (n is not JsonArray a || a.Count > sinir) throw new DeckHatasi("Uygulama listesi geçersiz");
        var l = new List<string>();
        foreach (var x in a)
        {
            var s = J.S(x) is { } m && m.IndexOfAny(YolKarakterleri) < 0 ? Anahtar(m) : null;
            if (s is null || !AdGecerli(s)) throw new DeckHatasi("Uygulama adı geçersiz");
            if (!l.Contains(s)) l.Add(s);
        }
        return J.DiziYap(l.Select(s => (JsonNode?)s));
    }

    static JsonObject ProfillerDogrula(JsonNode? n)
    {
        if (n is not JsonObject o || o.Count > 100) throw new DeckHatasi("Oyun profilleri geçersiz");
        var sonuc = new JsonObject();
        foreach (var (k, v) in o)
        {
            var anahtar = k.IndexOfAny(YolKarakterleri) < 0 ? Anahtar(k) : "";
            if (!AdGecerli(anahtar) || v is not JsonObject p) throw new DeckHatasi("Oyun profili geçersiz");
            var t = new JsonObject();
            foreach (var (pk, pv) in p)
            {
                if (ProfilAnahtarlari.Contains(pk) || pk == "muteOthers")
                {
                    if (pv is null) { if (pk != "muteOthers") t[pk] = null; continue; }
                    if (!J.Mantik(pv)) throw new DeckHatasi("Oyun profili seçimi geçersiz");
                    t[pk] = J.Dogru(pv);
                }
                else if (pk == "volume")
                {
                    if (pv is null) { t[pk] = null; continue; }
                    if (!J.Sayi(pv, out var s) || s is < 0 or > 100) throw new DeckHatasi("Ses seviyesi 0–100 arasında olmalı");
                    t[pk] = (int)Math.Round(s);
                }
                else if (pk == "allowAudio") t[pk] = AdListesi(pv, 40);
                else throw new DeckHatasi("Bilinmeyen oyun profili alanı");
            }
            sonuc[anahtar] = t;
        }
        return sonuc;
    }

    /// <summary>POST /api/game-mode: { active?, auto?, powerPlan?, ramTrim?, hidePanel?, closeApps?, closeList?, profiles? }</summary>
    public static JsonObject Degistir(JsonObject body)
    {
        var ayar = J.Nesne(Masaustu.Ayarlar()["gameMode"]); bool ayarDegisti = false;
        foreach (var (k, v) in body)
        {
            if (k == "active") continue;
            if (k == "closeList") ayar[k] = AdListesi(v, 40);
            else if (k == "profiles") ayar[k] = ProfillerDogrula(v);
            else if (!Anahtarlar.Contains(k) || !J.Mantik(v)) throw new DeckHatasi("Geçersiz oyun modu ayarı");
            else ayar[k] = J.Dogru(v);
            ayarDegisti = true;
        }
        if (ayarDegisti) { var m = Depo.Ana.Nesne("masaustu"); m["gameMode"] = ayar.DeepClone(); Depo.Ana.Kaydet("masaustu", m); }
        if (body.ContainsKey("active"))
        {
            if (!J.Mantik(body["active"])) throw new DeckHatasi("Geçersiz oyun modu seçimi");
            if (J.Dogru(body["active"])) { lock (Kilit) bastir = false; Ac("manual", Durum.Oyun()["game"] as JsonObject); }
            else { if (Durum.OyunAcik) lock (Kilit) bastir = true; Kapat(); }
        }
        return Anlik();
    }

    /// <summary>Kısayol tuşu: oyun modunu açar ya da kapatır.</summary>
    public static void Gecis() => Degistir(new JsonObject { ["active"] = !Aktif });

    static string? YuksekPlan(JsonArray planlar)
    {
        string[] sira = ["nihai", "ultimate", "en yüksek", "yüksek performans", "high performance"];
        foreach (var ad in sira)
            if (planlar.OfType<JsonObject>().FirstOrDefault(p => (J.S(p["name"]) ?? "").Contains(ad, StringComparison.OrdinalIgnoreCase)) is { } p) return J.S(p["id"]);
        return null;
    }

    /// <summary>Geri alınacakları diske yazar (çökme sonrası geri yükleme için).</summary>
    static void Sakla()
    {
        // Kilit altında yazılır: kapanış dosyayı sildikten sonra eski bilgi geri yazılamaz.
        lock (Kilit) if (aktif) Yaz(oncekiPlan, oncekiSes, kapatilan, susturulan);
    }

    static void Yaz(string? plan, int? ses, IEnumerable<string> yeniden, IEnumerable<string> sesAc)
    {
        try
        {
            Veri.Yaz(Dosya, new JsonObject
            {
                ["previousPlan"] = plan, ["previousVolume"] = ses,
                ["relaunch"] = J.DiziYap(yeniden.Select(s => (JsonNode?)s)), ["muted"] = J.DiziYap(sesAc.Select(s => (JsonNode?)s)),
            });
        }
        catch { }
    }

    static void NotEkle(string metin) { lock (Kilit) not_ = not_.Length == 0 ? metin : not_ + " · " + metin; }

    static void Ac(string sebep, JsonObject? oyun)
    {
        lock (Islem)
        {
            if (!Aktif) BekleyeniGeriYukle(); // önceki seferden kalan varsa üzerine yazılmasın
            AcIc(sebep, oyun);
        }
    }

    static void AcIc(string sebep, JsonObject? oyun)
    {
        var ayar = Ayar(); var profiller = (JsonObject)ayar["profiles"]!;
        var ad = J.S(oyun?["name"]); var anahtar = ad is null ? null : Anahtar(ad);
        var profil = anahtar is not null && profiller[anahtar] is JsonObject pr ? pr : null;
        bool Etkin(string k) => profil?[k] is JsonValue v && J.Mantik(v) ? J.Dogru(v) : J.Dogru(ayar[k]);
        var liste = Etkin("closeApps") ? J.Metinler(ayar["closeList"]).ToList() : [];
        double nesil;
        lock (Kilit)
        {
            if (aktif) { if (sebep == "manual") neden = "manual"; return; }
            aktif = true; neden = sebep; nesil = baslangic = J.Simdi(); oyunAdi = ad is null ? null : Path.GetFileNameWithoutExtension(ad);
            profilAnahtar = profil is null ? null : anahtar; oyunPid = J.Sayi(oyun?["pid"]) is { } pid ? (int)pid : null;
            oncekiPlan = null; oncekiSes = null; kapatilan.Clear(); susturulan.Clear(); gorulenOturum.Clear(); not_ = "";
            sustur = profil is not null && J.Dogru(profil["muteOthers"]);
            sesiKorunan = [.. J.Metinler(profil?["allowAudio"] ?? new JsonArray())];
            if (anahtar is not null) sesiKorunan.Add(anahtar);
            // Kapatılacak uygulama susturulmaz: Windows sessizliği hatırlar, yeniden açılınca sessiz kalırdı.
            sesiKorunan.UnionWith(liste);
        }
        if (profil is not null) NotEkle("Profil: " + (oyunAdi ?? anahtar));
        if (Etkin("powerPlan"))
        {
            try
            {
                var d = PcKontrol.GucPlanlari(null); var simdi = J.S(d["id"]); var hedef = YuksekPlan((JsonArray)d["plans"]!);
                if (hedef is null) NotEkle("Yüksek performans güç planı bulunamadı");
                else if (hedef != simdi)
                {
                    // Önce not düşülür, sonra değiştirilir: arada çökülürse de eski plan bilinir.
                    lock (Kilit) oncekiPlan = simdi;
                    Sakla();
                    var yeni = PcKontrol.GucPlanlari(hedef); Durum.Yaz("powerPlan", yeni.DeepClone());
                    NotEkle("Güç planı: " + J.S(yeni["name"]));
                }
                else NotEkle("Güç planı zaten yüksek performansta");
            }
            catch (Exception e) when (e is DeckHatasi or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception) { NotEkle("Güç planı değiştirilemedi"); }
        }
        if (Etkin("ramTrim") && AgTrafik.Kurulu)
            try { AgTrafik.Komut("ram-trim", ""); NotEkle("RAM boşaltıldı"); } catch { NotEkle("RAM boşaltılamadı"); }
        if (profil?["volume"] is JsonValue sv && J.Sayi(sv, out var seviye))
            try
            {
                var once = (int?)J.Sayi(Ses.Durum()["volume"]);
                lock (Kilit) oncekiSes = once;
                Sakla();
                Ses.Degistir(new JsonObject { ["key"] = "volume", ["value"] = seviye });
                NotEkle("Ses %" + (int)seviye);
            }
            catch { NotEkle("Ses seviyesi değiştirilemedi"); }
        if (sustur) SesleriKis();
        try { Cekmece.Esitle(); } catch { }
        // Uygulamaları kapatmak birkaç saniye sürebilir; istek beklemesin.
        if (liste.Count > 0)
            Dur.Is("oyun-modu-kapat", () =>
            {
                var yollar = UygulamalariKapat(liste, nesil);
                // Oyun modu bu arada kapandıysa kapatılanları hemen geri aç.
                if (!Aktif) YenidenBaslat(yollar);
                else if (yollar.Count > 0) NotEkle(yollar.Count + " uygulama kapatıldı");
            });
    }

    /// <summary>Oyun ve izin verilenler dışındaki uygulamaların sesini kapatır; yeni açılan ses oturumları da yakalanır.</summary>
    static void SesleriKis() { lock (Islem) SesleriKisIc(); }

    static void SesleriKisIc()
    {
        HashSet<string> koru; int? pid;
        lock (Kilit) { if (!aktif || !sustur) return; koru = sesiKorunan; pid = oyunPid; }
        try
        {
            List<string> yeni;
            lock (gorulenOturum) yeni = Ses.Sustur((p, ad) => p == pid || koru.Contains(ad), gorulenOturum);
            if (yeni.Count == 0) return;
            int toplam;
            lock (Kilit) { susturulan.AddRange(yeni); toplam = susturulan.Count; not_ = string.Join(" · ", not_.Split(" · ").Where(s => !s.EndsWith("sesi kapatıldı") && s.Length > 0).Append(toplam + " uygulamanın sesi kapatıldı")); }
            Sakla();
        }
        catch { }
    }

    static List<string> UygulamalariKapat(IEnumerable<string> adlar, double nesil)
    {
        var yollar = new List<string>(); var bekleyen = new List<Process>(); int oturum; int? oyun;
        bool Surer() { lock (Kilit) return aktif && baslangic == nesil; }
        lock (Kilit) oyun = oyunPid;
        using (var ben = Process.GetCurrentProcess()) oturum = ben.SessionId;
        foreach (var ad in adlar)
            foreach (var p in Process.GetProcessesByName(ad))
            {
                try
                {
                    if (p.Id == oyun || p.Id == Environment.ProcessId || p.SessionId != oturum) { p.Dispose(); continue; }
                    var exe = p.MainModule?.FileName;
                    if (exe is null || PcKontrol.KorunanMi(exe)) { p.Dispose(); continue; }
                    if (!yollar.Contains(exe, StringComparer.OrdinalIgnoreCase)) yollar.Add(exe);
                    bekleyen.Add(p);
                }
                catch { p.Dispose(); }
            }
        // Yeniden açılacaklar kapatmadan önce yazılır (kapatma sırasında çökme ya da bilgisayar kapanması).
        lock (Kilit)
        {
            if (!Surer()) { foreach (var p in bekleyen) p.Dispose(); return []; }
            kapatilan.AddRange(yollar);
        }
        Sakla();
        foreach (var p in bekleyen) try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
        // Önce normal kapatma; 5 sn içinde kapanmayan zorla kapatılır. Oyun modu bu arada kapandıysa zorlanmaz.
        var son = Environment.TickCount64 + 5000;
        foreach (var p in bekleyen)
            try { if (!p.WaitForExit((int)Math.Max(0, son - Environment.TickCount64)) && Surer()) p.Kill(); }
            catch { }
            finally { p.Dispose(); }
        return yollar;
    }

    static void YenidenBaslat(IEnumerable<string> yollar)
    {
        foreach (var yol in yollar)
            try
            {
                if (!File.Exists(yol) || PcKontrol.KorunanMi(yol)) continue;
                var ad = Path.GetFileNameWithoutExtension(yol); var calisiyor = Process.GetProcessesByName(ad); bool var_ = calisiyor.Length > 0;
                foreach (var p in calisiyor) p.Dispose();
                if (!var_) Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(yol) ?? "" })?.Dispose();
            }
            catch { }
    }

    static void Kapat() { lock (Islem) KapatIc(); }

    static void KapatIc()
    {
        string? plan; int? ses; List<string> yeniden, sesAc;
        lock (Kilit)
        {
            if (!aktif) return;
            aktif = false; neden = ""; oyunAdi = null; profilAnahtar = null; oyunPid = null; sustur = false; not_ = "";
            plan = oncekiPlan; oncekiPlan = null; ses = oncekiSes; oncekiSes = null;
            yeniden = [.. kapatilan]; kapatilan.Clear(); sesAc = [.. susturulan]; susturulan.Clear();
        }
        lock (gorulenOturum) gorulenOturum.Clear();
        GeriYukle(plan, ses, yeniden, sesAc);
        try { Cekmece.Esitle(); } catch { }
    }

    /// <summary>Geri alınamayan ayar dosyada kalır, sonraki açılışta (uygulama ya da oyun modu) yeniden denenir.</summary>
    internal static void GeriYukle(string? plan, int? ses, List<string> yeniden, List<string> sesAc)
    {
        (plan, ses, sesAc) = GeriAl(plan, ses, yeniden, sesAc);
        if (plan is not null || ses is not null || sesAc.Count > 0)
        {
            Yaz(plan, ses, [], sesAc);
            NotEkle("Geri alınamadı: " + string.Join(", ", new[] { plan is null ? null : "güç planı", ses is null ? null : "ses seviyesi", sesAc.Count == 0 ? null : "kısılan sesler" }.Where(x => x is not null)) + ". Sonraki açılışta yeniden denenir");
        }
        else try { File.Delete(Path.Combine(Veri.Klasor, Dosya)); } catch { }
    }

    /// <summary>Eski ayarları uygular; uygulanamayanları döndürür.</summary>
    internal static (string? Plan, int? Ses, List<string> SesAc) GeriAl(string? plan, int? ses, List<string> yeniden, List<string> sesAc)
    {
        if (plan is not null)
        {
            // Süreç başlatılmaz: uygulama kapanırken powercfg çalıştırılamaz, eski plan geri gelmezdi.
            if (PcKontrol.PlanaDon(plan)) plan = null;
            try { Durum.Yaz("powerPlan", PcKontrol.GucPlanlari(null)); } catch { }
        }
        if (ses is not null)
            try { Ses.Degistir(new JsonObject { ["key"] = "volume", ["value"] = ses.Value }); ses = null; } catch { }
        if (sesAc.Count > 0) try { Ses.SesAc(sesAc); sesAc = []; } catch { }
        if (yeniden.Count > 0) YenidenBaslat(yeniden);
        return (plan, ses, sesAc);
    }

    /// <summary>Önceki çalıştırmada (çökme, bilgisayarın kapanması) geri alınamayanları uygular.</summary>
    static void BekleyeniGeriYukle()
    {
        var eski = Veri.OkuNesne(Dosya);
        if (eski.Count > 0)
            GeriYukle(J.S(eski["previousPlan"]) is { Length: > 0 } p ? p : null, J.Sayi(eski["previousVolume"]) is { } v ? (int)v : null,
                [.. J.Metinler(eski["relaunch"] ?? new JsonArray())], [.. J.Metinler(eski["muted"] ?? new JsonArray())]);
    }

    /// <summary>Arka plan işi: oyun başlayınca/bitince otomatik açar/kapatır; çıkışta her şeyi geri yükler.</summary>
    public static void Isci()
    {
        // Önceki çalıştırmada oyun modundayken kapanmışsa geri alınacakları uygula.
        try { lock (Islem) if (!Aktif) BekleyeniGeriYukle(); } catch { }
        while (!Dur.Istendi)
        {
            try
            {
                var o = Durum.Oyun(); bool oyunda = J.Dogru(o["active"]);
                bool otomatik = J.Dogru(Ayar()["auto"]); string? nedenSimdi; bool b;
                lock (Kilit) { if (!oyunda) bastir = false; nedenSimdi = aktif ? neden : null; b = bastir; }
                if (oyunda && otomatik && !b && nedenSimdi is null) Ac("auto", o["game"] as JsonObject);
                else if (!oyunda && nedenSimdi == "auto") Kapat();
                else if (nedenSimdi is not null) SesleriKis();
            }
            catch { }
            if (Dur.Bekle(3)) break;
        }
        Kapat();
    }
}
