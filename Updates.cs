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
[assembly:System.Reflection.AssemblyVersion("0.3.3.0")]

partial class Desk {
 const string Repo="buffmort/mechanics-lab";
 const string Mirror="aazazelaaaa/mechanics-laboratory";
 const string Package="MechanicsLab-Windows.zip";
 static readonly Version LocalVersion=new Version(Application.ProductVersion);
 bool checking,installed;
 public class ReleaseInfo {
  public string tag_name {get;set;}
  public string body {get;set;}
  public bool prerelease {get;set;}
  public bool draft {get;set;}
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
 static ReleaseInfo Latest(bool gitee=false){
  if(gitee){
   var json=Fetch("https://gitee.com/api/v5/repos/"+Mirror+"/releases",2000000);
   var list=new JavaScriptSerializer().Deserialize<ReleaseInfo[]>(System.Text.Encoding.UTF8.GetString(json));
   return list.Where(x=>!x.draft&&!x.prerelease&&ValidTag(x.tag_name))
    .OrderByDescending(x=>ParseTag(x.tag_name)).FirstOrDefault();
  }
  var data=Fetch("https://api.github.com/repos/"+Repo+"/releases/latest",2000000);
  return new JavaScriptSerializer().Deserialize<ReleaseInfo>(System.Text.Encoding.UTF8.GetString(data));
 }
 static string Digest(byte[] data){
  using(var sha=SHA256.Create())return "sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
 }
 static void Install(byte[] data,string digest,string target,Version expected){
  if(Digest(data)!=digest)throw new InvalidDataException("更新包校验失败");
  string stage=target+"."+Guid.NewGuid().ToString("N")+".tmp";
  string backup=target+".previous.bak";
  try{
   using(var zip=new ZipArchive(new MemoryStream(data),ZipArchiveMode.Read)){
    var entry=zip.Entries.Single(e=>e.FullName=="力学实验室.exe");
    if(entry.Length>50000000)throw new InvalidDataException("程序文件过大");
    using(var input=entry.Open())
    using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
   }
   var info=System.Reflection.AssemblyName.GetAssemblyName(stage);
   if(info.Name!="力学实验室"||info.Version!=expected)throw new InvalidDataException("程序版本与发布标签不一致");
   if(File.Exists(backup))File.Delete(backup);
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
 static bool ValidTag(string tag){
  Version v;
  return !string.IsNullOrEmpty(tag)&&Version.TryParse(tag.TrimStart('v'),out v)&&v.Build>=0;
 }
 static string Checksum(ReleaseInfo release,bool gitee){
  var asset=(release.assets??new Asset[0]).FirstOrDefault(a=>a.name==Package);
  if(asset!=null&&!string.IsNullOrEmpty(asset.digest))return asset.digest.ToLowerInvariant();
  if(gitee){
   var match=System.Text.RegularExpressions.Regex.Match(release.body??"",
    @"(?im)^\s*SHA-?256\s*[:：]\s*([a-f0-9]{64})\s*$");
   if(match.Success)return "sha256:"+match.Groups[1].Value.ToLowerInvariant();
  }
  throw new InvalidDataException("发行版缺少更新包校验值，已取消安装。");
 }
 Form SourceDialog(string status){
  var dialog=new Form{Text="力学实验室 · 软件更新",ClientSize=new Size(428,166),
   FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
   ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false,Font=Font,BackColor=paper,ForeColor=ink};
  dialog.Controls.Add(new Label{Text="请选择更新来源",Bounds=new Rectangle(20,16,220,28)});
  dialog.Controls.Add(new Label{Text="当前 v"+LocalVersion.ToString(3),Bounds=new Rectangle(280,16,130,28),TextAlign=ContentAlignment.TopRight});
  dialog.Controls.Add(new Label{Text=status,Bounds=new Rectangle(20,50,390,50)});
  var labels=new[]{"Gitee 更新","GitHub 更新","暂不更新"};
  for(int i=0;i<3;i++){
   var button=new Button{Text=labels[i],FlatStyle=FlatStyle.Flat,Bounds=new Rectangle(20+i*133,108,120,38),
    DialogResult=new[]{DialogResult.Yes,DialogResult.No,DialogResult.Cancel}[i]};
   dialog.Controls.Add(button);
   if(i==2)dialog.CancelButton=button;
  }
  return dialog;
 }
 static ReleaseInfo Probe(bool mirror){
  try{
   var item=Latest(mirror);
   if(item==null||item.draft||item.prerelease||!ValidTag(item.tag_name)||ParseTag(item.tag_name)<=LocalVersion)return null;
   if(!System.Text.RegularExpressions.Regex.IsMatch(Checksum(item,mirror),"^sha256:[a-f0-9]{64}$"))return null;
   return item;
  }catch(Exception){return null;}
 }
 async void CheckUpdate(bool manual){
  if(checking||installed){
   if(manual)MessageBox.Show(this,installed?"更新已安装，重新打开程序即可生效。":"正在检查或下载更新。");
   return;
  }
  checking=true;
  string status="请选择下载平台，安装前会再次询问。";
  try{
   ReleaseInfo[] found=null;
   if(!manual){
    found=await Task.WhenAll(Task.Run(()=>Probe(true)),Task.Run(()=>Probe(false)));
    if(found.All(x=>x==null))return;
    status="发现新版本，选择来源下载。";
   }
   while(!IsDisposed&&!Disposing){
    DialogResult choice;
    using(var dialog=SourceDialog(status)){
     if(found!=null){
      int i=0;
      foreach(var button in dialog.Controls.OfType<Button>().Take(2)){
       var item=found[i++];
       button.Enabled=item!=null;
       button.Text=button.Text.Replace(" 更新",item==null?" 暂无":" "+item.tag_name);
      }
     }
     choice=dialog.ShowDialog(this);
    }
    if(choice!=DialogResult.Yes&&choice!=DialogResult.No)return;
    bool gitee=choice==DialogResult.Yes;
    string source=gitee?"Gitee":"GitHub";
    try{
     var release=found==null?await Task.Run(()=>Latest(gitee)):found[gitee?0:1];
     if(IsDisposed||Disposing)return;
     if(release==null){status=source+" 暂无正式发行版，请选择其他来源。";continue;}
     var version=ParseTag(release.tag_name);
     if(version<=LocalVersion){
      MessageBox.Show(this,source+" 最新版为 "+release.tag_name+"，无需更新。");return;
     }
     var digest=Checksum(release,gitee);
     if(MessageBox.Show(this,"从 "+source+" 下载并安装 "+release.tag_name+" 吗？下次启动生效。","力学实验室更新",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
     string url=(gitee?"https://gitee.com/"+Mirror:"https://github.com/"+Repo)
      +"/releases/download/"+Uri.EscapeDataString(release.tag_name)+"/"+Package;
     var bytes=await Task.Run(()=>Fetch(url,50000000));
     if(IsDisposed||Disposing)return;
     Install(bytes,digest,Application.ExecutablePath,version);
     installed=true;
     MessageBox.Show(this,"更新已安装，下次启动生效。旧版已备份到程序目录。");
     return;
    }catch(Exception ex){status=source+" 更新未完成。"+ex.Message;}
   }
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
  Install(data,Digest(data),target,LocalVersion);
  if(Digest(File.ReadAllBytes(backup))!=Digest(File.ReadAllBytes(target))||Directory.GetFiles(".",Path.GetFileName(target)+".*.bak").Length!=1)throw new Exception("Backup rotation");
  File.Delete(target);File.Delete(backup);
  Console.WriteLine("Floor and local update OK");
  using(var dialog=SourceDialog("请选择来源")){
   if(dialog.Controls.OfType<Button>().Count()!=3||dialog.CancelButton==null)throw new Exception("Source selector");
  }
  if(Checksum(new ReleaseInfo{body="SHA256: "+Digest(data).Substring(7)},true)!=Digest(data))throw new Exception("Mirror digest");
  if(Environment.GetEnvironmentVariable("LAB_CHECK_RELEASE")=="1"){
   var mirror=Latest(true);Console.WriteLine("Gitee "+(mirror==null?"empty":mirror.tag_name));
   var release=Latest();
   Console.WriteLine(release.tag_name+" "+release.assets.Single(a=>a.name==Package).name);
  }
 }
}
