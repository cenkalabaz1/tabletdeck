using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace TabletDeckKur
{
    /// <summary>.lnk dosyası yazma ve okuma.</summary>
    static class Kisayol
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder yol, int n, IntPtr bul, uint b);
            void GetIDList(out IntPtr p); void SetIDList(IntPtr p);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short k); void SetHotkey(short k); void GetShowCmd(out int c); void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r); void Resolve(IntPtr w, uint b); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }

        public static void Yaz(string lnk, string exe)
        {
            var o = new ShellLink();
            try { var l = (IShellLinkW)o; l.SetPath(exe); l.SetWorkingDirectory(Path.GetDirectoryName(exe)); l.SetDescription("TabletDeck"); l.SetIconLocation(exe, 0); ((IPersistFile)o).Save(lnk, true); }
            finally { Marshal.FinalReleaseComObject(o); }
        }

        public static string Hedef(string lnk)
        {
            var o = new ShellLink();
            try { ((IPersistFile)o).Load(lnk, 0); var s = new StringBuilder(1024); ((IShellLinkW)o).GetPath(s, s.Capacity, IntPtr.Zero, 4); return s.ToString(); }
            catch (Exception e) when (e is COMException || e is IOException || e is UnauthorizedAccessException) { return ""; }
            finally { Marshal.FinalReleaseComObject(o); }
        }
    }
}
