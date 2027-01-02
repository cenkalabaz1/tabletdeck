using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Microsoft.Win32;
using TabletDeckKur;
using Xunit;

namespace Alachem.TabletDeck.Kur.Testler;

/// <summary>Kurma, üstüne kurma, geri dönüş ve kaldırma. Program çalıştırılmaz: --check, --kapat ve açılış sahtedir.</summary>
public sealed class KurucuTestleri : IDisposable
{
    readonly string kok = Path.Combine(Path.GetTempPath(), "tabletdeck-kur-" + Guid.NewGuid().ToString("N")); readonly string kayit = @"Software\TabletDeckDeneme\" + Guid.NewGuid().ToString("N");
    readonly Yerler y; readonly List<string> cagri = []; int kapat, check; bool acilir = true; string? checkSurum;
    public KurucuTestleri() => y = new Yerler { Program = Path.Combine(kok, "Program"), Masaustu = Path.Combine(kok, "Masaustu"), Baslat = Path.Combine(kok, "Baslat"), Kayit = kayit + @"\Kaldir", Acilis = kayit + @"\Acilis" };
    public void Dispose() { Registry.CurrentUser.DeleteSubKeyTree(kayit, false); using (var k = Registry.CurrentUser.OpenSubKey(@"Software\TabletDeckDeneme")) if (k is { SubKeyCount: 0 }) Registry.CurrentUser.DeleteSubKey(@"Software\TabletDeckDeneme", false); if (Directory.Exists(kok)) Directory.Delete(kok, true); }

    static Stream Zip(params (string Ad, string Icerik)[] d) { var m = new MemoryStream(); using (var z = new ZipArchive(m, ZipArchiveMode.Create, true)) foreach (var (ad, i) in d) { using var w = new StreamWriter(z.CreateEntry(ad).Open()); w.Write(i); } m.Position = 0; return m; }
    Kurucu K(string surum, Func<Stream>? zip = null) => new(y, Version.Parse(surum), zip ?? (() => Zip((Yerler.ExeAdi, "program " + surum), ("kaldir.exe", "k"), ("helpers/A/a.exe", "a"), ($"yalniz-{surum}.txt", ""))), _ => { })
    {
        Calistir = (exe, arg) => { cagri.Add(arg + (exe.StartsWith(y.Yeni) ? " yeni" : "")); return new(arg switch { "--check" => check, _ => kapat }, arg == "--check" ? $"ok TabletDeck {checkSurum ?? surum} · veri" : ""); },
        Baslat = (exe, arka) => { cagri.Add("aç" + (arka ? " arka" : "") + " " + File.ReadAllText(exe)); return null!; },
        Acildi = _ => acilir,
    };
    string Kurulu => File.ReadAllText(y.Exe);
    string? Kayit(string yol, string ad) { using var k = Registry.CurrentUser.OpenSubKey(yol); return k?.GetValue(ad) as string; }

    [Fact]
    public void Ilk_kurulum_dosya_kisayol_ve_kayit()
    {
        K("1.0.1").Kur(true, false, false); Assert.Equal("program 1.0.1", Kurulu); Assert.True(File.Exists(Path.Combine(y.Program, "helpers", "A", "a.exe")));
        foreach (var k in new[] { y.Masaustu, y.Baslat }) Assert.Equal(y.Exe, Kisayol.Hedef(Path.Combine(k, Yerler.KisayolAdi)), true);
        Assert.Equal("1.0.1", Kayit(y.Kayit, "DisplayVersion")); Assert.EndsWith("kaldir.exe\" --kaldir", Kayit(y.Kayit, "UninstallString")); Assert.Null(Kayit(y.Acilis, "TabletDeck"));   // Windows'la açılma kendiliğinden açılmaz
        Assert.Equal(["--check yeni", "--kapat yeni", "aç program 1.0.1"], cagri); Assert.False(Directory.Exists(y.Yeni)); Assert.False(Directory.Exists(y.Program + ".eski"));
    }

    [Fact]
    public void Ustune_kurma_eski_dosya_birakmaz_acilis_kaydini_yeni_yere_cevirir()
    {
        K("1.0.1").Kur(true, false, false); using (var k = Registry.CurrentUser.CreateSubKey(y.Acilis)) k.SetValue("TabletDeck", @"""D:\eski yer\Alachem.TabletDeck.exe"" --background");
        kapat = 10; K("1.0.2").Kur(false, true, true); Assert.Equal("program 1.0.2", Kurulu); Assert.False(File.Exists(Path.Combine(y.Program, "yalniz-1.0.1.txt"))); Assert.Equal("1.0.2", Kayit(y.Kayit, "DisplayVersion"));
        Assert.Equal($"\"{y.Exe}\" --background", Kayit(y.Acilis, "TabletDeck")); Assert.Equal("aç arka program 1.0.2", cagri[^1]); Assert.True(File.Exists(Path.Combine(y.Masaustu, Yerler.KisayolAdi)));
        Assert.Contains("daha yeni", Assert.Throws<KurHatasi>(() => K("1.0.1").Kur(false, false, false)).Message); Assert.Equal("program 1.0.2", Kurulu);
    }

    [Fact]
    public void Yeni_surum_acilmazsa_eskisi_geri_gelir_ve_yeniden_acilir()
    {
        K("1.0.1").Kur(false, false, false); cagri.Clear(); kapat = 10; acilir = false; var k = K("1.0.2"); k.Baslat = (exe, _) => { cagri.Add(File.ReadAllText(exe)); return Olu(); };
        Assert.Contains("Eski sürüm geri kondu", Assert.Throws<KurHatasi>(() => k.Kur(false, true, false)).Message); Assert.Equal("program 1.0.1", Kurulu); Assert.Equal("1.0.1", Kayit(y.Kayit, "DisplayVersion")); Assert.Equal(["program 1.0.2", "program 1.0.1"], cagri.Where(c => c.StartsWith("program")));
        Assert.False(Directory.Exists(y.Yeni)); Assert.False(Directory.Exists(y.Program + ".eski"));
    }
    static Process Olu() { var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit 1") { UseShellExecute = false, CreateNoWindow = true })!; p.WaitForExit(); return p; }

    [Theory, InlineData(4, 0, null, "kapanmadı"), InlineData(0, 1, null, "çalışmadı"), InlineData(0, 0, "9.9.9", "çalışmadı")]
    public void Kapanmayan_ya_da_calismayan_surumde_hicbir_sey_degismez(int kapatKod, int checkKod, string? surum, string ileti)
    {
        K("1.0.1").Kur(false, false, false); cagri.Clear(); (kapat, check, checkSurum) = (kapatKod, checkKod, surum); var h = Assert.Throws<KurHatasi>(() => K("1.0.2").Kur(false, false, false)).Message;
        Assert.Contains(ileti, h); Assert.Contains("Hiçbir şey değişmedi", h); Assert.Equal("program 1.0.1", Kurulu); Assert.DoesNotContain(cagri, c => c.StartsWith("aç")); Assert.False(Directory.Exists(y.Yeni));
    }

    [Fact]
    public void Bozuk_paket_ve_klasor_disina_yazan_paket_reddedilir()
    {
        Assert.Throws<KurHatasi>(() => K("1.0.1", () => new MemoryStream(new byte[500])).Kur(false, false, false)); Assert.Throws<KurHatasi>(() => K("1.0.1", () => Zip(("../disari.txt", "x"))).Kur(false, false, false));
        Assert.False(File.Exists(Path.Combine(kok, "disari.txt"))); Assert.False(Directory.Exists(y.Program)); Assert.False(Directory.Exists(y.Yeni)); Assert.Null(Kayit(y.Kayit, "DisplayVersion"));
    }

    [Fact]
    public void Yarida_kesilmis_guncellemeden_sonra_eskisi_bulunur()
    {
        K("1.0.1").Kur(false, false, false); Directory.Move(y.Program, y.Program + ".eski"); Directory.CreateDirectory(y.Yeni); K("1.0.2").Kur(false, false, false); Assert.Equal("program 1.0.2", Kurulu); Assert.False(Directory.Exists(y.Program + ".eski"));
    }

    [Fact]
    public void Kaldirma_yalniz_kendi_izlerini_siler_veri_durur()
    {
        var veri = Path.Combine(kok, "Veri", "pairing.key"); Directory.CreateDirectory(Path.GetDirectoryName(veri)!); File.WriteAllText(veri, "a"); K("1.0.1").Kur(true, false, false);
        kapat = 4; Assert.Throws<KurHatasi>(() => K("1.0.1").Kaldir()); Assert.True(File.Exists(y.Exe)); kapat = 0;
        Kisayol.Yaz(Path.Combine(y.Masaustu, Yerler.KisayolAdi), Path.Combine(Environment.SystemDirectory, "cmd.exe")); using (var k = Registry.CurrentUser.CreateSubKey(y.Acilis)) { k.SetValue("TabletDeck", $"\"{y.Exe}\" --background"); k.SetValue("Baska", "x"); }
        K("1.0.1").Kaldir(); Assert.False(Directory.Exists(y.Program)); Assert.Null(Kayit(y.Kayit, "DisplayName")); Assert.Null(Kayit(y.Acilis, "TabletDeck")); Assert.Equal("x", Kayit(y.Acilis, "Baska")); Assert.False(File.Exists(Path.Combine(y.Baslat, Yerler.KisayolAdi))); Assert.True(File.Exists(Path.Combine(y.Masaustu, Yerler.KisayolAdi))); Assert.True(File.Exists(veri));
    }
}
