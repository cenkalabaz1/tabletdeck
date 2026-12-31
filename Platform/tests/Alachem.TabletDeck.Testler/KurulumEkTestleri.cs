using System.Text.Json.Nodes;
using Xunit;

namespace Alachem.TabletDeck.Testler;

public class KurulumEkTestleri
{
    [Fact]
    public void Cok_uzun_surum_numarasi_gerekli_uygulamalar_sayfasini_dusurmez()
    {
        Assert.Null(Kurulum.SurumDizisi("20260101123456.1")); Assert.Equal([123456789, 1, 0, 0, 0], Kurulum.SurumDizisi("123456789.1")!);
        Assert.Equal("unknown", (string?)Kurulum.WingetCoz("Spotify  Spotify.Spotify  20260101123456.1")["spotify"]!["status"]);
    }
}
