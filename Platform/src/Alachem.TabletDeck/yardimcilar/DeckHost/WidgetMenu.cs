using System.Diagnostics;
using System.Runtime.InteropServices;

/// <summary>Masaüstü Sistem izleyicinin sağ tık menüsü: RAM'i boşalt, ekran görüntüsü, güç, kompakt mod, ayarlar, gizle ve çıkış.
/// Hangi ölçülerin gösterileceği yine uygulamadan değiştirilir (Ayarlar > Gösterilecek ölçüler TabletDeck'i o pencerede açar).</summary>
static class WidgetMenu
{
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    /// <param name="post">TabletDeck'e POST (yol, gövde)</param>
    /// <param name="sayfa">Widget sayfasına ileti (JSON)</param>
    public static ContextMenuStrip Olustur(Func<string, object, Task> post, Action<string> sayfa, Func<bool> ayrintili, IntPtr pencere)
    {
        var m = new ContextMenuStrip { Renderer = new KoyuCizici(), ShowImageMargin = false, ShowCheckMargin = true, Font = new Font("Segoe UI", 9.5f), Padding = new Padding(2, 4, 2, 4) };
        ToolStripMenuItem Oge(string ad, Action? is_ = null) { var o = new ToolStripMenuItem(ad) { ForeColor = Color.FromArgb(236, 239, 241), Padding = new Padding(4, 3, 4, 3) }; if (is_ is not null) o.Click += (_, _) => is_(); return o; }
        void Ac(string hedef) { try { Process.Start(new ProcessStartInfo(hedef) { UseShellExecute = true }); } catch { } }
        bool Onayla(string soru) => MessageBox.Show(soru, "TabletDeck", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        var ram = Oge(Dil.C("RAM'i boşalt", "Free up RAM"), async () => { sayfa("{\"action\":\"boosting\"}"); await post("monitor", new { action = "boost" }); sayfa("{\"action\":\"refresh\"}"); });
        var ekran = Oge(Dil.C("Ekran görüntüsü", "Screenshot"), () => Ac("ms-screenclip:"));

        var guc = Oge(Dil.C("Güç", "Power"));
        guc.DropDown.Renderer = m.Renderer;
        guc.DropDownItems.AddRange(new ToolStripItem[]
        {
            Oge(Dil.C("Kilitle", "Lock"), () => LockWorkStation()),
            Oge(Dil.C("Ekranı kapat", "Turn off display"), () => SendMessage((IntPtr)0xFFFF, 0x0112 /* WM_SYSCOMMAND */, (IntPtr)0xF170 /* SC_MONITORPOWER */, (IntPtr)2)),
            Oge(Dil.C("Uyku", "Sleep"), () => Application.SetSuspendState(PowerState.Suspend, false, false)),
            new ToolStripSeparator(),
            Oge(Dil.C("Yeniden başlat…", "Restart…"), () => { if (Onayla(Dil.C("Bilgisayar yeniden başlatılsın mı? Kaydedilmemiş işler kaybolabilir.", "Restart the computer? Unsaved work may be lost."))) Ac2("shutdown.exe", "/r /t 0"); }),
            Oge(Dil.C("Bilgisayarı kapat…", "Shut down…"), () => { if (Onayla(Dil.C("Bilgisayar kapatılsın mı? Kaydedilmemiş işler kaybolabilir.", "Shut down the computer? Unsaved work may be lost."))) Ac2("shutdown.exe", "/s /t 0"); }),
        });

        var kompakt = Oge(Dil.C("Kompakt mod", "Compact mode"));
        kompakt.DropDown.Renderer = m.Renderer;
        var kisa = Oge(Dil.C("Kompakt (yalnız halkalar)", "Compact (rings only)"), () => sayfa("{\"action\":\"compact\",\"on\":true}"));
        var uzun = Oge(Dil.C("Ayrıntılı (ölçü satırları)", "Detailed (metric rows)"), () => sayfa("{\"action\":\"compact\",\"on\":false}"));
        kompakt.DropDownItems.AddRange(new ToolStripItem[] { kisa, uzun });

        var ayar = Oge(Dil.C("Ayarlar", "Settings"));
        ayar.DropDown.Renderer = m.Renderer;
        ayar.DropDownItems.AddRange(new ToolStripItem[]
        {
            Oge(Dil.C("Gösterilecek ölçüler…", "Metrics to show…"), () => _ = post("desktop-open", new { view = "monitor" })),
            Oge(Dil.C("TabletDeck'i aç", "Open TabletDeck"), () => _ = post("desktop-open", new { })),
            Oge(Dil.C("Görev Yöneticisi", "Task Manager"), () => Ac("taskmgr.exe")),
        });

        var gizle = Oge(Dil.C("İzleyiciyi gizle", "Hide monitor"), () => _ = post("monitor", new { desktop = false }));
        var cikis = Oge(Dil.C("Çıkış (TabletDeck'i kapat)", "Exit (close TabletDeck)"), () => _ = post("quit", new { }));

        m.Items.AddRange(new ToolStripItem[] { ram, ekran, new ToolStripSeparator(), guc, kompakt, ayar, new ToolStripSeparator(), gizle, cikis });
        m.Opening += (_, _) => { var a = ayrintili(); kisa.Checked = !a; uzun.Checked = a; };
        return m;

        static void Ac2(string exe, string arg) { try { Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true }); } catch { } }
    }

    /// <summary>Koyu menü görünümü (ekran görüntüsündeki gibi).</summary>
    sealed class KoyuCizici : ToolStripProfessionalRenderer
    {
        public KoyuCizici() : base(new Renkler()) { RoundedEdges = true; }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Color.FromArgb(200, 206, 210); base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle; var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var p = new Pen(Color.FromArgb(183, 236, 208), 2f);
            g.DrawLines(p, new[] { new PointF(r.Left + r.Width * .2f, r.Top + r.Height * .55f), new PointF(r.Left + r.Width * .42f, r.Top + r.Height * .75f), new PointF(r.Left + r.Width * .8f, r.Top + r.Height * .3f) });
        }
    }

    sealed class Renkler : ProfessionalColorTable
    {
        static readonly Color Zemin = Color.FromArgb(32, 35, 40), Secili = Color.FromArgb(58, 63, 72), Cizgi = Color.FromArgb(70, 74, 82);
        public override Color ToolStripDropDownBackground => Zemin;
        public override Color ImageMarginGradientBegin => Zemin;
        public override Color ImageMarginGradientMiddle => Zemin;
        public override Color ImageMarginGradientEnd => Zemin;
        public override Color MenuBorder => Cizgi;
        public override Color MenuItemBorder => Secili;
        public override Color MenuItemSelected => Secili;
        public override Color MenuItemSelectedGradientBegin => Secili;
        public override Color MenuItemSelectedGradientEnd => Secili;
        public override Color MenuItemPressedGradientBegin => Secili;
        public override Color MenuItemPressedGradientEnd => Secili;
        public override Color SeparatorDark => Cizgi;
        public override Color SeparatorLight => Zemin;
        public override Color CheckBackground => Zemin;
        public override Color CheckSelectedBackground => Secili;
        public override Color CheckPressedBackground => Secili;
    }
}
