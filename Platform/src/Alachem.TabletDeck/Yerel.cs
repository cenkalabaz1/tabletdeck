using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace Alachem.TabletDeck;

/// <summary>Windows yerel çağrıları (psutil / pywin32 / ctypes karşılıkları).</summary>
public static partial class Yerel
{
    // ---------------------------------------------------------------- süreçler
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder ad, ref int boyut);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessTimes(IntPtr h, out long olusma, out long cikis, out long cekirdek, out long kullanici);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
    [DllImport("psapi.dll", SetLastError = true)] static extern bool GetProcessMemoryInfo(IntPtr h, out SurecBellek b, int boyut);
    [StructLayout(LayoutKind.Sequential)] struct SurecBellek { public int cb, PageFaultCount; public nint PeakWorkingSetSize, WorkingSetSize, a, b, c, d, PagefileUsage, PeakPagefileUsage; }

    const uint SorguSinirli = 0x1000;

    public sealed record SurecBilgi(int Pid, string Ad, string? Exe, double Olusma, bool BenimMi, long Bellek, double CpuSn);

    static readonly SecurityIdentifier Ben = WindowsIdentity.GetCurrent().User!;

    /// <summary>Süreç listesi (ad, tam yol, oluşturma zamanı (unix sn), aynı kullanıcı mı, bellek, CPU süresi).</summary>
    public static List<SurecBilgi> Surecler(bool ayrinti = true)
    {
        var liste = new List<SurecBilgi>();
        foreach (var p in System.Diagnostics.Process.GetProcesses())
        {
            using (p)
            {
                string ad; try { ad = p.ProcessName + ".exe"; } catch { continue; }
                if (p.Id is 0 or 4) { liste.Add(new(p.Id, ad, null, 0, false, 0, 0)); continue; }
                var h = OpenProcess(SorguSinirli, false, p.Id);
                if (h == IntPtr.Zero) { liste.Add(new(p.Id, ad, null, 0, false, 0, 0)); continue; }
                try
                {
                    string? exe = null; var sb = new StringBuilder(1024); int n = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref n)) { exe = sb.ToString(); ad = Path.GetFileName(exe); }
                    double olusma = 0, cpu = 0;
                    if (GetProcessTimes(h, out var c, out _, out var k, out var u)) { olusma = (c - 116444736000000000L) / 1e7; cpu = (k + u) / 1e7; }
                    bool benim = false; long bellek = 0;
                    if (ayrinti)
                    {
                        if (OpenProcessToken(h, 0x0008, out var tok))
                            try { using var wi = new WindowsIdentity(tok); benim = wi.User == Ben; } catch { } finally { CloseHandle(tok); }
                        if (GetProcessMemoryInfo(h, out var mb, Marshal.SizeOf<SurecBellek>())) bellek = mb.WorkingSetSize;
                    }
                    liste.Add(new(p.Id, ad, exe, olusma, benim, bellek, cpu));
                }
                finally { CloseHandle(h); }
            }
        }
        return liste;
    }

    public static SurecBilgi? Surec(int pid) => Surecler().FirstOrDefault(s => s.Pid == pid);
    public static bool AdlaAcik(string exeAdi) => System.Diagnostics.Process.GetProcesses().Any(p => { using (p) try { return string.Equals(p.ProcessName + ".exe", exeAdi, StringComparison.OrdinalIgnoreCase); } catch { return false; } });

    // ---------------------------------------------------------------- pencereler ve klavye
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    delegate bool PencereGezici(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(PencereGezici f, IntPtr l);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    public static int OndekiPid() { GetWindowThreadProcessId(GetForegroundWindow(), out var pid); return (int)pid; }
    public static int PencerePid(long hwnd) { GetWindowThreadProcessId((IntPtr)hwnd, out var pid); return (int)pid; }
    public static bool KapatIstegi(long hwnd) => PostMessage((IntPtr)hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Görünür, başlıklı pencereler: pid → [(hwnd, başlık)].</summary>
    public static Dictionary<int, List<(long Hwnd, string Baslik)>> GorunurPencereler()
    {
        var d = new Dictionary<int, List<(long, string)>>();
        EnumWindows((h, _) =>
        {
            if (IsWindowVisible(h))
            {
                var sb = new StringBuilder(512); GetWindowText(h, sb, 512); var t = sb.ToString();
                if (t.Length > 0 && t != "Program Manager")
                {
                    GetWindowThreadProcessId(h, out var pid);
                    if (!d.TryGetValue((int)pid, out var l)) d[(int)pid] = l = [];
                    l.Add(((long)h, t));
                }
            }
            return true;
        }, IntPtr.Zero);
        return d;
    }

    public static void Tuslar(params byte[] tuslar)
    {
        foreach (var t in tuslar) keybd_event(t, 0, 0, UIntPtr.Zero);
        foreach (var t in tuslar.Reverse()) keybd_event(t, 0, 2, UIntPtr.Zero);
    }

    // ---------------------------------------------------------------- bellek, pil
    [StructLayout(LayoutKind.Sequential)] struct BellekDurumu { public uint dwLength, dwMemoryLoad; public ulong total, avail, tp, ap, tv, av, ae; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref BellekDurumu b);
    public static (ulong Toplam, ulong Bos) Bellek()
    {
        var b = new BellekDurumu { dwLength = (uint)Marshal.SizeOf<BellekDurumu>() };
        GlobalMemoryStatusEx(ref b); return (b.total, b.avail);
    }

    [StructLayout(LayoutKind.Sequential)] struct GucDurumu { public byte AC, Flag, Percent, Saver; public int LifeTime, FullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out GucDurumu d);
    /// <summary>psutil.sensors_battery() karşılığı; pil yoksa null.</summary>
    public static (double Yuzde, bool Takili, long? Saniye)? Pil()
    {
        if (!GetSystemPowerStatus(out var d) || d.Flag == 128 || d.Flag == 255) return null;
        long? sn = d.LifeTime >= 0 ? d.LifeTime : null;
        return (d.Percent, d.AC == 1, d.AC == 1 ? null : sn);
    }

    // ---------------------------------------------------------------- dosya ilişkilendirmesi
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern uint AssocQueryString(int flags, int str, string assoc, string? extra, StringBuilder? sonuc, ref uint boyut);
    public static string IliskiliUygulama(string uzanti)
    {
        if (string.IsNullOrEmpty(uzanti)) return "";
        uint n = 2048; var sb = new StringBuilder(2048);
        var ad = AssocQueryString(0, 2, uzanti, null, sb, ref n) == 0 ? Path.GetFileNameWithoutExtension(sb.ToString()) : "";
        return ad.ToLowerInvariant() is "openwith" or "rundll32" or "explorer" ? "" : ad;
    }

    // ---------------------------------------------------------------- Geri Dönüşüm Kutusu (yalnız geri alınabilir taşıma)
    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(IFileOperationProgressSink s, out uint c); void Unadvise(uint c); void SetOperationFlags(uint f); void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m);
        void SetProgressDialog(IntPtr p); void SetProperties(IntPtr p); void SetOwnerWindow(IntPtr h); void ApplyPropertiesToItem(IShellItem i); void ApplyPropertiesToItems(IntPtr i);
        void RenameItem(IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n, IFileOperationProgressSink? s); void RenameItems(IntPtr i, [MarshalAs(UnmanagedType.LPWStr)] string n);
        void MoveItem(IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string? n, IFileOperationProgressSink? s); void MoveItems(IntPtr i, IShellItem d);
        void CopyItem(IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string? n, IFileOperationProgressSink? s); void CopyItems(IntPtr i, IShellItem d);
        void DeleteItem(IShellItem i, IFileOperationProgressSink? s); void DeleteItems(IntPtr i);
        void NewItem(IShellItem d, uint a, [MarshalAs(UnmanagedType.LPWStr)] string n, [MarshalAs(UnmanagedType.LPWStr)] string? t, IFileOperationProgressSink? s);
        void PerformOperations(); [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IShellItem { }
    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations(); [PreserveSig] int FinishOperations(int hr);
        [PreserveSig] int PreRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n); [PreserveSig] int PostRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem o);
        [PreserveSig] int PreMoveItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n); [PreserveSig] int PostMoveItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem o);
        [PreserveSig] int PreCopyItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n); [PreserveSig] int PostCopyItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem o);
        [PreserveSig] int PreDeleteItem(uint f, IShellItem i); [PreserveSig] int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem? o);
        [PreserveSig] int PreNewItem(uint f, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n); [PreserveSig] int PostNewItem(uint f, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, [MarshalAs(UnmanagedType.LPWStr)] string t, uint a, int hr, IShellItem o);
        [PreserveSig] int UpdateProgress(uint t, uint s); [PreserveSig] int ResetTimer(); [PreserveSig] int PauseTimer(); [PreserveSig] int ResumeTimer();
    }
    /// <summary>Kalıcı silmeye düşecek öğeyi reddeder (TSF_DELETE_RECYCLE_IF_POSSIBLE yoksa).</summary>
    [ComVisible(true)]
    sealed class YalnizGeriDonusum : IFileOperationProgressSink
    {
        public int StartOperations() => 0; public int FinishOperations(int hr) => 0;
        public int PreRenameItem(uint f, IShellItem i, string n) => 0; public int PostRenameItem(uint f, IShellItem i, string n, int hr, IShellItem o) => 0;
        public int PreMoveItem(uint f, IShellItem i, IShellItem d, string n) => 0; public int PostMoveItem(uint f, IShellItem i, IShellItem d, string n, int hr, IShellItem o) => 0;
        public int PreCopyItem(uint f, IShellItem i, IShellItem d, string n) => 0; public int PostCopyItem(uint f, IShellItem i, IShellItem d, string n, int hr, IShellItem o) => 0;
        public int PreDeleteItem(uint f, IShellItem i) => (f & 0x80) == 0 ? unchecked((int)0x80004004) : 0;
        public int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem? o) => 0;
        public int PreNewItem(uint f, IShellItem d, string n) => 0; public int PostNewItem(uint f, IShellItem d, string n, string t, uint a, int hr, IShellItem o) => 0;
        public int UpdateProgress(uint t, uint s) => 0; public int ResetTimer() => 0; public int PauseTimer() => 0; public int ResumeTimer() => 0;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string yol, IntPtr bc, [MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IShellItem oge);

    /// <summary>Dosyayı yalnızca Geri Dönüşüm Kutusu'na taşır; taşınamıyorsa hata verir (kalıcı silmez).</summary>
    public static void GeriDonusumeTasi(string yol)
    {
        Exception? hata = null;
        var t = new Thread(() =>
        {
            try
            {
                var op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"))!)!;
                try
                {
                    // FOFX_ADDUNDORECORD | FOFX_RECYCLEONDELETE | FOFX_EARLYFAILURE | FOF_NOERRORUI | FOF_NOCONFIRMATION | FOF_SILENT
                    op.SetOperationFlags(0x20000000 | 0x00080000 | 0x00100000 | 0x0400 | 0x0010 | 0x0004);
                    SHCreateItemFromParsingName(yol, IntPtr.Zero, typeof(IShellItem).GUID, out var oge);
                    op.DeleteItem(oge, new YalnizGeriDonusum());
                    op.PerformOperations();
                    if (op.GetAnyOperationsAborted()) throw new DeckHatasi("Windows dosyayı Geri Dönüşüm Kutusu’na taşıyamadı.");
                }
                finally { Marshal.ReleaseComObject(op); }
            }
            catch (COMException) { hata = new DeckHatasi("Dosya Geri Dönüşüm Kutusu’na taşınamıyor."); }
            catch (Exception e) { hata = e; }
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (File.Exists(yol) && hata is null) hata = new DeckHatasi("Windows dosyayı Geri Dönüşüm Kutusu’na taşıyamadı.");
        if (hata is not null) throw hata is DeckHatasi ? hata : new DeckHatasi(hata.Message);
    }

    // ---------------------------------------------------------------- ekranlar
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorBilgi { public int cbSize; public int l, t, r, b, wl, wt, wr, wb; public uint dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName; public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields;
        public int x, y; public int o, f; public short c, d, e, g, h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int i1, i2, i3, i4, i5, i6, i7, i8;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct GorunumAygiti { public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString; public int StateFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID, DeviceKey; }
    delegate bool MonitorGezici(IntPtr m, IntPtr dc, IntPtr r, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorGezici f, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MonitorBilgi b);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string ad, int mod, ref DevMode d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string ad, uint i, ref GorunumAygiti d, uint f);

    public sealed record Ekran(string Aygit, string AygitAdi, string AygitKimligi, int Hz, int Genislik, int Yukseklik, bool Birincil);
    public static List<Ekran> Ekranlar()
    {
        var l = new List<Ekran>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) =>
        {
            try
            {
                var b = new MonitorBilgi { cbSize = Marshal.SizeOf<MonitorBilgi>() };
                if (!GetMonitorInfo(m, ref b)) return true;
                var d = new DevMode { dmSize = (short)Marshal.SizeOf<DevMode>() };
                if (!EnumDisplaySettings(b.szDevice, -1, ref d)) return true;
                var a = new GorunumAygiti { cb = Marshal.SizeOf<GorunumAygiti>() };
                EnumDisplayDevices(b.szDevice, 0, ref a, 0);
                l.Add(new(b.szDevice, a.DeviceString ?? "", a.DeviceID ?? "", d.dmDisplayFrequency, d.dmPelsWidth, d.dmPelsHeight, (b.dwFlags & 1) != 0));
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        return l;
    }

    // ---------------------------------------------------------------- XInput
    [StructLayout(LayoutKind.Sequential)] public struct XPad { public ushort buttons; public byte lt, rt; public short lx, ly, rx, ry; }
    [StructLayout(LayoutKind.Sequential)] public struct XDurum { public uint packet; public XPad pad; }
    [StructLayout(LayoutKind.Sequential)] public struct XPil { public byte kind, level; }
    [StructLayout(LayoutKind.Sequential)] public struct XTitresim { public ushort left, right; }
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] public static extern int XInputGetState(int i, out XDurum d);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")] public static extern int XInputGetBatteryInformation(int i, byte tur, out XPil p);
    [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")] public static extern int XInputSetState(int i, ref XTitresim t);

    // ---------------------------------------------------------------- winmm joystick
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct JoyCaps
    {
        public ushort mid, pid; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
        public uint xmin, xmax, ymin, ymax, zmin, zmax, buttons, periodmin, periodmax, rmin, rmax, umin, umax, vmin, vmax, caps, maxaxes, axes, maxbuttons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string reg; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string oem;
    }
    [StructLayout(LayoutKind.Sequential)] public struct JoyPos { public uint size, flags, x, y, z, r, u, v, buttons, buttonNumber, pov, reserved1, reserved2; }
    [DllImport("winmm.dll")] public static extern uint joyGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] public static extern uint joyGetDevCapsW(nuint i, ref JoyCaps c, uint boyut);
    [DllImport("winmm.dll")] public static extern uint joyGetPosEx(uint i, ref JoyPos p);

    public static string HataMetni(int kod) => new Win32Exception(kod).Message;
}
