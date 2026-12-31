using System.Diagnostics;
using System.IO;
using System.Text.Json;

// Headless RTSS client. No desktop window, graphics hook or second FPS capture.
class OverlayProgram {
 [STAThread] static void Main(string[] args){
  if(args.Length!=2||!int.TryParse(args[0],out int parent))return;
  string file=Path.GetFullPath(args[1]),folder=Path.GetDirectoryName(file)!;
  if(Path.GetFileName(file)!="overlay-live.json"||new DirectoryInfo(folder).Name!="Veriler")return;
  string rtssFile=Path.Combine(folder,"rtss-live.json"),statusFile=Path.Combine(folder,"overlay-status.json");
  using var rtss=new RtssBridge();
  try{
   while(true){
    try{if(Process.GetProcessById(parent).HasExited)break;}catch{break;}
    int pid=0;
    try{
     using var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
     using var doc=JsonDocument.Parse(input);var data=doc.RootElement;
     if(data.TryGetProperty("bridgeEnabled",out var bridge)&&!bridge.GetBoolean())break;
     try{
      using var game=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"game-state.json")));
      if(game.RootElement.GetProperty("active").GetBoolean())pid=game.RootElement.GetProperty("game").GetProperty("pid").GetInt32();
     }catch{}
     bool fresh=DateTimeOffset.UtcNow.ToUnixTimeSeconds()-data.GetProperty("updated").GetDouble()<8;
     bool enabled=fresh&&pid>0&&data.GetProperty("settings").GetProperty("enabled").GetBoolean();
     string text=enabled?RtssStyle.Format(data.GetProperty("settings"),data.GetProperty("rows")):"";
     bool fpsEnabled=!data.TryGetProperty("fpsEnabled",out var fps)||fps.GetBoolean();
     bool live=rtss.Update(text,fpsEnabled?pid:0,rtssFile);
     File.WriteAllText(statusFile,JsonSerializer.Serialize(new{updated=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),visible=enabled&&live,renderer="RTSS"}));
    }catch(IOException){}catch(Exception error){try{File.WriteAllText(Path.Combine(folder,"overlay-error.log"),error.ToString());}catch{}}
    Thread.Sleep(pid>0?1000:3000);
   }
  }finally{rtss.Update("",0,rtssFile);}
 }
}
