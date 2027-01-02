using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

/// <summary>Masaüstü Sistem izleyici (Advanced SystemCare'in performans izleyicisi gibi): çerçevesiz, görev çubuğunda ve
/// Alt+Tab'da görünmeyen küçük pencere. Masaüstüne gömülüdür: sahibi masaüstü penceresidir (Progman) ve hep en altta durur;
/// açık pencerelerin arkasında kalır, masaüstü göründüğünde görünür. Explorer yeniden başlarsa pencere kapanır ve TabletDeck yeniden açar. /widget.html'i gösterir. Sayfa sürükleme ve boyut iletisi gönderir; konum TabletDeck'e kaydedilir.
/// Varsayılan yer: birincil ekranın sağ üst köşesi.</summary>
sealed class WidgetWindow : Form
{
    readonly int parent; readonly Uri address; readonly string folder, token;
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(17, 21, 27) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(5) };
    ContextMenuStrip? menu; bool ayrintili;

    public WidgetWindow(int parent, Uri address, string folder)
    {
        this.parent = parent; this.address = address; this.folder = folder; Dil.Kur(folder);
        token = address.Fragment.TrimStart('#').Split('&').FirstOrDefault(s => s.StartsWith("token="))?[6..] ?? "";
        Text = "Sistem izleyici"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = false; StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(17, 21, 27); Size = new Size(248, 76);
        var alan = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        var q = System.Web.HttpUtility.ParseQueryString(address.Query);
        Location = int.TryParse(q["x"], out var x) && int.TryParse(q["y"], out var y) && Screen.AllScreens.Any(s => s.WorkingArea.Contains(x + 20, y + 10))
            ? new Point(x, y) : new Point(alan.Right - Width - 16, alan.Top + 16);
        Controls.Add(web);
        Shown += async (_, _) => { Gom(); await Baslat(); };
        Resize += (_, _) => Yuvarla();
        timer.Tick += (_, _) => { Gom(); if (Dil.Degisti()) { menu?.Dispose(); menu = null; Dil.Bildir(web); } try { if (Process.GetProcessById(parent).HasExited) Close(); } catch { Close(); } };
        timer.Start();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var c = base.CreateParams; c.ExStyle |= 0x80 /* WS_EX_TOOLWINDOW */ | 0x08000000 /* WS_EX_NOACTIVATE */; return c; }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? sinif, string? ad);
    [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr sonra, int x, int y, int w, int hh, uint f);
    static readonly IntPtr EnAlt = new(1); // HWND_BOTTOM

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);

    /// <summary>Masaüstüne göm: sahibi Progman olunca pencere masaüstünün hemen üstünde kalır, "Masaüstünü göster"de gizlenmez.
    /// WinForms görev çubuğu dışı pencereye kendi gizli sahibini atadığından gösterimden sonra ve zamanlayıcıyla yeniden uygulanır.</summary>
    void Gom()
    {
        if (!IsHandleCreated) return;
        var masaustu = FindWindow("Progman", null);
        if (masaustu != IntPtr.Zero && GetWindow(Handle, 4 /* GW_OWNER */) != masaustu) SetWindowLongPtr(Handle, -8 /* GWLP_HWNDPARENT */, masaustu);
        SetWindowPos(Handle, EnAlt, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /* NOSIZE|NOMOVE|NOACTIVATE */);
    }

    [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }
    protected override void WndProc(ref Message m)
    {
        // Her z-sıra değişiminde en altta kal (tıklanınca da öne gelmesin).
        if (m.Msg == 0x0046 /* WM_WINDOWPOSCHANGING */ && m.LParam != IntPtr.Zero)
        {
            var p = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
            if ((p.flags & 0x0004 /* SWP_NOZORDER */) == 0) { p.hwndInsertAfter = EnAlt; Marshal.StructureToPtr(p, m.LParam, false); }
        }
        base.WndProc(ref m);
    }

    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    // FromHrgn bölgeyi kopyalar; asıl GDI nesnesi silinmezse her boyutta biri sızar.
    void Yuvarla() { var rg = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, 18, 18); try { Region = Region.FromHrgn(rg); } catch { } finally { DeleteObject(rg); } }

    async Task Baslat()
    {
        try
        {
            var ortam = await CoreWebView2Environment.CreateAsync(null, Path.Combine(folder, "WidgetProfile"));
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
                    using var d = JsonDocument.Parse(e.WebMessageAsJson); var r = d.RootElement;
                    switch (r.GetProperty("type").GetString())
                    {
                        case "drag":
                            ReleaseCapture(); SendMessage(Handle, 0xA1 /* WM_NCLBUTTONDOWN */, 2 /* HTCAPTION */, IntPtr.Zero);
                            _ = Post("monitor", new { x = Left, y = Top });
                            break;
                        case "menu":
                            // Sağ tık menüsü (RAM'i boşalt, ekran görüntüsü, güç, kompakt mod, ayarlar, gizle, çıkış).
                            ayrintili = r.TryGetProperty("acik", out var ac) && ac.ValueKind == JsonValueKind.True;
                            menu ??= WidgetMenu.Olustur(Post, j => { try { web.CoreWebView2?.PostWebMessageAsJson(j); } catch { } }, () => ayrintili, Handle);
                            menu.Show(Cursor.Position);
                            break;
                        case "size":
                            int w = Math.Clamp(r.GetProperty("w").GetInt32(), 160, 520), h = Math.Clamp(r.GetProperty("h").GetInt32(), 48, 720);
                            var alan = Screen.FromControl(this).WorkingArea; bool sagda = Right >= alan.Right - 40;
                            var yeni = new Rectangle(sagda ? Right - w : Left, Top, w, h);
                            if (yeni.Bottom > alan.Bottom) yeni.Y = Math.Max(alan.Top, alan.Bottom - h);
                            Bounds = yeni;
                            break;
                    }
                }
                catch { }
            };
            core.NavigationCompleted += (_, _) => Dil.Bildir(web);
            core.ProcessFailed += (_, e) => { if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited) BeginInvoke(Close); };   // boş pencere kalmasın; TabletDeck 5 sn içinde yeniden açar
            core.Navigate(address.ToString());
        }
        catch { Close(); }
    }

    async Task Post(string path, object data)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(address, "/api/" + path));
            req.Headers.Add("X-Deck-Token", token);
            req.Content = new StringContent(JsonSerializer.Serialize(data), Encoding.UTF8, "application/json");
            using var _ = await http.SendAsync(req);
        }
        catch { }
    }

    protected override void Dispose(bool disposing) { if (disposing) { timer.Dispose(); web.Dispose(); http.Dispose(); } base.Dispose(disposing); }
}
