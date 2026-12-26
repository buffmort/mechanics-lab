using System;
using System.Collections.Generic;

public class Sample {
    public double T,X,V,A,External,Spring,Gravity,Normal,Friction,Net,Energy;
    public bool Rest;
    public double[] Values { get { return new[]{X,V,A,External,Spring,Friction,Net,Gravity,Normal,Energy}; } }
}

public class Track {
    public string Name;
    public double Angle=30, Static=.4, Kinetic=.3, Mass=1, G=9.8, K=0, Force=0, X0=0,V0=0;
    public double X,V,T;
    public double LinkAlong,LinkNormal;
    public double ForceAngle,Contact;
    public double TangentialForce {get{return Force*Math.Cos(ForceAngle*Math.PI/180);}}
    public double OutwardForce {get{return Force*Math.Sin(ForceAngle*Math.PI/180);}}
    public List<Sample> History=new List<Sample>();
    public Sample Before,After;
    public override string ToString(){return Name;}
    public void Reset(){
        X=X0; V=V0; T=0; Contact=0; Before=After=null;
        History.Clear(); History.Add(Read());
    }
    public Sample Read(){
        double r=Angle*Math.PI/180;
        var s=new Sample{X=X,V=V,T=T,External=Force,Spring=-K*X,
            Gravity=-Mass*G*Math.Sin(r),Normal=Math.Max(0,Mass*G*Math.Cos(r)-LinkNormal-OutwardForce)};
        double drive=TangentialForce+s.Spring+s.Gravity+LinkAlong+Contact;
        s.Rest=V==0 && Math.Abs(drive)<=Static*s.Normal+1e-12;
        s.Friction=s.Rest?-drive:-Math.Sign(V==0?drive:V)*Kinetic*s.Normal;
        s.Net=drive+s.Friction;
        s.A=s.Net/Mass;
        s.Energy=.5*(Mass*V*V+K*X*X)-s.Gravity*X;
        return s;
    }
    // Exact evolution for constant sliding direction. Split at the first turning point.
    public void Step(double h){
        double end=T+h;
        while(h>0){
            var s=Read();
            if(s.Rest) break;
            double w=Math.Sqrt(K/Mass), a=s.A, stop=double.PositiveInfinity;
            if(V==0 && w>0)stop=Math.PI/w;
            else if(V!=0){
                if(w==0){if(a*V<0)stop=-V/a;}
                else stop=Math.Atan2(Math.Abs(V)*w,-a*Math.Sign(V))/w;
            }
            double dt=Math.Min(h,stop);
            if(w==0){X+=V*dt+.5*a*dt*dt; V+=a*dt;}
            else {
                double u=w*dt, b=Math.Sin(u)/w, c=Math.Sin(u/2)/w;
                X+=V*b+2*a*c*c;
                V=V*Math.Cos(u)+a*b;
            }
            if(stop<=h)V=0;
            h-=dt;
        }
        T=end;
    }
    public void Record(){
        History.Add(Read());
        if(History.Count>120000)History.RemoveRange(0,10000);
    }
    public void Change(Action edit){
        Before=Read(); History.Add(Before);
        edit(); After=Read(); Record();
    }
}
