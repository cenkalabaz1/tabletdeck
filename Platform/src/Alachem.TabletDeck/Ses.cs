using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Alachem.TabletDeck;

/// <summary>Windows ses çıkışı, uygulama ses oturumları (pc_controls.py, app_mixer.py).</summary>
public static class Ses
{
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(); [PreserveSig] int GetDeviceFormat(); [PreserveSig] int ResetDeviceFormat(); [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod(); [PreserveSig] int SetProcessingPeriod(); [PreserveSig] int GetShareMode(); [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue(); [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int rol);
        [PreserveSig] int SetEndpointVisibility();
    }

    static T Sta<T>(Func<T> f)
    {
        T sonuc = default!; Exception? hata = null;
        var t = new Thread(() => { try { sonuc = f(); } catch (Exception e) { hata = e; } }); t.SetApartmentState(ApartmentState.MTA); t.Start(); t.Join();
        if (hata is not null) throw hata is DeckHatasi ? hata : new DeckHatasi(HataMetni(hata));
        return sonuc;
    }

    /// <summary>Aygıt çıkarılınca Windows'un verdiği ham COM hatası yerine anlaşılır ileti.</summary>
    internal static string HataMetni(Exception e) => (uint)e.HResult switch
    {
        0x80070490 => "Bağlı ses çıkışı yok",            // ERROR_NOT_FOUND: varsayılan aygıt yok
        0x88890004 => "Ses çıkışı çıkarıldı",            // AUDCLNT_E_DEVICE_INVALIDATED
        0x88890010 => "Windows ses hizmeti çalışmıyor",  // AUDCLNT_E_SERVICE_NOT_RUNNING
        _ => J.Kisalt(e.Message, 200),
    };

    // Yoklama eski düzeyi okurken yeni düzey yazılmasın; sürüklemede istekler de sırayla işlensin.
    static readonly object Kilit = new();
    public static JsonObject Durum() { lock (Kilit) return DurumOku(); }

    static JsonObject DurumOku() => Sta(() =>
    {
        using var e = new MMDeviceEnumerator();
        using var h = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var aygitlar = new JsonArray();
        foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)) using (d) aygitlar.Add(new JsonObject { ["id"] = d.ID, ["name"] = d.FriendlyName });
        return new JsonObject
        {
            ["available"] = true, ["volume"] = (int)Math.Round(h.AudioEndpointVolume.MasterVolumeLevelScalar * 100, MidpointRounding.ToEven), ["muted"] = h.AudioEndpointVolume.Mute,
            ["selected"] = h.ID, ["name"] = h.FriendlyName, ["devices"] = aygitlar,
        };
    });

    public static JsonObject Degistir(JsonObject body)
    {
        lock (Kilit)
        {
            var d = Uygula(body);
            // Canlı duruma da hemen yazılır: yoklama 2–6 sn sonra; o arada panel eski düzeyi çizip kaydırıcıyı geri zıplatıyordu.
            TabletDeck.Durum.Yaz("audioControl", d.DeepClone());
            return d;
        }
    }

    static JsonObject Uygula(JsonObject body)
    {
        var anahtar = J.S(body["key"]);
        if (anahtar == "output")
        {
            var id = J.S(body["id"]);
            if (id is null || !J.Dizi(DurumOku()["devices"]).OfType<JsonObject>().Any(d => J.S(d["id"]) == id)) throw new DeckHatasi("Ses çıkışı artık bağlı değil");
            Sta(() =>
            {
                var pc = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9"))!)!;
                try { foreach (var rol in new[] { 0, 1 }) Marshal.ThrowExceptionForHR(pc.SetDefaultEndpoint(id, rol)); } finally { Marshal.ReleaseComObject(pc); }
                return 0;
            });
            return DurumOku();
        }
        Sta(() =>
        {
            using var e = new MMDeviceEnumerator();
            using var h = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (anahtar == "volume")
            {
                var v = Sayi(body["value"]);
                if (v is not (>= 0 and <= 100)) throw new DeckHatasi("Ses seviyesi 0–100 arasında olmalı");
                h.AudioEndpointVolume.MasterVolumeLevelScalar = (float)(v / 100);
            }
            else if (anahtar == "mute") h.AudioEndpointVolume.Mute = Dogruluk(body["value"]);
            else throw new DeckHatasi("Geçersiz ses komutu");
            return 0;
        });
        return DurumOku();
    }

    static double Sayi(JsonNode? n) => J.Sayi(n) ?? (double.TryParse(J.S(n), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : throw new DeckHatasi("Ses seviyesi 0–100 arasında olmalı"));
    /// <summary>Python bool(x).</summary>
    static bool Dogruluk(JsonNode? n) => n switch { null => false, JsonValue v when J.Mantik(v) => J.Dogru(v), JsonValue v when J.Sayi(v, out var d) => d != 0, JsonValue v when J.Metin(v) => J.S(v)!.Length > 0, JsonArray a => a.Count > 0, JsonObject o => o.Count > 0, _ => true };

    /// <summary>Oyun modu: daha önce görülmemiş ve korunmayan ses oturumlarını sessize alır; sessize alınanların kimliklerini döndürür.</summary>
    public static List<string> Sustur(Func<int, string, bool> koru, HashSet<string> gorulen) => Sta(() =>
    {
        var l = new List<string>();
        using var e = new MMDeviceEnumerator();
        using var h = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var oturumlar = h.AudioSessionManager.Sessions;
        for (int i = 0; i < oturumlar.Count; i++)
        {
            try
            {
                var s = oturumlar[i];
                if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) continue;
                var pid = (int)s.GetProcessID; var id = s.GetSessionInstanceIdentifier ?? "";
                if (pid == 0 || id.Length == 0 || !gorulen.Add(id)) continue;
                string ad; using (var p = System.Diagnostics.Process.GetProcessById(pid)) ad = p.ProcessName.ToLowerInvariant();
                if (koru(pid, ad) || s.SimpleAudioVolume.Mute) continue;
                s.SimpleAudioVolume.Mute = true; l.Add(id);
            }
            catch (Exception x) when (x is COMException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return l;
    });

    /// <summary>Oyun modunun sessize aldığı oturumların sesini geri açar. Oyun sırasında varsayılan çıkış değişmiş olabilir: bütün bağlı çıkışlara bakılır,
    /// yoksa eski aygıttaki uygulamalar sessiz kalır (Windows bunu uygulama için hatırlar).</summary>
    public static void SesAc(ICollection<string> kimlikler) => Sta(() =>
    {
        using var e = new MMDeviceEnumerator();
        foreach (var h in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            try
            {
                using (h)
                {
                    var oturumlar = h.AudioSessionManager.Sessions;
                    for (int i = 0; i < oturumlar.Count; i++)
                        try { var s = oturumlar[i]; if (kimlikler.Contains(s.GetSessionInstanceIdentifier ?? "")) s.SimpleAudioVolume.Mute = false; }
                        catch (Exception x) when (x is COMException or ArgumentException or InvalidOperationException) { }
                }
            }
            catch (COMException) { }   // aygıt tam bu sırada çıkarıldı; diğerlerine devam
        return 0;
    });

    /// <summary>Uygulama ses oturumları; govde verilirse önce o oturum değiştirilir.</summary>
    public static JsonObject Mikser(JsonObject? body = null)
    {
        if (body is not null)
        {
            if (body.Any(kv => kv.Key is not ("id" or "volume" or "muted")) || !J.Metin(body["id"])) throw new DeckHatasi("Geçersiz ses oturumu");
            if (body.ContainsKey("volume") && (!J.Sayi(body["volume"], out var v) || v is < 0 or > 100)) throw new DeckHatasi("Ses seviyesi 0–100 arasında olmalı");
            if (body.ContainsKey("muted") && !J.Mantik(body["muted"])) throw new DeckHatasi("Geçersiz sessize alma seçimi");
        }
        return Sta(() =>
        {
            var sonuc = new List<JsonObject>(); bool bulundu = false;
            using var e = new MMDeviceEnumerator();
            using var h = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var oturumlar = h.AudioSessionManager.Sessions;
            for (int i = 0; i < oturumlar.Count; i++)
            {
                try
                {
                    var s = oturumlar[i];
                    if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) continue;
                    var anahtar = J.Sha(s.GetSessionInstanceIdentifier ?? "", 24);
                    if (body is not null && J.S(body["id"]) == anahtar)
                    {
                        if (body.ContainsKey("volume")) s.SimpleAudioVolume.Volume = (float)(J.Sayi(body["volume"])!.Value / 100);
                        if (body.ContainsKey("muted")) s.SimpleAudioVolume.Mute = J.Dogru(body["muted"]);
                        bulundu = true;
                    }
                    string ad = "Sistem sesleri"; var pid = (int)s.GetProcessID;
                    if (pid != 0) { using var p = System.Diagnostics.Process.GetProcessById(pid); ad = p.ProcessName; }
                    sonuc.Add(new JsonObject { ["id"] = anahtar, ["name"] = J.Kisalt(ad, 100), ["volume"] = (int)Math.Round(s.SimpleAudioVolume.Volume * 100, MidpointRounding.ToEven), ["muted"] = s.SimpleAudioVolume.Mute, ["active"] = s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive });
                }
                catch (Exception x) when (x is COMException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            if (body is not null && !bulundu) throw new DeckHatasi("Ses oturumu kapandı. Listeyi yenile.");
            return new JsonObject { ["available"] = true, ["sessions"] = J.DiziYap(sonuc.OrderBy(r => !J.Dogru(r["active"])).ThenBy(r => J.S(r["name"])!.ToLowerInvariant(), StringComparer.Ordinal).Take(80).Select(r => (JsonNode?)r)) };
        });
    }
}

/// <summary>Canlı WASAPI çıkış spektrumu. Ses yalnız bellekte, hiçbir zaman kaydedilmez (audio_meter.py).</summary>
public sealed class SesOlcer
{
    public static readonly SesOlcer Ana = new();
    public static readonly double[] Frekanslar = [31.25, 62.5, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    volatile JsonObject durum = Bos("Sistem sesine bağlanılıyor");
    public JsonObject Anlik => (JsonObject)durum.DeepClone();
    public double[] Bantlar => J.Dizi(durum["bands"]).Select(x => J.Sayi(x) ?? 0).ToArray();

    static JsonObject Bos(string neden, bool zaman = false) => new() { ["available"] = false, ["bands"] = new JsonArray(Enumerable.Repeat<JsonNode?>(0, 10).Select(x => (JsonNode?)JsonValue.Create(0)).ToArray()), ["level"] = 0, ["updated"] = zaman ? J.Simdi() : 0, ["device"] = "", ["reason"] = neden };

    /// <summary>Görselleştirme için 32 log aralıklı bant (25 Hz – 16 kHz).</summary>
    public static readonly double[] InceFrekanslar = Enumerable.Range(0, 32).Select(i => 25 * Math.Pow(16000 / 25.0, i / 31.0)).ToArray();
    public static (double[] Bantlar, double Seviye) Coz(float[] ornek, int hiz) { var (b, l, _) = CozTum(ornek, hiz); return (b, l); }

    public static (double[] Bantlar, double Seviye, double[] Ince) CozTum(float[] ornek, int hiz)
    {
        int n = ornek.Length;
        if (n < 64) return (new double[10], 0, new double[32]);
        double kare = 0; foreach (var x in ornek) kare += x * (double)x;
        var rms = Math.Sqrt(kare / n);
        int boyut = 1; while (boyut < n) boyut <<= 1;
        var veri = new Complex[boyut]; double toplamPencere = 0;
        for (int i = 0; i < n; i++) { var w = n == 1 ? 1 : 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)); toplamPencere += w; veri[i] = ornek[i] * w; }
        // n ikinin kuvveti değilse DFT'yi n üzerinden hesapla (numpy rfft ile aynı frekans ızgarası).
        double[] genlik; double adim;
        if (boyut == n) { Fft(veri); genlik = Enumerable.Range(0, n / 2 + 1).Select(k => veri[k].Magnitude * 2 / Math.Max(1, toplamPencere)).ToArray(); adim = (double)hiz / n; }
        else
        {
            genlik = new double[n / 2 + 1]; adim = (double)hiz / n;
            for (int k = 0; k < genlik.Length; k++) { Complex t = 0; for (int i = 0; i < n; i++) t += veri[i] * Complex.FromPolarCoordinates(1, -2 * Math.PI * k * i / n); genlik[k] = t.Magnitude * 2 / Math.Max(1, toplamPencere); }
        }
        var bantlar = new double[10];
        for (int b = 0; b < 10; b++)
        {
            double f = Frekanslar[b], alt = f / Math.Sqrt(2), ust = f * Math.Sqrt(2), guc = 0;
            for (int k = 0; k < genlik.Length; k++) { var fk = k * adim; if (fk >= alt && fk < ust) guc += genlik[k] * genlik[k]; }
            var db = 20 * Math.Log10(Math.Max(Math.Sqrt(guc), 1e-7));
            bantlar[b] = Math.Clamp((db + 70) / 60, 0, 1);
        }
        var ince = new double[32]; double oran = Math.Sqrt(Math.Pow(16000 / 25.0, 1 / 31.0));
        for (int b = 0; b < 32; b++)
        {
            double f = InceFrekanslar[b], alt = f / oran, ust = f * oran, guc = 0; int say = 0;
            for (int k = 0; k < genlik.Length; k++) { var fk = k * adim; if (fk >= alt && fk < ust) { guc += genlik[k] * genlik[k]; say++; } }
            if (say == 0) { int k = (int)Math.Round(f / adim); if (k < genlik.Length) guc = genlik[k] * genlik[k]; }
            var db = 20 * Math.Log10(Math.Max(Math.Sqrt(guc), 1e-7));
            ince[b] = Math.Round(Math.Clamp((db + 72) / 60, 0, 1), 3);
        }
        return (bantlar, Math.Clamp(rms * 3, 0, 1), ince);
    }

    static void Fft(Complex[] a)
    {
        int n = a.Length;
        for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) (a[i], a[j]) = (a[j], a[i]); }
        for (int len = 2; len <= n; len <<= 1)
        {
            var w = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (int i = 0; i < n; i += len) { Complex wn = 1; for (int j = 0; j < len / 2; j++) { var u = a[i + j]; var v = a[i + j + len / 2] * wn; a[i + j] = u + v; a[i + j + len / 2] = u - v; wn *= w; } }
        }
    }

    static bool Gerekli() => ((Kapi.Acik("music") || Kapi.Acik("studio")) && Kapi.Etkilesimli) || (Kapi.Acik("keyboard") && Isik.SesEtkisiAcik);

    public void Isci()
    {
        while (!Dur.Istendi)
        {
            if (!Gerekli()) { durum = Bos("Modül kapalı", true); if (Dur.Bekle(2)) return; continue; }
            WasapiLoopbackCapture? yakala = null; MMDeviceEnumerator? sayici = null; MMDevice? cihaz = null;
            try
            {
                sayici = new MMDeviceEnumerator(); cihaz = sayici.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
                yakala = new WasapiLoopbackCapture(cihaz);
                var bicim = yakala.WaveFormat; int kanal = Math.Min(2, bicim.Channels), hiz = bicim.SampleRate, kanalTum = bicim.Channels; const int Parca = 4096;
                var aygit = cihaz.FriendlyName;
                var tampon = new List<float>(Parca * 2);
                yakala.DataAvailable += (_, e) =>
                {
                    if (bicim.BitsPerSample != 32) return;
                    int cerceve = e.BytesRecorded / (4 * kanalTum);
                    for (int i = 0; i < cerceve; i++)
                    {
                        double t = 0; for (int c = 0; c < kanal; c++) t += BitConverter.ToSingle(e.Buffer, (i * kanalTum + c) * 4);
                        tampon.Add((float)(t / kanal));
                    }
                    while (tampon.Count >= Parca)
                    {
                        var ornek = tampon.GetRange(0, Parca).ToArray(); tampon.RemoveRange(0, Parca);
                        var (b, l, ince) = CozTum(ornek, hiz);
                        durum = new JsonObject { ["available"] = true, ["bands"] = new JsonArray(b.Select(x => (JsonNode?)x).ToArray()), ["fine"] = new JsonArray(ince.Select(x => (JsonNode?)x).ToArray()), ["rate"] = hiz, ["level"] = l, ["device"] = aygit, ["updated"] = J.Simdi(), ["reason"] = "" };
                    }
                };
                yakala.StartRecording();
                var basla = Environment.TickCount64; string ilkAygit = cihaz.ID;
                while (!Dur.Bekle(.5) && yakala.CaptureState == CaptureState.Capturing)
                {
                    if (!Gerekli()) break;
                    if (Environment.TickCount64 - basla > 2_000) { if (Varsayilan() != ilkAygit) break; basla = Environment.TickCount64; }
                    if (J.Simdi() - (J.Sayi(durum["updated"]) ?? 0) > 1)
                        durum = new JsonObject { ["available"] = true, ["bands"] = Bos("")["bands"]!.DeepClone(), ["level"] = 0, ["device"] = aygit, ["updated"] = J.Simdi(), ["reason"] = "" };
                }
            }
            catch (Exception e) { durum = Bos(Ses.HataMetni(e), true); }
            finally { try { yakala?.StopRecording(); } catch { } yakala?.Dispose(); cihaz?.Dispose(); sayici?.Dispose(); }
            if (Dur.Bekle(2)) return;
        }
    }

    static string Varsayilan() { try { using var e = new MMDeviceEnumerator(); using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console); return d.ID; } catch { return ""; } }
}

/// <summary>Windows medya oturumları (GSMTC): Spotify, YouTube, tarayıcılar (integrations.py Media).</summary>
public sealed class Medya
{
    public static readonly Medya Ana = new();
    readonly object kilit = new();
    JsonObject durum = new() { ["title"] = "Medya oturumu bekleniyor", ["artist"] = "", ["available"] = false, ["sessions"] = new JsonArray() };
    GlobalSystemMediaTransportControlsSessionManager? yonetici; string? secili; (string, string?, string?)? sonKapak;
    Dictionary<string, GlobalSystemMediaTransportControlsSession> harita = [];

    public JsonObject Anlik { get { lock (kilit) return (JsonObject)durum.DeepClone(); } }

    public static string Saglayici(string kaynak, string? albume, string? sanatci, string? baslik, IEnumerable<string> pencereler)
    {
        var metin = (kaynak + " " + (albume ?? "") + " " + (sanatci ?? "")).ToLowerInvariant();
        if (metin.Contains("spotify")) return "Spotify";
        if (metin.Contains("youtube")) return "YouTube";
        var b = (baslik ?? "").ToLowerInvariant();
        if (b.Length > 3 && pencereler.Any(w => w.ToLowerInvariant().Contains(b) && w.Contains("youtube", StringComparison.OrdinalIgnoreCase))) return "YouTube";
        foreach (var (k, ad) in new[] { ("chrome", "Chrome"), ("opera", "Opera"), ("edge", "Microsoft Edge"), ("firefox", "Firefox"), ("vlc", "VLC") }) if (metin.Contains(k)) return ad;
        return kaynak.Split('!')[0].Split('_')[0];
    }

    public async Task IsciAsync()
    {
        try { yonetici = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (Exception e) { lock (kilit) durum = new JsonObject { ["available"] = false, ["title"] = "Windows medya erişimi yok", ["artist"] = e.Message, ["sessions"] = new JsonArray() }; return; }
        while (!Dur.Istendi)
        {
            if (!Kapi.Acik("music") || !Kapi.Etkilesimli)
            {
                lock (kilit) durum = new JsonObject { ["available"] = false, ["title"] = "Müzik modülü kapalı", ["sessions"] = new JsonArray() };
                try { await Task.Delay(2000, Dur.T); } catch (OperationCanceledException) { return; }
                continue;
            }
            try { await YenileAsync(); }
            catch (Exception) { lock (kilit) durum = new JsonObject { ["available"] = false, ["title"] = "Medya verisi yenilenemedi", ["artist"] = "", ["sessions"] = new JsonArray() }; }
            try { await Task.Delay(Kapi.Aralik(1, 3), Dur.T); } catch (OperationCanceledException) { return; }
        }
    }

    async Task YenileAsync()
    {
        var oturumlar = yonetici!.GetSessions(); var secenekler = new JsonArray(); var yeniHarita = new Dictionary<string, GlobalSystemMediaTransportControlsSession>();
        var ozellikler = new Dictionary<string, GlobalSystemMediaTransportControlsSessionMediaProperties>(); var sayac = new Dictionary<string, int>();
        var basliklar = Yerel.GorunurPencereler().Values.SelectMany(x => x.Select(w => w.Baslik)).ToList();
        foreach (var s in oturumlar)
        {
            var kaynak = s.SourceAppUserModelId; var i = sayac.GetValueOrDefault(kaynak); sayac[kaynak] = i + 1;
            var anahtar = kaynak + "|" + i; yeniHarita[anahtar] = s;
            try
            {
                var p = await s.TryGetMediaPropertiesAsync(); ozellikler[anahtar] = p;
                var sag = Saglayici(kaynak, p.AlbumTitle, p.Artist, p.Title, basliklar);
                secenekler.Add(new JsonObject { ["id"] = anahtar, ["name"] = sag, ["provider"] = sag, ["title"] = p.Title ?? "" });
            }
            catch { secenekler.Add(new JsonObject { ["id"] = anahtar, ["name"] = kaynak, ["provider"] = "Medya", ["title"] = "" }); }
        }
        string? anahtarSec;
        lock (kilit) { harita = yeniHarita; anahtarSec = secili is not null && yeniHarita.ContainsKey(secili) ? secili : null; }
        if (anahtarSec is null)
        {
            var simdiki = yonetici.GetCurrentSession();
            anahtarSec = yeniHarita.FirstOrDefault(kv => simdiki is not null && kv.Value.SourceAppUserModelId == simdiki.SourceAppUserModelId).Key ?? yeniHarita.Keys.FirstOrDefault();
        }
        if (anahtarSec is null) { lock (kilit) durum = new JsonObject { ["available"] = false, ["title"] = "Henüz bir şey çalmıyor", ["artist"] = "Spotify veya YouTube aç", ["sessions"] = secenekler }; return; }
        var oturum = yeniHarita[anahtarSec];
        var oz = ozellikler.GetValueOrDefault(anahtarSec) ?? await oturum.TryGetMediaPropertiesAsync();
        var bilgi = oturum.GetPlaybackInfo(); var zaman = oturum.GetTimelineProperties(); var kontrol = bilgi.Controls;
        var kimlik = (anahtarSec, oz.Title, oz.Artist); string kapak;
        lock (kilit) kapak = kimlik == sonKapak ? J.S(durum["art"]) ?? "" : "";
        // Kapak parça adından sonra gelebilir ya da durum arada sıfırlanmış olabilir (modül kapalı, tablet uykuda): boşsa yeniden denenir.
        if (kapak.Length == 0 && oz.Thumbnail is not null)
            try
            {
                using var akis = await oz.Thumbnail.OpenReadAsync();
                if (akis.Size < 3_000_000)
                {
                    var tampon = new Windows.Storage.Streams.Buffer((uint)akis.Size);
                    var okunan = await akis.ReadAsync(tampon, (uint)akis.Size, InputStreamOptions.None);
                    var ham = new byte[okunan.Length]; using (var r = DataReader.FromBuffer(okunan)) r.ReadBytes(ham);
                    kapak = "data:" + (string.IsNullOrEmpty(akis.ContentType) ? "image/png" : akis.ContentType) + ";base64," + Convert.ToBase64String(ham);
                }
            }
            catch { }
        sonKapak = kimlik;
        var yeni = new JsonObject
        {
            ["available"] = true, ["title"] = string.IsNullOrEmpty(oz.Title) ? "İsimsiz parça" : oz.Title, ["artist"] = oz.Artist, ["album"] = oz.AlbumTitle, ["art"] = kapak,
            ["playing"] = bilgi.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing, ["position"] = zaman.Position.TotalSeconds, ["duration"] = zaman.EndTime.TotalSeconds,
            ["source"] = anahtarSec, ["appSource"] = oturum.SourceAppUserModelId, ["provider"] = Saglayici(oturum.SourceAppUserModelId, oz.AlbumTitle, oz.Artist, oz.Title, basliklar), ["sessions"] = secenekler,
            ["shuffle"] = bilgi.IsShuffleActive == true, ["repeat"] = (int)(bilgi.AutoRepeatMode ?? Windows.Media.MediaPlaybackAutoRepeatMode.None),
            ["supported"] = new JsonObject
            {
                ["shuffle"] = kontrol.IsShuffleEnabled, ["repeat"] = kontrol.IsRepeatEnabled, ["seek"] = kontrol.IsPlaybackPositionEnabled, ["next"] = kontrol.IsNextEnabled,
                ["previous"] = kontrol.IsPreviousEnabled, ["play"] = kontrol.IsPlayPauseToggleEnabled,
            },
        };
        lock (kilit) durum = yeni;
    }

    public void Komut(string? anahtar, JsonNode? deger)
    {
        if (anahtar == "session")
        {
            lock (kilit) { if (J.S(deger) is not { } s || !harita.ContainsKey(s)) throw new DeckHatasi("Bu medya oturumu artık açık değil"); secili = s; }
            return;
        }
        if (anahtar is "up" or "down" or "mute") { Yerel.Tuslar(anahtar switch { "up" => (byte)0xAF, "down" => (byte)0xAE, _ => (byte)0xAD }); return; }
        if (yonetici is null) throw new DeckHatasi("Medya oturumu hazır değil");
        GlobalSystemMediaTransportControlsSession? oturum; double sure;
        lock (kilit) { oturum = harita.GetValueOrDefault(secili ?? J.S(durum["source"]) ?? ""); sure = J.Sayi(durum["duration"]) ?? 0; }
        if (oturum is null) throw new DeckHatasi("Aktif medya oturumu yok");
        bool tamam;
        var g = Task.Run(async () =>
        {
            switch (anahtar)
            {
                case "seek":
                    var konum = J.Sayi(deger) ?? (double.TryParse(J.S(deger), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN);
                    if (!double.IsFinite(konum) || konum < 0 || konum > sure) throw new DeckHatasi("Geçersiz parça konumu");
                    return await oturum.TryChangePlaybackPositionAsync((long)(konum * 10_000_000));
                case "shuffle": return await oturum.TryChangeShuffleActiveAsync(J.Dogru(deger) || (J.Sayi(deger) ?? 0) != 0);
                case "repeat":
                    if (!J.Tam(deger, out var r) || r is < 0 or > 2) throw new DeckHatasi("Geçersiz tekrar modu");
                    return await oturum.TryChangeAutoRepeatModeAsync((Windows.Media.MediaPlaybackAutoRepeatMode)r);
                case "play": return await oturum.TryTogglePlayPauseAsync();
                case "next": return await oturum.TrySkipNextAsync();
                case "previous": return await oturum.TrySkipPreviousAsync();
                default: throw new DeckHatasi("'" + anahtar + "'");
            }
        });
        try { if (!g.Wait(6000)) throw new TimeoutException("Medya komutu zaman aşımına uğradı"); }
        catch (AggregateException ae) when (ae.InnerException is not null) { throw ae.InnerException is DeckHatasi ? ae.InnerException : new DeckHatasi(J.Kisalt(ae.InnerException.Message, 200)); }
        tamam = g.Result;
        if (!tamam) throw new DeckHatasi("Medya uygulaması bu komutu desteklemiyor");
    }
}
