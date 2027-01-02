using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alachem.TabletDeck;

/// <summary>Özgün TabletDeck HTTP sözleşmesi (server.py Handler): X-Deck-Token eşleştirme anahtarı, özgün CSP, 2 KB üstü gzip, aynı uç adları ve yanıtlar.</summary>
public static partial class Uclar
{
    public const string Surum = "1.0.16";
    /// <summary>kaynaklar/yasal.js içindeki SURUM ile aynı olmalı: kayıtta bu sürümün onayı istenir.</summary>
    public const string YasalSurum = "2027-01-02";
    public const string Csp = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; object-src 'none'";
    public static string Anahtar { get; private set; } = "";
    public static int Port { get; set; } = 8765;
    static readonly string[] Kategoriler = ["Hata / yanlış çalışıyor", "Arayüz", "Çökme / donma", "Performans", "Öneri", "Görüş", "Diğer"];
    const string BildirimSayfasi = "https://github.com/cenkalabaz1/tabletdeck/issues/new";

    /// <summary>pairing.key: eski sürümle aynı dosya, böylece iPad eşleştirmesi korunur. Anahtar hiçbir yere yazdırılmaz.</summary>
    public static void AnahtarHazirla()
    {
        var dosya = Veri.Yol("pairing.key");
        Anahtar = File.Exists(dosya) ? File.ReadAllText(dosya, Encoding.UTF8).Trim() : "";
        if (Anahtar.Length == 0)
        {
            Anahtar = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            File.WriteAllText(dosya, Anahtar, new UTF8Encoding(false));
        }
    }

    public static string PanelAdresi => $"http://127.0.0.1:{Port}/";

    /// <summary>Kaybolan tablet ya da telefon için: eski anahtarla bağlanan hiçbir cihaz giremez, bu bilgisayardaki pencereler yenisiyle açılır.</summary>
    static void AnahtarYenile()
    {
        File.Delete(Veri.Yol("pairing.key")); AnahtarHazirla();
        _ = Task.Run(async () => { await Task.Delay(500); Cekmece.Yenile(); Izleyici.Yenile(); Masaustu.Yenile(); });   // önce yanıt gitsin
    }

    static bool Yetkili(HttpContext c)
    {
        var gelen = Encoding.UTF8.GetBytes(c.Request.Headers["X-Deck-Token"].ToString());
        return CryptographicOperations.FixedTimeEquals(gelen, Encoding.UTF8.GetBytes(Anahtar));
    }

    /// <summary>Tailscale'den gelen cihaz bu bilgisayarla aynı hesapta olmalı. Ev ağı ve bu bilgisayarın kendisi eskisi gibi yalnız anahtarla.</summary>
    internal static async Task<bool> GirebilirAsync(HttpContext c) => c.Ip() is not { } ip || !TailscaleMi(ip.ToString()) || await TailscaleKimlik.BenimAsync(ip);

    sealed class Yanit(int kod, byte[] govde, string tur)
    {
        public int Kod = kod; public byte[] Govde = govde; public string Tur = tur;
        public static Yanit Json(int kod, JsonNode? d) => new(kod, Encoding.UTF8.GetBytes(d?.ToJsonString(J.Yaz) ?? "null"), "application/json");
        public static Yanit Hata(int kod, string m) => Json(kod, new JsonObject { ["error"] = J.Kisalt(m, 250) });
        public static Yanit Tamam => Json(200, new JsonObject { ["ok"] = true });
    }

    static async Task Gonder(HttpContext c, Yanit y)
    {
        var r = c.Response; var ham = y.Govde;
        var sikistir = ham.Length > 2048 && c.Request.Headers.AcceptEncoding.ToString().Contains("gzip");
        if (sikistir)
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Fastest, true)) gz.Write(ham);
            ham = ms.ToArray();
        }
        r.StatusCode = y.Kod; r.ContentType = y.Tur + "; charset=utf-8";
        if (sikistir) { r.Headers.ContentEncoding = "gzip"; r.Headers.Vary = "Accept-Encoding"; }
        r.ContentLength = ham.Length;
        try { await r.Body.WriteAsync(ham); } catch (Exception e) when (e is IOException or OperationCanceledException) { }
    }

    /// <summary>Bütün yanıtlarda özgün güvenlik başlıkları; /api/ ve her POST için eşleştirme anahtarı; hesap uçlarında hata eşlemesi.</summary>
    public static void Koru(WebApplication app)
    {
        app.Use(async (c, next) =>
        {
            var r = c.Response;
            r.Headers.CacheControl = "no-store"; r.Headers.XContentTypeOptions = "nosniff"; r.Headers["Referrer-Policy"] = "no-referrer"; r.Headers.ContentSecurityPolicy = Csp;
            if (!await GirebilirAsync(c)) { await Gonder(c, Yanit.Hata(403, "Bu bilgisayar yalnız sahibinin Tailscale hesabındaki cihazlara açık.")); return; }
            var yol = c.Request.Path.Value ?? "/";
            var post = HttpMethods.IsPost(c.Request.Method);
            if (!post && !HttpMethods.IsGet(c.Request.Method) && !HttpMethods.IsHead(c.Request.Method)) { await Gonder(c, Yanit.Hata(405, "İzin verilmeyen yöntem")); return; }
            if ((c.Request.Path.StartsWithSegments("/api") || post) && !Yetkili(c)) { await Gonder(c, Yanit.Hata(401, post ? "Eşleştirme gerekli" : "PC’deki eşleştirme bağlantısını aç.")); return; }
            if (c.Request.Path.StartsWithSegments("/api")) BaglantiDurumu.Goruldu(c);
            if (post)
            {
                var origin = c.Request.Headers.Origin.ToString();
                if (origin.Length > 0 && !string.Equals(origin.TrimEnd('/'), $"{c.Request.Scheme}://{c.Request.Host}", StringComparison.OrdinalIgnoreCase)) { await Gonder(c, Yanit.Hata(403, "Bu kaynaktan işlem yapılamaz.")); return; }
                var sinir = yol is "/api/lighting-image" ? 3_000_000 : yol == "/api/widgets" ? 65536 : yol == DosyaYolu ? Guncelleme.EnFazlaPaket + (1 << 20) : 16384;
                if (!c.Request.Path.StartsWithSegments("/api/hesap") && (c.Request.ContentLength is not (> 0 and var n) || c.Request.ContentLength > sinir) || c.Request.Path.StartsWithSegments("/api/hesap") && c.Request.ContentLength > HesapVerisi.EnFazlaBayt + 16384) { await Gonder(c, Yanit.Hata(400, "Geçersiz istek boyutu")); return; }
            }
            if (c.Request.Path.StartsWithSegments("/api/hesap"))
            {
                try { await next(); }
                catch (Exception e) when (!r.HasStarted)
                {
                    var dbYok = Depo.Ulasilamadi(e);
                    await Gonder(c, e switch
                    {
                        _ when dbYok => Yanit.Hata(503, "Hesap veritabanına şu an ulaşılamıyor. Panel hesapsız çalışmaya devam eder."),
                        Cakisma => Yanit.Hata(409, e.Message), Yogun => Yanit.Hata(429, e.Message), Yetkisiz y => Yanit.Hata(y.OturumYok ? 401 : 403, e.Message), KimlikHatasi => Yanit.Hata(400, e.Message),
                        JsonException or BadHttpRequestException => Yanit.Hata(400, "İstek okunamadı."), _ => Yanit.Hata(500, "Beklenmeyen hata; kayıt düşüldü."),
                    });
                    if (!dbYok && e is not (Cakisma or Yogun or Yetkisiz or KimlikHatasi)) app.Logger.LogError(e, "{Yol}", yol);
                }
                return;
            }
            await next();
        });
    }

    const string DosyaYolu = "/api/destek/guncelleme/dosya", YalnizBurada = "Sunucuya yedekleme yalnız TabletDeck'in kurulu olduğu bilgisayardan yönetilir.";
    /// <summary>İstek bu bilgisayardan mı? Sunucu adresi ve parolası ev ağından düz geçmesin.</summary>
    static bool Burada(HttpContext c) => c.Ip() is not { } ip || System.Net.IPAddress.IsLoopback(ip);

    public static void Bagla(WebApplication app)
    {
        app.MapGet("/api/{**yol}", async (HttpContext c, string yol) =>
        {
            Yanit y;
            try { y = await AlAsync(c, "/api/" + yol); }
            catch (DeckHatasi e) { y = Yanit.Hata(400, e.Message); }
            catch (Exception e) { app.Logger.LogError(e, "GET /api/{Yol}", yol); y = Yanit.Hata(500, e.Message); }
            await Gonder(c, y);
        });
        // Elle seçilen güncelleme paketi: gövde JSON değil, .tar dosyasının kendisi
        app.MapPost(DosyaYolu, async (HttpContext c) =>
        {
            if (!Burada(c)) { await Gonder(c, Yanit.Hata(403, YalnizBurada)); return; }
            if (c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } s) s.MaxRequestBodySize = Guncelleme.EnFazlaPaket + (1 << 20);
            Yanit y; try { y = Yanit.Json(200, await Guncelleme.DosyadanAsync(c.Request.Body, c.RequestAborted)); } catch (DeckHatasi e) { y = Yanit.Hata(400, e.Message); }
            await Gonder(c, y);
        });
        app.MapPost("/{**yol}", async (HttpContext c, DeckKimlik k, IHostApplicationLifetime omur, string? yol) =>
        {
            Yanit y;
            try
            {
                JsonNode? govde;
                using (var ms = new MemoryStream()) { await c.Request.Body.CopyToAsync(ms); govde = JsonNode.Parse(ms.ToArray()); }
                if (govde is not JsonObject body) throw new DeckHatasi("İstek bir nesne olmalı");
                Depo.Elle.Value = true;
                y = await GonderAsync(c, k, omur, "/" + yol, body);
            }
            catch (Exception e) when (e is DeckHatasi or KeyNotFoundException or InvalidCastException or InvalidOperationException or FormatException or JsonException
                                         or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException or KimlikHatasi)
            { y = Yanit.Hata(400, e.Message); }
            catch (Exception e) { app.Logger.LogError(e, "POST /{Yol}", yol); y = Yanit.Hata(500, e.Message); }
            await Gonder(c, y);
        });
        var kok = Path.Combine(Veri.Uygulama, "kaynaklar");
        var varliklar = new Dictionary<string, (string, string)>
        {
            ["/"] = ("index.html", "text/html"), ["/app.js"] = ("app.js", "text/javascript"), ["/style.css"] = ("style.css", "text/css"),
            ["/icon.svg"] = ("icon.svg", "image/svg+xml"), ["/icon.png"] = ("icon.png", "image/png"),
            ["/yasal.html"] = ("yasal.html", "text/html"), ["/widget.html"] = ("widget.html", "text/html"), ["/widget.js"] = ("widget.js", "text/javascript"), ["/mini.html"] = ("mini.html", "text/html"), ["/mini.js"] = ("mini.js", "text/javascript"), ["/yasal.js"] = ("yasal.js", "text/javascript"),
            ["/yasal.css"] = ("yasal.css", "text/css"), ["/surum-notu.json"] = ("surum-notu.json", "application/json"), ["/yasal-sayfa.js"] = ("yasal-sayfa.js", "text/javascript"),
        };
        string[] ui = ["core.js", "icons.js", "renderers.js", "dialogs.js", "onboarding.js", "account.js", "settings-page.js", "traffic.js", "merge.js", "layout.js", "dil.js", "en.js", "guncelleme.js"];
        app.MapGet("/{**yol}", async (HttpContext c, string? yol) =>
        {
            var p = "/" + (yol ?? "");
            if (p.StartsWith("/ui/") && ui.Contains(p[4..])) { await Gonder(c, new Yanit(200, await File.ReadAllBytesAsync(Path.Combine(kok, "ui", p[4..])), "text/javascript")); return; }
            if (p.StartsWith("/assets/prompts/") || p.StartsWith("/assets/gorsel/"))
            {
                var ad = p[(p.LastIndexOf('/') + 1)..];
                if (ad.EndsWith(".svg") && ad.Replace("_", "").Replace("-", "").Replace(".svg", "") is { Length: > 0 } s && s.All(char.IsLetterOrDigit))
                {
                    var f = Path.Combine(kok, "assets", p.StartsWith("/assets/gorsel/") ? "gorsel" : "prompts", ad);
                    if (File.Exists(f)) { await Gonder(c, new Yanit(200, await File.ReadAllBytesAsync(f), "image/svg+xml")); return; }
                }
            }
            if (!varliklar.TryGetValue(p, out var v)) { await Gonder(c, Yanit.Hata(404, "Bulunamadı")); return; }
            await Gonder(c, new Yanit(200, await File.ReadAllBytesAsync(Path.Combine(kok, v.Item1)), v.Item2));
        });
    }

    static string? Sorgu(HttpContext c, string ad) => c.Request.Query.TryGetValue(ad, out var v) ? v.ToString() : null;

    static async Task<Yanit> AlAsync(HttpContext c, string yol)
    {
        await Task.CompletedTask;
        switch (yol)
        {
            case "/api/yedek" or "/api/yedek/liste" or "/api/yedek/oturumlar" or "/api/yedek/iki-adim" or "/api/yedek/verilerim" or "/api/yedek/depo": return Burada(c) ? Yanit.Json(200, await SunucuYedek.AlAsync(yol)) : Yanit.Hata(403, YalnizBurada);
            case "/api/destek/guncelleme": return Yanit.Json(200, await Guncelleme.DenetleAsync());
            case "/api/destek/kategoriler": return Yanit.Json(200, new JsonObject { ["categories"] = J.DiziYap(Kategoriler), ["version"] = Surum });
            case "/api/status": return Yanit.Json(200, Durum_(c));
            case "/api/mixer": return Yanit.Json(200, Kapi.Acik("mixer") ? Ses.Mikser() : new JsonObject { ["sessions"] = new JsonArray(), ["paused"] = true });
            case "/api/vault": return Yanit.Json(200, Kasa.Anlik());
            case "/api/weather": return Yanit.Json(200, await Hava.GetirAsync());
            case "/api/player-tools": return Yanit.Json(200, Oyuncu.Anlik());
            case "/api/widgets": return Yanit.Json(200, Masa.Anlik());
            case "/api/traffic": return Yanit.Json(200, AgTrafik.Anlik());
            case "/api/monitor": { var m = Izleyici.Anlik(); m["gameMode"] = OyunModu.Aktif; m["focus"] = Masa.Odak(); return Yanit.Json(200, m); }
            case "/api/traffic/report": return Yanit.Json(200, AgTrafik.Rapor(int.TryParse(Sorgu(c, "hours"), out var rs) ? rs : 24));
            case "/api/traffic/app": return Yanit.Json(200, AgTrafik.Uygulama(long.TryParse(Sorgu(c, "id"), out var ui) ? ui : 0, int.TryParse(Sorgu(c, "hours"), out var us) ? us : 24));
            case "/api/traffic/events": return Yanit.Json(200, AgTrafik.Olaylar());
            case "/api/desktop": return Yanit.Json(200, Masaustu.Anlik());
            case "/api/setup": return Yanit.Json(200, Kurulum.Anlik());
            case "/api/lighting": return Yanit.Json(200, Isik.Anlik());
            case "/api/overlay": return Yanit.Json(200, Katman.Ayarlar());
            case "/api/junk": return Yanit.Json(200, Temizlik.Anlik());
            case "/api/audio": return Yanit.Json(200, SesOlcer.Ana.Anlik);
            case "/api/studio": return Yanit.Json(200, SesStudyosu.Anlik());
            case "/api/devices": return Yanit.Json(200, Cihazlar.Ana.Anlik);
            case "/api/controller": return Yanit.Json(200, Kapi.Acik("controller") ? Cihazlar.Ana.Padler() : new JsonObject { ["pads"] = new JsonArray(), ["dsx"] = new JsonObject(), ["paused"] = true });
            case "/api/keyboard": return Yanit.Json(410, new JsonObject { ["keys"] = new JsonArray(), ["error"] = "Global klavye tuş testi kaldırıldı; aydınlatma kullanılabilir." });
            case "/api/processes": return Yanit.Json(200, new JsonObject { ["apps"] = PcKontrol.SurecListesi() });
            case "/api/library":
            {
                var kucuk = Sorgu(c, "compact") == "1";
                JsonArray uyg; JsonObject ayar;
                lock (Kutuphane.Mutex)
                {
                    ayar = Kutuphane.ConfigKopya();
                    uyg = J.DiziYap(Kutuphane.Katalog.Values.Select(a =>
                    {
                        var o = (JsonObject)a.DeepClone();
                        if (kucuk) { o.Remove("icon"); o["hasIcon"] = Dolu(a["icon"]); }
                        return (JsonNode?)o;
                    }));
                }
                return Yanit.Json(200, new JsonObject { ["apps"] = uyg, ["config"] = ayar });
            }
            case "/api/app-icon":
            {
                var id = Sorgu(c, "id") ?? "";
                JsonNode? simge; lock (Kutuphane.Mutex) simge = Kutuphane.Katalog.GetValueOrDefault(id)?["icon"]?.DeepClone();
                return Yanit.Json(200, new JsonObject { ["icon"] = simge ?? "" });
            }
            case "/api/storage":
            {
                var d = Depolama.Anlik(); d["files"] = J.DiziYap(J.Dizi(d["files"]).OfType<JsonObject>().Select(r => (JsonNode?)Depolama.Tanimla(r)));
                return Yanit.Json(200, d);
            }
            case "/api/startup": return Yanit.Json(200, new JsonObject { ["entries"] = Kutuphane.BaslangicListesi(), ["autolaunch"] = J.K(Kutuphane.ConfigKopya()["autolaunch"]) ?? new JsonArray(), ["sensorsAuto"] = false });
            case "/api/requirements": Kutuphane.GerekliYaz(); return new Yanit(200, File.ReadAllBytes(Veri.Yol("Gerekli-uygulamalar.txt")), "text/plain");
            case "/api/pair":
            {
                var adresler = Adresler();
                // "uzak": Tailscale adresi (100.64.0.0/10); aynı hesaptaki cihazlar ev dışından da açar. Sunucuyla ilgisi yoktur
                JsonArray Bag(bool uzak) => J.DiziYap(adresler.Where(a => TailscaleMi(a) == uzak).Select(a => (JsonNode?)$"http://{a}:{Port}/#token={Anahtar}"));
                return Yanit.Json(200, new JsonObject { ["links"] = Bag(false), ["uzak"] = Bag(true) });
            }
            case "/api/uzaktan":   // üç adımlı bağlanma ekranı; karekod anahtarı içerir, yalnız bu bilgisayarda gösterilir
            {
                if (!Burada(c)) return Yanit.Hata(403, "Cihaz ekleme yalnız TabletDeck'in kurulu olduğu bilgisayardan yapılır.");
                var ben = await TailscaleKimlik.BenAsync(); var adres = ben is null ? null : Adresler().FirstOrDefault(TailscaleMi);
                var bag = adres is null ? null : $"http://{adres}:{Port}/#token={Anahtar}";
                return Yanit.Json(200, new JsonObject { ["kurulu"] = TailscaleKimlik.Kurulu, ["hesap"] = ben?.Ad, ["baglanti"] = bag, ["qr"] = bag is null ? null : Qr.Svg(bag), ["cihaz"] = BaglantiDurumu.CihazSay(true), ["sunucu"] = SunucuBaglantisi.OturumVar });
            }
            default: return Yanit.Hata(404, "Bulunamadı");
        }
    }

    /// <summary>Bu bilgisayarın ağ adresleri (IPv4).</summary>
    internal static IEnumerable<string> Adresler() => Dns.GetHostAddresses(Dns.GetHostName()).Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).Distinct().Where(a => !a.StartsWith("127.")).Order(StringComparer.Ordinal);
    internal static bool TailscaleMi(string ip) => IPAddress.TryParse(ip, out var a) && a.GetAddressBytes() is [100, >= 64 and < 128, _, _];

    static JsonObject Durum_(HttpContext c)
    {
        Kapi.IstemciGordu();
        Masaustu.UzakEtkin(c.Ip()?.ToString());
        var d = Durum.Kopya();
        var medya = Kapi.Acik("music") ? Medya.Ana.Anlik : new JsonObject();
        var kapak = J.S(medya["art"]) ?? ""; var anahtar = kapak.Length > 0 ? J.Sha(kapak, 20) : "";
        medya["artKey"] = anahtar;
        if ((Sorgu(c, "art") ?? "") == anahtar) medya.Remove("art");
        var ayar = Kutuphane.ConfigKopya();
        d["traffic"] = Kapi.Acik("network") ? AgTrafik.Anlik() : new JsonObject();
        d["monitor"] = Kapi.Acik("monitor") ? Izleyici.Anlik() : new JsonObject();
        d["gameMode"] = OyunModu.Anlik();
        d["focus"] = Masa.Odak();
        if (Sorgu(c, "sunucu") == "1") SunucuBaglantisi.Sor();
        d["server"] = new JsonObject { ["connected"] = SunucuBaglantisi.Isik() };
        d["appUpdate"] = Guncelleme.Durum();
        d["hotkeys"] = Kisayollar.Anlik();
        d["media"] = medya;
        if (Kapi.Acik("storage")) { var s = Depolama.Anlik(); s.Remove("files"); d["scan"] = s; } else d["scan"] = new JsonObject();
        d["serverPid"] = Environment.ProcessId; d["modules"] = J.K(ayar["modules"]) ?? new JsonObject(); d["pausedModules"] = J.K(ayar["pausedModules"]) ?? new JsonArray(); d["performance"] = J.K(ayar["performance"]) ?? new JsonObject();
        d["rtss"] = Katman.Baglanti(); d["overlay"] = Katman.Ayarlar(); d["desktop"] = Masaustu.Anlik();
        d["playerTools"] = Kapi.Acik("alerts") || Kapi.Acik("energy") || Kapi.Acik("smoothness") ? Oyuncu.Anlik() : new JsonObject();
        if (!Kapi.Acik("network")) d.Remove("networkHistory");
        else if (d["networkHistory"] is JsonArray gecmis)
        {
            var s = Sorgu(c, "history") ?? "60";
            var sinir = s.Length > 0 && s.All(char.IsAsciiDigit) && long.TryParse(s, out var l) ? (int)Math.Min(120, Math.Max(0, l)) : s.Length > 0 && s.All(char.IsAsciiDigit) ? 120 : 60;
            d["networkHistory"] = J.DiziYap(sinir > 0 ? gecmis.TakeLast(sinir).Select(x => x?.DeepClone()) : []);
        }
        if (!Kapi.Acik("system")) d.Remove("sensors");
        return d;
    }

    static JsonNode Gerek(JsonObject b, string k) => b.ContainsKey(k) ? b[k] ?? JsonValue.Create((string?)null)! : throw new KeyNotFoundException("'" + k + "'");
    static JsonNode? GerekN(JsonObject b, string k) => b.ContainsKey(k) ? b[k] : throw new KeyNotFoundException("'" + k + "'");
    static string? GerekS(JsonObject b, string k) => J.S(GerekN(b, k));

    /// <summary>Girişli kişinin kullanıcı adı; hesap veritabanı yoksa null.</summary>
    static async Task<string?> KimAsync(HttpContext c, DeckKimlik k) { try { return (await c.BenVarsa(k))?.KullaniciAdi; } catch (Exception e) when (Depo.Ulasilamadi(e)) { return null; } }

    static async Task<Yanit> GonderAsync(HttpContext c, DeckKimlik k, IHostApplicationLifetime omur, string yol, JsonObject body)
    {
        if (yol.StartsWith("/api/yedek/"))
            return Burada(c) ? Yanit.Json(200, await SunucuYedek.EylemAsync(yol, body, omur, await KimAsync(c, k))) : Yanit.Hata(403, YalnizBurada);
        if (yol.StartsWith("/api/destek/"))
        {
            switch (yol)
            {
                case "/api/destek/bildir": return await BildirAsync(c, k, body);
                case "/api/destek/guncelleme/indir": return Yanit.Json(200, await Guncelleme.IndirAsync());
                case "/api/destek/guncelleme/kur": return Yanit.Json(200, Guncelleme.Kur());
                default: return Yanit.Hata(404, "Bilinmeyen destek işlemi");
            }
        }
        switch (yol)
        {
            case "/api/widgets": return Yanit.Json(200, Masa.Eylem(body));
            case "/api/setup": return Yanit.Json(200, Kurulum.Eylem(body));
            case "/api/launch": Kutuphane.Baslat(GerekS(body, "id")); break;
            case "/api/media": Medya.Ana.Komut(GerekS(body, "key"), body["value"]); break;
            case "/api/media-app":
                switch (GerekS(body, "name"))
                {
                    case "youtube": Surec.Ac("https://www.youtube.com/"); break;
                    case "spotify": Surec.Ac("spotify:"); break;
                    default: throw new DeckHatasi("Bilinmeyen medya uygulaması");
                }
                break;
            case "/api/spotify-ui":
            {
                var eylem = GerekS(body, "action") ?? throw new InvalidCastException("can only concatenate str (not \"NoneType\") to str");
                var d = Kopru.Cagir("spotify-" + eylem, body);
                if (eylem is "status" or "devices" or "device") Durum.Yaz("spotifyDesktop", d.DeepClone());
                return Yanit.Json(200, d);
            }
            case "/api/power-plan":
            {
                var d = PcKontrol.GucPlanlari(GerekS(body, "id") ?? throw new DeckHatasi("Geçerli bir güç planı seç."));
                Durum.Yaz("powerPlan", d.DeepClone()); return Yanit.Json(200, d);
            }
            case "/api/lighting-image": return Yanit.Json(200, Isik.ResimYukle(GerekN(body, "data")));
            case "/api/gg-profile": Isik.Degistir(new JsonObject { ["action"] = "release" }); return Yanit.Json(200, GgProfilleri.Uygula(GerekN(body, "id")));
            case "/api/lighting": return Yanit.Json(200, Isik.Degistir(body));
            case "/api/junk-scan": return Yanit.Json(200, Temizlik.Baslat(GerekN(body, "rules")));
            case "/api/junk-delete": return Yanit.Json(200, Temizlik.Sil(GerekN(body, "ids"), body["confirm"]));
            case "/api/mixer":
                if (!Kapi.Acik("mixer")) throw new DeckHatasi("Önce ses mikseri modülünü aç");
                return Yanit.Json(200, Ses.Mikser(body));
            case "/api/player-tools": return Yanit.Json(200, Oyuncu.Ayarla(body));
            case "/api/vault":
                if (!Kapi.Acik("vault")) throw new DeckHatasi("Önce kayıt kasası modülünü aç");
                return Yanit.Json(200, Kasa.Eylem(body));
            case "/api/traffic": return Yanit.Json(200, AgTrafik.Degistir(body));
            case "/api/monitor": return Yanit.Json(200, Izleyici.Degistir(body));
            case "/api/audio-control": return Yanit.Json(200, Ses.Degistir(body));
            case "/api/devices-refresh": Dur.Is("cihaz-yenile", () => Cihazlar.Ana.Yenile()); break;
            case "/api/controller-rumble": Cihazlar.Titret(J.S(GerekN(body, "id"))); break;
            case "/api/controller-release": Cihazlar.Ana.Birak(); break;
            case "/api/process-close":
                if (!J.Dogru(body["confirm"])) throw new DeckHatasi("Kapatma onayı gerekli");
                return Yanit.Json(200, new JsonObject { ["results"] = PcKontrol.Kapat(GerekN(body, "ids"), J.Dogru(body["force"])) });
            case "/api/process-open": PcKontrol.YenidenAc(GerekS(body, "id")); break;
            case "/api/reveal": Depolama.Goster(GerekS(body, "id")); break;
            case "/api/disk-open": Depolama.DiskAc(GerekS(body, "path")); break;
            case "/api/document-open": Depolama.BelgeAc(GerekS(body, "id")); break;
            case "/api/config":
            {
                var gerekliydi = Kapi.Acik("requirements"); var deger = Kutuphane.AyarDegistir(body);
                if (!Kapi.Acik("controller")) Cihazlar.Ana.Birak();
                if (!Kapi.Acik("vault")) Kasa.IptalEt();
                Oyuncu.KapilarDegisti();
                if (!Kapi.Acik("storage")) { Depolama.Durdur(); Temizlik.Durdur(); }
                if (!Kapi.Acik("requirements")) Kurulum.Duraklat();
                else if (!gerekliydi) { Kurulum.Devam(); Dur.Is("kurulum", Kurulum.Isci); }
                return Yanit.Json(200, deger);
            }
            case "/api/overlay": return Yanit.Json(200, Katman.Degistir(body));
            case "/api/overlay-toggle": return Yanit.Json(200, Katman.Ac_Kapat());
            case "/api/custom": return Yanit.Json(200, Kutuphane.OzelEkle(body.ContainsKey("name") ? J.S(body["name"]) : "", GerekS(body, "path")));
            case "/api/discover": Dur.Is("kesif", Isciler.Kesif); break;
            case "/api/scan": return Yanit.Json(200, Depolama.Baslat(body["drives"]));
            case "/api/scan-stop": Depolama.Durdur(); break;
            case "/api/recycle":
            {
                if (!J.Dogru(body["confirm"])) throw new DeckHatasi("Dosya taşıma onayı gerekli");
                var id = GerekS(body, "id"); var p = Depolama.DogrulanmisDosya(id); Yerel.GeriDonusumeTasi(p); Depolama.SonucuKaldir(id);
                break;
            }
            case "/api/studio": return Yanit.Json(200, SesStudyosu.Degistir(body));
            case "/api/startup-toggle": Kutuphane.BaslangicDegistir(GerekS(body, "id"), J.Dogru(GerekN(body, "enabled"))); break;
            case "/api/startup-add": Kutuphane.BaslangicaEkle(GerekS(body, "id")); break;
            case "/api/sensors" or "/api/sensors-auto":
                return Yanit.Json(410, new JsonObject { ["error"] = "Sensörleri ALACHEM yardımcısı okur; Ağ trafiği kartından ya da Gerekli uygulamalar'dan kurulur." });
            case "/api/fps":
            {
                if (!J.Tam(body["pid"], out var pid) || pid < 0) throw new DeckHatasi("Geçerli bir uygulama seç");
                var kimlik = new JsonObject();
                if (pid != 0)
                {
                    var s = Yerel.Surec((int)pid) ?? throw new DeckHatasi("Seçilen uygulama artık açık değil; listeyi yenile");
                    if (!s.BenimMi) throw new DeckHatasi("Yalnızca kendi uygulamanı seçebilirsin");
                    kimlik = new JsonObject { ["pid"] = pid, ["name"] = s.Ad, ["created"] = s.Olusma };
                }
                lock (Kutuphane.Mutex) { Kutuphane.Config["fpsPid"] = pid; Kutuphane.Config["fpsIdentity"] = kimlik; Kutuphane.Kaydet(); }
                break;
            }
            case "/api/frame-retry": break;
            case "/api/update-reports":
            {
                var onceki = Raporlar.Oku()["nvidia"]?["checkTime"]?.DeepClone();
                if (Dolu(body["reportOnly"])) { var r = Raporlar.Oku(); Durum.Yaz("updates", r.DeepClone()); return Yanit.Json(200, r); }
                string istekMesaji;
                try
                {
                    var kontrol = Kopru.Cagir("nvidia-refresh"); istekMesaji = J.S(kontrol["message"]) ?? kontrol["message"]?.ToJsonString() ?? "";
                    for (int i = 0; i < 12; i++)
                    {
                        if (!J.Esit(Raporlar.Oku()["nvidia"]?["checkTime"], onceki)) break;
                        await Task.Delay(500);
                    }
                }
                catch (Exception e) { istekMesaji = "NVIDIA kontrolü başlatılamadı: " + e.Message; }
                var d = Raporlar.Oku(); if (d["nvidia"] is JsonObject nv) nv["refreshMessage"] = istekMesaji;
                Durum.Yaz("updates", d.DeepClone()); return Yanit.Json(200, d);
            }
            case "/api/quit": Kapanis.Isaretle(); _ = Task.Run(async () => { await Task.Delay(200); omur.StopApplication(); }); break;
            case "/api/hotkey": Isciler.KisayolTusu(GerekS(body, "name")); break;
            case "/api/rtss-open":
            {
                var exe = new[] { Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? @"C:\Program Files (x86)", Environment.GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files" }
                    .Select(p => Path.Combine(p, "RivaTuner Statistics Server", "RTSS.exe")).FirstOrDefault(File.Exists) ?? throw new DeckHatasi("RivaTuner Statistics Server kurulu değil.");
                Surec.Ac(exe); break;
            }
            case "/api/pair-yenile":
                if (!Burada(c)) return Yanit.Hata(403, "Eşleştirme anahtarı yalnız TabletDeck'in kurulu olduğu bilgisayardan yenilenir.");
                AnahtarYenile(); return Yanit.Json(200, new JsonObject { ["token"] = Anahtar });
            case "/api/desktop-open": Masaustu.PanelAc(PanelAdresi, false, J.S(body["view"]) is "dashboard" or "tools" or "search" or "settings" or "account" or "monitor" ? J.S(body["view"]) : null); break;
            case "/api/desktop-mode": return Yanit.Json(200, Masaustu.KipDegistir(body["mode"]));
            case "/api/desktop-settings": return Yanit.Json(200, Masaustu.AyarDegistir(body));
            case "/api/game-mode": return Yanit.Json(200, OyunModu.Degistir(body));
            case "/api/hotkeys": return Yanit.Json(200, Kisayollar.Degistir(body));
            case "/api/desktop-startup": return Yanit.Json(200, new JsonObject { ["enabled"] = Masaustu.BaslangicDegistir(body["enabled"]) });
            case "/api/settings":
            {
                var ad = GerekS(body, "name");
                if (ad is null || !PcKontrol.Ayarlar.TryGetValue(ad, out var uri)) throw new KeyNotFoundException("'" + ad + "'");
                Surec.Ac(uri); break;
            }
            default: return Yanit.Hata(404, "Bulunamadı");
        }
        return Yanit.Tamam;
    }
    static bool Dolu(JsonNode? n) => n is not null && !(J.Metin(n) && J.S(n)!.Length == 0) && !J.Yanlis(n) && !(J.SayiMi(n) && J.Sayi(n) == 0) && !(n is JsonArray { Count: 0 }) && !(n is JsonObject { Count: 0 });

    /// <summary>Hata bildirimi: denetim kaydına yazılır, rapor masaüstüne kaydedilir, tarayıcıda GitHub bildirim taslağı açılır (kendiliğinden gönderilmez).</summary>
    static async Task<Yanit> BildirAsync(HttpContext c, DeckKimlik k, JsonObject body)
    {
        var form = new[] { "category", "title", "description", "steps", "contact" }.ToDictionary(x => x, x =>
        {
            var n = body[x]; var v = n is null || !Dolu(n) ? "" : J.S(n) ?? n.ToJsonString(); return v.Length > 8000 ? v[..8000] : v;
        });
        Hesap? h = null;
        try { h = await c.BenVarsa(k); await k.DenetimAsync(h?.Id, "hata_bildirimi", null, form, c.Ip()); }
        catch (Exception e) when (e is Npgsql.NpgsqlException || Depo.Ulasilamadi(e)) { }   // bildirim çoğu kez tam da bu yüzden yazılır: dosya yine çıkar
        var ad = $"TabletDeck-rapor-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
        var metin = string.Join("\r\n", $"TabletDeck {Surum} · {DateTime.Now:dd.MM.yyyy HH:mm}", $"Hesap: {h?.KullaniciAdi ?? "misafir"}", $"İstemci: {c.Ip()}", $"Kategori: {form["category"]}",
                                $"Başlık: {form["title"]}", "", "Ne oldu?", form["description"], "", "Nasıl oldu?", form["steps"], "", $"İletişim: {form["contact"]}", "");
        var klasor = Environment.GetEnvironmentVariable("TABLETDECK_RAPOR_KLASORU") is { Length: > 0 } rk ? rk : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        await File.WriteAllTextAsync(Path.Combine(klasor, ad), metin);
        var acildi = false;
        if (Environment.GetEnvironmentVariable("TABLETDECK_TASLAK_AC") != "0")
            try { Surec.Ac(Taslak(form)); acildi = true; } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return Yanit.Json(200, new JsonObject { ["ok"] = true, ["file"] = ad, ["opened"] = acildi });
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?:\b[A-Za-z]:[\\/]|\\\\)[^\r\n""<>|?*]*")] private static partial System.Text.RegularExpressions.Regex DosyaYollari();
    /// <summary>GitHub bildirim taslağı. Sayfa herkese açıktır: iletişim adresi, hesap, IP, günlük ve dosya yolu konmaz; onlar yalnız masaüstündeki dosyadadır.</summary>
    internal static string Taslak(IReadOnlyDictionary<string, string> form)
    {
        string Al(string ad, int en) { var v = DosyaYollari().Replace(form[ad], "(dosya yolu)").Trim(); return v.Length > en ? v[..en] + "…" : v; }
        var adimlar = Al("steps", 400);
        var govde = $"TabletDeck {Surum}\nKategori: {Al("category", 40)}\n\n{Al("description", 800)}" + (adimlar.Length > 0 ? "\n\nNasıl oldu?\n" + adimlar : "");
        return $"{BildirimSayfasi}?title={Uri.EscapeDataString($"{Al("category", 40)}: {Al("title", 80)}")}&body={Uri.EscapeDataString(govde)}";
    }
}
