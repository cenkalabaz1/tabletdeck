// TabletDeck-Kur
//   TabletDeck-Kur-1.0.2.exe                                     pencere: Kur
//   ... --sessiz [--masaustu-yok]                                sormadan kurar
//   ... --guncelle [--sonuc <dosya>] [--background]              programın kendi güncellemesi; olmazsa nedeni dosyaya yazar
//   kaldir.exe --kaldir [--sessiz]                               kaldırır; ayarlar durur
// Çıkış: 0 kuruldu, 1 kurulamadı
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace TabletDeckKur
{
    static class Program
    {
        static Version Surum { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }
        static Stream Zip() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("uygulama.zip"); }

        [STAThread]
        static int Main(string[] a)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            bool sessiz = a.Contains("--sessiz"), guncelle = a.Contains("--guncelle"); var i = Array.IndexOf(a, "--sonuc"); var sonuc = i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
            using (var tek = new Mutex(true, @"Local\TabletDeck-Kur", out var ilk))
            {
                try
                {
                    if (!ilk && !a.Contains("--gecici")) throw new KurHatasi("TabletDeck kurulumu zaten açık.");
                    var y = Yerler.Bul(); if (a.Contains("--kaldir")) return Kaldir(y, a, sessiz);
                    using (var z = Zip()) if (z == null) throw new KurHatasi("Bu dosya yalnız kaldırmak içindir.");
                    if (!sessiz && !guncelle) return Sor(y);
                    var k = new Kurucu(y, Surum, Zip, s => { }); Exception hata = null;
                    if (sessiz) k.Kur(!a.Contains("--masaustu-yok"), guncelle, a.Contains("--background"));
                    else using (var p = new BeklePenceresi(durum => { try { new Kurucu(y, Surum, Zip, durum).Kur(false, true, a.Contains("--background")); } catch (Exception e) { hata = e; } })) Application.Run(p);
                    if (hata != null) throw hata is KurHatasi ? hata : new KurHatasi(hata.Message);
                    return 0;
                }
                catch (KurHatasi e)
                {
                    if (sonuc != null) try { File.WriteAllText(sonuc, e.Message); } catch (IOException) { }
                    if (!sessiz) MessageBox.Show(e.Message, "TabletDeck", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }
            }
        }

        static int Sor(Yerler y)
        {
            var kurulu = new Kurucu(y, Surum, Zip, s => { }).KuruluSurum?.ToString();
            using (var p = new Sihirbaz(Surum.ToString(), kurulu, y.Program, 400, kurulu == null || File.Exists(Path.Combine(y.Masaustu, Yerler.KisayolAdi)), false,
                k => y.Program = KlasorKurali.Uygula(k, "TabletDeck", Yerler.ExeAdi), (masaustu, durum) => new Kurucu(y, Surum, Zip, durum).Kur(masaustu, kurulu != null, false)))
            { Application.Run(p); return p.Kuruldu ? 0 : 1; }
        }

        static int Kaldir(Yerler y, string[] a, bool sessiz)
        {
            var ben = Assembly.GetExecutingAssembly().Location;
            if (!a.Contains("--gecici"))
            {
                if (!sessiz && MessageBox.Show("TabletDeck kaldırılsın mı?\r\n\r\nAyarların ve iPad eşleştirmen silinmez; yeniden kurunca kaldığı yerden açılır.", "TabletDeck", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 1;
                // Kendi klasörünü silebilmek için geçici kopyadan sürer
                var g = Path.Combine(Path.GetTempPath(), "TabletDeck-Kaldir-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(g); var kopya = Path.Combine(g, "kaldir.exe"); File.Copy(ben, kopya);
                using (var p = Process.Start(new ProcessStartInfo(kopya, "--kaldir --gecici" + (sessiz ? " --sessiz" : "")) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() })) { }
                return 0;
            }
            try { new Kurucu(y, Surum, Zip, s => { }).Kaldir(); } finally { KendiniSil(Path.GetDirectoryName(ben)); }
            if (!sessiz)
            {
                var ag = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Alachem", "AgIzleyici")) ? "\r\n\r\nAğ izleyici yardımcısı yönetici izniyle kurulduğu için duruyor: Görev Zamanlayıcı'dan \"ALACHEM ağ izleyici\" görevini silebilirsin." : "";
                MessageBox.Show("TabletDeck kaldırıldı. Ayarların duruyor." + ag, "TabletDeck");
            }
            return 0;
        }

        /// <summary>Geçici kopya kapanınca cmd siler. Yol komuta değil ortama yazılır.</summary>
        static void KendiniSil(string klasor)
        {
            if (!Path.GetFileName(klasor).StartsWith("TabletDeck-Kaldir-", StringComparison.Ordinal)) return;
            var p = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /v:on /c \"for /l %i in (1,1,60) do @if exist \"!TD_KLASOR!\" (rd /s /q \"!TD_KLASOR!\" 2>nul & if exist \"!TD_KLASOR!\" ping -n 2 127.0.0.1 >nul)\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
            p.EnvironmentVariables["TD_KLASOR"] = klasor; using (Process.Start(p)) { }
        }
    }

    /// <summary>Güncellemede görünen küçük pencere; iş bitince kapanır.</summary>
    sealed class BeklePenceresi : Form
    {
        public BeklePenceresi(Action<Action<string>> is_)
        {
            Text = "TabletDeck güncelleniyor"; ClientSize = new Size(380, 90); FormBorderStyle = FormBorderStyle.FixedDialog; ControlBox = false; StartPosition = FormStartPosition.CenterScreen; Font = new Font("Segoe UI", 9.5f); Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var l = new Label { Left = 20, Top = 16, Width = 340, Height = 24, Text = "Hazırlanıyor…" }; var c = new ProgressBar { Left = 20, Top = 48, Width = 340, Height = 16, Style = ProgressBarStyle.Marquee }; Controls.Add(l); Controls.Add(c);
            var bitti = false; FormClosing += (o, e) => e.Cancel = !bitti;   // Alt+F4 kurulumu yarıda bırakmasın
            Shown += (o, e) => new Thread(() => { is_(s => BeginInvoke((Action)(() => l.Text = s))); BeginInvoke((Action)(() => { bitti = true; Close(); })); }) { IsBackground = true }.Start();
        }
    }
}
