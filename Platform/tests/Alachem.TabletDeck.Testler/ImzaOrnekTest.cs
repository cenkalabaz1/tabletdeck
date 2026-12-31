using Alachem.TabletDeck.Imza;

// PC ve sunucu depolarında aynı dosya: imza metni ya da denetimi bir yanda değişirse burada kalır. Anahtar yalnız bu örnek içindir, özel yarısı saklanmadı.
public class ImzaOrnekTest
{
    const string Acik = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEhv3d+0NtpwAIiR/jSrNzjbs9ShA1M8GGH6+Sa8+uMQfbED1WLreJ8HwmE8+vNDwwkHpQCJa9V4GfsHzcNJIbyQ==";
    const string Imza = "MEQCIAO3MrtiZ48mL7G7xBclO6E8UDGean8ZKb2QBLkHkA5MAiAMJxcWzyXicNGXhxZcqT8+HNYmUgB9x9bo4+pY4u6Ijw==";

    [Fact] public void SabitOrnek()
    {
        var metin = PaketImza.Metin("1.0.1", "TabletDeck-Kur-1.0.1.exe", 12345, new string('0', 64), "2026-12-25", ["Örnek not"]);
        Assert.Equal("TabletDeck-PC-1\n1.0.1\nTabletDeck-Kur-1.0.1.exe\n12345\n" + new string('0', 64) + "\n2026-12-25\n[\"Örnek not\"]", metin);
        using var acik = PaketImza.Oku(Acik)!;
        Assert.True(PaketImza.Dogru(acik, metin, Convert.FromBase64String(Imza)));
        Assert.False(PaketImza.Dogru(acik, metin + " ", Convert.FromBase64String(Imza)));
    }
}
