using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Kullanıcı TabletDeck'i "Tamamen kapat" ile kapatınca bir not düşülür. ALACHEM bekçi uygulamayı --background ile yeniden
/// başlatırsa sunucu iPad için çalışır ama masaüstü parçaları (sistem izleyici widget'ı, hızlı panel) açılmaz. Not; uygulama
/// elle açılınca (PanelAc, arka plan olmadan) ya da bilgisayar yeniden başlayınca geçersiz olur.</summary>
public static class Kapanis
{
    const string Dosya = "kullanici-kapatti.json";
    static volatile bool sessiz;

    /// <summary>Masaüstü parçaları kullanıcı kapattığı için açılmasın mı?</summary>
    public static bool Sessiz => sessiz;

    public static void Hazirla(bool arkaPlan)
    {
        if (!arkaPlan) { Sil(); return; }
        var zaman = J.Sayi(Veri.OkuNesne(Dosya)["time"]);
        sessiz = zaman is double z && z > OturumBasi();
        if (!sessiz) Sil();
    }

    /// <summary>Windows oturumunun açıldığı an. Hızlı başlatmada bilgisayar kapatılıp açılınca çalışma süresi sıfırlanmaz;
    /// bu yüzden oturumla birlikte başlayan sihost.exe'nin başlangıcına da bakılır.</summary>
    internal static double OturumBasi()
    {
        var bas = J.Simdi() - Environment.TickCount64 / 1000.0;
        using var ben = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName("sihost"))
            using (p)
                try { if (p.SessionId == ben.SessionId) bas = Math.Max(bas, new DateTimeOffset(p.StartTime).ToUnixTimeMilliseconds() / 1000.0); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        return bas;
    }

    /// <summary>POST /api/quit: kullanıcı uygulamayı kapattı.</summary>
    public static void Isaretle() { sessiz = true; Veri.Yaz(Dosya, new JsonObject { ["time"] = J.Simdi() }); }

    /// <summary>Kullanıcı pencereyi açtı: masaüstü parçaları yeniden açılır.</summary>
    public static void Uyan()
    {
        if (!sessiz) return;
        sessiz = false; Sil();
        try { Izleyici.Esitle(); } catch { }
        try { Cekmece.Esitle(); } catch { }
    }

    static void Sil() { try { File.Delete(Path.Combine(Veri.Klasor, Dosya)); } catch { } }
}
