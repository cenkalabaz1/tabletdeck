using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using KurOrtak;

namespace TabletDeckKur
{
    /// <summary>Panelden yönetici izniyle kurulan ağ izleyiciyi kaldırır (kuran: Alachem.TabletDeck\AgTrafik.cs). Yönetici yardımcısında çalışır: klasör, exe ve görev adı burada sabittir, dışarıdan bir şey almaz.
    /// PawnIO sürücüsü başka programların da kullandığı ayrı bir kurulumdur, ona dokunulmaz.</summary>
    static class AgIzleyici
    {
        const string Gorev = "\"ALACHEM ag izleyici\"", ExeAdi = "Alachem.AgIzleyici.exe";
        public static string Klasor { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Alachem", "AgIzleyici"); } }
        public static void Kaldir() { Kaldir(Klasor, Calistir); }

        /// <summary>Bir adım olmazsa sonrakiler yine yapılır, sonunda AdimHatasi. calistir: testte sahtesi.</summary>
        internal static void Kaldir(string klasor, Func<string, string, int> calistir)
        {
            string ust = Path.GetDirectoryName(klasor)!, exe = Path.Combine(klasor, ExeAdi), gorevler = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
            if (new[] { ust, klasor, exe }.Any(Dosyalar.Bag)) throw new AdimHatasi("klasörü bir bağlantı, dokunulmadı.");
            var olmayan = new List<string>();
            void Adim(string ad, Action a) { try { a(); } catch (Exception e) when (e is IOException || e is SystemException) { olmayan.Add(ad + " (" + e.Message + ")"); } }
            Adim("zamanlanmış görev", () =>
            {
                if (calistir(gorevler, "/query /tn " + Gorev) != 0) return;
                calistir(gorevler, "/end /tn " + Gorev); if (calistir(gorevler, "/delete /f /tn " + Gorev) != 0) throw new IOException("silinemedi");
            });
            Adim("açık izleyici", () => Kapat(exe));
            // İnternet engelleri Windows'ta durur, izleyici kendisi siler
            Adim("internet engelleri", () => { if (File.Exists(exe) && calistir(exe, "--temizle") != 0) throw new IOException("silinemedi"); });
            Adim("dosyalar", () => { Dosyalar.Birkac(() => Dosyalar.Sil(klasor)); if (Directory.Exists(ust) && !Directory.EnumerateFileSystemEntries(ust).Any()) Directory.Delete(ust); });
            if (olmayan.Count > 0) throw new AdimHatasi(string.Join(", ", olmayan));
        }

        /// <summary>Yalnız bu exe'den çalışanlar kapatılır; aynı adlı başka program durur.</summary>
        static void Kapat(string exe)
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))) using (p)
            {
                string? yol; try { yol = p.MainModule!.FileName; } catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { continue; }
                if (!string.Equals(yol, exe, StringComparison.OrdinalIgnoreCase)) continue;
                try { p.Kill(); } catch (InvalidOperationException) { } p.WaitForExit(10000);
            }
        }

        static int Calistir(string exe, string arg)
        {
            var b = new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
            // Kullanıcının ortamındaki .NET ayarları yetkili sürece kod yükletemesin
            foreach (var ad in b.EnvironmentVariables.Keys.Cast<string>().Where(x => new[] { "DOTNET", "CORECLR", "COMPLUS", "COR_" }.Any(o => x.StartsWith(o, StringComparison.OrdinalIgnoreCase))).ToArray()) b.EnvironmentVariables.Remove(ad);
            using (var p = Process.Start(b)!) { if (p.WaitForExit(30000)) return p.ExitCode; p.Kill(); return -1; }
        }
    }
}
