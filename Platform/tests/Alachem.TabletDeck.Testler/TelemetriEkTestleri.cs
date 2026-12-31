using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.Json.Nodes;
using Alachem.TabletDeck;
namespace Alachem.TabletDeck.Testler;
using Xunit;

/// <summary>Telemetri, depolama ve hava: veritabanı ve kullanıcı verisi istemeyen testler.</summary>
public class TelemetriEkTestleri
{
    [Fact]
    public void Ag_hizi_kart_takilip_cikinca_ne_sicrar_ne_eksiye_duser()
    {
        var eski = new Dictionary<string, (long A, long G)> { ["wifi"] = (1000, 100), ["usb"] = (9_000_000, 9_000_000), ["uyudu"] = (5000, 5000) };
        var yeni = new Dictionary<string, (long A, long G)> { ["wifi"] = (1500, 150), ["uyudu"] = (10, 10), ["yeni"] = (7_000_000, 7_000_000) };
        Assert.Equal((500, 50), Olcum.AgFarki(eski, yeni));
    }

    [Theory]
    [InlineData(71, "Intel(R) Wi-Fi 6E AX210 160MHz", true)]
    [InlineData(6, "Realtek USB GbE Family Controller #2", true)]
    [InlineData(71, "Intel(R) Wi-Fi 6E AX210 160MHz-QoS Packet Scheduler-0000", false)]
    [InlineData(53, "Tailscale Tunnel", false)]
    [InlineData(24, "Software Loopback Interface 1", false)]
    public void Ag_trafigi_bir_kez_sayilir(int tur, string aciklama, bool sayilir) =>
        Assert.Equal(sayilir, Olcum.AgSayilir((NetworkInterfaceType)tur, aciklama));

    [Fact]
    public void Islemci_yuku_tek_okumayla_butun_cekirdekler_icin_gelir()
    {
        Olcum.Islemci(); Thread.Sleep(300);
        var (toplam, cekirdekler) = Olcum.Islemci();
        Assert.InRange(toplam!.Value, 0, 100);
        Assert.Equal(Math.Min(64, Environment.ProcessorCount), cekirdekler.Count);
    }

    [Fact]
    public void Degismemis_dosya_silinebilir_degisen_silinemez()
    {
        var yol = Path.GetTempFileName();
        try
        {
            File.WriteAllText(yol, "x"); File.SetLastWriteTimeUtc(yol, new DateTime(2026, 5, 4, 3, 2, 1, DateTimeKind.Utc).AddTicks(1234567));
            var f = new FileInfo(yol); var satir = new JsonObject { ["size"] = f.Length, ["mtime"] = Dosya.MtimeNs(f) };
            Assert.True(Dosya.Ayni(f, satir));
            Assert.True(Dosya.Ayni(f, (JsonObject)JsonNode.Parse(satir.ToJsonString())!));   // scan.json'dan okununca da
            File.SetLastWriteTimeUtc(yol, f.LastWriteTimeUtc.AddTicks(1));
            Assert.False(Dosya.Ayni(new FileInfo(yol), satir));
        }
        finally { File.Delete(yol); }
    }

    [Fact]
    public void Klasor_baglantisi_taninir()
    {
        var kok = Directory.CreateTempSubdirectory("td-bag-").FullName; var hedef = Path.Combine(kok, "hedef"); var bag = Path.Combine(kok, "bag");
        Directory.CreateDirectory(hedef);
        try
        {
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{bag}\" \"{hedef}\"") { CreateNoWindow = true })!) p.WaitForExit();
            Assert.True(Dosya.Bag(bag)); Assert.False(Dosya.Bag(hedef)); Assert.False(Dosya.Bag(Path.Combine(kok, "yok")));
            Assert.True(Dosya.Bag(new DirectoryInfo(kok).GetDirectories("bag")[0]));
        }
        finally { if (Directory.Exists(bag)) Directory.Delete(bag); Directory.Delete(kok, true); }
    }

    [Fact]
    public void Hava_ag_yokken_yeni_veriyi_korur_eskiyi_gostermez()
    {
        JsonObject Veri(double saat) => new() { ["city"] = "Lefkoşa", ["temp"] = 20, ["updated"] = J.Simdi() - saat * 3600 };
        Assert.Equal(20, (int)Hava.Hatada(Veri(1), "Lefkoşa", "yok")["temp"]!);
        Assert.Equal("yok", (string?)Hava.Hatada(Veri(4), "Lefkoşa", "yok")["error"]);
        Assert.Equal("yok", (string?)Hava.Hatada(null, "Lefkoşa", "yok")["error"]);
    }
}
