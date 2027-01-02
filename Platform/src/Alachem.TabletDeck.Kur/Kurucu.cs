using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using KurOrtak;
using Microsoft.Win32;

namespace TabletDeckKur
{
    /// <summary>Kurma, üstüne kurma ve kaldırma. Ekran sormaz; olmazsa KurHatasi.
    /// Yeni dosyalar yanına açılıp denenir, program kapatılır, klasörler yer değiştirir; yeni sürüm açılmazsa eskisi geri konur. Program zorla kapatılmaz.
    /// Kurma veriye dokunmaz: ayarlar ve eşleştirme anahtarı (Alachem\Deck) yerinde kalır, iPad eşleştirmesi sürer.</summary>
    public sealed class Kurucu
    {
        readonly Yerler y; readonly Version bu; readonly Func<Stream> zip; readonly Action<string> yaz;
        /// <summary>Programı çalıştırır, çıkış kodunu ve ilk satırını verir; programı başlatır; açıldığını denetler. Testler sahtesini verir.</summary>
        public Func<string, string, KeyValuePair<int, string>> Calistir = CalistirGercek; public Func<string, bool, Process> Baslat = BaslatGercek; public Func<Process, bool> Acildi = AcildiGercek;
        /// <summary>Program klasörünü değiştiren iş; testte sahtesi verilir.</summary>
        public Func<string, Action<string>, IProgramIsi> IsAc = Yerler.Uygulama.Ac; public Func<IProgramIsi> YoneticiAc = Yerler.Uygulama.YoneticiAc;
        public Kurucu(Yerler yer, Version surum, Func<Stream> uygulama, Action<string> durum) { y = yer; bu = surum; zip = uygulama; yaz = durum; }

        public Version KuruluSurum
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(y.Kayit)) return (File.Exists(y.KuruluExe) || File.Exists(Path.Combine(y.Program + ".eski", Yerler.ExeAdi))) && k != null && Version.TryParse(k.GetValue("DisplayVersion") as string, out var v) ? v : null; }
        }

        /// <summary>Kurar ve programı açar; olmazsa KurHatasi. Yönetici izni (gerekiyorsa) program kapatılmadan istenir. Başka program (PostgreSQL gibi) gerekmez.</summary>
        public void Kur(bool masaustu, bool guncelleme, bool arkaPlan)
        {
            var kurulu = KuruluSurum; if (kurulu != null && kurulu > bu) throw new KurHatasi("Kurulu TabletDeck daha yeni (" + kurulu + "). Hiçbir şey değişmedi.");
            bool vardi = File.Exists(y.KuruluExe), degisti = false, acikti = false; IProgramIsi? p = null;
            try
            {
                if (new DriveInfo(Path.GetPathRoot(y.Program)).AvailableFreeSpace < 1200L << 20) throw new KurHatasi("En az 1,2 GB boş yer gerekir. Hiçbir şey değişmedi.");
                yaz("Dosyalar hazırlanıyor…"); p = IsAc(y.Program, k => Ac(zip(), k)); p.Hazirla(); var yeniExe = Path.Combine(y.Yeni, Yerler.ExeAdi);
                var d = Calistir(yeniExe, "--check"); if (d.Key != 0 || !d.Value.StartsWith("ok TabletDeck " + bu, StringComparison.Ordinal)) throw new KurHatasi("Yeni sürüm bu bilgisayarda çalışmadı. Hiçbir şey değişmedi.");
                yaz("Açık TabletDeck kapatılıyor…"); var kod = Calistir(yeniExe, "--kapat").Key;
                if (kod != 0 && kod != 10) throw new KurHatasi("TabletDeck açık ve kendisi kapanmadı. Saatin yanındaki simgesine sağ tıklayıp tamamen kapat, sonra yeniden dene. Hiçbir şey değişmedi.");
                acikti = kod == 10;
                yaz("Yerine konuyor…"); p.Degistir(); degisti = true;
                yaz("TabletDeck açılıyor…"); using (var s = Baslat(y.Exe, arkaPlan))
                    if (!Acildi(s)) { try { if (!s.HasExited) { s.Kill(); s.WaitForExit(10000); } } catch (InvalidOperationException) { } throw new KurHatasi("Yeni sürüm açılmadı."); }   // yalnız burada başlatılan süreç
                p.Onayla();
            }
            catch (Exception e) when (e is KurHatasi || e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is System.ComponentModel.Win32Exception)
            {
                var ek = ""; try
                {
                    if (p != null) p.GeriAl(); if (degisti) ek = vardi ? " Eski sürüm geri kondu." : " Kurulum geri alındı.";
                    if (acikti && File.Exists(y.KuruluExe)) using (Baslat(y.KuruluExe, arkaPlan)) { }
                }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException || x is System.ComponentModel.Win32Exception) { ek = " " + x.Message; }
                throw new KurHatasi((e is KurHatasi || e is AdimHatasi ? e.Message : "Kurulamadı: " + e.Message) + ek);
            }
            finally { if (p != null) p.Dispose(); }
            Kaydet(masaustu);
            // Yeni yerdeki program çalıştı: eski program klasörü kalkar. Kalkmazsa kurulum yine tamamdır
            if (y.Tasinacak != null) { try { Dosyalar.VeriSil(Path.GetDirectoryName(y.Tasinacak)!, y.Tasinacak, a => true); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } y.Tasinacak = null; }
        }

        /// <summary>Paketin içini klasöre açar.</summary>
        public static void Ac(Stream zip, string klasor)
        {
            using (zip) using (var z = new ZipArchive(zip, ZipArchiveMode.Read))
                foreach (var e in z.Entries)
                {
                    var h = Path.GetFullPath(Path.Combine(klasor, e.FullName)); if (!h.StartsWith(klasor + "\\", StringComparison.OrdinalIgnoreCase)) throw new AdimHatasi("Paket bozuk. Hiçbir şey değişmedi.");
                    if (e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(h)); using (var k = e.Open()) using (var f = File.Create(h)) k.CopyTo(f);
                }
        }

        void KisayollariCevir(string eski, string yeni)
        {
            foreach (var l in new[] { y.Masaustu, y.Baslat }.Concat(y.Sabitler).Select(k => Path.Combine(k, Yerler.KisayolAdi)).Where(l => File.Exists(l) && string.Equals(Kisayol.Hedef(l), eski, StringComparison.OrdinalIgnoreCase)))
                try { Kisayol.Yaz(l, yeni); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Runtime.InteropServices.COMException) { }
        }

        void Kaydet(bool masaustu)
        {
            if (y.Tasinacak != null) KisayollariCevir(Path.Combine(y.Tasinacak, Yerler.ExeAdi), y.Exe);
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

        /// <summary>Programı, kısayolları ve kaydı siler. veriDe: yalnız Alachem\Deck de silinir; yoksa ayarlar durur. Ağ izleyici de kalkar; kalkmazsa kaldırma yine tamamdır, dönen notta yazar.</summary>
        public string Kaldir(bool veriDe = false)
        {
            var not = "";
            try
            {
                var exe = y.KuruluExe; var program = Path.GetDirectoryName(exe)!;
                using (var p = Directory.Exists(program) ? IsAc(program, k => { }) : null)
                {
                    if (File.Exists(exe))
                    {
                        yaz("TabletDeck kapatılıyor…"); int k; try { k = Calistir(exe, "--kapat").Key; } catch (System.ComponentModel.Win32Exception) { k = 1; }
                        // 4 kapanmadı, -1 yanıt vermedi. Başka kod: program bozuk, çalışmıyor; bozuk kurulum da kaldırılabilmeli
                        if (k == 4 || k == -1) throw new KurHatasi("TabletDeck açık ve kapanmadı. Tamamen kapatıp yeniden dene. Hiçbir şey silinmedi.");
                    }
                    // Aynı izinle, program silindikten sonra. Program başka klasördeyse izin yalnız bunun içindir ve kaldırıcı yerindeyken alınır
                    bool izleyici = y.Izleyici != null && Directory.Exists(y.Izleyici), ayni = p != null && Yerler.Uygulama.ProgramFilesta(program);
                    yaz("Siliniyor…"); if (izleyici && !ayni) not = IzleyiciKaldir(YoneticiAc);
                    if (p != null) p.Kaldir(); if (izleyici && ayni) not = IzleyiciKaldir(() => p!);
                }
                foreach (var l in new[] { Path.Combine(y.Masaustu, Yerler.KisayolAdi), Path.Combine(y.Baslat, Yerler.KisayolAdi) }) if (File.Exists(l) && string.Equals(Kisayol.Hedef(l), exe, StringComparison.OrdinalIgnoreCase)) try { File.Delete(l); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                using (var a = Registry.CurrentUser.OpenSubKey(y.Acilis, true)) if (a != null && (a.GetValue("TabletDeck") as string ?? "").IndexOf(exe, StringComparison.OrdinalIgnoreCase) >= 0) a.DeleteValue("TabletDeck", false);
                Registry.CurrentUser.DeleteSubKeyTree(y.Kayit, false);
                if (veriDe) Dosyalar.VeriSil(y.VeriUstu, y.Veri, a => true);
                return not;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new KurHatasi(e is AdimHatasi ? e.Message : "Tam kaldırılamadı: " + e.Message); }
        }

        static string IzleyiciKaldir(Func<IProgramIsi> ac)
        {
            try { using (var p = ac()) p.KaldirEki(); return "Ağ izleyici de kaldırıldı."; }
            catch (AdimHatasi e) { return "Ağ izleyici kaldırılamadı: " + e.Message.Replace(" Hiçbir şey değişmedi.", ""); }
        }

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
