namespace Alachem.TabletDeck;

/// <summary>Kullanıcıya gösterilebilecek hata (doğrulama, kural) → HTTP 400.</summary>
public class KimlikHatasi(string mesaj) : Exception(mesaj);

/// <summary>Oturum yok (401, mesaj "Oturum…" ile başlar) ya da yetki yok (403).</summary>
public class Yetkisiz(string mesaj) : KimlikHatasi(mesaj)
{
    public bool OturumYok => Message.StartsWith("Oturum", StringComparison.Ordinal);
}

/// <summary>Kayıt siz bakarken değişti (iyimser eşzamanlılık) → HTTP 409.</summary>
public class Cakisma(string mesaj) : KimlikHatasi(mesaj);
