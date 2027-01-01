using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
    string Kurulu => File.ReadAllText(y.Exe);
    string? KayitliSurum { get { using var k = Registry.CurrentUser.OpenSubKey(y.Kayit); return k?.GetValue("DisplayVersion") as string; } }

    [Fact]
    public void Yeni_surum_denenirken_kesilen_kurulumdan_sonra_saglam_surum_kaybolmaz()
    {
        K("1.0.1").Kur(false, false, false); Assert.False(File.Exists(y.Yarim));
        // Elektrik, yeni sürüm yerine konduktan sonra ama denenmeden kesildi
        Directory.Move(y.Program, y.Eski); Directory.CreateDirectory(y.Program); File.WriteAllText(y.Exe, "yarım"); File.WriteAllText(y.Yarim, "");
        acilir = false; Assert.Contains("Eski sürüm geri kondu", Assert.Throws<KurHatasi>(() => K("1.0.2").Kur(false, true, false)).Message);
        Assert.Equal("1.0.1", Kurulu); Assert.False(File.Exists(y.Yarim)); Assert.False(Directory.Exists(y.Eski));
    }

    [Fact]
    public void Secilen_klasor_kurali_ve_guncellemenin_yeri_bulmasi()
    {
        var dolu = Path.Combine(kok, "dolu", "TabletDeck"); Directory.CreateDirectory(dolu); File.WriteAllText(Path.Combine(dolu, "benim.txt"), "x");
        Assert.Contains("başka dosyalar", Assert.Throws<KurHatasi>(() => KlasorKurali.Uygula(Path.Combine(kok, "dolu"), "TabletDeck", Yerler.ExeAdi)).Message); Assert.Throws<KurHatasi>(() => KlasorKurali.Uygula(@"\\sunucu\pay", "TabletDeck", Yerler.ExeAdi));
        Assert.Equal(@"C:\TabletDeck", KlasorKurali.Uygula(@"C:\TabletDeck\", "TabletDeck", Yerler.ExeAdi));
        var ilk = y.Program; y.Program = KlasorKurali.Uygula(Path.Combine(kok, "yeni yer"), "TabletDeck", Yerler.ExeAdi); Assert.Equal(Path.Combine(kok, "yeni yer", "TabletDeck"), y.Program);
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
        Directory.CreateDirectory(kok); File.WriteAllText(y.Masaustu, "klasör değil"); K("1.0.1").Kur(true, false, false); Assert.Equal("1.0.1", KayitliSurum); Assert.False(Directory.Exists(y.Eski));
    }

    [Fact]
    public void Dosyasi_kullanimdaki_program_yarim_silinmez_sonra_kaldirilir()
    {
        K("1.0.1").Kur(false, false, false);
        using (File.Open(y.Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.Contains("Program silinmedi", Assert.Throws<KurHatasi>(() => K("1.0.1").Kaldir()).Message);
        Assert.True(File.Exists(Path.Combine(y.Program, Yerler.KaldirAdi))); Assert.True(File.Exists(Path.Combine(y.Baslat, Yerler.KisayolAdi))); Assert.Equal("1.0.1", KayitliSurum);
        kapat = unchecked((int)0x80008083); K("1.0.1").Kaldir(); Assert.False(Directory.Exists(y.Program)); Assert.False(Directory.Exists(y.Yeni)); Assert.Null(KayitliSurum);   // bozuk program da kaldırılır
    }
}
