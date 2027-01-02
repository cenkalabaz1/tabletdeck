using System;
using System.IO;
using KurOrtak;
using Microsoft.Win32;

namespace TabletDeckKur
{
    /// <summary>Kurulan yerler. Program %ProgramFiles%\TabletDeck'tedir (yönetici yardımcısı yazar, KurOrtak.cs); veri, kısayol ve kayıt kullanıcının kendi hesabındadır.
    /// Deneme için TABLETDECK_KUR_KOK (bütün klasörler onun altında) ile TABLETDECK_KUR_KAYIT (HKCU altında anahtar) birlikte verilir.</summary>
    public sealed class Yerler
    {
        public const string ExeAdi = "Alachem.TabletDeck.exe", KaldirAdi = "kaldir.exe", KisayolAdi = "TabletDeck.lnk";
        public static readonly Uygulama Uygulama = new Uygulama("TabletDeck", ExeAdi, KaldirAdi, "Alachem.TabletDeck.dll") { KaldirEki = AgIzleyici.Kaldir };
        /// <summary>Yönetici izniyle kurulan ağ izleyici (AgIzleyici.cs). Denemede null: gerçeğine dokunulmaz.</summary>
        public string? Izleyici;
        public string Program = "", Masaustu = "", Baslat = "", Kayit = "", Acilis = "";
        public string Exe { get { return Path.Combine(Program, ExeAdi); } }
        public string Yeni { get { return Program + ".yeni"; } }
        /// <summary>1.0.8 ve öncesinin varsayılan yeri (%LOCALAPPDATA%\Programs). Oradaki program yeni yere taşınır; taşınacak yoksa Tasinacak null'dur.</summary>
        public string? EskiProgram, Tasinacak;
        /// <summary>Şu an kurulu olan exe (taşınmadıysa eski yerdeki).</summary>
        public string KuruluExe { get { return Tasinacak != null && !File.Exists(Exe) ? Path.Combine(Tasinacak, ExeAdi) : Exe; } }
        /// <summary>Görev çubuğuna ve Başlat'a sabitlenen kısayollar; yalnız eski yeri gösterenler çevrilir.</summary>
        public string[] Sabitler = new string[0];
        /// <summary>Veri klasörü: VeriUstu\Alachem\Deck. Alachem'deki öbür klasörler (PostgreSQL, başka uygulamalar) bizim değildir, hiç dokunulmaz.</summary>
        public string VeriUstu = "";
        public string Veri { get { return Path.Combine(VeriUstu, "Alachem", "Deck"); } }

        /// <summary>Kurulu program hangi klasördeyse orası (kullanıcı seçmiş olabilir); kurulu değilse varsayılan.</summary>
        public static Yerler Bul()
        {
            return Kayitli(Varsayilan());
        }

        public static Yerler Kayitli(Yerler y)
        {
            string? p; using (var k = Registry.CurrentUser.OpenSubKey(y.Kayit)) p = k?.GetValue("InstallLocation") as string;
            if (string.IsNullOrEmpty(p) || !File.Exists(Path.Combine(p, ExeAdi)) && !File.Exists(Path.Combine(p + ".eski", ExeAdi))) p = null;
            // Kullanıcının kendi seçtiği klasör korunur; yalnız eski varsayılan yer taşınır
            if (p != null && !string.Equals(p.TrimEnd('\\'), y.EskiProgram, StringComparison.OrdinalIgnoreCase)) y.Program = p;
            else if (y.EskiProgram != null && File.Exists(Path.Combine(y.EskiProgram, ExeAdi)) && !File.Exists(y.Exe)) y.Tasinacak = y.EskiProgram;
            return y;
        }

        static Yerler Varsayilan()
        {
            var kok = Environment.GetEnvironmentVariable("TABLETDECK_KUR_KOK"); var kayit = Environment.GetEnvironmentVariable("TABLETDECK_KUR_KAYIT");
            if (string.IsNullOrEmpty(kok) != string.IsNullOrEmpty(kayit)) throw new KurHatasi("TABLETDECK_KUR_KOK ve TABLETDECK_KUR_KAYIT birlikte verilmeli.");
            if (!string.IsNullOrEmpty(kok))
            {
                kok = Path.GetFullPath(kok);
                return new Yerler { Program = Path.Combine(kok, "Program"), Masaustu = Path.Combine(kok, "Masaustu"), Baslat = Path.Combine(kok, "Baslat"), Kayit = kayit + @"\Kaldir", Acilis = kayit + @"\Acilis", EskiProgram = Path.Combine(kok, "EskiProgram"), VeriUstu = Path.Combine(kok, "Veri") };
            }
            string yerel = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), sabit = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned");
            return new Yerler
            {
                Izleyici = AgIzleyici.Klasor, Program = Uygulama.ProgramFiles, EskiProgram = Path.Combine(yerel, "Programs", "TabletDeck"), VeriUstu = yerel, Sabitler = new[] { Path.Combine(sabit, "TaskBar"), Path.Combine(sabit, "StartMenu") },
                Masaustu = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Baslat = Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Kayit = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TabletDeck", Acilis = @"Software\Microsoft\Windows\CurrentVersion\Run",
            };
        }
    }

    public sealed class KurHatasi : Exception { public KurHatasi(string ileti) : base(ileti) { } }
}
