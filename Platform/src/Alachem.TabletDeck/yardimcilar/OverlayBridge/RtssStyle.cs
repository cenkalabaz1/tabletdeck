using System.Text.Json;

// Only documented RTSS text markup. No game hooks or independent renderer.
static class RtssStyle {
 static string Clean(string value)=>value.Replace(" %","%").Replace(" MHz","MHz").Replace(" °C","C").Replace(" W","W").Replace(" ms","ms").Replace(" GB","GB").Replace(" V","V");
 static string Group(string key)=>key is "fps" or "frameTime" or "fpsLow" or "fpsLow01" or "latency"?"game":key.StartsWith("cpu")?"cpu":key is "ram" or "ramUsed"?"ram":"gpu";
 static string Short(JsonElement row){
  string key=row.GetProperty("key").GetString()!,value=Clean(row.GetProperty("value").GetString()!);
  if(row.TryGetProperty("customLabel",out var custom)&&custom.GetBoolean())return row.GetProperty("label").GetString()+" "+value;
  return (key switch{"fps"=>"FPS ","fpsLow"=>"1% ","fpsLow01"=>"0.1% ","memoryClock"=>"VRAM ","vramUsed"=>"VRAM ","gpuVoltage"=>"V ","fanPercent"=>"Fan ","ram"=>"RAM ","ramUsed"=>"RAM ","latency"=>"LAT ",_=>""})+value;
 }
 public static string Format(JsonElement settings,JsonElement rows){
  int corner=settings.GetProperty("corner").GetString() switch{"top-center"=>1,"top-right"=>2,"bottom-left"=>6,"bottom-center"=>7,"bottom-right"=>8,_=>0};
  int scale=(int)Math.Round(settings.GetProperty("size").GetInt32()/18d*100);
  int alpha=(int)Math.Round(settings.GetProperty("opacity").GetInt32()*255d/100);
  string color=settings.GetProperty("color").GetString()!.TrimStart('#'),background=settings.TryGetProperty("background",out var bg)?bg.GetString()!.TrimStart('#'):"0F1116";
  int x=settings.TryGetProperty("marginX",out var mx)?mx.GetInt32():10,y=settings.TryGetProperty("marginY",out var my)?my.GetInt32():8;
  string layout=settings.TryGetProperty("layout",out var mode)?mode.GetString()!:"detailed";
  var all=rows.EnumerateArray().ToList();
  string text=string.Join("\n",all.Select(row=>row.GetProperty("label").GetString()+"  "+row.GetProperty("value").GetString()));
  if(layout=="strip"){
   int wrap=settings.TryGetProperty("wrap",out var n)?n.GetInt32():0;
   var values=all.Select(r=>r.GetProperty("label").GetString()+" "+Clean(r.GetProperty("value").GetString()!)).ToArray();
   text=wrap>0?string.Join("\n",values.Chunk(wrap).Select(line=>string.Join("  |  ",line))):string.Join("  |  ",values);
  }else if(layout=="compact"){
   var lines=new List<string>();
   foreach(var group in all.Where(r=>r.TryGetProperty("key",out _)).GroupBy(r=>Group(r.GetProperty("key").GetString()!))){
    string prefix=group.Key is "gpu"?"GPU  ":group.Key is "cpu"?"CPU  ":"";
    string line=prefix+string.Join("  |  ",group.Select(Short));
    if(group.Key=="ram"&&lines.Count>0&&lines[^1].StartsWith("CPU  "))lines[^1]+="  |  "+line;else lines.Add(line);
   }
   if(lines.Count>0)text=string.Join("\n",lines);
  }
  return $"<P{corner}><M={x},{y},{x},{y}><S={scale}><C={alpha:X2}{background}><B=0,0>\b<C=FF{color}>"+text+"<S><C>";
 }
}
