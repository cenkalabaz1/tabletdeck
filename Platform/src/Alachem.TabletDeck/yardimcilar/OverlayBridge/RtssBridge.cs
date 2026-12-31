using System.IO.MemoryMappedFiles;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Globalization;

// Protocol: installed RTSS SDK/Include/RTSSSharedMemory.h, v2.x.
// Only claim our own non-primary slot; never modify another OSD client's data.
sealed class RtssBridge : IDisposable {
 MemoryMappedFile? mapping; MemoryMappedViewAccessor? view;
 readonly string mappingName;
 string lastError="RTSS çalışmıyor";
 public RtssBridge(string name="RTSSSharedMemoryV2"){mappingName=name;}
 const string Owner="TabletDeck";
 bool Open(){
  if(view!=null)return true;
  try{mapping=MemoryMappedFile.OpenExisting(mappingName,MemoryMappedFileRights.ReadWrite);view=mapping.CreateViewAccessor();return true;}catch(Exception error){lastError=error is UnauthorizedAccessException?"RTSS paylaşımlı bellek erişim izni yok":"RTSS çalışmıyor";Dispose();return false;}
 }
 bool Range(long offset,long size)=>view!=null&&offset>=0&&size>=0&&offset<=view.Capacity-size;
 public bool Update(string text,int pid,string output){
  if(!Open()){
   try{File.WriteAllText(output,JsonSerializer.Serialize(new{updated=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,available=false,applications=Array.Empty<object>(),reason=lastError}));}catch{}
   return false;
  }
  try{
   if(!Range(0,40)||view!.ReadUInt32(0)!=0x52545353||view.ReadUInt32(4)<0x20000){Dispose();return false;}
   uint version=view.ReadUInt32(4),stride=view.ReadUInt32(20),offset=view.ReadUInt32(24),count=view.ReadUInt32(28);
   if(count>256||stride<512||stride>1048576||!Range(offset,(long)stride*count))return false;
   bool locked=false;
   unsafe{
    byte* pointer=null;view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
    try{
     pointer+=view.PointerOffset;
     if(version>=0x2000e){
      ref int busy=ref *(int*)(pointer+36);int old=Volatile.Read(ref busy);
      if((old&1)!=0||Interlocked.CompareExchange(ref busy,old|1,old)!=old)return false;
      locked=true;
     }
     try{
      long slot=-1;
      for(int pass=0;pass<2&&slot<0;pass++)for(uint i=1;i<count;i++){
       long position=offset+i*(long)stride;var bytes=new byte[256];view.ReadArray(position+256,bytes,0,256);
       string owner=Encoding.ASCII.GetString(bytes).Split('\0')[0];
       if(owner==Owner||(pass==1&&owner.Length==0&&text.Length>0)){slot=position;break;}
      }
      if(slot>=0){
       if(text.Length>0){
        byte[] owner=Encoding.ASCII.GetBytes(Owner+'\0');view.WriteArray(slot+256,owner,0,owner.Length);
       }
       long textOffset=version>=0x20014&&stride>=299520?266752:version>=0x20007&&stride>=4608?512:0;
       int capacity=textOffset==266752?32768:textOffset==512?4096:256;
       string plain=text.Replace('ı','i').Replace('İ','I').Replace('°',' ').Replace('—','-');
       plain=new string(plain.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark).ToArray());
       byte[] data=Encoding.ASCII.GetBytes(plain);
       int length=Math.Min(data.Length,capacity-1);view.WriteArray(slot+textOffset,data,0,length);view.Write(slot+textOffset+length,(byte)0);
       if(text.Length==0){var owner=new byte[256];view.WriteArray(slot+256,owner,0,256);}
       Interlocked.Increment(ref *(int*)(pointer+32));
      }
     }finally{if(locked)Interlocked.And(ref *(int*)(pointer+36),~1);}
    }finally{view.SafeMemoryMappedViewHandle.ReleasePointer();}
   }
   var applications=new List<object>();uint appStride=view.ReadUInt32(8),appOffset=view.ReadUInt32(12),appCount=view.ReadUInt32(16);
   if(pid>0&&appStride>=284&&appCount<=4096&&Range(appOffset,(long)appStride*appCount))for(uint i=0;i<appCount;i++){
    long entry=appOffset+i*(long)appStride;if(view.ReadUInt32(entry)!=(uint)pid||pid<=0)continue;
    uint t0=view.ReadUInt32(entry+268),t1=view.ReadUInt32(entry+272),frames=view.ReadUInt32(entry+276),microseconds=view.ReadUInt32(entry+280);
    uint age=unchecked((uint)Environment.TickCount-t1),elapsed=unchecked(t1-t0);
    if(age>5000||t0==0||elapsed==0||elapsed>10000||frames==0)continue;
    double fps=1000d*frames/elapsed;if(fps<=0||fps>10000)continue;
    byte[] name=new byte[260];view.ReadArray(entry+4,name,0,260);
    double? low=null,low01=null;
    if(version>=0x2000d&&appStride>=9184){uint l=view.ReadUInt32(entry+9176),l01=view.ReadUInt32(entry+9180);if(l>0)low=l/10d;if(l01>0)low01=l01/10d;}
    applications.Add(new{pid,name=Encoding.ASCII.GetString(name).Split('\0')[0],fps,frameTime=microseconds>0?microseconds/1000d:1000d/fps,fpsLow=low,fpsLow01=low01});
   }
   // TabletDeck dosyayı okurken yazma reddedilir; RTSS bağlantısı bunun için bırakılmaz, sonraki turda yazılır.
   try{string temp=output+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(new{updated=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,available=true,applications,source="RTSS"}));File.Move(temp,output,true);}catch(Exception error)when(error is IOException or UnauthorizedAccessException){}
   return applications.Count>0;
  }catch{Dispose();return false;}
 }
 public void Dispose(){view?.Dispose();view=null;mapping?.Dispose();mapping=null;}
}
