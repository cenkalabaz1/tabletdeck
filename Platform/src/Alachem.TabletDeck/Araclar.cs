using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Alachem.TabletDeck;

/// <summary>İsteğe bağlı uyarılar ve bileşen enerji tahmini (player_tools.py). Ayarlar "oyuncu" belgesinde.</summary>
public static class Oyuncu
{
    static readonly object Kilit = new();
    static JsonObject? veri;
    static (double An, double Watt)? sonGuc; static double sonrakiPil, sonKayit = double.MinValue;
    static readonly Dictionary<string, double> Bekleyen = [], Bekleme = [];
    static readonly JsonObject Canli = new() { ["battery"] = new JsonObject { ["available"] = false }, ["power"] = null, ["sourceReady"] = false, ["alerts"] = new JsonArray(), ["active"] = new JsonArray() };
    static double Mono() => Environment.TickCount64 / 1000.0;

    static JsonObject Varsayilan() => new()
    {
        ["thresholds"] = new JsonObject { ["cpuTemperature"] = 95, ["temperature"] = 88, ["ram"] = 92, ["vram"] = 95 },
        ["holdSeconds"] = 15, ["tariff"] = 0, ["frameTarget"] = 60, ["energy"] = new JsonObject { ["day"] = "", ["kwh"] = 0, ["seconds"] = 0 }, ["history"] = new JsonArray(),
    };
    static double Ust(string k) => k == "cpuTemperature" ? 110 : k == "temperature" ? 105 : 100;
    static bool Negatifsiz(JsonObject o, params string[] k) => k.All(x => J.Sayi(o[x], out var v) && v >= 0);

    /// <summary>Bellekteki kopyayı bırakır; sonraki okuma Depo'dan gelir.</summary>
    public static void Unut() { lock (Kilit) veri = null; }
    static JsonObject Yukle()
    {
        if (veri is not null) return veri;
        veri = Varsayilan(); var ham = Depo.Ana.Al("oyuncu");
        if (ham is JsonObject r)
        {
            foreach (var (k, a, u) in new[] { ("tariff", 0.0, 1000.0), ("holdSeconds", 5, 120), ("frameTarget", 20, 500) })
                if (J.Sayi(r[k], out var v) && v >= a && v <= u) veri[k] = r[k]!.DeepClone();
            if (r["thresholds"] is JsonObject t)
                foreach (var (k, v) in t)
                    if (J.Nesne(veri["thresholds"]).ContainsKey(k) && J.Sayi(v, out var d) && d >= 40 && d <= Ust(k)) veri["thresholds"]![k] = v!.DeepClone();
            if (r["energy"] is JsonObject e && J.Metin(e["day"]) && Negatifsiz(e, "kwh", "seconds"))
                veri["energy"] = new JsonObject { ["day"] = J.K(e["day"]), ["kwh"] = J.K(e["kwh"]), ["seconds"] = J.K(e["seconds"]) };
            if (r["history"] is JsonArray h)
                veri["history"] = J.DiziYap(h.OfType<JsonObject>().Where(x => J.Metin(x["day"]) && Negatifsiz(x, "kwh", "seconds")).Take(7).Select(x => (JsonNode?)x.DeepClone()));
        }
        return veri;
    }

    public static void Kaydet() { lock (Kilit) if (veri is not null) { Depo.Ana.Kaydet("oyuncu", veri); sonKayit = Mono(); } }

    public static JsonObject Ayarla(JsonNode? govde)
    {
        lock (Kilit)
        {
            var deger = (JsonObject)Yukle().DeepClone();
            string[] izinli = ["thresholds", "holdSeconds", "tariff", "frameTarget", "resetEnergy", "clearAlerts"];
            if (govde is not JsonObject body || body.Any(kv => !izinli.Contains(kv.Key))) throw new DeckHatasi("Geçersiz araç ayarı");
            if (body.ContainsKey("thresholds"))
            {
                if (body["thresholds"] is not JsonObject t || !t.Select(kv => kv.Key).ToHashSet().SetEquals(J.Nesne(Varsayilan()["thresholds"]).Select(kv => kv.Key))) throw new DeckHatasi("Uyarı eşikleri geçersiz");
                foreach (var (k, v) in t) if (!J.Sayi(v, out var d) || d < 40 || d > Ust(k)) throw new DeckHatasi("Uyarı eşiği aralık dışında");
                deger["thresholds"] = t.DeepClone();
            }
            foreach (var (k, a, u) in new[] { ("holdSeconds", 5.0, 120.0), ("tariff", 0, 1000), ("frameTarget", 20, 500) })
                if (body.ContainsKey(k))
                {
                    if (!J.Sayi(body[k], out var v) || v < a || v > u) throw new DeckHatasi("Araç değeri aralık dışında");
                    deger[k] = body[k]!.DeepClone();
                }
            foreach (var k in new[] { "resetEnergy", "clearAlerts" }) if (body.ContainsKey(k) && !J.Mantik(body[k])) throw new DeckHatasi("Geçersiz sıfırlama seçimi");
            veri = deger;
            if (J.Dogru(body["resetEnergy"])) { veri["energy"] = new JsonObject { ["day"] = DateTime.Now.ToString("yyyy-MM-dd"), ["kwh"] = 0, ["seconds"] = 0 }; sonGuc = null; }
            if (J.Dogru(body["clearAlerts"])) Canli["alerts"] = new JsonArray();
            if (body.ContainsKey("thresholds") || body.ContainsKey("holdSeconds")) Bekleyen.Clear();
            Depo.Ana.Kaydet("oyuncu", veri); sonKayit = Mono();
            return Anlik();
        }
    }

    static JsonObject PilDurumu()
    {
        var p = Yerel.Pil();
        if (p is not { } b) return new JsonObject { ["available"] = false, ["reason"] = "Bu PC pil bilgisi sağlamıyor." };
        return new JsonObject { ["available"] = true, ["percent"] = b.Yuzde is >= 0 and <= 100 ? b.Yuzde : null, ["plugged"] = b.Takili, ["seconds"] = b.Saniye is >= 0 and < 0xFFFFFFFF ? b.Saniye : null };
    }

    public static void KapilarDegisti()
    {
        lock (Kilit)
        {
            if (!Kapi.Acik("energy")) { sonGuc = null; Canli["power"] = null; }
            if (!Kapi.Acik("alerts")) { Bekleyen.Clear(); Canli["active"] = new JsonArray(); }
        }
    }

    public static void Gozle(JsonObject durum, double? an = null)
    {
        var simdi = an ?? J.Simdi();
        lock (Kilit)
        {
            var d = Yukle(); var enerji = Kapi.Acik("energy"); var uyari = Kapi.Acik("alerts");
            var kaynak = (Kapi.Acik("system") || (Kapi.Acik("fps") && J.Dogru(J.Nesne(durum["gameDetection"])["active"]))) && J.Sayi(durum["updated"], out var guncel) && simdi - guncel is >= 0 and < 12;
            Canli["sourceReady"] = kaynak;
            if (enerji && Kapi.Etkilesimli && simdi >= sonrakiPil)
            {
                try { Canli["battery"] = PilDurumu(); } catch (Exception) { Canli["battery"] = new JsonObject { ["available"] = false, ["reason"] = "Pil bilgisi okunamadı." }; }
                sonrakiPil = simdi + 30;
            }
            if (enerji && kaynak && new[] { "cpuPower", "gpuPower" }.All(k => J.Sayi(durum[k], out var v) && v is >= 0 and <= 3000))
            {
                var gun = DateTimeOffset.FromUnixTimeMilliseconds((long)(simdi * 1000)).ToLocalTime().ToString("yyyy-MM-dd");
                var e = (JsonObject)d["energy"]!;
                if (J.S(e["day"]) != gun)
                {
                    if (!string.IsNullOrEmpty(J.S(e["day"]))) d["history"] = J.DiziYap(new[] { e.DeepClone() }.Concat(J.Dizi(d["history"]).Select(x => x?.DeepClone())).Take(7));
                    d["energy"] = e = new JsonObject { ["day"] = gun, ["kwh"] = 0, ["seconds"] = 0 }; sonGuc = null;
                }
                var watt = J.Sayi(durum["cpuPower"])!.Value + J.Sayi(durum["gpuPower"])!.Value; Canli["power"] = watt;
                var ornek = (J.Sayi(durum["updated"])!.Value, watt);
                if (sonGuc is { } s)
                {
                    var dt = ornek.Item1 - s.An;
                    if (dt > 0 && dt <= 15) { e["kwh"] = J.Sayi(e["kwh"])!.Value + (ornek.watt + s.Watt) / 2 * dt / 3600000; e["seconds"] = J.Sayi(e["seconds"])!.Value + dt; }
                }
                sonGuc = ornek;
                if (Mono() - sonKayit >= 60) Kaydet();
            }
            else { sonGuc = null; Canli["power"] = null; }
            var aktif = new JsonArray(); Canli["active"] = aktif;
            if (uyari && kaynak)
            {
                var esik = (JsonObject)d["thresholds"]!; var degerler = new Dictionary<string, double?>();
                foreach (var (k, _) in esik) degerler[k] = J.Sayi(durum[k]);
                degerler["vram"] = J.Sayi(durum["vramTotal"], out var top) && top > 0 && J.Sayi(durum["vramUsed"], out var kul) ? kul / top * 100 : null;
                var tut = J.Sayi(d["holdSeconds"]) ?? 15;
                foreach (var (k, en) in esik)
                {
                    var sinir = J.Sayi(en) ?? double.MaxValue;
                    if (degerler[k] is double v && v >= sinir)
                    {
                        if (!Bekleyen.ContainsKey(k)) Bekleyen[k] = simdi;
                        if (simdi - Bekleyen[k] >= tut)
                        {
                            var dv = k == "vram" ? (JsonNode?)v : durum[k]?.DeepClone();
                            aktif.Add(new JsonObject { ["key"] = k, ["value"] = dv, ["threshold"] = en!.DeepClone() });
                            if (simdi - Bekleme.GetValueOrDefault(k, 0) >= 60)
                            {
                                Canli["alerts"] = J.DiziYap(new JsonNode?[] { new JsonObject { ["key"] = k, ["value"] = dv?.DeepClone(), ["threshold"] = en.DeepClone(), ["at"] = simdi } }.Concat(J.Dizi(Canli["alerts"]).Select(x => x?.DeepClone())).Take(30));
                                Bekleme[k] = simdi;
                            }
                        }
                    }
                    else Bekleyen.Remove(k);
                }
            }
            else Bekleyen.Clear();
        }
    }

    public static JsonObject Anlik()
    {
        lock (Kilit)
        {
            var o = (JsonObject)Yukle().DeepClone();
            foreach (var (k, v) in Canli) o[k] = v?.DeepClone();
            o["cost"] = (J.Sayi(o["energy"]?["kwh"]) ?? 0) * (J.Sayi(o["tariff"]) ?? 0);
            return o;
        }
    }
}

/// <summary>İsteğe bağlı masa araçları: odak, not, görev, klasör, ağ sağlığı, rutin, profil, oturum (desk_widgets.py). "masa" belgesinde.</summary>
public static partial class Masa
{
    static readonly Dictionary<string, (string Ad, string Ip, int Port)> Hedefler = new() { ["cloudflare"] = ("Cloudflare", "1.1.1.1", 443), ["google"] = ("Google DNS", "8.8.8.8", 443) };
    static readonly object Kilit = new();
    static JsonObject? veri; static JsonObject? aktifOturum;
    static readonly JsonObject Saglik = new() { ["enabled"] = false, ["target"] = "cloudflare", ["samples"] = new JsonArray(), ["paused"] = "Ölçüm kapalı" };

    static JsonObject VarsayilanGorunum() => new()
    {
        ["theme"] = "dark", ["accent"] = "mint", ["density"] = "comfortable", ["columns"] = "auto", ["titles"] = new JsonObject(), ["sizes"] = new JsonObject(), ["heights"] = new JsonObject(), ["collapsed"] = new JsonArray(), ["backdrop"] = "live",
        ["order"] = J.DiziYap(Sema.Moduller), ["system"] = Sema.SistemVarsayilan(),
    };

    static string Kimlik() => Guid.NewGuid().ToString("N")[..16];
    static string Metin(JsonNode? d, int sinir)
    {
        var s = J.S(d);
        if (s is null || s.Length > sinir) throw new DeckHatasi("Metin çok uzun veya geçersiz");
        return s.Trim();
    }
    static JsonNode Sayi(JsonNode? d, double a, double u)
    {
        if (!J.Sayi(d, out var v) || v < a || v > u) throw new DeckHatasi("Değer izin verilen aralıkta değil");
        return d!.DeepClone();
    }

    /// <summary>Bellekteki kopyayı bırakır; sonraki okuma Depo'dan gelir.</summary>
    public static void Unut() { lock (Kilit) veri = null; }
    static JsonObject Yukle()
    {
        if (veri is not null) return veri;
        veri = Depo.Ana.Nesne("masa");
        foreach (var (k, v) in new Dictionary<string, Func<JsonNode>>
        {
            ["version"] = () => 0, ["focus"] = () => new JsonObject { ["running"] = false, ["remaining"] = 1500, ["duration"] = 1500, ["end"] = null, ["completed"] = 0 },
            ["note"] = () => "", ["tasks"] = () => new JsonArray(), ["folders"] = () => new JsonArray(), ["sessions"] = () => new JsonArray(), ["routines"] = () => new JsonArray(), ["profiles"] = () => new JsonArray(), ["view"] = VarsayilanGorunum,
        })
            if (!veri.ContainsKey(k)) veri[k] = v();
        Depo.Ana.Baslangic("masa", veri); var gorunum = (JsonObject)veri["view"]!;
        if (!gorunum.ContainsKey("system")) gorunum["system"] = Sema.SistemVarsayilan();
        var sira = (JsonArray)gorunum["order"]!;
        var eksik = Sema.Moduller.Where(k => !J.Metinler(sira).Contains(k) && k != "requirements").ToList();
        if (eksik.Count > 0) { foreach (var e in eksik) sira.Add(e); Kaydet(); }
        if (!J.Metinler(sira).Contains("requirements")) { sira.Insert(0, "requirements"); Kaydet(); }
        return veri;
    }

    static void Kaydet()
    {
        veri!["version"] = (long)(J.Sayi(veri["version"]) ?? 0) + 1;
        Depo.Ana.Kaydet("masa", veri);
    }

    public static JsonObject GorunumDogrula(JsonNode? deger)
    {
        if (deger is not JsonObject d) throw new DeckHatasi("Düzen geçersiz");
        var v = VarsayilanGorunum(); var sonuc = J.Birlestir(v, d);
        if (sonuc.Any(kv => !v.ContainsKey(kv.Key))) throw new DeckHatasi("Bilinmeyen düzen alanı");
        if (J.S(sonuc["theme"]) is not ("dark" or "black" or "light" or "system") || J.S(sonuc["accent"]) is not ("mint" or "blue" or "violet" or "amber" or "rose") || J.S(sonuc["density"]) is not ("comfortable" or "compact") || J.S(sonuc["columns"]) is not ("auto" or "1" or "2") || J.S(sonuc["backdrop"]) is not ("live" or "plain"))
            throw new DeckHatasi("Görünüm seçimi geçersiz");
        if (sonuc["system"] is not JsonObject s || !s.Select(kv => kv.Key).ToHashSet().SetEquals(["gauges", "metrics", "hideUnavailable"]) || !J.Mantik(s["hideUnavailable"])) throw new DeckHatasi("Sistem kartı ayarı geçersiz");
        foreach (var (k, izin) in new[] { ("gauges", new[] { "cpu", "gpu", "ram", "vram" }), ("metrics", Sema.SistemOlculeri) })
            if (s[k] is not JsonArray l || l.Any(x => !J.Metin(x) || !izin.Contains(J.S(x))) || l.Count != l.Select(J.S).Distinct().Count()) throw new DeckHatasi("Sistem göstergesi seçimi geçersiz");
        if (J.Dizi(s["gauges"]).Count == 0 && J.Dizi(s["metrics"]).Count == 0) throw new DeckHatasi("Sistem kartında en az bir veri seç");
        foreach (var k in new[] { "titles", "sizes", "heights" }) if (sonuc[k] is not JsonObject o || o.Any(kv => !Sema.Moduller.Contains(kv.Key))) throw new DeckHatasi("Kart ayarı geçersiz");
        if (((JsonObject)sonuc["titles"]!).Any(kv => J.S(kv.Value) is not { Length: <= 36 }) || ((JsonObject)sonuc["sizes"]!).Any(kv => J.S(kv.Value) is not ("third" or "half" or "wide" or "full" or "auto"))) throw new DeckHatasi("Kart boyutu veya adı geçersiz");
        // Kart yüksekliği: s/m/l/xl sabit yükseklik (içerik kayar); yoksa içeriğe göre.
        if (((JsonObject)sonuc["heights"]!).Any(kv => J.S(kv.Value) is not ("s" or "m" or "l" or "xl"))) throw new DeckHatasi("Kart yüksekliği geçersiz");
        if (sonuc["collapsed"] is not JsonArray c || c.Any(x => !J.Metin(x) || !Sema.Moduller.Contains(J.S(x)))) throw new DeckHatasi("Daraltma ayarı geçersiz");
        if (sonuc["order"] is not JsonArray sira || sira.Any(x => !J.Metin(x) || !Sema.Moduller.Contains(J.S(x))) || sira.Count != sira.Select(J.S).Distinct().Count()) throw new DeckHatasi("Kart sırası geçersiz");
        var adlar = J.Metinler(sira).ToList(); var yeni = new List<string>();
        if (!adlar.Contains("requirements")) yeni.Add("requirements");
        yeni.AddRange(adlar); yeni.AddRange(Sema.Moduller.Where(k => !adlar.Contains(k) && k != "requirements"));
        sonuc["order"] = J.DiziYap(yeni);
        return (JsonObject)sonuc.DeepClone();
    }

    static void OdakKapat(JsonObject d, double simdi)
    {
        var f = (JsonObject)d["focus"]!;
        if (J.Dogru(f["running"]) && (J.Sayi(f["end"]) ?? 0) <= simdi)
        {
            f["running"] = false; f["remaining"] = 0; f["end"] = null; f["completed"] = (long)(J.Sayi(f["completed"]) ?? 0) + 1; Kaydet();
        }
    }

    /// <summary>Yalnız odak sayacı (üst çubuk, hızlı panel ve masaüstü izleyici için hafif okuma).</summary>
    public static JsonObject Odak()
    {
        lock (Kilit)
        {
            var d = Yukle(); OdakKapat(d, J.Simdi()); var f = (JsonObject)d["focus"]!.DeepClone();
            if (J.Dogru(f["running"])) f["remaining"] = (long)Math.Max(0, Math.Ceiling(J.Sayi(f["end"])!.Value - J.Simdi()));
            return f;
        }
    }

    /// <summary>Kısayol tuşu: sayaç çalışıyorsa duraklatır, yarıda kaldıysa sürdürür, yoksa 25 dakikalık odak başlatır.</summary>
    public static void OdakGecis()
    {
        var f = Odak(); double kalan = J.Sayi(f["remaining"]) ?? 0, sure = J.Sayi(f["duration"]) ?? 1500;
        var eylem = J.Dogru(f["running"]) ? "focus-pause" : kalan > 0 && kalan < sure ? "focus-resume" : "focus-start";
        Eylem(new JsonObject { ["action"] = eylem, ["minutes"] = 25 });
    }

    public static JsonObject Anlik()
    {
        lock (Kilit)
        {
            var d = Yukle(); OdakKapat(d, J.Simdi()); var o = (JsonObject)d.DeepClone();
            var f = (JsonObject)o["focus"]!;
            if (J.Dogru(f["running"])) f["remaining"] = (long)Math.Max(0, Math.Ceiling(J.Sayi(f["end"])!.Value - J.Simdi()));
            o["health"] = Saglik.DeepClone();
            o["targets"] = new JsonArray(Hedefler.Select(kv => (JsonNode?)new JsonObject { ["id"] = kv.Key, ["name"] = kv.Value.Ad }).ToArray());
            if (aktifOturum is not null) { var c = (JsonObject)aktifOturum.DeepClone(); c["duration"] = Math.Max(0, J.Simdi() - J.Sayi(aktifOturum["start"])!.Value); o["currentSession"] = c; }
            return o;
        }
    }

    [GeneratedRegex("^[a-zA-Z]:$")] private static partial Regex SurucuRe();
    static string YerelKlasor(JsonNode? deger)
    {
        var s = J.S(deger);
        if (s is null || s.Length > 1024 || s.StartsWith(@"\\") || s.StartsWith("//")) throw new DeckHatasi("Yerel klasör yolu gir");
        if (!Path.IsPathFullyQualified(s) || !SurucuRe().IsMatch(Path.GetPathRoot(s)!.TrimEnd('\\', '/'))) throw new DeckHatasi("C:\\ gibi yerel disk yolu gerekli");
        if (!Directory.Exists(s) && !File.Exists(s)) throw new DirectoryNotFoundException("Sistem belirtilen yolu bulamıyor: '" + s + "'");
        var p = Dosya.Coz(s);
        if (!SurucuRe().IsMatch(Path.GetPathRoot(p)!.TrimEnd('\\')) || !Directory.Exists(p)) throw new DeckHatasi("Klasör artık bulunamıyor");
        return p;
    }

    static JsonObject? Bul(JsonNode? liste, JsonNode? id) => J.Dizi(liste).OfType<JsonObject>().FirstOrDefault(v => J.Esit(v["id"], id));

    public static JsonObject Eylem(JsonNode? govde)
    {
        if (govde is not JsonObject body) throw new DeckHatasi("İstek geçersiz");
        var op = J.S(body["action"]); var simdi = J.Simdi();
        lock (Kilit)
        {
            var d = Yukle(); OdakKapat(d, simdi);
            var f = (JsonObject)d["focus"]!;
            switch (op)
            {
                case "onboarding-complete":
                {
                    var gorunum = GorunumDogrula(body["view"] ?? throw new KeyNotFoundException("view"));
                    if (body["modules"] is not JsonObject mod || !mod.Select(kv => kv.Key).ToHashSet().SetEquals(Sema.Moduller) || mod.Any(kv => !J.Mantik(kv.Value))) throw new DeckHatasi("Modülleri seç");
                    lock (Kutuphane.Mutex)
                    {
                        Kutuphane.AyarDegistir(new JsonObject { ["slots"] = body.ContainsKey("slots") ? body["slots"]!.DeepClone() : new JsonArray(), ["modules"] = mod.DeepClone(), ["profileName"] = body.ContainsKey("name") ? body["name"]?.DeepClone() : "", ["performance"] = new JsonObject { ["economical"] = true } });
                        d["view"] = gorunum; Kaydet();
                        Kutuphane.Config["onboardingComplete"] = true; Kutuphane.Config["initialized"] = true; Kutuphane.Kaydet();
                    }
                    return Anlik();
                }
                case "view": d["view"] = GorunumDogrula(body["view"] ?? throw new KeyNotFoundException("view")); break;
                case "focus-start":
                {
                    var dk = J.Sayi(Sayi(body.ContainsKey("minutes") ? body["minutes"] : 25, 1, 180))!.Value; var sn = (long)Math.Round(dk * 60, MidpointRounding.ToEven);
                    f["running"] = true; f["remaining"] = sn; f["duration"] = sn; f["end"] = simdi + sn; break;
                }
                case "focus-pause":
                    if (J.Dogru(f["running"])) f["remaining"] = (long)Math.Max(0, Math.Ceiling(J.Sayi(f["end"])!.Value - simdi));
                    f["running"] = false; f["end"] = null; break;
                case "focus-resume":
                    if ((J.Sayi(f["remaining"]) ?? 0) <= 0) throw new DeckHatasi("Yeni bir süre seç");
                    f["running"] = true; f["end"] = simdi + J.Sayi(f["remaining"])!.Value; break;
                case "focus-reset": f["running"] = false; f["end"] = null; f["remaining"] = J.K(f["duration"]); break;
                case "note": Metin(body["text"], 12000); d["note"] = body["text"]!.DeepClone(); break;
                case "task-add":
                {
                    var baslik = Metin(body["text"], 160); var gorevler = (JsonArray)d["tasks"]!;
                    if (baslik.Length == 0 || gorevler.Count >= 50) throw new DeckHatasi("Görev boş veya 50 görev sınırına ulaşıldı");
                    gorevler.Add(new JsonObject { ["id"] = Kimlik(), ["text"] = baslik, ["done"] = false }); break;
                }
                case "task-toggle" or "task-delete":
                {
                    var g = Bul(d["tasks"], body["id"]) ?? throw new DeckHatasi("Görev bulunamadı");
                    if (op == "task-delete") ((JsonArray)d["tasks"]!).Remove(g); else g["done"] = !J.Dogru(g["done"]);
                    break;
                }
                case "tasks-clear": d["tasks"] = J.DiziYap(J.Dizi(d["tasks"]).Where(v => !J.Dogru(v?["done"])).Select(v => v?.DeepClone())); break;
                case "folder-add":
                {
                    var p = YerelKlasor(body["path"]); var adN = body["name"];
                    var ad = Metin(Dolu(adN) ? adN : (Path.GetFileName(p) is { Length: > 0 } n ? n : p), 48);
                    var kl = (JsonArray)d["folders"]!;
                    if (kl.Count >= 12) throw new DeckHatasi("En fazla 12 klasör ekleyebilirsin");
                    if (!kl.OfType<JsonObject>().Any(v => string.Equals(J.S(v["path"]), p, StringComparison.OrdinalIgnoreCase))) kl.Add(new JsonObject { ["id"] = Kimlik(), ["name"] = ad, ["path"] = p });
                    break;
                }
                case "folder-open" or "folder-delete":
                {
                    var k = Bul(d["folders"], body["id"]) ?? throw new DeckHatasi("Klasör bulunamadı");
                    if (op == "folder-delete") ((JsonArray)d["folders"]!).Remove(k);
                    else { Surec.Ac(YerelKlasor(k["path"])); return new JsonObject { ["opened"] = true }; }
                    break;
                }
                case "folder-defaults":
                {
                    // OneDrive yedeklemesinde Masaüstü ve Belgeler kullanıcı klasöründe değildir; yeri Windows söyler.
                    var kl = (JsonArray)d["folders"]!; var ev = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    foreach (var (etiket, p) in new[] { ("Masaüstü", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)), ("Belgeler", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), ("İndirilenler", Path.Combine(ev, "Downloads")) })
                    {
                        if (Directory.Exists(p) && !kl.OfType<JsonObject>().Any(v => string.Equals(J.S(v["path"]), p, StringComparison.OrdinalIgnoreCase)) && kl.Count < 12) kl.Add(new JsonObject { ["id"] = Kimlik(), ["name"] = etiket, ["path"] = p });
                    }
                    break;
                }
                case "health":
                {
                    var acik = body["enabled"]; var hedef = body.ContainsKey("target") ? J.S(body["target"]) : "cloudflare";
                    if (!J.Mantik(acik) || hedef is null || !Hedefler.ContainsKey(hedef)) throw new DeckHatasi("Ölçüm seçimi geçersiz");
                    Saglik["enabled"] = J.Dogru(acik); Saglik["target"] = hedef; Saglik["samples"] = new JsonArray(); Saglik["paused"] = J.Dogru(acik) ? "Ölçüm bekleniyor" : "Ölçüm kapalı";
                    return Anlik();
                }
                case "routine-save":
                {
                    var ad = Metin(body["name"], 40); var uyg = body.ContainsKey("apps") ? body["apps"] : new JsonArray(); var ses = body["volume"];
                    bool katalogda(JsonNode? x) { lock (Kutuphane.Mutex) return J.Metin(x) && Kutuphane.Katalog.ContainsKey(J.S(x)!); }
                    if (ad.Length == 0 || uyg is not JsonArray ul || ul.Count is < 1 or > 5 || ul.Any(x => !katalogda(x))) throw new DeckHatasi("Rutin için ad ve 1–5 yüklü uygulama seç");
                    if (ses is not null) Sayi(ses, 0, 100);
                    var rl = (JsonArray)d["routines"]!;
                    if (rl.Count >= 8) throw new DeckHatasi("En fazla 8 rutin kaydedebilirsin");
                    rl.Add(new JsonObject { ["id"] = Kimlik(), ["name"] = ad, ["apps"] = J.DiziYap(J.Metinler(ul).Distinct()), ["volume"] = ses?.DeepClone() });
                    break;
                }
                case "routine-run" or "routine-delete":
                {
                    var r = Bul(d["routines"], body["id"]) ?? throw new DeckHatasi("Rutin bulunamadı");
                    if (op == "routine-delete") { ((JsonArray)d["routines"]!).Remove(r); break; }
                    if (!J.Dogru(body["confirm"])) throw new DeckHatasi("Rutini çalıştırma onayı gerekli");
                    var sonuc = new JsonArray();
                    foreach (var k in J.Metinler(r["apps"]))
                    {
                        try { Kutuphane.Baslat(k); sonuc.Add(new JsonObject { ["id"] = k, ["ok"] = true }); }
                        catch (Exception e) when (e is DeckHatasi or IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { sonuc.Add(new JsonObject { ["id"] = k, ["ok"] = false }); }
                    }
                    if (r["volume"] is not null)
                        try { Ses.Degistir(new JsonObject { ["key"] = "volume", ["value"] = r["volume"]!.DeepClone() }); } catch (Exception) { sonuc.Add(new JsonObject { ["id"] = "volume", ["ok"] = false }); }
                    return new JsonObject { ["results"] = sonuc };
                }
                case "profile-save":
                {
                    var ad = Metin(body["name"], 40); var pl = (JsonArray)d["profiles"]!;
                    if (ad.Length == 0 || pl.Count >= 8) throw new DeckHatasi("Ad gir; en fazla 8 profil kaydedebilirsin");
                    var mod = J.Nesne(Kutuphane.ConfigKopya()["modules"]); var moduller = new JsonObject();
                    foreach (var k in Sema.Moduller) moduller[k] = mod.ContainsKey(k) ? mod[k]!.DeepClone() : !Sema.YeniModuller.Contains(k);
                    pl.Add(new JsonObject { ["id"] = Kimlik(), ["name"] = ad, ["view"] = d["view"]!.DeepClone(), ["modules"] = moduller });
                    break;
                }
                case "profile-load" or "profile-delete":
                {
                    var p = Bul(d["profiles"], body["id"]) ?? throw new DeckHatasi("Profil bulunamadı");
                    if (op == "profile-delete") { ((JsonArray)d["profiles"]!).Remove(p); break; }
                    var gorunum = GorunumDogrula(p["view"]);
                    var mod = new JsonObject(); foreach (var y in Sema.YeniModuller) mod[y] = false;
                    foreach (var (k, v) in J.Nesne(p["modules"])) mod[k] = v?.DeepClone();
                    Kutuphane.AyarDegistir(new JsonObject { ["modules"] = mod }); d["view"] = gorunum;
                    break;
                }
                case "profile-import":
                {
                    if (body["profile"] is not JsonObject p || p.Any(kv => kv.Key is not ("view" or "modules"))) throw new DeckHatasi("Profil geçersiz veya izin verilmeyen alan içeriyor");
                    var gorunum = GorunumDogrula(p.ContainsKey("view") ? p["view"] : new JsonObject()); var mods = p.ContainsKey("modules") ? p["modules"] : new JsonObject();
                    if (mods is not JsonObject mo || mo.Any(kv => !Sema.Moduller.Contains(kv.Key) || !J.Mantik(kv.Value))) throw new DeckHatasi("Profil modülleri geçersiz");
                    // İçe aktarılan dosyalar komut, yol, başlangıç kaydı veya anahtar taşıyamaz.
                    var mod = new JsonObject(); if (p.ContainsKey("modules")) foreach (var y in Sema.YeniModuller) mod[y] = false;
                    foreach (var (k, v) in mo) mod[k] = v?.DeepClone();
                    Kutuphane.AyarDegistir(new JsonObject { ["modules"] = mod }); d["view"] = gorunum;
                    break;
                }
                case "sessions-clear":
                    if (!J.Dogru(body["confirm"])) throw new DeckHatasi("Geçmişi silme onayı gerekli");
                    d["sessions"] = new JsonArray(); break;
                default: throw new DeckHatasi("Bilinmeyen araç işlemi");
            }
            Kaydet();
            return Anlik();
        }
    }
    static bool Dolu(JsonNode? n) => n is not null && !(J.Metin(n) && J.S(n)!.Length == 0) && !J.Yanlis(n) && !(J.SayiMi(n) && J.Sayi(n) == 0);

    public static void OturumGozle(JsonObject durum, double? an = null)
    {
        var simdi = an ?? J.Simdi();
        var oyunD = J.Nesne(durum["gameDetection"]); var oyun = J.Dogru(oyunD["active"]) ? oyunD["game"] as JsonObject : null;
        lock (Kilit)
        {
            var d = Yukle();
            if (aktifOturum is not null && (oyun is null || !J.Esit(aktifOturum["pid"], oyun["pid"])))
            {
                var kayit = aktifOturum; kayit["end"] = simdi; kayit["duration"] = Math.Max(0, simdi - J.Sayi(kayit["start"])!.Value);
                var toplam = J.Sayi(kayit["fpsSum"]) ?? 0; var adet = J.Sayi(kayit["fpsSamples"]) ?? 0; kayit.Remove("fpsSum"); kayit.Remove("fpsSamples");
                kayit["averageFps"] = adet > 0 ? Math.Round(toplam / adet, 1, MidpointRounding.ToEven) : null;
                d["sessions"] = J.DiziYap(new JsonNode?[] { kayit }.Concat(J.Dizi(d["sessions"]).Select(x => x?.DeepClone())).Take(100));
                aktifOturum = null; Kaydet();
            }
            if (oyun is not null)
            {
                aktifOturum ??= new JsonObject { ["id"] = Kimlik(), ["pid"] = J.K(oyun["pid"]), ["name"] = oyun.ContainsKey("name") ? J.K(oyun["name"]) : "Oyun", ["start"] = simdi, ["fpsSum"] = 0, ["fpsSamples"] = 0, ["maxCpuTemperature"] = null, ["maxGpuTemperature"] = null };
                if (J.S(durum["fpsSource"]) == "RTSS" && J.Sayi(durum["fps"], out var fps) && fps > 0) { aktifOturum["fpsSum"] = J.Sayi(aktifOturum["fpsSum"])!.Value + fps; aktifOturum["fpsSamples"] = (long)J.Sayi(aktifOturum["fpsSamples"])!.Value + 1; }
                foreach (var (kaynak, hedef) in new[] { ("cpuTemperature", "maxCpuTemperature"), ("temperature", "maxGpuTemperature") })
                    if (J.Sayi(durum[kaynak], out var v)) { var eski = J.Sayi(aktifOturum[hedef]); aktifOturum[hedef] = eski is double e && e != 0 ? Math.Max(e, v) : v; }
            }
        }
    }

    public static void Isci()
    {
        double sonrakiSaglik = 0;
        while (!Dur.Istendi)
        {
            var durum = Durum.Kopya(); var oyun = J.Dogru(J.Nesne(durum["gameDetection"])["active"]);
            try { Oyuncu.Gozle(durum); } catch (Exception) { }
            try
            {
                if (Kapi.Acik("sessions")) OturumGozle(durum);
                else if (aktifOturum is not null) OturumGozle([]);
            }
            catch (Exception) { }
            bool acik; string hedef;
            lock (Kilit) { acik = J.Dogru(Saglik["enabled"]); hedef = J.S(Saglik["target"])!; }
            if (acik && Kapi.Acik("latency") && Kapi.Etkilesimli && !oyun)
            {
                if (Environment.TickCount64 / 1000.0 >= sonrakiSaglik)
                {
                    var bas = Environment.TickCount64; double? ms = null; var (_, ip, port) = Hedefler[hedef];
                    try
                    {
                        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                        if (s.ConnectAsync(ip, port).Wait(1500) && s.Connected) ms = Math.Round((Environment.TickCount64 - bas) / 1.0, 1);
                    }
                    catch (Exception) { }
                    lock (Kilit)
                        if (hedef == J.S(Saglik["target"]) && J.Dogru(Saglik["enabled"]))
                        {
                            Saglik["samples"] = J.DiziYap(J.Dizi(Saglik["samples"]).Select(x => x?.DeepClone()).Append(new JsonObject { ["at"] = J.Simdi(), ["ms"] = ms }).TakeLast(30));
                            Saglik["paused"] = "";
                        }
                    sonrakiSaglik = Environment.TickCount64 / 1000.0 + 15;
                }
            }
            else lock (Kilit) Saglik["paused"] = acik && oyun ? "Oyun sırasında ölçüm duraklatıldı" : acik ? "Panel görünmüyor veya widget kapalı" : "Ölçüm kapalı";
            Dur.Bekle(5);
        }
        if (aktifOturum is not null) OturumGozle([]);
        Oyuncu.Kaydet();
    }
}
