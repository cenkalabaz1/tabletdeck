using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Program {
 [STAThread] static void Main(string[] args){
  // Bağımsız sürüm (Alachem.TabletDeck): <üst süreç> <adres> <visible|background> <veri klasörü>
  if(args.Length is not (3 or 4)||!int.TryParse(args[0],out int parent)||!Uri.TryCreate(args[1]+(Environment.GetEnvironmentVariable("TABLETDECK_ANAHTAR")is{Length:>0}k&&!args[1].Contains('#')?"#token="+k:""),UriKind.Absolute,out var uri)||uri.Scheme!="http"||!uri.IsLoopback)return;
  // Masaüstü Sistem izleyici widget'ı: <üst süreç> <adres/widget.html> widget <veri klasörü> (ayrı kilit, ayrı WebView profili)
  if(args.Length==4&&args[2]=="widget"){
   using var wm=new Mutex(true,@"Local\TabletDeck.MonitorWidget",out bool ilk);if(!ilk||!Path.IsPathFullyQualified(args[3])||!Directory.Exists(args[3]))return;
   ApplicationConfiguration.Initialize();Application.Run(new WidgetWindow(parent,uri,args[3]));return;
  }
  // Hızlı panel: <üst süreç> <adres/mini.html> drop <veri klasörü> — ekranın üst ortasındaki şerit ve açılan mini widget paneli
  if(args.Length==4&&args[2]=="drop"){
   using var dm=new Mutex(true,@"Local\TabletDeck.DropPanel",out bool ilk);if(!ilk||!Path.IsPathFullyQualified(args[3])||!Directory.Exists(args[3]))return;
   ApplicationConfiguration.Initialize();Application.Run(new DropWindow(parent,uri,args[3]));return;
  }
  using var mutex=new Mutex(true,@"Local\TabletDeck.DesktopWindow",out bool first);if(!first)return;
  string? folder=args.Length==4?args[3]:null;
  if(folder==null){var directory=new DirectoryInfo(AppContext.BaseDirectory);while(directory!=null&&directory.Name!="_internal")directory=directory.Parent;if(directory?.Parent==null)return;folder=Path.Combine(directory.Parent.FullName,"Veriler");}
  if(!Path.IsPathFullyQualified(folder)||!Directory.Exists(folder))return;
  ApplicationConfiguration.Initialize();Application.Run(new DeckWindow(parent,uri,folder,args[2]=="background"));
 }
}

sealed class DeckWindow : Form {
 readonly int parent;readonly Uri address;readonly string folder,token;readonly WebView2 web=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(15,18,23)};
 readonly NotifyIcon tray=new();readonly List<Action> menuYazilari=[];readonly System.Windows.Forms.Timer timer=new(){Interval=2000};readonly HttpClient http=new(){Timeout=TimeSpan.FromSeconds(5)};
 bool wantsVisible,initialized,panelReady,exiting,closing;long sequence;string? lastError,pendingView;
  // Hızlı panelin alt menüsünden istenen sayfa (dashboard/tools/search/settings/account): sayfa hazır olunca bildirilir.
  void SendView(){if(!panelReady||pendingView is not { } v||web.CoreWebView2 is null)return;pendingView=null;web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new{action="goto",view=v}));}
 protected override bool ShowWithoutActivation=>!wantsVisible;
 public DeckWindow(int parent,Uri address,string folder,bool background){
  this.parent=parent;this.address=address;this.folder=folder;wantsVisible=!background;Dil.Kur(folder);
  token=address.Fragment.TrimStart('#').Split('&').FirstOrDefault(s=>s.StartsWith("token="))?[6..]??"";
  Text="TabletDeck";Size=new Size(1280,900);MinimumSize=new Size(820,580);StartPosition=FormStartPosition.CenterScreen;BackColor=Color.FromArgb(15,18,23);
  if(background){Opacity=0;ShowInTaskbar=false;}
  try{var ana=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","Alachem.TabletDeck.exe"));Icon=Icon.ExtractAssociatedIcon(File.Exists(ana)?ana:Path.Combine(Directory.GetParent(folder)!.FullName,"TabletDeck.exe"));}catch{}
  Controls.Add(web);tray.Icon=Icon??SystemIcons.Application;tray.Visible=true;
  var menu=new ContextMenuStrip();void Ekle(string tr,string en,EventHandler is_){var o=menu.Items.Add("",null,is_);menuYazilari.Add(()=>o.Text=Dil.C(tr,en));}menuYazilari.Add(()=>tray.Text=Dil.C("TabletDeck · PC ve iPad paneli","TabletDeck · PC and iPad panel"));Ekle("Paneli aç","Open panel",async(_,_)=>{ShowPanel();await Post("desktop-mode",new{mode="desktop"});});Ekle("Uzaktan erişim","Remote access",async(_,_)=>{ShowPanel();await Post("desktop-mode",new{mode="ipad"});web.CoreWebView2?.PostWebMessageAsJson("{\"action\":\"showPair\"}");});Ekle("Tamamen kapat","Quit completely",async(_,_)=>await QuitApplication());menuYazilari.ForEach(y=>y());tray.ContextMenuStrip=menu;tray.DoubleClick+=async(_,_)=>{ShowPanel();await Post("desktop-mode",new{mode="desktop"});};
  HandleCreated+=(_,_)=>SetTitleBar(true,Color.FromArgb(15,18,23),Color.FromArgb(241,243,244));
  Shown+=async(_,_)=>await Initialize();
  FormClosing+=async(_,e)=>{if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;var secim=CloseAction();if(secim=="ask"){if(panelReady&&!asked&&web.CoreWebView2 is not null){asked=true;web.CoreWebView2.PostWebMessageAsJson("{\"action\":\"askClose\"}");return;}asked=false;secim=AskClose();}await ApplyClose(secim);}};
  Resize+=async(_,_)=>{if(WindowState==FormWindowState.Minimized)await Suspend();else if(Visible)Resume();};
  timer.Tick+=(_,_)=>Tick();timer.Start();
 }
 async Task Initialize(){
  try{
   var environment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(folder,"WindowProfile"));await web.EnsureCoreWebView2Async(environment);initialized=true;
   var core=web.CoreWebView2;core.Settings.IsStatusBarEnabled=false;core.Settings.AreDevToolsEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;core.Settings.AreHostObjectsAllowed=false;
   core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
   await core.CallDevToolsProtocolMethodAsync("Runtime.enable","{}");core.GetDevToolsProtocolEventReceiver("Runtime.exceptionThrown").DevToolsProtocolEventReceived+=(_,e)=>{try{using var d=JsonDocument.Parse(e.ParameterObjectAsJson);var detail=d.RootElement.GetProperty("exceptionDetails");SaveStatus(detail.TryGetProperty("exception",out var ex)&&ex.TryGetProperty("description",out var description)?description.GetString()?.Split('\n')[0]:"Panel JavaScript hatası");}catch{}};
   core.NavigationStarting+=(_,e)=>{if(!e.Uri.StartsWith("about:")&&(!Uri.TryCreate(e.Uri,UriKind.Absolute,out var u)||u.Scheme!="http"||u.Authority!=address.Authority))e.Cancel=true;};
   core.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.IsUserInitiated&&Uri.TryCreate(e.Uri,UriKind.Absolute,out var u)&&u.Scheme is "https" or "http")try{Process.Start(new ProcessStartInfo(u.ToString()){UseShellExecute=true});}catch{}};
   core.WebMessageReceived+=(_,e)=>{try{using var d=JsonDocument.Parse(e.WebMessageAsJson);if(d.RootElement.TryGetProperty("type",out var g)&&g.GetString()=="guncelle"){AllowSetForegroundWindow(-1);return;}/* izin penceresi ve yeniden açılan program öne gelebilsin */if(d.RootElement.TryGetProperty("type",out var type)&&type.GetString()=="panelReady"){panelReady=true;SaveStatus();SendView();}else if(type.GetString()=="theme")TitleBar(d.RootElement);else if(type.GetString()=="dil"){Dil.Yaz(d.RootElement.GetProperty("dil").GetString()=="en");menuYazilari.ForEach(y=>y());}else if(type.GetString()=="closeChoice"){asked=false;_=ApplyClose(d.RootElement.GetProperty("choice").GetString());}}catch{}};
   core.NavigationCompleted+=async(_,e)=>{if(e.IsSuccess)lastError=null;SaveStatus(e.IsSuccess?null:e.WebErrorStatus.ToString());if(!wantsVisible)await Suspend();};
   core.ProcessFailed+=(_,e)=>{   // boş pencere kalmasın: sayfa çöktüyse yenile, tarayıcı süreci öldüyse kapan (panel yeniden açılınca yeni süreç başlar)
    if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited){panelReady=false;BeginInvoke(core.Reload);}
    else if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited)BeginInvoke(ExitApp);
   };
   core.Navigate(address.ToString());if(wantsVisible){Opacity=1;ShowInTaskbar=true;}else{Hide();ShowInTaskbar=false;}
  }catch(Exception error){SaveStatus(error.Message);}
 }
 async Task Post(string path,object data){try{using var req=new HttpRequestMessage(HttpMethod.Post,new Uri(address,"/api/"+path));req.Headers.Add("X-Deck-Token",token);req.Content=new StringContent(JsonSerializer.Serialize(data),Encoding.UTF8,"application/json");using var result=await http.SendAsync(req);}catch{}}
 // Kapatma ayarı TabletDeck'in yazdığı host-settings.json'dan okunur (closeAction: ask | quit | background).
 string CloseAction(){try{using var d=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"host-settings.json")));return d.RootElement.TryGetProperty("closeAction",out var c)&&c.GetString() is "quit" or "background"?c.GetString()!:"ask";}catch{return "ask";}}
 bool asked;   // soru panelde açık; yanıtlanmadan yeniden çarpıya basılırsa (sayfa donmuş olabilir) Windows penceresi sorar
 async Task ApplyClose(string? secim){if(secim=="background"){HidePanel();ShowTrayHint();}else if(secim=="quit")await QuitApplication();}
 // Yedek yol: panel daha açılmadıysa ya da yanıt vermiyorsa. Vazgeçilirse null döner, pencere açık kalır. "Bir daha sorma" seçimi Ayarlar'daki "Pencereyi kapatınca" alanına yazılır.
 string? AskClose(){
  var arka=new TaskDialogCommandLinkButton(Dil.C("Arka planda çalışsın","Keep running in the background"),Dil.C("Saatin yanındaki simgeden yeniden açılır, tabletin bağlı kalır.","Open it again from the icon by the clock; your tablet stays connected."));
  var kapat=new TaskDialogCommandLinkButton(Dil.C("Tamamen kapat","Quit completely"),Dil.C("Tablet ve telefon bağlantısı da kesilir.","Tablets and phones are disconnected too."));
  var sayfa=new TaskDialogPage{Caption="TabletDeck",Heading=Dil.C("TabletDeck kapansın mı?","Close TabletDeck?"),Buttons={arka,kapat,TaskDialogButton.Cancel},DefaultButton=arka,AllowCancel=true,Verification=new(Dil.C("Seçimimi hatırla (Ayarlar'dan değişir)","Remember my choice (change it in Settings)"))};
  var b=TaskDialog.ShowDialog(this,sayfa);var s=b==arka?"background":b==kapat?"quit":null;
  if(s!=null&&sayfa.Verification.Checked)_=Post("desktop-settings",new{closeAction=s});
  return s;
 }
 bool hintShown;
 void ShowTrayHint(){if(hintShown)return;hintShown=true;try{tray.ShowBalloonTip(4000,Dil.C("TabletDeck arka planda çalışıyor","TabletDeck is running in the background"),Dil.C("Açmak için simgeye tıkla. Tamamen kapatmak için simgeye sağ tıkla → Tamamen kapat.","Click the icon to open. To quit, right-click the icon → Quit completely."),ToolTipIcon.Info);}catch{}}
 async Task QuitApplication(){if(closing)return;closing=true;timer.Stop();await Post("quit",new{});ExitApp();}
 void ShowPanel(){wantsVisible=true;Opacity=1;ShowInTaskbar=true;Resume();Show();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();SaveStatus();}
 void HidePanel(){wantsVisible=false;Hide();ShowInTaskbar=false;_=Suspend();SaveStatus();}
 void Resume(){if(initialized){web.CoreWebView2.Resume();web.CoreWebView2.PostWebMessageAsJson("{\"action\":\"hostVisibility\",\"visible\":true}");}SaveStatus();}
 async Task Suspend(){if(!initialized)return;try{web.CoreWebView2.PostWebMessageAsJson("{\"action\":\"hostVisibility\",\"visible\":false}");await web.CoreWebView2.TrySuspendAsync();SaveStatus();}catch{}}
 void Tick(){
  try{if(Process.GetProcessById(parent).HasExited){ExitApp();return;}}catch{ExitApp();return;}
  try{using var data=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"desktop-control.json")));long next=data.RootElement.GetProperty("sequence").GetInt64();if(next>sequence){bool acilis=sequence==0&&wantsVisible;sequence=next;if(data.RootElement.GetProperty("hide").GetBoolean())HidePanel();else{if(!acilis)ShowPanel();/* pencere zaten açık başladı: 2 sn sonra odağı yeniden alma */if(data.RootElement.TryGetProperty("view",out var view)&&view.ValueKind==JsonValueKind.String){pendingView=view.GetString();SendView();}}}}catch{}
 }
 void SaveStatus(string? error=null){if(error!=null)lastError=error;try{var data=new{updated=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,pid=Environment.ProcessId,native=true,initialized,panelReady,hidden=!wantsVisible,suspended=initialized&&web.CoreWebView2.IsSuspended,error=lastError};string p=Path.Combine(folder,"desktop-status.json");File.WriteAllText(p+".tmp",JsonSerializer.Serialize(data));File.Move(p+".tmp",p,true);}catch{}}
 // Başlık çubuğu: Windows açık temadayken de panelin temasıyla aynı renk (Windows 11: çubuk/yazı rengi; Windows 10: koyu/açık mod).
 [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
 void TitleBar(JsonElement m){
  bool dark=!m.TryGetProperty("dark",out var d)||d.ValueKind!=JsonValueKind.False;
  var bg=Hex(m.TryGetProperty("bg",out var b)?b.GetString():null)??(dark?Color.FromArgb(15,18,23):Color.White);
  var fg=Hex(m.TryGetProperty("text",out var t)?t.GetString():null)??(dark?Color.White:Color.Black);
  SetTitleBar(dark,bg,fg);
 }
 void SetTitleBar(bool dark,Color bg,Color fg){
  try{
   int on=dark?1:0;DwmSetWindowAttribute(Handle,20,ref on,4);           // DWMWA_USE_IMMERSIVE_DARK_MODE
   int cap=bg.R|bg.G<<8|bg.B<<16;DwmSetWindowAttribute(Handle,35,ref cap,4);   // DWMWA_CAPTION_COLOR (COLORREF)
   int txt=fg.R|fg.G<<8|fg.B<<16;DwmSetWindowAttribute(Handle,36,ref txt,4);   // DWMWA_TEXT_COLOR
   BackColor=bg;web.DefaultBackgroundColor=bg;
  }catch{}
 }
 static Color? Hex(string? s){
  s=(s??"").Trim().TrimStart('#');if(s.Length==3)s=string.Concat(s.Select(c=>$"{c}{c}"));if(s.Length==8)s=s[..6];
  return s.Length==6&&int.TryParse(s,System.Globalization.NumberStyles.HexNumber,null,out int v)?Color.FromArgb((v>>16)&255,(v>>8)&255,v&255):null;
 }
 void ExitApp(){exiting=true;timer.Stop();tray.Visible=false;web.Dispose();Close();}
 protected override void Dispose(bool disposing){if(disposing){timer.Dispose();tray.Dispose();web.Dispose();http.Dispose();}base.Dispose(disposing);}
}
