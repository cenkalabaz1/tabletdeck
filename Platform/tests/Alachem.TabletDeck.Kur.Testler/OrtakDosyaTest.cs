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
    [InlineData("KaldirPenceresi.cs", "a4037148558b104a8c7f2c43990aa816f30b99db131d0e883cbac0c25172fec7")]
    public void Dort_uygulamada_ayni(string dosya, string ozet)
    {
        var k = AppContext.BaseDirectory; while (!Directory.Exists(Path.Combine(k, "src", "Alachem.TabletDeck.Kur"))) k = Path.GetDirectoryName(k)!;
        var ic = File.ReadAllText(Path.Combine(k, "src", "Alachem.TabletDeck.Kur", dosya), Encoding.Latin1).Replace("\r\n", "\n");
        Assert.Equal(ozet, Convert.ToHexString(SHA256.HashData(Encoding.Latin1.GetBytes(ic))), ignoreCase: true);
    }
}
