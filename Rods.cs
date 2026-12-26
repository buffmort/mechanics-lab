using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

partial class Desk {
 LinkEnd movingEnd;
 PointF rodStartA,rodStartB;

 Rail SupportAt(PointF point){
  return rails.LastOrDefault(a=>SegmentDistance(a.A,a.B,point)<=14/zoom);
 }
 LinkEnd RodEnd(PointF point){
  var node=points.LastOrDefault(q=>Dist(q.Point,point)<(q.Pulley?20:12)/zoom);
  if(node!=null)return node;
  foreach(var body in blocks.AsEnumerable().Reverse()){
   var center=body.Center;
   double angle=body.Air?0:body.R.Angle*Math.PI/180;
   double dx=point.X-center.X,dy=point.Y-center.Y;
   double x=dx*Math.Cos(angle)-dy*Math.Sin(angle);
   double y=dx*Math.Sin(angle)+dy*Math.Cos(angle);
   if(body.Ball){
    double distance=Math.Sqrt(x*x+y*y);
    if(distance>body.Radius+4)continue;
    var ballEnd=new LinkEnd{Body=body};
    if(distance>body.Radius*.5)
     ballEnd.Offset=new PointF((float)(x*body.Radius/distance),(float)(y*body.Radius/distance));
    return ballEnd;
   }
   if(Math.Abs(x)>24||Math.Abs(y)>21)continue;
   var end=new LinkEnd{Body=body};
   if(x*x+y*y<=81)return end;
   x=Math.Max(-20,Math.Min(20,x));
   y=Math.Max(-17,Math.Min(17,y));
   if(20-Math.Abs(x)<17-Math.Abs(y))x=x<0?-20:20;
   else y=y<0?-17:17;
   end.Offset=new PointF((float)x,(float)y);
   return end;
  }
  var rail=SupportAt(point);
  var result=new LinkEnd{Free=rail==null};
  result.Mount(point,rail);
  return result;
 }
 void MountPulley(PointF point){
  var pulley=new LinkEnd{Pulley=true};
  pulley.Mount(point,SupportAt(point));
  points.Add(pulley);
  foreach(var link in connections.Where(c=>c.Kind==ConnectionKind.Rod)){
   if(CanMount(link.A,pulley))link.A=pulley;
   else if(CanMount(link.B,pulley))link.B=pulley;
   else continue;
   link.Length=link.Distance;
   link.Load=0;
  }
  selectedPoint=pulley;
 }
 bool CanMount(LinkEnd end,LinkEnd pulley){
  return (end.Free||end.Support!=null&&end.Support==pulley.Support)&&Dist(end.Point,pulley.Point)<14/zoom;
 }
 void StartRodDrag(Connection link,PointF point){
  movingEnd=new[]{link.A,link.B}.FirstOrDefault(e=>Dist(e.Point,point)<13/zoom);
  if(movingEnd==null&&(!link.A.Free||!link.B.Free))return;
  rodStartA=link.A.Point;
  rodStartB=link.B.Point;
  drag=9;
 }
 void DragRod(PointF point){
  var link=selectedLink;
  if(movingEnd==null){
   float x=point.X-down.X,y=point.Y-down.Y;
   link.A.Anchor=new PointF(rodStartA.X+x,rodStartA.Y+y);
   link.B.Anchor=new PointF(rodStartB.X+x,rodStartB.Y+y);
   return;
  }
  var other=movingEnd==link.A?link.B:link.A;
  var end=RodEnd(point);
  if(end==other||(end.Body!=null&&end.Body==other.Body)||Dist(end.Point,other.Point)<4)return;
  if(end.Free&&!other.Free){
   double distance=Dist(end.Point,other.Point);
   double ratio=link.Length*80/distance;
   end.Anchor=new PointF((float)(other.Point.X+(point.X-other.Point.X)*ratio),
                         (float)(other.Point.Y+(point.Y-other.Point.Y)*ratio));
  }
  if(movingEnd==link.A)link.A=end;
  else link.B=end;
  movingEnd=end;
  link.Length=link.Distance;
  link.Load=0;
 }
 void SetRodLength(Connection link,double length){
  link.Length=length;
  var end=link.B.Free?link.B:link.A.Free?link.A:link.B.Body!=null?link.B:link.A;
  if(end.Free||end.Body!=null)SetAngle(link,end,AngleOf(link,end));
 }
 string EndName(LinkEnd end){
  if(end.Free)return "自由端";
  if(end.Pulley)return "滑轮轴";
  if(end.Support!=null)return end.Support.Wall?"墙面":"平面";
  if(end.Body==null)return "定点";
  return end.Body.Name+" "+(blocks.IndexOf(end.Body)+1)+(end.Offset.IsEmpty?" 中心":" 表面");
 }
 void DrawRodEnds(Graphics g,Connection link){
  foreach(var end in new[]{link.A,link.B}){
   if(end.Pulley)continue;
   var p=end.Point;
   g.FillEllipse(Brushes.Cornsilk,p.X-4,p.Y-4,8,8);
   g.DrawEllipse(link==selectedLink?Pens.Firebrick:Pens.Black,p.X-4,p.Y-4,8,8);
  }
 }
 void FollowFreeEnds(){
  foreach(var link in connections){
   if(link.Kind!=ConnectionKind.Rod||link.A.Free==link.B.Free)continue;
   var end=link.A.Free?link.A:link.B;
   var pivot=Pivot(link,end);
   var point=end.Point;
   double distance=Dist(point,pivot);
   if(distance<.001)continue;
   double ratio=link.Length*80/distance;
   end.Anchor=new PointF((float)(pivot.X+(point.X-pivot.X)*ratio),
                         (float)(pivot.Y+(point.Y-pivot.Y)*ratio));
  }
 }
 void CheckRods(){
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();
  manualZoom=false;
  Refresh();
  tools[10].PerformClick();
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,310,200,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,315,600,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,315,600,0));
  var wall=rails.Single();
  if(!wall.Wall||wall.A.X!=wall.B.X)throw new Exception("Wall tool");
  tools[7].PerformClick();
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,318,310,0));
  var wheel=points.Single();
  if(wheel.Support!=wall||Dist(wheel.Point,new PointF(310,310))>.01)throw new Exception("Pulley mount");
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,310,520,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,340,530,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,340,530,0));
  if(Dist(wheel.Point,new PointF(340,320))>.01)throw new Exception("Move wall");
  Mode(5);SelectConnectionEnd(new PointF(420,320));SelectConnectionEnd(new PointF(560,320));
  var rod=selectedLink;
  if(!rod.A.Free||!rod.B.Free)throw new Exception("Standalone rod");
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,490,320,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,490,350,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,490,350,0));
  if(rod.A.Point.Y!=350||rod.B.Point.Y!=350)throw new Exception("Move rod");
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,420,350,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,340,320,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,340,320,0));
  if(!rod.Hinged||rod.A!=wheel)throw new Exception("Hinge");
  PlaceAir(new PointF(550,435));
  var body=b;
  if(!RodEnd(body.Center).Offset.IsEmpty)throw new Exception("Center attachment");
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,560,350,0));
  OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,530,435,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,530,435,0));
  if(rod.B.Body!=body||rod.B.Offset.X!=-20)throw new Exception("Surface attachment");
  angleFields[rod.B].Value=45;
  if(Math.Abs(AngleOf(rod,rod.B)-45)>.001)throw new Exception("Surface angle");
  var length=rod.Length;
  Tick(300);
  if(Math.Abs(rod.Distance-length)>.001||body.VX>=0||Math.Abs(rod.B.Point.X-body.Center.X+20)>.01)
   throw new Exception("Hinged rod dynamics");
  using(var image=new Bitmap(Width,Height)){
   DrawToBitmap(image,new Rectangle(0,0,Width,Height));
   image.Save("rod.png");
  }
  Mode(5);SelectConnectionEnd(new PointF(340,500));SelectConnectionEnd(new PointF(570,510));
  if(selectedLink.A.Support!=wall||!selectedLink.B.Free)throw new Exception("Wall rod");
  MountPulley(new PointF(340,500));
  if(!selectedLink.Hinged)throw new Exception("Attach pulley to existing rod");
  OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,340,570,0));
  OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,340,570,0));
  Delete();
  if(points.Count+connections.Count!=0||blocks.Count!=1)throw new Exception("Wall cleanup");
 }
}
