// Program Files'a kurma ve kaldırma. BrickLab, MissingBrick, TabletDeck ve Alachemin'de bayt bayt aynı dosyadır: biri değişirse dördü değişir (dört uygulamanın OrtakDosyaTest'i denetler).
// Setup ve program yükseltilmez; yalnız Program Files'taki klasörü değiştiren adım, aynı exe'nin "--yonetici <boru>" ile açılan yardımcısında yapılır (UAC bir kez).
// Yardımcı yol, komut ya da paket almaz: klasör kodda yazılıdır (%ProgramFiles%\<Ad>), paket çalışan exe'nin kendi içidir.
// Sonradan inen büyük dosyalar (Parca) yalnız içerik olarak borudan gelir; adı, boyu ve SHA-256'sı kodda yazılıdır, özet korunan klasördeki kopyada denetlenir.
#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace KurOrtak
{
    /// <summary>İletisi kullanıcıya olduğu gibi gösterilir.</summary>
    public sealed class AdimHatasi : IOException { public AdimHatasi(string ileti) : base(ileti) { } }

    /// <summary>Programla gelmeyen, sonradan inen dosya. Yol: Uygulama.Kalan\Grup altındaki yeri.</summary>
    public sealed class Parca
    {
        public readonly string Grup, Yol, Sha256; public readonly long Boy;
        public Parca(string grup, string yol, long boy, string sha256) { Grup = grup; Yol = yol; Boy = boy; Sha256 = sha256; }
    }

    /// <summary>Uygulamanın değişmeyen bilgisi. Bizden: bunlardan biri klasördeyse klasör bizimdir, değilse dokunulmaz.</summary>
    public sealed class Uygulama
    {
        public readonly string Ad, ExeAdi; public readonly string[] Bizden;
        /// <summary>Program klasöründe güncellemede ve kaldırmada duran alt klasör; yoksa null. Ancak ParcaSil ile silinir.</summary>
        public string? Kalan; public Parca[] Parcalar = new Parca[0];
        /// <summary>Kaldırırken yönetici yetkisiyle yapılan, uygulamaya özel iş (TabletDeck: ağ izleyici); yoksa null. Yolları kendi kodunda sabittir.</summary>
        public Action? KaldirEki;
        public Uygulama(string ad, string exeAdi, params string[] bizden) { Ad = ad; ExeAdi = exeAdi; Bizden = new[] { exeAdi }.Concat(bizden).ToArray(); }
        /// <summary>Varsayılan yer; yardımcının dokunabildiği tek klasör. Ortam değişkeninden değil Windows'tan okunur.</summary>
        public string ProgramFiles { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Ad); } }
        public bool ProgramFilesta(string klasor) { return string.Equals(Path.GetFullPath(klasor).TrimEnd('\\'), ProgramFiles, StringComparison.OrdinalIgnoreCase); }

        /// <summary>Kurulacak klasörü değiştiren iş. Yazılabilen klasörde doğrudan, Program Files'ta yönetici yardımcısıyla.</summary>
        public IProgramIsi Ac(string program, Action<string> doldur)
        {
            var pf = ProgramFilesta(program);
            return pf && !Yetki.Yonetici ? (IProgramIsi)Vekil.Baslat(this, program, null) : new ProgramKlasoru(this, program, doldur, pf);
        }

        /// <summary>Kurulu klasör Program Files'ta değilken KaldirEki için yönetici adımı.</summary>
        public IProgramIsi YoneticiAc() { return Yetki.Yonetici ? (IProgramIsi)ProgramKlasoru.Korumali(this, k => { }) : Vekil.Baslat(this, ProgramFiles, null); }

        /// <summary>Kullanıcının seçtiği yer. Program hep kendi adını taşıyan klasöre kurulur: kurma ve kaldırma o klasörü bütünüyle değiştirir.</summary>
        public string KlasorSec(string secilen)
        {
            var k = Path.GetFullPath(secilen); if (k.Length < 3 || k[1] != ':') throw new AdimHatasi("Bu bilgisayardaki bir klasörü seç.");
            k = string.Equals(Path.GetFileName(k.TrimEnd('\\')), Ad, StringComparison.OrdinalIgnoreCase) ? k.TrimEnd('\\') : Path.Combine(k, Ad);
            if (Directory.Exists(k) && !Bizim(k)) throw new AdimHatasi("Bu klasörde başka dosyalar var:\n" + k + "\n\nBaşka bir klasör seç.");
            if (ProgramFilesta(k)) return k;
            var u = k; while (u != null && !Directory.Exists(u)) u = Path.GetDirectoryName(u);
            try { if (u == null) throw new IOException(); var d = Path.Combine(u, "deneme-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); Directory.Delete(d); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new AdimHatasi("Bu klasöre yazılamıyor:\n" + k + "\n\nYa şu klasörü ya da kendi klasörlerinden birini seç:\n" + ProgramFiles); }
            return k;
        }
        /// <summary>Kalan klasörden başka bir şey yok.</summary>
        internal bool Bos(string k) { return !Directory.EnumerateFileSystemEntries(k).Any(x => !string.Equals(Path.GetFileName(x), Kalan, StringComparison.OrdinalIgnoreCase)); }
        /// <summary>Boş ya da bizim dosyamızın olduğu klasör.</summary>
        internal bool Bizim(string k) { return Bizden.Any(a => File.Exists(Path.Combine(k, a))) || Bos(k); }
    }

    /// <summary>Sıra: Hazirla, Degistir, sonra Onayla ya da GeriAl. Onaylanmadan bırakılırsa geri alınır.</summary>
    public interface IProgramIsi : IDisposable { void Hazirla(); void Degistir(); void Onayla(); void GeriAl(); void Kaldir();
        /// <summary>Uygulama.Parcalar[no]'yu yerine koyar; özeti tutmazsa koymaz.</summary>
        void ParcaKoy(int no, Stream kaynak);
        /// <summary>Bir grubu ya da (null) hepsini siler.</summary>
        void ParcaSil(string? grup);
        /// <summary>Uygulama.KaldirEki'ni yapar; olmazsa AdimHatasi.</summary>
        void KaldirEki();
    }

    /// <summary>Program klasörünü değiştirir: yeni dosyalar yana (.yeni) açılır, klasörler yer değiştirir, eskisi (.eski) onaya kadar durur.
    /// .yarim: yer değiştirme sürüyor; kaldıysa kurulum kesilmiştir ve denenmiş sürüm .eski'dedir.</summary>
    public sealed class ProgramKlasoru : IProgramIsi
    {
        readonly Uygulama u; readonly string program; readonly Action<string> doldur; readonly bool korumali; bool degisti, vardi, hazir;
        string Yeni { get { return program + ".yeni"; } }
        string Eski { get { return program + ".eski"; } }
        string Yarim { get { return program + ".yarim"; } }
        public ProgramKlasoru(Uygulama uygulama, string klasor, Action<string> doldur, bool korumali) { u = uygulama; program = Path.GetFullPath(klasor).TrimEnd('\\'); this.doldur = doldur; this.korumali = korumali; }

        /// <summary>Yardımcının işi: yer her zaman %ProgramFiles%\Ad.</summary>
        public static ProgramKlasoru Korumali(Uygulama u, Action<string> doldur) { return new ProgramKlasoru(u, u.ProgramFiles, doldur, true); }

        /// <summary>Kapanan programdan açılmış süreçler onun çalışma klasörünü devralmış olabilir; o sürece klasör taşınamaz.</summary>
        string Mesgul { get { return u.Ad + " klasörü kullanımda. " + u.Ad + " kapalı olsa da ondan açtığın bir program ya da açık bir klasör penceresi tutuyor olabilir. Onları kapat ya da bilgisayarı yeniden başlat, sonra yeniden dene."; } }
        public void KaldirEki() { if (u.KaldirEki != null) u.KaldirEki(); }

        void Denetle() { foreach (var k in new[] { program, Yeni, Eski, Yarim }) if (Dosyalar.Bag(k)) throw new AdimHatasi("Bu klasör bir bağlantı, kullanılmadı: " + k); }

        /// <summary>Yalnız yöneticiler yazar, herkes okur ve çalıştırır. Üst klasörden bir şey devralınmaz (CREATOR OWNER kuran kullanıcıya yazma verebilirdi).</summary>
        internal static DirectorySecurity Koruma()
        {
            var s = new DirectorySecurity(); s.SetAccessRuleProtection(true, false); var yonetici = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null); s.SetOwner(yonetici);
            foreach (var x in new[] { new { Kim = yonetici, Hak = FileSystemRights.FullControl }, new { Kim = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), Hak = FileSystemRights.FullControl }, new { Kim = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), Hak = FileSystemRights.ReadAndExecute } })
                s.AddAccessRule(new FileSystemAccessRule(x.Kim, x.Hak, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            return s;
        }
        void Olustur(string k) { if (korumali) new DirectoryInfo(k).Create(Koruma()); else Directory.CreateDirectory(k); }

        /// <summary>Yarıda kesilmiş kurulumu toparlar, yeni dosyaları yana koyar. Açık program etkilenmez.</summary>
        public void Hazirla()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(program)!); Denetle();
            if (Directory.Exists(Eski))
            {
                if (File.Exists(Path.Combine(program, u.ExeAdi)) && !File.Exists(Yarim)) { KalanTasi(Eski, program); Sil(Eski); }
                else
                {
                    if (Directory.Exists(program) && (File.Exists(Yarim) || u.Bos(program))) { KalanTasi(program, Eski); Sil(program); }
                    if (!Directory.Exists(program)) Tasi(Eski, program);
                }
            }
            File.Delete(Yarim); if (Directory.Exists(program) && !u.Bizim(program)) throw new AdimHatasi("Bu klasörde başka dosyalar var, dokunulmadı: " + program);
            Sil(Yeni); Olustur(Yeni); hazir = true; doldur(Yeni);
            if (!File.Exists(Path.Combine(Yeni, u.ExeAdi))) throw new AdimHatasi("Kurulum dosyasının içi eksik. Yeniden indir. Hiçbir şey değişmedi.");
        }

        public void Degistir()
        {
            if (!hazir || degisti || !File.Exists(Path.Combine(Yeni, u.ExeAdi))) throw new AdimHatasi("Kurulum hazırlanmadı.");
            Denetle(); File.WriteAllText(Yarim, ""); vardi = Directory.Exists(program); if (vardi) try { Tasi(program, Eski); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new AdimHatasi(Mesgul + " Kurulu sürüm ve verilerin olduğu gibi duruyor."); }
            degisti = true; Tasi(Yeni, program); KalanTasi(Eski, program);
        }

        public void Onayla()
        {
            if (!degisti) throw new AdimHatasi("Kurulum tamamlanmadı.");
            File.Delete(Yarim); degisti = hazir = false; try { Sil(Eski); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }   // kalırsa sonraki kurulum siler
        }

        public void GeriAl()
        {
            if (!hazir) return;
            try
            {
                // Silmek yarıda kalabilir: yeni klasör yana alınır, eskisi hemen yerine konur
                if (degisti) { if (Directory.Exists(program)) { KalanTasi(program, Eski); Sil(Yeni); Tasi(program, Yeni); } if (vardi) Tasi(Eski, program); degisti = false; }
                hazir = false; File.Delete(Yarim);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { throw new AdimHatasi("Geri alınamadı: " + e.Message + (vardi ? " Eski sürüm şu klasörde duruyor: " + Eski : "")); }
            try { Sil(Yeni); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
        public void Dispose() { try { GeriAl(); } catch (AdimHatasi) { } }

        /// <summary>Önce bütünüyle kenara alınır: bir dosyası kullanımdaysa hiçbir şey silinmez. Çalışan kaldırıcının kendisi de kenara geçer, kapanınca silinir.</summary>
        public void Kaldir()
        {
            Denetle(); if (Directory.Exists(program) && !u.Bizim(program)) throw new AdimHatasi("Bu klasörde başka dosyalar var, dokunulmadı: " + program);
            if (Directory.Exists(program))
            {
                var cop = program + ".sil-" + Guid.NewGuid().ToString("N"); Olustur(cop); var ben = Goruntu.Yol; var kenar = Path.Combine(cop, "kaldirici.exe"); var bende = ben.StartsWith(program + "\\", StringComparison.OrdinalIgnoreCase);
                KalanTasi(Eski, program); var p = Path.Combine(cop, "p");
                try { if (bende) File.Move(ben, kenar); Tasi(program, p); if (u.Kalan != null && Directory.Exists(Path.Combine(p, u.Kalan))) { Olustur(program); KalanTasi(p, program); } }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    if (Directory.Exists(p)) { if (Directory.Exists(program)) Directory.Delete(program); Tasi(p, program); }
                    if (bende && File.Exists(kenar)) File.Move(kenar, ben); Directory.Delete(cop);
                    throw new AdimHatasi(Mesgul + " Program silinmedi.");
                }
                try { Dosyalar.Sil(cop); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { SonraSil(cop); }
            }
            File.Delete(Yarim); foreach (var k in new[] { Yeni, Eski }) Sil(k);
        }

        /// <summary>Kaldırıcı ve penceresi kapanınca cmd siler. Yol komuta değil ortama yazılır; adı tek kullanımlıktır, bu arada yeniden kurulan programa dokunmaz.</summary>
        static void SonraSil(string klasor)
        {
            var p = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /v:on /c \"for /l %i in (1,1,900) do @if exist \"!KUR_SIL!\" (rd /s /q \"!KUR_SIL!\" 2>nul & if exist \"!KUR_SIL!\" ping -n 2 127.0.0.1 >nul)\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
            p.EnvironmentVariables["KUR_SIL"] = klasor; using (Process.Start(p)) { }
        }

        /// <summary>Duran alt klasörü kopyalamadan öbür program klasörüne geçirir; orada zaten varsa dokunmaz.</summary>
        void KalanTasi(string nereden, string nereye)
        {
            if (u.Kalan == null || !Directory.Exists(nereye)) return; string a = Path.Combine(nereden, u.Kalan), b = Path.Combine(nereye, u.Kalan);
            if (Directory.Exists(a) && !Directory.Exists(b)) Tasi(a, b);
        }

        public void ParcaKoy(int no, Stream kaynak)
        {
            if (u.Kalan == null || no < 0 || no >= u.Parcalar.Length) throw new AdimHatasi("Bilinmeyen dosya.");
            Denetle(); if (!Directory.Exists(program)) throw new AdimHatasi(u.Ad + " kurulu değil.");
            var x = u.Parcalar[no]; var hedef = Path.Combine(program, u.Kalan, x.Grup, x.Yol.Replace('/', '\\')); var k = program;
            foreach (var ad in hedef.Substring(program.Length + 1).Split('\\').Reverse().Skip(1).Reverse()) { k = Path.Combine(k, ad); if (Dosyalar.Bag(k)) throw new AdimHatasi("Bu klasör bir bağlantı, kullanılmadı: " + k); Olustur(k); }
            if (new DriveInfo(program).AvailableFreeSpace < x.Boy + (100L << 20)) throw new AdimHatasi("Diskte yeterli boş yer yok: " + program.Substring(0, 2) + " sürücüsünde " + ((x.Boy >> 20) + 100) + " MB gerekir.");
            var gecici = hedef + ".yeni"; File.Delete(gecici);
            try
            {
                using (var f = new FileStream(gecici, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 20))
                {
                    var t = new byte[1 << 20]; for (var kalan = x.Boy; kalan > 0;) { var n = kaynak.Read(t, 0, (int)Math.Min(t.Length, kalan)); if (n == 0) throw new AdimHatasi("Dosya yarım geldi, konmadı: " + x.Yol); f.Write(t, 0, n); kalan -= n; }
                    f.Flush(true); f.Position = 0;
                    using (var h = SHA256.Create()) if (!string.Equals(BitConverter.ToString(h.ComputeHash(f)).Replace("-", ""), x.Sha256, StringComparison.OrdinalIgnoreCase)) throw new AdimHatasi("Dosya doğrulanamadı, konmadı: " + x.Yol);
                }
                Dosyalar.Birkac(() => { File.Delete(hedef); File.Move(gecici, hedef); });
            }
            finally { File.Delete(gecici); for (k = Path.GetDirectoryName(hedef)!; k.Length > program.Length && !Directory.EnumerateFileSystemEntries(k).Any(); k = Path.GetDirectoryName(k)!) Directory.Delete(k); }   // konmayan dosya boş klasör bırakmaz
        }

        public void ParcaSil(string? grup)
        {
            if (u.Kalan == null || grup != null && !u.Parcalar.Any(x => x.Grup == grup)) throw new AdimHatasi("Bilinmeyen dosya.");
            Denetle(); var kok = Path.Combine(program, u.Kalan); if (!Directory.Exists(kok)) return;
            if (Dosyalar.Bag(kok)) throw new AdimHatasi("Bu klasör bir bağlantı, kullanılmadı: " + kok);
            Sil(grup == null ? kok : Path.Combine(kok, grup)); foreach (var k in new[] { kok, program }) if (Directory.Exists(k) && !Directory.EnumerateFileSystemEntries(k).Any()) Directory.Delete(k);
        }

        static void Tasi(string a, string b) { Dosyalar.Birkac(() => Directory.Move(a, b)); }
        static void Sil(string k) { Dosyalar.Birkac(() => Dosyalar.Sil(k)); }
    }

    public static class Dosyalar
    {
        /// <summary>Junction ya da sembolik bağlantı.</summary>
        public static bool Bag(string yol) { try { return (File.GetAttributes(yol) & FileAttributes.ReparsePoint) != 0; } catch (Exception e) when (e is FileNotFoundException || e is DirectoryNotFoundException) { return false; } }

        // Kapanan program ve virüs taraması dosyaları birkaç saniye daha tutabilir
        public static void Birkac(Action a) { for (var i = 0; ; i++) try { a(); return; } catch (Exception e) when (i < 50 && !(e is AdimHatasi) && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(200); } }

        /// <summary>Klasörü siler; içindeki bağlantıların yalnız kendisi silinir, gösterdiği yere girilmez.</summary>
        public static void Sil(string klasor)
        {
            var d = new DirectoryInfo(klasor.StartsWith(@"\\?\", StringComparison.Ordinal) ? klasor : @"\\?\" + Path.GetFullPath(klasor)); if (!d.Exists) return;   // \\?\: 260 harften uzun yollar
            if ((d.Attributes & FileAttributes.ReparsePoint) == 0) foreach (var x in d.GetFileSystemInfos()) Oge(x);
            d.Delete();
        }
        static void Oge(FileSystemInfo x) { if (x is DirectoryInfo) { Sil(x.FullName); return; } if ((x.Attributes & FileAttributes.ReadOnly) != 0) x.Attributes = FileAttributes.Normal; x.Delete(); }

        /// <summary>Kullanıcı verisini siler. Klasör, sınırın altında olmalı; arada bağlantı varsa hiçbir şey silinmez. Yalnız adı uyanlar gider, klasör ancak boş kalırsa kalkar; kardeş ve üst klasörlere dokunulmaz.</summary>
        public static void VeriSil(string sinir, string klasor, Func<string, bool> silinsin)
        {
            sinir = Path.GetFullPath(sinir).TrimEnd('\\'); klasor = Path.GetFullPath(klasor).TrimEnd('\\');
            if (!klasor.StartsWith(sinir + "\\", StringComparison.OrdinalIgnoreCase)) throw new AdimHatasi("Veri klasörü beklenen yerde değil, silinmedi: " + klasor);
            for (var k = klasor; k.Length > sinir.Length; k = Path.GetDirectoryName(k)!) if (Bag(k)) throw new AdimHatasi("Veri klasörü bir bağlantı, silinmedi: " + k);
            if (!Directory.Exists(klasor)) return;
            Birkac(() => { foreach (var x in new DirectoryInfo(@"\\?\" + klasor).GetFileSystemInfos()) if (silinsin(x.Name)) Oge(x); });
            if (!Directory.EnumerateFileSystemEntries(klasor).Any()) Directory.Delete(klasor);
        }

        /// <summary>Bağlantıların gösterdiği yer sayılmaz; okunamayan atlanır.</summary>
        public static long Boy(string klasor)
        {
            try { return Bag(klasor) || !Directory.Exists(klasor) ? 0 : new DirectoryInfo(klasor).EnumerateFiles().Sum(x => x.Length) + Directory.EnumerateDirectories(klasor).Sum(Boy); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return 0; }
        }

        /// <summary>Kurulan program bu bilgisayarda açılabiliyor mu: "--check" penceresiz çalışıp 0 döner.</summary>
        public static bool Calisir(string exe)
        {
            try { using (var p = Process.Start(new ProcessStartInfo(exe, "--check") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })!) { if (p.WaitForExit(60000)) return p.ExitCode == 0; p.Kill(); return false; } }
            catch (Win32Exception) { return false; }
        }
    }

    /// <summary>Çalışan exe'nin kendi dosyası.</summary>
    public static class Goruntu
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint K32GetMappedFileNameW(IntPtr surec, IntPtr adres, StringBuilder ad, uint n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle f, StringBuilder ad, uint n, uint tur);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string? ad);

        static string? _yol;
        public static string Yol { get { if (_yol == null) using (var p = Process.GetCurrentProcess()) _yol = p.MainModule!.FileName!; return _yol; } }

        /// <summary>Dosyayı, değiştirilemez ve taşınamaz biçimde açar. Bellekte çalışanın aynısı değilse (adı arada başka dosyaya verilmiş) açmaz: paket, çalışan ve onaylanan exe'nin kendisidir.</summary>
        public static FileStream Ac()
        {
            var f = new FileStream(Yol, FileMode.Open, FileAccess.Read, FileShare.Read); StringBuilder a = new StringBuilder(2048), b = new StringBuilder(2048);
            if (GetFinalPathNameByHandleW(f.SafeFileHandle, a, 2048, 2) != 0 && K32GetMappedFileNameW(GetCurrentProcess(), GetModuleHandleW(null), b, 2048) != 0 && string.Equals(a.ToString(), b.ToString(), StringComparison.OrdinalIgnoreCase)) return f;
            f.Dispose(); throw new AdimHatasi("Kurulum dosyası doğrulanamadı. Dosyayı bu bilgisayardaki bir klasöre koyup yeniden aç. Hiçbir şey değişmedi.");
        }
    }

    public static class Yetki
    {
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr t, int tur, out int deger, int n, out int gereken);
        public static bool Yonetici { get { using (var k = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(k).IsInRole(WindowsBuiltInRole.Administrator); } }

        /// <summary>"Yönetici olarak çalıştır" ile açıldıysa durur: kısayol ve kayıt başka hesaba yazılır, program yetkili açılırdı. UAC kapalı bilgisayarda (tür 1) sürer.</summary>
        public static void NormalKullanici()
        {
            using (var k = WindowsIdentity.GetCurrent()) if (GetTokenInformation(k.Token, 18, out var tur, 4, out _) && tur == 2) throw new AdimHatasi("Yönetici olarak açma; çift tıklayıp normal aç. Yönetici iznini gerektiğinde kendisi ister. Hiçbir şey değişmedi.");
        }
    }

    /// <summary>Yardımcının sözcükleri: her istek tek sözcük, yanıt "tamam" ya da "hata ileti". Boru kapanırsa yardımcı geri alır ve çıkar.</summary>
    public static class Yardimci
    {
        public const string Anahtar = "--yonetici";
        public static bool Istendi(string[] arg) { return arg.Length > 0 && arg[0] == Anahtar; }

        /// <summary>Yükseltilmiş süreç. Girdi yalnız boru adıdır; ortam değişkeni ve ayar okunmaz.</summary>
        public static int Calis(string[] arg, Uygulama u, Action<string> doldur)
        {
            if (arg.Length != 2 || !Guid.TryParseExact(arg[1], "N", out _) || !Yetki.Yonetici) return 5;
            try { Directory.SetCurrentDirectory(Environment.SystemDirectory); Dinle(arg[1], u, ProgramKlasoru.Korumali(u, doldur)); return 0; }
            catch (Exception e) when (e is IOException || e is TimeoutException || e is UnauthorizedAccessException) { return 1; }
        }

        internal static void Dinle(string boru, Uygulama u, IProgramIsi isi)
        {
            // Anonymous: borunun öbür ucu yetkili kimliğimizi kullanamaz
            using (isi) using (var b = new NamedPipeClientStream(".", boru, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Anonymous))
            {
                b.Connect(10000); var oku = new StreamReader(b, new UTF8Encoding(false)); var yaz = new StreamWriter(b, new UTF8Encoding(false)) { AutoFlush = true };
                for (string? s; (s = oku.ReadLine()) != null;)
                {
                    var yanit = "tamam";
                    try { switch (s) { case "hazirla": isi.Hazirla(); break; case "degistir": isi.Degistir(); break; case "onayla": isi.Onayla(); break; case "gerial": isi.GeriAl(); break; case "kaldir": isi.Kaldir(); break; case "parcasil *": isi.ParcaSil(null); break; case "ek": isi.KaldirEki(); break;
                        default:
                            if (s.StartsWith("parcasil ", StringComparison.Ordinal)) { isi.ParcaSil(s.Substring(9)); break; }
                            if (!s.StartsWith("parca ", StringComparison.Ordinal) || !int.TryParse(s.Substring(6), out var no) || no < 0 || no >= u.Parcalar.Length) return;
                            // İstemci "gonder"i beklediğinden oku'nun tamponunda içerik kalmaz. Hata çıkarsa kalan içerik okunup atılır: sıra bozulmaz
                            yaz.WriteLine("gonder"); var govde = new Sinirli(b, u.Parcalar[no].Boy); try { isi.ParcaKoy(no, govde); } finally { govde.Bitir(); } break; } }
                    catch (Exception e) when (e is IOException || e is SystemException) { yanit = "hata " + e.Message.Replace("\r", "").Replace('\n', ' '); }
                    yaz.WriteLine(yanit);
                }
            }
        }
    }

    /// <summary>Borudan gelen tek dosyanın içeriği; boyu bellidir.</summary>
    sealed class Sinirli : Stream
    {
        readonly Stream s; long kalan;
        public Sinirli(Stream akis, long boy) { s = akis; kalan = boy; }
        public override int Read(byte[] t, int i, int n) { n = s.Read(t, i, (int)Math.Min(n, kalan)); kalan -= n; return n; }
        public void Bitir() { var t = new byte[1 << 20]; while (kalan > 0 && Read(t, 0, t.Length) > 0) { } }
        public override bool CanRead { get { return true; } } public override bool CanSeek { get { return false; } } public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } } public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { } public override long Seek(long o, SeekOrigin k) { throw new NotSupportedException(); } public override void SetLength(long n) { throw new NotSupportedException(); } public override void Write(byte[] t, int i, int n) { throw new NotSupportedException(); }
    }

    /// <summary>Yükseltilmemiş yandan yardımcıya istek.</summary>
    public sealed class Vekil : IProgramIsi
    {
        readonly Uygulama u; readonly NamedPipeServerStream boru; FileStream? kilit; Process? surec; StreamReader? oku; StreamWriter? yaz;
        Vekil(Uygulama uygulama, NamedPipeServerStream b) { u = uygulama; boru = b; }

        /// <summary>UAC'yi açar. Hayır denirse AdimHatasi; o ana kadar hiçbir şey değişmemiştir. baslat: testte sahtesi.</summary>
        public static Vekil Baslat(Uygulama u, string program, Func<ProcessStartInfo, Process?>? baslat)
        {
            var ad = Guid.NewGuid().ToString("N"); var v = new Vekil(u, new NamedPipeServerStream(ad, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous));
            try
            {
                // Onaylanan dosya arada değiştirilemesin. Kaldırıcı zaten korunan klasördedir ve kendini kenara alacaktır: o tutulmaz
                if (!Goruntu.Yol.StartsWith(program + "\\", StringComparison.OrdinalIgnoreCase)) v.kilit = Goruntu.Ac();
                var gelen = v.boru.WaitForConnectionAsync();
                v.surec = (baslat ?? Process.Start)(new ProcessStartInfo(Goruntu.Yol, Yardimci.Anahtar + " " + ad) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory });
                for (var i = 0; !gelen.Wait(200); i++) if (i > 300 || v.surec != null && v.surec.HasExited) throw new AdimHatasi("Yönetici adımı açılamadı. Hiçbir şey değişmedi.");
                v.oku = new StreamReader(v.boru, new UTF8Encoding(false)); v.yaz = new StreamWriter(v.boru, new UTF8Encoding(false)) { AutoFlush = true }; return v;
            }
            catch (Exception e)
            {
                v.Dispose();
                if (e is Win32Exception w) throw new AdimHatasi(w.NativeErrorCode == 1223 ? "Yönetici izni verilmedi. Hiçbir şey değişmedi." : "Windows yönetici adımını açmadı: " + w.Message + " Hiçbir şey değişmedi.");
                throw;
            }
        }

        void Iste(string komut, Stream? icerik = null)
        {
            string? y; try { yaz!.WriteLine(komut); y = oku!.ReadLine(); if (icerik != null && y == "gonder") { icerik.CopyTo(boru, 1 << 20); y = oku.ReadLine(); } } catch (Exception e) when (e is IOException || e is ObjectDisposedException) { y = null; }
            if (y == "tamam") return; throw new AdimHatasi(y != null && y.StartsWith("hata ", StringComparison.Ordinal) ? y.Substring(5) : "Yönetici adımı yarıda kesildi.");
        }
        public void Hazirla() { Iste("hazirla"); }
        public void Degistir() { Iste("degistir"); }
        public void Onayla() { Iste("onayla"); }
        public void GeriAl() { Iste("gerial"); }
        public void Kaldir() { Iste("kaldir"); }
        public void KaldirEki() { Iste("ek"); }
        public void ParcaKoy(int no, Stream kaynak) { if (kaynak.Length != u.Parcalar[no].Boy) throw new AdimHatasi("Dosyanın boyu tutmuyor, konmadı: " + u.Parcalar[no].Yol); Iste("parca " + no, kaynak); }
        public void ParcaSil(string? grup) { Iste("parcasil " + (grup ?? "*")); }
        /// <summary>Boru kapanınca yardımcı onaylanmamış işi geri alır; bitmesi beklenir.</summary>
        public void Dispose() { boru.Dispose(); try { if (surec != null) { surec.WaitForExit(60000); surec.Dispose(); } } catch (Win32Exception) { } if (kilit != null) kilit.Dispose(); }
    }
}
