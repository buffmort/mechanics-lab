using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class Desk {
 Button energyButton;
 bool energyVisible;
 int energySteps;
 double energyZero;
 readonly List<EnergyReading> readings=new List<EnergyReading>();
 int CanvasBottom {get{return ClientSize.Height-57-(energyVisible||showComparison?165:0);}}

 void ShowEnergy(){
  SetEnergyVisible(!energyVisible);
 }
 void SetEnergyVisible(bool visible){
  showComparison=false;
  energyVisible=visible;
  energyButton.BackColor=visible?ink:paper;
  energyButton.ForeColor=visible?paper:ink;
  ResetEnergy();
  FitCanvas();
 }
 void ResetEnergy(){
  readings.Clear();energySteps=0;
  if(!energyVisible||blocks.Count==0)return;
  energyZero=blocks.Max(o=>(double)o.Center.Y);
  foreach(var rail in rails.Where(a=>!a.Wall))energyZero=Math.Max(energyZero,Math.Max(rail.A.Y,rail.B.Y));
  foreach(var link in connections.Where(c=>c.Kind==ConnectionKind.Rod&&!c.A.Free&&!c.B.Free)){
   var pin=link.A.Body==null?link.A:link.B.Body==null?link.B:null;
   if(pin==null)continue;
   var body=pin==link.A?link.B.Body:link.A.Body;
   if(body==null)continue;
   double reach=link.Length;
   foreach(var other in connections.Where(c=>c!=link&&c.Kind==ConnectionKind.Rod&&c.A.Body!=null&&c.B.Body!=null))
    if(other.A.Body==body||other.B.Body==body)reach=Math.Max(reach,link.Length+other.Length);
   energyZero=Math.Max(energyZero,pin.Point.Y+80*reach);
  }
  readings.Add(MeasureEnergy(energyZero));
 }
 void SampleEnergy(){
  if(!energyVisible||blocks.Count==0)return;
  if(++energySteps<10)return;
  energySteps=0;
  readings.Add(MeasureEnergy(energyZero));
  if(readings.Count>401)readings.RemoveAt(0);
 }
 struct EnergyReading {
  public double Kinetic,Gravity,Elastic;
  public double Total {get{return Kinetic+Gravity+Elastic;}}
 }
 EnergyReading MeasureEnergy(double zero){
  var result=new EnergyReading();
  foreach(var body in blocks){
   var p=body.P;
   double speedSquared=body.Air?body.VX*body.VX+body.VY*body.VY:p.V*p.V;
   result.Kinetic+=.5*p.Mass*speedSquared;
   result.Gravity+=p.Mass*p.G*(zero-body.Center.Y)/80;
   result.Elastic+=.5*p.K*p.X*p.X;
  }
  foreach(var link in connections)if(link.Kind==ConnectionKind.Spring){
   double extension=link.Distance-link.Length;
   result.Elastic+=.5*link.K*extension*extension;
  }
  return result;
 }
 void DrawEnergy(Graphics g,int right){
  int left=CanvasLeft+12,top=CanvasBottom+8;
  g.DrawLine(Pens.Tan,CanvasLeft,top-4,right-9,top-4);
  if(blocks.Count==0){TextAt(g,"放置物块或小球后即可观察能量。",left,top+20,ink);return;}
  var value=MeasureEnergy(energyZero);
  double[] current={value.Kinetic,value.Gravity,value.Elastic,value.Total};
  var colors=new[]{Color.Teal,Color.FromArgb(183,100,18),Color.Purple,ink};
  string[] labels={"动能","重力势能","弹性势能","总机械能"};
  double min=Math.Min(0,Math.Min(value.Gravity,value.Total));
  double max=Math.Max(.01,current.Max());
  foreach(var row in readings){
   min=Math.Min(min,Math.Min(row.Gravity,row.Total));
   max=Math.Max(max,Math.Max(row.Total,Math.Max(row.Kinetic,row.Elastic)));
  }
  TextAt(g,"全场能量 / J",left,top,ink,11);
  int chart=left+235,span=right-chart-20;
  TextAt(g,"最近 4 秒",chart,top,ink,10);
  float baseline=(float)(-min/(max-min));
  for(int i=0;i<4;i++){
   int y=top+28+i*29;
   TextAt(g,labels[i],left,y,colors[i],10);
   TextAt(g,current[i].ToString("0.00"),left+82,y,ink,10);
   int width=78;
   float origin=left+144+width*baseline;
   float length=(float)(current[i]*width/(max-min));
   g.FillRectangle(Brushes.Wheat,left+144,y+6,width,7);
   using(var fill=new SolidBrush(colors[i]))g.FillRectangle(fill,Math.Min(origin,origin+length),y+6,Math.Abs(length),7);
  }
  int upper=top+26,bottom=top+138;
  for(int i=0;i<=4;i++){
   g.DrawLine(Pens.Tan,chart+i*span/4,upper,chart+i*span/4,bottom);
   g.DrawLine(Pens.Tan,chart,upper+i*28,chart+span,upper+i*28);
  }
  if(readings.Count<2)return;
  Func<EnergyReading,double>[] series={v=>v.Kinetic,v=>v.Gravity,v=>v.Elastic,v=>v.Total};
  for(int i=0;i<series.Length;i++){
   if(i==2&&readings.All(v=>v.Elastic==0))continue;
   var samples=readings.Select((v,j)=>new PointF(chart+j*span/400f,
     bottom-(float)((series[i](v)-min)/(max-min))*(bottom-upper))).ToArray();
   using(var pen=new Pen(colors[i],i==3?1.5f:2.3f))g.DrawLines(pen,samples);
  }
 }
 void CheckEnergy(){
  blocks.Clear();points.Clear();rails.Clear();connections.Clear();
  points.Add(new LinkEnd{Anchor=new PointF(480,240)});
  PlaceAir(new PointF(630,305),16);
  var first=b;
  PlaceAir(new PointF(738,422),16);
  var second=b;
  Mode(5);SelectConnectionEnd(points[0].Point);SelectConnectionEnd(first.Center);
  Mode(5);SelectConnectionEnd(first.Center);SelectConnectionEnd(second.Center);
  ShowEnergy();
  if(blocks.Count!=2||connections.Count!=2||!energyVisible)throw new Exception("Manual pendulum");
  var upper=connections[0];
  SetAngle(upper,upper.B,45);
  if(connections.Any(c=>Math.Abs(c.Distance-c.Length)>.001))throw new Exception("Pendulum angle edit");
  SetAngle(upper,upper.B,Math.Atan2(150,65)*180/Math.PI);
  ResetEnergy();
  var initial=MeasureEnergy(energyZero);
  Tick(4000);
  var later=MeasureEnergy(energyZero);
  if(readings.Count!=401||later.Kinetic<=0||Math.Abs(initial.Total-later.Total)>initial.Total*.05)
   throw new Exception("Pendulum energy");
  using(var image=new Bitmap(Width,Height)){
   DrawToBitmap(image,new Rectangle(0,0,image.Width,image.Height));image.Save("energy.png");
  }
  ResetScene();
  if(readings.Count!=1||blocks.Any(o=>o.P.T!=0))throw new Exception("Energy reset");
  ShowEnergy();
 }
}
