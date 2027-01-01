using System;
using System.IO;
using Microsoft.Win32;

namespace TabletDeckKur
{
    /// <summary>Kurulan yerler. Hepsi kullanıcının kendi hesabındadır, yönetici izni istenmez.
    /// Deneme için TABLETDECK_KUR_KOK (bütün klasörler onun altında) ile TABLETDECK_KUR_KAYIT (HKCU altında anahtar) birlikte verilir.</summary>
    public sealed class Yerler
    {
        public const string ExeAdi = "Alachem.TabletDeck.exe", KaldirAdi = "kaldir.exe", KisayolAdi = "TabletDeck.lnk";
        public string Program = "", Masaustu = "", Baslat = "", Kayit = "", Acilis = "";
        public string Exe { get { return Path.Combine(Program, ExeAdi); } }
        public string Yeni { get { return Program + ".yeni"; } }
        public string Eski { get { return Program + ".eski"; } }
        /// <summary>Yer değiştirme sürerken durur. Kaldıysa kurulum kesilmiştir: denenmiş sürüm Eski'dedir, Program'daki güvenilmez.</summary>
        public string Yarim { get { return Program + ".yarim"; } }

        /// <summary>Kurulu program hangi klasördeyse orası (kullanıcı seçmiş olabilir); kurulu değilse varsayılan.</summary>
        public static Yerler Bul()
        {
            return Kayitli(Varsayilan());
        }

        public static Yerler Kayitli(Yerler y)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(y.Kayit)) if (k?.GetValue("InstallLocation") is string p && p.Length > 0 && (File.Exists(Path.Combine(p, ExeAdi)) || File.Exists(Path.Combine(p + ".eski", ExeAdi)))) y.Program = p;
            return y;
        }

        static Yerler Varsayilan()
        {
            var kok = Environment.GetEnvironmentVariable("TABLETDECK_KUR_KOK"); var kayit = Environment.GetEnvironmentVariable("TABLETDECK_KUR_KAYIT");
            if (string.IsNullOrEmpty(kok) != string.IsNullOrEmpty(kayit)) throw new KurHatasi("TABLETDECK_KUR_KOK ve TABLETDECK_KUR_KAYIT birlikte verilmeli.");
            if (!string.IsNullOrEmpty(kok))
            {
                kok = Path.GetFullPath(kok);
                return new Yerler { Program = Path.Combine(kok, "Program"), Masaustu = Path.Combine(kok, "Masaustu"), Baslat = Path.Combine(kok, "Baslat"), Kayit = kayit + @"\Kaldir", Acilis = kayit + @"\Acilis" };
            }
            return new Yerler
            {
                Program = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "TabletDeck"),
                Masaustu = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Baslat = Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Kayit = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TabletDeck", Acilis = @"Software\Microsoft\Windows\CurrentVersion\Run",
            };
        }
    }

    public sealed class KurHatasi : Exception { public KurHatasi(string ileti) : base(ileti) { } }
}
