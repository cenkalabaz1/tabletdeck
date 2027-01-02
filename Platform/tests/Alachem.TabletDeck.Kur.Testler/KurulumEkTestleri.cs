using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using KurOrtak;
using Microsoft.Win32;
using TabletDeckKur;
using Xunit;

namespace Alachem.TabletDeck.Kur.Testler;

/// <summary>Yarıda kesilme, çöken yeni sürüm, yazılamayan masaüstü ve bozuk kurulumu kaldırma. Program çalıştırılmaz.</summary>
public sealed class KurulumEkTestleri : IDisposable
{
    readonly string kok = Path.Combine(Path.GetTempPath(), "tabletdeck-kur-" + Guid.NewGuid().ToString("N")); readonly string kayit = @"Software\TabletDeckDeneme\" + Guid.NewGuid().ToString("N");
    readonly Yerler y; readonly List<string> acilan = []; int kapat; bool acilir = true;
    public KurulumEkTestleri() => y = new Yerler { Program = Path.Combine(kok, "Program"), Masaustu = Path.Combine(kok, "Masaustu"), Baslat = Path.Combine(kok, "Baslat"), Kayit = kayit + @"\Kaldir", Acilis = kayit + @"\Acilis" };
    public void Dispose() { Registry.CurrentUser.DeleteSubKeyTree(kayit, false); if (Directory.Exists(kok)) Directory.Delete(kok, true); }

    static Stream Zip(string surum) { var m = new MemoryStream(); using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) foreach (var ad in new[] { Yerler.ExeAdi, "kaldir.exe" }) { using var w = new StreamWriter(z.CreateEntry(ad).Open()); w.Write(surum); } m.Position = 0; return m; }
    Kurucu K(string surum) => new(y, Version.Parse(surum), () => Zip(surum), _ => { })
    {
        Calistir = (_, arg) => new(arg == "--check" ? 0 : kapat, arg == "--check" ? "ok TabletDeck " + surum + " · veri" : ""),
        Baslat = (exe, _) => { acilan.Add(File.ReadAllText(exe)); return null!; },
        Acildi = _ => acilir ? true : throw new KurHatasi("Yeni sürüm açılmadı."),
    };
    string Kurulu => File.ReadAllText(y.Exe); string Eski => y.Program + ".eski"; string Yarim => y.Program + ".yarim";
    string? KayitliSurum { get { using var k = Registry.CurrentUser.OpenSubKey(y.Kayit); return k?.GetValue("DisplayVersion") as string; } }

    [Fact]
    public void Yeni_surum_denenirken_kesilen_kurulumdan_sonra_saglam_surum_kaybolmaz()
    {
        K("1.0.1").Kur(false, false, false); Assert.False(File.Exists(Yarim));
        // Elektrik, yeni sürüm yerine konduktan sonra ama denenmeden kesildi
        Directory.Move(y.Program, Eski); Directory.CreateDirectory(y.Program); File.WriteAllText(y.Exe, "yarım"); File.WriteAllText(Yarim, "");
        acilir = false; Assert.Contains("Eski sürüm geri kondu", Assert.Throws<KurHatasi>(() => K("1.0.2").Kur(false, true, false)).Message);
        Assert.Equal("1.0.1", Kurulu); Assert.False(File.Exists(Yarim)); Assert.False(Directory.Exists(Eski));
    }

    [Fact]
    public void Secilen_klasor_kurali_ve_guncellemenin_yeri_bulmasi()
    {
        var dolu = Path.Combine(kok, "dolu", "TabletDeck"); Directory.CreateDirectory(dolu); File.WriteAllText(Path.Combine(dolu, "benim.txt"), "x");
        Assert.Contains("başka dosyalar", Assert.Throws<KurHatasi>(() => KlasorKurali.Uygula(Path.Combine(kok, "dolu"), Yerler.Uygulama)).Message); Assert.Throws<KurHatasi>(() => KlasorKurali.Uygula(@"\\sunucu\pay", Yerler.Uygulama));
        Assert.Equal(@"C:\TabletDeck", KlasorKurali.Uygula(@"C:\TabletDeck\", Yerler.Uygulama));
        var ilk = y.Program; y.Program = KlasorKurali.Uygula(Path.Combine(kok, "yeni yer"), Yerler.Uygulama); Assert.Equal(Path.Combine(kok, "yeni yer", "TabletDeck"), y.Program);
        K("1.0.1").Kur(false, false, false); Yerler Oku() => Yerler.Kayitli(new Yerler { Program = ilk, Kayit = y.Kayit }); Assert.Equal(y.Program, Oku().Program);
        K("1.0.1").Kaldir(); Assert.False(Directory.Exists(y.Program)); Assert.Equal(ilk, Oku().Program);
    }

    [Fact]
    public void Coken_yeni_surum_kuruldu_sayilmaz_eskisi_yeniden_acilir()
    {
        K("1.0.1").Kur(false, false, false); acilan.Clear(); kapat = 10; acilir = false;
        Assert.Contains("Eski sürüm geri kondu", Assert.Throws<KurHatasi>(() => K("1.0.2").Kur(false, true, false)).Message); Assert.Equal("1.0.1", Kurulu); Assert.Equal("1.0.1", KayitliSurum); Assert.Equal(["1.0.2", "1.0.1"], acilan);
    }

    [Fact]
    public void Masaustune_yazilamazsa_da_kurulum_tamamlanir()
    {
        Directory.CreateDirectory(kok); File.WriteAllText(y.Masaustu, "klasör değil"); K("1.0.1").Kur(true, false, false); Assert.Equal("1.0.1", KayitliSurum); Assert.False(Directory.Exists(Eski));
    }

    [Fact]
    public void Dosyasi_kullanimdaki_program_yarim_silinmez_sonra_kaldirilir()
    {
        K("1.0.1").Kur(false, false, false);
        using (File.Open(y.Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.Contains("Program silinmedi", Assert.Throws<KurHatasi>(() => K("1.0.1").Kaldir()).Message);
        Assert.True(File.Exists(Path.Combine(y.Program, Yerler.KaldirAdi))); Assert.True(File.Exists(Path.Combine(y.Baslat, Yerler.KisayolAdi))); Assert.Equal("1.0.1", KayitliSurum);
        kapat = unchecked((int)0x80008083); K("1.0.1").Kaldir(); Assert.False(Directory.Exists(y.Program)); Assert.False(Directory.Exists(y.Yeni)); Assert.Null(KayitliSurum);   // bozuk program da kaldırılır
    }

    [Fact]
    public void Eski_yerden_tasima_acilis_kaydi_ve_kisayol_yeni_yere_doner()
    {
        var yeni = y.Program; var eski = Path.Combine(kok, "Programs", "TabletDeck"); var sabit = Path.Combine(kok, "Sabit"); y.Program = eski; K("1.0.1").Kur(true, false, false);
        Directory.CreateDirectory(sabit); File.Copy(Path.Combine(y.Baslat, Yerler.KisayolAdi), Path.Combine(sabit, Yerler.KisayolAdi)); using (var k = Registry.CurrentUser.CreateSubKey(y.Acilis)) k.SetValue("TabletDeck", $"\"{y.Exe}\" --background"); File.WriteAllText(Path.Combine(kok, "Programs", "komsu.txt"), "x");
        void Bul() { y.Program = yeni; y.EskiProgram = eski; y.Tasinacak = null; y.Sabitler = [sabit]; Yerler.Kayitli(y); }
        string Hedef(string k) => Kisayol.Hedef(Path.Combine(k, Yerler.KisayolAdi)); string Kayit(string yol, string ad) { using var k = Registry.CurrentUser.OpenSubKey(yol); return (string)k!.GetValue(ad)!; }
        Bul(); Assert.Equal((yeni, eski), (y.Program, y.Tasinacak)); Assert.Equal("1.0.1", K("1.0.2").KuruluSurum?.ToString());
        // İzin verilmedi: açık program kapatılmaz. Yeni sürüm açılmadı: eskisi yeniden açılır
        acilan.Clear(); kapat = 10; var red = K("1.0.2"); red.IsAc = (_, _) => throw new AdimHatasi("Yönetici izni verilmedi. Hiçbir şey değişmedi."); red.Calistir = (_, _) => throw new InvalidOperationException(); Assert.Contains("izni verilmedi", Assert.Throws<KurHatasi>(() => red.Kur(false, true, false)).Message); Assert.Empty(acilan);
        acilir = false; Assert.Contains("Eski sürüm geri kondu", Assert.Throws<KurHatasi>(() => K("1.0.2").Kur(false, true, false)).Message); Assert.Equal(["1.0.2", "1.0.1"], acilan); Assert.False(Directory.Exists(yeni)); Assert.Equal(eski, Kayit(y.Kayit, "InstallLocation")); Assert.Equal(Path.Combine(eski, Yerler.ExeAdi), Hedef(sabit), true);
        acilir = true; K("1.0.2").Kur(false, true, false); Assert.Equal("1.0.2", Kurulu); Assert.False(Directory.Exists(eski)); Assert.True(File.Exists(Path.Combine(kok, "Programs", "komsu.txt")));
        foreach (var k in new[] { y.Masaustu, y.Baslat, sabit }) Assert.Equal(y.Exe, Hedef(k), true); Assert.Equal(yeni, Kayit(y.Kayit, "InstallLocation")); Assert.Contains(yeni, Kayit(y.Kayit, "UninstallString")); Assert.Equal($"\"{y.Exe}\" --background", Kayit(y.Acilis, "TabletDeck"));
        // Kullanıcının kendi seçtiği klasör taşınmaz
        var secilen = Path.Combine(kok, "D", "TabletDeck"); y.Program = secilen; K("1.0.2").Kur(false, false, false); Directory.Delete(yeni, true); Bul(); Assert.Equal((secilen, null), (y.Program, y.Tasinacak));
    }

    [Fact]
    public void Veri_ancak_istenirse_ve_yalniz_Deck_klasoru_silinir()
    {
        y.VeriUstu = Path.Combine(kok, "Yerel"); string V(string ad) => Path.Combine(y.VeriUstu, "Alachem", ad, "x");
        foreach (var ad in new[] { "Deck", "Deck\\gizli", "PostgreSQL", "BrickLab", "Yedek" }) { Directory.CreateDirectory(Path.GetDirectoryName(V(ad))!); File.WriteAllText(V(ad), "x"); }
        K("1.0.1").Kur(false, false, false); K("1.0.1").Kaldir(); Assert.True(File.Exists(V("Deck\\gizli")));
        K("1.0.1").Kur(false, false, false); K("1.0.1").Kaldir(veriDe: true); Assert.False(Directory.Exists(y.Veri)); foreach (var ad in new[] { "PostgreSQL", "BrickLab", "Yedek" }) Assert.True(File.Exists(V(ad)));
    }

    /// Gerçek göreve ve Program Files'a dokunulmaz: klasör geçici, komutlar yalnız kaydedilir
    string Izleyici(bool komsu) { var k = Path.Combine(kok, "Alachem", "AgIzleyici"); Directory.CreateDirectory(Path.Combine(k, "alt")); File.WriteAllText(Path.Combine(k, "Alachem.AgIzleyici.exe"), "x"); if (komsu) Directory.CreateDirectory(Path.Combine(kok, "Alachem", "Baska")); return k; }

    [Theory] [InlineData(true)] [InlineData(false)]
    public void Ag_izleyici_gorevi_engelleri_ve_klasoruyle_kalkar(bool komsu)
    {
        var k = Izleyici(komsu); var c = new List<string>(); int Calistir(string e, string a) { c.Add(Path.GetFileName(e) + " " + a); Assert.True(Path.IsPathRooted(e)); return 0; }
        AgIzleyici.Kaldir(k, Calistir); const string g = "/tn \"ALACHEM ag izleyici\""; Assert.Equal(["schtasks.exe /query " + g, "schtasks.exe /end " + g, "schtasks.exe /delete /f " + g, "Alachem.AgIzleyici.exe --temizle"], c);
        Assert.False(Directory.Exists(k)); Assert.Equal(komsu, Directory.Exists(Path.Combine(kok, "Alachem")));
        // Kurulu değil: yalnız görev sorulur
        c.Clear(); AgIzleyici.Kaldir(k, (e, a) => { c.Add(a); return 1; }); Assert.Single(c);
    }

    [Fact]
    public void Ag_izleyicinin_bir_adimi_olmazsa_digerleri_yapilir_baglantiya_girilmez()
    {
        var k = Izleyici(false); var ileti = Assert.Throws<AdimHatasi>(() => AgIzleyici.Kaldir(k, (_, a) => a.StartsWith("/delete") || a == "--temizle" ? 1 : 0)).Message; Assert.Contains("görev", ileti); Assert.Contains("engel", ileti); Assert.False(Directory.Exists(k));
        k = Izleyici(false); var gercek = Path.Combine(kok, "gercek"); Directory.Move(k, gercek); using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{k}\" \"{gercek}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!) p.WaitForExit();
        Assert.Contains("bağlantı", Assert.Throws<AdimHatasi>(() => AgIzleyici.Kaldir(k, (_, _) => throw new InvalidOperationException())).Message); Assert.True(File.Exists(Path.Combine(gercek, "Alachem.AgIzleyici.exe"))); Directory.Delete(k);
    }

    sealed class SahteIs(Action ek) : IProgramIsi { public void KaldirEki() => ek(); public void Dispose() { } public void Hazirla() { } public void Degistir() { } public void Onayla() { } public void GeriAl() { } public void Kaldir() { } public void ParcaKoy(int no, Stream k) { } public void ParcaSil(string? g) { } }

    [Theory] [InlineData(0, "Ağ izleyici de kaldırıldı.")] [InlineData(1, "Ağ izleyici kaldırılamadı: olmadı")] [InlineData(2, "Ağ izleyici kaldırılamadı: Yönetici izni verilmedi.")] [InlineData(3, "")]
    public void Ag_izleyici_kalkmasa_da_program_kaldirilir(int durum, string beklenen)
    {
        K("1.0.1").Kur(false, false, false); y.Izleyici = durum == 3 ? Path.Combine(kok, "yok") : Izleyici(false); var k = K("1.0.1");
        k.YoneticiAc = () => durum == 2 ? throw new AdimHatasi("Yönetici izni verilmedi. Hiçbir şey değişmedi.") : new SahteIs(() => { if (durum == 3) throw new InvalidOperationException(); if (durum == 1) throw new AdimHatasi("olmadı"); });
        Assert.Equal(beklenen, k.Kaldir()); Assert.False(Directory.Exists(y.Program)); Assert.Null(KayitliSurum);
    }
}
