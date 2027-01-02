using System.Text.Json;
using Microsoft.Web.WebView2.WinForms;

/// <summary>Bu bilgisayarın arayüz dili. PC penceresindeki TR | EN seçimi dil.json'a yazılır; hızlı panel, masaüstü izleyici ve tepsi menüsü oradan okur
/// (her pencerenin WebView profili ayrı olduğundan localStorage paylaşılmaz). Dosya yoksa Türkçe.</summary>
static class Dil
{
    static string yol = ""; static DateTime zaman;
    public static bool En { get; private set; }
    public static string C(string tr, string en) => En ? en : tr;
    public static void Kur(string folder) { yol = Path.Combine(folder, "dil.json"); Degisti(); }
    public static bool Degisti()
    {
        try
        {
            var z = File.GetLastWriteTimeUtc(yol);
            if (z == zaman) return false;
            bool eski = En;
            if (File.Exists(yol)) { using var d = JsonDocument.Parse(File.ReadAllText(yol)); En = d.RootElement.GetProperty("dil").GetString() == "en"; }
            zaman = z;
            return En != eski;
        }
        catch { return false; }   // yazılırken okundu: sonraki turda yeniden bakılır
    }
    public static void Yaz(bool en)
    {
        if (en == En) return;
        En = en;
        try { File.WriteAllText(yol, en ? "{\"dil\":\"en\"}" : "{\"dil\":\"tr\"}"); } catch { }
    }
    public static void Bildir(WebView2 web) { try { web.CoreWebView2?.PostWebMessageAsJson(En ? "{\"action\":\"dil\",\"dil\":\"en\"}" : "{\"action\":\"dil\",\"dil\":\"tr\"}"); } catch { } }
}
