using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using Microsoft.Win32;

namespace TabletDeckKur
{
    /// <summary>Kurma, üstüne kurma ve kaldırma. Ekran sormaz; olmazsa KurHatasi.
    /// Yeni dosyalar yanına açılıp denenir, program kapatılır, klasörler yer değiştirir; yeni sürüm açılmazsa eskisi geri konur. Program zorla kapatılmaz.
    /// Veriye dokunmaz: ayarlar ve eşleştirme anahtarı (Alachem\Deck) yerinde kalır, iPad eşleştirmesi sürer.</summary>
    public sealed class Kurucu
    {
        readonly Yerler y; readonly Version bu; readonly Func<Stream> zip; readonly Action<string> yaz;
        /// <summary>Programı çalıştırır, çıkış kodunu ve ilk satırını verir; programı başlatır; açıldığını denetler. Testler sahtesini verir.</summary>
        public Func<string, string, KeyValuePair<int, string>> Calistir = CalistirGercek; public Func<string, bool, Process> Baslat = BaslatGercek; public Func<Process, bool> Acildi = AcildiGercek;
        public Kurucu(Yerler yer, Version surum, Func<Stream> uygulama, Action<string> durum) { y = yer; bu = surum; zip = uygulama; yaz = durum; }

        public Version KuruluSurum
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(y.Kayit)) return File.Exists(y.Exe) && k != null && Version.TryParse(k.GetValue("DisplayVersion") as string, out var v) ? v : null; }
        }

        /// <summary>Kurar ve programı açar; olmazsa KurHatasi. Başka program (PostgreSQL gibi) gerekmez.</summary>
        public void Kur(bool masaustu, bool guncelleme, bool arkaPlan)
        {
            // Önceki deneme yarıda kesildiyse: program yoksa eskisi geri konur
            if (!Directory.Exists(y.Program) && Directory.Exists(y.Eski)) Directory.Move(y.Eski, y.Program);
            var kurulu = KuruluSurum; if (kurulu != null && kurulu > bu) throw new KurHatasi("Kurulu TabletDeck daha yeni (" + kurulu + "). Hiçbir şey değişmedi.");
            var ust = Path.GetDirectoryName(y.Program); Directory.CreateDirectory(ust);
            if (new DriveInfo(Path.GetPathRoot(ust)).AvailableFreeSpace < 1200L << 20) throw new KurHatasi("En az 1,2 GB boş yer gerekir. Hiçbir şey değişmedi.");
            var degisti = false; var vardi = false; var acikti = false;
            try
            {
                yaz("Dosyalar hazırlanıyor…"); Sil(y.Yeni); Ac(y.Yeni); var yeniExe = Path.Combine(y.Yeni, Yerler.ExeAdi);
                var d = Calistir(yeniExe, "--check"); if (d.Key != 0 || !d.Value.StartsWith("ok TabletDeck " + bu, StringComparison.Ordinal)) throw new KurHatasi("Yeni sürüm bu bilgisayarda çalışmadı. Hiçbir şey değişmedi.");
                yaz("Açık TabletDeck kapatılıyor…"); var k = Calistir(yeniExe, "--kapat").Key;
                if (k != 0 && k != 10) throw new KurHatasi("TabletDeck açık ve kendisi kapanmadı. Saatin yanındaki simgesine sağ tıklayıp tamamen kapat, sonra yeniden dene. Hiçbir şey değişmedi.");
                acikti = k == 10;
                yaz("Yerine konuyor…"); 
                if (File.Exists(y.Yarim) && Directory.Exists(y.Eski)) { vardi = degisti = true; Sil(y.Program); }   // kesilen denemeden kalan Program denenmedi; Eski'deki sağlam sürüm silinmez
                else { Sil(y.Eski); File.WriteAllText(y.Yarim, ""); vardi = Directory.Exists(y.Program); if (vardi) Birkac(() => Directory.Move(y.Program, y.Eski)); }
                degisti = true; Birkac(() => Directory.Move(y.Yeni, y.Program));
                yaz("TabletDeck açılıyor…"); using (var p = Baslat(y.Exe, arkaPlan))
                    if (!Acildi(p)) { try { if (!p.HasExited) { p.Kill(); p.WaitForExit(10000); } } catch (InvalidOperationException) { } throw new KurHatasi("Yeni sürüm açılmadı."); }   // yalnız burada başlatılan süreç
                Unut();
            }
            catch (Exception e) when (e is KurHatasi || e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is System.ComponentModel.Win32Exception)
            {
                var ek = ""; try
                {
                    if (degisti) { if (vardi) { Sil(y.Program); Birkac(() => Directory.Move(y.Eski, y.Program)); ek = " Eski sürüm geri kondu."; } else { Sil(y.Program); ek = " Kurulum geri alındı."; } Unut(); }
                    Sil(y.Yeni); if (acikti && File.Exists(y.Exe)) using (Baslat(y.Exe, arkaPlan)) { }
                }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException || x is System.ComponentModel.Win32Exception) { ek = " Eski sürüm şu klasörde duruyor: " + y.Eski; }
                throw new KurHatasi((e is KurHatasi ? e.Message : "Kurulamadı: " + e.Message) + ek);
            }
            Kaydet(masaustu, guncelleme); try { Sil(y.Eski); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        void Ac(string klasor)
        {
            using (var s = zip()) using (var z = new ZipArchive(s, ZipArchiveMode.Read))
                foreach (var e in z.Entries)
                {
                    var h = Path.GetFullPath(Path.Combine(klasor, e.FullName)); if (!h.StartsWith(klasor + "\\", StringComparison.OrdinalIgnoreCase)) throw new KurHatasi("Paket bozuk. Hiçbir şey değişmedi.");
                    if (e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(h)); using (var k = e.Open()) using (var f = File.Create(h)) k.CopyTo(f);
                }
        }

        void Kaydet(bool masaustu, bool guncelleme)
        {
            KisayolKoy(y.Baslat); if (masaustu) KisayolKoy(y.Masaustu);
            var kaldir = "\"" + Path.Combine(y.Program, Yerler.KaldirAdi) + "\" --kaldir";
            using (var k = Registry.CurrentUser.CreateSubKey(y.Kayit))
            {
                foreach (var a in new[] { new[] { "DisplayName", "TabletDeck" }, new[] { "DisplayVersion", bu.ToString(3) }, new[] { "Publisher", "Alachem" }, new[] { "DisplayIcon", y.Exe }, new[] { "InstallLocation", y.Program }, new[] { "UninstallString", kaldir }, new[] { "QuietUninstallString", kaldir + " --sessiz" } }) k.SetValue(a[0], a[1]);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord); k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            // Windows'la açılma kullanıcının seçimidir: açıksa yeni yere çevrilir, kapalıysa açılmaz
            using (var a = Registry.CurrentUser.OpenSubKey(y.Acilis, true)) if (a != null && a.GetValue("TabletDeck") != null) a.SetValue("TabletDeck", "\"" + y.Exe + "\" --background");
        }

        // Windows'un klasör koruması Masaüstü'ne yazdırmayabilir; kısayol konamadı diye kurulmuş program "kurulamadı" sayılmaz
        void KisayolKoy(string klasor)
        {
            try { Directory.CreateDirectory(klasor); Kisayol.Yaz(Path.Combine(klasor, Yerler.KisayolAdi), y.Exe); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is System.Runtime.InteropServices.COMException) { }
        }
        void Unut() { try { File.Delete(y.Yarim); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } }

        /// <summary>Programı, kısayolları ve kaydı siler. Ayarlar durur.</summary>
        public void Kaldir()
        {
            if (File.Exists(y.Exe))
            {
                yaz("TabletDeck kapatılıyor…"); int k; try { k = Calistir(y.Exe, "--kapat").Key; } catch (System.ComponentModel.Win32Exception) { k = 1; }
                // 4 kapanmadı, -1 yanıt vermedi. Başka kod: program bozuk, çalışmıyor; bozuk kurulum da kaldırılabilmeli
                if (k == 4 || k == -1) throw new KurHatasi("TabletDeck açık ve kapanmadı. Tamamen kapatıp yeniden dene. Hiçbir şey silinmedi.");
            }
            yaz("Siliniyor…");
            // Önce bütünüyle kenara alınır: bir dosyası kullanımdaysa hiçbir şey silinmez, yarım program kalmaz
            try { Sil(y.Yeni); if (Directory.Exists(y.Program)) Birkac(() => Directory.Move(y.Program, y.Yeni)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new KurHatasi("TabletDeck'in dosyaları kullanımda. TabletDeck'i ve klasörünü açık tutan pencereleri kapatıp yeniden dene. Program silinmedi. " + e.Message); }
            foreach (var l in new[] { Path.Combine(y.Masaustu, Yerler.KisayolAdi), Path.Combine(y.Baslat, Yerler.KisayolAdi) }) if (File.Exists(l) && string.Equals(Kisayol.Hedef(l), y.Exe, StringComparison.OrdinalIgnoreCase)) try { File.Delete(l); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            using (var a = Registry.CurrentUser.OpenSubKey(y.Acilis, true)) if (a != null && (a.GetValue("TabletDeck") as string ?? "").IndexOf(y.Exe, StringComparison.OrdinalIgnoreCase) >= 0) a.DeleteValue("TabletDeck", false);
            Registry.CurrentUser.DeleteSubKeyTree(y.Kayit, false); Unut();
            try { foreach (var d in new[] { y.Yeni, y.Eski }) Sil(d); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new KurHatasi("TabletDeck kaldırıldı ama bazı dosyaları silinemedi: " + e.Message); }
        }

        // Kapanan programın yardımcıları dosyaları birkaç saniye daha tutabilir
        static void Birkac(Action a) { for (var i = 0; ; i++) try { a(); return; } catch (Exception e) when (i < 60 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(250); } }
        static void Sil(string k) { Birkac(() => { if (Directory.Exists(k)) Directory.Delete(k, true); }); }

        static KeyValuePair<int, string> CalistirGercek(string exe, string arg)
        {
            var b = new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8, WorkingDirectory = Path.GetTempPath() };
            using (var p = Process.Start(b))
            {
                var s = p.StandardOutput.ReadToEndAsync(); if (!p.WaitForExit(60000)) { p.Kill(); return new KeyValuePair<int, string>(-1, ""); }
                return new KeyValuePair<int, string>(p.ExitCode, s.Result.TrimStart('\uFEFF').Split('\n')[0].Trim());
            }
        }
        static Process BaslatGercek(string exe, bool arkaPlan) { return Process.Start(new ProcessStartInfo(exe, arkaPlan ? "--background" : "") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }); }
        static bool AcildiGercek(Process p)
        {
            var kapi = int.TryParse(Environment.GetEnvironmentVariable("TABLETDECK_PORT"), out var n) ? n : 8765;
            for (var i = 0; i < 120 && !p.HasExited; i++)
            {
                try { using (var c = new TcpClient()) { c.Connect("127.0.0.1", kapi); return !p.HasExited; } } catch (SocketException) { Thread.Sleep(500); }
            }
            return false;
        }
    }
}
