using System.Globalization;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Üst çubuktaki hava durumu ve önizleme penceresi: anlık durum ayrıntıları, 24 saatlik ve 7 günlük tahmin.
/// Şehir Ayarlar'da ya da hava penceresinde girilir (config "weatherCity"); boşsa hiçbir dış istek yapılmaz.
/// Veri Open-Meteo'dan (anahtarsız) alınır ve 30 dakika saklanır; hata olursa 1 dakika yeniden denenmez,
/// o sırada aynı şehrin 3 saatten yeni verisi gösterilir (uykudan dönünce ağ geç gelir).</summary>
public static class Hava
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    static readonly SemaphoreSlim Kilit = new(1, 1);
    static string? sehir;
    static JsonObject? son;
    static long yeniden;   // TickCount64: bilgisayar saati değişse de bozulmaz

    public static async Task<JsonObject> GetirAsync()
    {
        var s = (J.S(Kutuphane.Config["weatherCity"]) ?? "").Trim();
        if (s.Length == 0) return new JsonObject { ["city"] = "" };
        await Kilit.WaitAsync();
        try
        {
            if (son is not null && sehir == s && Environment.TickCount64 < yeniden) return (JsonObject)son.DeepClone();
            JsonObject sonuc; var bekle = 30 * 60_000;
            try { sonuc = await OkuAsync(s); }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or DeckHatasi or InvalidOperationException)
            { sonuc = Hatada(sehir == s ? son : null, s, e is DeckHatasi ? e.Message : "Hava durumu alınamadı"); bekle = 60_000; }
            sehir = s; son = sonuc; yeniden = Environment.TickCount64 + bekle;
            return (JsonObject)sonuc.DeepClone();
        }
        finally { Kilit.Release(); }
    }

    internal static JsonObject Hatada(JsonObject? eski, string s, string mesaj) =>
        J.Sayi(eski?["updated"]) is double t && J.Simdi() - t < 3 * 3600 ? eski! : new JsonObject { ["city"] = s, ["error"] = mesaj };

    static JsonNode? Al(JsonNode? dizi, int i) => dizi is JsonArray a && i < a.Count ? a[i]?.DeepClone() : null;

    static async Task<JsonObject> OkuAsync(string s)
    {
        var g = JsonNode.Parse(await Http.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(s)}&count=1&language=tr&format=json"));
        var yer = g?["results"]?[0] ?? throw new DeckHatasi("Şehir bulunamadı");
        var lat = J.Sayi(yer["latitude"]) ?? throw new DeckHatasi("Şehir bulunamadı");
        var lon = J.Sayi(yer["longitude"]) ?? throw new DeckHatasi("Şehir bulunamadı");
        var inv = CultureInfo.InvariantCulture;
        var w = JsonNode.Parse(await Http.GetStringAsync(
            $"https://api.open-meteo.com/v1/forecast?latitude={lat.ToString(inv)}&longitude={lon.ToString(inv)}&timezone=auto&forecast_days=7&wind_speed_unit=kmh" +
            "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,is_day,wind_speed_10m,wind_direction_10m,wind_gusts_10m,precipitation,pressure_msl,cloud_cover" +
            "&hourly=temperature_2m,weather_code,precipitation_probability,is_day" +
            "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,precipitation_sum,wind_speed_10m_max,sunrise,sunset,uv_index_max"));
        var c = w?["current"] ?? throw new DeckHatasi("Hava durumu alınamadı");
        var d = w?["daily"]; var h = w?["hourly"];

        // Saatlik: şimdiki saatten başlayarak 24 saat
        var saatler = new JsonArray();
        if (h?["time"] is JsonArray ht)
        {
            var simdi = J.S(c["time"]) ?? "";
            int bas = 0;
            for (int i = 0; i < ht.Count; i++) if (string.CompareOrdinal(J.S(ht[i]), simdi[..Math.Min(13, simdi.Length)]) >= 0 || (J.S(ht[i]) ?? "").StartsWith(simdi[..Math.Min(13, simdi.Length)], StringComparison.Ordinal)) { bas = i; break; }
            for (int i = bas; i < Math.Min(ht.Count, bas + 24); i++)
                saatler.Add(new JsonObject { ["time"] = Al(ht, i), ["temp"] = Al(h["temperature_2m"], i), ["code"] = Al(h["weather_code"], i), ["rain"] = Al(h["precipitation_probability"], i), ["isDay"] = J.Sayi(Al(h["is_day"], i)) == 1 });
        }
        var gunler = new JsonArray();
        if (d?["time"] is JsonArray dt)
            for (int i = 0; i < dt.Count; i++)
                gunler.Add(new JsonObject
                {
                    ["date"] = Al(dt, i), ["code"] = Al(d["weather_code"], i), ["max"] = Al(d["temperature_2m_max"], i), ["min"] = Al(d["temperature_2m_min"], i),
                    ["rain"] = Al(d["precipitation_probability_max"], i), ["rainSum"] = Al(d["precipitation_sum"], i), ["wind"] = Al(d["wind_speed_10m_max"], i),
                    ["sunrise"] = Al(d["sunrise"], i), ["sunset"] = Al(d["sunset"], i), ["uv"] = Al(d["uv_index_max"], i),
                });
        return new JsonObject
        {
            ["city"] = J.S(yer["name"]) ?? s,
            ["region"] = J.S(yer["admin1"]) ?? "",
            ["country"] = J.S(yer["country"]) ?? "",
            ["temp"] = J.Sayi(c["temperature_2m"]),
            ["feels"] = J.Sayi(c["apparent_temperature"]),
            ["humidity"] = J.Sayi(c["relative_humidity_2m"]),
            ["code"] = J.Sayi(c["weather_code"]),
            ["isDay"] = J.Sayi(c["is_day"]) == 1,
            ["wind"] = J.Sayi(c["wind_speed_10m"]),
            ["windDir"] = J.Sayi(c["wind_direction_10m"]),
            ["gusts"] = J.Sayi(c["wind_gusts_10m"]),
            ["precipitation"] = J.Sayi(c["precipitation"]),
            ["pressure"] = J.Sayi(c["pressure_msl"]),
            ["clouds"] = J.Sayi(c["cloud_cover"]),
            ["high"] = J.Sayi(Al(d?["temperature_2m_max"], 0)),
            ["low"] = J.Sayi(Al(d?["temperature_2m_min"], 0)),
            ["hourly"] = saatler,
            ["daily"] = gunler,
            ["updated"] = J.Simdi(),
        };
    }
}
