using System.Net;

namespace Alachem.TabletDeck;

/// <summary>Parola denemesi sırası dolu → HTTP 429.</summary>
public sealed class Yogun() : Exception("Şu an çok sayıda giriş deneniyor. Birkaç saniye sonra yeniden dene.");

/// <summary>Parola hesabı (scrypt, her biri yaklaşık 32 MB) için ortak kapı: aynı anda en çok 2 hesap, 20 bekleyen; fazlası Yogun.
/// Bir cihazın istekleri sırayla girer: denemeyi sayma, parola hesabı ve sonucu yazma tek kilit altındadır, aynı anda yollanan denemeler sınırı aşamaz.
/// Cihaz başına bekleyen de sınırlıdır; tek cihaz sırayı doldurup öbürlerini dışarıda bırakamaz. Sunucu tek süreçtir, kapı bellektedir.</summary>
public sealed class ParolaKapisi(int hesap = 2, int bekleyen = 20, int cihazBekleyen = 5)
{
    sealed class Cihaz { public readonly SemaphoreSlim Sira = new(1, 1); public int Kisi; }
    static readonly AsyncLocal<bool> Icerde = new();
    readonly SemaphoreSlim _hesap = new(hesap, hesap);
    readonly Dictionary<string, Cihaz> _cihazlar = [];
    readonly Lock _kilit = new();
    int _toplam;

    /// <summary>İşi sırası gelince çalıştırır. Kapının içinden yeniden çağrılırsa (kayıt, ardından giriş) beklemeden sürer.</summary>
    public async Task<T> GirAsync<T>(IPAddress? ip, Func<Task<T>> yap)
    {
        if (Icerde.Value) return await yap();
        var ad = ip?.ToString() ?? ""; Cihaz? c;
        lock (_kilit)
        {
            if (!_cihazlar.TryGetValue(ad, out c)) c = new();
            if (_toplam >= hesap + bekleyen || c.Kisi > cihazBekleyen) throw new Yogun();
            _cihazlar[ad] = c; _toplam++; c.Kisi++;
        }
        try
        {
            // Önce cihazın sırası: bekleyen istek hesap yerini ve veritabanı bağlantısını tutmaz
            await c.Sira.WaitAsync();
            try
            {
                await _hesap.WaitAsync();
                try { Icerde.Value = true; return await yap(); } finally { _hesap.Release(); }
            }
            finally { c.Sira.Release(); }
        }
        finally { lock (_kilit) { _toplam--; if (--c.Kisi == 0) _cihazlar.Remove(ad); } }
    }
}
