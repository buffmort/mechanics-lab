using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.Drawing.Drawing2D;

class Rail {
 public Rail Fork(){return (Rail)MemberwiseClone();}
 public PointF A,B;
 public bool Wall,Floor,Belt;
 public double Speed,Phase;
 public double S=.4,D=.3,E=.5;
 public float L {get{return (float)Math.Sqrt(Math.Pow(B.X-A.X,2)+Math.Pow(B.Y-A.Y,2));}}
 public double Angle {get{return Math.Atan2(A.Y-B.Y,B.X-A.X)*180/Math.PI;}}
 public PointF At(double x,double y=0){
  return new PointF((float)(A.X+((B.X-A.X)*x+(B.Y-A.Y)*y)/L),(float)(A.Y+((B.Y-A.Y)*x-(B.X-A.X)*y)/L));
 }
 public float Along(PointF p){return ((p.X-A.X)*(B.X-A.X)+(p.Y-A.Y)*(B.Y-A.Y))/L;}
}
class Block {
 public List<PointF> Trail=new List<PointF>();
 public int TrailSteps,TrailRevision;
 public Block Fork(){
  var copy=(Block)MemberwiseClone();
  copy.P=P.Fork();
  copy.Trail=new List<PointF>(Trail);
  return copy;
 }
 public void ClearTrail(){Trail.Clear();TrailSteps=0;TrailRevision++;}
 public Rail R,Start;
 public Track P=new Track();
 public double Origin,Initial;
 public bool Air,StartAir;
 public PointF AirStart;
 public PointF Flight;
 public double VX,VY;
 public double LinkX,LinkY;
 public double E=.5;
 public double Radius;
 public bool Ball {get{return Radius>0;}}
 public double Height {get{return Ball?Radius:17;}}
 public string Name {get{return Ball?"小球":"物块";}}
 public PointF Center {get{return Air?Flight:R.At(Pos,Height);}}
 public double Extent(double x,double y){
  if(Ball)return Radius;
  double angle=Air?0:R.Angle*Math.PI/180;
  return 20*Math.Abs(x*Math.Cos(angle)-y*Math.Sin(angle))
       +17*Math.Abs(x*Math.Sin(angle)+y*Math.Cos(angle));
 }
 public double Spacing(Block other){
  if(Ball&&other.Ball)return 2*Math.Sqrt(Radius*other.Radius);
  return (Ball?Radius:20)+(other.Ball?other.Radius:20);
 }
 public double Pos{get{return Origin+P.X*80;}}
 public double? SurfaceMu;
 public void Bind(){P.SurfaceSpeed=R.Speed;P.Angle=R.Angle;P.Static=SurfaceMu??R.S;P.Kinetic=SurfaceMu??R.D;}
 public void Reset(){ClearTrail();LinkX=LinkY=P.LinkAlong=P.LinkNormal=0;Air=StartAir;R=Start;Origin=Initial;Bind();P.Reset();if(Air){Flight=AirStart;VX=P.V0;VY=0;}}
}
partial class Desk:Form{
 List<Rail> rails=new List<Rail>();
 List<Block> blocks=new List<Block>();
 List<Connection> connections=new List<Connection>();
 Connection selectedLink;
 LinkEnd pendingEnd,dragAnchor,selectedPoint,pendingWheel;
 List<LinkEnd> points=new List<LinkEnd>();
 Rail jointRail;
 PointF jointPoint;
 bool analysis;
 double axisAngle;
 int forceIndex,forceOffset;
 Block forceBody;
 string chosenForce;
 Connection chosenConnection;

 Rail r;Block b;
 Color paper=Color.FromArgb(249,242,217),ink=Color.FromArgb(48,45,36),red=Color.FromArgb(157,57,38);
 Timer timer=new Timer{Interval=16};
 int mode,drag;
 PointF down,now,oldA,oldB;
 Button[] tools=new Button[14];
 Button[] groups=new Button[3];
 bool[] expanded={true,true,true};
 bool wide=true;
 int CanvasLeft {get{return wide?158:62;}}
 Button toggleTools;
 readonly string[] toolNames={"选择","画平面","放物块","弹簧","细绳","轻杆","定点","定滑轮","拼接","外力","画墙","放小球","画地板","传送带"};
 readonly int[][] categories={new[]{1,12,13,10,2,11,9,8},new[]{3,4,5},new[]{6,7}};
 void LayoutTools(){
  int y=169;
  toggleTools.Text=wide?"收起工具  ‹":"›";
  toggleTools.Width=CanvasLeft-36;
  tools[0].SetBounds(18,y,CanvasLeft-36,34);
  y+=45;
  for(int i=0;i<groups.Length;i++){
   groups[i].Visible=wide;
   groups[i].Text=(expanded[i]?"▾  ":"▸  ")+new[]{"场地与物块","连接元件","支点与滑轮"}[i];
   groups[i].SetBounds(18,y,120,32);
   if(wide)y+=36;
   foreach(int id in categories[i]){
    tools[id].Visible=wide&&expanded[i];
    tools[id].SetBounds(24,y,108,29);
    if(wide&&expanded[i])y+=30;
   }
   if(wide)y+=8;
  }
  Invalidate();
 }
 sealed class InspectorPanel:Panel {
  public InspectorPanel(){DoubleBuffered=true;}
 }
 readonly Panel panel=new InspectorPanel();
 readonly Dictionary<int,Font> sceneFonts=new Dictionary<int,Font>();
 readonly System.Diagnostics.Stopwatch elapsed=new System.Diagnostics.Stopwatch();
 protected override void Dispose(bool disposing){
  if(disposing){
   DropWorker();timer.Dispose();
   foreach(var font in sceneFonts.Values)font.Dispose();
   sceneFonts.Clear();
   var tile=BackgroundImage;
   BackgroundImage=null;
   if(tile!=null)tile.Dispose();
  }
  base.Dispose(disposing);
 }
 Label note=new Label();
 bool sync;
 double gravity=9.8;
 double simSpeed=1,stepCarry;
 CheckBox forceView=new CheckBox();
 CheckBox trailView=new CheckBox(),velocityView=new CheckBox();
 [STAThread] static void Main(string[] args){
  Application.EnableVisualStyles();
  if(!args.Contains("--check")){
   using(var intro=new Intro())intro.ShowDialog();
  }
  using(var d=new Desk()){
   if(args.Contains("--check")){
    try{d.Check();}catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}
   }else {d.Shown+=delegate{d.CheckUpdate(false);};Application.Run(d);}
  }
 }
 Button Btn(string s,int x,int w,Action act){
  var a=new Button{Text=s,Bounds=new Rectangle(x,62,w,34),FlatStyle=FlatStyle.Flat,BackColor=paper,Cursor=Cursors.Hand};
  a.FlatAppearance.BorderColor=Color.Tan;a.Click+=delegate{act();};Controls.Add(a);return a;
 }
 public Desk(){
  Text="力学实验室   ·   自由搭建";DoubleBuffered=true;ResizeRedraw=true;
  Font=new Font("Microsoft YaHei UI",10);ForeColor=ink;BackColor=paper;
  MinimumSize=new Size(1100,830);ClientSize=new Size(1210,830);StartPosition=FormStartPosition.CenterScreen;
  var tile=new Bitmap(384,384);var rand=new Random(87);
  using(var g=Graphics.FromImage(tile))g.Clear(paper);
  for(int i=0;i<43000;i++){
   int n=rand.Next(-6,6);if(i<1650)n-=rand.Next(9,46);
   int x=rand.Next(383),y=rand.Next(384);
   var c=Color.FromArgb(249+n,242+n,217+n);
   tile.SetPixel(x,y,c);if(i<340)tile.SetPixel(x+1,y,c);
  }
  BackgroundImage=tile;BackgroundImageLayout=ImageLayout.Tile;
  toggleTools=Btn("",18,120,delegate{wide=!wide;LayoutTools();});
  toggleTools.Top=125;
  for(int i=0;i<tools.Length;i++){
   int k=i;tools[i]=Btn(toolNames[i],18,120,()=>Mode(k));
   tools[i].FlatAppearance.BorderSize=0;
  }
  for(int i=0;i<groups.Length;i++){
   int k=i;groups[i]=Btn("",18,120,delegate{expanded[k]=!expanded[k];LayoutTools();});
   groups[i].TextAlign=ContentAlignment.MiddleLeft;
   groups[i].BackColor=Color.FromArgb(238,227,197);
   groups[i].FlatAppearance.BorderSize=0;
  }
  LayoutTools();
  zoomOut=Btn("−",0,34,()=>ZoomBy(.8f,ZoomFocus()));
  zoomIn=Btn("＋",0,34,()=>ZoomBy(1.25f,ZoomFocus()));
  fit=Btn("适应画布",0,84,FitScene);
  foreach(var button in new[]{zoomOut,zoomIn,fit}){
   button.Anchor=AnchorStyles.Top|AnchorStyles.Right;
   button.Top=119;
   button.Height=30;
  }
  zoomOut.Left=ClientSize.Width-592;
  zoomIn.Left=ClientSize.Width-486;
  fit.Left=ClientSize.Width-444;
  Btn("删除",514,70,Delete);
  Btn("外力突变",682,106,ConfigureChange);
  Btn("清轨迹",796,82,ClearTrails);
  energyButton=Btn("能量",886,82,ShowEnergy);
  Btn("空白页",592,82,delegate{if(MessageBox.Show("清空本页所有物体？","空白页",MessageBoxButtons.OKCancel)==DialogResult.OK){rails.Clear();blocks.Clear();connections.Clear();points.Clear();pendingChange=null;stepCarry=0;FitCanvas();selectedPoint=null;selectedLink=null;pendingEnd=null;r=null;b=null;showComparison=false;ResetEnergy();Mode(1);Inspect();}});
  var run=Btn("开始",24,80,delegate{showComparison=false;Mode(0);elapsed.Restart();timer.Start();});
  run.BackColor=ink;run.ForeColor=paper;
  Btn("暂停",112,76,delegate{PausePhysics();Invalidate();});
  Btn("+ 1 ms",196,84,delegate{PausePhysics();SingleStep();});
  Btn("复位",288,76,ResetScene);
  Btn("实验 / 曲线",382,116,delegate{PausePhysics();new Lab().Show();});
  panel.BackColor=paper;panel.Location=new Point(ClientSize.Width-248,192);panel.Width=238;panel.Anchor=AnchorStyles.Top|AnchorStyles.Right;Controls.Add(panel);
  note.Location=new Point(25,ClientSize.Height-39);note.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;note.BackColor=paper;note.ForeColor=red;note.Size=new Size(960,26);Controls.Add(note);
  var speed=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,BackColor=paper,Width=100};
  speed.Items.AddRange(new object[]{"0.1×","0.25×","0.5×","1×","2×","4×"});speed.SelectedIndex=3;
  speed.SelectedIndexChanged+=delegate{simSpeed=new[]{.1,.25,.5,1,2,4}[speed.SelectedIndex];};
  speed.Location=new Point(680,22);Controls.Add(speed);
  var grav=new NumericUpDown{Minimum=0,Maximum=100,DecimalPlaces=2,Increment=.1m,Value=9.8m,Width=82,BackColor=paper};
  grav.Anchor=AnchorStyles.Top|AnchorStyles.Right;grav.Location=new Point(ClientSize.Width-110,22);
  grav.ValueChanged+=delegate{PausePhysics();gravity=(double)grav.Value;foreach(var o in blocks)o.P.G=gravity;UpdateContactForces();ResetEnergy();Invalidate();};
  Controls.Add(grav);
  forceView.Text="受力箭头";forceView.AutoSize=true;forceView.Location=new Point(810,23);forceView.CheckedChanged+=delegate{Invalidate();};Controls.Add(forceView);
  trailView.Text="轨迹";trailView.AutoSize=true;trailView.Location=new Point(438,23);
  velocityView.Text="速度箭头";velocityView.AutoSize=true;velocityView.Location=new Point(519,23);
  trailView.CheckedChanged+=delegate{ClearTrails();};
  velocityView.CheckedChanged+=delegate{Invalidate();};
  Controls.Add(trailView);Controls.Add(velocityView);
  Btn("检查更新",976,90,()=>CheckUpdate(true));
  timer.Tick+=delegate{PumpPhysics();};
  Mode(1);Inspect();
 }
 int NextSteps(){
   double ms=Math.Min(80,elapsed.Elapsed.TotalMilliseconds);
   elapsed.Restart();
   stepCarry+=ms*simSpeed;int steps=(int)stepCarry;stepCarry-=steps;return steps;
 }
 void ResetScene(){
  showComparison=false;
  pendingChange=null;
  stepCarry=0;
  PausePhysics();
  foreach(var rail in rails)rail.Phase=0;
  foreach(var o in blocks)o.Reset();
  foreach(var link in connections)link.Load=0;
  if(b!=null)r=b.Air?null:b.R;
  UpdateSpringForces();
  ResetEnergy();
  Inspect();
 }
 void ClearTrails(){
  DropWorker();
  foreach(var o in blocks)o.ClearTrail();
  Invalidate();
 }
 void DrawTrail(Graphics g,Block o){
  if(o.Trail.Count==0)return;
  var color=o.Ball&&blocks.IndexOf(o)%2==1?Color.FromArgb(193,95,26):Color.FromArgb(35,115,123);
  using(var pen=new Pen(Color.FromArgb(110,color),1.6f)){
   if(o.Trail.Count>1)g.DrawLines(pen,o.Trail.ToArray());
   g.DrawLine(pen,o.Trail.Last(),o.Center);
  }
  using(var brush=new SolidBrush(color))
   foreach(var point in o.Trail)g.FillEllipse(brush,point.X-3,point.Y-3,6,6);
 }
 void DrawVelocity(Graphics g,Block o){
  double angle=o.R.Angle*Math.PI/180;
  double vx=o.Air?o.VX:o.P.V*Math.Cos(angle);
  double vy=o.Air?o.VY:-o.P.V*Math.Sin(angle);
  double speed=Math.Sqrt(vx*vx+vy*vy);
  if(speed<.001)return;
  var center=o.Center;
  center.Y-=42;
  ForceArrow(g,center,vx,vy,Math.Min(18,125/speed),Color.Teal,"v "+N(speed)+" m/s");
 }
 void Mode(int i){
  CloseChangePanel();
  if(i!=0)showComparison=false;
  PausePhysics();mode=i;pendingEnd=pendingWheel=null;jointRail=null;
  for(int j=0;j<tools.Length;j++){tools[j].BackColor=i==j?red:paper;tools[j].ForeColor=i==j?paper:ink;}
  if(i==13){note.Text="拖出传送带，按 Shift 水平绘制。带速正值向右，负值向左。";Invalidate();return;}
  if(i==12){note.Text="拖出水平地板，θ 固定为 0°，可调整长度、摩擦和恢复系数。";Invalidate();return;}
  if(i==11){
   note.Text="点击空白处放小球，点击平面让小球贴着平面。右栏可调半径、质量和初速度。";
   Invalidate();return;
  }
  if(i==9){
   note.Text="从物块或小球拖出外力箭头，越长力越大。点击可输入 F 和 θ，F = 0 撤力。";
   Invalidate();return;
  }
  note.Text=new[]{"点平面改 μ、θ，拖端点调坡度。点物块改质量和外力，拖动物块设置起点。","按住拖出平面，靠近端点自动连接。按住 Shift 画水平线。","点击平面放置滑块，点击空白处放置自由落体物块。","弹簧：点墙和物块，自动水平连接，初始弹力为零。按住 Shift 点墙可自选固定点。","细绳：点击两个端点，只在绳拉直时传递拉力。","轻杆：点两个端点。物块中心或表面、墙、滑轮和空白处均可连接。","点击画布放置定点。","点击墙面或空白处安装滑轮。轻杆接轮心形成拉杆，细绳可绕轮。","依次点击两段平面的相对端点。","","上下拖动绘制竖直墙面。可在墙上安装滑轮或连接轻杆。"}[i];Invalidate();
 }
 void Place(Rail a,double x,double radius=0){
  r=a;b=new Block{Start=a,Radius=radius};
  b.Initial=SnapBlock(a,x,b);b.P.G=gravity;b.Reset();blocks.Add(b);
 }
 double SnapBlock(Rail rail,double pos,Block moving){
  foreach(var other in blocks){
   if(other==moving||other.Air||other.R!=rail)continue;
   double spacing=moving.Spacing(other);
   double touch=other.Pos+(pos<other.Pos?-spacing:spacing);
   if(touch>=0&&touch<=rail.L&&Math.Abs(pos-touch)<12/zoom)return touch;
  }
  return pos;
 }
 void PlaceAir(PointF center,double radius=0){
  var reference=new Rail{A=center,B=new PointF(center.X+80,center.Y),S=0,D=0};
  b=new Block{Start=reference,StartAir=true,AirStart=center,Radius=radius};b.P.G=gravity;b.Reset();blocks.Add(b);r=null;
 }
 void Delete(){
  PausePhysics();
  showComparison=false;
  if(selectedPoint!=null){
   connections.RemoveAll(c=>c.A==selectedPoint||c.B==selectedPoint||c.Wheel==selectedPoint);
   points.Remove(selectedPoint);selectedPoint=null;
  }else if(selectedLink!=null){connections.Remove(selectedLink);selectedLink=null;}
  else if(b!=null){connections.RemoveAll(c=>c.A.Body==b||c.B.Body==b);blocks.Remove(b);}
  else if(r!=null){
   points.RemoveAll(q=>q.Support==r);
   connections.RemoveAll(c=>c.A.Support==r||c.B.Support==r||c.Wheel!=null&&c.Wheel.Support==r);
   blocks.RemoveAll(o=>o.R==r||o.Start==r);rails.Remove(r);r=null;}
  connections.RemoveAll(c=>(c.A.Body!=null&&!blocks.Contains(c.A.Body))||(c.B.Body!=null&&!blocks.Contains(c.B.Body)));
  if(pendingChange!=null&&!blocks.Contains(pendingChange.Body))pendingChange=null;
  pendingEnd=pendingWheel=null;jointRail=null;
  b=null;UpdateSpringForces();ResetEnergy();Inspect();
 }
 Simulation Live(){return new Simulation(blocks,rails,connections);}
 void UpdateSpringForces(){Live().UpdateSpringForces();}
 void UpdateContactForces(){Live().UpdateContactForces();}
 void ResolveBlockCollisions(){Live().ResolveBlockCollisions();}
 int LimitSteps(int n){
  if(pendingChange!=null){
   if(!blocks.Contains(pendingChange.Body)||connections.Any(c=>c.Kind!=ConnectionKind.Spring)){
    pendingChange=null;
    note.Text="场景已改变，定时突变已取消。";
   }
   else{
    n=Math.Min(n,pendingChange.Remaining);
   }
  }
  return n;
 }
 void SingleStep(){
  var world=Simulation.Fork(this);
  int steps=LimitSteps(1);
  try{world.Advance(steps);}
  catch(ArithmeticException ex){note.Text=ex.Message;return;}
  FinishFrame(world,steps);
 }
 void Tick(int n){
  n=LimitSteps(n);
  var world=Live();
  world.Configure(this);
  world.Advance(n);
  FinishFrame(world,n);
 }
 void FinishFrame(Simulation world,int n){
  world.Publish(this);
  foreach(var rail in rails)if(rail.Belt)rail.Phase=(rail.Phase+rail.Speed*n*.08)%28;
  if(b!=null)r=b.Air?null:b.R;
  if(pendingChange!=null)pendingChange.Remaining-=n;
  RefreshAngles();
  Invalidate();
  if(pendingChange!=null&&pendingChange.Remaining==0)ApplyChange();
 }
 void RefreshAngles(){
  if(selectedLink==null)return;
  sync=true;
  foreach(var entry in angleFields){
   var value=(decimal)Math.Round(AngleOf(selectedLink,entry.Key),3);
   if(entry.Value.Value!=value)entry.Value.Value=value;
  }
  sync=false;
 }
 readonly Dictionary<LinkEnd,NumericUpDown> angleFields=new Dictionary<LinkEnd,NumericUpDown>();
 static PointF Pivot(Connection link,LinkEnd end){
  return link.Wheel!=null?link.Wheel.Point:(end==link.A?link.B.Point:link.A.Point);
 }
 double AngleOf(Connection link,LinkEnd end){
  var pivot=Pivot(link,end);
  return Math.Atan2(end.Point.X-pivot.X,end.Point.Y-pivot.Y)*180/Math.PI;
 }
 void SetAngle(Connection link,LinkEnd end,double degrees){
  var body=end.Body;
  var pivot=Pivot(link,end);
  double t=degrees*Math.PI/180;
  double dx=Math.Sin(t),dy=Math.Cos(t);
  double length=link.Kind==ConnectionKind.Rod?link.Length*80:Dist(pivot,end.Point);
  if(end.Free){
   end.Anchor=new PointF((float)(pivot.X+length*dx),(float)(pivot.Y+length*dy));
   return;
  }
  if(body==null)return;
  var center=body.Center;
  pivot=new PointF(pivot.X-(end.Point.X-center.X),pivot.Y-(end.Point.Y-center.Y));
  if(!body.Air){
   var rail=body.R;
   var start=rail.At(0,body.Height);
   double tx=(rail.B.X-rail.A.X)/rail.L,ty=(rail.B.Y-rail.A.Y)/rail.L;
   double cross=dx*ty-dy*tx;
   if(Math.Abs(cross)>1e-7)length=((start.X-pivot.X)*ty-(start.Y-pivot.Y)*tx)/cross;
   var target=new PointF((float)(pivot.X+length*dx),(float)(pivot.Y+length*dy));
   double pos=rail.Along(target);
   if(length<4||pos<0||pos>rail.L||Dist(rail.At(pos,body.Height),target)>.01||
      (link.Kind==ConnectionKind.Rod&&Math.Abs(length-80*link.Length)>.01)||
      (link.Kind==ConnectionKind.Rope&&length>80*link.Length+.01)){
    note.Text="该角度与轨道或元件长度不兼容，请调整支点或长度。";
    sync=true;angleFields[end].Value=(decimal)AngleOf(link,end);sync=false;
    return;
   }
   body.Start=rail;body.StartAir=false;body.Initial=pos;body.P.X0=0;
  }else{
   body.StartAir=true;
   body.AirStart=new PointF((float)(pivot.X+length*dx),(float)(pivot.Y+length*dy));
  }
  body.Reset();
  if(link.Kind==ConnectionKind.Rod&&body.Air){
   foreach(var other in connections.Where(c=>c!=link&&c.Kind==ConnectionKind.Rod)){
    var follower=other.A.Body==body?other.B.Body:other.B.Body==body?other.A.Body:null;
    if(follower==null||!follower.Air)continue;
    follower.AirStart=new PointF(follower.Center.X+body.Center.X-center.X,
                                 follower.Center.Y+body.Center.Y-center.Y);
    follower.Reset();
   }
  }
  foreach(var item in connections)if(item.Kind!=ConnectionKind.Spring)item.Load=0;
  UpdateSpringForces();
  note.Text="已设置初始角度，复位时恢复此位置。";
 }
 void AddAngle(Connection link,LinkEnd end,int y,string label){
  Field(label,y,AngleOf(link,end),-180,180,v=>SetAngle(link,end,v));
  angleFields[end]=panel.Controls.OfType<NumericUpDown>().Last();
 }
 void Field(string label,int y,double value,double min,double max,Action<double> set,bool displayOnly=false){
  panel.Controls.Add(new Label{Text=label,AutoSize=true,Location=new Point(0,y+3)});
  var box=new NumericUpDown{DecimalPlaces=3,Minimum=(decimal)min,Maximum=(decimal)max,Increment=label.StartsWith("μ")||label.StartsWith("恢复")?.05m:1,
   Value=(decimal)Math.Max(min,Math.Min(max,value)),BackColor=paper,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle};
  box.SetBounds(117,y,107,28);panel.Controls.Add(box);
  box.Enter+=delegate{box.Select(0,box.Text.Length);if(!displayOnly)PausePhysics();};
  box.ValueChanged+=delegate{if(!sync){if(!displayOnly)PausePhysics();set((double)box.Value);if(!displayOnly){UpdateSpringForces();UpdateContactForces();ResetEnergy();}Invalidate();}};
 }
 void Inspect(){
  CloseChangePanel();
  if(b==null||b!=comparisonBody)showComparison=false;
  if(b!=forceBody){
   forceBody=b;forceOffset=forceIndex=0;
   chosenForce=null;chosenConnection=null;
  }
  panel.SuspendLayout();
  sync=true;
  angleFields.Clear();
  while(panel.Controls.Count>0)panel.Controls[0].Dispose();
  if(selectedLink!=null){
   var link=selectedLink;
   Field(link.Kind==ConnectionKind.Spring?"原长 L₀ / m":"长度 L / m",0,link.Length,.05,100,v=>{
    if(link.Kind==ConnectionKind.Rod)SetRodLength(link,v);
    else link.Length=v;
    UpdateSpringForces();
   });
   if(link.Kind==ConnectionKind.Spring){
    Field("劲度 k / N·m⁻¹",40,link.K,0,1000,v=>{link.K=v;UpdateSpringForces();});
    Field("阻尼 c / N·s/m",80,link.Damping,0,100,v=>{link.Damping=v;UpdateSpringForces();});
   }
   if(link.Wheel!=null){
    AddAngle(link,link.A,40,"θ₁ / °");
    AddAngle(link,link.B,80,"θ₂ / °");
   }else if(link.B.Body!=null||link.B.Free)AddAngle(link,link.B,link.Kind==ConnectionKind.Spring?120:40,"角度 θ / °");
   else if(link.A.Body!=null||link.A.Free)AddAngle(link,link.A,link.Kind==ConnectionKind.Spring?120:40,"角度 θ / °");
   else panel.Controls.OfType<NumericUpDown>().First().Enabled=false;
  }else if(b!=null){
   var p=b.P;
   Field("质量 m / kg",0,p.Mass,.01,1000,v=>p.Mass=v);
   Field("外力 F / N",34,p.Force,-1000,1000,v=>p.Force=v);
   Field("初速 v₀ / m/s",68,p.V0,-100,100,v=>{p.V0=v;p.V=v;if(b.Air)b.VX=v;});
   Field("恢复系数 e",102,b.E,0,1,v=>b.E=v);
   Field("力角 θ / °",136,p.ForceAngle,-180,180,v=>p.ForceAngle=v);
   var independent=new CheckBox{Text="独立 μ",Checked=b.SurfaceMu.HasValue,AutoSize=true,Location=new Point(0,172)};
   panel.Controls.Add(independent);
   Field("",170,b.SurfaceMu??p.Kinetic,0,10,v=>{b.SurfaceMu=v;b.Bind();});
   var coefficient=panel.Controls.OfType<NumericUpDown>().Last();
   coefficient.Enabled=independent.Checked;
   independent.CheckedChanged+=delegate{
    PausePhysics();
    b.SurfaceMu=independent.Checked?(double?)coefficient.Value:null;
    b.Bind();coefficient.Enabled=independent.Checked;
    sync=true;coefficient.Value=(decimal)p.Kinetic;sync=false;
    UpdateContactForces();Invalidate();
   };
   int y=b.Ball?238:204;
   if(b.Ball)Field("半径 r / m",204,b.Radius/80,.1,.6,v=>{
    b.Radius=v*80;
    foreach(var link in connections.Where(c=>c.Kind==ConnectionKind.Rod)){
     foreach(var end in new[]{link.A,link.B})if(end.Body==b&&!end.Offset.IsEmpty){
      double factor=b.Radius/Dist(PointF.Empty,end.Offset);
      end.Offset=new PointF((float)(end.Offset.X*factor),(float)(end.Offset.Y*factor));
     }
    }
    UpdateSpringForces();
   });
   var check=new CheckBox{Text="受力分析",Checked=analysis,AutoSize=true,Location=new Point(0,y)};
   panel.Controls.Add(check);
   int basicCount=panel.Controls.Count;
   Action displayAxis=delegate{
    panel.SuspendLayout();
    while(panel.Controls.Count>basicCount)panel.Controls[basicCount].Dispose();
    if(analysis){
     Field("x 轴角度 / °",y+32,axisAngle,-360,360,v=>axisAngle=v,true);
     var angleInput=panel.Controls.OfType<NumericUpDown>().Last();
     var axis=new Button{Text="沿坡",Bounds=new Rectangle(146,y-4,78,30),FlatStyle=FlatStyle.Flat};
     axis.Click+=delegate{angleInput.Value=(decimal)(b.Air?0:b.R.Angle);};
     panel.Controls.Add(axis);
    }
    panel.ResumeLayout(false);
   };
   check.CheckedChanged+=delegate{
    analysis=check.Checked;
    displayAxis();
    SizeInspector();
    Invalidate();
   };
   displayAxis();
  }else if(r!=null&&r.Wall){
   Field("恢复系数 e",0,r.E,0,1,v=>r.E=v);
  }else if(r!=null){
   Field("μs   静摩擦",0,r.S,0,10,v=>{r.S=v;r.D=Math.Min(v,r.D);UpdateRail();});
   Field("μk   动摩擦",40,r.D,0,10,v=>{r.D=v;r.S=Math.Max(v,r.S);UpdateRail();});
   Field(r.Floor?"地板 θ / °":"坡角 θ / °",80,r.Angle,-90,90,v=>{
    if(r.Floor)return;
    double t=v*Math.PI/180;float len=r.L;
    MoveJoint(r.B,new PointF(r.A.X+len*(float)Math.Cos(t),r.A.Y-len*(float)Math.Sin(t)));UpdateRail();
   });
   if(r.Floor)panel.Controls.OfType<NumericUpDown>().Last().Enabled=false;
   Field("恢复系数 e",120,r.E,0,1,v=>r.E=v);
   if(r.Belt)Field("带速 / m/s",160,r.Speed,-100,100,v=>{r.Speed=v;UpdateRail();});
  }
  SizeInspector();
  panel.ResumeLayout(false);
  sync=false;UpdateContactForces();Invalidate();
 }
 void SizeInspector(){
  int bottom=0;
  foreach(Control control in panel.Controls)bottom=Math.Max(bottom,control.Bottom);
  panel.Height=bottom;
  panel.Visible=bottom>0;
 }
 void UpdateRail(){
  sync=true;int i=0;
  foreach(var n in panel.Controls.OfType<NumericUpDown>())n.Value=(decimal)(i++==0?r.S:i==2?r.D:i==3?Math.Max(-90,Math.Min(90,r.Angle)):i==4?r.E:r.Speed);
  sync=false;foreach(var o in blocks)o.Bind();
 }
 void MoveJoint(PointF from,PointF to){
  if(rails.Any(a=>a.Floor&&(a.A==from||a.B==from)))to.Y=from.Y;
  foreach(var a in rails.Where(a=>!a.Wall))if((a.A==from&&(Dist(a.B,to)<35||to.X>a.B.X))||(a.B==from&&(Dist(a.A,to)<35||to.X<a.A.X)))return;
  foreach(var a in rails.Where(a=>!a.Wall)){if(a.A==from)a.A=to;else if(a.B==from)a.B=to;}
 }
 static double Dist(PointF a,PointF z){return Math.Sqrt(Math.Pow(a.X-z.X,2)+Math.Pow(a.Y-z.Y,2));}
 float zoom=1,tx,ty;
 bool manualZoom, panning,autoFit;
 Point panStart;
 Button zoomOut,zoomIn,fit;
 PointF ZoomFocus(){
  PointF target=new PointF((CanvasLeft+ClientSize.Width-265)/2f,ClientSize.Height/2f);
  if(b!=null)target=b.Center;
  else if(selectedPoint!=null)target=selectedPoint.Point;
  else if(selectedLink!=null)target=new PointF((selectedLink.A.Point.X+selectedLink.B.Point.X)/2,(selectedLink.A.Point.Y+selectedLink.B.Point.Y)/2);
  else if(r!=null)target=r.At(r.L/2);
  else return target;
  PointF screen=new PointF(target.X*zoom+tx,target.Y*zoom+ty);
  return InCanvas(screen)?screen:new PointF((CanvasLeft+ClientSize.Width-265)/2f,ClientSize.Height/2f);
 }
 bool InCanvas(PointF p){
  return p.X>=CanvasLeft&&p.X<ClientSize.Width-270&&p.Y>=153&&p.Y<CanvasBottom;
 }
 void ZoomBy(float factor,PointF focus){
  if(drag!=0||panning)return;
  PointF world=World(focus);
  zoom=Math.Max(.05f,Math.Min(5,zoom*factor));
  tx=focus.X-world.X*zoom;
  ty=focus.Y-world.Y*zoom;
  SetAutoFit(false);
  manualZoom=true;
  Invalidate();
 }
 void SetAutoFit(bool enabled){
  if(autoFit==enabled)return;
  autoFit=enabled;
  fit.BackColor=enabled?ink:paper;
  fit.ForeColor=enabled?paper:ink;
  fit.Text=enabled?"自动适应":"适应画布";
 }
 void FitScene(){
  if(drag!=0||panning)return;
  SetAutoFit(!autoFit);
  manualZoom=!autoFit;
  Invalidate();
 }
 void UpdateFit(){
  double left=double.PositiveInfinity,right=double.NegativeInfinity,top=left,bottom=right;
  Action<PointF,float> include=(point,pad)=>{
   if(!(Math.Abs(point.X)<=1e8&&Math.Abs(point.Y)<=1e8))return;
   left=Math.Min(left,(double)point.X-pad);right=Math.Max(right,(double)point.X+pad);
   top=Math.Min(top,(double)point.Y-pad);bottom=Math.Max(bottom,(double)point.Y+pad);
  };
  foreach(var rail in rails){
   include(rail.A,12);include(rail.B,12);
   if(!rail.Wall)include(rail.At(rail.L/2,-27),68);
  }
  foreach(var body in blocks){
   include(body.Center,Math.Max(forceView.Checked?88:32,(float)body.Radius+36));
   if(trailView.Checked)foreach(var dot in body.Trail)include(dot,5);
   if(velocityView.Checked)include(body.Center,190);
   if(body.P.Force!=0&&!forceView.Checked){
    var tip=ForceTip(body);
    include(tip,25);
    include(new PointF(tip.X+(tip.X<body.Center.X?-1:1)*15*ForceLabel(body).Length,tip.Y),24);
   }
  }
  foreach(var node in points)include(node.Point,18);
  foreach(var link in connections){include(link.A.Point,16);include(link.B.Point,16);}
  if(left>right){zoom=1;tx=ty=0;return;}
  float width=ClientSize.Width-270-CanvasLeft,height=CanvasBottom-153;
  if(width<=32||height<=32)return;
  zoom=(float)Math.Min(5,Math.Min((width-32)/(right-left),(height-32)/(bottom-top)));
  tx=(float)(CanvasLeft+width/2-(left+right)*zoom/2);
  ty=(float)(153+height/2-(top+bottom)*zoom/2);
 }
 void FitCanvas(){
  manualZoom=false;
  Invalidate();
 }
 PointF World(PointF p){return new PointF((p.X-tx)/zoom,(p.Y-ty)/zoom);}
 PointF Snap(PointF p,Rail skip=null){
  foreach(var a in rails)if(!a.Wall&&a!=skip){if(Dist(a.A,p)<14)return a.A;if(Dist(a.B,p)<14)return a.B;}
  return p;
 }
 protected override void OnMouseWheel(MouseEventArgs e){
  if(changePanel==null&&analysis&&b!=null&&e.X>ClientSize.Width-265){
   forceOffset=Math.Max(0,Math.Min(Forces(b).Count+1-VisibleForceRows,forceOffset-Math.Sign(e.Delta)));
   Invalidate();
  }else if(InCanvas(e.Location))ZoomBy(e.Delta>0?1.25f:.8f,e.Location);
  else base.OnMouseWheel(e);
 }
 void BeginPan(Point start){
  SetAutoFit(false);
  manualZoom=panning=true;
  panStart=start;Capture=true;Cursor=Cursors.SizeAll;
 }
 protected override void OnMouseDown(MouseEventArgs e){
  if(e.Button==MouseButtons.Middle&&InCanvas(e.Location)){
   BeginPan(e.Location);return;
  }
  if(changePanel==null&&analysis&&b!=null&&e.X>ClientSize.Width-265&&e.Y>=640&&e.Y<640+VisibleForceRows*21){
   int index=forceOffset+(e.Y-640)/21;
   var rows=Forces(b);
   if(index<=rows.Count){
    forceIndex=index;
    chosenForce=index==rows.Count?"合力":rows[index].Name;
    chosenConnection=index==rows.Count?null:rows[index].Source;
   }
   Invalidate();return;
  }
  if(!InCanvas(e.Location))return;
  Focus();down=now=World(e.Location);
  var hitBlock=blocks.LastOrDefault(o=>Dist(o.Center,down)<Math.Max(o.Ball?o.Radius+3:24,10/zoom));
  var handle=mode==0&&!forceView.Checked?blocks.LastOrDefault(o=>o.P.Force!=0&&Dist(ForceTip(o),down)<10/zoom):null;
  var hitRail=rails.LastOrDefault(a=>Dist(a.At(Math.Max(0,Math.Min(a.L,a.Along(down)))),down)<15);
  var hitPoint=points.LastOrDefault(q=>Dist(q.Point,down)<(q.Pulley?18:10)/zoom);
  var hitLink=connections.LastOrDefault(c=>LinkDistance(c,down)<12/zoom);
  if(e.Button==MouseButtons.Left&&mode==0&&handle==null&&hitBlock==null&&hitRail==null&&hitPoint==null&&hitLink==null){
   BeginPan(e.Location);return;
  }
  PausePhysics();
  if(e.Button==MouseButtons.Right){Mode(0);return;}
  if(mode==9||handle!=null){
   if(handle!=null)hitBlock=handle;
   if(hitBlock==null){note.Text="请从物块上开始拖动。";return;}
   b=hitBlock;r=b.Air?null:b.R;selectedPoint=null;selectedLink=null;
   drag=8;Capture=true;Inspect();return;
  }
  if(mode==8){JoinRails(down);return;}
  if(mode==10){drag=10;return;}
  if(mode==6||mode==7){
   if(mode==7)MountPulley(down);
   else{selectedPoint=new LinkEnd{Anchor=Snap(down)};points.Add(selectedPoint);}
   selectedLink=null;b=null;r=null;
   Mode(0);Inspect();return;
  }
  if(mode>=3&&mode!=11&&mode!=12&&mode!=13){SelectConnectionEnd(down);return;}
  if(mode==1||mode==12||mode==13){drag=1;down=now=Snap(down);return;}
  if((mode==2||mode==11)&&hitRail!=null&&hitRail.Wall){note.Text="请在平面或空白处放置。";return;}
  var previousLink=selectedLink;
  selectedPoint=null;
  selectedLink=null;
  b=hitBlock;
  r=hitRail;
  if(mode==0&&hitLink!=null&&hitLink.Kind==ConnectionKind.Rod&&hitPoint==null&&
     (b==null||hitLink==previousLink&&new[]{hitLink.A,hitLink.B}.Any(v=>Dist(v.Point,down)<10/zoom))){
   selectedLink=hitLink;b=null;r=null;StartRodDrag(hitLink,down);Inspect();return;
  }
  if(mode==0&&b==null){
   selectedPoint=hitPoint;
   if(selectedPoint!=null){r=null;dragAnchor=selectedPoint;drag=7;Inspect();return;}
   selectedLink=hitLink;
   if(selectedLink!=null){
    r=null;
    dragAnchor=new[]{selectedLink.A,selectedLink.B}.FirstOrDefault(endpoint=>endpoint.Body==null&&Dist(endpoint.Point,down)<12/zoom);
    if(dragAnchor!=null)drag=7;
    Inspect();return;
   }
  }
  if(mode==2||mode==11){
   double radius=mode==11?16:0;
   if(r!=null)Place(r,Math.Max(0,Math.Min(r.L,r.Along(down))),radius);
   else PlaceAir(down,radius);
   Mode(0);ResetEnergy();
  }
  else if(b!=null){
   r=b.Air?null:b.R;
   drag=b.Air?6:2;
  }else if(r!=null&&mode==0){
   oldA=r.A;oldB=r.B;drag=r.Wall?5:Dist(down,r.A)<12?3:Dist(down,r.B)<12?4:5;
  }
  Inspect();
 }
 protected override void OnMouseMove(MouseEventArgs e){
  if(panning){
   tx+=e.X-panStart.X;ty+=e.Y-panStart.Y;
   panStart=e.Location;Invalidate();return;
  }
  if(drag==0){if(pendingEnd!=null){now=World(e.Location);Invalidate();}return;}
  now=new PointF(Math.Max(CanvasLeft+8,Math.Min(ClientSize.Width-285,e.X)),Math.Max(160,Math.Min(CanvasBottom-23,e.Y)));
  now=World(now);
  if(drag==1){now=Snap(now);if(mode==12||ModifierKeys==Keys.Shift)now.Y=down.Y;}
  if(drag==10)now.X=down.X;
  if(drag==9&&Dist(now,down)>3)DragRod(now);
  if(drag==8)DragForce(now);
  if(drag==2&&Dist(now,down)>3){
   double x=SnapBlock(r,Math.Max(0,Math.Min(r.L,r.Along(now))),b);
   if(b.P.K==0)b.Origin=x;
   b.Start=r;b.StartAir=false;b.Initial=b.Origin;b.P.X0=(x-b.Origin)/80;b.Reset();
  }
  if(drag==7&&dragAnchor!=null&&Dist(now,down)>3){dragAnchor.Mount(Snap(now),dragAnchor.Pulley?SupportAt(now):null);UpdateSpringForces();}
  if(drag==6&&Dist(now,down)>3){b.StartAir=true;b.AirStart=now;b.Reset();}
  if(drag==3||drag==4){
   var z=Snap(now,r);
   if(drag==3&&z.X<r.B.X)MoveJoint(r.A,z);
   if(drag==4&&z.X>r.A.X)MoveJoint(r.B,z);
   foreach(var o in blocks)o.Bind();
  }
  if(drag==5){
   r.A=new PointF(oldA.X+now.X-down.X,oldA.Y+now.Y-down.Y);
   r.B=new PointF(oldB.X+now.X-down.X,oldB.Y+now.Y-down.Y);
  }
  Invalidate();
 }
 protected override void OnMouseUp(MouseEventArgs e){
  if(panning){panning=false;Capture=false;Cursor=Cursors.Default;return;}
  if(drag==8){
   DragForce(World(e.Location));Capture=false;
   Mode(0);note.Text="外力 θ 相对水平向右或沿坡向右，向上为正。可在右栏精确输入 F 和 θ。";
  }
  if(drag==10&&Dist(now,down)>40){
   r=new Rail{A=down,B=now,Wall=true};rails.Add(r);selectedLink=null;selectedPoint=null;b=null;Mode(0);
  }
  if(drag==1&&Dist(now,down)>40){
   r=new Rail{Floor=mode==12,Belt=mode==13,Speed=mode==13?2:0,A=down.X<=now.X?down:now,B=down.X<=now.X?now:down};rails.Add(r);selectedLink=null;selectedPoint=null;b=null;Mode(0);
  }
  if(drag!=0){
   if((drag>=2&&drag<=7||drag==9)&&Dist(now,down)>3)ClearTrails();
   UpdateSpringForces();
   if(Dist(now,down)>3){showComparison=false;ResetEnergy();}
   Inspect();
  }
  drag=0;dragAnchor=null;
 }
 const double ForceScale=18;
 string ForceLabel(Block o){return N(o.P.Force)+" N  "+N(o.P.ForceAngle)+"°";}
 PointF ForceTip(Block o){
  double angle=(o.P.ForceAngle+(o.Air?0:o.R.Angle))*Math.PI/180;
  double length=ForceScale*o.P.Force;
  if(autoFit)length=Math.Max(-200,Math.Min(200,length));
  return new PointF((float)(o.Center.X+length*Math.Cos(angle)),(float)(o.Center.Y-length*Math.Sin(angle)));
 }
 void DragForce(PointF target){
  if(Dist(target,down)*zoom<3)return;
  double dx=target.X-b.Center.X,dy=b.Center.Y-target.Y;
  double angle=Math.Atan2(dy,dx)*180/Math.PI-(b.Air?0:b.R.Angle);
  b.P.ForceAngle=Math.Round((angle+540)%360-180,3);
  b.P.Force=Math.Min(1000,Math.Round(Dist(b.Center,target)/ForceScale,3));
  UpdateContactForces();
  sync=true;
  var fields=panel.Controls.OfType<NumericUpDown>().ToArray();
  fields[1].Value=(decimal)b.P.Force;
  fields[4].Value=(decimal)b.P.ForceAngle;
  sync=false;
 }
 string N(double x){return x.ToString("0.###");}
 void TextAt(Graphics g,string str,float x,float y,Color color,int size=11){
  Font f;
  if(!sceneFonts.TryGetValue(size,out f))
   sceneFonts[size]=f=new Font("SimSun",size,size>=14?FontStyle.Bold:FontStyle.Regular);
  using(var brush=new SolidBrush(color))g.DrawString(str,f,brush,x,y);
 }
 bool checkingPaints;
 int paintCount;
 protected override void OnPaint(PaintEventArgs e){
  if(checkingPaints)paintCount++;
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  int w=ClientSize.Width,h=ClientSize.Height,u=w-265;
  TextAt(g,"物 理   ·   力 学 实 验 室",22,15,ink,18);
  TextAt(g,"g =",w-151,24,ink);
  g.DrawLine(Pens.Black,24,51,w-22,51);
  g.DrawLine(Pens.Tan,24,109,w-22,109);
  g.DrawLine(Pens.Tan,u,125,u,h-65);g.DrawLine(Pens.Tan,24,h-54,w-22,h-54);
  g.DrawLine(Pens.Tan,CanvasLeft-6,125,CanvasLeft-6,h-65);
  TextAt(g,toolNames[mode],CanvasLeft+16,126,ink,14);
  if(pendingChange!=null)TextAt(g,"外力突变倒计时  "+pendingChange.Remaining+" ms",CanvasLeft+125,128,red);
  TextAt(g,timer.Enabled?"● 运动中":"Ⅱ 已暂停",u-116,128,red);
  TextAt(g,selectedPoint!=null?(selectedPoint.Pulley?"定滑轮":"定点"):selectedLink!=null?selectedLink.Title:b!=null?b.Name+" "+(blocks.IndexOf(b)+1):r!=null?(r.Wall?"墙面 ":r.Floor?"地板 ":r.Belt?"传送带 ":"平面 ")+(rails.IndexOf(r)+1):"实验参数",u+15,130,ink,15);
  TextAt(g,r==null&&b==null&&selectedLink==null&&selectedPoint==null?"点选平面或物块":"修改即生效，编辑时暂停",u+15,162,red);
  if(changePanel!=null){
   TextAt(g,"延时以当前时刻为起点。",u+16,505,ink);
  }else if(selectedPoint!=null){
   TextAt(g,selectedPoint.Pulley?"轻杆接轮心形成拉杆。\n\n细绳依次点击物块、\n滑轮、另一物块。":"可用弹簧、细绳或轻杆\n连接物块。",u+16,206,ink);
   TextAt(g,"拖动可调整位置。",u+16,330,ink);
  }else if(selectedLink!=null&&selectedLink.Kind==ConnectionKind.Rod){
   var rod=selectedLink;
   TextAt(g,"第一端   "+EndName(rod.A)+"\n\n第二端   "+EndName(rod.B),u+16,310,ink);
   TextAt(g,"竖直向下为 0°，向右为正。",u+16,402,ink);
   string state=rod.A.Free||rod.B.Free?"自由端，未施加约束":rod.Load>0?"拉力  "+N(rod.Load)+" N":"压力  "+N(-rod.Load)+" N";
   TextAt(g,"当前长度  "+N(rod.Distance)+" m\n\n"+state+"\n\n拖端点可重新连接。\n两端自由时可拖动整杆。",u+16,446,ink);
  }else if(selectedLink!=null){
   var link=selectedLink;
   string status=link.Kind==ConnectionKind.Rope?(link.Distance<link.Length-.001?"松弛":"绷紧"):link.Load>=0?"拉伸":"受压";
   TextAt(g,"竖直向下为 0°，向右为正。",u+17,360,ink);
   string reference=link.Wheel!=null?"θ₁、θ₂ 从轮心指向两物块":link.A.Body!=null&&link.B.Body!=null?"从物块 "+(blocks.IndexOf(link.A.Body)+1)+" 指向物块 "+(blocks.IndexOf(link.B.Body)+1):"从定点指向物块";
   TextAt(g,reference,u+17,388,ink);
   TextAt(g,"当前长度  "+N(link.Distance)+" m\n\n形变量  "+N(link.Distance-link.Length)+" m\n\n"+status+"  "+N(Math.Abs(link.Load))+" N\n\n拖动固定点或物块可改位置。\n点击删除可拆除。",u+17,433,ink);
  }else if(b!=null&&analysis){DrawAnalysis(g,u);}
  else if(b!=null){
   var s=b.P.Read();
   if(b.Air){
    var forces=Forces(b);
    double fx=forces.Sum(f=>f.X),fy=forces.Sum(f=>f.Y);
    s.V=Math.Sqrt(b.VX*b.VX+b.VY*b.VY);
    s.A=Math.Sqrt(fx*fx+fy*fy)/b.P.Mass;
    s.Friction=0;s.Spring=0;
   }
   TextAt(g,b.Air?"空中运动":"沿轨道向右为正",u+12,b.Ball?516:508,ink,10);
   string velocity=b.Air?"vx = "+N(b.VX)+"   vy = "+N(-b.VY)+" m/s":"v = "+N(s.V)+" m/s";
   TextAt(g,"t = "+N(s.T)+" s\n"+velocity+"\na = "+N(s.A)+" m/s²\n摩擦力   "+N(s.Friction)+" N\n接触力   "+N(b.Air?0:b.P.Contact)+" N\n弹簧合力   "+N(Math.Sqrt(b.LinkX*b.LinkX+b.LinkY*b.LinkY))+" N\n动能   "+N(.5*b.P.Mass*s.V*s.V)+" J",u+18,538,ink);
  }else if(r!=null&&r.Wall){
   TextAt(g,"高度  "+N(r.L/80)+" m\n\n拖动墙面可移动支点。\n\n选择定滑轮或轻杆，\n点击墙面即可安装。",u+16,265,ink);
  }else if(r!=null){
   if(r.Belt)TextAt(g,"带长  "+N(r.L/80)+" m\n\n正值向右，负值向左。\n带速为 0 时停止。\n\n摩擦力由相对滑动决定。",u+16,400,ink);
   else TextAt(g,"长度   "+N(r.L/80)+" m"+(r.Floor?"\n\n地板始终水平，θ = 0°。\n\n拖端点改变长度，拖中间移动。":"\n\n正角向右上，负角向右下。\n\n保持 μs ≥ μk，超出时联动。\n\n拖线段可移动整个平面。\n\n拖端点可调整长短和角度。"),u+16,363,ink);
  }
  if(showComparison)DrawComparison(g,u);
  else if(energyVisible)DrawEnergy(g,u);
  var save=g.Save();g.SetClip(new Rectangle(CanvasLeft,153,u-CanvasLeft-5,CanvasBottom-153));
  if(autoFit&&drag==0&&!panning)UpdateFit();
  else if(drag==0&&!manualZoom){
   var pts=rails.SelectMany(a=>new[]{a.A,a.B}).Concat(blocks.Where(o=>o.Air && Math.Abs(o.Flight.X)<3000 && o.Flight.Y<3000).Select(o=>o.Flight)).Concat(connections.SelectMany(c=>new[]{c.A,c.B}).Where(endpoint=>endpoint.Body==null).Select(endpoint=>endpoint.Point)).ToList();
   pts.AddRange(points.Select(point=>point.Point));
   float x=pts.Count==0?0:Math.Min(0,pts.Min(z=>z.X)-CanvasLeft-42);
   float y=pts.Count==0?0:Math.Min(0,pts.Min(z=>z.Y)-205);
   zoom=pts.Count==0?1:Math.Min(1,Math.Min((u-CanvasLeft-55)/Math.Max(1,pts.Max(z=>z.X)-x-CanvasLeft),(CanvasBottom-196)/Math.Max(1,pts.Max(z=>z.Y)-y-153)));
   tx=CanvasLeft*(1-zoom)-x*zoom;ty=153*(1-zoom)-y*zoom;
  }
  g.SetClip(new Rectangle(w-555,119,66,31));
  TextAt(g,(zoom*100).ToString("0")+"%",w-545,126,ink,10);
  g.SetClip(new Rectangle(CanvasLeft,153,u-CanvasLeft-5,CanvasBottom-153));
  // Draw extreme spans in screen space; GDI+ cannot reliably render tiny scaled fonts.
  if(zoom<.05f||Math.Abs(tx)>8000000||Math.Abs(ty)>8000000){
   Func<PointF,PointF> screen=p=>new PointF(p.X*zoom+tx,p.Y*zoom+ty);
   foreach(var rail in rails)g.DrawLine(Pens.Black,screen(rail.A),screen(rail.B));
   foreach(var link in connections){
    var start=screen(link.A.Point);var end=screen(link.B.Point);
    if(link.Wheel==null)g.DrawLine(Pens.Teal,start,end);
    else g.DrawLines(Pens.Teal,new[]{start,screen(link.Wheel.Point),end});
   }
   foreach(var node in points){var q=screen(node.Point);g.FillEllipse(Brushes.Black,q.X-3,q.Y-3,6,6);}
   foreach(var body in blocks){
    var q=screen(body.Center);
    if(trailView.Checked&&body.Trail.Count>1)g.DrawLines(Pens.Teal,body.Trail.Select(screen).ToArray());
    g.FillEllipse(Brushes.Firebrick,q.X-4,q.Y-4,8,8);
   }
   g.Restore(save);return;
  }
  g.TranslateTransform(tx,ty);g.ScaleTransform(zoom,zoom);
  foreach(var a in rails){
   var col=a==r&&b==null?red:ink;
   if(a.Wall){
    using(var pen=new Pen(col,3))g.DrawLine(pen,a.A,a.B);
    for(int i=6;i<a.L;i+=10){var p=a.At(i);g.DrawLine(Pens.DimGray,p.X,p.Y,p.X-7,p.Y+5);}
    continue;
   }
   using(var pen=new Pen(col,2))g.DrawLine(pen,a.A,a.B);
   if(a.Belt){
    var state=g.Save();
    g.TranslateTransform(a.A.X,a.A.Y);g.RotateTransform(-(float)a.Angle);
    float length=a.L;
    using(var fill=new SolidBrush(Color.FromArgb(48,Color.Teal)))g.FillRectangle(fill,0,1,length,14);
    using(var edge=new Pen(col,2)){
     g.DrawLine(edge,0,15,length,15);
     foreach(float x in new[]{0f,length})g.DrawEllipse(edge,x-7,0,14,14);
    }
    float dir=Math.Sign(a.Speed);
    using(var mark=new Pen(Color.Teal,2))
     for(float x=10+(float)((a.Phase+28)%28);x<length-10;x+=28){
      g.DrawLine(mark,x-4*dir,3,x+3*dir,8);
      g.DrawLine(mark,x+3*dir,8,x-4*dir,13);
     }
    TextAt(g,"v = "+N(a.Speed)+" m/s",length/2-48,18,Color.Teal,10);
    g.Restore(state);
    continue;
   }
   for(int i=8;i<a.L;i+=10)g.DrawLine(Pens.DimGray,a.At(i),a.At(i-5,-7));
   var m=a.At(a.L/2,-27);
   var label=g.Save();g.TranslateTransform(m.X,m.Y);g.RotateTransform(-(float)a.Angle);
   if(!blocks.Any(o=>o.R==a&&o.SurfaceMu.HasValue))
    TextAt(g,"μk="+N(a.D)+"   "+a.Angle.ToString("0.#")+"°",-60,-7,col);
   g.Restore(label);
   foreach(var z in new[]{a.A,a.B}){g.FillEllipse(Brushes.Cornsilk,z.X-4,z.Y-4,8,8);g.DrawEllipse(Pens.Black,z.X-4,z.Y-4,8,8);}
  }
  if(trailView.Checked)foreach(var o in blocks)DrawTrail(g,o);
  if(drag==1||drag==10)g.DrawLine(Pens.Firebrick,down,now);
  foreach(var link in connections)DrawConnection(g,link);
  foreach(var node in points){
   var q=node.Point;float radius=node.Pulley?15:6;
   using(var pen=new Pen(node==selectedPoint?red:ink,2)){
    g.FillEllipse(Brushes.Cornsilk,q.X-radius,q.Y-radius,2*radius,2*radius);
    g.DrawEllipse(pen,q.X-radius,q.Y-radius,2*radius,2*radius);
    if(node.Pulley){g.DrawEllipse(pen,q.X-10,q.Y-10,20,20);g.DrawLine(pen,q.X-10,q.Y,q.X+10,q.Y);}
    g.FillEllipse(Brushes.Black,q.X-2,q.Y-2,4,4);
   }
  }
  if(jointRail!=null)g.DrawEllipse(Pens.Firebrick,jointPoint.X-9,jointPoint.Y-9,18,18);
  if(pendingEnd!=null){
   if(pendingWheel!=null)g.DrawLines(Pens.Firebrick,new[]{pendingEnd.Point,pendingWheel.Point,now});
   else g.DrawLine(Pens.Firebrick,pendingEnd.Point,now);
  }
  foreach(var o in blocks){
   var a=o.R;var pp=o.Center;
   if(o.P.K>0&&!o.Air){
    var prev=a.At(0,17);g.DrawLine(Pens.Black,a.A,a.At(0,34));
    for(int i=1;i<=24;i++){var z=a.At((o.Pos-20)*i/24,17+(i==24?0:i%2==0?6:-6));g.DrawLine(Pens.Black,prev,z);prev=z;}
   }
   var st=g.Save();g.TranslateTransform(pp.X,pp.Y);g.RotateTransform(o.Air?0:-(float)a.Angle);
   using(var pen=new Pen(o==b?red:ink,2)){
    if(o.Ball){
     float radius=(float)o.Radius;
     g.FillEllipse(Brushes.Cornsilk,-radius,-radius,2*radius,2*radius);
     g.DrawEllipse(pen,-radius,-radius,2*radius,2*radius);
    }else{
     g.FillRectangle(Brushes.Cornsilk,-20,-17,40,34);
     g.DrawRectangle(pen,-20,-17,40,34);
    }
   }
   TextAt(g,"m"+(blocks.IndexOf(o)+1),o.Ball?(float)o.Radius+4:-12,-9,ink);
   g.Restore(st);
   if(o.SurfaceMu.HasValue&&!o.Air){
    var pos=a.At(o.Pos,-20);
    TextAt(g,"μ="+N(o.SurfaceMu.Value),pos.X-19,pos.Y,ink,9);
   }
   if(o.P.Force!=0&&(!forceView.Checked||drag==8&&o==b)){
    var tip=ForceTip(o);
    ForceArrow(g,pp,tip.X-pp.X,tip.Y-pp.Y,1,red,ForceLabel(o));
   }
   if(forceView.Checked&&!(drag==8&&o==b))DrawForces(g,o);
   if(velocityView.Checked)DrawVelocity(g,o);
  }
  foreach(var link in connections)if(link.Kind==ConnectionKind.Rod)DrawRodEnds(g,link);
  g.Restore(save);
 }
 double SegmentDistance(PointF a,PointF z,PointF p){
  double dx=z.X-a.X,dy=z.Y-a.Y;
  double t=Math.Max(0,Math.Min(1,((p.X-a.X)*dx+(p.Y-a.Y)*dy)/Math.Max(1,dx*dx+dy*dy)));
  return Dist(p,new PointF((float)(a.X+t*dx),(float)(a.Y+t*dy)));
 }
 void JoinRails(PointF click){
  var target=rails.FirstOrDefault(a=>!a.Wall&&Math.Min(Dist(a.A,click),Dist(a.B,click))<18/zoom);
  if(target==null){note.Text="请点击平面的圆形端点。";return;}
  PointF end=Dist(target.A,click)<Dist(target.B,click)?target.A:target.B;
  if(jointRail==null){
   jointRail=target;jointPoint=end;note.Text="请点击另一段的相对端点。";Invalidate();return;
  }
  if(target==jointRail||(end==target.A)==(jointPoint==jointRail.A)){
   note.Text="请将一段的右端与另一段的左端拼接。";return;
  }
  var group=new HashSet<Rail>{target};
  bool changed;
  do{
   changed=false;
   foreach(var a in rails)if(!a.Wall&&!group.Contains(a)&&group.Any(q=>q.A==a.A||q.A==a.B||q.B==a.A||q.B==a.B)){
    group.Add(a);changed=true;
   }
  }while(changed);
  if(group.Contains(jointRail)){note.Text="这两段已经相连。右键取消。";return;}
  foreach(var a in group){
   a.A=a.A==end?jointPoint:new PointF(a.A.X-end.X+jointPoint.X,a.A.Y-end.Y+jointPoint.Y);
   a.B=a.B==end?jointPoint:new PointF(a.B.X-end.X+jointPoint.X,a.B.Y-end.Y+jointPoint.Y);
   if(a.Floor)a.A.Y=a.B.Y=a.A==jointPoint||a.B==jointPoint?jointPoint.Y:a.A.Y;
  }
  selectedPoint=null;selectedLink=null;b=null;r=target;Mode(0);UpdateSpringForces();ResetEnergy();Inspect();
 }
 void SelectConnectionEnd(PointF point){
  var body=blocks.LastOrDefault(o=>Dist(o.Center,point)<Math.Max(o.Ball?o.Radius+5:26,10/zoom));
  var node=points.LastOrDefault(q=>Dist(q.Point,point)<(q.Pulley?20:12)/zoom);
  if(mode!=5&&node!=null&&node.Pulley){
   if(mode!=4||pendingEnd==null||pendingEnd.Body==null){
    note.Text="绕过滑轮时请先用细绳选中一个物块。";return;
   }
   pendingWheel=node;note.Text="再点击另一侧物块，完成绕绳。";Invalidate();return;
  }
  var end=mode==5?RodEnd(point):node??new LinkEnd{Body=body,Anchor=body==null?Snap(point):point};
  if(mode==3&&node==null&&body==null&&(ModifierKeys&Keys.Shift)==0){
   var wall=rails.LastOrDefault(a=>a.Wall&&SegmentDistance(a.A,a.B,point)<=12/zoom);
   if(wall!=null)end.Mount(point,wall);
  }
  if(pendingWheel!=null&&end.Body==null){note.Text="请点选另一侧物块。";return;}
  if(pendingEnd==null){
   pendingEnd=end;now=end.Point;
   note.Text=mode==3&&end.Support!=null?"点击物块，弹簧将水平接到墙上。右键取消。":"已选第一个端点，请点击另一个物块或固定点。右键取消。";
   Invalidate();return;
  }
  var mount=mode==3?(pendingEnd.Support!=null?pendingEnd:end.Support!=null?end:null):null;
  if(mount!=null){
   var moving=mount==end?pendingEnd.Body:end.Body;
   if(moving==null){note.Text="请点击一个物块或小球。";return;}
   var wall=mount.Support;
   var center=moving.Center;
   if(center.Y<Math.Min(wall.A.Y,wall.B.Y)||center.Y>Math.Max(wall.A.Y,wall.B.Y)){
    note.Text="墙面未覆盖物块中心高度。请右键取消，调整墙的位置或高度。";return;
   }
   mount.Mount(new PointF(wall.A.X,center.Y),wall);
  }
  if((mode!=5&&pendingEnd.Body==null&&end.Body==null)||(end.Body!=null&&pendingEnd.Body==end.Body)||Dist(pendingEnd.Point,end.Point)<4){
   note.Text="请重新选择另一端，两个端点须不同。弹簧和细绳至少连接一个物块。";Invalidate();return;
  }
  var link=new Connection{A=pendingEnd,B=end,Wheel=pendingWheel,Kind=(ConnectionKind)(mode-3)};
  link.Length=Math.Max(.05,link.Distance);
  connections.Add(link);ResetEnergy();selectedPoint=null;selectedLink=link;b=null;r=null;
  Mode(0);UpdateSpringForces();Inspect();
  if(mount!=null)note.Text="弹簧已垂直墙面安装，当前长度为原长，初始弹力 0 N。";
 }
 double LinkDistance(Connection link,PointF p){
  PointF a=link.A.Point,z=link.B.Point;
  if(link.Wheel!=null)return Math.Min(SegmentDistance(a,link.Wheel.Point,p),SegmentDistance(z,link.Wheel.Point,p));
  double dx=z.X-a.X,dy=z.Y-a.Y;
  double t=Math.Max(0,Math.Min(1,((p.X-a.X)*dx+(p.Y-a.Y)*dy)/Math.Max(1,dx*dx+dy*dy)));
  double distance=Dist(p,new PointF((float)(a.X+dx*t),(float)(a.Y+dy*t)));
  if(link.Kind==ConnectionKind.Rope&&link.Distance<link.Length-.001){
   float sag=(float)Math.Min(120,Math.Sqrt(Math.Max(0,Math.Pow(link.Length*80,2)-dx*dx-dy*dy))*.35);
   for(int i=0;i<=32;i++){
    double u=i/32.0;
    distance=Math.Min(distance,Dist(p,new PointF((float)(a.X+dx*u),(float)(a.Y+dy*u+3*sag*u*(1-u)))));
   }
  }
  return distance;
 }
 void DrawConnection(Graphics g,Connection link){
  if(link==selectedLink)foreach(var end in angleFields.Keys){
   PointF pivot=Pivot(link,end);
   float theta=(float)AngleOf(link,end);
   float radius=(float)Math.Min(46,Dist(pivot,end.Point)*.43);
   if(radius<3)continue;
   using(var pen=new Pen(Color.SlateGray,1.2f)){
    pen.DashStyle=DashStyle.Dash;
    g.DrawLine(pen,pivot.X,pivot.Y,pivot.X,pivot.Y+radius+18);
   }
   g.DrawArc(Pens.Firebrick,pivot.X-radius,pivot.Y-radius,2*radius,2*radius,90,-theta);
   double t=theta*Math.PI/360;
   string label=link.Wheel==null?"θ ":end==link.A?"θ₁ ":"θ₂ ";
   TextAt(g,label+theta.ToString("0.#")+"°",pivot.X+(float)((radius+12)*Math.Sin(t))+(theta<0?-102:44),pivot.Y+(float)((radius+12)*Math.Cos(t)),red,10);
  }
  var a=link.A.Point;var z=link.B.Point;
  float length=(float)Dist(a,z);
  if(length<.01)return;
  var color=link==selectedLink?red:ink;
  using(var pen=new Pen(color,link.Kind==ConnectionKind.Rod?5:1.8f)){
   if(link.Wheel!=null){
    g.DrawLines(pen,new[]{a,link.Wheel.Point,z});
   }else if(link.Kind==ConnectionKind.Spring){
    var points=new List<PointF>{a};
    double dx=(z.X-a.X)/length,dy=(z.Y-a.Y)/length;
    float margin=Math.Min(20,length*.15f);
    points.Add(new PointF((float)(a.X+dx*margin),(float)(a.Y+dy*margin)));
    for(int i=0;i<=24;i++){
     double d=margin+(length-2*margin)*i/24;double wave=i%2==0?6:-6;
     points.Add(new PointF((float)(a.X+dx*d-dy*wave),(float)(a.Y+dy*d+dx*wave)));
    }
    points.Add(new PointF((float)(z.X-dx*margin),(float)(z.Y-dy*margin)));points.Add(z);
    g.DrawLines(pen,points.ToArray());
   }else if(link.Kind==ConnectionKind.Rope&&link.Distance<link.Length-.001){
    float sag=(float)Math.Min(120,Math.Sqrt(Math.Max(0,Math.Pow(link.Length*80,2)-length*length))*.35);
    g.DrawBezier(pen,a,new PointF(a.X+(z.X-a.X)/3,a.Y+(z.Y-a.Y)/3+sag),new PointF(a.X+2*(z.X-a.X)/3,a.Y+2*(z.Y-a.Y)/3+sag),z);
   }else g.DrawLine(pen,a,z);
  }
  foreach(var end in new[]{link.A,link.B})if(link.Kind!=ConnectionKind.Rod&&end.Body==null&&!points.Contains(end)){var p=end.Point;g.FillEllipse(Brushes.Cornsilk,p.X-5,p.Y-5,10,10);g.DrawEllipse(Pens.Black,p.X-5,p.Y-5,10,10);}
  if(link.Wheel==null&&link!=selectedLink)TextAt(g,link.Title,(a.X+z.X)/2+8,(a.Y+z.Y)/2-22,color,10);
 } class ForceVector{
  public string Name;
  public Connection Source;
  public Color Color;
  public double X,Y;
  public ForceVector(string name,Color color,double x,double y){Name=name;Color=color;X=x;Y=y;}
 }
 List<ForceVector> Forces(Block o){
  var forces=new List<ForceVector>();
  var s=o.P.Read();
  double t=o.Air?0:o.R.Angle*Math.PI/180;
  double x=Math.Cos(t),y=-Math.Sin(t);
  forces.Add(new ForceVector("重力",Color.Sienna,0,o.P.Mass*o.P.G));
  if(!o.Air){
   forces.Add(new ForceVector("支持力",Color.DarkGreen,y*s.Normal,-x*s.Normal));
   forces.Add(new ForceVector("摩擦力",Color.DarkMagenta,x*s.Friction,y*s.Friction));
  }
  forces.Add(new ForceVector("外力",red,x*o.P.TangentialForce+y*o.P.OutwardForce,y*o.P.TangentialForce-x*o.P.OutwardForce));
  if(!o.Air&&o.P.Contact!=0)forces.Add(new ForceVector("接触力",Color.DarkCyan,x*o.P.Contact,y*o.P.Contact));
  foreach(var link in connections){
   var end=link.A.Body==o?link.A:link.B.Body==o?link.B:null;
   if(end==null)continue;
   double fx,fy;link.ForceAt(end,out fx,out fy);
   forces.Add(new ForceVector(link.Title,Color.RoyalBlue,fx,fy){Source=link});
  }
  return forces;
 }
 int VisibleForceRows {get{return Math.Max(1,Math.Min(6,(ClientSize.Height-694)/21));}}
 void DrawAnalysis(Graphics g,int u){
  var forces=Forces(b);
  double t=axisAngle*Math.PI/180,cos=Math.Cos(t),sin=Math.Sin(t);
  var center=new PointF(u+130,555);
  var sum=new ForceVector("合力",ink,forces.Sum(f=>f.X),forces.Sum(f=>f.Y));
  if(chosenForce!=null){
   int index=chosenForce=="合力"?forces.Count:forces.FindIndex(f=>chosenConnection!=null?f.Source==chosenConnection:f.Name==chosenForce);
   if(index<0){chosenForce=null;chosenConnection=null;index=0;}
   if(index!=forceIndex){
    forceIndex=index;
    forceOffset=Math.Max(index-VisibleForceRows+1,Math.Min(forceOffset,index));
   }
  }
  double maxForce=forces.Max(f=>Math.Sqrt(f.X*f.X+f.Y*f.Y));
  if(forceIndex==forces.Count)maxForce=Math.Max(maxForce,Math.Sqrt(sum.X*sum.X+sum.Y*sum.Y));
  double scale=48/Math.Max(.001,maxForce);
  using(var pen=new Pen(Color.Gray,1)){
   pen.DashStyle=DashStyle.Dash;
   g.DrawLine(pen,center.X-52*(float)cos,center.Y+52*(float)sin,center.X+52*(float)cos,center.Y-52*(float)sin);
   g.DrawLine(pen,center.X-52*(float)sin,center.Y-52*(float)cos,center.X+52*(float)sin,center.Y+52*(float)cos);
  }
  TextAt(g,"x",center.X+54*(float)cos,center.Y-54*(float)sin-7,ink,10);
  TextAt(g,"y",center.X-54*(float)sin,center.Y-54*(float)cos-7,ink,10);
  foreach(var f in forces)ForceArrow(g,center,f.X,f.Y,scale,f.Color,"");
  var rows=forces.Concat(new[]{sum}).ToList();
  if(forceIndex>=rows.Count)forceIndex=0;
  var chosen=rows[forceIndex];
  double fx=chosen.X*cos-chosen.Y*sin,fy=-chosen.X*sin-chosen.Y*cos;
  if(chosen==sum)ForceArrow(g,center,chosen.X,chosen.Y,scale,ink,"");
  var corner=new PointF(center.X+(float)(fx*cos*scale),center.Y-(float)(fx*sin*scale));
  ForceArrow(g,center,fx*cos,-fx*sin,scale,Color.Teal,"");
  ForceArrow(g,corner,-fy*sin,-fy*cos,scale,Color.DarkOrange,"");
  TextAt(g,rows.Count>VisibleForceRows?"滚轮翻页":"点选分解",u+8,496,red,10);
  TextAt(g,"分量 / N",u+13,618,ink,10);
  TextAt(g,"Fx",u+89,618,Color.Teal,10);
  TextAt(g,"Fy",u+169,618,Color.DarkOrange,10);
  int row=0;
  forceOffset=Math.Max(0,Math.Min(forceOffset,rows.Count-VisibleForceRows));
  foreach(var f in rows.Skip(forceOffset)){
   if(row>=VisibleForceRows)break;
   int yy=640+row++*21;
   if(row-1+forceOffset==forceIndex)g.FillRectangle(Brushes.Wheat,u+8,yy-1,240,21);
   TextAt(g,f.Name,u+13,yy,f.Color,10);
   TextAt(g,N(f.X*cos-f.Y*sin),u+89,yy,f.Color,10);
   TextAt(g,N(-f.X*sin-f.Y*cos),u+169,yy,f.Color,10);
  }
 }
 void DrawForces(Graphics g,Block o){
  var c=o.Center;var p=o.P;var s=p.Read();
  double angle=o.R.Angle*Math.PI/180;
  double tx=Math.Cos(angle),ty=-Math.Sin(angle);
  double nx=-Math.Sin(angle),ny=-Math.Cos(angle);
  double scale=60/Math.Max(1,Math.Max(p.Mass*p.G,Math.Max(Math.Abs(s.External),Math.Sqrt(o.LinkX*o.LinkX+o.LinkY*o.LinkY))));
  ForceArrow(g,c,0,p.Mass*p.G,scale,Color.Sienna,"mg");
  ForceArrow(g,c,o.LinkX,o.LinkY,scale,Color.RoyalBlue,"弹力");
  foreach(var link in connections)if(link.Kind!=ConnectionKind.Spring&&(link.A.Body==o||link.B.Body==o)){
   var a=link.A.Point;var z=link.B.Point;double distance=Dist(a,z);
   if(distance>.001){
    double fx,fy;link.ForceAt(link.A.Body==o?link.A:link.B,out fx,out fy);
    ForceArrow(g,c,fx,fy,scale,Color.DarkSlateBlue,link.Title);
   }
  }
  if(o.Air){ForceArrow(g,c,p.TangentialForce,-p.OutwardForce,scale,red,"F");return;}
  ForceArrow(g,c,nx*s.Normal,ny*s.Normal,scale,Color.DarkGreen,"N");
  ForceArrow(g,c,tx*s.Friction,ty*s.Friction,scale,Color.DarkMagenta,"f");
  ForceArrow(g,c,tx*s.Spring,ty*s.Spring,scale,Color.RoyalBlue,"kx");
  ForceArrow(g,c,tx*p.TangentialForce+ty*p.OutwardForce,ty*p.TangentialForce-tx*p.OutwardForce,scale,red,"F");
  ForceArrow(g,c,tx*p.Contact,ty*p.Contact,scale,Color.DarkCyan,"接触力");
 }
 void ForceArrow(Graphics g,PointF c,double x,double y,double scale,Color color,string name){
  if(Math.Abs(x)+Math.Abs(y)<1e-8)return;
  var end=new PointF((float)(c.X+x*scale),(float)(c.Y+y*scale));
  using(var cap=new AdjustableArrowCap(4,5))
  using(var pen=new Pen(color,2)){
   pen.CustomEndCap=cap;
   g.DrawLine(pen,c,end);
  }
  if(name.Length>0){
   float labelX=x<0?end.X-15*name.Length:end.X+3;
   float labelY=y<=0?end.Y-19:end.Y+3;
   TextAt(g,name,labelX,labelY,color,10);
  }
 } void Check(){
  Intro.SavePreview();
  Opacity=0;ShowInTaskbar=false;Show();
  if(rails.Count+blocks.Count+points.Count+connections.Count!=0)throw new Exception("Blank startup");
  using(var img=new Bitmap(Width,Height)){DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("blank.png");}
  var slope=new Rail{A=new PointF(205,225),B=new PointF(515,425),S=.25,D=.18};
  rails.Add(slope);rails.Add(new Rail{A=slope.B,B=new PointF(735,425)});
  Place(slope,115);b=null;r=rails[1];Mode(0);Inspect();
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,550,425,0));
  panel.Controls.OfType<NumericUpDown>().First().Value=.65m;
  if(rails[1].S!=.65||rails[0].S!=.25)throw new Exception();
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,550,425,0));
  using(var img=new Bitmap(Width,Height)){DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("sandbox.png");}
  Tick(1500);if(blocks[0].R!=rails[1])throw new Exception();
  panel.Controls.OfType<NumericUpDown>().ElementAt(2).Value=-85;
  Refresh();
  if(r.B.Y*zoom+ty>ClientSize.Height-90||Math.Abs(r.Angle+85)>.01)throw new Exception();
  rails.Clear();blocks.Clear();
  var upper=new Rail{A=new PointF(100,220),B=new PointF(260,220),S=0,D=0};
  var lower=new Rail{A=new PointF(100,420),B=new PointF(800,420),S=0,D=0,E=0};
  rails.Add(upper);rails.Add(lower);Place(upper,150);
  b.P.V=2;b.P.V0=2;
  Tick(200);
  if(!b.Air||Math.Abs(b.VX-2)>1e-8||b.VY<=0)throw new Exception("Flight");
  Tick(700);
  if(b.Air||b.R!=lower||Math.Abs(b.P.V-2)>1e-8)throw new Exception("Landing");
  b.Reset();if(b.Air||b.R!=upper)throw new Exception("Reset");
  rails.Clear();blocks.Clear();
  var floor=new Rail{A=new PointF(100,400),B=new PointF(800,400),S=0,D=0};
  var wall=new Rail{A=new PointF(400,200),B=new PointF(400,500),E=0};
  rails.Add(floor);rails.Add(wall);Place(floor,100);b.P.V=10;b.P.Force=10;
  Tick(1000);
  if(b.Center.X>380.01||Math.Abs(b.P.V)>1e-8)throw new Exception("Wall collision");
  b.Reset();b.P.Force=0;b.P.V=10;wall.E=.5;
  Tick(300);if(Math.Abs(b.P.V+5)>1e-7)throw new Exception("Wall rebound");
  // Perfectly elastic unequal-mass collision: 1 kg at 6 m/s into 2 kg at rest.
  rails.Clear();blocks.Clear();rails.Add(floor);
  Place(floor,100);var one=b;one.E=1;one.P.V=6;
  Place(floor,200);var two=b;two.E=1;two.P.Mass=2;
  Tick(150);
  if(Math.Abs(one.P.V+2)>1e-7||Math.Abs(two.P.V-4)>1e-7)throw new Exception("Elastic masses");
  one.Reset();two.Reset();one.E=two.E=0;one.P.V=6;two.P.V=0;
  Tick(150);if(Math.Abs(one.P.V-2)>1e-7||Math.Abs(two.P.V-2)>1e-7)throw new Exception("Inelastic masses");
  rails.Clear();blocks.Clear();rails.Add(floor);PlaceAir(new PointF(300,220));
  floor.E=.7;Tick(700);
  if(!b.Air||b.VY>=0)throw new Exception("Air rebound");
  Tick(7000);if(b.Air||b.R!=floor)throw new Exception("Bounce settling");
  b.Reset();if(!b.Air||b.Flight.Y!=220)throw new Exception("Air reset");
  rails.Clear();blocks.Clear();connections.Clear();
  PlaceAir(new PointF(500,300));gravity=0;b.P.G=0;
  var spring=new Connection{A=new LinkEnd{Anchor=new PointF(340,300)},B=new LinkEnd{Body=b},Kind=ConnectionKind.Spring,Length=1,K=20};
  connections.Add(spring);UpdateSpringForces();
  if(Math.Abs(spring.Load-20)>1e-7||Math.Abs(b.LinkX+20)>1e-7)throw new Exception("Spring force");
  var before=b.Center;b.P.Force=20;UpdateSpringForces();Tick(100);
  if(Dist(b.Center,before)>.001)throw new Exception("Balanced spring");
  pendingChange=new ForceChange{Body=b,Remaining=2};
  Tick(1);
  if(b.P.Force!=20)throw new Exception("Early force change");
  Tick(16);
  if(b.P.Force!=0||Math.Abs(b.P.T-.102)>1e-9||b.VX!=0)throw new Exception("Force change timing");
  if(previous.Spring!=changed.Spring||previous.Length!=changed.Length||previous.VX!=changed.VX||
     previous.AX!=0||Math.Abs(changed.AX+20)>1e-7)throw new Exception("Instant comparison");
  if(Math.Abs(spring.Load-20)>1e-7)throw new Exception("Instantaneous spring force");
  Tick(1);
  if(b.VX>=0||spring.Load>=changed.Spring)throw new Exception("Spring acceleration");
  using(var img=new Bitmap(Width,Height)){
   DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("instant.png");
  }
  showComparison=false;
  Tick(98);
  connections.Clear();b.Reset();b.P.G=9.8;
  var rope=new Connection{A=new LinkEnd{Anchor=new PointF(500,220)},B=new LinkEnd{Body=b},Kind=ConnectionKind.Rope,Length=2};
  connections.Add(rope);Tick(100);
  if(rope.Load!=0||b.VY<=0)throw new Exception("Slack rope");
  Tick(600);
  if(rope.Distance>2.001||Math.Abs(b.VY)>.01||Math.Abs(rope.Load-9.8)>.3)throw new Exception("Taut rope");
  connections.Clear();b.Reset();b.P.G=9.8;b.VX=2;
  var rod=new Connection{A=new LinkEnd{Anchor=new PointF(500,220)},B=new LinkEnd{Body=b},Kind=ConnectionKind.Rod,Length=1};
  connections.Add(rod);Tick(1500);
  if(Math.Abs(rod.Distance-1)>.001)throw new Exception("Rod length");
  connections.Clear();blocks.Clear();
  PlaceAir(new PointF(320,300));var left=b;
  PlaceAir(new PointF(480,300));var right=b;
  var pair=new Connection{A=new LinkEnd{Body=left},B=new LinkEnd{Body=right},Kind=ConnectionKind.Spring,Length=1,K=20};
  connections.Add(pair);CompareWorker(100);
  if(left.VX<=0||right.VX>=0||Math.Abs(left.VX+right.VX)>.0001)throw new Exception("Two body spring");
  selectedLink=pair;b=null;r=null;Inspect();Refresh();
  using(var img=new Bitmap(Width,Height)){DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("connections.png");}
  connections.Clear();Mode(4);SelectConnectionEnd(left.Center);SelectConnectionEnd(right.Center);
  if(connections.Count!=1||selectedLink.Kind!=ConnectionKind.Rope)throw new Exception("Connect UI");
  Delete();if(connections.Count!=0||blocks.Count!=2)throw new Exception("Delete link");
  blocks.Clear();rails.Clear();gravity=9.8;
  PlaceAir(new PointF(350,420));left=b;
  PlaceAir(new PointF(410,420));right=b;right.P.Mass=2;
  Mode(7);OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,380,220,0));
  Mode(4);SelectConnectionEnd(left.Center);SelectConnectionEnd(points[0].Point);SelectConnectionEnd(right.Center);
  var pulley=selectedLink;
  CompareWorker(100);
  if(pulley.Wheel==null||left.VY>=0||right.VY<=0||Math.Abs(pulley.Distance-pulley.Length)>.001)throw new Exception("Pulley");
  if(Math.Abs(pulley.Load-13.07)>.5)throw new Exception("Pulley tension "+pulley.Load);
  blocks.Clear();connections.Clear();points.Clear();selectedLink=null;
  var first=new Rail{A=new PointF(100,250),B=new PointF(320,450)};
  var second=new Rail{A=new PointF(500,400),B=new PointF(750,400)};
  rails.Add(first);rails.Add(second);Mode(8);JoinRails(first.B);JoinRails(second.A);
  if(first.B!=second.A||second.L!=250)throw new Exception("Joint");
  Place(first,100);analysis=true;axisAngle=first.Angle;Inspect();Refresh();
  using(var img=new Bitmap(Width,Height)){DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("analysis.png");}
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();
  PlaceAir(new PointF(550,510));
  var hanging=b;
  Refresh();Mode(6);OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,550,270,0));
  Mode(4);SelectConnectionEnd(hanging.Center);SelectConnectionEnd(points[0].Point);
  var ropeAngle=angleFields.Values.Single();
  ropeAngle.Value=-25;
  if(Math.Abs(selectedLink.Distance-3)>.0001||Math.Abs(AngleOf(selectedLink,selectedLink.A)+25)>.001)throw new Exception("Angle");
  Tick(500);
  if(ropeAngle.Value==-25)throw new Exception("Live angle");
  ResetScene();ropeAngle=angleFields.Values.Single();
  if(Math.Abs(ropeAngle.Value+25)>.001m)throw new Exception("Angle reset");
  groups[0].PerformClick();if(tools[1].Visible||!tools[4].Visible)throw new Exception("Tools");
  groups[0].PerformClick();toggleTools.PerformClick();if(tools[4].Visible)throw new Exception("Collapse");
  toggleTools.PerformClick();Refresh();
  using(var img=new Bitmap(Width,Height)){DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("angle.png");}
  foreach(var kind in new[]{ConnectionKind.Spring,ConnectionKind.Rod}){
   selectedLink.Kind=kind;Inspect();angleFields.Values.Single().Value=45;
   if(Math.Abs(selectedLink.Distance-3)>.0001||Math.Abs(AngleOf(selectedLink,selectedLink.A)-45)>.001)throw new Exception("Link angle");
  }
  selectedLink= pulley;Inspect();
  angleFields[pulley.A].Value=-30;angleFields[pulley.B].Value=30;
  if(Math.Abs(AngleOf(pulley,pulley.A)+30)>.001||Math.Abs(AngleOf(pulley,pulley.B)-30)>.001)throw new Exception("Pulley angles");
  selectedLink=null;blocks.Clear();connections.Clear();points.Clear();
  PlaceAir(new PointF(450,370));Refresh();
  var focus=ZoomFocus();
  zoomIn.PerformClick();Refresh();
  if(Math.Abs(zoom-1.25)>1e-5||Dist(focus,ZoomFocus())>.01)throw new Exception("Zoom focus");
  var click=Point.Round(focus);
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,click.X,click.Y,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,click.X+50,click.Y,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,click.X+50,click.Y,0));
  if(b==null||Math.Abs(b.Center.X-490)>.01)throw new Exception("Zoom drag");
  zoomOut.PerformClick();Refresh();
  if(Math.Abs(zoom-1)>.001)throw new Exception("Zoom out");
  fit.PerformClick();Refresh();
  if(!autoFit||manualZoom||zoom<=1||zoom>5||Dist(ZoomFocus(),new PointF((CanvasLeft+ClientSize.Width-270)/2f,(153+CanvasBottom)/2f))>.01)throw new Exception("Fit");
  float savedX=tx;
  b.Flight.X+=60;Refresh();
  if(!autoFit||Math.Abs(tx-savedX+60*zoom)>.01)throw new Exception("Auto fit motion");
  b.Flight.X-=60;Refresh();
  var near=b.Flight;
  b.P.Force=1000;Refresh();
  var tip=ForceTip(b);
  if(!InCanvas(new PointF(tip.X*zoom+tx,tip.Y*zoom+ty)))throw new Exception("Force overflow");
  b.P.Force=0;
  points.Add(new LinkEnd{Anchor=near});
  b.Flight=new PointF(99000000,-99000000);Refresh();
  if(!(zoom>0)||!InCanvas(new PointF(b.Center.X*zoom+tx,b.Center.Y*zoom+ty)))throw new Exception("Extreme fit");
  points.Clear();b.Flight=near;Refresh();
  float fitX=tx,fitY=ty;
  var original=b.Center;
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,700,500,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,760,530,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,760,530,0));
  if(autoFit||!manualZoom||panning||tx!=fitX+60||ty!=fitY+30||b.Center!=original)throw new Exception("Pan");
  FitCanvas();Refresh();
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();
  rails.Add(new Rail{A=new PointF(215,440),B=new PointF(865,440)});
  Refresh();
  foreach(int x in new[]{425,470}){
   tools[2].PerformClick();
   OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,x,440,0));
   OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,x,440,0));
   panel.Controls.OfType<CheckBox>().First().Checked=true;
   panel.Controls.OfType<NumericUpDown>().ElementAt(5).Value=x==425?.1m:.3m;
  }
  tools[9].PerformClick();
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,425,423,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,497,369,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,497,369,0));
  if(b.P.Force!=5||Math.Abs(b.P.ForceAngle-36.87)>.001)throw new Exception("Force drag");
  panel.Controls.OfType<NumericUpDown>().ElementAt(4).Value=37;
  analysis=true;axisAngle=0;forceIndex=3;Inspect();Refresh();
  var abLeft=blocks[0];var abRight=blocks[1];
  double expected=(5*Math.Cos(37*Math.PI/180)-.1*(9.8-5*Math.Sin(37*Math.PI/180))-.3*9.8)/2;
  if(Math.Abs(abLeft.P.Read().A-expected)>1e-8||Math.Abs(abRight.P.Read().A-expected)>1e-8)throw new Exception("AB acceleration");
  using(var img=new Bitmap(Width,Height)){DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("force.png");}
  Tick(1000);
  if(Math.Abs(abLeft.P.V-expected)>1e-7||Math.Abs(abRight.P.V-expected)>1e-7||Math.Abs(abRight.Pos-abLeft.Pos-40)>.001)throw new Exception("AB motion");
  if(Math.Abs(abRight.P.Contact-expected-2.94)>1e-7)throw new Exception("AB contact");
  ResetScene();abLeft.P.ForceAngle=-37;Tick(100);
  if(abLeft.P.V!=0||abRight.P.V!=0)throw new Exception("AB static");
  CheckAnalysis();
  CheckRods();
  CheckBalls();
  CheckEnergy();
  rails.Clear();points.Clear();blocks.Clear();connections.Clear();
  var stage=new Rail{A=new PointF(210,420),B=new PointF(735,420),S=0,D=0};
  rails.Add(stage);Place(stage,310);
  var slider=b;
  Mode(3);SelectConnectionEnd(new PointF(280,403));SelectConnectionEnd(slider.Center);
  selectedLink.Length=2;selectedLink.K=20;slider.P.Force=20;
  b=slider;selectedLink=null;Inspect();
  trailView.Checked=true;
  Tick(200);
  if(b.Trail.Count!=3||b.P.V!=0)throw new Exception("Spring equilibrium");
  pendingChange=new ForceChange{Body=slider};
  ApplyChange();
  Tick(250);
  if(b.Trail.Count!=5||b.P.V>=0||b.Trail[4].X>=b.Trail[3].X)throw new Exception("Trail timing");
  ResetScene();
  if(b.Trail.Count!=0||b.P.Force!=0||b.P.T!=0)throw new Exception("Reset after force change");
  CheckScheduler();
  CheckExtras();
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();selectedLink=null;
  var springWall=new Rail{Wall=true,A=new PointF(280,520),B=new PointF(280,210)};
  rails.Add(springWall);
  PlaceAir(new PointF(520,365));
  var box=b;
  foreach(bool wallFirst in new[]{true,false}){
   Mode(3);
   var wallClick=new PointF(283,240);
   SelectConnectionEnd(wallFirst?wallClick:box.Center);
   SelectConnectionEnd(wallFirst?box.Center:wallClick);
   var mounted=connections.Single();
   if(mounted.Load!=0||AngleOf(mounted,wallFirst?mounted.B:mounted.A)!=90)
    throw new Exception("Wall spring alignment");
   connections.Clear();selectedLink=null;
  }
  Console.WriteLine("Horizontal zero-load spring OK");
  CheckSpringImpact();
  Console.WriteLine("Physics, pulley, joint, analysis, angle, toolbar, zoom, pan, force drag, spring, trails, rods and balls OK");
 }
 void CheckAnalysis(){
  rails.Clear();blocks.Clear();connections.Clear();points.Clear();
  selectedPoint=null;selectedLink=null;
  var floor=new Rail{A=new PointF(200,400),B=new PointF(850,400),S=0,D=0};
  rails.Add(floor);
  Place(floor,225);var left=b;
  Place(floor,265);
  b=left;b.P.Force=5;b.P.ForceAngle=37;
  b.SurfaceMu=.1;blocks[1].SurfaceMu=.3;
  foreach(var body in blocks)body.Bind();
  analysis=false;Inspect();
  panel.Controls.OfType<CheckBox>().Last().Checked=true;
  if(!analysis||panel.Bottom>496)throw new Exception("Analysis controls");
  Refresh();
  forceIndex=3;
  checkingPaints=true;paintCount=0;
  var watch=System.Diagnostics.Stopwatch.StartNew();
  for(int frame=0;frame<80;frame++){Tick(16);Update();}
  watch.Stop();checkingPaints=false;
  Console.WriteLine("80 frames: "+watch.ElapsedMilliseconds+" ms, paints: "+paintCount);
  if(paintCount<80||paintCount>160)throw new Exception("Repeated parent paints");
  SetEnergyVisible(true);
  Tick(50);
  int count=readings.Count;
  var field=panel.Controls.OfType<NumericUpDown>().Last();
  field.Value=30;
  if(axisAngle!=30||count<2||readings.Count!=count)throw new Exception("Axis cleared history");
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,ClientSize.Width-120,708,0));
  Simulation.Launch(b);Refresh();
  if(chosenForce!="外力"||forceIndex!=1)throw new Exception("Force selection after launch");
  SetEnergyVisible(false);
  blocks.Clear();rails.Clear();
  PlaceAir(new PointF(390,410),16);Inspect();Refresh();
  if(panel.Bottom>496)throw new Exception("Ball analysis overlap");
  using(var image=new Bitmap(Width,Height)){
   DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save("ball-analysis.png");
  }
  var toggle=panel.Controls.OfType<CheckBox>().Last();
  int controls=panel.Controls.Count;
  for(int i=0;i<20;i++){
   toggle.Checked=false;
   toggle.Checked=true;
   if(panel.Controls.Count!=controls||toggle.IsDisposed)throw new Exception("Analysis toggle leaked controls");
  }
  var originalSize=Size;
  Size=MinimumSize;
  Refresh();
  if(panel.Right>ClientSize.Width||panel.Bottom>496||640+21*VisibleForceRows>ClientSize.Height-54)
   throw new Exception("Compact analysis layout");
  Size=originalSize;
  toggle.Checked=false;
  axisAngle=0;
 }
 void CheckSpringImpact(){
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();
  trailView.Checked=false;SetEnergyVisible(false);
  PlaceAir(new PointF(300,360),10);
  var striker=b;striker.P.Force=1000;striker.P.G=0;
  PlaceAir(new PointF(340,360),10);
  var hub=b;hub.P.Mass=.01;hub.P.G=0;
  for(int i=0;i<16;i++){
   PlaceAir(new PointF(380+25*i,360),10);
   b.P.G=0;
   var spring=new Connection{Kind=ConnectionKind.Spring,A=new LinkEnd{Body=hub},B=new LinkEnd{Body=b},K=1000,Damping=100};
   spring.Length=spring.Distance;
   connections.Add(spring);
  }
  var sim=Live();
  sim.Advance(26);
  Console.WriteLine("1000 N impact: hub vx="+hub.VX);
  if(!(Math.Abs(hub.VX)<1000)||hub.VX==0)throw new Exception("Spring impact diverged");
  sim.Advance(24);
  foreach(var o in blocks)o.Reset();
  foreach(var link in connections)link.Damping=0;
  var workerCopy=Simulation.Fork(this);
  workerCopy.Advance(500);
  workerCopy.Publish(this);
  striker.P.Force=0;
  double energy=MeasureEnergy(0).Total;
  workerCopy=Simulation.Fork(this);
  workerCopy.Advance(2000);
  workerCopy.Publish(this);
  double later=MeasureEnergy(0).Total;
  Console.WriteLine("Undamped after release: "+energy+" -> "+later+" J");
  if(!(later<=energy*1.15))throw new Exception("Spring energy runaway");
  var before=striker.Center;
  striker.VX=double.NaN;
  SingleStep();
  if(striker.Center!=before)throw new Exception("Invalid frame published");
  striker.Reset();
 }
 void CheckBalls(){
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();
  analysis=false;gravity=9.8;
  var floor=new Rail{A=new PointF(210,550),B=new PointF(760,550),S=0,D=0,E=1};
  rails.Add(floor);
  tools[11].PerformClick();
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,365,550,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,365,550,0));
  if(!b.Ball||b.Center.Y!=534)throw new Exception("Ball placement");
  panel.Controls.OfType<NumericUpDown>().Last().Value=.25m;
  if(b.Center.Y!=530)throw new Exception("Ball radius");
  var ball=b;
  Place(floor,215,20);
  ball.E=b.E=1;ball.P.V=3;
  Tick(150);
  if(Math.Abs(b.P.V-3)>1e-6||Math.Abs(ball.P.V)>1e-6)throw new Exception("Ball collision");
  blocks.Clear();
  PlaceAir(new PointF(410,440),16);
  Tick(540);
  if(b.VY>=0)throw new Exception("Ball rebound");
  blocks.Clear();rails.Clear();
  PlaceAir(new PointF(400,300),16);
  PlaceAir(new PointF(420,320),16);
  ResolveBlockCollisions();
  if(Math.Abs(Dist(blocks[0].Center,b.Center)-32)>.001)throw new Exception("Ball diagonal contact");
  blocks.Clear();
  points.Add(new LinkEnd{Anchor=new PointF(450,240)});
  PlaceAir(new PointF(560,350),16);
  var first=b;
  PlaceAir(new PointF(480,490),16);
  var second=b;
  Mode(5);SelectConnectionEnd(points[0].Point);SelectConnectionEnd(first.Center);
  Mode(5);SelectConnectionEnd(first.Center);SelectConnectionEnd(second.Center);
  if(connections.Count!=2||connections.Any(c=>!c.A.Offset.IsEmpty||!c.B.Offset.IsEmpty))
   throw new Exception("Double pendulum");
  trailView.Checked=true;
  CompareWorker(600);
  if(connections.Any(c=>Math.Abs(c.Distance-c.Length)>.002)||first.VX>=0)
   throw new Exception("Double pendulum motion");
  using(var img=new Bitmap(Width,Height)){
   DrawToBitmap(img,new Rectangle(0,0,Width,Height));img.Save("balls.png");
  }
 }
}
