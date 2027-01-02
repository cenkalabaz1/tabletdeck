// Kaldırma penceresi: sor, kaldır, sonucu yaz. BrickLab, MissingBrick, TabletDeck ve Alachemin'de bayt bayt aynı dosyadır: biri değişirse dördü değişir (dört uygulamanın OrtakDosyaTest'i denetler).
// Görünüş kurulum sihirbazınınkidir (kullanıcı kararı). Uygulamaya göre değişen yalnız ad, simge, kutular ve ek not.
#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace KurOrtak
{
    /// <summary>Programdan ayrı silinebilen bir klasör. Kutusu hep kapalı gelir; seçilmezse klasör durur.</summary>
    public sealed class Kutu
    {
        public readonly string Ad, Soru, Not; public readonly long Boy; public bool Secili; readonly string[] _klasorler;
        Kutu(string ad, string soru, string not, params string[] klasorler) { Ad = ad; Soru = soru; Not = not; _klasorler = klasorler; Boy = klasorler.Sum(Dosyalar.Boy); }
        /// <param name="ne">Silinince ne gider: "ayarların ve oturumun".</param>
        public static Kutu Veri(string klasor, string ne) { return new Kutu("Verilerim", "Verilerimi de sil", "Silinirse " + ne + " gider, geri alınamaz.", klasor); }
        public static Kutu Yedek(string klasor) { return new Kutu("Sunucudan inen yedekler", "Sunucudan inen yedekleri de sil", "Silinirse bu bilgisayardaki şifreli kopyalar gider, geri alınamaz.", klasor); }
        public static Kutu Model(params string[] klasorler) { return new Kutu("İndirilen çeviri motoru", "İndirilen çeviri motorunu da sil", "Silinirse yeniden indirmen gerekir. Kendi kurduğun programlara (Ollama gibi) dokunulmaz.", klasorler); }
        public bool Var { get { return _klasorler.Any(Directory.Exists); } }
        public string Boyut { get { return Boy >= 1L << 30 ? (Boy / 1073741824.0).ToString("0.0") + " GB" : Boy >= 1L << 20 ? (Boy >> 20) + " MB" : "1 MB'tan az"; } }
    }

    public sealed class KaldirPenceresi : Form
    {
        readonly string _program; readonly Kutu[] _kutular; readonly Func<string> _kaldir; bool _suruyor;
        readonly Panel _govde = new Panel { Dock = DockStyle.Fill }, _baslik = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = SystemColors.Window };
        readonly Label _ust = new Label { AutoSize = true, Location = new Point(20, 10), Font = new Font("Segoe UI Semibold", 11) }, _alt = new Label { AutoSize = true, Location = new Point(20, 34) };
        readonly Button _sil = Dugme("&Kaldır"), _vazgec = Dugme("&Vazgeç");

        /// <summary>Program kaldırıldı.</summary>
        public bool Bitti { get; private set; }

        /// <param name="kaldir">Kaldırır; seçimler kutuların Secili alanındadır. Sonuç sayfasına eklenen notu (yoksa boş) verir. Olmazsa iletisi gösterilen hata.</param>
        public KaldirPenceresi(string ad, Icon simge, IEnumerable<Kutu> kutular, Func<string> kaldir)
        {
            _program = ad; _kutular = kutular.Where(k => k.Var).ToArray(); _kaldir = kaldir;
            Text = ad + " Kaldırma"; Icon = simge; Font = new Font("Segoe UI", 9.5f); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(560, 400); BackColor = SystemColors.Window;
            using (var buyuk = new Icon(simge, 256, 256)) _baslik.Controls.AddRange(new Control[] { _ust, _alt, new PictureBox { Image = buyuk.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(40, 40), Location = new Point(506, 12) } });
            var dugmeler = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8, 12, 8, 8), BackColor = SystemColors.Control };
            _vazgec.Margin = new Padding(16, 0, 4, 0); dugmeler.Controls.AddRange(new Control[] { _vazgec, _sil });
            Controls.Add(_govde); Controls.Add(_baslik); Controls.Add(new Label { Dock = DockStyle.Bottom, Height = 1, BackColor = SystemColors.ControlDark }); Controls.Add(dugmeler);

            var p = new List<Control> { Yazi(_kutular.Length == 0 ? "Program bu bilgisayardan silinecek." : "Program bu bilgisayardan silinecek. Aşağıdakiler, işaretlemezsen durur ve yeniden kurunca kullanılır.", 0, 16) };
            foreach (var k in _kutular)
            {
                var c = new CheckBox { Text = k.Soru + " (" + k.Boyut + ")", AutoSize = true, Margin = new Padding(0, 0, 0, 2) }; c.CheckedChanged += (o, e) => k.Secili = c.Checked;
                p.Add(c); p.Add(Yazi(k.Not, 18, 16));
            }
            p.Add(Yazi("Sunucudaki verilere ve yedeklere hiç dokunulmaz.", 0, 0));
            Goster("Programı kaldır", ad + " kaldırılsın mı?", p);
            // Enter ve Esc vazgeçer: silmek için Kaldır'a basmak gerekir
            AcceptButton = CancelButton = _vazgec; _vazgec.Click += (o, e) => Close(); _sil.Click += async (o, e) => await Kaldir(); Shown += (o, e) => { Activate(); _vazgec.Focus(); };
        }

        static Button Dugme(string yazi) { return new Button { Text = yazi, AutoSize = true, MinimumSize = new Size(92, 30), Margin = new Padding(4, 0, 4, 0), UseVisualStyleBackColor = true }; }
        static Label Yazi(string s, int sol, int alt) { return new Label { Text = s, AutoSize = true, MaximumSize = new Size(500 - sol, 0), Margin = new Padding(sol, 0, 0, alt), UseMnemonic = false }; }

        void Goster(string ust, string alt, IEnumerable<Control> ic)
        {
            var p = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(28, 16, 20, 8) }; p.Controls.AddRange(ic.ToArray());
            _ust.Text = ust; _alt.Text = alt; _govde.Controls.Clear(); _govde.Controls.Add(p);
        }

        async Task Kaldir()
        {
            _suruyor = true; _sil.Enabled = _vazgec.Enabled = false;
            Goster("Kaldırılıyor", "Bitene kadar bekle.", new Control[] { Yazi(_program + " kaldırılıyor. Windows yönetici izni isteyebilir.", 0, 12), new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 25, Size = new Size(500, 20) } });
            string? hata = null; var ek = ""; try { ek = await Task.Run(_kaldir); } catch (Exception e) { hata = e.Message; }
            _suruyor = false; Sonuc(hata, ek);
        }

        /// <summary>Son sayfa: ne silindi, ne duruyor. Diske bakarak yazar; klasör yolu hiçbir sayfada gösterilmez (kullanıcı kararı).</summary>
        internal void Sonuc(string? hata, string ek)
        {
            Bitti = hata == null; var p = new List<Control>();
            if (hata != null) p.Add(Yazi(hata, 0, 12));
            else
            {
                var silinen = new[] { "Program" }.Concat(_kutular.Where(k => k.Secili && !k.Var).Select(k => k.Ad)); p.Add(Yazi("Silindi: " + string.Join(", ", silinen) + ".", 0, 12));
                var duran = _kutular.Where(k => k.Var).ToArray(); if (duran.Length > 0) p.Add(Yazi("Duruyor: " + string.Join(", ", duran.Select(k => k.Ad + (k.Secili ? " (bizim olmayan dosyalar)" : ""))) + ".", 0, 12));
                p.Add(Yazi("Sunucudaki verilere ve yedeklere dokunulmadı.", 0, 12)); if (ek.Length > 0) p.Add(Yazi(ek, 0, 0));
            }
            Goster(hata == null ? "Kaldırma tamamlandı" : "Kaldırılamadı", hata == null ? _program + " bu bilgisayardan kaldırıldı." : "Nedeni aşağıda.", p);
            _sil.Visible = false; _vazgec.Text = "&Kapat"; _vazgec.Enabled = true; if (IsHandleCreated) _vazgec.Focus();
        }

        /// <summary>Kaldırma sürerken pencere kapanmaz.</summary>
        protected override void OnFormClosing(FormClosingEventArgs e) { if (_suruyor && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; base.OnFormClosing(e); }
    }
}
