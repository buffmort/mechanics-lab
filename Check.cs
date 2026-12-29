using System;
using System.Drawing;
using System.Windows.Forms;
class Check {
    static void Eq(double a,double b){
        if(!(Math.Abs(a-b)<1e-8))throw new Exception(a+" != "+b);
    }
    [STAThread] static void Main(){
        try{Run();}catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message);Environment.ExitCode=1;}
    }
    static void Run(){
        Console.WriteLine("Checking");
        var t=new Track{Angle=0,Static=0,Kinetic=0,K=20,X0=.5,Force=10};
        t.Reset(); t.Change(delegate{t.Force=0;});
        Eq(t.Before.A,0); Eq(t.After.A,-10);Eq(t.After.Spring,t.Before.Spring);
        Eq(t.Before.X,t.After.X);Eq(t.Before.V,t.After.V);
        for(int i=0;i<10000;i++)t.Step(.001);
        Eq(t.X,.5*Math.Cos(Math.Sqrt(20)*10)); Eq(t.Read().Energy,2.5);
        t=new Track{Angle=45,Static=1,Kinetic=.5};
        t.Reset();t.Step(.1);Eq(t.X,0);t.Angle=46;
        Eq(t.Read().A,9.8*(.5*Math.Cos(46*Math.PI/180)-Math.Sin(46*Math.PI/180)));
        t=new Track{V0=1,Angle=0,Static=.6,Kinetic=.5,G=10};
        t.Reset();t.Step(.35);Eq(t.V,0);Eq(t.X,.1);
        t=new Track{Angle=0,Static=.5,Kinetic=.2,G=10,K=10,X0=.8};
        t.Reset();t.Step(2);Eq(t.V,0);Eq(t.X,-.4);
        Console.WriteLine("Physics OK");
        Application.EnableVisualStyles();
        using(var lab=new Lab()){
            lab.Opacity=0;lab.ShowInTaskbar=false;lab.Show();
            foreach(Control c in lab.Controls)if(c is Panel)
                foreach(Control b in c.Controls)if(b.Text=="新增斜面")((Button)b).PerformClick();
            foreach(Control c in lab.Controls)if(c is Panel)
                foreach(Control b in c.Controls)if(b.Text=="撤去外力")((Button)b).PerformClick();
            foreach(Control b in lab.Controls)if(b.Text=="+ 10 ms")((Button)b).PerformClick();
            using(var bitmap=new Bitmap(lab.Width,lab.Height)){
                lab.DrawToBitmap(bitmap,new Rectangle(0,0,lab.Width,lab.Height));
                bitmap.Save("preview.png");
            }
        }
    }
}
