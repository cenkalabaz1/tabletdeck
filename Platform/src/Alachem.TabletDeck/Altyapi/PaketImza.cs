using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Alachem.TabletDeck.Imza;

/// <summary>PC paketinin imzası: ECDSA P-256, SHA-256, DER. İlk satır uygulamanın adıdır: başka uygulamanın paketi burada geçmez.
/// Sunucu yüklemede denetler, tools/tabletdeck-pc-kurulum/imzala imzalar; ikisi de bu dosyayı kullanır.</summary>
public static class PaketImza
{
    static readonly JsonSerializerOptions Duz = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    const string P256 = "1.2.840.10045.3.1.7";

    public static string Metin(string surum, string dosya, long boy, string sha256, string tarih, IReadOnlyList<string> notlar)
        => string.Join('\n', "TabletDeck-PC-1", surum, dosya, boy.ToString(CultureInfo.InvariantCulture), sha256, tarih, JsonSerializer.Serialize(notlar.ToArray(), Duz));

    public static byte[] Imzala(ECDsa ozel, string metin) => ozel.SignData(Encoding.UTF8.GetBytes(metin), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    /// <summary>Açık anahtar (SPKI, base64) P-256 değilse ya da okunamıyorsa null.</summary>
    public static ECDsa? Oku(string acikAnahtar)
    {
        if (acikAnahtar == "") return null;
        var k = ECDsa.Create();
        try { var b = Convert.FromBase64String(acikAnahtar); k.ImportSubjectPublicKeyInfo(b, out var n); if (n == b.Length && k.ExportParameters(false).Curve.Oid is { } o && (o.Value == P256 || o.FriendlyName is "nistP256" or "ECDSA_P256")) return k; }
        catch (Exception e) when (e is FormatException or CryptographicException) { }
        k.Dispose(); return null;
    }

    /// <summary>pc-acik.pem; yoksa ya da P-256 değilse null.</summary>
    public static ECDsa? DosyadanOku(string yol)
    {
        if (!File.Exists(yol)) return null;
        try { using var k = ECDsa.Create(); k.ImportFromPem(File.ReadAllText(yol)); return Oku(Convert.ToBase64String(k.ExportSubjectPublicKeyInfo())); }
        catch (Exception e) when (e is ArgumentException or CryptographicException) { return null; }
    }

    public static bool Dogru(ECDsa acik, string metin, byte[] imza)
    {
        try { return acik.VerifyData(Encoding.UTF8.GetBytes(metin), imza, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence); } catch (CryptographicException) { return false; }
    }
}
