using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Linq;

partial class ADBPlay {
 // All deadlines use the same monotonic clock. No background task may inject
 // a delayed touch after focus loss, rotation or a profile change.
 sealed class Gesture {
  public Bind Binding;
  public long Due,Start;
  public bool Active,Hold;
  public Point First,Last;
 }
 readonly Dictionary<int,Gesture> jobs=new Dictionary<int,Gesture>();
 Button actionSettings;
 static string[] names={"Удержание","Нажатие","Свайп","Перетаскивание"};
 Point ShiftPoint(Point p,int x,int y){return new Point(Clamp(p.X+x,0,sz.Width-1),Clamp(p.Y+y,0,sz.Height-1));}
 void Schedule(Bind b,long now){
  if(b.Steps.Count>0){RunCombo(b,now);return;}
  int k=b.Key;
  Up(k);deferred.Remove(k);started.Remove(k);
  var start=ShiftPoint(Target(b),b.OffsetX,b.OffsetY);
  jobs[k]=new Gesture{Binding=b,Due=now+b.Delay,First=start,Last=ShiftPoint(start,b.SwipeX,b.SwipeY)};
  if(b.Delay>0){feedback.Text=Title(k)+"   •   через "+b.Delay+" мс";flashUntil=now+b.Delay+200;}
  Advance(k,now);
 }
 void Advance(int k,long now){
  Gesture j;if(!jobs.TryGetValue(k,out j)||now<j.Due)return;
  Bind b=j.Binding;
  if(!j.Active){
   if(b.Mode==3){
    jobs.Remove(k);
    if(held.Contains(k))BeginMouseDrag(k,j.First);
    return;
   }
   if(b.Mode==0&&data.TapMode&&!smoke){jobs.Remove(k);Tap(k,j.First);return;}
   j.Start=now;j.Active=true;
   Send(k,0,j.First);
   if(!touches.ContainsKey(k)){jobs.Remove(k);return;}
   if(b.Mode==0){started[k]=now;jobs.Remove(k);return;}
  }
  if(j.Hold)return;
  long elapsed=now-j.Start;
  int duration=Clamp(b.Duration,20,30000);
  if(b.Mode==2&&elapsed>0){
   double t=Math.Min(1.0,elapsed/(double)duration);
   Point p=new Point((int)Math.Round(j.First.X+(j.Last.X-j.First.X)*t),(int)Math.Round(j.First.Y+(j.Last.Y-j.First.Y)*t));
   if(touches[k]!=p)Send(k,2,p);
  }
  if(elapsed>=duration+(b.Mode==2?b.EndHold:0)){Up(k);jobs.Remove(k);}
 }
 void DrawGesture(Graphics g,Bind b){
  if(b.Key>=Stick||b.Key==0)return;
  var start=ShiftPoint(Target(b),b.OffsetX,b.OffsetY);
  var end=ShiftPoint(start,b.SwipeX,b.SwipeY);
  Func<Point,Point> screen=p=>new Point(p.X*box.Width/sz.Width,p.Y*box.Height/sz.Height);
  Point a=screen(start),z=screen(end);
  using(var pen=new Pen(Color.Gold,2)){
   if(b.OffsetX!=0||b.OffsetY!=0){pen.DashStyle=DashStyle.Dot;g.DrawLine(pen,Pixel(b),a);g.DrawEllipse(pen,a.X-5,a.Y-5,10,10);}
   if(b.Mode==2&&a!=z){pen.DashStyle=DashStyle.Solid;pen.EndCap=LineCap.ArrowAnchor;pen.Width=4;g.DrawLine(pen,a,z);if(b==selected){g.FillEllipse(Brushes.Gold,z.X-9,z.Y-9,18,18);g.DrawEllipse(Pens.Black,z.X-9,z.Y-9,18,18);}}
  }
 }
 void Configure(){
  if(!editing||pending||selected==null||selected.Key>=Stick)return;
  FinishDrag(false);var b=selected;if(b.Steps.Count>0){EditCombo(b);return;}
  using(var form=new Form{Text="Действие клавиши   •   "+Title(b.Key),BackColor=bg,ForeColor=Color.White,
    Font=Font,ClientSize=new Size(460,515),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
   LabelAt(form,22,12,405,36,"Клавиша   "+Title(b.Key),mint,14,true);
   var modeBox=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=tile,ForeColor=Color.White};
   modeBox.Items.AddRange(names);modeBox.SetBounds(23,58,413,32);form.Controls.Add(modeBox);
   var help=LabelAt(form,23,92,414,48,"",muted,9.5f);
   var fields=new List<NumericUpDown>();var captions=new List<Label>();
   string[] labels={"Задержка до старта, мс","Длительность, мс","Сдвиг точки X, пикс.","Сдвиг точки Y, пикс.","Свайп по X, пикс.","Свайп по Y, пикс.","Удержание в конце, мс"};
   int[] values={b.Delay,b.Duration,b.OffsetX,b.OffsetY,b.SwipeX,b.SwipeY,b.EndHold};
   for(int n=0;n<values.Length;n++){
    int y=146+n*36;captions.Add(LabelAt(form,23,y,263,27,labels[n],Color.White,10));
    bool axis=n>=2&&n<=5;
    var field=new NumericUpDown{Minimum=axis?-10000:n==1?20:0,Maximum=axis?10000:30000,BackColor=tile,ForeColor=Color.White,Increment=10};
    field.Value=Math.Max(field.Minimum,Math.Min(field.Maximum,values[n]));field.SetBounds(285,y,151,27);form.Controls.Add(field);fields.Add(field);
   }
   var note=LabelAt(form,23,399,420,39,"+X вправо, −X влево.  +Y вниз, −Y вверх.\n1000 мс = 1 секунда.",muted,9);
   var cancel=ActionAt(form,453,"Отмена",()=>form.Close());cancel.Width=120;cancel.Left=23;form.CancelButton=cancel;
   Button apply=null;
   modeBox.SelectedIndexChanged+=(s,e)=>{
    int m=modeBox.SelectedIndex;
    int y=146;
    for(int n=0;n<fields.Count;n++){
     bool show=n==0||n==2||n==3||m==2||(n==1&&m==1);
     captions[n].Visible=fields[n].Visible=show;
     if(show){captions[n].Top=fields[n].Top=y;y+=36;}
    }
    note.Top=y;cancel.Top=apply.Top=y+46;form.ClientSize=new Size(460,y+102);
    help.Text=m==3?"Зажмите кнопку и ведите мышь. Касание не прерывается до отпускания, даже если мышь остановилась.":m==0?(data.TapMode?"В режиме ADB tap сработает одно касание. Для удержания выберите мультитач.":"Отпустили клавишу — отпустили палец. Если отпустить до старта, касания не будет."):m==1?"Нажмите один раз. Палец останется на экране на указанное время, даже если отпустить клавишу.":"Палец пройдёт заданное расстояние за указанное время. Отпускать клавишу можно сразу.";
   };
   apply=ActionAt(form,453,"Применить",()=>{
    if(modeBox.SelectedIndex==2&&fields[4].Value==0&&fields[5].Value==0){help.Text="Задайте расстояние свайпа по X или Y.";return;}
    Snapshot();b.Mode=modeBox.SelectedIndex;b.Delay=(int)fields[0].Value;b.Duration=(int)fields[1].Value;
    b.OffsetX=(int)fields[2].Value;b.OffsetY=(int)fields[3].Value;b.SwipeX=(int)fields[4].Value;b.SwipeY=(int)fields[5].Value;b.EndHold=(int)fields[6].Value;
    form.DialogResult=DialogResult.OK;
   });apply.SetBounds(279,453,157,41);apply.BackColor=mint;apply.ForeColor=bg;form.AcceptButton=apply;
   modeBox.SelectedIndex=Clamp(b.Mode,0,3);
   if(form.ShowDialog(this)==DialogResult.OK)status.Text="Действие настроено. Нажмите F2, чтобы сохранить раскладку.";
  }
  RefreshEditor();
 }
 void TestGestures(){
  var b=new Bind(81,5000,5000){Mode=2,Delay=250,Duration=300,OffsetX=30,OffsetY=-20,SwipeX=100,SwipeY=-200,EndHold=75};
  Schedule(b,100);Advance(81,349);if(touches.ContainsKey(81))throw new Exception("early");
  Advance(81,350);Point p=Target(b);p.Offset(30,-20);if(touches[81]!=p)throw new Exception("offset");
  Advance(81,500);p.Offset(50,-100);if(touches[81]!=p)throw new Exception("motion");
  Advance(81,650);p.Offset(50,-100);if(touches[81]!=p)throw new Exception("end");
  Advance(81,725);if(touches.ContainsKey(81))throw new Exception("up");
  b.Mode=1;Schedule(b,0);Advance(81,250);Advance(81,551);if(touches.Count!=0)throw new Exception("tap");
  Schedule(b,0);ResetInput();Advance(81,500);if(touches.Count!=0)throw new Exception("cancel");
  Console.WriteLine("OK delay, offset, swipe, end hold, timed press, cancel");
 }
}
