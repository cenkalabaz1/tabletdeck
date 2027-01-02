using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Alachem.TabletDeck;

/// <summary>Parola özeti ve kuralları. Biçimler (Python sürümüyle birebir, eski hesaplar aynı parolayla girer):
/// <c>scrypt:32768:8:1$tuz$hex</c> (asıl; tuz = 32 hex karakterin ASCII baytları, 64 bayt)
/// <c>scryptb:16384:8:1$tuzhex$hex</c> (eski Envanter/Kontrol; ham tuz baytları, 32 bayt)
/// <c>pbkdf2:sha256:N$tuz$hex</c> (eski Alacore). Eski biçimle girişte özet yenilenir.</summary>
public static partial class Parola
{
    public const string Yontem = "scrypt:32768:8:1";
    /// <summary>Uzunluğu kolay doldurulan parçalar (uygulama adları dahil). Bunlar çıkınca geriye 3 harf bile kalmıyorsa parola reddedilir; kurallar: denetim/STANDART.md S1, S2.</summary>
    static readonly string[] Kolay = ["missingbrick", "tabletdeck", "alachemin", "bricklab", "alachem", "qwertyuiop", "qwerty", "asdfghjkl", "asdfgh", "zxcvbnm", "password", "iloveyou", "welcome", "letmein", "football", "galatasaray", "fenerbahce", "besiktas", "trabzonspor", "parola", "sifre", "şifre", "merhaba", "istanbul", "ankara", "turkiye", "türkiye", "admin", "yonetici", "test", "deneme", "abcdefgh", "1234567890", "0987654321", "123456", "1234"];

    static string Hex(byte[] b) => Convert.ToHexStringLower(b);
    static string Ana(string parola, string tuz) => Hex(Scrypt.Turet(Encoding.UTF8.GetBytes(parola), Encoding.UTF8.GetBytes(tuz), 32768, 8, 1, 64));

    public static string Ozet(string parola)
    {
        var tuz = Hex(RandomNumberGenerator.GetBytes(16));
        return $"{Yontem}${tuz}${Ana(parola, tuz)}";
    }

    public static bool Dogru(string parola, string ozet)
    {
        var p = ozet.Split('$', 3);
        if (p.Length != 3) return false;
        var (yontem, tuz, beklenen) = (p[0], p[1], p[2]);
        if (parola.Length > 256) parola = parola[..256];
        string hesap;
        try
        {
            if (yontem == Yontem) hesap = Ana(parola, tuz);
            else if (yontem == "scryptb:16384:8:1")
                hesap = Hex(Scrypt.Turet(Encoding.UTF8.GetBytes(parola), Convert.FromHexString(tuz), 16384, 8, 1, 32));
            else if (Pbkdf2Re().Match(yontem) is { Success: true } m && int.Parse(m.Groups[1].Value) is > 0 and <= 2_000_000)
                hesap = Hex(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(parola), Encoding.UTF8.GetBytes(tuz), int.Parse(m.Groups[1].Value), HashAlgorithmName.SHA256, 32));
            else return false;
        }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(hesap), Encoding.ASCII.GetBytes(beklenen));
    }

    public static bool GuncelMi(string ozet) => ozet.StartsWith(Yontem + "$", StringComparison.Ordinal);

    /// <summary>Olmayan kullanıcıda da aynı süre harcansın (kullanıcı adı zamanlamadan anlaşılmasın).</summary>
    public static void YapayDogrulama(string parola) => Ana(parola.Length > 256 ? parola[..256] : parola, new string('0', 32));

    public static string KullaniciAdi(string? v)
    {
        var s = (v ?? "").Trim().ToLowerInvariant();
        if (!KullaniciRe().IsMatch(s))
            throw new KimlikHatasi("Kullanıcı adı 3–100 karakter olmalı; küçük harf, rakam ve . _ @ + - kullanın (Türkçe harf yok).");
        return s;
    }

    static bool KolayMi(string k) { var kalan = Kolay.Aggregate(k, (a, b) => a.Replace(b, "")); return kalan != k && kalan.Count(char.IsLetter) < 3; }

    public static string Kural(string? parola, string kullaniciAdi = "")
    {
        var p = parola ?? "";
        if (p.Length is < 15 or > 256) throw new KimlikHatasi("Parola 15–256 karakter olmalı.");
        var k = p.ToLowerInvariant();
        if (KolayMi(k) || (kullaniciAdi.Length > 0 && k.Contains(kullaniciAdi)) || p.Distinct().Count() < 5)
            throw new KimlikHatasi("Parola çok kolay tahmin edilir; kullanıcı adını içermesin, farklı karakterler kullanın.");
        return p;
    }

    /// <summary>Kontrol karakterlerini atar, kırpar, uzunluk denetler.</summary>
    public static string Metin(object? v, string ad, int enFazla, bool gerekli = true)
    {
        var s = KontrolRe().Replace(v?.ToString() ?? "", "").Trim();
        if (gerekli && s.Length == 0) throw new KimlikHatasi($"{ad} gerekli.");
        if (s.Length > enFazla) throw new KimlikHatasi($"{ad} en fazla {enFazla} karakter olabilir.");
        return s;
    }

    public static string Sha256Hex(string s) => Hex(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    [GeneratedRegex(@"^pbkdf2:sha256:(\d{1,7})$")] private static partial Regex Pbkdf2Re();
    [GeneratedRegex(@"^[a-z0-9_.@+-]{3,100}$")] private static partial Regex KullaniciRe();
    [GeneratedRegex(@"[\x00-\x1f\x7f]")] private static partial Regex KontrolRe();
}
