using System.Diagnostics;
using System.Text.Json;
using System.Windows.Automation;
using System.Security.Cryptography;
using System.Text;

Console.OutputEncoding=Encoding.UTF8;Native.SetProcessDPIAware();
try {
 string action=args.FirstOrDefault()??"spotify-status";
 using var input=JsonDocument.Parse(Console.IsInputRedirected?(Console.In.ReadToEnd() is string t && t.Length>0?t:"{}"):"{}");
 string Arg(string key)=>input.RootElement.TryGetProperty(key,out var value)?value.GetString()??"":"";
 string app=action.StartsWith("nvidia-")?"NVIDIA App":"Spotify";
 var proc=Process.GetProcessesByName(app).FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero)??throw new Exception(app+" PC’de açık değil.");
 var root=AutomationElement.FromHandle(proc.MainWindowHandle);
 List<AutomationElement> All(AutomationElement? parent=null){var list=(parent??root).FindAll(TreeScope.Descendants,Condition.TrueCondition);return Enumerable.Range(0,list.Count).Select(i=>list[i]).ToList();}
 string Name(AutomationElement e){try{return e.Current.Name??"";}catch{return "";}}
 bool Type(AutomationElement e,ControlType type){try{return e.Current.ControlType==type;}catch{return false;}}
 AutomationElement? Named(IEnumerable<string> names,ControlType? type=null,AutomationElement? parent=null)=>All(parent).FirstOrDefault(e=>names.Contains(Name(e))&&(type==null||Type(e,type)));
 void Click(AutomationElement e){
  var hwnd=proc.MainWindowHandle;if(Native.IsIconic(hwnd))Native.ShowWindow(hwnd,9);Native.SetForegroundWindow(hwnd);Thread.Sleep(100);
  if(Native.GetForegroundWindow()!=hwnd)throw new Exception("Spotify’ı PC’de öne getirip tekrar dene.");
  var point=e.GetClickablePoint();Native.GetWindowThreadProcessId(Native.WindowFromPoint(new Native.POINT((int)point.X,(int)point.Y)),out uint owner);
  if(!Process.GetProcessesByName(app).Any(p=>p.Id==owner))throw new Exception("Spotify denetimi başka bir pencerenin arkasında. PC’de Spotify’ı öne getir.");
  Native.GetCursorPos(out var before);Native.SetCursorPos((int)point.X,(int)point.Y);Native.mouse_event(2,0,0,0,UIntPtr.Zero);Native.mouse_event(4,0,0,0,UIntPtr.Zero);Thread.Sleep(50);Native.GetCursorPos(out var after);if(Math.Abs(after.X-point.X)<3&&Math.Abs(after.Y-point.Y)<3)Native.SetCursorPos(before.X,before.Y);
 }
 void Invoke(AutomationElement e){if(e.TryGetCurrentPattern(InvokePattern.Pattern,out var p)){((InvokePattern)p).Invoke();return;}if(e.TryGetCurrentPattern(TogglePattern.Pattern,out p)){((TogglePattern)p).Toggle();return;}if(e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out p)){((ExpandCollapsePattern)p).Expand();return;}if(e.TryGetCurrentPattern(SelectionItemPattern.Pattern,out p)){((SelectionItemPattern)p).Select();return;}Click(e);}
 AutomationElement? ConnectPanel()=>Named(new[]{"Bir cihaza bağlan","Connect to a device"},ControlType.Group);
 AutomationElement? PlaylistMenu()=>Named(new[]{"Çalma listesine ekle menüsü","Add to playlist menu"},ControlType.Menu);
 string Context()=>All().Select(Name).LastOrDefault(n=>n.StartsWith("Şu anda çalan:")||n.StartsWith("Now playing:"))??"";
 string Id(string name)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name))).Substring(0,20).ToLowerInvariant();
 void Foreground(){var hwnd=proc.MainWindowHandle;if(Native.IsIconic(hwnd))Native.ShowWindow(hwnd,9);Native.SetForegroundWindow(hwnd);Thread.Sleep(150);}
 void OpenDevices(){Foreground();if(ConnectPanel()!=null)return;var button=Named(new[]{"Bir cihaza bağlan","Connect to a device"},ControlType.Button)??throw new Exception("Spotify Connect düğmesi bulunamadı.");Invoke(button);Thread.Sleep(350);}
 void OpenPlaylists(){Foreground();if(PlaylistMenu()!=null)return;var button=(Named(new[]{"Çalma listesine ekle","Add to playlist"},ControlType.Button)??All().LastOrDefault(e=>Type(e,ControlType.Button)&&(Name(e).Contains("çalma listesine ekle",StringComparison.OrdinalIgnoreCase)||Name(e).Contains("Add to",StringComparison.OrdinalIgnoreCase))&&e.GetSupportedPatterns().Contains(ExpandCollapsePattern.Pattern)))??throw new Exception("Spotify şarkı ekleme düğmesi bulunamadı.");Invoke(button);Thread.Sleep(350);if(PlaylistMenu()==null){Click(button);Thread.Sleep(350);}}
 bool Checked(AutomationElement e){if(e.TryGetCurrentPattern(TogglePattern.Pattern,out var p))return ((TogglePattern)p).Current.ToggleState==ToggleState.On;if(e.TryGetCurrentPattern(SelectionItemPattern.Pattern,out p))return ((SelectionItemPattern)p).Current.IsSelected;return false;}
 void CancelPlaylist(){if(PlaylistMenu()!=null){var cancel=Named(new[]{"İptal","Cancel"},ControlType.Button);if(cancel!=null)Invoke(cancel);}}
 object Devices(){var panel=ConnectPanel();var devices=new List<object>();string current="";if(panel!=null){var active=All(panel).FirstOrDefault(e=>Name(e) is "Geçerli cihaz" or "Current device");if(active!=null)current=All(active).Where(e=>Type(e,ControlType.Group)).Select(Name).FirstOrDefault(n=>n.Length>0)??"";if(current.Length>0)devices.Add(new{id=Id(current),name=current,active=true});foreach(var e in All(panel).Where(e=>Type(e,ControlType.Button))){string n=Name(e);if(n.Length==0||n is "Kapat" or "Close"||n.Contains("arkadaşlarınla")||n.Contains("Jam")||n==current)continue;devices.Add(new{id=Id(n),name=n,active=false});}}return new{available=true,current,devices,context=Context(),panelOpen=panel!=null,source="Spotify masaüstü"};}
 object result;
 switch(action){
  case "spotify-diagnostics":result=All().Where(e=>Type(e,ControlType.Button)&&(Name(e).Contains("ekle",StringComparison.OrdinalIgnoreCase)||Name(e).Contains("Beğenilen")||Name(e).Contains("PS5"))).Select(e=>new{name=Name(e),rect=e.Current.BoundingRectangle.ToString(),patterns=e.GetSupportedPatterns().Select(p=>p.ProgrammaticName).ToArray()});break;
  case "spotify-status":result=Devices();break;
  case "spotify-devices":OpenDevices();result=Devices();break;
  case "spotify-device":
   OpenDevices();var panel=ConnectPanel()??throw new Exception("Spotify cihaz paneli açılamadı.");var device=All(panel).FirstOrDefault(e=>Type(e,ControlType.Button)&&Id(Name(e))==Arg("id"))??throw new Exception("Cihaz artık Spotify’da görünmüyor; listeyi yenile.");Invoke(device);Thread.Sleep(500);result=Devices();break;
  case "spotify-playlists":
   CancelPlaylist();OpenPlaylists();var menu=PlaylistMenu()??throw new Exception("Spotify ekleme menüsü açılamadı.");result=new{available=true,context=Context(),playlists=All(menu).Where(e=>Type(e,ControlType.CheckBox)).Select(e=>new{id=Id(Name(e)),name=Name(e),saved=Checked(e)}).ToArray()};break;
  case "spotify-add":
   OpenPlaylists();if(Context()!=Arg("context"))throw new Exception("Çalan şarkı değişti. Ekleme menüsünü yeniden aç.");var target=All(PlaylistMenu()??throw new Exception("Ekleme menüsü kapandı.")).FirstOrDefault(e=>Type(e,ControlType.CheckBox)&&Id(Name(e))==Arg("id"))??throw new Exception("Çalma listesi artık görünmüyor.");
   if(Checked(target)){CancelPlaylist();result=new{ok=true,message="Şarkı zaten bu listede."};break;}
   if(target.TryGetCurrentPattern(TogglePattern.Pattern,out var toggle))((TogglePattern)toggle).Toggle();else Click(target);Thread.Sleep(350);if(!Checked(target))throw new Exception("Spotify liste seçimini doğrulamadı. Menüden tekrar dene.");var done=Named(new[]{"Tamam","Bitti","Kaydet","Done","Save","Bitti.","Ekle","Add"},ControlType.Button)??throw new Exception("Seçim Spotify’da yapıldı; PC’de son onay düğmesini kontrol et.");Invoke(done);Thread.Sleep(600);OpenPlaylists();if(Context()!=Arg("context"))throw new Exception("Şarkı değişti; kaydı Spotify’dan kontrol et.");var verified=All(PlaylistMenu()??throw new Exception("Kaydı doğrulamak için menü açılamadı.")).FirstOrDefault(e=>Type(e,ControlType.CheckBox)&&Id(Name(e))==Arg("id"));if(verified==null||!Checked(verified))throw new Exception("Spotify kaydı doğrulanamadı. Eklendi olarak işaretlenmedi.");result=new{ok=true,message="Spotify’da doğrulandı: şarkı bu listede.",saved=true};break;
  case "spotify-cancel":CancelPlaylist();result=new{ok=true};break;
  case "nvidia-refresh":
   var check=Named(new[]{"Güncelleştirmeleri kontrol et","Güncellemeleri kontrol et","Check for updates"},ControlType.Button);
   if(check==null){var tab=Named(new[]{"Sürücüler","Drivers"},ControlType.Button)??throw new Exception("NVIDIA sürücüler sayfası bulunamadı.");Invoke(tab);Thread.Sleep(500);check=Named(new[]{"Güncelleştirmeleri kontrol et","Güncellemeleri kontrol et","Check for updates"},ControlType.Button);}
   if(check==null||!check.Current.IsEnabled)throw new Exception("NVIDIA güncelleme kontrolü şu anda kullanılamıyor veya zaten çalışıyor.");Invoke(check);result=new{ok=true,message="NVIDIA App içinde çevrimiçi güncelleme kontrolü başlatıldı."};break;
  default:throw new Exception("Desteklenmeyen uygulama komutu.");
 }
 Console.WriteLine(JsonSerializer.Serialize(result));
}catch(Exception e){Console.WriteLine(JsonSerializer.Serialize(new{error=e.Message}));Environment.ExitCode=1;}

static class Native {
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct POINT {public int X,Y;public POINT(int x,int y){X=x;Y=y;}}
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd,int cmd);
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT point);
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
}
