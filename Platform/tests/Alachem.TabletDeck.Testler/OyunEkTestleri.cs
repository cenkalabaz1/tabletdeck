using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Alachem.TabletDeck.Testler;

/// <summary>Oyun modu geri dönüşü, program başlatma ve başlangıç kayıtları. Veritabanı istemez; güç planı, ses ve Run kaydı değiştirilmez.</summary>
public class OyunEkTestleri
{
    [Fact]
    public void Geri_alinamayan_guc_plani_unutulmaz()
    {
        var kalan = OyunModu.GeriAl("gecersiz-plan", null, [@"C:\yok\yok.exe"], []);
        Assert.Equal("gecersiz-plan", kalan.Plan); Assert.Null(kalan.Ses); Assert.Empty(kalan.SesAc);
        Assert.Null(OyunModu.GeriAl(null, null, [], []).Plan);
    }

    [Fact]
    public void Kaldirilmis_favori_secimi_engellemez()
    {
        const string id = "ek-test-kurulu";
        lock (Kutuphane.Mutex)
            try
            {
                Kutuphane.Katalog[id] = new JsonObject { ["id"] = id };
                Assert.Equal([id], Kutuphane.SecimAyikla(new JsonArray("ek-kalkmis", id, id), new JsonArray("ek-kalkmis"))!);
                Assert.Null(Kutuphane.SecimAyikla(new JsonArray("ek-kalkmis", id), []));
            }
            finally { Kutuphane.Katalog.Remove(id); }
    }

    [Fact]
    public void Kaldirilmis_program_acilmaz_ve_soylenir()
    {
        var lnk = Path.GetTempFileName(); const string id = "ek-test-kaldirilmis";
        try
        {
            lock (Kutuphane.Mutex) Kutuphane.Katalog[id] = new JsonObject { ["id"] = id, ["name"] = "Deneme", ["target"] = lnk, ["exe"] = @"C:\yok\yok.exe", ["kind"] = "shortcut" };
            Assert.Contains("Deneme", Assert.Throws<DeckHatasi>(() => Kutuphane.Baslat(id)).Message);
        }
        finally { lock (Kutuphane.Mutex) Kutuphane.Katalog.Remove(id); File.Delete(lnk); }
    }

    [Fact]
    public void Baslangic_kaydi_turuyle_tasinir_ve_yenisini_ezmez()
    {
        var ad = @"Software\AlachemTest-" + Guid.NewGuid().ToString("N");
        using var kok = Registry.CurrentUser.CreateSubKey(ad);
        try
        {
            using (var run = kok.CreateSubKey("Run")) run.SetValue("X", @"%ProgramFiles%\eski.exe", RegistryValueKind.ExpandString);
            Kutuphane.KayitTasi(kok, "Run", "Kapali", "X", true);
            using var r = kok.OpenSubKey("Run", true)!; using var k = kok.OpenSubKey("Kapali", true)!;
            Assert.Null(r.GetValue("X")); Assert.Equal(RegistryValueKind.ExpandString, k.GetValueKind("X"));
            r.SetValue("X", @"C:\yeni.exe");
            Kutuphane.KayitTasi(kok, "Kapali", "Run", "X", false);
            Assert.Equal(@"C:\yeni.exe", r.GetValue("X")); Assert.Null(k.GetValue("X"));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(ad, false); }
    }

    [Fact]
    public void Oturum_basi_acilistan_once_degil_ve_gecmiste()
    {
        var bas = Kapanis.OturumBasi();
        Assert.InRange(bas, J.Simdi() - Environment.TickCount64 / 1000.0 - 1, J.Simdi());
    }
}
