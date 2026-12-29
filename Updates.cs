using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
[assembly:System.Reflection.AssemblyVersion("0.3.1.0")]

partial class Desk {
 const string Repo="buffmort/mechanics-lab";
 const string Package="MechanicsLab-Windows.zip";
 static readonly Version LocalVersion=new Version(Application.ProductVersion);
 bool checking,installed;
 public class ReleaseInfo {
  public string tag_name {get;set;}
  public Asset[] assets {get;set;}
 }
 public class Asset {
  public string name {get;set;}
  public string digest {get;set;}
 }
 static byte[] Fetch(string url,int limit){
  ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
  var request=(HttpWebRequest)WebRequest.Create(url);
  request.UserAgent="MechanicsLab/"+LocalVersion;
  request.Timeout=request.ReadWriteTimeout=15000;
  using(var response=request.GetResponse())
  using(var input=response.GetResponseStream())
  using(var output=new MemoryStream()){
   var buffer=new byte[16384];int count;
   while((count=input.Read(buffer,0,buffer.Length))>0){
    if(output.Length+count>limit)throw new InvalidDataException("下载文件过大");
    output.Write(buffer,0,count);
   }
   return output.ToArray();
  }
 }
 static ReleaseInfo Latest(){
  var data=Fetch("https://api.github.com/repos/"+Repo+"/releases/latest",2000000);
  return new JavaScriptSerializer().Deserialize<ReleaseInfo>(System.Text.Encoding.UTF8.GetString(data));
 }
 static string Digest(byte[] data){
  using(var sha=SHA256.Create())return "sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
 }
 static void Install(byte[] data,string digest,string target,Version expected){
  if(Digest(data)!=digest)throw new InvalidDataException("更新包校验失败");
  string stage=target+"."+Guid.NewGuid().ToString("N")+".tmp";
  string backup=target+"."+Guid.NewGuid().ToString("N")+".bak";
  try{
   using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
    var entry=zip.Entries.Single(e=>e.FullName=="力学实验室.exe");
    if(entry.Length>50000000)throw new InvalidDataException("程序文件过大");
    using(var input=entry.Open())
    using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
   }
   var info=System.Reflection.AssemblyName.GetAssemblyName(stage);
   if(info.Name!="力学实验室"||info.Version!=expected)throw new InvalidDataException("程序版本与发布标签不一致");
   File.Move(target,backup);
   try{File.Move(stage,target);}
   catch{File.Move(backup,target);throw;}
  }finally{if(File.Exists(stage))File.Delete(stage);}
 }
 static Version ParseTag(string tag){
  Version v;
  if(!Version.TryParse(tag.TrimStart('v'),out v)||v.Build<0)throw new InvalidDataException("版本号格式错误");
  return new Version(v.Major,v.Minor,v.Build,Math.Max(0,v.Revision));
 }
 async void CheckUpdate(bool manual){
  if(checking||installed){
   if(manual)MessageBox.Show(this,installed?"更新已安装，重新打开程序即可生效。":"正在检查或下载更新。");
   return;
  }
  checking=true;
  bool downloading=false;
  try{
   var release=await Task.Run(()=>Latest());
   if(IsDisposed||Disposing)return;
   var version=ParseTag(release.tag_name);
   if(version<=LocalVersion){
    if(manual)MessageBox.Show(this,"当前版本 v"+LocalVersion.ToString(3)+"，暂无更新。");
    return;
   }
   var asset=release.assets.Single(a=>a.name==Package);
   if(MessageBox.Show(this,"发现 "+release.tag_name+"，现在下载并安装吗？下次启动生效。","力学实验室更新",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   downloading=true;
   var url="https://github.com/"+Repo+"/releases/download/"+Uri.EscapeDataString(release.tag_name)+"/"+Package;
   var bytes=await Task.Run(()=>Fetch(url,50000000));
   if(IsDisposed||Disposing)return;
   Install(bytes,asset.digest,Application.ExecutablePath,version);
   installed=true;
   MessageBox.Show(this,"更新已安装，下次启动生效。旧版已备份到程序目录。");
  }catch(Exception ex){
   if(!IsDisposed&&(manual||downloading))MessageBox.Show(this,"更新未完成，请稍后重试。\n"+ex.Message);
  }finally{checking=false;}
 }
 void CheckExtras(){
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();b=null;r=null;
  manualZoom=true;zoom=1;tx=ty=0;
  tools[12].PerformClick();
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,620,350,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,300,480,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,300,480,0));
  var floor=rails.Single();
  MoveJoint(floor.B,new PointF(640,420));
  if(!floor.Floor||floor.Angle!=0||floor.B.X!=640||panel.Controls.OfType<NumericUpDown>().ElementAt(2).Enabled)
   throw new Exception("Horizontal floor");
  if(ParseTag("v0.2.0")>=ParseTag("v0.3.1")||ParseTag("v0.3.1")!=new Version(0,3,1,0))throw new Exception("Versions");
  tools[13].PerformClick();
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,250,500,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,850,500,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,850,500,0));
  var belt=r;
  if(!belt.Belt||belt.Speed!=2)throw new Exception("Belt tool");
  panel.Controls.OfType<NumericUpDown>().Last().Value=-2;
  Place(belt,400);
  CompareWorker(1000);
  if(b.P.V!=-2||b.P.Read().Friction!=0||Math.Abs(b.P.X-(-2+2/2.94))>1e-7)throw new Exception("Belt sync");
  Tick(2400);
  if(!b.Air||b.VX!=-2)throw new Exception("Belt exit");
  var p=new Track{Angle=10,V=2,SurfaceSpeed=2};
  p.Step(.5);
  if(p.X!=1||p.Read().Friction<=0)throw new Exception("Inclined belt");
  p.Angle=45;p.Step(.2);
  if(p.V>=2)throw new Exception("Belt slip");
  Console.WriteLine("Conveyor OK");
  var target=Path.GetFullPath("update-test-"+Guid.NewGuid().ToString("N")+".exe");
  byte[] data;
  using(var stream=new MemoryStream()){
   using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))
   using(var output=zip.CreateEntry("力学实验室.exe").Open())
   using(var input=File.OpenRead("力学实验室.exe"))input.CopyTo(output);
   data=stream.ToArray();
  }
  File.WriteAllText(target,"old");
  try{Install(data,"bad",target,LocalVersion);throw new Exception("Invalid checksum accepted");}
  catch(InvalidDataException){}
  Install(data,Digest(data),target,LocalVersion);
  var backup=Directory.GetFiles(".",Path.GetFileName(target)+".*.bak").Single();
  if(File.ReadAllText(backup)!="old"||Digest(File.ReadAllBytes(target))!=Digest(File.ReadAllBytes("力学实验室.exe")))throw new Exception("Update");
  File.Delete(target);File.Delete(backup);
  Console.WriteLine("Floor and local update OK");
  if(Environment.GetEnvironmentVariable("LAB_CHECK_RELEASE")=="1"){
   var release=Latest();
   Console.WriteLine(release.tag_name+" "+release.assets.Single(a=>a.name==Package).name);
  }
 }
}
