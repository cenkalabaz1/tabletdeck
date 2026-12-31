using System.Text.Json.Nodes;
using Alachem.TabletDeck;
namespace Alachem.TabletDeck.Testler;
using Xunit;

public class SesStudyosuTestleri
{
    [Fact]
    public void Egri_bant_sayisi_degisince_korunur()
    {
        var g10 = new double[] { 6, 5, 3, 1, 0, 0, 0, 0, 0, 0 };
        var g31 = SesStudyosu.Yeniden(SesStudyosu.F10, g10, SesStudyosu.F31);
        Assert.Equal(31, g31.Length);
        Assert.Equal(6, g31[0]);                          // 20 Hz: uçta sabit
        Assert.Equal(0, g31[^1]);                         // 20 kHz
        var g125 = g31[Array.IndexOf(SesStudyosu.F31, 125.0)];
        Assert.Equal(3, g125, 3);                         // ortak frekansta aynı değer
        var geri = SesStudyosu.Yeniden(SesStudyosu.F31, g31, SesStudyosu.F10);
        for (int i = 0; i < 10; i++) Assert.Equal(g10[i], geri[i], 1);
    }

    [Fact]
    public void Motor_metni_equalizer_apo_bicimi()
    {
        var d = new JsonObject
        {
            ["power"] = true, ["bandCount"] = 10, ["gains"] = new JsonArray(4, 0, 0, 0, 0, 0, 0, 0, 0, -2),
            ["effects"] = new JsonObject { ["bass"] = 5, ["clarity"] = 0, ["width"] = 5, ["boost"] = 0, ["ambience"] = 0 },
        };
        var m = SesStudyosu.MotorMetni(d);
        Assert.Contains("Preamp: -", m);
        Assert.Contains("GraphicEQ: 31.25 4; 62.5 0;", m);
        Assert.Contains("16000 -2", m);
        Assert.Contains("Filter: ON LSC Fc 105 Hz Gain 4 dB Q 0.7", m);
        Assert.Contains("Copy: L=1.2*L+-0.2*R R=1.2*R+-0.2*L", m);
        Assert.DoesNotContain("HSC", m);                  // netlik 0 → filtre yok
        d["power"] = false;
        Assert.DoesNotContain("GraphicEQ", SesStudyosu.MotorMetni(d));
    }
}

public class SesStudyosuEfektTestleri
{
    [Fact]
    public void Ortam_wav_gecerli_ve_dogrudan_ses_basta()
    {
        var b = SesStudyosu.OrtamWav(48000, 5);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal(3, BitConverter.ToInt16(b, 20));          // IEEE float
        Assert.Equal(2, BitConverter.ToInt16(b, 22));          // stereo
        Assert.Equal(48000, BitConverter.ToInt32(b, 24));
        Assert.Equal(1f, BitConverter.ToSingle(b, 44), 3);     // doğrudan ses
    }

    [Fact]
    public void Efektler_filtreye_donusur()
    {
        var d = new System.Text.Json.Nodes.JsonObject
        {
            ["power"] = true, ["bandCount"] = 10, ["gains"] = new System.Text.Json.Nodes.JsonArray(0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
            ["effects"] = new System.Text.Json.Nodes.JsonObject { ["clarity"] = 5, ["ambience"] = 4, ["width"] = 0, ["boost"] = 4, ["bass"] = 0 },
        };
        var m = SesStudyosu.MotorMetni(d, 48000);
        Assert.Contains("Filter: ON HSC Fc 3500 Hz Gain 3 dB", m);
        Assert.Contains("Filter: ON LSC Fc 80 Hz Gain 2.2 dB", m);
        Assert.Contains("Convolution: alachem-ortam-48000.wav", m);
        Assert.DoesNotContain("Convolution", SesStudyosu.MotorMetni(d));   // örnekleme hızı bilinmiyorsa yankı yok
    }
}
