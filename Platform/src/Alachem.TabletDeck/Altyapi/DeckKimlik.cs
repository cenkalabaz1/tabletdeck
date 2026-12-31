using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Npgsql;

namespace Alachem.TabletDeck;

/// <summary>Oturumdaki hesap.</summary>
public sealed record Hesap(long Id, string KullaniciAdi, string Ad, string Duzey)
{
    public bool Yonetici => Duzey == "yonetici";
    /// <summary>"Girişi hatırla" ile açılmış (30 günlük) oturum. Değilse arayüz, uygulama penceresi yeniden açıldığında oturumu kapatıp parola ister.</summary>
    public bool Hatirlanan { get; init; }
    public void YoneticiGerek() { if (!Yonetici) throw new Yetkisiz("Bu işlem için yönetici olmanız gerekiyor."); }
    public Dictionary<string, object?> Sozluk() => new()
    {
        ["id"] = Id, ["username"] = KullaniciAdi, ["name"] = Ad, ["level"] = Duzey, ["admin"] = Yonetici, ["remembered"] = Hatirlanan,
    };
}

/// <summary>TabletDeck'in kendi hesap sistemi (kendi veritabanında, `kimlik` şeması). Hesap isteğe bağlıdır, panel misafir olarak da kullanılır.
/// İlk hesap yönetici olur; sonrakiler onaysız, hemen kullanıcı olarak açılır; en az bir etkin yönetici kalır; oturum anahtarının yalnız
/// sha256 özeti tutulur (12 saat mutlak, 2 saat boşta; "girişi hatırla" seçilirse 30 gün, boşta sınırı yok); hatalı giriş kullanıcı başına 15 dk'da 5, IP başına 30.</summary>
public sealed class DeckKimlik(Veritabani veritabani, string yasalSurum) : IDisposable
{
    public void Dispose() => veritabani.Dispose();
    /// <summary>Oturum çerezinin adı: değişirse açık oturumlar düşer.</summary>
    public const string Cerez = "tabletdeck_oturum";
    public static readonly TimeSpan OturumSure = TimeSpan.FromHours(12), BostaSure = TimeSpan.FromHours(2), HatirlaSure = TimeSpan.FromDays(30), DenemePencere = TimeSpan.FromMinutes(15);
    const int DenemeKullanici = 5, DenemeIp = 30;
    /// <summary>Etkin oturum koşulu (o = kimlik.oturumlar). Hatırlanan oturum ömrü 12 saatten uzun olandır; ona boşta sınırı uygulanmaz.
    /// Parametreler: $B = boşta süresi, $O = normal oturum süresi.</summary>
    static string Etkin(string o, int b, int s) => $"{o}kapatildi IS NULL AND {o}bitis > now() AND ({o}son_kullanim > now() - ${b} OR {o}bitis - {o}acilis > ${s})";

    /// <summary>Yasal metin sürümü (KVKK aydınlatma + kullanım koşulları): kayıtta bu sürümün onayı istenir ve denetime yazılır.</summary>
    public string YasalSurum { get; } = yasalSurum;

    /// <summary>Parola hesaplayan işler (giriş, kayıt, parola değiştirme, hesap kapatma) buradan sırayla geçer: aynı anda yollanan denemeler,
    /// farklı cihazlardan gelse de, hesap başına sınırı aşamaz.</summary>
    readonly ParolaKapisi kapi = new(hesap: 1);
    public Task<T> KapidaAsync<T>(IPAddress? ip, Func<Task<T>> yap) => kapi.GirAsync(ip, yap);

    public Task<NpgsqlConnection> AcAsync() => veritabani.AcAsync();

    /// <summary>Hesap açan, kapatan işlemleri sıraya sokar: iki yönetici aynı anda birbirini ya da kendini kapatıp uygulamayı yöneticisiz bırakamaz.</summary>
    static Task HesaplariKilitleAsync(NpgsqlConnection c) => c.CalistirAsync("LOCK TABLE kimlik.hesaplar IN SHARE ROW EXCLUSIVE MODE");

    public static Task DenetimAsync(NpgsqlConnection c, long? hesapId, string olay, string? hedef = null, object? ayrinti = null, IPAddress? ip = null) =>
        c.CalistirAsync("INSERT INTO kimlik.denetim(hesap_id, olay, hedef, ayrinti, ip) VALUES ($1,$2,$3,$4,$5)",
                        hesapId, olay, hedef, Db.Jsonb(ayrinti ?? new { }), ip);

    public async Task DenetimAsync(long? hesapId, string olay, string? hedef = null, object? ayrinti = null, IPAddress? ip = null)
    {
        await using var c = await AcAsync();
        await DenetimAsync(c, hesapId, olay, hedef, ayrinti, ip);
    }

    public async Task<bool> HesapVarMiAsync()
    {
        await using var c = await AcAsync();
        return await c.VarMiAsync("SELECT 1 FROM kimlik.hesaplar WHERE duzey='yonetici' AND durum='etkin' LIMIT 1");
    }

    // ---------------------------------------------------------------- kayıt
    public sealed record KayitSonucu(long Id, string Durum, bool IlkHesap);

    public Task<KayitSonucu> KayitAsync(string? kullaniciAdi, string? ad, string? parola, string? eposta = null, string? telefon = null, IPAddress? ip = null) =>
        KapidaAsync(ip, () => KayitIcAsync(kullaniciAdi, ad, parola, eposta, telefon, ip));

    async Task<KayitSonucu> KayitIcAsync(string? kullaniciAdi, string? ad, string? parola, string? eposta, string? telefon, IPAddress? ip)
    {
        var k = Parola.KullaniciAdi(kullaniciAdi); var p = Parola.Kural(parola, k);
        var adS = Parola.Metin(ad, "Ad soyad", 100);
        var e = Parola.Metin(eposta, "E-posta", 200, false); var t = Parola.Metin(telefon, "Telefon", 40, false);
        var ozet = Parola.Ozet(p);   // yavaş iş: tablo kilitlenmeden önce
        await using var c = await AcAsync(); await using var tx = await c.BeginTransactionAsync();
        await HesaplariKilitleAsync(c);
        var ilk = !await c.VarMiAsync("SELECT 1 FROM kimlik.hesaplar WHERE duzey='yonetici' AND durum='etkin'");
        if (await c.VarMiAsync("SELECT 1 FROM kimlik.hesaplar WHERE kullanici_adi=$1", k)) throw new KimlikHatasi("Bu kullanıcı adı alınmış.");
        // Yönetici onayı yok: her kayıt hemen açılır (ilk hesap yönetici, sonrakiler kullanıcı). Toplu kayda karşı saatte en çok 20 yeni hesap.
        if (!ilk && await c.DegerAsync<long>("SELECT count(*) FROM kimlik.hesaplar WHERE olusturma > now() - interval '1 hour'") >= 20)
            throw new KimlikHatasi("Son bir saatte çok sayıda hesap açıldı; biraz sonra yeniden deneyin.");
        const string durum = "etkin";
        var id = await c.DegerAsync<long>("INSERT INTO kimlik.hesaplar(kullanici_adi, ad, eposta, telefon, parola_ozet, duzey, durum) VALUES ($1,$2,$3,$4,$5,$6,$7) RETURNING id",
                                          k, adS, e.Length > 0 ? e : null, t.Length > 0 ? t : null, ozet, ilk ? "yonetici" : "kullanici", durum);
        await DenetimAsync(c, id, ilk ? "ilk_hesap" : "kayit", "hesap:" + id, new { kullanici_adi = k }, ip);
        await tx.CommitAsync();
        return new(id, durum, ilk);
    }

    // ---------------------------------------------------------------- giriş / oturum
    const string HataliDeneme = "kimlik.giris_denemeleri WHERE NOT basarili AND zaman > now() - $1 AND ";

    Task<long> HataliSayAsync(NpgsqlConnection c, string kullaniciAdi) =>
        c.DegerAsync<long>("SELECT count(*) FROM " + HataliDeneme + "kullanici_adi=$2", DenemePencere, kullaniciAdi);

    public Task<string> GirisAsync(string? kullaniciAdi, string? parola, IPAddress? ip = null, string tarayici = "", bool hatirla = false) =>
        KapidaAsync(ip, () => GirisIcAsync(kullaniciAdi, parola, ip, tarayici, hatirla));

    async Task<string> GirisIcAsync(string? kullaniciAdi, string? parola, IPAddress? ip, string tarayici, bool hatirla)
    {
        var k = (kullaniciAdi ?? "").Trim().Trim('`', '\'', '"').Trim().ToLowerInvariant(); if (k.Length > 100) k = k[..100];
        parola ??= "";
        await using var c = await AcAsync();
        await c.CalistirAsync("DELETE FROM kimlik.giris_denemeleri WHERE zaman < now() - $1", TimeSpan.FromDays(1));
        var nK = await HataliSayAsync(c, k);
        var nIp = ip is null ? 0 : await c.DegerAsync<long>("SELECT count(*) FROM " + HataliDeneme + "ip=$2", DenemePencere, ip);
        if (nK >= DenemeKullanici || nIp >= DenemeIp)
        {
            // Kilit, penceredeki en eski hatalı denemeden 15 dk sonra açılır; saati de söylenir.
            var acilis = nK >= DenemeKullanici
                ? await c.DegerAsync<DateTime>("SELECT min(zaman) + $1 FROM " + HataliDeneme + "kullanici_adi=$2", DenemePencere, k)
                : await c.DegerAsync<DateTime>("SELECT min(zaman) + $1 FROM " + HataliDeneme + "ip=$2", DenemePencere, ip!);
            throw new Yetkisiz($"Çok sayıda hatalı deneme nedeniyle giriş 15 dakika kilitlendi; {acilis.ToLocalTime():HH:mm} sonrasında tekrar deneyin.");
        }
        var h = await c.SatirAsync("SELECT id, parola_ozet, durum FROM kimlik.hesaplar WHERE kullanici_adi=$1", k);
        bool dogru;
        if (h is not null) dogru = Parola.Dogru(parola, h.Metin("parola_ozet"));
        else { Parola.YapayDogrulama(parola); dogru = false; }
        var kalan = DenemeKullanici - (int)nK - 1;
        string? hata = !dogru
            ? kalan <= 0 ? "Kullanıcı adı veya parola hatalı. Giriş 15 dakika kilitlendi." : $"Kullanıcı adı veya parola hatalı. {kalan} deneme hakkınız kaldı."
            : h!.Metin("durum") == "etkin" ? null : "Hesabınız kapalı.";
        string anahtar = "";
        await using (var tx = await c.BeginTransactionAsync())
        {
            // Yalnız yanlış parola hatalı deneme sayılır; parolası doğru ama hesabı kapalı kişi kilitlenmez.
            await c.CalistirAsync("INSERT INTO kimlik.giris_denemeleri(kullanici_adi, ip, basarili) VALUES ($1,$2,$3)", k, ip, dogru);
            if (hata is null)
            {
                await c.CalistirAsync("DELETE FROM kimlik.giris_denemeleri WHERE NOT basarili AND kullanici_adi=$1", k);
                anahtar = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                await c.CalistirAsync("INSERT INTO kimlik.oturumlar(anahtar_ozet, hesap_id, bitis, ip, tarayici) VALUES ($1,$2, now() + $3, $4, $5)",
                                      Parola.Sha256Hex(anahtar), h!.Id(), hatirla ? HatirlaSure : OturumSure, ip, tarayici.Length > 300 ? tarayici[..300] : tarayici);
                await c.CalistirAsync("UPDATE kimlik.hesaplar SET son_giris=now() WHERE id=$1", h.Id());
                await DenetimAsync(c, h.Id(), "giris", null, hatirla ? new { hatirla = true } : null, ip);
            }
            await tx.CommitAsync();
        }
        if (hata is not null) throw new Yetkisiz(hata);
        return anahtar;
    }

    /// <summary>Oturum yoksa null (misafir).</summary>
    public async Task<Hesap?> OturumVarsaAsync(string? anahtar)
    {
        if (string.IsNullOrEmpty(anahtar) || anahtar.Length > 100) return null;
        await using var c = await AcAsync();
        var o = await c.SatirAsync("SELECT o.anahtar_ozet, h.id, h.kullanici_adi, h.ad, h.duzey, (o.son_kullanim < now() - interval '1 minute') eskimis, (o.bitis - o.acilis > $3) hatirlanan " +
                                   "FROM kimlik.oturumlar o JOIN kimlik.hesaplar h ON h.id=o.hesap_id WHERE o.anahtar_ozet=$1 AND " + Etkin("o.", 2, 3) +
                                   " AND h.durum='etkin'", Parola.Sha256Hex(anahtar), BostaSure, OturumSure);
        if (o is null) return null;
        if (o.Mantik("eskimis")) await c.CalistirAsync("UPDATE kimlik.oturumlar SET son_kullanim=now() WHERE anahtar_ozet=$1", o.Metin("anahtar_ozet"));
        return new Hesap(o.Id(), o.Metin("kullanici_adi"), o.Metin("ad"), o.Metin("duzey")) { Hatirlanan = o.Mantik("hatirlanan") };
    }

    public async Task<Hesap> OturumAsync(string? anahtar) => await OturumVarsaAsync(anahtar) ?? throw new Yetkisiz("Oturum açmanız gerekiyor.");

    public async Task CikisAsync(string? anahtar)
    {
        await using var c = await AcAsync();
        await c.CalistirAsync("UPDATE kimlik.oturumlar SET kapatildi=now() WHERE anahtar_ozet=$1 AND kapatildi IS NULL", Parola.Sha256Hex(anahtar ?? ""));
    }

    /// <summary>Açık oturumda parolayı yeniden sorar. Yanlışı giriş denemesi sayılır, sınır girişle aynıdır. Döner: doğrulanan özet.</summary>
    async Task<string> ParolaSorAsync(NpgsqlConnection c, Hesap h, string? parola, IPAddress? ip, string hata)
    {
        if (await HataliSayAsync(c, h.KullaniciAdi) >= DenemeKullanici) throw new Yetkisiz("Çok sayıda hatalı deneme yapıldı; 15 dakika sonra tekrar deneyin.");
        var oz = await c.DegerAsync<string>("SELECT parola_ozet FROM kimlik.hesaplar WHERE id=$1", h.Id);
        if (oz is not null && Parola.Dogru(parola ?? "", oz)) return oz;
        await c.CalistirAsync("INSERT INTO kimlik.giris_denemeleri(kullanici_adi, ip, basarili) VALUES ($1,$2,false)", h.KullaniciAdi, ip);
        throw new KimlikHatasi(hata);
    }

    static async Task OzetAyniMiAsync(NpgsqlConnection c, Hesap h, string oz)
    {
        if (await c.DegerAsync<string>("SELECT parola_ozet FROM kimlik.hesaplar WHERE id=$1 AND durum='etkin' FOR UPDATE", h.Id) != oz)
            throw new Cakisma("Hesap bu sırada değişti; yeniden deneyin.");
    }

    public Task ParolaDegistirAsync(Hesap h, string anahtar, string? eski, string? yeni, IPAddress? ip = null) =>
        KapidaAsync(ip, async () => { await ParolaDegistirIcAsync(h, anahtar, eski, yeni, ip); return true; });

    async Task ParolaDegistirIcAsync(Hesap h, string anahtar, string? eski, string? yeni, IPAddress? ip)
    {
        await using var c = await AcAsync();
        var oz = await ParolaSorAsync(c, h, eski, ip, "Mevcut parola hatalı.");
        var p = Parola.Kural(yeni, h.KullaniciAdi);
        var yeniOzet = Parola.Ozet(p);
        await using var tx = await c.BeginTransactionAsync();
        await OzetAyniMiAsync(c, h, oz);
        await c.CalistirAsync("UPDATE kimlik.hesaplar SET parola_ozet=$1, parola_degisim=now() WHERE id=$2", yeniOzet, h.Id);
        await c.CalistirAsync("UPDATE kimlik.oturumlar SET kapatildi=now() WHERE hesap_id=$1 AND kapatildi IS NULL AND anahtar_ozet<>$2", h.Id, Parola.Sha256Hex(anahtar));
        await DenetimAsync(c, h.Id, "parola_degisti", null, null, ip);
        await tx.CommitAsync();
    }

    // ---------------------------------------------------------------- kişisel bilgiler
    public async Task<Satir> ProfilAsync(Hesap h)
    {
        await using var c = await AcAsync();
        return (await c.SatirAsync("SELECT id, kullanici_adi, ad, eposta, telefon, duzey, profil, tercihler, olusturma, son_giris, parola_degisim FROM kimlik.hesaplar WHERE id=$1", h.Id))!;
    }

    public async Task ProfilKaydetAsync(Hesap h, JsonObject g, IPAddress? ip = null)
    {
        var ad = Parola.Metin(g.S("name") ?? h.Ad, "Ad soyad", 100);
        var e = Parola.Metin(g.S("email"), "E-posta", 200, false); var t = Parola.Metin(g.S("phone"), "Telefon", 40, false);
        var profil = g["profile"] as JsonObject ?? []; var tercih = g["preferences"] as JsonObject ?? [];
        if (profil.ToJsonString().Length > 16_000 || tercih.ToJsonString().Length > 8_000) throw new KimlikHatasi("Kişisel bilgiler çok uzun.");
        foreach (var (anahtar, deger) in profil)
            if (anahtar.Length > 40 || deger is not (null or JsonValue)) throw new KimlikHatasi("Kişisel bilgi alanı geçersiz.");
        await using var c = await AcAsync();
        await c.CalistirAsync("UPDATE kimlik.hesaplar SET ad=$1, eposta=$2, telefon=$3, profil=$4, tercihler=$5 WHERE id=$6",
                              ad, e.Length > 0 ? e : null, t.Length > 0 ? t : null, Db.Jsonb(profil.ToJsonString()), Db.Jsonb(tercih.ToJsonString()), h.Id);
        await DenetimAsync(c, h.Id, "profil_guncellendi", null, null, ip);
    }

    /// <summary>Kendi hesabını kapatma: kişisel bilgiler silinir, hesap kapanır (denetim kaydı kalır). Son yönetici kapatamaz.</summary>
    public Task HesabimiKapatAsync(Hesap h, string? parola, IPAddress? ip = null) =>
        KapidaAsync(ip, async () => { await HesabimiKapatIcAsync(h, parola, ip); return true; });

    async Task HesabimiKapatIcAsync(Hesap h, string? parola, IPAddress? ip)
    {
        await using var c = await AcAsync();
        var oz = await ParolaSorAsync(c, h, parola, ip, "Parola hatalı.");
        await using var tx = await c.BeginTransactionAsync();
        await HesaplariKilitleAsync(c);
        await OzetAyniMiAsync(c, h, oz);
        await SonYoneticiDenetle(c, h.Id);
        await c.CalistirAsync("UPDATE kimlik.hesaplar SET durum='kapali', eposta=NULL, telefon=NULL, profil='{}', tercihler='{}' WHERE id=$1", h.Id);
        await c.CalistirAsync("UPDATE kimlik.oturumlar SET kapatildi=now() WHERE hesap_id=$1 AND kapatildi IS NULL", h.Id);
        await DenetimAsync(c, h.Id, "hesap_kapatildi", "hesap:" + h.Id, new { kendisi = true }, ip);
        await tx.CommitAsync();
    }

    static async Task SonYoneticiDenetle(NpgsqlConnection c, long id)
    {
        if (await c.VarMiAsync("SELECT 1 FROM kimlik.hesaplar WHERE id=$1 AND duzey='yonetici' AND durum='etkin'", id)
            && await c.DegerAsync<long>("SELECT count(*) FROM kimlik.hesaplar WHERE duzey='yonetici' AND durum='etkin'") <= 1)
            throw new KimlikHatasi("En az bir etkin yönetici kalmalı; önce başka bir hesabı yönetici yapın.");
    }

    // ---------------------------------------------------------------- yönetim
    public async Task<List<Satir>> HesaplarAsync(Hesap y)
    {
        y.YoneticiGerek();
        await using var c = await AcAsync();
        return await c.SatirlarAsync("SELECT h.id, h.kullanici_adi, h.ad, h.eposta, h.telefon, h.duzey, h.durum, h.olusturma, h.son_giris, " +
                                     "(SELECT count(*) FROM kimlik.oturumlar o WHERE o.hesap_id=h.id AND o.kapatildi IS NULL AND o.bitis > now()) oturum " +
                                     "FROM kimlik.hesaplar h ORDER BY h.ad");
    }

    /// <summary>Hesabı açar ya da kapatır. Düzey buradan değişmez.</summary>
    public async Task HesapKararAsync(Hesap y, long id, string? durum, IPAddress? ip = null)
    {
        y.YoneticiGerek();
        if (durum is not ("etkin" or "kapali")) throw new KimlikHatasi("Durum geçersiz.");   // onay bekleme yok: yalnız açık / kapalı
        await using var c = await AcAsync(); await using var tx = await c.BeginTransactionAsync();
        await HesaplariKilitleAsync(c);
        // Kilit beklenirken karar veren kapatılmış olabilir
        if (!await c.VarMiAsync("SELECT 1 FROM kimlik.hesaplar WHERE id=$1 AND duzey='yonetici' AND durum='etkin'", y.Id)) throw new Yetkisiz("Bu işlem için yönetici olmanız gerekiyor.");
        var h = await c.SatirAsync("SELECT durum FROM kimlik.hesaplar WHERE id=$1", id) ?? throw new KimlikHatasi("Hesap bulunamadı.");
        if (durum == "kapali") await SonYoneticiDenetle(c, id);
        await c.CalistirAsync("UPDATE kimlik.hesaplar SET durum=$1, karar_veren=$2, karar=now() WHERE id=$3", durum, y.Id, id);
        if (durum == "kapali") await c.CalistirAsync("UPDATE kimlik.oturumlar SET kapatildi=now() WHERE hesap_id=$1 AND kapatildi IS NULL", id);
        await DenetimAsync(c, y.Id, "hesap_karar", "hesap:" + id, new { onceki = h.Metin("durum"), durum }, ip);
        await tx.CommitAsync();
    }

    public async Task<List<Satir>> DenetimListesiAsync(Hesap y, int adet = 300)
    {
        y.YoneticiGerek();
        await using var c = await AcAsync();
        return await c.SatirlarAsync("SELECT d.zaman, d.olay, d.hedef, d.ayrinti, d.ip, coalesce(h.ad, 'Misafir') kisi FROM kimlik.denetim d " +
                                     "LEFT JOIN kimlik.hesaplar h ON h.id=d.hesap_id ORDER BY d.id DESC LIMIT $1", Math.Clamp(adet, 1, 1000));
    }
}
