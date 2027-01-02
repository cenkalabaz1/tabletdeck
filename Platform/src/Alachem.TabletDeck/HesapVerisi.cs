using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>
/// Giriş yapan kişinin TabletDeck kişiselleştirmesi (Veriler\hesap-verisi.json, kullanıcı adıyla). Panel geneli belgeler (Depo) iPad girişsiz
/// kumanda edebilsin diye hesaba bölünmez; hesap yalnız kişiye ait görünümü ve küçük araçları taşır.
/// Uçlar /api/hesap/ altında: panel yetkisi + eski yerel hesap oturumu ister, hata eşlemesi Uclar.Koru'da.
/// </summary>
public static class HesapVerisi
{
    public const int EnFazlaBayt = 256 * 1024;

    /// <summary>Hesaba yazılabilen alanlar; başka alan gelirse atılır (katalog, modül ayarları, entegrasyonlar buraya girmez).</summary>
    public static readonly string[] Alanlar = ["view", "slots", "note", "tasks", "focus", "profiles", "routines", "sessions", "since"];

    public static JsonObject Suz(JsonObject veri)
    {
        var sonuc = new JsonObject();
        foreach (var a in Alanlar) if (veri.TryGetPropertyValue(a, out var d)) sonuc[a] = d?.DeepClone();
        return sonuc;
    }

    const string Dosya = "hesap-verisi.json"; static readonly object Kilit = new();
    static JsonObject Hepsi() => Veri.OkuSaglam(Dosya) ?? [];
    internal static JsonObject? Kayit(string kullanici) { lock (Kilit) return Hepsi()[kullanici] as JsonObject; }
    public static void Sil(string kullanici) { lock (Kilit) { var h = Hepsi(); if (h.Remove(kullanici)) Veri.YazSaglam(Dosya, h); } }

    /// <summary>Yazar; aynı içerikse yazmaz. bilinen verilirse (Var) ve arada başka cihaz yazdıysa Cakisma.</summary>
    internal static (bool Degisti, string Ozet) Yaz(string kullanici, JsonObject veri, (bool Var, string? Ozet) bilinen = default)
    {
        var temiz = Suz(veri); var metin = temiz.ToJsonString();
        if (Encoding.UTF8.GetByteCount(metin) > EnFazlaBayt) throw new KimlikHatasi("Kişiselleştirme en çok 256 KB olabilir.");
        var ozet = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(metin)));
        lock (Kilit)
        {
            var h = Hepsi(); var eski = J.S(h[kullanici]?["ozet"]);
            if (eski == ozet) return (false, ozet);
            if (bilinen.Var && bilinen.Ozet != eski) throw new Cakisma("Kişiselleştirmen başka bir cihazda değişti.");
            h[kullanici] = new JsonObject { ["veri"] = temiz, ["ozet"] = ozet, ["zaman"] = DateTime.UtcNow.ToString("O") }; Veri.YazSaglam(Dosya, h);
            return (true, ozet);
        }
    }

    /// <summary>Eski veritabanından gelenler; burada kaydı olan kişininki değişmez.</summary>
    internal static void EskileriAl(IEnumerable<(string Kullanici, string Veri, string Ozet)> eskiler)
    {
        lock (Kilit)
        {
            var h = Hepsi(); var n = h.Count;
            foreach (var (k, v, o) in eskiler) if (!h.ContainsKey(k)) h[k] = new JsonObject { ["veri"] = JsonNode.Parse(v), ["ozet"] = o, ["zaman"] = DateTime.UtcNow.ToString("O") };
            if (h.Count > n) Veri.YazSaglam(Dosya, h);
        }
    }

    public static void Bagla(WebApplication app)
    {
        app.MapGet("/api/hesap/veri", async (HttpContext c, DeckKimlik k) =>
        {
            var h = await c.Ben(k); await Depo.Ana.GecAsync();   // eski kaydı alınmamış kişiye "kayıt yok" denirse tarayıcı boşunu yazardı
            return Kayit(h.KullaniciAdi) is { } s
                ? Results.Json(new { data = s["veri"], hash = J.S(s["ozet"]), updated = J.S(s["zaman"]), me = h.Sozluk() })
                : Results.Json(new { data = (object?)null, me = h.Sozluk() });
        });

        // knownHash: istemcinin en son gördüğü kayıt (null: hiç kayıt yoktu). Arada başka cihaz yazdıysa 409; istemci yenisini alıp kendi değişikliğini üstüne uygular.
        app.MapPost("/api/hesap/veri", async (HttpContext c, DeckKimlik k) =>
        {
            var h = await c.Ben(k); await Depo.Ana.GecAsync();
            var g = await c.Govde();
            if (g["data"] is not JsonObject ham) throw new KimlikHatasi("Kişiselleştirme bir JSON nesnesi olmalı.");
            var (degisti, ozet) = Yaz(h.KullaniciAdi, ham, (g.ContainsKey("knownHash"), g.S("knownHash")));
            return Results.Json(new { ok = true, changed = degisti, hash = ozet });
        });

        app.MapPost("/api/hesap/veri/sil", async (HttpContext c, DeckKimlik k) =>
        {
            var h = await c.Ben(k); await Depo.Ana.GecAsync(); Sil(h.KullaniciAdi);
            await k.DenetimAsync(h.Id, "hesap_verisi_silindi", "hesap:" + h.Id, null, c.Ip());
            return Results.Json(new { ok = true });
        });

        // Hesabı kapat: önce parola doğrulanıp hesap kapanır, sonra hesaptaki kişiselleştirme silinir.
        app.MapPost("/api/hesap/veri/hesabi-kapat", async (HttpContext c, DeckKimlik k) =>
        {
            var h = await c.Ben(k);
            var g = await c.Govde();
            await k.HesabimiKapatAsync(h, g.S("password"), c.Ip());
            Sil(h.KullaniciAdi);
            c.Response.Cookies.Delete(DeckKimlik.Cerez, new CookieOptions { Path = "/" });
            return Results.Json(new { ok = true });
        });
    }
}
