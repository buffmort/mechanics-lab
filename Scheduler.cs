using System;
using System.Collections.Generic;
using System.Threading.Tasks;

partial class Desk {
 Simulation worker;
 Task pendingFrame;
 int pendingSteps;

 void DropWorker(){
  if(worker!=null)worker.Cancelled=true;
  worker=null;
  pendingFrame=null;
 }
 void PausePhysics(){
  timer.Stop();
  DropWorker();
 }
 // Only the UI thread starts jobs and publishes completed batches.
 // Pausing or editing discards the private batch, keeping the last displayed frame.
 void PumpPhysics(){
  if(!timer.Enabled)return;
  if(pendingFrame!=null){
   if(!pendingFrame.IsCompleted)return;
   var completed=pendingFrame;
   pendingFrame=null;
   if(completed.IsFaulted){
    PausePhysics();
    note.Text="模拟已暂停："+completed.Exception.GetBaseException().Message;
    Invalidate();
    return;
   }
   FinishFrame(worker,pendingSteps);
   if(!timer.Enabled)return;
  }
  int steps=LimitSteps(NextSteps());
  if(steps<=0)return;
  if(worker==null)worker=Simulation.Fork(this);
  var world=worker;
  pendingSteps=steps;
  pendingFrame=Task.Run(()=>world.Advance(steps));
 }
 // Regression: run identical scenes through the worker and the single-step path.
 void CompareWorker(int steps){
  var copy=Simulation.Fork(this);
  var task=Task.Run(()=>copy.Advance(steps));
  Tick(steps);
  if(!task.Wait(5000))throw new Exception("Physics job timed out");
  var centers=blocks.ConvertAll(o=>o.Center);
  var times=blocks.ConvertAll(o=>o.P.T);
  var loads=connections.ConvertAll(c=>c.Load);
  copy.Publish(this);
  for(int i=0;i<blocks.Count;i++)
   if(centers[i]!=blocks[i].Center||times[i]!=blocks[i].P.T)throw new Exception("Background motion mismatch");
  for(int i=0;i<connections.Count;i++)
   if(loads[i]!=connections[i].Load)throw new Exception("Background constraint mismatch");
 }
 void CheckScheduler(){
  blocks.Clear();rails.Clear();connections.Clear();points.Clear();
  selectedLink=null;selectedPoint=null;
  trailView.Checked=false;
  var floor=new Rail{A=new System.Drawing.PointF(-500,400),B=new System.Drawing.PointF(22000,400),S=0,D=0};
  rails.Add(floor);
  for(int i=0;i<128;i++){
   Place(floor,150*i+100,i%3==0?16:0);
   b.P.V=i%2==0?3:-3;
  }
  var fast=Simulation.Fork(this);
  var reference=Simulation.Fork(this);
  reference.bruteForce=true;
  var clock=System.Diagnostics.Stopwatch.StartNew();
  fast.Advance(300);
  long ms=clock.ElapsedMilliseconds;
  fast.Publish(this);
  var state=blocks.ConvertAll(o=>new[]{o.P.X,o.P.V,o.P.Contact});
  clock.Restart();
  reference.Advance(300);
  clock.Stop();
  reference.Publish(this);
  for(int i=0;i<blocks.Count;i++){
   var p=blocks[i].P;
   if(p.X!=state[i][0]||p.V!=state[i][1]||p.Contact!=state[i][2])throw new Exception("Grid differs from pair scan");
  }
  if(fast.candidates>=reference.candidates/10||blocks[0].P.V>=0)throw new Exception("Grid coverage");
  Console.WriteLine("128 bodies / 300 ms: grid {0} pairs {1} ms, full {2} pairs {3} ms",
   fast.candidates,ms,reference.candidates,clock.ElapsedMilliseconds);
  blocks.Clear();
  Place(floor,600);var incoming=b;incoming.P.V=4;
  Place(floor,750);
  var active=Live();
  active.Advance(220);
  if(!active.Sleeping(1))throw new Exception("Rest delay");
  active.Advance(150);
  if(active.Sleeping(1)||b.P.V<=0)throw new Exception("Collision wake");
  blocks.Clear();Place(floor,750);Inspect();
  active=Live();active.Advance(1000);
  if(!active.Sleeping(0)||Math.Abs(b.P.T-1)>1e-9)throw new Exception("Sleep clock");
  b.P.Force=5;
  active=Live();active.Advance(10);
  if(active.Sleeping(0)||Math.Abs(b.P.V-.05)>1e-9)throw new Exception("Force wake");
  ResetScene();
  trailView.Checked=true;
  SetEnergyVisible(true);
  stepCarry=110;
  pendingChange=new ForceChange{Body=b,Remaining=110,Force=0};
  elapsed.Restart();timer.Start();PumpPhysics();
  if(pendingFrame==null||!pendingFrame.Wait(5000)||b.P.T!=0||readings.Count!=1)
   throw new Exception("Background isolation");
  PumpPhysics();
  if(timer.Enabled||Math.Abs(b.P.T-.11)>1e-9||b.P.Force!=0||readings.Count!=12||b.Trail.Count!=2)
   throw new Exception("Background timed change");
  stepCarry=30;
  elapsed.Restart();timer.Start();PumpPhysics();
  var stale=pendingFrame;
  ResetScene();
  if(!stale.Wait(5000)||pendingFrame!=null||worker!=null||b.P.T!=0)
   throw new Exception("Stale frame after reset");
  Console.WriteLine("Worker isolation, timed change, cancellation, grid and sleep OK");
 }
 sealed partial class Simulation {
  bool trails,energyVisible;
  int energySteps;
  double energyZero;
  List<EnergyReading> readings;
  Dictionary<Rail,Rail> originalRails;
  public void Configure(Desk desk){
   trails=desk.trailView.Checked;
   energyVisible=desk.energyVisible;
   energySteps=desk.energySteps;
   energyZero=desk.energyZero;
   readings=desk.readings;
  }
  public static Simulation Fork(Desk desk){
   var world=new Simulation(new List<Block>(),new List<Rail>(),new List<Connection>());
   world.Configure(desk);
   world.readings=new List<EnergyReading>(desk.readings);
   world.originalRails=new Dictionary<Rail,Rail>();
   var surfaces=new Dictionary<Rail,Rail>();
   Func<Rail,Rail> cloneRail=rail=>{
    if(rail==null)return null;
    Rail result;
    if(!surfaces.TryGetValue(rail,out result)){
     result=rail.Fork();
     surfaces.Add(rail,result);
     world.originalRails.Add(result,rail);
    }
    return result;
   };
   foreach(var rail in desk.rails)world.rails.Add(cloneRail(rail));
   var bodies=new Dictionary<Block,Block>();
   foreach(var body in desk.blocks){
    var copy=body.Fork();
    copy.R=cloneRail(body.R);
    copy.Start=cloneRail(body.Start);
    bodies.Add(body,copy);
    world.blocks.Add(copy);
   }
   var ends=new Dictionary<LinkEnd,LinkEnd>();
   Func<LinkEnd,LinkEnd> cloneEnd=end=>{
    if(end==null)return null;
    LinkEnd copy;
    if(!ends.TryGetValue(end,out copy)){
     copy=new LinkEnd{Body=end.Body==null?null:bodies[end.Body],Anchor=end.Anchor,
      Support=cloneRail(end.Support),Fraction=end.Fraction,Pulley=end.Pulley,Free=end.Free,Offset=end.Offset};
     ends.Add(end,copy);
    }
    return copy;
   };
   foreach(var link in desk.connections)
    world.connections.Add(new Connection{A=cloneEnd(link.A),B=cloneEnd(link.B),Wheel=cloneEnd(link.Wheel),
     Length=link.Length,Kind=link.Kind,K=link.K,Damping=link.Damping,Load=link.Load});
   return world;
  }
  public void Publish(Desk desk){
   desk.energySteps=energySteps;
   if(originalRails==null)return; // synchronous single-step uses the visible objects
   if(energyVisible){
    desk.readings.Clear();
    desk.readings.AddRange(readings);
   }
   for(int i=0;i<blocks.Count;i++){
    var src=blocks[i];var dst=desk.blocks[i];
    dst.R=originalRails[src.R];dst.Origin=src.Origin;
    dst.Air=src.Air;dst.Flight=src.Flight;dst.VX=src.VX;dst.VY=src.VY;
    dst.LinkX=src.LinkX;dst.LinkY=src.LinkY;
    var p=src.P;var q=dst.P;
    q.SurfaceSpeed=p.SurfaceSpeed;q.X=p.X;q.V=p.V;q.T=p.T;q.Angle=p.Angle;
    q.Static=p.Static;q.Kinetic=p.Kinetic;
    q.LinkAlong=p.LinkAlong;q.LinkNormal=p.LinkNormal;q.Contact=p.Contact;
    if(trails)dst.TrailSteps=src.TrailSteps;
    if(trails&&dst.TrailRevision!=src.TrailRevision){
     dst.TrailRevision=src.TrailRevision;
     dst.Trail.Clear();dst.Trail.AddRange(src.Trail);
    }
   }
   for(int i=0;i<connections.Count;i++){
    var src=connections[i];var dst=desk.connections[i];
    dst.Load=src.Load;
    if(src.A.Free)dst.A.Anchor=src.A.Anchor;
    if(src.B.Free)dst.B.Anchor=src.B.Anchor;
   }
  }
 }
}
