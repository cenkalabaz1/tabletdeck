$OutputEncoding=[Console]::OutputEncoding=[Text.UTF8Encoding]::new()
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
public class DeckIcon {
 [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IImageFactory { [PreserveSig] int GetImage(Size size,uint flags,out IntPtr image); }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path,IntPtr bc,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IImageFactory factory);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 public struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attributes; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string name; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)] public string type; }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHParseDisplayName(string name,IntPtr bc,out IntPtr id,uint mask,out uint attrs);
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SHGetFileInfo(IntPtr path,uint attrs,out SHFILEINFO info,uint cb,uint flags);
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
 public static string Read(string name) {
  IntPtr bitmap=IntPtr.Zero;IImageFactory factory=null;
  try {
   Guid iid=new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
   if(SHCreateItemFromParsingName(name,IntPtr.Zero,ref iid,out factory)==0 && factory.GetImage(new Size(256,256),5,out bitmap)==0 && bitmap!=IntPtr.Zero){
    using(var bmp=Image.FromHbitmap(bitmap))using(var stream=new MemoryStream()){bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Png);return "data:image/png;base64,"+Convert.ToBase64String(stream.ToArray());}
   }
  }catch{}finally{if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);if(factory!=null)Marshal.ReleaseComObject(factory);}
  IntPtr id=IntPtr.Zero; uint attrs; SHFILEINFO info=new SHFILEINFO();
  try { if(SHParseDisplayName(name,IntPtr.Zero,out id,0,out attrs)!=0)return "";
   SHGetFileInfo(id,0,out info,(uint)Marshal.SizeOf(typeof(SHFILEINFO)),0x100|0x8);
   if(info.hIcon==IntPtr.Zero)return "";
   using(var icon=Icon.FromHandle(info.hIcon))using(var bmp=icon.ToBitmap())using(var stream=new MemoryStream()){bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Png);return "data:image/png;base64,"+Convert.ToBase64String(stream.ToArray());}
  }catch{return "";}finally{if(info.hIcon!=IntPtr.Zero)DestroyIcon(info.hIcon);if(id!=IntPtr.Zero)Marshal.FreeCoTaskMem(id);}
 }
}
'@
