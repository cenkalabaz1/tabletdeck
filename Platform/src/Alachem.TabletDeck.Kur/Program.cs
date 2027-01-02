// TabletDeck-Kur
//   TabletDeck-Kur-1.0.2.exe                                     pencere: Kur
//   ... --sessiz [--masaustu-yok]                                sormadan kurar
//   ... --guncelle [--sonuc <dosya>] [--background]              programın kendi güncellemesi; olmazsa nedeni dosyaya yazar
//   kaldir.exe --kaldir [--sessiz [--veriyi-sil]]                kaldırır; ayarlar durur. --sessiz tek başına veri silmez
//   ... --yonetici <boru>                                        Program Files adımı; setup ve kaldırıcı kendisi açar (KurOrtak.cs)
// Çıkış: 0 kuruldu, 1 kurulamadı
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using KurOrtak;

namespace TabletDeckKur
{
    static class Program
    {
        static Version Surum { get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, v.Build); } }
        static Stream Zip() { return Assembly.GetExecutingAssembly().GetManifestResourceStream("uygulama.zip"); }

        [STAThread]
        static int Main(string[] a)
        {
            if (Yardimci.Istendi(a)) return Yardimci.Calis(a, Yerler.Uygulama, k => Kurucu.Ac(Zip() ?? throw new AdimHatasi("Bu dosya yalnız kaldırmak içindir."), k));
            Environment.CurrentDirectory = Environment.SystemDirectory; // açtığımız programlar program klasörünü çalışma klasörü olarak devralıp kilitlemesin
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            bool sessiz = a.Contains("--sessiz"), guncelle = a.Contains("--guncelle"); var i = Array.IndexOf(a, "--sonuc"); var sonuc = i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
            using (var tek = new Mutex(true, @"Local\TabletDeck-Kur", out var ilk))
            {
                try
                {
                    if (!ilk) throw new KurHatasi("TabletDeck kurulumu zaten açık.");
                    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TABLETDECK_KUR_KOK"))) Yetki.NormalKullanici();
                    var y = Yerler.Bul(); if (a.Contains("--kaldir")) return Kaldir(y, a, sessiz);
                    using (var z = Zip()) if (z == null) throw new KurHatasi("Bu dosya yalnız kaldırmak içindir.");
                    if (!sessiz && !guncelle) return Sor(y);
                    var k = new Kurucu(y, Surum, Zip, s => { }); Exception hata = null;
                    if (sessiz) k.Kur(!a.Contains("--masaustu-yok"), guncelle, a.Contains("--background"));
                    else using (var p = new BeklePenceresi(durum => { try { new Kurucu(y, Surum, Zip, durum).Kur(false, true, a.Contains("--background")); } catch (Exception e) { hata = e; } })) Application.Run(p);
                    if (hata != null) throw hata is KurHatasi ? hata : new KurHatasi(hata.Message);
                    return 0;
                }
                catch (Exception e) when (e is KurHatasi || e is AdimHatasi)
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
            using (var p = new Sihirbaz(Surum.ToString(), kurulu, y.Program, 400, kurulu == null || File.Exists(Path.Combine(y.Masaustu, Yerler.KisayolAdi)), false, y.Tasinacak,
                k => y.Program = KlasorKurali.Uygula(k, Yerler.Uygulama), (masaustu, durum) => new Kurucu(y, Surum, Zip, durum).Kur(masaustu, kurulu != null, false)))
            { Application.Run(p); return p.Kuruldu ? 0 : 1; }
        }

        static int Kaldir(Yerler y, string[] a, bool sessiz)
        {
            if (sessiz) { new Kurucu(y, Surum, Zip, s => { }).Kaldir(a.Contains("--veriyi-sil")); return 0; }
            var veri = Kutu.Veri("ayarların, iPad eşleştirmen, yerel yedeklerin ve oyun kaydı kasan", "Sunucuya yedeklediysen düzenin hesabından geri alınır; kalanı yalnız bu bilgisayardadır.", y.Veri);
            using (var p = new KaldirPenceresi("TabletDeck", Icon.ExtractAssociatedIcon(Application.ExecutablePath), new[] { veri }, () => new Kurucu(y, Surum, Zip, s => { }).Kaldir(veri.Secili))) { Application.Run(p); return p.Bitti ? 0 : 1; }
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
