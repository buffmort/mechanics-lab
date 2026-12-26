using System;
using System.Drawing;

enum ConnectionKind { Spring, Rope, Rod }

sealed class LinkEnd {
    public Block Body;
    public PointF Anchor;
    public bool Pulley;
    public Rail Support;
    public double Fraction;
    public bool Free;
    public PointF Offset;
    public PointF Point {
        get {
            if(Support!=null)return Support.At(Support.L*Fraction);
            if(Body==null)return Anchor;
            double angle=Body.Air?0:Body.R.Angle*Math.PI/180;
            var center=Body.Center;
            return new PointF((float)(center.X+Offset.X*Math.Cos(angle)+Offset.Y*Math.Sin(angle)),
                              (float)(center.Y-Offset.X*Math.Sin(angle)+Offset.Y*Math.Cos(angle)));
        }
    }
    public void Mount(PointF position,Rail rail){
        Anchor=position;
        Support=rail;
        if(rail!=null)Fraction=Math.Max(0,Math.Min(1,rail.Along(position)/rail.L));
    }

    public double Along(double x,double y) {
        if(Body==null)return 0;
        double angle=Body.R.Angle*Math.PI/180;
        return x*Math.Cos(angle)-y*Math.Sin(angle);
    }
    public double Weight(double x,double y) {
        if(Body==null)return 0;
        if(Body.Air)return 1/Body.P.Mass;
        double q=Along(x,y);
        return q*q/Body.P.Mass;
    }
    public double Speed(double x,double y) {
        if(Body==null)return 0;
        return Body.Air?Body.VX*x+Body.VY*y:Body.P.V*Along(x,y);
    }
    public void Apply(double amount,double x,double y,bool position) {
        if(Body==null)return;
        amount/=Body.P.Mass;
        if(Body.Air){
            if(position)Body.Flight=new PointF((float)(Body.Flight.X+80*amount*x),(float)(Body.Flight.Y+80*amount*y));
            else {Body.VX+=amount*x;Body.VY+=amount*y;}
        }else if(position)Body.P.X+=amount*Along(x,y);
        else Body.P.V+=amount*Along(x,y);
    }
    public void Force(double x,double y){
        if(Body==null)return;
        Body.LinkX+=x;Body.LinkY+=y;
    }
    // A tensile constraint can lift a body away from a one-sided support.
    public void ReleaseIfPulling(double x,double y) {
        if(Body==null||Body.Air)return;
        double angle=Body.R.Angle*Math.PI/180;
        double outward=-x*Math.Sin(angle)-y*Math.Cos(angle);
        if(outward<=Body.P.Mass*Body.P.G*Math.Max(0,Math.Cos(angle))*.001+1e-8)return;
        Body.Flight=Body.Center;Body.Air=true;
        Body.VX=Body.P.V*Math.Cos(angle);
        Body.VY=-Body.P.V*Math.Sin(angle);
    }
}

sealed class Connection {
    public LinkEnd A,B;
    public ConnectionKind Kind;
    public double Length,K=30,Damping=0,Load;
    public LinkEnd Wheel;
    public bool Hinged {get{return Kind==ConnectionKind.Rod&&(A.Pulley||B.Pulley);}}
    public string Title {get{return Hinged?"拉杆":Name(Kind);}}
    public double Distance {get{return Wheel==null?DistanceBetween(A.Point,B.Point)/80:
        (DistanceBetween(A.Point,Wheel.Point)+DistanceBetween(B.Point,Wheel.Point))/80;}}
    public void Direction(LinkEnd end,out double x,out double y){
        PointF from=end.Point,to=Wheel!=null?Wheel.Point:(end==A?B.Point:A.Point);
        x=to.X-from.X;y=to.Y-from.Y;
        double size=Math.Sqrt(x*x+y*y);
        if(size<.0001){x=y=0;return;}
        x/=size;y/=size;
    }
    public void ForceAt(LinkEnd end,out double x,out double y){
        Direction(end,out x,out y);x*=Load;y*=Load;
    }
    static double DistanceBetween(PointF a,PointF b){
        double x=b.X-a.X,y=b.Y-a.Y;return Math.Sqrt(x*x+y*y);
    }
    public static string Name(ConnectionKind kind){
        return kind==ConnectionKind.Spring?"弹簧":kind==ConnectionKind.Rope?"细绳":"轻杆";
    }
    bool Axis(out double x,out double y,out double length){
        var from=A.Point;var to=B.Point;
        x=(to.X-from.X)/80.0;y=(to.Y-from.Y)/80.0;length=Math.Sqrt(x*x+y*y);
        if(length<1e-8)return false;
        x/=length;y/=length;return true;
    }
    public void AddSpringForce(){
        if(Kind!=ConnectionKind.Spring)return;
        double x,y,length;
        if(!Axis(out x,out y,out length)){Load=0;return;}
        Load=K*(length-Length)+Damping*(B.Speed(x,y)-A.Speed(x,y));
        A.Force(Load*x,Load*y);B.Force(-Load*x,-Load*y);
    }
    // Both legs share one length constraint and one tension impulse.
    void SolvePulley(double dt){
        double ax,ay,bx,by;
        Direction(A,out ax,out ay);Direction(B,out bx,out by);
        double error=Distance-Length;
        double speed=-A.Speed(ax,ay)-B.Speed(bx,by);
        if(error<-.00001||(error<=0&&speed<=0))return;
        double free=1/A.Body.P.Mass+1/B.Body.P.Mass;
        double pull=Math.Max(0,(speed+error/dt)/free);
        A.ReleaseIfPulling(pull*ax,pull*ay);
        B.ReleaseIfPulling(pull*bx,pull*by);
        double weight=A.Weight(ax,ay)+B.Weight(bx,by);
        if(weight<1e-10)return;
        if(error>0){
            A.Apply(error/weight,ax,ay,true);B.Apply(error/weight,bx,by,true);
        }
        double impulse=Math.Max(0,speed/weight);
        A.Apply(impulse,ax,ay,false);B.Apply(impulse,bx,by,false);
        Load+=impulse/dt;
    }
    public void Solve(double dt){
        if(Kind==ConnectionKind.Spring)return;
        if(Kind==ConnectionKind.Rod&&(A.Free||B.Free))return;
        if(Wheel!=null){SolvePulley(dt);return;}
        double x,y,length;
        if(!Axis(out x,out y,out length))return;
        double error=length-Length;
        double relative=B.Speed(x,y)-A.Speed(x,y);
        if(Kind==ConnectionKind.Rope&&(error<-0.00001||error<=0&&relative<=0))return;
        double weight=A.Weight(x,y)+B.Weight(x,y);
        // Calculate free-space impulse as well, so an upward pull can break contact.
        double freeWeight=(A.Body==null?0:1/A.Body.P.Mass)+(B.Body==null?0:1/B.Body.P.Mass);
        if(freeWeight>0){
            double guess=(relative+error/dt)/freeWeight;
            if(Kind==ConnectionKind.Rope)guess=Math.Max(0,guess);
            A.ReleaseIfPulling(guess*x,guess*y);B.ReleaseIfPulling(-guess*x,-guess*y);
        }
        weight=A.Weight(x,y)+B.Weight(x,y);
        if(weight<1e-10)return;
        if(Kind==ConnectionKind.Rod||error>0){
            double correction=error/weight;
            A.Apply(correction,x,y,true);B.Apply(-correction,x,y,true);
        }
        if(!Axis(out x,out y,out length))return;
        weight=A.Weight(x,y)+B.Weight(x,y);
        if(weight<1e-10)return;
        relative=B.Speed(x,y)-A.Speed(x,y);
        double impulse=relative/weight;
        if(Kind==ConnectionKind.Rope)impulse=Math.Max(0,impulse);
        A.Apply(impulse,x,y,false);B.Apply(-impulse,x,y,false);
        Load+=impulse/dt;
    }
}
