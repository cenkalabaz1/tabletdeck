using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TabletDeckKur
{
    /// <summary>Setup'ın adım adım penceresi: hoş geldin, koşullar, klasör ve kısayol, kuruluyor, bitti. Dört programın kurulumu aynı görünür (kullanıcı kararı);
    /// BrickLab ve MissingBrick'inki kendi Sihirbaz.cs'indedir, görünüş değişirse dördü birlikte değişir.</summary>
    sealed class Sihirbaz : Form
    {
        public const string Ad = "TabletDeck";
        enum Sayfa { Hos, Izin, Yer, Kuruluyor, Son }

        static readonly Color Koyu = Color.FromArgb(16, 20, 29);
        readonly string _surum; readonly string? _kurulu; readonly Func<string, string> _klasorSec; readonly Action<bool, Action<string>> _kur;
        readonly Panel _govde = new Panel { Dock = DockStyle.Fill }, _baslik = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = SystemColors.Window };
        readonly Label _ad = new Label { AutoSize = true, Location = new Point(20, 10), Font = new Font("Segoe UI Semibold", 11) }, _alt = new Label { AutoSize = true, Location = new Point(20, 34) };
        readonly Button _geri = Dugme("< &Geri"), _ileri = Dugme("&İleri >"), _iptal = Dugme("İptal"), _gozat = Dugme("Gö&zat…");
        readonly RadioButton _izin = new RadioButton { Text = "Koşulları okudum, &kabul ediyorum", AutoSize = true, Margin = new Padding(0, 10, 0, 2) }, _red = new RadioButton { Text = "Kabul &etmiyorum", AutoSize = true, Checked = true, Margin = new Padding(0, 2, 0, 0) };
        readonly CheckBox _masaustu = new CheckBox { Text = "&Masaüstüne kısayol koy", AutoSize = true }, _ac = new CheckBox { Text = Ad + " şimdi &açılsın", AutoSize = true, Checked = true };
        readonly Label _sonuc = Yazi(""), _durum = Yazi("Dosyalar kopyalanıyor. Birkaç saniye sürer.");
        readonly TextBox _yol = new TextBox { ReadOnly = true, Width = 398, Margin = new Padding(0, 3, 6, 0), AccessibleName = "Kurulacak klasör" };
        readonly Control[] _sayfalar; readonly bool _acSorulur; Sayfa _simdi; bool _bitti;

        /// <summary>Kurulum tamamlandı; "şimdi açılsın" işaretli.</summary>
        public bool Kuruldu { get { return _bitti; } }
        public bool AcIstendi { get; private set; }

        static Button Dugme(string yazi) { return new Button { Text = yazi, AutoSize = true, MinimumSize = new Size(92, 30), Margin = new Padding(4, 0, 4, 0), UseVisualStyleBackColor = true }; }
        static Label Yazi(string s) { return new Label { Text = s, AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(0, 0, 0, 12) }; }

        /// <param name="klasorSec">Seçilen klasörü denetler, kurulacak tam yolu verir; olmazsa KurHatasi.</param>
        /// <param name="kur">Kurar: masaüstü kısayolu, durum yazısı; olmazsa KurHatasi.</param>
        /// <param name="acSorulur">Son sayfada açma kutusu çıkar; kurarken program zaten açılıyorsa çıkmaz.</param>
        public Sihirbaz(string surum, string? kurulu, string klasor, long gerekenMb, bool masaustu, bool acSorulur, Func<string, string> klasorSec, Action<bool, Action<string>> kur)
        {
            _surum = surum; _kurulu = kurulu; _klasorSec = klasorSec; _kur = kur; _acSorulur = acSorulur; var yeni = kurulu == null; _masaustu.Checked = masaustu; _yol.Text = klasor;
            Text = Ad + " Kurulumu"; Icon = Simge(32); Font = new Font("Segoe UI", 9.5f); AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(560, 400); BackColor = SystemColors.Window;

            var yer = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 14) }; yer.Controls.Add(_yol); yer.Controls.Add(_gozat); _gozat.Enabled = yeni;   // kurulu program yerinde güncellenir
            _sayfalar = new Control[]
            {
                Hos(yeni),
                Dizi(Yazi(Ad + " kurulumu için aşağıdaki koşulları kabul etmen gerekir."), Kosullar(), _izin, _red),
                Dizi(Yazi(Ad + " şu klasöre kurulacak:"), yer, Yazi("Gereken yer: yaklaşık " + gerekenMb + " MB"), _masaustu, Yazi("\nBaşlamak için " + (yeni ? "Kur" : "Güncelle") + " düğmesine bas.")),
                Dizi(_durum, new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 25, Size = new Size(500, 20) }),
                Dizi(_sonuc, _ac),
            };
            _baslik.Controls.AddRange(new Control[] { _ad, _alt, new PictureBox { Image = Resim(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(40, 40), Location = new Point(506, 12) } });
            var dugmeler = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8, 12, 8, 8), BackColor = SystemColors.Control };
            _iptal.Margin = new Padding(16, 0, 4, 0); dugmeler.Controls.AddRange(new Control[] { _iptal, _ileri, _geri }); _geri.TabIndex = 1; _ileri.TabIndex = 0; _iptal.TabIndex = 2;
            Controls.Add(_govde); Controls.Add(_baslik); Controls.Add(new Label { Dock = DockStyle.Bottom, Height = 1, BackColor = SystemColors.ControlDark }); Controls.Add(dugmeler);

            AcceptButton = _ileri; CancelButton = _iptal; _izin.CheckedChanged += (o, e) => Yenile(); _gozat.Click += (o, e) => Gozat();
            _geri.Click += (o, e) => Git(_simdi == Sayfa.Son ? Sayfa.Yer : _simdi - 1); _iptal.Click += (o, e) => Close(); _ileri.Click += async (o, e) => await Ileri();
            Shown += (o, e) => Activate(); Git(Sayfa.Hos);
        }

        static Icon Simge(int boy) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("simge.ico")) return new Icon(s, boy, boy); }
        static Bitmap Resim() { using (var i = Simge(256)) return i.ToBitmap(); }
        static FlowLayoutPanel Dizi(params Control[] ic) { var p = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(28, 16, 20, 8) }; p.Controls.AddRange(ic); return p; }

        Panel Hos(bool yeni)
        {
            var p = new Panel { Dock = DockStyle.Fill }; var sol = new Panel { Dock = DockStyle.Left, Width = 168, BackColor = Koyu };
            sol.Controls.Add(new PictureBox { Image = Resim(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(88, 88), Location = new Point(40, 48) });
            sol.Controls.Add(new Label { Text = Ad, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 16), TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, 146, 168, 34) });
            sol.Controls.Add(new Label { Text = "ALACHEM", ForeColor = Color.FromArgb(170, 176, 188), TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, 180, 168, 22) });
            var y = Dizi(new Label { Text = yeni ? Ad + " kurulumuna\nhoş geldin" : Ad + " güncellenecek", AutoSize = true, Font = new Font("Segoe UI Semibold", 15), Margin = new Padding(0, 0, 0, 16) },
                Yazi(yeni ? Ad + " " + _surum + " bu bilgisayara kurulacak." : "Kurulu sürüm: " + _kurulu + "\nYeni sürüm: " + _surum + "\n\nAyarların durur."),
                Yazi("Devam etmek için İleri, çıkmak için İptal düğmesine bas."));
            foreach (Control c in y.Controls) c.MaximumSize = new Size(330, 0);
            p.Controls.Add(y); p.Controls.Add(sol); return p;
        }

        // Yalnız programın gerçekten yaptığı yazılır; davranış değişirse burası da değişir
        static readonly string[][] Maddeler =
        {
            new[] { "Ne kurulur", "TabletDeck yalnız senin Windows hesabına kurulur. Kurarken yönetici izni istenmez. Başlat menüsüne, istersen masaüstüne kısayol konur. Açık TabletDeck kapatılır, kurulum bitince yeniden açılır." },
            new[] { "Verilerin", "Ayarların ve iPad eşleştirmen bu bilgisayarda durur. Sunucu gerekmez; istersen ayarlarını kendi sunucuna yedeklersin." },
            new[] { "Güncellemeler", "Yeni sürüm ancak sen Güncelle düğmesine basınca kurulur. İmzası doğrulanmayan sürüm kurulmaz. Yeni sürüm açılmazsa eskisi geri konur." },
            new[] { "Kaldırma", "TabletDeck, Windows Ayarlar'daki Uygulamalar bölümünden kaldırılır. Ayarların ve iPad eşleştirmen silinmez." },
            new[] { "Yasal metinler", "Kullanım koşulları ve kişisel veri metinleri uygulamanın içindedir." },
        };
        static Panel Kosullar()
        {
            var p = new Panel { Size = new Size(504, 172), BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(10, 8, 2, 8), BackColor = SystemColors.Window, Margin = new Padding(0) };
            var m = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Window, ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false, AccessibleName = "Kurulum koşulları" };
            var koyu = new Font("Segoe UI Semibold", 9.5f); var duz = new Font("Segoe UI", 9.5f);
            for (var i = 0; i < Maddeler.Length; i++) { m.SelectionFont = koyu; m.AppendText((i + 1) + ". " + Maddeler[i][0] + "\n"); m.SelectionFont = duz; m.AppendText(Maddeler[i][1] + (i < Maddeler.Length - 1 ? "\n\n" : "")); }
            m.Select(0, 0); p.Controls.Add(m); return p;
        }

        void Git(Sayfa s)
        {
            _simdi = s; _govde.Controls.Clear(); _govde.Controls.Add(_sayfalar[(int)s]); _baslik.Visible = s != Sayfa.Hos;
            var y = s == Sayfa.Izin ? new[] { "Kurulum koşulları", "Devam etmeden önce koşulları oku." } : s == Sayfa.Yer ? new[] { "Klasör ve kısayol", Ad + " nereye kurulacak?" }
                : s == Sayfa.Kuruluyor ? new[] { "Kuruluyor", "Bitene kadar bekle." } : _bitti ? new[] { "Kurulum tamamlandı", Ad + " kullanıma hazır." } : new[] { "Kurulamadı", "Nedeni aşağıda." };
            _ad.Text = y[0]; _alt.Text = y[1]; Yenile();
        }

        void Yenile()
        {
            _geri.Visible = _simdi == Sayfa.Izin || _simdi == Sayfa.Yer || _simdi == Sayfa.Son && !_bitti; _iptal.Visible = !_bitti; _iptal.Enabled = _simdi != Sayfa.Kuruluyor;
            _ileri.Text = _simdi == Sayfa.Yer ? (_kurulu == null ? "&Kur" : "&Güncelle") : _simdi == Sayfa.Son ? (_bitti ? "&Son" : "&Yeniden dene") : "&İleri >";
            _ileri.Enabled = _simdi != Sayfa.Kuruluyor && (_simdi != Sayfa.Izin || _izin.Checked); _ac.Visible = _bitti && _acSorulur;
        }

        void Gozat()
        {
            try { if (KlasorPenceresi.Sec(Handle, Ad + " nereye kurulsun?", _yol.Text) is string k) _yol.Text = _klasorSec(k); }
            catch (KurHatasi e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        async Task Ileri()
        {
            if (_simdi == Sayfa.Hos) Git(Sayfa.Izin);
            else if (_simdi == Sayfa.Izin) Git(Sayfa.Yer);
            else if (_bitti) { AcIstendi = _acSorulur && _ac.Checked; Close(); return; }
            else await Kur();
            if (!IsDisposed && _ileri.Enabled) _ileri.Focus();
        }

        async Task Kur()
        {
            Git(Sayfa.Kuruluyor); var masaustu = _masaustu.Checked; string? hata = null;
            try { await Task.WhenAll(Task.Run(() => _kur(masaustu, s => BeginInvoke((Action)(() => _durum.Text = s)))), Task.Delay(800)); _bitti = true; }
            catch (Exception e) { hata = e is KurHatasi ? e.Message : "Beklenmeyen hata: " + e.Message; }
            _sonuc.Text = hata ?? Ad + " " + _surum + " bu bilgisayara kuruldu." + (_acSorulur ? "" : "\n\nTabletDeck açıldı. iPad'i ilk kez bağlayacaksan paneldeki \"iPad eşleştir\" düğmesini kullan."); Git(Sayfa.Son);
        }

        /// <summary>Kurulum sürerken pencere kapanmaz.</summary>
        protected override void OnFormClosing(FormClosingEventArgs e) { if (_simdi == Sayfa.Kuruluyor && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; base.OnFormClosing(e); }
    }

    /// <summary>Windows'un bugünkü klasör seçme penceresi (IFileOpenDialog); .NET Framework'ün kendisi eski ağaç görünümünü açar.</summary>
    static class KlasorPenceresi
    {
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class Pencere { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        interface IOge { void BindToHandler(IntPtr b, ref Guid h, ref Guid r, out IntPtr v); void GetParent(out IOge u); void GetDisplayName(uint tur, [MarshalAs(UnmanagedType.LPWStr)] out string ad); }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
        interface IPencere
        {
            [PreserveSig] int Show(IntPtr sahip); void SetFileTypes(uint n, IntPtr t); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr o, out uint c); void Unadvise(uint c);
            void SetOptions(uint s); void GetOptions(out uint s); void SetDefaultFolder(IOge k); void SetFolder(IOge k); void GetFolder(out IOge k); void GetCurrentSelection(out IOge o);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string s); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string s); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string s);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string s); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string s); void GetResult(out IOge o);
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string yol, IntPtr b, ref Guid r, out IOge o);

        /// <summary>Seçilen klasör; vazgeçilirse null.</summary>
        public static string? Sec(IntPtr sahip, string baslik, string simdiki)
        {
            var d = (IPencere)new Pencere();
            try
            {
                d.GetOptions(out var s); d.SetOptions(s | 0x20 | 0x40); d.SetTitle(baslik);   // klasör seç, yalnız dosya sistemi
                var k = simdiki; while (k != null && !Directory.Exists(k)) k = Path.GetDirectoryName(k);
                var g = typeof(IOge).GUID; if (k != null && SHCreateItemFromParsingName(k, IntPtr.Zero, ref g, out var o) == 0) d.SetFolder(o);
                if (d.Show(sahip) != 0) return null;
                d.GetResult(out var r); r.GetDisplayName(0x80058000, out var yol); return yol;
            }
            finally { Marshal.FinalReleaseComObject(d); }
        }
    }

    /// <summary>Kullanıcının seçtiği klasörün kuralları.</summary>
    static class KlasorKurali
    {
        /// <summary>Program hep kendi adını taşıyan klasöre kurulur: kurma ve kaldırma o klasörü bütünüyle değiştirir, başkasının dosyası olan klasöre dokunulmaz.</summary>
        public static string Uygula(string secilen, string ad, string exeAdi)
        {
            var k = Path.GetFullPath(secilen); if (k.Length < 3 || k[1] != ':') throw new KurHatasi("Bu bilgisayardaki bir klasörü seç.");
            k = string.Equals(Path.GetFileName(k.TrimEnd('\\')), ad, StringComparison.OrdinalIgnoreCase) ? k.TrimEnd('\\') : Path.Combine(k, ad);
            if (Directory.Exists(k) && !File.Exists(Path.Combine(k, exeAdi)) && Directory.EnumerateFileSystemEntries(k).Any()) throw new KurHatasi("Bu klasörde başka dosyalar var:\n" + k + "\n\nBaşka bir klasör seç.");
            var u = k; while (u != null && !Directory.Exists(u)) u = Path.GetDirectoryName(u);
            try { if (u == null) throw new IOException(); var d = Path.Combine(u, "deneme-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); Directory.Delete(d); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new KurHatasi("Bu klasöre yazılamıyor:\n" + k + "\n\nProgram Files gibi klasörler yönetici izni ister. Başka bir klasör seç."); }
            return k;
        }
    }
}
