using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// <summary>Hızlı panel (iPhone'da çekilen widget'lar gibi): ekranın sağ/sol kenarında (ya da üst ortasında), hep üstte duran ince bir tutamak.
/// Adresteki ?side= right | left | top yeri belirler. Tutamak tıklanınca telefon boyutunda bir panel kenardan kayarak açılır ve /mini.html'deki küçük widget'ları gösterir; fare panelden
/// çıkınca, şeride yeniden basınca ya da Esc'e basınca geri kapanır. Tam ekran oyun / sunum sırasında şerit gizlenir.
/// Pencere odak çalmaz (WS_EX_NOACTIVATE), görev çubuğunda ve Alt+Tab'da görünmez.</summary>
sealed class DropWindow : Form
{
    readonly int parent; readonly Uri address; readonly string folder;
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(17, 20, 24) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 250 }, anim = new() { Interval = 12 };
    readonly string side;
    bool open, ready, klavye; int disariMs, saniye; double p, hedef;
    DateTime kontrolZaman; Rectangle sonAlan;

    // Mantıksal (96 DPI) ölçüler: üst şerit, kenar tutamağı, açık panel
    const int SeritG = 168, SeritY = 14, KenarG = 14, KenarY = 132, PanelG = 392, PanelY = 660;
    int S(int v) => (int)Math.Round(v * DeviceDpi / 96.0);
    bool Yan => side != "top";
    (int g, int y) Kapali => Yan ? (KenarG, KenarY) : (SeritG, SeritY);
    int PanelYuk => Math.Max(320, Math.Min(PanelY, (int)(Alan.Height * 96.0 / DeviceDpi) - 24));

    public DropWindow(int parent, Uri address, string folder)
    {
        this.parent = parent; this.address = address; this.folder = folder; Dil.Kur(folder);
        var q = System.Web.HttpUtility.ParseQueryString(address.Query)["side"];
        side = q is "left" or "top" ? q : "right";
        Text = "TabletDeck hızlı panel"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(17, 20, 24);
        Controls.Add(web);
        Yerlestir();
        try { kontrolZaman = File.GetLastWriteTimeUtc(Path.Combine(folder, "drop-control.json")); } catch { }
        Shown += async (_, _) => await Baslat();
        timer.Tick += (_, _) => Tick();
        anim.Tick += (_, _) => Adim();
        timer.Start();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var c = base.CreateParams; c.ExStyle |= 0x80 /* TOOLWINDOW */ | 0x08000000 /* NOACTIVATE */ | 0x8 /* TOPMOST */; return c; }
    }

    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

    Rectangle Alan { get { var e = Screen.PrimaryScreen ?? Screen.AllScreens[0]; return Yan ? e.WorkingArea : e.Bounds; } }

    /// <summary>Açılma oranına (p: 0 kapalı, 1 açık) göre boyutu hesaplayıp yerleştirir.</summary>
    void Yerlestir()
    {
        var (kg, ky) = Kapali;
        Konumla((int)Math.Round(kg + (PanelG - kg) * p), (int)Math.Round(ky + (PanelYuk - ky) * p));
    }

    /// <summary>Pencereyi seçilen kenara (dikeyde ortalı) ya da üst ortaya yerleştirir; kenara bakan köşeler düz, öbürleri yuvarlak.</summary>
    void Konumla(int g, int y)
    {
        var a = Alan; int w = S(g), h = S(y);
        int x = side == "right" ? a.Right - w : side == "left" ? a.Left : a.Left + (a.Width - w) / 2;
        int t = Yan ? a.Top + (a.Height - h) / 2 : a.Top;
        Bounds = new Rectangle(x, t, w, h);
        int r = S(p > 0.05 ? 26 : 12);
        sonAlan = a;
        var rg = side == "right" ? CreateRoundRectRgn(0, 0, w + r, h + 1, r, r) : side == "left" ? CreateRoundRectRgn(-r, 0, w + 1, h + 1, r, r) : CreateRoundRectRgn(0, -r, w + 1, h + 1, r, r);
        // FromHrgn bölgeyi kopyalar; asıl silinmezse her animasyon karesinde bir GDI nesnesi sızar (sınır 10.000).
        try { Region = Region.FromHrgn(rg); } catch { } finally { DeleteObject(rg); }
    }

    async Task Baslat()
    {
        try
        {
            var ortam = await CoreWebView2Environment.CreateAsync(null, Path.Combine(folder, "DropProfile"));
            await web.EnsureCoreWebView2Async(ortam);
            var core = web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false; core.Settings.AreDevToolsEnabled = false; core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreHostObjectsAllowed = false; core.Settings.IsZoomControlEnabled = false;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.NavigationStarting += (_, e) => { if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || u.Scheme != "http" || u.Authority != address.Authority) e.Cancel = true; };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.WebMessageReceived += (_, e) =>
            {
                try
                {
                    using var d = JsonDocument.Parse(e.WebMessageAsJson);
                    switch (d.RootElement.GetProperty("type").GetString())
                    {
                        case "toggle": Ac(!open); break;
                        case "open": Ac(true); break;
                        case "close": Ac(false); break;
                    }
                }
                catch { }
            };
            core.NavigationCompleted += (_, _) => { ready = true; Dil.Bildir(web); Bildir(); };
            core.ProcessFailed += (_, e) => { if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited) BeginInvoke(Close); };   // boş pencere kalmasın; TabletDeck 5 sn içinde yeniden açar
            core.Navigate(address.ToString());
        }
        catch { Close(); }
    }

    void Bildir() { if (ready) try { web.CoreWebView2.PostWebMessageAsJson(open ? "{\"action\":\"state\",\"open\":true}" : "{\"action\":\"state\",\"open\":false}"); } catch { } }

    void Ac(bool ac)
    {
        if (ac == open && !anim.Enabled) return;
        open = ac; disariMs = 0; hedef = ac ? 1 : 0;
        if (ac) Bildir();
        anim.Start();
    }

    // Kısa kayma animasyonu (kenardan açılır, kenara kapanır).
    void Adim()
    {
        p += (hedef - p) * 0.35;
        if (Math.Abs(hedef - p) < 0.02) { p = hedef; anim.Stop(); Yerlestir(); if (!open) Bildir(); return; }
        Yerlestir();
    }

    void Tick()
    {
        try { if (Process.GetProcessById(parent).HasExited) { Close(); return; } } catch { Close(); return; }
        if (Dil.Degisti()) Dil.Bildir(web);
        // Kısayol tuşu (sunucu drop-control.json yazar): paneli aç / kapat.
        try
        {
            var t = File.GetLastWriteTimeUtc(Path.Combine(folder, "drop-control.json"));
            if (t != kontrolZaman) { kontrolZaman = t; if (!Visible) Show(); klavye = !open; Ac(!open); return; }
        }
        catch { }
        // Tam ekran oyun / sunum / meşgul modda şerit gizlenir.
        if (++saniye % 4 == 0 && !open)
        {
            bool gizle = SHQueryUserNotificationState(out var st) == 0 && st is 2 or 3 or 4;
            if (gizle && Visible) Hide(); else if (!gizle && !Visible) Show();
            if (!gizle && !anim.Enabled && Alan != sonAlan) Yerlestir();   // çözünürlük ya da ekran değişti: tutamak kenarda kalsın
        }
        // Açıkken fare 1 sn panelin dışında kalırsa ya da Esc'e basılırsa kapanır.
        if (open && !anim.Enabled)
        {
            if ((Control.ModifierKeys == Keys.None) && (GetAsyncKeyState(0x1B) & 0x8000) != 0) { Ac(false); return; }
            // Klavyeyle açıldıysa fare bir kez panele girene kadar kendiliğinden kapanmaz.
            if (klavye) { if (Bounds.Contains(Cursor.Position)) klavye = false; return; }
            if (!Bounds.Contains(Cursor.Position)) { disariMs += timer.Interval; if (disariMs >= 1000) Ac(false); }
            else disariMs = 0;
        }
    }
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

    protected override void Dispose(bool disposing) { if (disposing) { timer.Dispose(); anim.Dispose(); web.Dispose(); } base.Dispose(disposing); }
}
