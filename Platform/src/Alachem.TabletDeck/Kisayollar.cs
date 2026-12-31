using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Genel kısayol tuşları (Windows RegisterHotKey): oyun modunu aç/kapat, hızlı paneli aç/kapat, odak sayacını başlat/duraklat.
/// Ayarlar "masaustu" belgesinin "hotkeys" alanında: { gameMode|quickPanel|focus: { enabled, modifiers, key } }.
/// modifiers: Alt 1, Ctrl 2, Shift 4, Win 8 (toplanır); key: Windows sanal tuş kodu. Yalnız bu tuş birleşimleri dinlenir, başka tuş okunmaz.</summary>
public static class Kisayollar
{
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint tid, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr hWnd, uint min, uint max, uint remove);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    const uint WM_HOTKEY = 0x312, WM_QUIT = 0x12, WM_YENILE = 0x8001, MOD_NOREPEAT = 0x4000;

    static readonly string[] Adlar = ["gameMode", "quickPanel", "focus"];
    static readonly Dictionary<string, (bool Acik, int Mod, int Tus)> Varsayilan = new()
    {
        ["gameMode"] = (true, 3, 0x47),   // Ctrl+Alt+G
        ["quickPanel"] = (true, 3, 0x50), // Ctrl+Alt+P (Ctrl+Alt+Q Türkçe klavyede AltGr+Q = @ olduğu için kullanılmaz)
        ["focus"] = (true, 3, 0x4F),      // Ctrl+Alt+O
    };
    static readonly object Kilit = new();
    static uint iplik;
    static readonly Dictionary<string, string> durum = [];

    public static JsonObject Ayar()
    {
        var a = J.Nesne(Masaustu.Ayarlar()["hotkeys"]); var s = new JsonObject();
        foreach (var ad in Adlar)
        {
            var (acik, mod, tus) = Varsayilan[ad]; var h = J.Nesne(a[ad]);
            s[ad] = new JsonObject
            {
                ["enabled"] = h.ContainsKey("enabled") ? J.Dogru(h["enabled"]) : acik,
                ["modifiers"] = J.Sayi(h["modifiers"]) is { } m ? (int)m : mod, ["key"] = J.Sayi(h["key"]) is { } k ? (int)k : tus,
            };
        }
        return s;
    }

    public static JsonObject Anlik()
    {
        var s = Ayar();
        lock (Kilit) foreach (var ad in Adlar) ((JsonObject)s[ad]!)["status"] = durum.GetValueOrDefault(ad, "off");
        return s;
    }

    /// <summary>POST /api/hotkeys: { gameMode?|quickPanel?|focus?: { enabled, modifiers, key } }</summary>
    public static JsonObject Degistir(JsonObject body)
    {
        var a = J.Nesne(Masaustu.Ayarlar()["hotkeys"]); var mevcut = Ayar();
        foreach (var (ad, v) in body)
        {
            if (!Adlar.Contains(ad) || v is not JsonObject h || h.Any(kv => kv.Key is not ("enabled" or "modifiers" or "key"))) throw new DeckHatasi("Geçersiz kısayol ayarı");
            var y = (JsonObject)mevcut[ad]!.DeepClone();
            if (h.ContainsKey("enabled")) { if (!J.Mantik(h["enabled"])) throw new DeckHatasi("Geçersiz kısayol seçimi"); y["enabled"] = J.Dogru(h["enabled"]); }
            if (h.ContainsKey("modifiers")) { if (!J.Sayi(h["modifiers"], out var m) || m is < 1 or > 15 || m != Math.Floor(m)) throw new DeckHatasi("Kısayolda en az bir Ctrl, Alt, Shift ya da Win tuşu olmalı"); y["modifiers"] = (int)m; }
            if (h.ContainsKey("key")) { if (!J.Sayi(h["key"], out var k) || k is < 0x08 or > 0xFE || k != Math.Floor(k) || k is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C) throw new DeckHatasi("Bu tuş kısayol olamaz"); y["key"] = (int)k; }
            a[ad] = y;
        }
        // Aynı birleşim iki işe atanamaz.
        var son = J.Birlestir(mevcut, a);
        var acik = Adlar.Select(ad => J.Nesne(son[ad])).Where(h => J.Dogru(h["enabled"])).Select(h => (J.Sayi(h["modifiers"]), J.Sayi(h["key"]))).ToList();
        if (acik.Count != acik.Distinct().Count()) throw new DeckHatasi("Aynı tuş birleşimi iki işe atanamaz");
        var d = Depo.Ana.Nesne("masaustu"); d["hotkeys"] = a.DeepClone(); Depo.Ana.Kaydet("masaustu", d);
        uint t; lock (Kilit) t = iplik;
        if (t != 0) { PostThreadMessage(t, WM_YENILE, IntPtr.Zero, IntPtr.Zero); Thread.Sleep(150); }
        return Anlik();
    }

    static void Kaydet()
    {
        var s = Ayar();
        for (int i = 0; i < Adlar.Length; i++)
        {
            UnregisterHotKey(IntPtr.Zero, i + 1);
            var h = (JsonObject)s[Adlar[i]]!; string sonuc = "off";
            if (J.Dogru(h["enabled"]))
                sonuc = RegisterHotKey(IntPtr.Zero, i + 1, (uint)(J.Sayi(h["modifiers"]) ?? 0) | MOD_NOREPEAT, (uint)(J.Sayi(h["key"]) ?? 0)) ? "ok" : "busy";
            lock (Kilit) durum[Adlar[i]] = sonuc;
        }
    }

    static void Calistir(int id)
    {
        var ad = id >= 1 && id <= Adlar.Length ? Adlar[id - 1] : null;
        // İşler ayrı iş parçacığında: mesaj döngüsü bekletilmez.
        Dur.Is("kisayol", () =>
        {
            try
            {
                switch (ad)
                {
                    case "gameMode": OyunModu.Gecis(); break;
                    case "quickPanel": Cekmece.Gecis(); break;
                    case "focus": Masa.OdakGecis(); break;
                }
            }
            catch { }
        });
    }

    /// <summary>Arka plan işi: kısayolları kaydeder ve basılınca ilgili işi yapar.</summary>
    public static void Isci()
    {
        lock (Kilit) iplik = GetCurrentThreadId();
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0); // iş parçacığının mesaj kuyruğunu oluştur
        Kaydet();
        // Kapanışta mesaj döngüsünü bitir.
        var t = iplik; Dur.Is("kisayol-bekci", () => { Dur.T.WaitHandle.WaitOne(); PostThreadMessage(t, WM_QUIT, IntPtr.Zero, IntPtr.Zero); });
        while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0)
        {
            if (m.message == WM_HOTKEY) Calistir((int)m.wParam);
            else if (m.message == WM_YENILE) Kaydet();
        }
        for (int i = 0; i < Adlar.Length; i++) UnregisterHotKey(IntPtr.Zero, i + 1);
        lock (Kilit) iplik = 0;
    }
}
