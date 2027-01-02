using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alachem.TabletDeck;

/// <summary>Hesap uçları ve "Sunucuya yedekle": düzen, düğme, profil ve ayarların (belgeler ile bağlayan kişinin kişiselleştirmesi) yedeği. Kapalı başlar.
/// Yedeğe girmez: parola özeti, oturum, cihaz anahtarı, veritabanı bağlantısı, uygulama kataloğu, oyun kayıtları.
/// Geri yükleme önce bugünkü hâli bu bilgisayara yedekler, sonra program yeniden açılırken uygulanır: çalışan parçalar eski ayarı üstüne yazamaz.</summary>
public static partial class SunucuYedek
{
    const string Tur = "tabletdeck-yedek", Bekleyen = "geri-yukle.json"; const int YerelAdet = 10, EnFazlaBayt = 2 << 20;
    static readonly SemaphoreSlim Tek = new(1, 1);
    static string YerelKlasor => Veri.Yol("yedek");

    /// <summary>Belgelerde gizli alan tutulmaz; ileride eklenirse de yedeğe girmesin.</summary>
    [GeneratedRegex(@"parola|password|passwd|secret|token|cookie|pairing|api_?key|credential", RegexOptions.IgnoreCase)] private static partial Regex Gizli();
    [GeneratedRegex(@"^yerel-[0-9]{8}-[0-9]{6}\.json\z")] private static partial Regex YerelAdi();

    /// <summary>Yeniden başlatma (testte sahtesi verilir).</summary>
    internal static Action<IHostApplicationLifetime> YenidenAc = omur =>
    {
        var p = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false }; p.ArgumentList.Add("--bekle"); p.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Process.Start(p)?.Dispose(); _ = Task.Run(async () => { await Task.Delay(500); omur.StopApplication(); });
    };

    // ---- Yedeğin içeriği
    static JsonNode? Suz(JsonNode? n) => n switch
    {
        JsonObject o => new JsonObject(o.Where(x => !Gizli().IsMatch(x.Key)).Select(x => KeyValuePair.Create(x.Key, Suz(x.Value)))),
        JsonArray a => new JsonArray([.. a.Select(Suz)]), _ => n?.DeepClone(),
    };

    internal static string Olustur(string? yerelHesap)
    {
        var b = new JsonObject(); foreach (var ad in Depo.Adlar) if (Depo.Ana.Al(ad) is { } v) b[ad] = Suz(v);
        return Metin(b, yerelHesap is not null && HesapVerisi.Kayit(yerelHesap) is { } k ? new JsonObject { ["kullanici"] = yerelHesap, ["veri"] = Suz(k["veri"]) } : null);
    }
    static string Metin(JsonObject belgeler, JsonObject? hesap) => new JsonObject { ["tur"] = Tur, ["duzen"] = 1, ["surum"] = Uclar.Surum, ["belgeler"] = belgeler, ["hesap"] = hesap }.ToJsonString(J.Yaz);

    /// <summary>Eski veritabanından gelen ayarlar, kullanıcının yenileriyle birleştirilmeden önce yerel yedek listesine konur.</summary>
    internal static void EskiyiSakla(IEnumerable<KeyValuePair<string, JsonNode>> belgeler) => Sakla(Metin(new JsonObject(belgeler.Select(x => KeyValuePair.Create(x.Key, Suz(x.Value)))), null));

    /// <summary>Yedek metnini denetler; uymuyorsa hata.</summary>
    internal static JsonObject Coz(string metin)
    {
        JsonObject? o; try { o = JsonNode.Parse(metin) as JsonObject; } catch (JsonException) { o = null; }
        if (o is null || J.S(o["tur"]) != Tur || o["belgeler"] is not JsonObject b) throw new DeckHatasi("Bu bir TabletDeck yedeği değil. Hiçbir şey değişmedi.");
        if (!J.Tam(o["duzen"], out var d) || d != 1) throw new DeckHatasi("Yedek daha yeni bir TabletDeck ile alınmış. Önce programı güncelle.");
        if (b.Any(x => !Depo.Adlar.Contains(x.Key) || (x.Key == "temizlik" ? x.Value is not JsonArray : x.Value is not JsonObject))) throw new DeckHatasi("Yedek bozuk. Hiçbir şey değişmedi.");
        return o;
    }

    // ---- Yedek alma
    public static async Task<JsonObject> SimdiAsync()
    {
        if (SunucuBaglantisi.AcikHesap is null && SunucuBaglantisi.Yeniden) throw new DeckHatasi("TabletDeck yeniden açılıyor.");
        if (!await Tek.WaitAsync(0)) throw new DeckHatasi("Yedek işi sürüyor.");
        try
        {
            SunucuBaglantisi.AyarYaz(a => a["sonDeneme"] = J.Simdi());
            var metin = Olustur(J.S(SunucuBaglantisi.Ayar()["yerelHesap"])); if (Encoding.UTF8.GetByteCount(metin) > EnFazlaBayt) throw new DeckHatasi("Yedek 2 MB sınırını aşıyor.");
            var y = await SunucuBaglantisi.CagirAsync(HttpMethod.Post, "/api/yedek", new JsonObject { ["bilgisayar"] = Environment.MachineName, ["surum"] = Uclar.Surum, ["sha256"] = Ozet(metin), ["veri"] = metin });
            SunucuBaglantisi.AyarYaz(a => { a["sonYedek"] = J.Simdi(); a.Remove("sonHata"); });
            return new JsonObject { ["ok"] = true, ["ayni"] = J.Dogru(y["ayni"]) };
        }
        catch (DeckHatasi e) { SunucuBaglantisi.AyarYaz(a => a["sonHata"] = e.Message); throw; }
        finally { Tek.Release(); }
    }
    static string Ozet(string metin) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(metin)));

    /// <summary>Saatte bir: açıksa ve giriş yapılmışsa. Değişiklik yoksa sunucu yeni kayıt açmaz. Olmazsa bir saat sonra yeniden dener.</summary>
    internal static async Task<bool> AdimAsync()
    {
        var a = SunucuBaglantisi.Ayar(); var simdi = J.Simdi();
        if (!J.Dogru(a["otomatik"]) || !SunucuBaglantisi.OturumVar || simdi - (J.Sayi(a["sonYedek"]) ?? 0) < 3600 || simdi - (J.Sayi(a["sonDeneme"]) ?? 0) < 3600) return false;
        try { await SimdiAsync(); } catch (DeckHatasi) { }   // neden, ayarda sonHata olarak durur
        return true;
    }
    public static void Isci() { while (!Dur.Bekle(300)) try { AdimAsync().GetAwaiter().GetResult(); } catch (Exception) { } }   // tek hata günlük yedeği program kapanana dek durdurmasın

    // ---- Geri yükleme
    static string Sakla(string metin)
    {
        Directory.CreateDirectory(YerelKlasor); var ad = $"yerel-{DateTime.Now:yyyyMMdd-HHmmss}.json"; var yol = Path.Combine(YerelKlasor, ad);
        File.WriteAllText(yol + ".tmp", metin, new UTF8Encoding(false)); File.Move(yol + ".tmp", yol, true);
        foreach (var e in Yereller().Skip(YerelAdet)) File.Delete(Path.Combine(YerelKlasor, e));
        return ad;
    }
    static IEnumerable<string> Yereller() => Directory.Exists(YerelKlasor) ? Directory.GetFiles(YerelKlasor).Select(x => Path.GetFileName(x)).Where(x => YerelAdi().IsMatch(x)).OrderDescending(StringComparer.Ordinal).ToList() : [];

    static async Task<JsonObject> GeriAsync(IHostApplicationLifetime omur, JsonObject g)
    {
        if (!J.Dogru(g["confirm"])) throw new DeckHatasi("Geri yükleme onayı gerekli.");
        string metin;
        if (J.S(g["yerel"]) is { } ad)
        {
            if (!YerelAdi().IsMatch(ad) || !File.Exists(Path.Combine(YerelKlasor, ad))) throw new DeckHatasi("Yedek bulunamadı.");
            metin = await File.ReadAllTextAsync(Path.Combine(YerelKlasor, ad));
        }
        else
        {
            var y = await SunucuBaglantisi.CagirAsync(HttpMethod.Get, "/api/yedek/" + Kimlik(g)); metin = J.S(y["veri"]) ?? "";
            if (Ozet(metin) != J.S(y["sha256"])) throw new DeckHatasi("Yedek bozuk geldi. Hiçbir şey değişmedi.");
        }
        Coz(metin);
        var yerel = Sakla(Olustur(J.S(SunucuBaglantisi.Ayar()["yerelHesap"])));
        await File.WriteAllTextAsync(Veri.Yol(Bekleyen) + ".tmp", metin, new UTF8Encoding(false)); File.Move(Veri.Yol(Bekleyen) + ".tmp", Veri.Yol(Bekleyen), true);
        YenidenAc(omur);
        return new JsonObject { ["ok"] = true, ["yerel"] = yerel };
    }
    static long Kimlik(JsonObject g) => J.Tam(g["id"], out var id) && id > 0 ? id : throw new DeckHatasi("Yedek seç.");

    /// <summary>Açılışta, ayarlar okunmadan önce: bekleyen geri yüklemeyi uygular. Olmazsa dosya .hata olarak kalır, neden panelde yazar.</summary>
    public static async Task BekleyeniUygulaAsync(Depo depo)
    {
        var yol = Veri.Yol(Bekleyen); if (!File.Exists(yol)) return;
        try
        {
            var o = Coz(await File.ReadAllTextAsync(yol));
            foreach (var (ad, v) in (JsonObject)o["belgeler"]!) depo.Kaydet(ad, v!, kesin: true);
            if (o["hesap"] is JsonObject h && J.S(h["kullanici"]) is { } kim && h["veri"] is JsonObject kv)
                HesapVerisi.Yaz(kim, kv);
            File.Delete(yol); SunucuBaglantisi.AyarYaz(a => { a["sonGeri"] = J.Simdi(); a.Remove("sonHata"); });
        }
        catch (Exception e) when (e is DeckHatasi or KimlikHatasi or IOException)
        {
            File.Move(yol, yol + ".hata", true); SunucuBaglantisi.AyarYaz(a => a["sonHata"] = "Geri yükleme tamamlanmadı: " + e.Message);
        }
    }

    // ---- Uçlar: /api/yedek, /api/yedek/... Parola ve adres düz ağdan geçmesin diye yalnız bu bilgisayardan (Uclar.YalnizBurada)
    public static JsonObject Durum()
    {
        var a = SunucuBaglantisi.Ayar();
        return new JsonObject
        {
            ["adres"] = SunucuBaglantisi.Adres ?? SunucuBaglantisi.SunucuBul(), ["kullanici"] = J.S(a["kullanici"]), ["bagli"] = SunucuBaglantisi.OturumVar, ["otomatik"] = J.Dogru(a["otomatik"]),
            ["sonYedek"] = a["sonYedek"]?.DeepClone(), ["sonHata"] = J.S(a["sonHata"]), ["sonGeri"] = a["sonGeri"]?.DeepClone(), ["yerel"] = J.DiziYap(Yereller()),
        };
    }

    public static async Task<JsonObject> AlAsync(string yol) => yol switch
    {
        "/api/giris" => new JsonObject { ["goster"] = !SunucuBaglantisi.OturumVar && !J.Dogru(SunucuBaglantisi.Ayar()["atla"]), ["adres"] = SunucuBaglantisi.Adres ?? SunucuBaglantisi.SunucuBul(), ["kullanici"] = J.S(SunucuBaglantisi.Ayar()["kullanici"]), ["legal"] = Uclar.YasalSurum },
        "/api/yedek" => Durum(), "/api/yedek/liste" => await SunucuBaglantisi.CagirAsync(HttpMethod.Get, "/api/yedek"),
        "/api/yedek/oturumlar" => await SunucuBaglantisi.CagirAsync(HttpMethod.Get, "/api/hesap/oturumlar"), "/api/yedek/iki-adim" => await SunucuBaglantisi.CagirAsync(HttpMethod.Get, "/api/hesap/iki-adim"), "/api/yedek/verilerim" => await SunucuBaglantisi.CagirAsync(HttpMethod.Get, "/api/hesap/verilerim"),
        // Sunucunun kendi yeni sürümü (yalnız yöneticiye)
        "/api/yedek/depo" => await SunucuBaglantisi.CagirAsync(HttpMethod.Get, "/api/depo"), _ => throw new DeckHatasi("Bilinmeyen yedek işlemi"),
    };

    /// <summary>Başka hesap girdiyse program onun verisiyle yeniden açılır.</summary>
    static JsonObject Girildi(IHostApplicationLifetime omur) { var d = Durum(); if (SunucuBaglantisi.Yeniden) { d["yeniden"] = true; YenidenAc(omur); } return d; }

    public static async Task<JsonObject> EylemAsync(string yol, JsonObject g, IHostApplicationLifetime omur, string? yerelHesap)
    {
        switch (yol)
        {
            case "/api/giris/ara": return await SunucuBaglantisi.AraAsync(J.S(g["adres"]));
            case "/api/giris/atla": SunucuBaglantisi.AyarYaz(a => a["atla"] = true); return new JsonObject { ["ok"] = true };
            case "/api/yedek/baglan": return await SunucuBaglantisi.GirisAsync(J.S(g["adres"]), J.S(g["username"]), J.S(g["password"]), yerelHesap, J.S(g["code"])) is { } kod ? new JsonObject { ["kod"] = true, ["ileti"] = kod } : Girildi(omur);
            case "/api/yedek/kayit": await SunucuBaglantisi.KayitAsync(g, yerelHesap); return Girildi(omur);
            case "/api/yedek/sifre-unuttum": await SunucuBaglantisi.SifreUnuttumAsync(J.S(g["adres"]), J.S(g["username"])); return new JsonObject { ["ok"] = true };
            case "/api/yedek/sifre-yenile": await SunucuBaglantisi.SifreYenileAsync(J.S(g["adres"]), J.S(g["username"]), J.S(g["code"]), J.S(g["password"])); return new JsonObject { ["ok"] = true };
            case "/api/yedek/cik": await SunucuBaglantisi.CikisAsync(); return Durum();
            case "/api/yedek/oturum-kapat": return await SunucuBaglantisi.CagirAsync(HttpMethod.Post, "/api/hesap/oturumlar/kapat", new JsonObject { ["id"] = J.S(g["id"]) });
            case "/api/yedek/parola": return await SunucuBaglantisi.CagirAsync(HttpMethod.Post, "/api/hesap/parola", new JsonObject { ["current"] = J.S(g["current"]), ["new"] = J.S(g["password"]) });
            case "/api/yedek/iki-adim/baslat" or "/api/yedek/iki-adim/ac" or "/api/yedek/iki-adim/kapat":
                return await SunucuBaglantisi.CagirAsync(HttpMethod.Post, "/api/hesap" + yol["/api/yedek".Length..], new JsonObject { ["password"] = J.S(g["password"]), ["code"] = J.S(g["code"]) });
            case "/api/yedek/hesap-sil": await SunucuBaglantisi.HesapSilAsync(J.S(g["password"])); return Durum();
            case "/api/yedek/otomatik":
                if (!J.Mantik(g["enabled"])) throw new DeckHatasi("Geçersiz seçim."); var acik = J.Dogru(g["enabled"]);
                SunucuBaglantisi.AyarYaz(a => a["otomatik"] = acik); return Durum();
            case "/api/yedek/simdi": return await SimdiAsync();
            case "/api/yedek/depo": return await SunucuBaglantisi.CagirAsync(HttpMethod.Post, "/api/depo", []);
            case "/api/yedek/sil": return await SunucuBaglantisi.CagirAsync(HttpMethod.Post, $"/api/yedek/{Kimlik(g)}/sil", []);
            case "/api/yedek/geri": return await GeriAsync(omur, g);
            default: throw new DeckHatasi("Bilinmeyen yedek işlemi");
        }
    }
}
