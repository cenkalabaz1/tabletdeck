using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Alachem.TabletDeck;

/// <summary>Resmî yerel SteelSeries GameSense ışık entegrasyonu (lighting.py). Son seçim "isik" belgesinde.</summary>
public static partial class Isik
{
    static readonly string ProgramData = Environment.GetEnvironmentVariable("PROGRAMDATA") ?? @"C:\ProgramData";
    public static string Cekirdek { get; internal set; } = Path.Combine(ProgramData, "SteelSeries", "SteelSeries Engine 3", "coreProps.json");
    /// <summary>Kilit yalnız bellekteki durumu korur ve GG beklenirken tutulmaz; GG'ye giden komutları Gonderim sıralar.</summary>
    static readonly object Kilit = new(), Gonderim = new();
    static int istek;                                    // en son Uygula/Bırak; geç yanıt yeni seçimi ezmesin
    static string? kurulanAdres; static double sonGonderim; // Gonderim altında yazılır
    static List<(int[][] Pikseller, int Sure)> resimKareleri = [];
    static readonly JsonObject durum = new()
    {
        ["active"] = false, ["color"] = "#82d9e8", ["brightness"] = 70, ["zone"] = "all", ["effect"] = "static",
        ["message"] = "GG kontrolü seçili. Renk uygulamak için Uygula’ya dokun.",
    };
    static readonly Dictionary<string, Func<JsonObject>> Bolgeler = new()
    {
        ["all"] = () => new() { ["zone"] = "all" }, ["wasd"] = () => new() { ["custom-zone-keys"] = new JsonArray(26, 4, 22, 7) },
        ["arrows"] = () => new() { ["zone"] = "arrows" }, ["function-keys"] = () => new() { ["zone"] = "function-keys" }, ["main-keyboard"] = () => new() { ["zone"] = "main-keyboard" },
    };
    static readonly HttpClient Http = new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(3) };

    public static bool SesEtkisiAcik { get { lock (Kilit) return J.Dogru(durum["active"]) && J.S(durum["effect"]) == "audio"; } }

    [GeneratedRegex(@"^127\.0\.0\.1:[0-9]{1,5}$")] private static partial Regex AdresRe();
    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex RenkRe();

    static string Adres()
    {
        string? deger;
        try { deger = J.S(JsonNode.Parse(File.ReadAllText(Cekirdek, Encoding.UTF8).TrimStart('\uFEFF'))?["address"]); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { deger = null; }
        if (deger is null) throw new DeckHatasi("SteelSeries GG / Engine açık değil.");
        if (!AdresRe().IsMatch(deger) || int.Parse(deger[(deger.LastIndexOf(':') + 1)..]) is < 1 or > 65535) throw new DeckHatasi("GG yerel adresi geçersiz");
        return "http://" + deger;
    }

    static void Gonder(string uc, JsonObject govde)
    {
        var adres = Adres();
        try
        {
            using var yanit = Http.PostAsync(adres + "/" + uc, new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
            var veri = yanit.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (veri.Length > 16384) veri = veri[..16384];
            if (veri.Length > 0)
            {
                JsonNode? sonuc; try { sonuc = JsonNode.Parse(veri); } catch (System.Text.Json.JsonException) { throw new DeckHatasi("GG yanıt vermedi: geçersiz yanıt"); }
                if (sonuc is JsonObject o && (Dolu(o["error"]) || Dolu(o["errorCode"]))) throw new DeckHatasi("GG: " + J.Kisalt(o.ToJsonString(), 160));
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { throw new DeckHatasi("GG yanıt vermedi: " + J.Kisalt(e.Message, 140)); }
    }
    static bool Dolu(JsonNode? n) => n switch { null => false, JsonValue v when J.Mantik(v) => J.Dogru(v), JsonValue v when J.Metin(v) => J.S(v)!.Length > 0, JsonValue v when J.SayiMi(v) => J.Sayi(v) != 0, JsonObject o => o.Count > 0, JsonArray a => a.Count > 0, _ => true };

    public static JsonObject Anlik()
    {
        JsonObject d; lock (Kilit) { d = (JsonObject)durum.DeepClone(); }
        d["available"] = File.Exists(Cekirdek);
        d["gg"] = GgProfilleri.Anlik();
        return d;
    }

    static JsonObject Isleyici(JsonObject govde)
    {
        var renk = J.S(govde["color"]); var zone = J.S(govde["zone"]); var etki = J.S(govde["effect"]);
        if (renk is null || !RenkRe().IsMatch(renk)) throw new DeckHatasi("Geçersiz renk");
        if (!J.Tam(govde["brightness"], out var parlak) || parlak is < 0 or > 100 || zone is null || !Bolgeler.ContainsKey(zone) || etki is not ("static" or "pulse" or "rainbow" or "audio" or "image")) throw new DeckHatasi("Geçersiz ışık ayarı");
        int Bilesen(int i) => (int)Math.Round(Convert.ToInt32(renk.Substring(i, 2), 16) * parlak / 100.0, MidpointRounding.ToEven);
        var h = new JsonObject { ["device-type"] = "rgb-per-key-zones" };
        foreach (var (k, v) in Bolgeler[zone]()) h[k] = v?.DeepClone();
        h["mode"] = "color"; h["color"] = new JsonObject { ["red"] = Bilesen(1), ["green"] = Bilesen(3), ["blue"] = Bilesen(5) };
        if (etki == "pulse") h["rate"] = new JsonObject { ["frequency"] = 1 };
        return h;
    }

    public static JsonObject Degistir(JsonObject govde)
    {
        if (Uygula(govde) is { } secim) Depo.Ana.Kaydet("isik", secim);
        return Anlik();
    }

    /// <summary>Işığı uygular; kaydedilecek seçimi verir (bırakıldıysa ya da yerine yenisi geldiyse null).</summary>
    internal static JsonObject? Uygula(JsonObject govde)
    {
        int benim;
        lock (Kilit)
        {
            benim = ++istek;
            if (J.S(govde["action"]) == "release")
            {
                durum["active"] = false; durum["message"] = "GG kontrolüne dönülüyor; GameSense etkisi en geç 15 saniyede biter."; return null;
            }
        }
        Isleyici(govde);
        lock (Kilit) if (J.S(govde["effect"]) == "image" && resimKareleri.Count == 0) throw new DeckHatasi("Önce bir GIF veya resim seç");
        lock (Gonderim)
        {
            lock (Kilit) if (benim != istek) return null;
            Kur(govde, Kare(govde));
            lock (Kilit)
            {
                if (benim != istek) return null;
                var secim = new JsonObject();
                foreach (var k in new[] { "color", "brightness", "zone", "effect" }) { durum[k] = govde[k]!.DeepClone(); secim[k] = govde[k]!.DeepClone(); }
                durum["active"] = true; durum["message"] = Kabul; durum["updated"] = J.Simdi();
                return secim;
            }
        }
    }

    const string Kabul = "Renk komutu SteelSeries GG tarafından kabul edildi.";

    /// <summary>Oyunu, olayı ve ilk kareyi GG'ye baştan tanıtır. Gonderim altında çağrılır.</summary>
    static void Kur(JsonObject ayar, JsonArray kare)
    {
        var adres = Adres(); kurulanAdres = null;
        var h = J.S(ayar["effect"]) is "rainbow" or "audio" or "image" ? new JsonObject { ["device-type"] = "rgb-per-key-zones", ["mode"] = "bitmap" } : Isleyici(ayar);
        Gonder("game_metadata", new() { ["game"] = "TABLETDECK", ["game_display_name"] = "TabletDeck", ["developer"] = "TabletDeck" });
        Gonder("bind_game_event", new() { ["game"] = "TABLETDECK", ["event"] = "KEYBOARD_COLOR", ["min_value"] = 0, ["max_value"] = 100, ["icon_id"] = 1, ["handlers"] = new JsonArray(h) });
        KareGonder(kare);
        kurulanAdres = adres; sonGonderim = Saat();
    }

    static void KareGonder(JsonArray kare) => Gonder("game_event", new() { ["game"] = "TABLETDECK", ["event"] = "KEYBOARD_COLOR", ["data"] = new JsonObject { ["value"] = 100, ["frame"] = new JsonObject { ["bitmap"] = kare } } });

    static double Saat() => Environment.TickCount64 / 1000.0;

    public static JsonArray Kare(JsonObject ayar, double? an = null)
    {
        var t = an ?? Saat(); var br = (J.Sayi(ayar["brightness"]) ?? 70) / 100; var etki = J.S(ayar["effect"]) ?? "static";
        var bantlar = SesOlcer.Ana.Bantlar;
        List<(int[][] P, int S)> kareler; lock (Kilit) kareler = resimKareleri;
        if (etki == "image" && kareler.Count > 0)
        {
            double toplam = kareler.Sum(f => f.S), konum = (t * 1000) % toplam;
            foreach (var f in kareler)
            {
                konum -= f.S;
                if (konum < 0) return new JsonArray(f.P.Select(p => (JsonNode?)new JsonArray(p.Select(c => (JsonNode?)(int)Math.Round(c * br, MidpointRounding.ToEven)).ToArray())).ToArray());
            }
        }
        var renk = J.S(ayar["color"]) ?? "#82d9e8"; int[] rgb = [Convert.ToInt32(renk[1..3], 16), Convert.ToInt32(renk[3..5], 16), Convert.ToInt32(renk[5..7], 16)];
        var kare = new JsonArray();
        for (int y = 0; y < 6; y++)
            for (int x = 0; x < 22; x++)
            {
                if (etki is "audio" or "rainbow")
                {
                    var hue = ((x / 22.0 + t * .12) % 1 + 1) % 1; var c = HsvRgb(hue, .9, 1);
                    var genlik = bantlar.Length > 0 ? bantlar[Math.Min(9, x * 10 / 22)] : 0;
                    var seviye = etki == "audio" ? (y >= 6 - Math.Ceiling(genlik * 6) ? 1 : .025) : 1;
                    kare.Add(new JsonArray(c.Select(v => (JsonNode?)(int)Math.Round(v * 255 * br * seviye, MidpointRounding.ToEven)).ToArray()));
                }
                else
                {
                    var carpan = etki == "pulse" ? .5 + .5 * Math.Sin(t * Math.Tau) : 1;
                    kare.Add(new JsonArray(rgb.Select(v => (JsonNode?)(int)Math.Round(v * br * carpan, MidpointRounding.ToEven)).ToArray()));
                }
            }
        return kare;
    }

    /// <summary>colorsys.hsv_to_rgb.</summary>
    public static double[] HsvRgb(double h, double s, double v)
    {
        if (s == 0) return [v, v, v];
        int i = (int)(h * 6); double f = h * 6 - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        return (i % 6) switch { 0 => [v, t, p], 1 => [q, v, p], 2 => [p, v, t], 3 => [p, q, v], 4 => [t, p, v], _ => [v, p, q] };
    }

    public static JsonObject ResimYukle(JsonNode? kodlu)
    {
        var s = J.S(kodlu);
        if (s is null || s.Length > 2_800_000) throw new DeckHatasi("Resim en fazla 2 MB olabilir");
        byte[] ham;
        try { ham = Convert.FromBase64String(s); } catch (FormatException) { throw new DeckHatasi("Geçersiz resim verisi"); }
        if (ham.Length > 2_097_152) throw new DeckHatasi("Resim en fazla 2 MB olabilir");
        var kareler = Coz(ham);
        lock (Kilit) resimKareleri = kareler;
        return new JsonObject { ["frames"] = kareler.Count, ["message"] = "ImageSync resmi hazır. Klavyeye uygula’ya dokun." };
    }

    static List<(int[][], int)> Coz(byte[] ham)
    {
        Image resim;
        try { resim = Image.FromStream(new MemoryStream(ham), false, true); }
        catch (Exception e) when (e is ArgumentException or ExternalException or OutOfMemoryException) { return WicCoz(ham); }
        using (resim)
        {
            if ((long)resim.Width * resim.Height > 10_000_000) throw new DeckHatasi("Resim boyutu çok büyük");
            var sayi = 1; int[]? sureler = null;
            if (resim.FrameDimensionsList.Contains(FrameDimension.Time.Guid))
            {
                sayi = resim.GetFrameCount(FrameDimension.Time);
                try
                {
                    var d = resim.GetPropertyItem(0x5100)?.Value;
                    if (d is not null) sureler = Enumerable.Range(0, d.Length / 4).Select(i => BitConverter.ToInt32(d, i * 4) * 10).ToArray();
                }
                catch (ArgumentException) { }
            }
            var kareler = new List<(int[][], int)>();
            for (int i = 0; i < sayi && kareler.Count < 60; i++)
            {
                if (sayi > 1) resim.SelectActiveFrame(FrameDimension.Time, i);
                var sure = sureler is not null && i < sureler.Length && sureler[i] > 0 ? sureler[i] : 100;
                kareler.Add((Kucult(resim), Math.Clamp(sure, 100, 2000)));
            }
            return kareler;
        }
    }

    /// <summary>GDI+ çözemeyen biçimler (WebP) için Windows Imaging Component.</summary>
    static List<(int[][], int)> WicCoz(byte[] ham)
    {
        try
        {
            var dec = System.Windows.Media.Imaging.BitmapDecoder.Create(new MemoryStream(ham), System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            var kare = dec.Frames[0];
            if ((long)kare.PixelWidth * kare.PixelHeight > 10_000_000) throw new DeckHatasi("Resim boyutu çok büyük");
            var bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(kare, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight; var tampon = new byte[w * h * 4]; bgra.CopyPixels(tampon, w * 4, 0);
            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var kilit = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(tampon, y * w * 4, kilit.Scan0 + y * kilit.Stride, w * 4);
            bmp.UnlockBits(kilit);
            return [(Kucult(bmp), 100)];
        }
        catch (DeckHatasi) { throw; }
        catch (Exception) { throw new DeckHatasi("GIF, PNG, JPEG veya WebP resmi seç"); }
    }

    static int[][] Kucult(Image kaynak)
    {
        using var hedef = new Bitmap(22, 6, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(hedef))
        {
            g.Clear(Color.Black); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.CompositingQuality = CompositingQuality.HighQuality;
            using var ia = new ImageAttributes(); ia.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(kaynak, new Rectangle(0, 0, 22, 6), 0, 0, kaynak.Width, kaynak.Height, GraphicsUnit.Pixel, ia);
        }
        var p = new int[132][];
        for (int y = 0; y < 6; y++) for (int x = 0; x < 22; x++) { var c = hedef.GetPixel(x, y); p[y * 22 + x] = [c.R, c.G, c.B]; }
        return p;
    }

    public static void Isci()
    {
        while (!Dur.Bekle(.1))
        {
            if (!Kapi.Acik("keyboard")) { Dur.Bekle(.9); continue; }
            if (Kapi.Ekonomik && Saat() - sonGonderim < .5) continue;
            if (!Adim()) Dur.Bekle(5);
        }
    }

    /// <summary>Etkin ışığı sürdürür. GG kapanıp açıldıysa (yeni adres), son komut başarısızsa ya da 15 saniyelik GameSense süresi
    /// dolduysa (uyku, duraklatma) ışığı baştan kurar. GG yanıt vermediyse false; seçim etkin kalır, yeniden denenir.</summary>
    internal static bool Adim()
    {
        lock (Gonderim)
        {
            JsonObject ayar; JsonArray kare; bool hareketli; int benim;
            lock (Kilit)
            {
                if (!J.Dogru(durum["active"])) return true;
                hareketli = J.S(durum["effect"]) is "audio" or "rainbow" or "image";
                if (!hareketli && kurulanAdres is not null && Saat() - sonGonderim < 5) return true;
                kare = Kare(durum); durum["frame"] = kare.DeepClone(); durum["frameTime"] = J.Simdi(); benim = istek;
                ayar = new JsonObject(); foreach (var k in new[] { "color", "brightness", "zone", "effect" }) ayar[k] = durum[k]!.DeepClone();
            }
            try
            {
                if (kurulanAdres is null || kurulanAdres != Adres() || Saat() - sonGonderim > 14)
                {
                    Kur(ayar, kare);
                    lock (Kilit) if (benim == istek) durum["message"] = Kabul;
                }
                else if (hareketli) KareGonder(kare);
                else Gonder("game_heartbeat", new() { ["game"] = "TABLETDECK" });
                sonGonderim = Saat(); return true;
            }
            catch (DeckHatasi e)
            {
                kurulanAdres = null;
                lock (Kilit) if (benim == istek) durum["message"] = e.Message + " Bağlantı gelince ışık kendiliğinden geri gelir.";
                return false;
            }
        }
    }
}


/// <summary>GG cihaz profilleri: salt okunur SQLite + Engine'in kendi yerel API'si (gg_profiles.py).</summary>
public static partial class GgProfilleri
{
    static readonly string ProgramData = Environment.GetEnvironmentVariable("PROGRAMDATA") ?? @"C:\ProgramData";
    static readonly string Db = Path.Combine(ProgramData, "SteelSeries", "GG", "apps", "engine", "db", "database.db");
    static JsonObject onbellek = new(); static long damga = long.MinValue / 2; static readonly object Kilit = new();
    // Engine yalnız loopback'te kendinden imzalı sertifika kullanır; uzak adrese asla bağlanılmaz.
    static readonly HttpClient Https = new(new HttpClientHandler { UseProxy = false, ServerCertificateCustomValidationCallback = (m, _, _, _) => m.RequestUri?.Host == "127.0.0.1" }) { Timeout = TimeSpan.FromSeconds(3) };

    [GeneratedRegex(@"^127\.0\.0\.1:\d{1,5}$")] private static partial Regex AdresRe();
    [GeneratedRegex("^[0-9a-fA-F-]{36}$")] private static partial Regex KimlikRe();

    static JsonNode? YerelIstek(string yol, JsonObject? govde)
    {
        string adres;
        try { adres = J.S(JsonNode.Parse(File.ReadAllText(Isik.Cekirdek, Encoding.UTF8).TrimStart('\uFEFF'))?["encryptedAddress"]) ?? ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { throw new DeckHatasi("SteelSeries GG / Engine açık değil."); }
        if (!AdresRe().IsMatch(adres) || int.Parse(adres.Split(':')[1]) is <= 0 or >= 65536) throw new DeckHatasi("GG yerel adresi geçersiz");
        using var istek = new HttpRequestMessage(govde is null ? HttpMethod.Get : HttpMethod.Post, "https://" + adres + "/" + yol);
        if (govde is not null) istek.Content = new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json");
        try
        {
            using var yanit = Https.Send(istek);
            yanit.EnsureSuccessStatusCode();
            var ham = yanit.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return ham.Length > 0 ? JsonNode.Parse(ham) : new JsonObject();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { throw new DeckHatasi("GG yanıt vermedi: " + J.Kisalt(e.Message, 140)); }
    }

    public static JsonArray Palet(JsonNode? deger)
    {
        var bulunan = new List<int[]>();
        void Gez(JsonNode? n)
        {
            if (bulunan.Count >= 24) return;
            if (n is JsonObject o)
            {
                if (new[] { "r", "g", "b" }.All(k => o.ContainsKey(k) && J.SayiMi(o[k])))
                {
                    int[] c = new[] { "r", "g", "b" }.Select(k => Math.Clamp((int)Math.Truncate(J.Sayi(o[k])!.Value), 0, 255)).ToArray();
                    if (c.Max() > 0 && !bulunan.Any(x => x.SequenceEqual(c))) bulunan.Add(c);
                }
                foreach (var (k, v) in o) if (k is not ("button_mappings" or "macros")) Gez(v);
            }
            else if (n is JsonArray a) foreach (var x in a) Gez(x);
        }
        Gez(deger);
        return new JsonArray(bulunan.Select(c => (JsonNode?)new JsonArray(c.Select(v => (JsonNode?)v).ToArray())).ToArray());
    }

    public static JsonObject Anlik(bool zorla = false)
    {
        lock (Kilit)
        {
            if (!zorla && Environment.TickCount64 - damga < 2000) return (JsonObject)onbellek.DeepClone();
            var sonuc = new JsonObject { ["available"] = false, ["devices"] = new JsonArray(), ["updated"] = J.Simdi() };
            try
            {
                if (!File.Exists(Db)) throw new IOException("unable to open database file");
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Db, Mode = SqliteOpenMode.ReadOnly, DefaultTimeout = 1, Pooling = false }.ToString());
                db.Open();
                using (var q = db.CreateCommand()) { q.CommandText = "PRAGMA query_only=ON"; q.ExecuteNonQuery(); }
                var cihazlar = new List<(long, string?, string?)>();
                using (var q = db.CreateCommand())
                {
                    q.CommandText = "SELECT DISTINCT d.id,d.full_name,d.name FROM devices d JOIN configurations c ON c.device_id=d.id WHERE c.is_deleted=0 AND d.connected_product_id<>0 AND d.name<>$a ORDER BY d.id";
                    q.Parameters.AddWithValue("$a", "msi_klc");
                    using var r = q.ExecuteReader();
                    while (r.Read()) cihazlar.Add((r.GetInt64(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2)));
                }
                foreach (var (did, ad, anahtar) in cihazlar)
                {
                    var profiller = new JsonArray(); JsonArray renkler = [];
                    using var q = db.CreateCommand();
                    q.CommandText = "SELECT id,name,active,settings FROM configurations WHERE device_id=$d AND is_deleted=0";
                    q.Parameters.AddWithValue("$d", did);
                    using var r = q.ExecuteReader();
                    while (r.Read())
                    {
                        var aktif = !r.IsDBNull(2) && Convert.ToInt64(r.GetValue(2)) != 0;
                        JsonNode? id = r.GetValue(0) switch { long l => l, DBNull => null, var x => x.ToString() };
                        profiller.Add(new JsonObject { ["id"] = id, ["name"] = r.IsDBNull(1) ? null : r.GetString(1), ["active"] = aktif });
                        if (aktif) { try { renkler = Palet(JsonNode.Parse(r.IsDBNull(3) ? "null" : r.GetString(3))); } catch (System.Text.Json.JsonException) { renkler = []; } }
                    }
                    sonuc["devices"]!.AsArray().Add(new JsonObject { ["id"] = did, ["name"] = ad, ["key"] = anahtar, ["profiles"] = profiller, ["palette"] = renkler, ["active"] = J.K(profiller.OfType<JsonObject>().FirstOrDefault(p => J.Dogru(p["active"]))?["name"]) });
                }
                sonuc["available"] = true;
            }
            catch (Exception e) when (e is IOException or SqliteException or UnauthorizedAccessException) { sonuc["reason"] = "GG profilleri okunamadı: " + J.Kisalt(e.Message, 120); }
            onbellek = sonuc; damga = Environment.TickCount64;
            return (JsonObject)sonuc.DeepClone();
        }
    }

    public static JsonObject Uygula(JsonNode? kimlik)
    {
        var id = J.S(kimlik);
        var hedef = J.Dizi(Anlik(true)["devices"]).OfType<JsonObject>().SelectMany(d => J.Dizi(d["profiles"]).OfType<JsonObject>()).FirstOrDefault(p => J.Esit(p["id"], kimlik));
        if (hedef is null || id is null || !KimlikRe().IsMatch(id)) throw new DeckHatasi("GG profili artık bulunmuyor");
        YerelIstek("configuration/" + id + "/deploy", new JsonObject());
        for (int i = 0; i < 8; i++)
        {
            var veri = Anlik(true);
            if (J.Dizi(veri["devices"]).OfType<JsonObject>().SelectMany(d => J.Dizi(d["profiles"]).OfType<JsonObject>()).Any(p => J.S(p["id"]) == id && J.Dogru(p["active"])))
            { veri["message"] = "GG profili uygulandı: " + J.S(hedef["name"]); return veri; }
            Thread.Sleep(150);
        }
        throw new DeckHatasi("GG komutu alındı, aktif profil henüz doğrulanamadı");
    }
}
