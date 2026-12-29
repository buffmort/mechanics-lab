using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

partial class Desk {
 sealed partial class Simulation {
 readonly List<Block> blocks;
 readonly List<Rail> rails;
 readonly List<Connection> connections;
 public Simulation(List<Block> bodies,List<Rail> surfaces,List<Connection> links){
  blocks=bodies;rails=surfaces;connections=links;
 }
 // Each body occupies one cell by its center. The cell width covers the
 // largest possible contact distance, including unequal balls and rotated boxes.
 const int GridThreshold=24;
 readonly Dictionary<long,int> heads=new Dictionary<long,int>();
 readonly List<int> nearby=new List<int>();
 int[] nextBody,cellX,cellY;
 static long Cell(int x,int y){return ((long)x<<32)|(uint)y;}
 internal bool bruteForce;
 internal long candidates;
 void VisitPairs(bool contact){
  int count=blocks.Count;
  if(contact&&!blocks.Exists(body=>!body.Air))return;
  if(count<GridThreshold||bruteForce){
   for(int i=0;i<count;i++)for(int j=i+1;j<count;j++)Pair(i,j,contact);
   return;
  }
  if(nextBody==null||nextBody.Length<count){
   nextBody=new int[count];cellX=new int[count];cellY=new int[count];
  }
  double width=100;
  foreach(var body in blocks)width=Math.Max(width,2*body.Radius+1);
  heads.Clear();
  int participants=0;
  for(int i=count-1;i>=0;i--){
   if(contact&&blocks[i].Air)continue;
   participants++;
   var center=blocks[i].Center;
   int x=cellX[i]=(int)Math.Floor(center.X/width);
   int y=cellY[i]=(int)Math.Floor(center.Y/width);
   long key=Cell(x,y);
   int head;
   nextBody[i]=heads.TryGetValue(key,out head)?head:-1;
   heads[key]=i;
  }
  if(participants<2)return;
  if(heads.Count<=3&&participants==count){
   for(int i=0;i<count;i++)for(int j=i+1;j<count;j++)Pair(i,j,contact);
   return;
  }
  for(int i=0;i<count;i++){
   if(contact&&blocks[i].Air)continue;
   nearby.Clear();
   for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++){
    int j;
    if(!heads.TryGetValue(Cell(cellX[i]+dx,cellY[i]+dy),out j))continue;
    for(;j>=0;j=nextBody[j])if(j>i)nearby.Add(j);
   }
   // Keep the old solver order, independent of hash bucket enumeration.
   if(nearby.Count>1)nearby.Sort();
   foreach(int j in nearby)Pair(i,j,contact);
  }
 }
 void Pair(int i,int j,bool contact){
  candidates++;
  if(contact)ContactPair(blocks[i],blocks[j]);
  else CollisionPair(blocks[i],blocks[j]);
 }

 // A simulation instance has fixed topology and parameters. Edits replace it.
 // Keep resting bodies in the grid so an incoming body can still wake them.
 const int SleepDelay=200;
 int[] restMs;
 bool[] linked;
 bool allResting;
 void PrepareSleep(){
  restMs=new int[blocks.Count];
  linked=new bool[blocks.Count];
  var attached=new HashSet<Block>();
  foreach(var link in connections){attached.Add(link.A.Body);attached.Add(link.B.Body);}
  for(int i=0;i<blocks.Count;i++)linked[i]=attached.Contains(blocks[i]);
 }
 internal bool Sleeping(int i){return restMs[i]>=SleepDelay;}
 void RecordRest(){
  allResting=blocks.Count>0;
  for(int i=0;i<blocks.Count;i++){
   var o=blocks[i];
   if(linked[i]||o.Air||o.P.V!=0||o.P.Contact!=0||o.Pos<0||o.Pos>o.R.L)restMs[i]=0;
   else if(!Sleeping(i)){
    if(o.P.Current().Rest&&o.P.OutwardForce<=o.P.Mass*o.P.G*Math.Cos(o.P.Angle*Math.PI/180)+1e-8)restMs[i]++;
    else restMs[i]=0;
   }
   if(!Sleeping(i))allResting=false;
  }
 }
 // Bound the coupled stiffness and damping using mass-normalized row sums.
 // A moving second endpoint contributes an off-diagonal term as well.
 struct LoadBound {public double K,C;}
 readonly Dictionary<Block,LoadBound> bounds=new Dictionary<Block,LoadBound>();
 void Accumulate(LinkEnd end,LinkEnd other,Connection link){
  if(end.Body==null)return;
  LoadBound load;
  bounds.TryGetValue(end.Body,out load);
  double factor=(other.Body==null?1:2)/end.Body.P.Mass;
  load.K+=factor*link.K;
  load.C+=factor*link.Damping;
  bounds[end.Body]=load;
 }
 int SpringSteps(){
  bounds.Clear();
  foreach(var link in connections)if(link.Kind==ConnectionKind.Spring){
   Accumulate(link.A,link.B,link);
   Accumulate(link.B,link.A,link);
  }
  double steps=1;
  foreach(var load in bounds.Values)
   steps=Math.Max(steps,.001*Math.Max(Math.Sqrt(load.K)/.10,load.C/.8));
  if(!(steps<=2048))throw new ArithmeticException("弹簧负载过高，请减小阻尼或增大质量。");
  return (int)Math.Ceiling(steps);
 }
 static void Validate(Block o){
  var c=o.Center;
  if(!(Math.Abs(c.X)<1e8 && Math.Abs(c.Y)<1e8 &&
    (o.Air?Math.Abs(o.VX)<1e8&&Math.Abs(o.VY)<1e8:Math.Abs(o.P.V)<1e8)))
   throw new ArithmeticException("超出模拟数值范围，已保留上一帧。请检查质量、阻尼和外力。");
 }
 public volatile bool Cancelled;
 public void Advance(int n){
  if(restMs==null)PrepareSleep();
  int subdivisions=SpringSteps();
  bool constrained=connections.Any(c=>c.Kind!=ConnectionKind.Spring);
  double dt=.001/subdivisions;
  if(trails)foreach(var o in blocks)if(o.Trail.Count==0){o.Trail.Add(o.Center);o.TrailRevision++;}
  for(int i=0;i<n*subdivisions;i++){
   if(Cancelled)return;
   if(allResting){
    if(!energyVisible&&!trails){
     double remaining=(n*subdivisions-i)*dt;
     foreach(var body in blocks)body.P.T+=remaining;
     return;
    }
    foreach(var body in blocks)body.P.T+=dt;
   }else{
    UpdateSpringForces();
    UpdateContactForces();
    foreach(var link in connections)if(link.Kind!=ConnectionKind.Spring)link.Load=0;
    for(int index=0;index<blocks.Count;index++){
     var o=blocks[index];
     var p=o.P;
     if(Sleeping(index)){
      if(p.Contact==0&&p.V==0&&!o.Air){p.T+=dt;continue;}
      restMs[index]=0;
     }
     if(!o.Air&&o.P.LinkNormal+o.P.OutwardForce>o.P.Mass*o.P.G*Math.Cos(o.R.Angle*Math.PI/180)+1e-8)Launch(o);
     if(o.Air){Fly(o,dt);continue;}
     double oldX=p.X;
     PointF oldCenter=o.Center;
     double initialV=p.V;
     p.Step(dt);
     // Use end velocity for sliding spring motion to suppress artificial energy gain.
     if(bounds.ContainsKey(o)&&p.V!=p.SurfaceSpeed&&
        (initialV-p.SurfaceSpeed)*(p.V-p.SurfaceSpeed)>=0)
      p.X=oldX+p.V*dt;
     if(ResolveTrackCollision(o,oldX,oldCenter))continue;
     if(o.Pos>=0&&o.Pos<=o.R.L)continue;
     bool end=o.Pos>o.R.L;
     var next=rails.FirstOrDefault(a=>!a.Wall&&a!=o.R&&(end?a.A==o.R.B:a.B==o.R.A));
     if(next!=null&&p.K==0&&Math.Abs(next.Angle-o.R.Angle)<89){
      double delta=(next.Angle-o.R.Angle)*Math.PI/180;
      if(Math.Sign(p.V)*delta<0){
       Launch(o);continue;
      }
      double x=o.Pos-(end?o.R.L:0);o.R=next;o.Bind();o.Origin=x+(end?0:next.L);p.X=0;p.V*=Math.Cos(delta);
     }else if(p.K>0){
      p.X=((end?o.R.L:0)-o.Origin)/80;p.V=0;
     }else{
      Launch(o);
     }
    }
    ResolveBlockCollisions();
    if(constrained)for(int pass=0;pass<8;pass++)foreach(var link in connections)link.Solve(dt);
    foreach(var body in blocks)Validate(body);
    if((i+1)%subdivisions==0)RecordRest();
   }
   if((i+1)%subdivisions==0)SampleEnergy();
   if(trails&&(i+1)%subdivisions==0){
    foreach(var o in blocks){
     if(++o.TrailSteps<100)continue;
     o.TrailSteps=0;
     if(o.Trail.Count==600)o.Trail.RemoveAt(0);
     o.Trail.Add(o.Center);o.TrailRevision++;
    }
   }
  }
  if(!allResting){UpdateSpringForces();UpdateContactForces();}
 }
 public void UpdateSpringForces(){
  FollowFreeEnds();
  foreach(var o in blocks){o.LinkX=o.LinkY=0;o.P.LinkAlong=o.P.LinkNormal=0;}
  if(connections.Count==0)return;
  foreach(var link in connections)link.AddSpringForce();
  foreach(var o in blocks){
   double angle=o.R.Angle*Math.PI/180;
   o.P.LinkAlong=o.LinkX*Math.Cos(angle)-o.LinkY*Math.Sin(angle);
   o.P.LinkNormal=-o.LinkX*Math.Sin(angle)-o.LinkY*Math.Cos(angle);
  }
 }
 // Sustained contact on a common surface is a compressive force, separate from impact.
 public void UpdateContactForces(){
  foreach(var o in blocks)o.P.Contact=0;
  VisitPairs(true);
 }
 void ContactPair(Block a,Block z){
   if(a.Air||z.Air||a.R!=z.R)return;
   if(a.Pos>z.Pos){var swap=a;a=z;z=swap;}
   var left=a.P;var right=z.P;
   if(Math.Abs(z.Pos-a.Pos-a.Spacing(z))>.0001||Math.Abs(left.V-right.V)>1e-7)return;
   var l=left.Current();var h=right.Current();
   if(l.A<=h.A)return;
   double push;
   if(left.V==left.SurfaceSpeed&&right.V==right.SurfaceSpeed){
    double dl=l.Net-l.Friction,dr=h.Net-h.Friction;
    double low=Math.Max(0,Math.Max(dl-left.Static*l.Normal,-dr-right.Static*h.Normal));
    double high=Math.Min(dl+left.Static*l.Normal,-dr+right.Static*h.Normal);
    if(low<=high)push=low;
    else{
     double direction=Math.Sign(dl+dr);
     double al=(dl-direction*left.Kinetic*l.Normal)/left.Mass;
     double ar=(dr-direction*right.Kinetic*h.Normal)/right.Mass;
     push=(al-ar)/(1/left.Mass+1/right.Mass);
    }
   }else push=(l.A-h.A)/(1/left.Mass+1/right.Mass);
   if(push>0){left.Contact-=push;right.Contact+=push;}
 }
 public static void Launch(Block o){
  double angle=o.R.Angle*Math.PI/180;
  o.Flight=o.Center;o.Air=true;
  o.VX=o.P.V*Math.Cos(angle);o.VY=-o.P.V*Math.Sin(angle);
 }
 // Sweep the rectangular block against every other finite segment.
 bool ResolveTrackCollision(Block o,double oldX,PointF oldCenter){
  var current=o.R;var target=o.Center;
  Rail hit=null;double first=2;
  foreach(var a in rails){
   if(a==current)continue;
   // Connected forward and backward segments are handled at the joint.
   if(!a.Wall&&(a.A==current.B||a.B==current.A)&&Math.Abs(a.Angle-current.Angle)<89)continue;
   double nx=(a.B.Y-a.A.Y)/a.L,ny=-(a.B.X-a.A.X)/a.L;
   double radius=o.Extent(nx,ny);
   double d0=(oldCenter.X-a.A.X)*nx+(oldCenter.Y-a.A.Y)*ny;
   double d1=(target.X-a.A.X)*nx+(target.Y-a.A.Y)*ny;
   double side=d0>=0?1:-1;
   double start=side*d0-radius,end=side*d1-radius;
   if(end>=start||end>0)continue;
   double f=start<=0?0:start/(start-end);
   var center=new PointF((float)(oldCenter.X+(target.X-oldCenter.X)*f),(float)(oldCenter.Y+(target.Y-oldCenter.Y)*f));
   // Finite extent, including the projection of the block along the plane.
   double tx=(a.B.X-a.A.X)/a.L,ty=(a.B.Y-a.A.Y)/a.L;
   double extent=o.Extent(tx,ty);
   double pos=a.Along(center);
   if(pos+extent<0||pos-extent>a.L||f>=first)continue;
   first=f;hit=a;
  }
  if(hit==null)return false;
  o.P.X=oldX+(o.P.X-oldX)*Math.Max(0,first-1e-5);
  o.P.V=-o.P.V*hit.E;
  if(Math.Abs(o.P.V)<.04)o.P.V=0;
  return true;
 }
 // Airborne blocks are upright. Resolve contact against each finite plane.
 void Fly(Block o,double dt){
  var p=o.P;var old=o.Flight;
  double ax=(p.TangentialForce+o.LinkX)/p.Mass,ay=p.G+(o.LinkY-p.OutwardForce)/p.Mass;
  double weight=bounds.ContainsKey(o)?1:.5;
  var target=new PointF((float)(old.X+80*(o.VX*dt+weight*ax*dt*dt)),(float)(old.Y+80*(o.VY*dt+weight*ay*dt*dt)));
  o.VX+=ax*dt;o.VY+=ay*dt;p.T+=dt;
  Rail hit=null;double earliest=2,normalX=0,normalY=0;
  foreach(var a in rails){
   double tx=(a.B.X-a.A.X)/a.L,ty=(a.B.Y-a.A.Y)/a.L;
   double nx=ty,ny=-tx;
   double d0=(old.X-a.A.X)*nx+(old.Y-a.A.Y)*ny;
   double d1=(target.X-a.A.X)*nx+(target.Y-a.A.Y)*ny;
   double side=d0>=0?1:-1;
   // A body leaving a supporting edge must clear that edge before recontact.
   if(a==o.R&&(a.Along(old)<0||a.Along(old)>a.L))continue;
   double radius=o.Extent(nx,ny);
   double start=side*d0-radius,end=side*d1-radius;
   if(end>=start||end>0)continue;
   double f=start<0?0:start/(start-end);
   var q=new PointF((float)(old.X+(target.X-old.X)*f),(float)(old.Y+(target.Y-old.Y)*f));
   double pos=a.Along(q),extent=o.Extent(tx,ty);
   if(pos+extent<0||pos-extent>a.L||f>=earliest)continue;
   double vn=(o.VX*nx+o.VY*ny)*side;
   if(vn>=0)continue;
   hit=a;earliest=f;normalX=side*nx;normalY=side*ny;
  }
  if(hit==null){o.Flight=target;return;}
  double normal=o.VX*normalX+o.VY*normalY;
  var contact=new PointF((float)(old.X+(target.X-old.X)*earliest),(float)(old.Y+(target.Y-old.Y)*earliest));
  double distance=(contact.X-hit.A.X)*normalX+(contact.Y-hit.A.Y)*normalY;
  double gap=o.Extent(normalX,normalY)-distance+.02;
  o.Flight=new PointF((float)(contact.X+gap*normalX),(float)(contact.Y+gap*normalY));
  double rebound=-hit.E*normal;
  // Small normal velocities settle on an upward-facing plane to avoid jitter.
  double along=hit.Along(contact);
  if(normalY<-.001&&rebound<.12&&along>=0&&along<=hit.L){
   o.R=hit;o.Air=false;o.Bind();
   o.Origin=along;p.X=0;
   p.V=o.VX*Math.Cos(hit.Angle*Math.PI/180)-o.VY*Math.Sin(hit.Angle*Math.PI/180);

   return;
  }
  o.VX+=(rebound-normal)*normalX;
  o.VY+=(rebound-normal)*normalY;
 }
 // One-dimensional impulse along the shared track. The coefficient of
 // restitution and both masses determine the outgoing velocities.
 public void ResolveBlockCollisions(){
  VisitPairs(false);
 }
 void CollisionPair(Block a,Block z){
   if(a.Air||z.Air||a.R!=z.R){ResolveCrossTrack(a,z);return;}
   if(a.Pos>z.Pos){var swap=a;a=z;z=swap;}
   double gap=z.Pos-a.Pos;
   double spacing=a.Spacing(z);
   if(gap>=spacing)return;
   double ma=a.P.Mass,mz=z.P.Mass;
   double penetration=(spacing-gap)/80;
   a.P.X-=penetration*mz/(ma+mz);
   z.P.X+=penetration*ma/(ma+mz);
   double relative=a.P.V-z.P.V;
   if(relative<=0)return;
   double impulse=(1+Math.Min(a.E,z.E))*relative/(1/ma+1/mz);
   a.P.V-=impulse/ma;z.P.V+=impulse/mz;
 } // SAT contact for bodies on different tracks or in flight. Grounded
 // bodies retain their translational constraint; airborne bodies move in 2D.
 readonly List<double> collisionAxes=new List<double>(4);
 void ResolveCrossTrack(Block a,Block z){
  var ca=a.Center;var cz=z.Center;
  double dx=cz.X-ca.X,dy=cz.Y-ca.Y;
  double depth=double.PositiveInfinity,nx=0,ny=0;
  double reach=(a.Ball?a.Radius:27)+(z.Ball?z.Radius:27);
  if(Math.Abs(dx)>reach||Math.Abs(dy)>reach)return;
  double aa=a.Air?0:a.R.Angle*Math.PI/180,az=z.Air?0:z.R.Angle*Math.PI/180;
  var axes=collisionAxes;
  axes.Clear();
  if(!a.Ball){axes.Add(aa);axes.Add(aa+Math.PI/2);}
  if(!z.Ball){axes.Add(az);axes.Add(az+Math.PI/2);}
  if(a.Ball&&z.Ball)axes.Add(Math.Atan2(-dy,dx));
  else if(a.Ball||z.Ball){
   double angle=a.Ball?az:aa;
   double cos=Math.Cos(angle),sin=Math.Sin(angle);
   double x=dx*cos-dy*sin,y=dx*sin+dy*cos;
   if(Math.Abs(x)>20&&Math.Abs(y)>17){
    x-=Math.Sign(x)*20;y-=Math.Sign(y)*17;
    axes.Add(angle-Math.Atan2(y,x));
   }
  }
  foreach(double angle in axes){
   double x=Math.Cos(angle),y=-Math.Sin(angle);
   double ra=a.Extent(x,y),rz=z.Extent(x,y);
   double projection=dx*x+dy*y;
   double overlap=ra+rz-Math.Abs(projection);
   if(overlap<=0)return;
   if(overlap<depth){depth=overlap;nx=projection<0?-x:x;ny=projection<0?-y:y;}
  }
  double qa=nx*Math.Cos(aa)-ny*Math.Sin(aa),qz=nx*Math.Cos(az)-ny*Math.Sin(az);
  double wa=(a.Air?1:qa*qa)/a.P.Mass,wz=(z.Air?1:qz*qz)/z.P.Mass;
  double weight=wa+wz;if(weight<1e-10)return;
  double va=a.Air?a.VX*nx+a.VY*ny:a.P.V*qa;
  double vz=z.Air?z.VX*nx+z.VY*ny:z.P.V*qz;
  double correction=depth/(80*weight);
  ApplyContact(a,-correction,nx,ny,qa,true);
  ApplyContact(z,correction,nx,ny,qz,true);
  if(va<=vz)return;
  double impulse=(1+Math.Min(a.E,z.E))*(va-vz)/weight;
  ApplyContact(a,-impulse,nx,ny,qa,false);
  ApplyContact(z,impulse,nx,ny,qz,false);
 }
 void ApplyContact(Block o,double impulse,double nx,double ny,double projected,bool position){
  double amount=impulse/o.P.Mass;
  if(o.Air){
   if(position)o.Flight=new PointF((float)(o.Flight.X+80*amount*nx),(float)(o.Flight.Y+80*amount*ny));
   else{o.VX+=amount*nx;o.VY+=amount*ny;}
  }else if(position)o.P.X+=amount*projected;
  else o.P.V+=amount*projected;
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
 void SampleEnergy(){
  if(!energyVisible||blocks.Count==0)return;
  if(++energySteps<10)return;
  energySteps=0;
  readings.Add(MeasureEnergy(blocks,connections,energyZero));
  if(readings.Count>401)readings.RemoveAt(0);
 }
 public static EnergyReading MeasureEnergy(List<Block> blocks,List<Connection> connections,double zero){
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

 }
}
