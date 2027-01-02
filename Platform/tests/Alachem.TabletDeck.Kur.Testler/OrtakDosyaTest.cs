using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Xunit;

/// <summary>KurOrtak.cs ve KaldirPenceresi.cs dört uygulamada aynı dosyadır (Alachemin ayrı depodadır, o yüzden özet yazılı). Bilerek değiştirdiysen: dosyayı dört uygulamaya kopyala, buradaki özeti dört testte yenile.</summary>
public class OrtakDosyaTest
{
    [Theory]
    [InlineData("KurOrtak.cs", "44b6aa22a286e86000437d61ec97bf8ecd1cc823a92af39c4261d083734c37f8")]
    [InlineData("KaldirPenceresi.cs", "a2c5bf6b79d9b19d32b08405149734ddda058943dc051adfaf9062fa5b285ee5")]
    public void Dort_uygulamada_ayni(string dosya, string ozet)
    {
        var k = AppContext.BaseDirectory; while (!Directory.Exists(Path.Combine(k, "src", "Alachem.TabletDeck.Kur"))) k = Path.GetDirectoryName(k)!;
        var ic = File.ReadAllText(Path.Combine(k, "src", "Alachem.TabletDeck.Kur", dosya), Encoding.Latin1).Replace("\r\n", "\n");
        Assert.Equal(ozet, Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(ic))), ignoreCase: true);
    }
}
