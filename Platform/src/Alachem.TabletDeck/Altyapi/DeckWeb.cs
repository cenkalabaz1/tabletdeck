using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Json;

namespace Alachem.TabletDeck;

/// <summary>Web ayarı (ortam değişkenleri: TABLETDECK_PORT, _BIND, _HTTPS).</summary>
public sealed record WebAyar(int VarsayilanPort, long GovdeSiniri)
{
    public bool Https => Environment.GetEnvironmentVariable("TABLETDECK_HTTPS") == "1";
    public int Port => int.TryParse(Environment.GetEnvironmentVariable("TABLETDECK_PORT"), out var p) ? p : VarsayilanPort;
    public string Bind => Environment.GetEnvironmentVariable("TABLETDECK_BIND") ?? "127.0.0.1";
}

/// <summary>Sunucu kurulumu, oturum çerezi, hesap uçları (/api/hesap/*) ve istek yardımcıları. Güvenlik başlıkları ve hata eşlemesi Uclar.Koru'dadır.</summary>
public static class DeckWeb
{
    public static WebApplicationBuilder Olustur(string[] args, WebAyar ayar)
    {
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
        b.WebHost.UseUrls($"http://{ayar.Bind}:{ayar.Port}");
        b.WebHost.ConfigureKestrel(k => { k.Limits.MaxRequestBodySize = ayar.GovdeSiniri; k.AddServerHeader = false; });
        b.Services.Configure<JsonOptions>(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = null; o.SerializerOptions.DictionaryKeyPolicy = null;
            o.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        });
        b.Services.AddSingleton(ayar);
        b.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; });
        // Her istek için bilgi satırı yazılmasın; uyarı ve hatalar kalır.
        b.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        return b;
    }

    /// <summary>Hesap hizmeti ve veritabanı.</summary>
    public static void Hizmetler(WebApplicationBuilder b, string yasalSurum) =>
        b.Services.AddSingleton(_ => new DeckKimlik(new Veritabani(() => DeckOrtam.Dsn()), yasalSurum));

    // ---------------------------------------------------------------- oturum
    static string Anahtar(this HttpContext c) => c.Request.Cookies[DeckKimlik.Cerez] ?? "";
    public static void CerezSil(this HttpContext c) => c.Response.Cookies.Delete(DeckKimlik.Cerez, new CookieOptions { Path = "/", Secure = c.Request.IsHttps });
    public static Task<Hesap?> BenVarsa(this HttpContext c, DeckKimlik k) => k.OturumVarsaAsync(c.Anahtar());
    public static Task<Hesap> Ben(this HttpContext c, DeckKimlik k) => k.OturumAsync(c.Anahtar());

    /// <summary>"Girişi hatırla": 30 günlük kalıcı çerez. Değilse oturum çerezi: uygulama/tarayıcı kapanınca silinir, sonraki açılışta giriş istenir.</summary>
    static void CerezYaz(HttpContext c, string anahtar, bool https, bool hatirla = false) =>
        c.Response.Cookies.Append(DeckKimlik.Cerez, anahtar, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = https || c.Request.IsHttps, MaxAge = hatirla ? DeckKimlik.HatirlaSure : null, Path = "/" });

    /// <summary>/api/hesap/* uçları.</summary>
    public static void HesapUclari(WebApplication app)
    {
        var api = app.MapGroup("/api/hesap");
        static IResult Tamam(object? ek = null) => Results.Json(ek ?? new { ok = true });

        api.MapGet("/durum", async (HttpContext c, DeckKimlik k) =>
        {
            // Hesap veritabanı hiç kurulmadıysa (yeni kurulum) panel hesapsız çalışır; istek beklemez, hata vermez
            if (DeckOrtam.Adres() is null) return Results.Json(new { app = "tabletdeck", appName = "TabletDeck", required = false, accounts = false, me = (object?)null, legal = k.YasalSurum });
            var h = await c.BenVarsa(k);
            return Results.Json(new Dictionary<string, object?>
            {
                ["app"] = "tabletdeck", ["appName"] = "TabletDeck", ["required"] = false, ["hasAdmin"] = await k.HesapVarMiAsync(), ["me"] = h?.Sozluk(), ["legal"] = k.YasalSurum
            });
        });
        api.MapPost("/kayit", async (HttpContext c, DeckKimlik k, WebAyar a) =>
        {
            var g = await c.Govde();
            if (g.S("consent") != k.YasalSurum)
                return Results.Json(new { error = "Kayıt için kullanım koşullarını ve KVKK aydınlatma metnini onaylamalısınız." }, statusCode: 400);
            // Kayıt ve ardından giriş kapıdan bir kez geçer: hesap açılıp giriş "yoğun" diye dönmesin
            return await k.KapidaAsync(c.Ip(), async () =>
            {
                var r = await k.KayitAsync(g.S("username"), g.S("name"), g.S("password"), g.S("email"), g.S("phone"), c.Ip());
                await k.DenetimAsync(null, "yasal_onay", "hesap:" + (g.S("username") ?? "").Trim().ToLowerInvariant(), new { surum = k.YasalSurum, metinler = new[] { "kvkk_aydinlatma", "kullanim_kosullari" } }, c.Ip());
                if (r.Durum == "etkin") CerezYaz(c, await k.GirisAsync(g.S("username"), g.S("password"), c.Ip(), c.Request.Headers.UserAgent.ToString()), a.Https);
                return Tamam(new { ok = true, status = r.Durum, first = r.IlkHesap });
            });
        });
        api.MapPost("/giris", async (HttpContext c, DeckKimlik k, WebAyar a) =>
        {
            var g = await c.Govde(); var hatirla = g.B("remember") == true;
            CerezYaz(c, await k.GirisAsync(g.S("username"), g.S("password"), c.Ip(), c.Request.Headers.UserAgent.ToString(), hatirla), a.Https, hatirla);
            return Tamam();
        });
        api.MapPost("/cikis", async (HttpContext c, DeckKimlik k) =>
        {
            await k.CikisAsync(c.Anahtar()); c.CerezSil(); return Tamam();
        });
        api.MapPost("/parola", async (HttpContext c, DeckKimlik k) =>
        {
            var g = await c.Govde(); await k.ParolaDegistirAsync(await c.Ben(k), c.Anahtar(), g.S("current"), g.S("new"), c.Ip()); return Tamam();
        });
        api.MapGet("/profil", async (HttpContext c, DeckKimlik k) => Results.Json(await k.ProfilAsync(await c.Ben(k))));
        api.MapPost("/profil", async (HttpContext c, DeckKimlik k) => { var g = await c.Govde(); await k.ProfilKaydetAsync(await c.Ben(k), g, c.Ip()); return Tamam(); });
        api.MapPost("/kapat", async (HttpContext c, DeckKimlik k) =>
        {
            var g = await c.Govde(); await k.HesabimiKapatAsync(await c.Ben(k), g.S("password"), c.Ip());
            c.CerezSil(); return Tamam();
        });
        api.MapGet("/hesaplar", async (HttpContext c, DeckKimlik k) => Results.Json(await k.HesaplarAsync(await c.Ben(k))));
        api.MapPost("/hesaplar/{id:long}", async (HttpContext c, DeckKimlik k, long id) =>
        {
            // Uygulama içinden yalnız hesap açılır/kapanır; düzey (rol) yalnız yönetimden değişir.
            var g = await c.Govde();
            if (!string.IsNullOrEmpty(g.S("level"))) throw new KimlikHatasi("Hesap düzeyi bu ekrandan değiştirilmez.");
            await k.HesapKararAsync(await c.Ben(k), id, g.S("status"), c.Ip()); return Tamam();
        });
        api.MapGet("/denetim", async (HttpContext c, DeckKimlik k) => Results.Json(await k.DenetimListesiAsync(await c.Ben(k))));
    }

    // ---------------------------------------------------------------- istek yardımcıları
    public static IPAddress? Ip(this HttpContext c) => c.Connection.RemoteIpAddress is { } a && a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : c.Connection.RemoteIpAddress;
    /// <summary>JSON gövde (nesne olmalı).</summary>
    public static async Task<JsonObject> Govde(this HttpContext c)
    {
        JsonNode? n;
        try { n = await JsonNode.ParseAsync(c.Request.Body); } catch (JsonException) { n = null; }
        return n as JsonObject ?? throw new KimlikHatasi("JSON veri gerekli.");
    }

    // JsonObject okuyucuları (tür esnek)
    public static string? S(this JsonObject o, string k) => o[k] switch
    {
        null => null, JsonValue v when v.TryGetValue<string>(out var s) => s, JsonValue v => v.ToJsonString().Trim('"'), var x => x.ToJsonString(),
    };
    public static bool? B(this JsonObject o, string k) => o[k] switch
    {
        null => null, JsonValue v when v.TryGetValue<bool>(out var b) => b, JsonValue v when v.TryGetValue<long>(out var l) => l != 0,
        JsonValue v when v.TryGetValue<string>(out var s) => s is "1" or "true", _ => true,
    };
}
