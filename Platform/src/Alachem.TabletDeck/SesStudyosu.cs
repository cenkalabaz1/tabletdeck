using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using NAudio.CoreAudioApi;

namespace Alachem.TabletDeck;

/// <summary>
/// ALACHEM Ses stüdyosu: sistem geneli ekolayzır (10 / 15 / 31 bant), hazır ayarlar, bas / netlik / genişlik / ses yükseltme.
/// FxSound'daki beş efektin karşılığı (Netlik, Ortam, 3B çevresel, Dinamik güç, Bas) kendi formüllerimizle yazıldı (FxSound kodu kullanılmadı).
/// Arayüz ve ayarlar TabletDeck'in; sesi işleyen görünmez motor açık kaynak Equalizer APO'dur (sürücü katmanı, ücretsiz).
/// TabletDeck yalnız Equalizer APO'nun config klasörüne kendi dosyasını (alachem-ses.txt) yazar; config.txt bu dosyayı içerir.
/// Equalizer APO dosya değişince ayarı anında uygular. Ayarlar Veriler\ses-studyosu.json'da saklanır.
/// </summary>
public static class SesStudyosu
{
    const string AyarDosyasi = "ses-studyosu.json";
    const string MotorDosyasi = "alachem-ses.txt";
    static readonly object Kilit = new();
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static readonly double[] F10 = [31.25, 62.5, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    public static readonly double[] F15 = [25, 40, 63, 100, 160, 250, 400, 630, 1000, 1600, 2500, 4000, 6300, 10000, 16000];
    public static readonly double[] F31 = [20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000];
    public static double[] Frekanslar(int bant) => bant switch { 15 => F15, 31 => F31, _ => F10 };

    public static readonly string[] Efektler = ["clarity", "ambience", "width", "boost", "bass"];

    /// <summary>Hazır ayarlar: 10 bantlık eğri (31 Hz … 16 kHz) ve efektler (0–10). Başka bant sayısında eğri log-frekansta aradeğerlenir.</summary>
    public static readonly (string Ad, string Aciklama, string Simge, double[] Kazanc, double Bas, double Netlik, double Genislik, double Yukseltme, double Ortam)[] Hazir =
    [
        ("Dengeli", "Düz eğri, işleme yok", "settings", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0], 0, 0, 0, 0, 0),
        ("Oyun", "Ayak sesi ve konum netliği", "game", [-2, -1, 0, 0, -1, 0, 2, 4, 3, 1], 0, 3, 3, 1, 0),
        ("Rekabetçi FPS", "Bas kısılır, ayak sesi öne çıkar", "chart", [-5, -4, -2, -1, 0, 1, 3, 5, 4, 2], 0, 4, 1, 0, 0),
        ("Müzik", "Sıcak bas, parlak tizler", "music", [3, 2, 1, 0, -1, 0, 1, 2, 2, 2], 2, 2, 2, 2, 1),
        ("Sinema", "Geniş sahne, dolgun patlamalar", "monitor", [4, 3, 1, 0, -1, 0, 1, 2, 2, 1], 3, 1, 5, 3, 3),
        ("Konuşma", "Diyalog ve sesli görüşme", "volume", [-4, -3, -1, 0, 2, 3, 3, 2, 0, -1], 0, 3, 0, 1, 0),
        ("Derin bas", "Düşük frekans vurgusu", "pulse", [6, 5, 3, 1, 0, 0, 0, 0, 0, 0], 5, 0, 1, 1, 0),
        ("Gece", "Bas az, sesler anlaşılır; komşuya saygı", "moon", [-4, -3, -2, 0, 1, 2, 2, 1, 0, -1], 0, 2, 0, 3, 0),
        ("Konser salonu", "Canlı salon havası", "music", [2, 1, 0, 0, 0, 0, 1, 1, 1, 1], 1, 1, 4, 1, 6),
        ("Ses yükseltme", "Kısık kaynaklar için daha yüksek ses", "plus", [0, 0, 0, 0, 0, 0, 0, 0, 0, 0], 0, 1, 0, 8, 0),
    ];

    // ---------- Equalizer APO bulma ----------
    static string? KlasorBul()
    {
        foreach (var (kok, deger, ek) in new[] { (@"SOFTWARE\EqualizerAPO", "ConfigPath", ""), (@"SOFTWARE\EqualizerAPO", "InstallPath", "config") })
        {
            try
            {
                using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(kok);
                if (k?.GetValue(deger) is string s && s.Length > 0) { var y = ek.Length > 0 ? Path.Combine(s, ek) : s; if (Directory.Exists(y)) return y; }
            }
            catch { }
        }
        var varsayilan = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO", "config");
        return Directory.Exists(varsayilan) ? varsayilan : null;
    }
    static string? KurulumKlasoru() => KlasorBul() is { } c ? Path.GetDirectoryName(c.TrimEnd('\\')) : null;

    /// <summary>Equalizer APO'nun kurulu olduğu ses aygıtı sayısı (Configurator kaydı; okunamazsa null).</summary>
    static int? AygitSayisi()
    {
        try
        {
            using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\EqualizerAPO\Child APOs");
            return k?.GetSubKeyNames().Length;
        }
        catch { return null; }
    }

    // ---------- Ayarlar ----------
    static JsonObject Varsayilan()
    {
        var d = new JsonObject { ["power"] = true, ["preset"] = "Dengeli", ["bandCount"] = 10, ["gains"] = Sayilar(new double[10]), ["effects"] = new JsonObject { ["clarity"] = 0, ["ambience"] = 0, ["width"] = 0, ["boost"] = 0, ["bass"] = 0 }, ["userPresets"] = new JsonArray() };
        if (FxSoundOnAyari() is { } fx) ((JsonArray)d["userPresets"]!).Add(fx);
        return d;
    }

    /// <summary>FxSound'dan kalan son ayar (status.json) varsa "m27up" gibi kişisel ön ayar olarak bir kez aktarılır.</summary>
    static JsonObject? FxSoundOnAyari()
    {
        try
        {
            var yol = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FxSound", "status.json");
            if (!File.Exists(yol)) return null;
            var s = JsonNode.Parse(File.ReadAllText(yol, Encoding.UTF8).TrimStart('﻿')) as JsonObject;
            var bantlar = J.Dizi(J.Nesne(s?["equalizer"])["bands"]).OfType<JsonObject>().Select(b => (F: J.Sayi(b["frequency"]) ?? 0, G: J.Sayi(b["gain"]) ?? 0)).Where(b => b.F > 0).ToArray();
            if (bantlar.Length < 3) return null;
            var ef = J.Nesne(s?["effects"]);
            var ad = J.S(s?["selected_preset"]) is { Length: > 0 } a ? a : "FxSound";
            return new JsonObject
            {
                ["name"] = ad + " (FxSound'dan)",
                ["bandCount"] = 10,
                ["gains"] = Sayilar(Yeniden(bantlar.Select(b => b.F).ToArray(), bantlar.Select(b => b.G).ToArray(), F10)),
                ["effects"] = new JsonObject { ["clarity"] = Yuvarla(J.Sayi(ef["clarity"]) ?? 0), ["ambience"] = Yuvarla(J.Sayi(ef["ambience"]) ?? 0), ["width"] = Yuvarla(J.Sayi(ef["surround"]) ?? 0), ["boost"] = Yuvarla(J.Sayi(ef["dynamicboost"]) ?? 0), ["bass"] = Yuvarla(J.Sayi(ef["bass"]) ?? 0) },
            };
        }
        catch { return null; }
    }

    static JsonObject Yukle()
    {
        var d = Veri.Oku(AyarDosyasi) as JsonObject;
        if (d is null) { d = Varsayilan(); Veri.Yaz(AyarDosyasi, d, true); }
        int bant = (int)(J.Sayi(d["bandCount"]) ?? 10); if (bant is not (10 or 15 or 31)) bant = 10;
        var g = J.Dizi(d["gains"]).Select(x => Math.Clamp(J.Sayi(x) ?? 0, -12, 12)).ToArray();
        if (g.Length != bant) g = new double[bant];
        d["bandCount"] = bant; d["gains"] = Sayilar(g);
        var ef = J.Nesne(d["effects"]); var yeni = new JsonObject();
        foreach (var e in Efektler) yeni[e] = Math.Clamp(J.Sayi(ef[e]) ?? 0, 0, 10);
        d["effects"] = yeni;
        if (d["userPresets"] is not JsonArray) d["userPresets"] = new JsonArray();
        if (!J.Mantik(d["power"])) d["power"] = true;
        return d;
    }

    // ---------- Durum ----------
    public static JsonObject Anlik()
    {
        lock (Kilit)
        {
            var d = Yukle();
            var klasor = KlasorBul();
            int bant = (int)J.Sayi(d["bandCount"])!.Value;
            var on = new JsonArray();
            foreach (var h in Hazir) on.Add(new JsonObject { ["name"] = h.Ad, ["description"] = h.Aciklama, ["icon"] = h.Simge, ["builtIn"] = true });
            foreach (var u in J.Dizi(d["userPresets"]).OfType<JsonObject>()) on.Add(new JsonObject { ["name"] = J.S(u["name"]), ["description"] = "Kişisel ön ayar", ["icon"] = "user", ["builtIn"] = false });
            var sonuc = new JsonObject
            {
                ["available"] = klasor is not null,
                ["engine"] = "Equalizer APO",
                ["reason"] = klasor is null ? "Ses motoru (Equalizer APO) kurulu değil. Kurulumdan sonra ses aygıtını seçip bilgisayarı bir kez yeniden başlat." : null,
                ["linked"] = klasor is not null && Bagli(klasor),
                ["devices"] = AygitSayisi() is int n ? n : null,
                ["power"] = J.Dogru(d["power"]),
                ["preset"] = J.S(d["preset"]),
                ["bandCount"] = bant,
                ["frequencies"] = Sayilar(Frekanslar(bant)),
                ["gains"] = J.K(d["gains"]),
                ["effects"] = J.K(d["effects"]),
                ["preamp"] = Yuvarla(OnKazanc(d)),
                ["presets"] = on,
                ["install"] = J.K(kurulum),
                ["engineVersion"] = MotorSurum,
            };
            return sonuc;
        }
    }

    static bool Bagli(string klasor)
    {
        try { var c = Path.Combine(klasor, "config.txt"); return File.Exists(c) && File.ReadAllText(c).Contains("Include: " + MotorDosyasi, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    // ---------- Değiştir ----------
    public static JsonObject Degistir(JsonObject body)
    {
        var islem = J.S(body["action"]) ?? throw new DeckHatasi("'action'");
        lock (Kilit)
        {
            var d = Yukle();
            int bant = (int)J.Sayi(d["bandCount"])!.Value;
            switch (islem)
            {
                case "power": d["power"] = J.Dogru(body["value"]); break;
                case "preset": OnAyarUygula(d, J.S(body["value"]) ?? throw new DeckHatasi("Ön ayar adı gerekli")); break;
                case "band":
                    {
                        var i = (int)(J.Sayi(body["index"]) ?? -1); var g = J.Sayi(body["value"]) ?? double.NaN;
                        if (i < 0 || i >= bant || !double.IsFinite(g) || g is < -12 or > 12) throw new DeckHatasi("Geçersiz bant değeri");
                        var a = Kazanclar(d); a[i] = Yuvarla(g); d["gains"] = Sayilar(a); d["preset"] = null; break;
                    }
                case "bands":
                    {
                        var a = J.Dizi(body["value"]).Select(x => J.Sayi(x) ?? double.NaN).ToArray();
                        if (a.Length != bant || a.Any(x => !double.IsFinite(x) || x is < -12 or > 12)) throw new DeckHatasi("Geçersiz eğri");
                        d["gains"] = Sayilar(a.Select(Yuvarla).ToArray()); d["preset"] = null; break;
                    }
                case "effect":
                    {
                        var e = J.S(body["effect"]); var v = J.Sayi(body["value"]) ?? double.NaN;
                        if (e is null || !Efektler.Contains(e) || !double.IsFinite(v) || v is < 0 or > 10) throw new DeckHatasi("Geçersiz efekt");
                        J.Nesne(d["effects"])[e] = Yuvarla(v); d["preset"] = null; break;
                    }
                case "bandCount":
                    {
                        var yeni = (int)(J.Sayi(body["value"]) ?? 0);
                        if (yeni is not (10 or 15 or 31)) throw new DeckHatasi("Bant sayısı 10, 15 ya da 31 olabilir");
                        d["gains"] = Sayilar(Yeniden(Frekanslar(bant), Kazanclar(d), Frekanslar(yeni)).Select(Yuvarla).ToArray()); d["bandCount"] = yeni; break;
                    }
                case "reset":
                    d["gains"] = Sayilar(new double[bant]); foreach (var e in Efektler) J.Nesne(d["effects"])[e] = 0; d["preset"] = "Dengeli"; break;
                case "save":
                    {
                        var ad = (J.S(body["name"]) ?? "").Trim();
                        if (ad.Length is < 1 or > 40) throw new DeckHatasi("Ön ayar adı 1–40 karakter olmalı");
                        if (Hazir.Any(h => h.Ad.Equals(ad, StringComparison.OrdinalIgnoreCase))) throw new DeckHatasi("Bu ad hazır ayarlardan birine ait");
                        var liste = (JsonArray)d["userPresets"]!;
                        foreach (var eski in liste.OfType<JsonObject>().Where(u => string.Equals(J.S(u["name"]), ad, StringComparison.OrdinalIgnoreCase)).ToList()) liste.Remove(eski);
                        if (liste.Count >= 20) throw new DeckHatasi("En fazla 20 kişisel ön ayar saklanır");
                        liste.Add(new JsonObject { ["name"] = ad, ["bandCount"] = bant, ["gains"] = J.K(d["gains"]), ["effects"] = J.K(d["effects"]) });
                        d["preset"] = ad; break;
                    }
                case "delete":
                    {
                        var ad = J.S(body["name"]); var liste = (JsonArray)d["userPresets"]!;
                        var u = liste.OfType<JsonObject>().FirstOrDefault(x => J.S(x["name"]) == ad) ?? throw new DeckHatasi("Ön ayar bulunamadı");
                        liste.Remove(u); if (J.S(d["preset"]) == ad) d["preset"] = null; break;
                    }
                case "install": KurulumuBaslat(); return Anlik();
                case "configurator":
                    {
                        var exe = KurulumKlasoru() is { } k ? Path.Combine(k, "Configurator.exe") : null;
                        if (exe is null || !File.Exists(exe)) throw new DeckHatasi("Equalizer APO Configurator bulunamadı");
                        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });   // kendi yönetici iznini ister
                        return Anlik();
                    }
                default: throw new DeckHatasi("Bilinmeyen ses stüdyosu işlemi");
            }
            Veri.Yaz(AyarDosyasi, d, true);
            MotoruYaz(d);
        }
        return Anlik();
    }

    static void OnAyarUygula(JsonObject d, string ad)
    {
        int bant = (int)J.Sayi(d["bandCount"])!.Value;
        var h = Hazir.FirstOrDefault(x => x.Ad == ad);
        if (h.Ad is not null)
        {
            d["gains"] = Sayilar(Yeniden(F10, h.Kazanc, Frekanslar(bant)).Select(Yuvarla).ToArray());
            d["effects"] = new JsonObject { ["clarity"] = h.Netlik, ["ambience"] = h.Ortam, ["width"] = h.Genislik, ["boost"] = h.Yukseltme, ["bass"] = h.Bas };
        }
        else
        {
            var u = J.Dizi(d["userPresets"]).OfType<JsonObject>().FirstOrDefault(x => J.S(x["name"]) == ad) ?? throw new DeckHatasi("Ön ayar bulunamadı");
            int ub = (int)(J.Sayi(u["bandCount"]) ?? 10); var ug = J.Dizi(u["gains"]).Select(x => J.Sayi(x) ?? 0).ToArray();
            if (ug.Length != Frekanslar(ub).Length) throw new DeckHatasi("Ön ayar bozuk");
            d["gains"] = Sayilar(Yeniden(Frekanslar(ub), ug, Frekanslar(bant)).Select(Yuvarla).ToArray());
            var ue = J.Nesne(u["effects"]); var ye = new JsonObject(); foreach (var e in Efektler) ye[e] = Math.Clamp(J.Sayi(ue[e]) ?? 0, 0, 10); d["effects"] = ye;
        }
        d["preset"] = ad; d["power"] = true;
    }

    // ---------- Motor dosyası ----------
    // Efektler (0–10) → filtreler. FxSound'daki adlarla:
    //   Netlik (fidelity): 2,5 kHz varlık + 3,5 kHz raf + 11 kHz "hava"     Bas: 105 Hz alçak raf + 300 Hz'de hafif çamur kesme
    //   Dinamik güç: düşük sesle duyulmayan bas/tizi kaldıran ses yüksekliği eğrisi + genel kazanç
    //   3B çevresel: orta/yan dengesi (yan kanal güçlenir)                  Ortam: oda yankısı (Convolution, iki kanalda farklı kuyruk)
    static (double Bas, double Net, double Gen, double Din, double Ort) Efekt(JsonObject d)
    {
        var ef = J.Nesne(d["effects"]);
        return ((J.Sayi(ef["bass"]) ?? 0), (J.Sayi(ef["clarity"]) ?? 0), (J.Sayi(ef["width"]) ?? 0), (J.Sayi(ef["boost"]) ?? 0), (J.Sayi(ef["ambience"]) ?? 0));
    }

    /// <summary>Kırpılmayı önlemek için otomatik ön kazanç: en yüksek toplam yükseltme kadar kısılır; Dinamik güç biraz geri ekler.</summary>
    static double OnKazanc(JsonObject d)
    {
        var g = Kazanclar(d); var e = Efekt(d);
        double tepe = Math.Max(0, g.DefaultIfEmpty(0).Max()) + Math.Max(Math.Max(e.Bas * 0.8, e.Net * 0.6), e.Din * 0.55) * 0.8 + e.Ort * 0.08;
        return Math.Round(-tepe + e.Din * 0.5, 1);
    }

    public static string MotorMetni(JsonObject d, int? orneklemeHizi = null)
    {
        var s = new StringBuilder();
        s.AppendLine("# ALACHEM Ses stüdyosu — TabletDeck yazar, elle değiştirme. Ayarlar TabletDeck > Ses stüdyosu kartında.");
        if (!J.Dogru(d["power"])) { s.AppendLine("# Ses işleme kapalı."); return s.ToString(); }
        int bant = (int)(J.Sayi(d["bandCount"]) ?? 10); var f = Frekanslar(bant); var g = Kazanclar(d); var e = Efekt(d);
        s.Append("Preamp: ").Append(Sayi(OnKazanc(d))).AppendLine(" dB");
        s.Append("GraphicEQ: ").AppendLine(string.Join("; ", f.Select((x, i) => Sayi(x) + " " + Sayi(i < g.Length ? g[i] : 0))));
        if (e.Bas > 0)
        {
            s.Append("Filter: ON LSC Fc 105 Hz Gain ").Append(Sayi(e.Bas * 0.8)).AppendLine(" dB Q 0.7");
            s.Append("Filter: ON PK Fc 300 Hz Gain ").Append(Sayi(-e.Bas * 0.15)).AppendLine(" dB Q 1");
        }
        if (e.Net > 0)
        {
            s.Append("Filter: ON PK Fc 2500 Hz Gain ").Append(Sayi(e.Net * 0.24)).AppendLine(" dB Q 1.2");
            s.Append("Filter: ON HSC Fc 3500 Hz Gain ").Append(Sayi(e.Net * 0.6)).AppendLine(" dB Q 0.7");
            s.Append("Filter: ON HSC Fc 11000 Hz Gain ").Append(Sayi(e.Net * 0.3)).AppendLine(" dB Q 0.7");
        }
        if (e.Din > 0)
        {
            s.Append("Filter: ON LSC Fc 80 Hz Gain ").Append(Sayi(e.Din * 0.55)).AppendLine(" dB Q 0.7");
            s.Append("Filter: ON HSC Fc 8000 Hz Gain ").Append(Sayi(e.Din * 0.35)).AppendLine(" dB Q 0.7");
        }
        double gen = e.Gen * 0.04;
        if (gen > 0) s.Append("Copy: L=").Append(Sayi(1 + gen)).Append("*L+-").Append(Sayi(gen)).Append("*R R=").Append(Sayi(1 + gen)).Append("*R+-").Append(Sayi(gen)).AppendLine("*L");
        if (e.Ort > 0 && orneklemeHizi is int hz) s.Append("Convolution: ").AppendLine(OrtamDosyasi(hz));
        return s.ToString();
    }

    static string OrtamDosyasi(int hz) => $"alachem-ortam-{hz}.wav";

    /// <summary>Ortam (oda yankısı) için dürtü yanıtı: başta doğrudan ses (1,0), ardından iki kanalda farklı, üstel sönen gürültü kuyruğu.
    /// Karışım 0–10 → %0–30; yankı süresi 0,35–0,9 s. Stereo dosya: kuyruğun kanallar arasında farklı olması sahneyi de genişletir.</summary>
    public static byte[] OrtamWav(int hz, double miktar)
    {
        double karisim = Math.Clamp(miktar, 0, 10) * 0.03, sure = 0.35 + Math.Clamp(miktar, 0, 10) * 0.055;
        int n = (int)(hz * sure), on = (int)(hz * 0.012);   // 12 ms ön gecikme
        var rnd = new Random(7);
        var veri = new float[n * 2];
        veri[0] = 1f; veri[1] = 1f;
        double tau = sure / 6.9;   // RT60 → üstel sabit
        double enerji = 0; var kuyruk = new double[n * 2];
        for (int i = on; i < n; i++)
        {
            double t = (i - on) / (double)hz, zarf = Math.Exp(-t / tau) * Math.Min(1, (i - on) / (hz * 0.004));
            for (int c = 0; c < 2; c++) { var v = (rnd.NextDouble() * 2 - 1) * zarf; kuyruk[i * 2 + c] = v; enerji += v * v; }
        }
        var olcek = karisim / Math.Sqrt(Math.Max(enerji / 2, 1e-9));
        // tizleri yumuşat (basit tek kutuplu alçak geçiren) → doğal oda sesi
        double a = Math.Exp(-2 * Math.PI * 6000 / hz), y0 = 0, y1 = 0;
        for (int i = 0; i < n; i++)
        {
            y0 = (1 - a) * kuyruk[i * 2] + a * y0; y1 = (1 - a) * kuyruk[i * 2 + 1] + a * y1;
            veri[i * 2] += (float)(y0 * olcek); veri[i * 2 + 1] += (float)(y1 * olcek);
        }
        using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
        int bayt = veri.Length * 4;
        w.Write("RIFF"u8); w.Write(36 + bayt); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)3); w.Write((short)2); w.Write(hz); w.Write(hz * 8); w.Write((short)8); w.Write((short)32);
        w.Write("data"u8); w.Write(bayt); foreach (var x in veri) w.Write(x);
        return ms.ToArray();
    }

    /// <summary>Varsayılan çıkış aygıtının karıştırma örnekleme hızı (Equalizer APO bu hızda çalışır; yankı dosyası aynı hızda olmalı).</summary>
    static int? AygitHizi()
    {
        try { using var e = new MMDeviceEnumerator(); using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); using var a = d.AudioClient; return a.MixFormat.SampleRate; }
        catch { return null; }
    }

    // Yankı dosyası tek örnekleme hızına göredir; son yazılan hız (Kilit altında).
    static bool yankiAcik; static int? yankiHizi;
    internal static bool YankiYenilensin(bool acik, int? yazilan, int? simdiki) => acik && simdiki is not null && simdiki != yazilan;

    static void MotoruYaz(JsonObject d)
    {
        var klasor = KlasorBul();
        if (klasor is null) return;   // motor yoksa ayar yine saklanır; kurulunca uygulanır
        try
        {
            var hz = Efekt(d).Ort > 0 ? AygitHizi() : null;
            if (hz is int h) File.WriteAllBytes(Path.Combine(klasor, OrtamDosyasi(h)), OrtamWav(h, Efekt(d).Ort));
            File.WriteAllText(Path.Combine(klasor, MotorDosyasi), MotorMetni(d, hz), new UTF8Encoding(false));
            BaglantiyiKur(klasor);
            yankiAcik = J.Dogru(d["power"]) && Efekt(d).Ort > 0; yankiHizi = hz;
        }
        catch (UnauthorizedAccessException) { throw new DeckHatasi("Equalizer APO config klasörüne yazılamıyor (izin yok)"); }
        catch (IOException e) { throw new DeckHatasi("Ses motoru dosyası yazılamadı: " + e.Message); }
    }

    /// <summary>config.txt yalnız bizim dosyamızı içersin. İlk seferde eski config.txt yedeklenir (config.txt.alachem-yedek).</summary>
    static void BaglantiyiKur(string klasor)
    {
        var c = Path.Combine(klasor, "config.txt");
        if (Bagli(klasor)) return;
        var yedek = c + ".alachem-yedek";
        if (File.Exists(c) && !File.Exists(yedek)) File.Copy(c, yedek);
        File.WriteAllText(c, "# ALACHEM Ses stüdyosu (TabletDeck). Eski ayar: config.txt.alachem-yedek\r\nInclude: " + MotorDosyasi + "\r\n", new UTF8Encoding(false));
    }

    /// <summary>Uygulama açılışında: motor kuruluysa son ayarı yeniden yazar (Equalizer APO sonradan kurulduysa da bağlanır).
    /// Sonra yankı açıkken varsayılan çıkışı izler: başka hızdaki kulaklığa geçilince (ya da açılışta aygıt yokken sonradan gelince) dosya yenilenir.</summary>
    public static void Baslat()
    {
        try { lock (Kilit) { var d = Yukle(); MotoruYaz(d); } } catch { }
        while (!Dur.Bekle(5))
            try { lock (Kilit) if (yankiAcik && YankiYenilensin(yankiAcik, yankiHizi, AygitHizi())) MotoruYaz(Yukle()); } catch { }
    }

    // ---------- Motoru uygulama içinden kurma ----------
    public const string MotorSurum = "1.4.2";
    const string MotorAdresi = "https://sourceforge.net/projects/equalizerapo/files/1.4.2/EqualizerAPO-x64-1.4.2.exe/download";
    const string MotorSha256 = "7403be7427bbe1936a40dded082829b6e217fc4f5990fee5cba501f0ae055afa";   // resmî SourceForge dosyası, 11 980 366 bayt
    static JsonObject kurulum = new() { ["state"] = "idle" };

    static void KurulumuBaslat()
    {
        if (KlasorBul() is not null) throw new DeckHatasi("Ses motoru zaten kurulu");
        if (J.S(kurulum["state"]) is "downloading") return;
        kurulum = new JsonObject { ["state"] = "downloading", ["message"] = "Equalizer APO " + MotorSurum + " indiriliyor…" };
        _ = Task.Run(async () =>
        {
            try
            {
                var klasor = Path.Combine(Path.GetTempPath(), "Alachem"); Directory.CreateDirectory(klasor);
                var hedef = Path.Combine(klasor, "EqualizerAPO-x64-" + MotorSurum + ".exe");
                using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromMinutes(5) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Wget/1.21.4");   // SourceForge doğrudan aynaya yönlendirsin (HTML sayfası değil)
                var veri = await http.GetByteArrayAsync(MotorAdresi);
                var iz = Convert.ToHexString(SHA256.HashData(veri)).ToLowerInvariant();
                if (iz != MotorSha256) throw new DeckHatasi("İndirilen dosya doğrulanamadı; kurulmadı.");
                await File.WriteAllBytesAsync(hedef, veri);
                // Dosya okumaya açık tutulur: kurulum başlayana kadar başka program değiştiremez
                using (var tut = new FileStream(hedef, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (Convert.ToHexString(SHA256.HashData(tut)).ToLowerInvariant() != MotorSha256) throw new DeckHatasi("İndirilen dosya doğrulanamadı; kurulmadı.");
                    Process.Start(new ProcessStartInfo(hedef) { UseShellExecute = true });   // kurulum kendi yönetici iznini ister
                }
                kurulum = new JsonObject { ["state"] = "launched", ["message"] = "Kurulum açıldı. Kurulumun sonunda kullandığın ses aygıtını işaretle, sonra bilgisayarı yeniden başlat." };
            }
            catch (Exception e) { kurulum = new JsonObject { ["state"] = "error", ["message"] = e is DeckHatasi ? e.Message : "İndirme başarısız: " + J.Kisalt(e.Message, 120) }; }
        });
    }

    // ---------- Yardımcılar ----------
    static double[] Kazanclar(JsonObject d) => J.Dizi(d["gains"]).Select(x => J.Sayi(x) ?? 0).ToArray();
    static JsonArray Sayilar(IEnumerable<double> x) => new(x.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
    static double Yuvarla(double v) => Math.Round(v * 2, MidpointRounding.AwayFromZero) / 2;   // 0,5 dB adım
    static string Sayi(double v) => Math.Round(v, 2).ToString("0.##", Inv);

    /// <summary>Eğriyi log-frekansta doğrusal aradeğerleyerek başka bant ızgarasına taşır (uçlarda sabit).</summary>
    public static double[] Yeniden(double[] kf, double[] kg, double[] hf)
    {
        var sonuc = new double[hf.Length];
        for (int i = 0; i < hf.Length; i++)
        {
            double x = Math.Log2(hf[i]);
            if (x <= Math.Log2(kf[0])) { sonuc[i] = kg[0]; continue; }
            if (x >= Math.Log2(kf[^1])) { sonuc[i] = kg[^1]; continue; }
            int j = 0; while (j < kf.Length - 2 && Math.Log2(kf[j + 1]) < x) j++;
            double a = Math.Log2(kf[j]), b = Math.Log2(kf[j + 1]);
            sonuc[i] = kg[j] + (kg[j + 1] - kg[j]) * (x - a) / (b - a);
        }
        return sonuc;
    }
}
