using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Alachem.TabletDeck;
using Xunit;
using Xunit.Abstractions;
namespace Alachem.TabletDeck.Testler;

/// <summary>Tutamaç sayımı bütün süreci ölçer: aynı anda koşan veritabanı testlerinin bağlantıları sızıntı sanılmasın.</summary>
[Collection("yerel-ek")]
public class SesEkTestleri(ITestOutputHelper cikti)
{
    [Theory]
    [InlineData(0x80070490, "Bağlı ses çıkışı yok")]
    [InlineData(0x88890004, "Ses çıkışı çıkarıldı")]
    [InlineData(0x88890010, "Windows ses hizmeti çalışmıyor")]
    public void Aygit_hatasi_anlasilir_iletiye_doner(uint kod, string beklenen) =>
        Assert.Equal(beklenen, Ses.HataMetni(new COMException("Element not found.", unchecked((int)kod))));

    [Fact]
    public void Yanki_yalniz_hiz_degisince_yenilenir()
    {
        Assert.True(SesStudyosu.YankiYenilensin(true, 48000, 44100));
        Assert.True(SesStudyosu.YankiYenilensin(true, null, 48000));    // açılışta aygıt yoktu, sonra takıldı
        Assert.False(SesStudyosu.YankiYenilensin(true, 48000, 48000));
        Assert.False(SesStudyosu.YankiYenilensin(true, 48000, null));   // aygıt çıkarıldı
        Assert.False(SesStudyosu.YankiYenilensin(false, null, 48000));
    }

    /// <summary>Bilgisayarın sesini değiştirmez: sessize alma şimdiki değerine yeniden yazılır. Ses çıkışı olmayan makinede atlanır.</summary>
    [Fact]
    public void Degisiklik_canli_duruma_hemen_yansir()
    {
        JsonObject once; try { once = Ses.Durum(); } catch (DeckHatasi e) { cikti.WriteLine("atlandı: " + e.Message); return; }
        Durum.Yaz("audioControl", new JsonObject { ["volume"] = -1 });
        var yanit = Ses.Degistir(new JsonObject { ["key"] = "mute", ["value"] = J.Dogru(once["muted"]) });
        Assert.Equal(yanit.ToJsonString(), Durum.Kopya()["audioControl"]!.ToJsonString());
    }

    [Fact]
    public void Yoklama_tutamac_sizdirmaz()
    {
        try { Ses.Durum(); Ses.Mikser(); } catch (DeckHatasi e) { cikti.WriteLine("atlandı: " + e.Message); return; }
        static int Say() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); using var p = Process.GetCurrentProcess(); return p.HandleCount; }
        int bas = Say(); long durumMs = 0, mikserMs = 0;
        for (int i = 0; i < 15; i++)
        {
            var s = Stopwatch.StartNew(); Ses.Durum(); durumMs += s.ElapsedMilliseconds;
            s.Restart(); Ses.Mikser(); mikserMs += s.ElapsedMilliseconds;
        }
        int son = Say();
        cikti.WriteLine($"tutamaç {bas} → {son}; tur başına Durum {durumMs / 15} ms, Mikser {mikserMs / 15} ms");
        Assert.True(son - bas < 30, $"{bas} → {son}");
    }
}
