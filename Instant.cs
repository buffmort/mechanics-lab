using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

partial class Desk {
 class ForceChange {
  public Block Body;
  public int Remaining;
  public double Force,Angle;
 }
 class Instant {
  public double Time,VX,VY,AX,AY,Spring,Length,Extension,Elastic;
  public int Springs;
  public List<ForceVector> Forces;
 }
 ForceChange pendingChange;
 Instant previous,changed;

 bool showComparison;
 Block comparisonBody;
 Panel changePanel;
 void CloseChangePanel(){
  if(changePanel==null)return;
  changePanel.Dispose();
  changePanel=null;
  panel.Visible=true;
  Invalidate();
 }
 void ConfigureChange(){
  PausePhysics();
  if(changePanel!=null){CloseChangePanel();return;}
  if(b==null){note.Text="先选中物块或小球，再点「外力突变」。";return;}
  if(connections.Any(c=>c.Kind!=ConnectionKind.Spring)){
   note.Text="瞬时对比支持弹簧和自由物块。细绳、杆的约束力需经过时间步求解。";
   return;
  }
  var current=pendingChange!=null&&pendingChange.Body==b?pendingChange:null;
  changePanel=new Panel{BackColor=paper,Bounds=new Rectangle(ClientSize.Width-250,190,238,300),
    Anchor=AnchorStyles.Top|AnchorStyles.Right};
  Controls.Add(changePanel);
  panel.Visible=false;
  changePanel.Controls.Add(new Label{Text="当前外力  "+N(b.P.Force)+" N   θ = "+N(b.P.ForceAngle)+"°",
    Bounds=new Rectangle(0,4,230,30)});
  var delay=ChangeField("延时 / ms",42,current==null?0:current.Remaining,0,600000,0);
  var force=ChangeField("新力 F / N",82,current==null?0:(decimal)current.Force,-1000,1000,3);
  var angle=ChangeField("力角 θ / °",122,(decimal)(current==null?b.P.ForceAngle:current.Angle),-180,180,3);
  changePanel.Controls.Add(new Label{Text="延时 0 立即改变，F = 0 撤力。",Bounds=new Rectangle(0,166,235,34)});
  var apply=new Button{Text="执行",Bounds=new Rectangle(120,205,106,34),FlatStyle=FlatStyle.Flat};
  var cancel=new Button{Text="取消",Bounds=new Rectangle(0,205,106,34),FlatStyle=FlatStyle.Flat};
  changePanel.Controls.Add(apply);changePanel.Controls.Add(cancel);
  cancel.Click+=delegate{pendingChange=null;CloseChangePanel();};
  apply.Click+=delegate{
   pendingChange=new ForceChange{Body=b,Remaining=(int)delay.Value,Force=(double)force.Value,Angle=(double)angle.Value};
   CloseChangePanel();
   if(pendingChange.Remaining==0)ApplyChange();
   else{Mode(0);elapsed.Restart();timer.Start();}
  };
  note.Text="设置突变时间和外力，点击执行。";
  Invalidate();
 }
 NumericUpDown ChangeField(string label,int y,decimal value,int min,int max,int decimals){
  changePanel.Controls.Add(new Label{Text=label,Bounds=new Rectangle(0,y+3,112,28)});
  var input=new NumericUpDown{Minimum=min,Maximum=max,DecimalPlaces=decimals,Value=value,
   BackColor=paper,Bounds=new Rectangle(117,y,107,28)};
  changePanel.Controls.Add(input);
  return input;
 }
 Instant ReadInstant(Block body){
  UpdateSpringForces();
  UpdateContactForces();
  var p=body.P;
  var forces=Forces(body);
  double angle=body.R.Angle*Math.PI/180;
  var result=new Instant{Forces=forces,Time=p.T,
   VX=body.Air?body.VX:p.V*Math.Cos(angle),VY=body.Air?-body.VY:p.V*Math.Sin(angle),
   AX=forces.Sum(f=>f.X)/p.Mass,AY=-forces.Sum(f=>f.Y)/p.Mass,
   Spring=Math.Sqrt(body.LinkX*body.LinkX+body.LinkY*body.LinkY)};
  foreach(var link in connections){
   if(link.Kind!=ConnectionKind.Spring||(link.A.Body!=body&&link.B.Body!=body))continue;
   result.Springs++;
   result.Length=link.Distance;
   result.Extension=link.Distance-link.Length;
   result.Elastic=link.K*result.Extension;
  }
  return result;
 }
 void ApplyChange(){
  PausePhysics();
  var change=pendingChange;
  pendingChange=null;
  b=change.Body;
  selectedLink=null;selectedPoint=null;r=b.Air?null:b.R;
  previous=ReadInstant(b);
  b.P.Force=change.Force;
  b.P.ForceAngle=change.Angle;
  changed=ReadInstant(b);
  Inspect();
  comparisonBody=b;
  showComparison=true;
  FitCanvas();
  note.Text="突变前后同一时刻。点「+ 1 ms」观察变化，点「开始」继续运动。";
 }
 void DrawComparison(Graphics g,int right){
  int left=CanvasLeft+10,top=CanvasBottom+8;
  g.DrawLine(Pens.Tan,left,top-4,right-10,top-4);
  var frames=new[]{previous,changed,ReadInstant(b)};
  string[] labels={"时刻 / s","外力 / N","弹簧形变 / m","弹簧合力 / N","速度 / m·s⁻¹","加速度 / m·s⁻²"};
  string[] titles={"突变前","突变后","当前"};
  int width=(right-left-118)/3;
  for(int row=0;row<labels.Length;row++)TextAt(g,labels[row],left,top+23+row*21,ink,10);
  for(int i=0;i<frames.Length;i++){
   int x=left+118+i*width;
   var frame=frames[i];
   TextAt(g,titles[i],x,top,i==1?red:ink,11);
   var external=frame.Forces.First(f=>f.Name=="外力");
   string[] values={frame.Time.ToString("0.000"),Pair(external.X,-external.Y),
    frame.Springs==1?Precise(frame.Extension):"—",Precise(frame.Spring),
    Pair(frame.VX,frame.VY),Pair(frame.AX,frame.AY)};
   for(int row=0;row<values.Length;row++)TextAt(g,values[row],x,top+23+row*21,row==3?Color.RoyalBlue:ink,10);
  }
 }
 string Precise(double value){return value.ToString("0.######");}
 string Pair(double x,double y){return "("+Precise(x)+", "+Precise(y)+")";}
}
