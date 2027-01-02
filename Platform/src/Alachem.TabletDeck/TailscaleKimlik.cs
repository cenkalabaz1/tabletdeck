using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck;

/// <summary>Uzaktan gelen cihazın sahibi. Aynı Tailscale ağında başkaları da olabilir; panele yalnız bu bilgisayarla aynı Tailscale hesabındaki cihaz girer, eşleştirme anahtarını bilse bile.
/// Bu bilgisayardaki Tailscale'e sorulur, dışarı istek çıkmaz. Yanıt alınamazsa giriş yoktur.</summary>
public static class TailscaleKimlik
{
    static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe");
    static readonly ConcurrentDictionary<IPAddress, (Task<bool> Yanit, long Zaman)> bilinen = new();
    public static bool Kurulu => File.Exists(Exe);

    /// <summary>Testler değiştirir.</summary>
    internal static Func<string[], Task<string?>> Sor = SorAsync;

    static async Task<string?> SorAsync(string[] k)
    {
        if (!Kurulu) return null;
        var b = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }; foreach (var x in k) b.ArgumentList.Add(x);
        using var s = Process.Start(b); if (s is null) return null;
        using var sure = new CancellationTokenSource(5000);
        try { var y = await s.StandardOutput.ReadToEndAsync(sure.Token); await s.WaitForExitAsync(sure.Token); return s.ExitCode == 0 ? y : null; }
        catch (OperationCanceledException) { try { s.Kill(); } catch (InvalidOperationException) { } return null; }
    }

    static async Task<JsonObject?> JsonAsync(params string[] k)
    {
        try { return await Sor(k) is { } y ? JsonNode.Parse(y) as JsonObject : null; }
        catch (Exception e) when (e is System.Text.Json.JsonException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return null; }
    }

    /// <summary>Bu bilgisayarın Tailscale hesabı. Bağlı değilse ya da cihaz bir kişiye ait değilse (etiketli) null.</summary>
    public static async Task<(string No, string Ad)?> BenAsync()
    {
        var d = await JsonAsync("status", "--json", "--peers=false");
        if (J.S(d?["BackendState"]) != "Running" || d!["Self"] is not JsonObject ben || ben["Tags"] is JsonArray { Count: > 0 } || ben["UserID"]?.ToJsonString() is not { Length: > 0 } no || no == "0") return null;
        return (no, J.S((d["User"] as JsonObject)?[no]?["LoginName"]) ?? "");
    }

    /// <summary>Evet yanıtı beş dakika, hayır on saniye hatırlanır.</summary>
    public static Task<bool> BenimAsync(IPAddress ip)
    {
        var simdi = Environment.TickCount64;
        if (bilinen.TryGetValue(ip, out var b) && (!b.Yanit.IsCompleted || simdi - b.Zaman < (b.Yanit.Result ? 300_000 : 10_000))) return b.Yanit;
        if (bilinen.Count > 200) bilinen.Clear();
        var y = BakAsync(ip); bilinen[ip] = (y, simdi); return y;
    }

    static async Task<bool> BakAsync(IPAddress ip)
    {
        if (await BenAsync() is not { } ben) return false;
        var d = await JsonAsync("whois", "--json", ip.ToString());
        return d?["Node"] is JsonObject n && n["Tags"] is not JsonArray { Count: > 0 } && n["User"]?.ToJsonString() == ben.No;
    }

    /// <summary>Testler için.</summary>
    internal static void Sifirla() { bilinen.Clear(); Sor = SorAsync; }
}
