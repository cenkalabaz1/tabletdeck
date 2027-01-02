using System.Diagnostics;
using System.Globalization;

namespace Alachem.TabletDeck;

/// <summary>Hızlı panel (iPhone'daki çekmece widget'ları gibi): ekranın üst ortasında hep üstte duran şerit; basınca telefon
/// boyutunda mini widget paneli açılır. DeckHost'un "drop" kipidir ve /mini.html'i gösterir. "masaustu" belgesindeki
/// dropPanel ayarı (varsayılan açık) kapatılırsa pencere de kapanır.</summary>
public static class Cekmece
{
    static readonly object Kilit = new();
    static Process? surec;

    public static bool Istendi => !J.Yanlis(Masaustu.Ayarlar()["dropPanel"]);
    /// <summary>Panelin yeri: "right" (varsayılan, sağ kenar), "left" (sol kenar) ya da "top" (üst orta).</summary>
    public static string Yan => J.S(Masaustu.Ayarlar()["dropSide"]) is "left" or "top" ? J.S(Masaustu.Ayarlar()["dropSide"])! : "right";
    static string? surecYan;
    public static bool Acik { get { lock (Kilit) return surec is { HasExited: false }; } }

    /// <summary>Eşleştirme anahtarı değişti: pencere kapanır, işçi yenisiyle açar.</summary>
    public static void Yenile() { lock (Kilit) { try { surec?.Kill(); } catch { } surec = null; } }

    public static void Esitle()
    {
        bool iste = !Dur.Istendi && Istendi && !Kapanis.Sessiz && !OyunModu.PaneliGizle; var yan = Yan;
        lock (Kilit)
        {
            // Yer değişince pencere yeni yerinde yeniden açılır.
            if (iste && surec is { HasExited: false } eski && surecYan != yan) { try { eski.Kill(); eski.WaitForExit(2000); } catch { } surec = null; }
            if (iste && surec is not { HasExited: false })
            {
                var exe = Path.Combine(Veri.Uygulama, "helpers", "DeckHost", "DeckHost.exe");
                if (!File.Exists(exe)) return;
                var adres = $"http://127.0.0.1:{Uclar.Port}/mini.html?side={yan}"; surecYan = yan;
                try { surec = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, Environment = { ["TABLETDECK_ANAHTAR"] = Uclar.Anahtar }, ArgumentList = { Environment.ProcessId.ToString(CultureInfo.InvariantCulture), adres, "drop", Veri.Klasor } }); }
                catch (System.ComponentModel.Win32Exception) { surec = null; }
            }
            else if (!iste && surec is { HasExited: false } p)
            {
                try { p.Kill(); } catch { }
                surec = null;
            }
        }
    }

    /// <summary>Kısayol tuşu: açık olan hızlı paneli açar ya da kapatır (DeckHost "drop-control.json" dosyasını izler).</summary>
    public static void Gecis()
    {
        if (!Acik) return;
        Veri.Yaz("drop-control.json", new System.Text.Json.Nodes.JsonObject { ["action"] = "toggle", ["at"] = J.Simdi() });
    }

    /// <summary>Arka plan işi: panel kapanırsa (çökme, Explorer yeniden başlaması) ayar açıkken yeniden açar.</summary>
    public static void Isci()
    {
        Esitle();
        while (!Dur.Istendi)
        {
            if (Dur.Bekle(5)) break;
            try { Esitle(); } catch { }
        }
        lock (Kilit) { try { if (surec is { HasExited: false }) surec.Kill(); } catch { } }
    }
}
