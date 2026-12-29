using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Text;
using System.Globalization;
using System.Diagnostics;
using System.Collections.Generic;

class Lab:Form {
    static Color ink=Color.FromArgb(27,45,67), teal=Color.FromArgb(0,123,119),
        blue=Color.RoyalBlue, orange=Color.Chocolate, muted=Color.SlateGray,
        grid=Color.Tan, paper=Color.FromArgb(249,242,217);
    Button add;
    Panel side=new Panel();
    ComboBox tracks=new ComboBox(),metric=new ComboBox(),speed=new ComboBox(),span=new ComboBox();
    NumericUpDown[] inputs=new NumericUpDown[9];
    string[] labels={"坡角 θ  (°)","静摩擦系数 μs","动摩擦系数 μk","质量 m  (kg)","重力 g  (m/s²)","劲度 k  (N/m)","沿坡外力 F  (N)","初始位移 x₀  (m)","初始速度 v₀  (m/s)"};
    string[] quantities={"位移 x  (m)","速度 v  (m/s)","加速度 a  (m/s²)","外力 F  (N)","弹簧力  (N)","摩擦力  (N)","合力  (N)","沿坡重力  (N)","支持力  (N)","机械能  (J)"};
    Button play;
    Track p;
    bool running;
    int count;
    Stopwatch clock=new Stopwatch();
    Timer timer=new Timer{Interval=16};
    double carry;
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        Application.Run(new Lab());
    }
    Button Btn(Control parent,string title,int x,int y,int width,Action action,bool primary=false){
        var b=new Button{Text=title,Bounds=new Rectangle(x,y,width,34),FlatStyle=FlatStyle.Flat,
            BackColor=primary?teal:paper,ForeColor=primary?Color.White:ink,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=primary?teal:grid;
        b.Click+=delegate{action();};parent.Controls.Add(b);return b;
    }
    void LabelAt(string title,int y,Color color){
        side.Controls.Add(new Label{Text=title,Location=new Point(16,y),AutoSize=true,ForeColor=color});
    }
    void Combo(Control parent,ComboBox box,int x,int y,int width,string[] items){
        box.DropDownStyle=ComboBoxStyle.DropDownList;
        box.SetBounds(x,y,width,30);parent.Controls.Add(box);
        if(items!=null){box.Items.AddRange(items);box.SelectedIndex=0;}
    }
    public Lab(){
        Text="力学实验室   /   斜面 · 弹簧 · 摩擦";
        Font=new Font("Microsoft YaHei UI",10); ForeColor=ink;
        DoubleBuffered=true; ResizeRedraw=true; AutoScaleMode=AutoScaleMode.None;
        BackColor=paper;
        MinimumSize=new Size(1030,690);ClientSize=new Size(1180,775);
        StartPosition=FormStartPosition.CenterScreen;
        side.Dock=DockStyle.Left;side.Width=292;side.AutoScroll=true;side.BackColor=paper;Controls.Add(side);
        LabelAt("实验场景   /   独立保存当前进度",16,teal);
        Combo(side,tracks,16,47,244,null);
        tracks.SelectedIndexChanged+=delegate{
            Pause();p=(Track)tracks.SelectedItem;
            SetSceneEnabled(p!=null);
            if(p!=null)Sync();
        };
        add=Btn(side,"新增斜面",16,83,118,delegate{Add(new Track(),"斜面");});
        Btn(side,"移除当前",142,83,118,delegate{
            if(tracks.Items.Count==0)return;
            int i=tracks.SelectedIndex;
            tracks.Items.RemoveAt(i); tracks.SelectedIndex=Math.Min(i,tracks.Items.Count-1);
        });
        LabelAt("参数   /   正方向沿坡向上",137,teal);
        decimal[] low={0,0,0,.01m,0,0,-10000,-100,-100};
        decimal[] high={90,10,10,1000,100,10000,10000,100,100};
        for(int i=0;i<9;i++){
            int y=168+i*36;
            LabelAt(labels[i],y+3,ink);
            var n=inputs[i]=new NumericUpDown{Minimum=low[i],Maximum=high[i],DecimalPlaces=3,
                Increment=i==1||i==2?.05m:i==3||i==4||i==7?.1m:1,TextAlign=HorizontalAlignment.Right};
            n.SetBounds(156,y,104,28);side.Controls.Add(n);
            n.Enter+=delegate{n.Select(0,n.Text.Length);};
        }
        Btn(side,"应用参数并暂停",16,501,244,delegate{Apply(false);},true);
        Btn(side,"从初值重置",16,543,118,delegate{Apply(true);});
        Btn(side,"撤去外力",142,543,118,delegate{
            Pause();p.Change(delegate{p.Force=0;});inputs[6].Value=0;Invalidate();
        });
        LabelAt("初值仅在重置时生效，k = 0 关闭弹簧",589,muted);
        Btn(side,"导出当前轨迹 CSV",16,625,244,Export);
        side.AutoScrollMinSize=new Size(0,678);
        play=Btn(this,"开始",314,17,94,Toggle,true);
        Btn(this,"+ 1 ms",416,17,82,delegate{Pause();Advance(.001);});
        Btn(this,"+ 10 ms",506,17,86,delegate{Pause();Advance(.01);});
        Combo(this,speed,606,20,92,new[]{"0.05 ×","0.1 ×","0.5 ×","1 ×","2 ×","5 ×"});
        speed.SelectedIndex=3;
        Combo(this,metric,720,20,181,quantities);
        metric.SelectedIndex=2;metric.SelectedIndexChanged+=delegate{Invalidate();};
        Combo(this,span,910,20,86,new[]{"0.1 s","1 s","8 s","30 s"});
        span.SelectedIndex=2;span.SelectedIndexChanged+=delegate{Invalidate();};
        timer.Tick+=delegate{
            double dt=Math.Min(.1,clock.Elapsed.TotalSeconds);clock.Restart();
            carry+=dt*new[]{.05,.1,.5,1,2,5}[speed.SelectedIndex];
            while(carry>=.001){p.Step(.001);carry-=.001;if(++ticks%5==0)p.Record();}
            Invalidate();
        };
        SetSceneEnabled(false);
    }
    protected override void Dispose(bool disposing){
        if(disposing)timer.Dispose();
        base.Dispose(disposing);
    }
    int ticks;
    void SetSceneEnabled(bool enabled){
        foreach(Control control in side.Controls)control.Enabled=control==add||enabled;
        foreach(Control control in Controls)if(control!=side)control.Enabled=enabled;
    }
    void Add(Track t,string title){
        t.Name=(++count).ToString("00")+"    "+title;t.Reset();
        tracks.Items.Add(t);tracks.SelectedItem=t;
    }
    void Sync(){
        double[] vals={p.Angle,p.Static,p.Kinetic,p.Mass,p.G,p.K,p.Force,p.X0,p.V0};
        for(int i=0;i<vals.Length;i++)inputs[i].Value=(decimal)vals[i];
        Invalidate();
    }
    void Apply(bool reset){
        Pause();
        double[] v=Array.ConvertAll(inputs,n=>(double)n.Value);
        if(v[2]>v[1]){MessageBox.Show("请将动摩擦系数设为小于或等于静摩擦系数。");return;}
        Action edit=delegate{
            p.Angle=v[0];p.Static=v[1];p.Kinetic=v[2];p.Mass=v[3];p.G=v[4];
            p.K=v[5];p.Force=v[6];p.X0=v[7];p.V0=v[8];
        };
        if(reset){edit();p.Reset();}else p.Change(edit);
        Invalidate();
    }
    void Pause(){
        timer.Stop();running=false;play.Text="开始";carry=0;
        if(p!=null && p.History[p.History.Count-1].T<p.T)p.Record();
        Invalidate();
    }
    void Toggle(){
        if(running){Pause();return;}
        running=true;play.Text="暂停";clock.Restart();timer.Start();
    }
    void Advance(double dt){p.Step(dt);p.Record();Invalidate();}
    void Export(){
        Pause();
        using(var d=new SaveFileDialog{Filter="CSV 文件|*.csv",FileName=p.Name.Trim()+".csv"}){
            if(d.ShowDialog()!=DialogResult.OK)return;
            try{
                using(var file=new StreamWriter(d.FileName,false,new UTF8Encoding(true))){
                    file.WriteLine("时间(s),位移(m),速度(m/s),加速度(m/s²),外力(N),弹簧力(N),摩擦力(N),合力(N),沿坡重力(N),支持力(N),机械能(J)");
                    foreach(var s in p.History){
                        file.WriteLine(s.T.ToString("R",CultureInfo.InvariantCulture)+","+string.Join(",",Array.ConvertAll(s.Values,x=>x.ToString("R",CultureInfo.InvariantCulture))));
                    }
                }
            }catch(IOException e){MessageBox.Show(e.Message);}catch(UnauthorizedAccessException e){MessageBox.Show(e.Message);}
        }
    }
    static string F(double x){
        if(Math.Abs(x)<1e-12)return "0";
        return Math.Abs(x)>=10000||Math.Abs(x)<.001?x.ToString("0.##E+0"):x.ToString("0.####");
    }
    void Txt(Graphics g,string str,float x,float y,Color color,float size=10){
        using(var f=new Font(Font.FontFamily,size,GraphicsUnit.Point))
        using(var b=new SolidBrush(color))g.DrawString(str,f,b,x,y);
    }
    void Line(Graphics g,Color color,float x,float y,float u,float v,float width=1){
        using(var pen=new Pen(color,width))g.DrawLine(pen,x,y,u,v);
    }
    void Arrow(Graphics g,Color color,float x,float y,double value,double scale,float dx,float dy){
        if(Math.Abs(value)<1e-10)return;
        float length=(float)(value/scale*65);
        using(var pen=new Pen(color,2.5f)){
            pen.EndCap=LineCap.ArrowAnchor;
            g.DrawLine(pen,x,y,x+dx*length,y+dy*length);
        }
    }
    void Scene(Graphics g,int left,int top,int width,int height,Sample s){
        var state=g.Save();
        g.SetClip(new Rectangle(left,top,width,height));
        double r=p.Angle*Math.PI/180;
        float c=(float)Math.Cos(r),q=(float)Math.Sin(r);
        float reach=Math.Min((width-65)/2/(c+.001f),(height-65)/2/(q+.001f));
        float offset=(float)(.46*reach*Math.Tanh(s.X));
        g.TranslateTransform(left+width/2,top+height/2+19);
        Line(g,grid,-reach*c,reach*q,reach*c+45,reach*q);
        if(p.Angle>0)using(var pen=new Pen(muted))g.DrawArc(pen,-reach*c-39,reach*q-39,78,78,-(float)p.Angle,(float)p.Angle);
        g.RotateTransform(-(float)p.Angle);
        Line(g,ink,-reach,0,reach,0,3);
        for(float i=-reach;i<reach;i+=13)Line(g,muted,i,2,i-5,8);
        Line(g,teal,0,0,0,13,2);
        if(p.K>0){
            Line(g,ink,-reach,0,-reach,-36,4);
            float prev=-reach,py=-17;
            for(int i=1;i<=26;i++){
                float next=-reach+(reach+offset-21)*i/26,ny=i==26?-17:i%2==0?-24:-10;
                Line(g,blue,prev,py,next,ny,2);prev=next;py=ny;
            }
        }
        using(var brush=new SolidBrush(teal))g.FillRectangle(brush,offset-21,-35,42,34);
        double scale=Math.Max(.001,Math.Max(Math.Abs(s.External),Math.Max(Math.Abs(s.Spring),Math.Max(Math.Abs(s.Friction),p.Mass*p.G))));
        Arrow(g,orange,offset,-43,s.External,scale,1,0);
        Arrow(g,blue,offset,-17,s.Spring,scale,1,0);
        Arrow(g,Color.MediumVioletRed,offset,-4,s.Friction,scale,1,0);
        Arrow(g,teal,offset,-17,s.Normal,scale,0,-1);
        Arrow(g,ink,offset,-17,p.Mass*p.G,scale,-q,c);
        g.Restore(state);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(p==null){
            Txt(e.Graphics,"点击左侧「新增斜面」开始设置实验参数。",320,78,ink,13);
            return;
        }
        Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        int l=314,w=ClientSize.Width-l-20,h=ClientSize.Height;
        int mid=66+Math.Min(350,(h-300)/2+38),split=l+w-263;
        Sample s=p.Read();
        Txt(g,"θ  "+F(p.Angle)+"°     μs  "+F(p.Static)+"     μk  "+F(p.Kinetic),l+14,78,ink);
        Txt(g,"t = "+p.T.ToString("0.000")+" s",split+12,78,teal,12);
        Scene(g,l,105,split-l,mid-141,s);
        Txt(g,"位移示意   ·   绿刻度为 x = 0   ·   "+(s.Rest?"静止":s.V==0?"即将滑动":s.V>0?"沿坡向上":"沿坡向下"),l+14,mid-30,muted);
        Line(g,grid,split,79,split,mid-13);
        string[] names={"外力","弹簧力","摩擦力","重力","支持力","沿坡合力","最大静摩擦力","机械能"};
        double[] data={s.External,s.Spring,s.Friction,p.Mass*p.G,s.Normal,s.Net,p.Static*s.Normal,s.Energy};
        Color[] colors={orange,blue,Color.MediumVioletRed,ink,teal,ink,muted,muted};
        for(int i=0;i<8;i++){
            int yy=112+i*(mid-134)/7;
            Txt(g,names[i],split+13,yy,colors[i]);
            Txt(g,F(data[i])+(i==7?" J":" N"),split+132,yy,colors[i]);
        }
        int y=mid+11;
        string[] heads={"状态","x  (m)","v  (m/s)","a  (m/s²)","弹簧力 (N)","外力 (N)"};
        for(int i=0;i<6;i++)Txt(g,heads[i],l+13+i*w/6,y+8,muted);
        Row(g,l,w,y+35,"当前",s,teal);
        if(p.Before!=null){
            Row(g,l,w,y+62,"改变前",p.Before,ink);
            Row(g,l,w,y+89,"改变后",p.After,blue);
        }else Txt(g,"点击「撤去外力」或「应用参数并暂停」，查看同一时刻的前后对照。",l+13,y+78,muted);
        Chart(g,l,y+133,w,h-y-148);
    }
    void Row(Graphics g,int l,int w,int y,string title,Sample s,Color col){
        string[] vals={title,F(s.X),F(s.V),F(s.A),F(s.Spring),F(s.External)};
        for(int i=0;i<6;i++)Txt(g,vals[i],l+13+i*w/6,y,col);
    }
    void Chart(Graphics g,int l,int y,int w,int height){
        int index=Math.Max(0,metric.SelectedIndex);
        Txt(g,quantities[index]+"    /    时间 (s)",l+13,y+8,ink);
        if(p.After!=null)Txt(g,"上次改变  "+p.After.T.ToString("0.000")+" s",l+w-220,y+8,orange);
        double duration=new[]{.1,1,8,30}[Math.Max(0,span.SelectedIndex)];
        double start=Math.Max(0,p.T-duration);
        int first=p.History.Count-1;
        while(first>0 && p.History[first-1].T>=start)first--;
        double max=.00001;
        for(int i=first;i<p.History.Count;i++)max=Math.Max(max,Math.Abs(p.History[i].ValueAt(index)));
        int left=l+85,right=l+w-39,top=y+45,bottom=y+height-32;
        Func<double,float> px=t=>left+(float)((t-start)/duration*(right-left));
        Func<double,float> py=v=>top+(float)((1-v/max)*.5*(bottom-top));
        for(int i=-1;i<=1;i++){
            float b=py(i*max);Line(g,i==0?muted:grid,left,b,right,b);
            Txt(g,F(i*max),l+7,b-9,muted,9);
        }
        for(int i=0;i<=8;i+=2){
            double label=start+i*duration/8;
            float x=px(label);Line(g,grid,x,top,x,bottom);
            Txt(g,label.ToString("0.000"),x-17,bottom+5,muted,9);
        }
        if(p.After!=null && p.After.T>=start)Line(g,orange,px(p.After.T),top,px(p.After.T),bottom);
        var points=new List<PointF>();
        for(int i=first;i<p.History.Count;i++){
            var s=p.History[i];points.Add(new PointF(px(s.T),py(s.ValueAt(index))));
        }
        if(points.Count>1)using(var pen=new Pen(teal,2))g.DrawLines(pen,points.ToArray());
        var last=points[points.Count-1];
        g.FillEllipse(Brushes.Teal,last.X-3,last.Y-3,6,6);
    }
}
