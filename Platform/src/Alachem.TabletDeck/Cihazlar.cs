using System.Buffers.Binary;
using System.IO.Hashing;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using HidSharp;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Alachem.TabletDeck;

/// <summary>Kumandalar ve çevre aygıtları (devices.py, dsx.py, generic_pads.py).</summary>
public sealed class Cihazlar
{
    public static readonly Cihazlar Ana = new();
    readonly object kilit = new(), padKilit = new();
    readonly SemaphoreSlim taramaKilidi = new(1, 1);
    JsonObject durum = new() { ["bluetooth"] = new JsonArray(), ["steelseries"] = new JsonArray(), ["scanning"] = false };
    readonly Dictionary<string, (HidStream Akis, JsonObject? Son, long Damga)> hidler = [];
    List<HidDevice> hidOgeler = []; long hidZaman;
    readonly Dictionary<string, JsonObject> gorulen = [];
    long sonOkuma;
    readonly Dsu dsu = new();

    static readonly (int Maske, string Ad)[] XDugmeler = [(1, "UP"), (2, "DOWN"), (4, "LEFT"), (8, "RIGHT"), (16, "START"), (32, "BACK"), (64, "LS"), (128, "RS"), (256, "LB"), (512, "RB"), (4096, "A"), (8192, "B"), (16384, "X"), (32768, "Y")];
    static readonly int[] SonyUrunler = [0x0ce6, 0x0df2, 0x05c4, 0x09cc, 0x0ba0];
    static readonly int[] Ds4 = [0x05c4, 0x09cc, 0x0ba0];

    public JsonObject Anlik { get { lock (kilit) return (JsonObject)durum.DeepClone(); } }

    public void Isci()
    {
        long sonraki = 0;
        try
        {
            while (!Dur.Istendi)
            {
                if (!Kapi.Acik("controller") || Environment.TickCount64 - Interlocked.Read(ref sonOkuma) > 5000) Birak();
                if (Kapi.Etkilesimli && Environment.TickCount64 >= sonraki && (Kapi.Acik("controller") || Kapi.Acik("keyboard")))
                { Yenile(Kapi.Acik("controller")); sonraki = Environment.TickCount64 + (long)Kapi.Aralik(20, 60).TotalMilliseconds; }
                if (Dur.Bekle(1)) break;
            }
        }
        finally { Birak(); }
    }

    public void Yenile(bool bluetoothDahil = true)
    {
        if (!taramaKilidi.Wait(0)) return;
        lock (kilit) durum["scanning"] = true;
        try
        {
            // Bluetooth sürücüsü takılırsa ya da hata verirse eski liste kalır; USB aygıtları yine yenilenir
            string? hata = null; var bt = J.Dizi(Anlik["bluetooth"]);
            if (bluetoothDahil)
                try { bt = BluetoothAsync().GetAwaiter().GetResult(); }
                catch (Exception e) { hata = e is OperationCanceledException ? "Bluetooth taraması yanıt vermedi." : J.Kisalt(e.Message, 150); }
            var steel = new JsonArray(); var gorulenler = new HashSet<(int, string?)>();
            foreach (var d in DeviceList.Local.GetHidDevices(0x1038))
            {
                string? urun = null, uretici = null; try { urun = d.GetProductName(); } catch { } try { uretici = d.GetManufacturer(); } catch { }
                if (!gorulenler.Add((d.ProductID, urun))) continue;
                steel.Add(new JsonObject { ["name"] = urun ?? "SteelSeries klavye", ["vendor"] = uretici ?? "SteelSeries", ["productId"] = d.ProductID.ToString("X4"), ["connection"] = d.DevicePath.Contains("bth", StringComparison.OrdinalIgnoreCase) ? "Bluetooth" : "USB", ["connected"] = true, ["battery"] = null });
            }
            var gamesense = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SteelSeries", "SteelSeries Engine 3", "coreProps.json"));
            lock (kilit) { durum["bluetooth"] = bt; durum["steelseries"] = steel; durum["gamesense"] = gamesense; durum["updated"] = J.Simdi(); durum["error"] = hata; }
        }
        catch (Exception e) { lock (kilit) durum["error"] = J.Kisalt(e.Message, 150); }
        finally { lock (kilit) durum["scanning"] = false; taramaKilidi.Release(); }
    }

    static async Task<JsonArray> BluetoothAsync()
    {
        using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var satirlar = new List<JsonObject>();
        foreach (var (secici, tur) in new[] { (BluetoothDevice.GetDeviceSelector(), "Bluetooth"), (BluetoothLEDevice.GetDeviceSelector(), "Bluetooth LE") })
        {
            var liste = await DeviceInformation.FindAllAsync(secici, ["System.Devices.Aep.IsConnected"], DeviceInformationKind.AssociationEndpoint).AsTask(sure.Token).WaitAsync(sure.Token);
            foreach (var d in liste)
            {
                bool bagli = false;
                try { bagli = d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out var v) && v is bool b && b; } catch { }
                if (string.IsNullOrEmpty(d.Name)) continue;
                satirlar.Add(new JsonObject { ["id"] = J.Sha(d.Id, 20), ["name"] = d.Name, ["paired"] = d.Pairing.IsPaired, ["connected"] = bagli, ["kind"] = tur });
            }
        }
        return Birlestir(satirlar);
    }

    /// <summary>Aynı aygıtın klasik ve LE kaydı tek satır olur; aynı adlı iki ayrı aygıt (iki DualSense) ayrı kalır.</summary>
    internal static JsonArray Birlestir(List<JsonObject> hepsi)
    {
        static bool Le(JsonObject d) => J.S(d["kind"]) == "Bluetooth LE";
        var satirlar = hepsi.Where(d => !Le(d)).ToList();
        var klasik = satirlar.Select(d => J.S(d["name"])).ToHashSet();
        foreach (var d in hepsi.Where(Le))
        {
            if (!klasik.Contains(J.S(d["name"]))) { satirlar.Add(d); continue; }
            if (J.Dogru(d["connected"]) && satirlar.FindIndex(x => J.S(x["name"]) == J.S(d["name"]) && !J.Dogru(x["connected"])) is >= 0 and var i
                && !satirlar.Any(x => J.S(x["name"]) == J.S(d["name"]) && J.Dogru(x["connected"]))) satirlar[i] = d;
        }
        return J.DiziYap(satirlar.OrderBy(d => !J.Dogru(d["connected"])).ThenBy(d => J.S(d["name"]), StringComparer.Ordinal).Select(x => (JsonNode?)x));
    }

    // ---------------------------------------------------------------- XInput
    public static List<JsonObject> XInput()
    {
        var l = new List<JsonObject>();
        for (int i = 0; i < 4; i++)
        {
            Yerel.XDurum s;
            try { if (Yerel.XInputGetState(i, out s) != 0) continue; } catch (DllNotFoundException) { return l; }
            var p = s.pad; var pil = "Bilinmiyor";
            if (Yerel.XInputGetBatteryInformation(i, 0, out var b) == 0)
                pil = b.kind == 1 ? "Kablolu" : b.kind is 2 or 3 ? b.level switch { 0 => "Boş", 1 => "Düşük", 2 => "Orta", 3 => "Dolu", _ => "Bilinmiyor" } : "Bilinmiyor";
            static double Eksen(int n) => Math.Clamp(n / 32767.0, -1, 1);
            l.Add(new JsonObject
            {
                ["id"] = "xinput:" + i, ["name"] = "Xbox / XInput " + (i + 1), ["family"] = "xbox", ["connected"] = true, ["readable"] = true, ["battery"] = pil,
                ["buttons"] = J.DiziYap(XDugmeler.Where(x => (p.buttons & x.Maske) != 0).Select(x => x.Ad)), ["lx"] = Eksen(p.lx), ["ly"] = -Eksen(p.ly), ["rx"] = Eksen(p.rx), ["ry"] = -Eksen(p.ry),
                ["lt"] = p.lt / 255.0, ["rt"] = p.rt / 255.0, ["rumble"] = true, ["source"] = "XInput · sanal DSX kumandası da bu listede görünebilir",
            });
        }
        return l;
    }

    public static void Titret(string? kimlik)
    {
        if (kimlik is null || !XInput().Any(p => J.S(p["id"]) == kimlik)) throw new DeckHatasi("Bağlı XInput kumandası yok");
        var i = int.Parse(kimlik.Split(':')[1]); var v = new Yerel.XTitresim { left = 18000, right = 18000 };
        if (Yerel.XInputSetState(i, ref v) != 0) throw new DeckHatasi("Titreşim komutu gönderilemedi");
        _ = Task.Delay(500).ContinueWith(_ => { var s = new Yerel.XTitresim(); Yerel.XInputSetState(i, ref s); });
    }

    // ---------------------------------------------------------------- Sony HID çözümleyicileri
    public static JsonObject? DualSense(byte[]? raw)
    {
        if (raw is null || raw.Length == 0) return null;
        byte[] yuk; bool basit;
        if (raw[0] == 0x31 && raw.Length >= 64) { yuk = raw[2..]; basit = false; }
        else if (raw[0] == 1 && raw.Length >= 10) { yuk = raw[1..]; basit = raw.Length < 64; }
        else return null;
        if (yuk.Length < 9) return null;
        var b = basit ? yuk[4..7] : yuk[7..10];
        var (lt, rt) = basit ? (yuk[7], yuk[8]) : (yuk[4], yuk[5]);
        var dugme = new List<string>(); var hat = b[0] & 15;
        foreach (var (yon, sapkalar) in new[] { ("UP", new[] { 0, 1, 7 }), ("RIGHT", new[] { 1, 2, 3 }), ("DOWN", new[] { 3, 4, 5 }), ("LEFT", new[] { 5, 6, 7 }) }) if (sapkalar.Contains(hat)) dugme.Add(yon);
        foreach (var (m, ad) in new[] { (0x10, "X"), (0x20, "A"), (0x40, "B"), (0x80, "Y") }) if ((b[0] & m) != 0) dugme.Add(ad);
        foreach (var (m, ad) in new[] { (1, "LB"), (2, "RB"), (16, "BACK"), (32, "START"), (64, "LS"), (128, "RS") }) if ((b[1] & m) != 0) dugme.Add(ad);
        if ((b[2] & 1) != 0) dugme.Add("PS");
        if ((b[2] & 2) != 0) dugme.Add("TOUCH");
        static double E(byte n) => (n - 127.5) / 127.5;
        var pil = basit || yuk.Length < 53 ? "—" : "~" + Math.Min(100, (yuk[52] & 15) * 10 + 5) + "%";
        return new JsonObject { ["buttons"] = J.DiziYap(dugme), ["lx"] = E(yuk[0]), ["ly"] = E(yuk[1]), ["rx"] = E(yuk[2]), ["ry"] = E(yuk[3]), ["lt"] = lt / 255.0, ["rt"] = rt / 255.0, ["battery"] = pil };
    }

    public static JsonObject? DualShock(byte[]? raw)
    {
        if (raw is null || raw.Length == 0) return null;
        byte[] yuk;
        if (raw[0] == 1) yuk = raw[1..]; else if (raw[0] == 0x11 && raw.Length >= 12) yuk = raw[3..]; else return null;
        if (yuk.Length < 9) return null;
        var sar = new byte[10]; sar[0] = 1; Array.Copy(yuk, 0, sar, 1, 4); Array.Copy(yuk, 4, sar, 5, 3); Array.Copy(yuk, 7, sar, 8, 2);
        var s = DualSense(sar)!; s["battery"] = "—";
        if (yuk.Length >= 32)
        {
            int st = yuk[29], seviye = st & 15; bool kablo = (st & 16) != 0;
            if (!kablo || seviye <= 11) { s["battery"] = "~" + Math.Min(100, seviye * 10 + 5) + "%"; s["charging"] = kablo && seviye <= 10; s["batteryFull"] = kablo && seviye == 11; }
        }
        return s;
    }

    public JsonObject Padler()
    {
        if (!Kapi.Acik("controller")) { Birak(); return new JsonObject { ["pads"] = new JsonArray(), ["dsx"] = new JsonObject(), ["paused"] = true }; }
        lock (padKilit)
        {
            Interlocked.Exchange(ref sonOkuma, Environment.TickCount64);
            var satirlar = XInput(); satirlar.AddRange(Joystick());
            if (Environment.TickCount64 - hidZaman > 1000)
            {
                hidOgeler = DeviceList.Local.GetHidDevices(0x054c).Where(d => SonyUrunler.Contains(d.ProductID) && OyunKumandasi(d)).ToList();
                hidZaman = Environment.TickCount64;
            }
            foreach (var oge in hidOgeler)
            {
                var anahtar = oge.DevicePath; var ds4 = Ds4.Contains(oge.ProductID);
                var satir = new JsonObject
                {
                    ["id"] = "hid:" + J.Sha(Encoding.UTF8.GetBytes(anahtar), 20), ["name"] = ds4 ? "DualShock 4 · PS4" : "DualSense · PS5", ["model"] = ds4 ? "ps4" : "ps5", ["family"] = "playstation",
                    ["connected"] = true, ["readable"] = false, ["rumble"] = false, ["battery"] = "—", ["source"] = anahtar.Contains("00001124-0000-1000-8000-00805f9b34fb", StringComparison.OrdinalIgnoreCase) || anahtar.Contains("bth", StringComparison.OrdinalIgnoreCase) ? "Bluetooth" : "USB",
                    ["buttons"] = new JsonArray(), ["lx"] = 0, ["ly"] = 0, ["rx"] = 0, ["ry"] = 0, ["lt"] = 0, ["rt"] = 0,
                };
                try
                {
                    if (!hidler.ContainsKey(anahtar)) { var a = oge.Open(); a.ReadTimeout = 1; hidler[anahtar] = (a, null, Environment.TickCount64); }
                    var (akis, son, damga) = hidler[anahtar];
                    var bitis = Environment.TickCount64 + 3; var tampon = new byte[Math.Max(oge.GetMaxInputReportLength(), 128)];
                    for (int i = 0; i < 128 && Environment.TickCount64 <= bitis; i++)
                    {
                        int n; try { n = akis.Read(tampon, 0, tampon.Length); } catch (TimeoutException) { break; }
                        if (n <= 0) break;
                        var c = ds4 ? DualShock(tampon[..n]) : DualSense(tampon[..n]);
                        if (c is not null) { son = c; damga = Environment.TickCount64; }
                    }
                    hidler[anahtar] = (akis, son, damga);
                    if (son is not null && Environment.TickCount64 - damga < 1000) { foreach (var (k, v) in son) satir[k] = v?.DeepClone(); satir["readable"] = true; }
                    else
                    {
                        satir["reason"] = "Yeni girdi paketi bekleniyor.";
                        if (Environment.TickCount64 - damga > 3000) { hidler.Remove(anahtar); try { akis.Dispose(); } catch { } hidZaman = 0; }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    if (hidler.Remove(anahtar, out var eski)) try { eski.Akis.Dispose(); } catch { }
                    satir["connected"] = false; satir["readable"] = false; satir["reason"] = "USB / Bluetooth bağlantısı yeniden aranıyor.";
                }
                satirlar.Add(satir);
            }
            var gecerli = hidOgeler.Select(d => d.DevicePath).ToHashSet();
            foreach (var k in hidler.Keys.Where(k => !gecerli.Contains(k)).ToList()) { try { hidler[k].Akis.Dispose(); } catch { } hidler.Remove(k); }

            var meta = Dsx.Bilgi(); var tum = dsu.Anlik(meta); tum.AddRange(satirlar);
            var bilinenler = J.Dizi(meta["devices"]).OfType<JsonObject>().ToList();
            foreach (var r in tum)
            {
                var kim = J.S(r["identity"]);
                var b = kim is { Length: > 0 } ? bilinenler.FirstOrDefault(d => J.S(d["identity"]) == kim) : null;
                if (b is not null) { r["name"] = J.K(b["name"]); r["profile"] = J.K(b["profile"]); r["virtualMode"] = J.K(b["virtualMode"]); }
                gorulen[J.S(r["id"])!] = (JsonObject)r.DeepClone();
            }
            var canli = tum.Select(r => J.S(r["id"])).ToHashSet();
            foreach (var (k, son) in gorulen)
                if (!canli.Contains(k))
                {
                    var o = new JsonObject(son.Where(kv => kv.Key is not ("buttons" or "lx" or "ly" or "rx" or "ry" or "lt" or "rt" or "motion" or "touch")).Select(kv => KeyValuePair.Create(kv.Key, kv.Value?.DeepClone())));
                    o["connected"] = false; o["readable"] = false; o["battery"] = "—"; tum.Add(o);
                }
            foreach (var b in Enumerable.Reverse(bilinenler))
                if (!tum.Any(r => J.S(r["identity"]) == J.S(b["identity"]))) tum.Add((JsonObject)b.DeepClone());
            return new JsonObject { ["pads"] = J.DiziYap(tum.Select(x => (JsonNode?)x)), ["dsx"] = meta, ["updated"] = J.Simdi() };
        }
    }

    static bool OyunKumandasi(HidDevice d)
    {
        try
        {
            foreach (var u in d.GetReportDescriptor().DeviceItems.SelectMany(i => i.Usages.GetAllValues()))
                if (u is 0x00010004 or 0x00010005) return true;
            return false;
        }
        catch { return true; }
    }

    public void Birak()
    {
        lock (padKilit)
        {
            foreach (var (a, _, _) in hidler.Values) try { a.Dispose(); } catch { }
            hidler.Clear(); hidOgeler = []; hidZaman = 0; dsu.Kapat();
        }
    }

    // ---------------------------------------------------------------- Windows joystick (üretici eşlemesi değişken: ham etiketler)
    static readonly object joyKilit = new();
    static Dictionary<int, Yerel.JoyCaps> joyOnbellek = []; static long joyDamga = long.MinValue / 2;
    public static List<JsonObject> Joystick()
    {
        var l = new List<JsonObject>();
        lock (joyKilit)
        {
            if (Environment.TickCount64 - joyDamga > 5000)
            {
                var bulunan = new Dictionary<int, Yerel.JoyCaps>();
                for (int i = 0; i < Math.Min(16, (int)Yerel.joyGetNumDevs()); i++) { var c = new Yerel.JoyCaps(); if (Yerel.joyGetDevCapsW((nuint)i, ref c, (uint)System.Runtime.InteropServices.Marshal.SizeOf<Yerel.JoyCaps>()) == 0) bulunan[i] = c; }
                joyOnbellek = bulunan; joyDamga = Environment.TickCount64;
            }
            foreach (var (i, c) in joyOnbellek)
            {
                var ad = (c.name ?? "").ToLowerInvariant();
                if (c.mid == 0x054c || new[] { "xbox", "xinput", "dualsense", "dualshock", "wireless controller" }.Any(ad.Contains)) continue;
                var p = new Yerel.JoyPos { size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Yerel.JoyPos>(), flags = 0xff };
                if (Yerel.joyGetPosEx((uint)i, ref p) != 0) continue;
                static double E(uint v, uint a, uint u) => u > a ? Math.Clamp((v - (double)a) * 2 / (u - a) - 1, -1, 1) : 0.0;
                var eksen = new JsonObject { ["x"] = E(p.x, c.xmin, c.xmax), ["y"] = E(p.y, c.ymin, c.ymax), ["z"] = E(p.z, c.zmin, c.zmax), ["r"] = E(p.r, c.rmin, c.rmax), ["u"] = E(p.u, c.umin, c.umax), ["v"] = E(p.v, c.vmin, c.vmax) };
                l.Add(new JsonObject
                {
                    ["id"] = "winmm:" + i, ["name"] = c.name, ["family"] = "generic", ["connected"] = true, ["readable"] = true, ["rumble"] = false, ["source"] = "Windows joystick · ham girdi", ["battery"] = "—",
                    ["buttons"] = J.DiziYap(Enumerable.Range(0, (int)Math.Min(c.buttons, 32)).Where(b => (p.buttons & (1u << b)) != 0).Select(b => "B" + (b + 1))), ["buttonCount"] = c.buttons, ["rawAxes"] = eksen,
                    ["pov"] = p.pov == 65535 ? null : p.pov / 100.0, ["lx"] = eksen["x"]!.DeepClone(), ["ly"] = eksen["y"]!.DeepClone(), ["rx"] = 0.0, ["ry"] = 0.0, ["lt"] = 0.0, ["rt"] = 0.0,
                    ["reason"] = "Ham eksen ve tuş numaraları gösterilir; tetik ve sağ analog eşlemesi üreticiye bağlıdır.",
                });
            }
        }
        return l;
    }
}

/// <summary>DSX kayıtlı aygıt bilgisi, resmî durum UDP'si ve salt okunur Cemuhook (DSU) girdisi (dsx.py). Tetik/LED/profil komutu GÖNDERİLMEZ.</summary>
public static class Dsx
{
    static readonly object Kilit = new(); static JsonObject meta = []; static long damga = long.MinValue / 2;

    static string? Kok()
    {
        var adaylar = new List<string>();
        foreach (var s in Yerel.Surecler(false)) if (s.Ad.Equals("dsx.exe", StringComparison.OrdinalIgnoreCase) && s.Exe is not null) adaylar.Add(Path.GetDirectoryName(s.Exe)!);
        adaylar.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steamapps", "common", "DSX", "Main_v3_Beta"));
        return adaylar.FirstOrDefault(p => File.Exists(Path.Combine(p, "DSX_Savefile", "app_settings.json")));
    }
    static JsonObject Oku(string yol) { try { return JsonNode.Parse(File.ReadAllText(yol, Encoding.UTF8).TrimStart('﻿')) as JsonObject ?? []; } catch { return []; } }

    public static JsonObject Bilgi()
    {
        lock (Kilit)
        {
            if (Environment.TickCount64 - damga < 5000) return (JsonObject)meta.DeepClone();
            var kok = Kok();
            var s = new JsonObject { ["installed"] = kok is not null, ["devices"] = new JsonArray(), ["profiles"] = new JsonArray(), ["running"] = Yerel.AdlaAcik("dsx.exe") };
            if (kok is not null)
            {
                var kayit = Path.Combine(kok, "DSX_Savefile"); var ayar = Oku(Path.Combine(kayit, "app_settings.json")); var klasor = Path.Combine(kayit, "Configuration Files", "Controller Profiles");
                var profiller = Directory.Exists(klasor) ? Directory.GetFiles(klasor, "*.dsx").Select(Path.GetFileNameWithoutExtension).ToList() : [];
                s["version"] = J.K(ayar["dsx_version"]); s["profile"] = J.K(ayar["SaveFile_LastUsedProfile"]); s["profiles"] = J.DiziYap(profiller!);
                s["udpEnabled"] = J.Dogru(ayar["use_incoming_udp"]); s["dsuEnabled"] = J.Dogru(ayar["use_outgoing_udp"]); s["dsuPort"] = ayar.ContainsKey("outgoing_udp_port_cemu") ? J.K(ayar["outgoing_udp_port_cemu"]) : 26760;
                var aygitlar = (JsonArray)s["devices"]!;
                foreach (var row in J.Dizi(Oku(Path.Combine(kayit, "Configuration Files", "Devices Info", "DevicesInfoList.json"))["controllers_list"]).OfType<JsonObject>())
                {
                    var d = J.Nesne(row["device_data"]); var profil = J.S(d["profile_name"]) ?? "";
                    var guvenli = profiller.Contains(profil) ? Path.Combine(klasor, profil + ".dsx") : null;
                    var kip = guvenli is not null ? J.Nesne(Oku(guvenli)["controller_general"])["ActiveVirtualDevice"]?.DeepClone() : null;
                    aygitlar.Add(new JsonObject
                    {
                        ["id"] = "dsx-known:" + (row["id"]?.ToString() ?? ""), ["name"] = J.S(d["alias_name"]) is { Length: > 0 } a ? a : J.S(d["device_name_original"]) is { Length: > 0 } o ? o : "DSX kumandası",
                        ["family"] = "playstation", ["deviceType"] = J.K(d["device_type"]), ["profile"] = profil, ["virtualMode"] = kip, ["dsuEnabled"] = J.Dogru(d["is_use_semuhook"]),
                        ["vid"] = J.K(d["vid"]), ["pid"] = J.K(d["pid"]), ["identity"] = J.Sha((d["mac_address"]?.ToString() ?? "").ToUpperInvariant(), 20),
                        ["connected"] = false, ["readable"] = false, ["source"] = "DSX kayıtlı aygıt · canlı bağlantı henüz doğrulanmadı", ["battery"] = "—",
                    });
                }
                if (J.Dogru(s["udpEnabled"]))
                {
                    try
                    {
                        var port = ayar.ContainsKey("incoming_udp_port") && J.Tam(ayar["incoming_udp_port"], out var pp) ? pp : 6969;
                        if (port is < 1 or > 65535) throw new FormatException();
                        using var u = new UdpClient(); u.Client.ReceiveTimeout = 150; u.Connect(IPAddress.Loopback, (int)port);
                        var istek = Encoding.UTF8.GetBytes("{\"instructions\":[{\"type\":0,\"parameters\":[]}]}"); u.Send(istek, istek.Length);
                        IPEndPoint? uc = null; var veri = JsonNode.Parse(u.Receive(ref uc)) as JsonObject ?? [];
                        s["statusAvailable"] = true;
                        foreach (var d in J.Dizi(veri["Devices"]).OfType<JsonObject>())
                        {
                            var kim = J.Sha((d["MacAddress"]?.ToString() ?? "").ToUpperInvariant(), 20);
                            if (aygitlar.OfType<JsonObject>().FirstOrDefault(r => J.S(r["identity"]) == kim) is { } b)
                            {
                                b["connected"] = true; b["battery"] = (d["BatteryLevel"]?.ToString() ?? "—") + "%"; b["source"] = "DSX UDP · bağlantı ve pil";
                                b["connection"] = (J.Sayi(d["ConnectionType"]) switch { 0 => "USB", 1 => "Bluetooth", 2 => "Dongle", _ => "—" });
                            }
                        }
                    }
                    catch (Exception e) when (e is SocketException or FormatException or System.Text.Json.JsonException) { s["statusAvailable"] = false; }
                }
                s["reason"] = J.Dogru(s["statusAvailable"]) ? "DSX UDP durum yayını açık." : "DSX → Mod Sistemi → UDP sunucusunu aç; canlı ham girdiler için ayrıca aygıtın Cemuhook yayını kullanılabilir.";
            }
            meta = s; damga = Environment.TickCount64; return (JsonObject)s.DeepClone();
        }
    }

    public static byte[] Paket(uint tur, byte[] yuk, uint istemci = 0x54444543)
    {
        var d = new byte[20 + yuk.Length];
        "DSUC"u8.CopyTo(d); BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(4), 1001); BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(6), (ushort)(4 + yuk.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(12), istemci); BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(16), tur); yuk.CopyTo(d, 20);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(8), Crc32.HashToUInt32(d));
        return d;
    }

    public static JsonObject? Coz(byte[] d)
    {
        if (d.Length < 100 || !d.AsSpan(0, 4).SequenceEqual("DSUS"u8) || BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(4)) != 1001) return null;
        var boyut = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(6)) + 16;
        if (boyut != 100 || d.Length != boyut || BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(16)) != 0x100002) return null;
        var kontrol = (byte[])d.Clone(); var crc = BinaryPrimitives.ReadUInt32LittleEndian(kontrol.AsSpan(8)); kontrol.AsSpan(8, 4).Clear();
        if (Crc32.HashToUInt32(kontrol) != crc) return null;
        var p = d[20..];
        if (p[1] != 2 || p[11] != 1) return null;
        var dugme = new List<string>();
        foreach (var (bit, ad) in new[] { (128, "LEFT"), (64, "DOWN"), (32, "RIGHT"), (16, "UP"), (8, "START"), (4, "RS"), (2, "LS"), (1, "BACK") }) if ((p[16] & bit) != 0) dugme.Add(ad);
        foreach (var (bit, ad) in new[] { (128, "Y"), (64, "B"), (32, "A"), (16, "X"), (8, "RB"), (4, "LB") }) if ((p[17] & bit) != 0) dugme.Add(ad);
        if (p[18] != 0) dugme.Add("PS");
        if (p[19] != 0) dugme.Add("TOUCH");
        var hareket = Enumerable.Range(0, 6).Select(i => (double)BinaryPrimitives.ReadSingleLittleEndian(p.AsSpan(56 + i * 4))).ToArray();
        static double E(byte n) => Math.Clamp((n - 128) / 127.0, -1, 1);
        return new JsonObject
        {
            ["id"] = "dsu:" + p[0], ["identity"] = J.Sha(string.Join(':', p[4..10].Select(n => n.ToString("X2"))), 20), ["name"] = "DSX / Cemuhook " + (p[0] + 1), ["family"] = "playstation",
            ["connected"] = true, ["readable"] = true, ["buttons"] = J.DiziYap(dugme), ["lx"] = E(p[20]), ["ly"] = -E(p[21]), ["rx"] = E(p[22]), ["ry"] = -E(p[23]), ["lt"] = p[35] / 255.0, ["rt"] = p[34] / 255.0,
            ["battery"] = p[10] switch { 1 => "Çok düşük", 2 => "Düşük", 3 => "Orta", 4 => "Yüksek", 5 => "Dolu", 238 => "Şarj oluyor", 239 => "Şarj tamam", _ => "—" },
            ["connection"] = p[3] switch { 1 => "USB", 2 => "Bluetooth", _ => "—" }, ["source"] = "DSX / Cemuhook · fiziksel girdi",
            ["motion"] = hareket.All(double.IsFinite) ? new JsonArray(hareket.Select(x => (JsonNode?)x).ToArray()) : null,
            ["touch"] = new JsonArray(new[] { 36, 42 }.Select(o => (JsonNode?)new JsonObject { ["active"] = p[o] != 0, ["x"] = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(o + 2)), ["y"] = BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(o + 4)) }).ToArray()),
            ["rumble"] = false,
        };
    }
}

/// <summary>DSU (Cemuhook) istemcisi: yalnız veri isteği gönderir, girdi okur.</summary>
public sealed class Dsu
{
    readonly object kilit = new(); Socket? soket; int? port; long sonIstek; readonly Dictionary<string, (long, JsonObject)> satirlar = [];

    public void Kapat() { lock (kilit) { soket?.Dispose(); soket = null; port = null; sonIstek = 0; satirlar.Clear(); } }

    public List<JsonObject> Anlik(JsonObject meta)
    {
        lock (kilit)
        {
            if (!J.Dogru(meta["dsuEnabled"]) || !J.Tam(meta["dsuPort"], out var p) || p is < 1 or > 65535) return [];
            try
            {
                if (soket is null || port != (int)p)
                {
                    soket?.Dispose(); soket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
                    soket.Bind(new IPEndPoint(IPAddress.Loopback, 0)); soket.Connect(IPAddress.Loopback, (int)p); port = (int)p;
                }
                if (Environment.TickCount64 - sonIstek > 1000) { soket.Send(Dsx.Paket(0x100002, new byte[8])); sonIstek = Environment.TickCount64; }
                var bitis = Environment.TickCount64 + 3; var tampon = new byte[2048];
                for (int i = 0; i < 128 && Environment.TickCount64 <= bitis; i++)
                {
                    int n; try { n = soket.Receive(tampon); } catch (SocketException) { break; }
                    if (Dsx.Coz(tampon[..n]) is { } r) satirlar[J.S(r["id"])!] = (Environment.TickCount64, r);
                }
            }
            catch (SocketException) { }
            return satirlar.Values.Where(x => Environment.TickCount64 - x.Item1 < 1000).Select(x => (JsonObject)x.Item2.DeepClone()).ToList();
        }
    }
}
