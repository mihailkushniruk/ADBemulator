using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

public class ComboStep {
 public int X,Y,Wait,Duration=100;
 public bool Hold;
 public ComboStep Clone(){return (ComboStep)MemberwiseClone();}
}
partial class ADBPlay {
 const int ComboBase=1000;
 void RunCombo(Bind b,long now){
  int first=ComboBase+b.Key*32;
  for(int n=0;n<32;n++){Up(first+n);jobs.Remove(first+n);}
  long due=now;
  for(int n=0;n<Math.Min(32,b.Steps.Count);n++){
   ComboStep step=b.Steps[n];due+=Clamp(step.Wait,0,30000);
   var tap=new Bind(b.Key,step.X,step.Y){Mode=1,Duration=step.Duration};
   jobs[first+n]=new Gesture{Binding=tap,First=Target(tap),Due=due,Hold=step.Hold};
   Advance(first+n,now);
  }
  feedback.Text=Title(b.Key)+"   •   Комбо × "+b.Steps.Count;feedback.ForeColor=mint;flashUntil=now+1000;
 }
 void ReleaseComboHolds(int key){
  if(jobs.Count==0)return;
  int first=ComboBase+key*32;
  for(int id=first;id<first+32;id++){
   Gesture job;
   if(!jobs.TryGetValue(id,out job)||!job.Hold)continue;
   jobs.Remove(id);Up(id);
  }
 }
 static void MoveBinding(Bind b,int x,int y){
  int dx=x-b.X,dy=y-b.Y;
  foreach(var step in b.Steps){
   dx=Clamp(dx,-step.X,9999-step.X);dy=Clamp(dy,-step.Y,9999-step.Y);
  }
  b.X+=dx;b.Y+=dy;
  foreach(var step in b.Steps){step.X+=dx;step.Y+=dy;}
 }
 ComboPanel comboPanel;
 void EditCombo(Bind source){
  if(!editing||pending||comboPanel!=null)return;FinishDrag(false);
  comboPanel=new ComboPanel(this,source);Controls.Add(comboPanel);comboPanel.BringToFront();
  bar.Visible=box.Visible=status.Visible=false;
 }
 void FinishCombo(Bind source,Bind result){
  var old=comboPanel;comboPanel=null;Controls.Remove(old);old.Dispose();
  bar.Visible=box.Visible=status.Visible=true;Arrange();ActiveControl=null;
  if(result==null)return;
  Snapshot();if(source!=null)data.Points.Remove(source);
  selected=result;data.Points.Add(selected);Place(0);RefreshEditor();
  status.Text=Title(selected.Key)+"   •   "+selected.Steps.Count+" точек. ПКМ — изменить. F2 — сохранить.";
 }
 void DrawSteps(Graphics g,Bind b){
  var previous=Pixel(b);int n=0;
  foreach(var step in b.Steps){
   n++;if(n==1)continue;
   Point p=new Point(step.X*box.Width/10000,step.Y*box.Height/10000);
   using(var pen=new Pen(Color.Plum,2)){pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;g.DrawLine(pen,previous,p);}
   var r=new Rectangle(p.X-12,p.Y-12,24,24);
   g.FillEllipse(Brushes.MidnightBlue,r);g.DrawEllipse(Pens.Plum,r);
   TextRenderer.DrawText(g,n.ToString(),Font,r,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
   previous=p;
  }
 }
 void TestControlChanges(){
  var b=new Bind(81,1000,3000);
  b.Steps.Add(new ComboStep{X=1000,Y=3000,Wait=0,Duration=120});
  b.Steps.Add(new ComboStep{X=7000,Y=6000,Wait=0,Duration=180});
  b.Steps.Add(new ComboStep{X=5000,Y=5000,Wait=150,Duration=100});
  Schedule(b,100);int id=ComboBase+81*32;
  if(touches.Count!=2||jobs.Count!=3)throw new Exception("simultaneous");
  Advance(id,220);Advance(id+2,249);if(touches.Count!=1)throw new Exception("early combo");
  Advance(id+2,250);if(touches.Count!=2)throw new Exception("delay combo");
  Schedule(b,300);if(touches.Count!=2)throw new Exception("restart combo");
  ResetInput();if(touches.Count!=0||jobs.Count!=0)throw new Exception("cancel combo");
  b.Steps[0].Hold=true;
  held.Add(81);Schedule(b,0);Advance(id,500);Advance(id+1,180);
  if(!touches.ContainsKey(id)||touches.ContainsKey(id+1))throw new Exception("mixed combo");
  Release(81);Advance(id+2,500);
  if(touches.ContainsKey(id)||!touches.ContainsKey(id+2))throw new Exception("independent timed step");
  ResetInput();held.Add(81);b.Steps[0].Wait=150;Schedule(b,0);Release(81);Advance(id,150);
  if(jobs.ContainsKey(id)||touches.ContainsKey(id))throw new Exception("early release");
  ResetInput();b.Steps[0].Wait=0;held.Add(81);Schedule(b,0);Release(81);
  if(touches.ContainsKey(id)||!touches.ContainsKey(id+1))throw new Exception("early timed step lost");
  ResetInput();
  var copy=b.Clone();MoveBinding(copy,2000,4000);
  if(copy.Steps[1].X!=8000||b.Steps[1].X!=7000)throw new Exception("clone combo");
  using(var ms=new System.IO.MemoryStream()){
   var tmp=new LayoutData();tmp.Points.Add(copy);xml.Serialize(ms,tmp);ms.Position=0;
   var saved=((LayoutData)xml.Deserialize(ms)).Points[0];if(!saved.Steps[0].Hold||saved.Steps[1].Hold||saved.Steps[2].Wait!=150)throw new Exception("combo XML");
  }
  var origin=new Point(sz.Width*62/100,sz.Height/2);int oldSpeed=data.Speed;bool inverted=data.InvertY;
  data.Speed=100;data.InvertY=false;TurnBy(13,-8);
  if(touches[Look]!=new Point(origin.X+13,origin.Y-8))throw new Exception("1:1");
  data.Speed=50;TurnBy(-6,4);if(touches[Look]!=new Point(origin.X+10,origin.Y-6))throw new Exception("50%");
  data.Speed=200;TurnBy(2,3);if(touches[Look]!=new Point(origin.X+14,origin.Y))throw new Exception("200%");
  data.Speed=oldSpeed;data.InvertY=inverted;
  Console.WriteLine("OK hold + tap, delayed release, key-up, mouse XY at 50/100/200%");
  TurnBy(2000,0);ResetInput();
  Console.WriteLine("OK simultaneous and delayed combo, restart, cancel, move, XML, mouse turn");
 }
 sealed class ComboPanel:UserControl {
  readonly ADBPlay app;
  readonly Bind source;
  public Bind result;
  readonly ScreenBox canvas=new ScreenBox();
  readonly Panel sidebar=new Panel();
  readonly ListBox steps=new ListBox();
  readonly NumericUpDown delay=new NumericUpDown(),duration=new NumericUpDown();
  readonly CheckBox hold=new CheckBox();
  readonly Label hint;
  readonly Button keyButton;
  readonly List<ComboStep> points=new List<ComboStep>();
  int key,index=-1;
  bool capture,loading,moving;
  Rectangle frame;
  Button ButtonAt(int x,int y,int width,string name,Action act){
   var b=new SoftButton{Text=name,BackColor=app.tile,ForeColor=Color.White,Font=Font};
   b.SetBounds(x,y,width,38);sidebar.Controls.Add(b);b.Click+=(s,e)=>{ActiveControl=null;act();};return b;
  }
  void Field(NumericUpDown n,int y,string text,int min){
   app.LabelAt(sidebar,14,y,173,29,text,app.muted,9.5f);
   n.SetBounds(196,y,91,30);n.Minimum=min;n.Maximum=30000;n.Increment=10;n.BackColor=app.tile;n.ForeColor=Color.White;
   sidebar.Controls.Add(n);n.ValueChanged+=(s,e)=>{if(loading||index<0)return;points[index].Wait=(int)delay.Value;points[index].Duration=(int)duration.Value;UpdateList();};
  }
  readonly TextBox comboName=new TextBox();
  public ComboPanel(ADBPlay owner,Bind old){
   app=owner;source=old;Dock=DockStyle.Fill;Font=owner.Font;BackColor=owner.BackColor;ForeColor=Color.White;
   sidebar.Width=308;sidebar.BackColor=app.bg;sidebar.Dock=DockStyle.Left;sidebar.AutoScroll=true;
   canvas.Dock=DockStyle.Fill;canvas.BackColor=BackColor;Controls.Add(canvas);Controls.Add(sidebar);
   app.LabelAt(sidebar,14,9,270,33,"Комбо",app.mint,15,true);
   app.LabelAt(sidebar,14,44,48,32,"Имя",app.muted,10);
   comboName.SetBounds(66,47,218,30);comboName.MaxLength=32;comboName.ForeColor=Color.White;comboName.BackColor=app.tile;
   comboName.Text=old==null?"":old.Caption;sidebar.Controls.Add(comboName);
   keyButton=ButtonAt(14,101,272,"Назначить клавишу",()=>{capture=true;keyButton.Text="Нажмите клавишу или мышь…";});
   steps.SetBounds(14,151,272,122);steps.BackColor=app.tile;steps.ForeColor=Color.White;steps.BorderStyle=BorderStyle.None;steps.IntegralHeight=false;
   steps.SelectedIndexChanged+=(s,e)=>{if(!loading&&steps.SelectedIndex>=0)SelectStep(steps.SelectedIndex);};sidebar.Controls.Add(steps);
   ButtonAt(14,284,78,"↑ Выше",()=>Reorder(-1));ButtonAt(97,284,78,"↓ Ниже",()=>Reorder(1));
   ButtonAt(180,284,106,"Удалить",()=>{if(index>=0){points.RemoveAt(index);SelectStep(Math.Min(index,points.Count-1));}});
   Field(delay,333,"Пауза до старта, мс",0);Field(duration,407,"Длительность, мс",20);
   hold.SetBounds(14,368,274,31);hold.ForeColor=app.mint;hold.Text="До отпускания клавиши";sidebar.Controls.Add(hold);
   hold.CheckedChanged+=(s,e)=>{
    if(loading||index<0)return;
    points[index].Hold=hold.Checked;duration.Enabled=!hold.Checked;UpdateList();Explain();
   };
   ButtonAt(14,448,272,"Все точки одновременно",()=>{foreach(var p in points)p.Wait=0;SelectStep(index);});
   hint=app.LabelAt(sidebar,14,491,273,88,"",app.muted,9.4f);
   ButtonAt(14,586,106,"Отмена",Close);
   var done=ButtonAt(127,586,159,"Применить",Apply);done.BackColor=owner.mint;done.ForeColor=owner.bg;
   if(old!=null){
    key=old.Key;points.AddRange(old.Steps.Select(p=>p.Clone()));
    if(points.Count==0)points.Add(new ComboStep{X=old.X,Y=old.Y,Wait=old.Delay,Duration=old.Duration,Hold=old.Mode==0});
   }
   SelectStep(points.Count-1);KeyText();
   canvas.Paint+=Draw;canvas.Resize+=(s,e)=>canvas.Invalidate();
   canvas.MouseDown+=ClickCanvas;canvas.MouseUp+=(s,e)=>{moving=false;canvas.Capture=false;};
   canvas.MouseMove+=(s,e)=>{if(moving&&index>=0&&e.Button==MouseButtons.Left)SetPosition(points[index],e.Location);};

  }
  public void Close(){app.FinishCombo(source,null);}
  void KeyText(){keyButton.Text=key==0?"Назначить клавишу":"Клавиша  "+Title(key)+"  · изменить";}
  void Warn(string message){hint.ForeColor=Color.LightSalmon;hint.Text=message;}
  public bool PreFilterMessage(ref Message m){
   if(GetForegroundWindow()!=app.Handle)return false;
   int k=0;
   if(m.Msg==256||m.Msg==260){
    k=m.WParam.ToInt32();
    if(k==27){if(capture){capture=false;KeyText();}else Close();return true;}
    if(k==115&&(ModifierKeys&Keys.Alt)!=0)return false;
   }else if(m.Msg==513)k=1;else if(m.Msg==516)k=2;else if(m.Msg==519)k=4;
   else if(m.Msg==523)k=((m.WParam.ToInt64()>>16)&65535)==1?5:6;
   if(!capture||k==0)return false;
   if(new[]{112,113,114,119,120,122,91,92}.Contains(k)||IsDir(k)&&app.Find(Stick)!=null){Warn("Эта клавиша занята. Выберите другую.");return true;}
   var conflict=app.Find(k);
   if(conflict!=null&&conflict!=source){Warn("Клавиша уже назначена. Выберите другую или откройте существующую метку.");return true;}
   key=k;capture=false;KeyText();SelectStep(index);return true;
  }
  void SelectStep(int i){
   index=i;loading=true;delay.Enabled=hold.Enabled=i>=0;
   hold.Checked=i>=0&&points[i].Hold;duration.Enabled=i>=0&&!hold.Checked;
   delay.Value=i<0?0:points[i].Wait;duration.Value=i<0?100:points[i].Duration;
   loading=false;UpdateList();
   Explain();
  }
  void Explain(){
   hint.ForeColor=app.muted;hint.Text=points.Count==0?"Назначьте клавишу и щёлкните по точкам на снимке игры. Shift + щелчок — повтор в той же точке.":hold.Checked?"Эта точка удерживается, пока нажата клавиша. Отпустите до конца паузы — касания не будет.":"Длительность задаёт время касания. Пауза считается от старта предыдущей точки. 0 мс — одновременно.";
  }
  void UpdateList(){
   loading=true;steps.BeginUpdate();steps.Items.Clear();
   for(int n=0;n<points.Count;n++)steps.Items.Add("  "+(n+1)+"     +"+points[n].Wait+" мс     /     "+(points[n].Hold?"Удержание":points[n].Duration+" мс"));
   steps.SelectedIndex=index;steps.EndUpdate();loading=false;canvas.Invalidate();
  }
  void Reorder(int delta){
   int target=index+delta;if(index<0||target<0||target>=points.Count)return;
   var p=points[index];points.RemoveAt(index);points.Insert(target,p);SelectStep(target);
  }
  Point PixelAt(ComboStep p){return new Point(frame.X+p.X*frame.Width/10000,frame.Y+p.Y*frame.Height/10000);}
  void SetPosition(ComboStep p,Point pos){
   p.X=Clamp((pos.X-frame.X)*10000/frame.Width,0,9999);p.Y=Clamp((pos.Y-frame.Y)*10000/frame.Height,0,9999);canvas.Invalidate();
  }
  void ClickCanvas(object s,MouseEventArgs e){
   if(e.Button!=MouseButtons.Left||!frame.Contains(e.Location))return;
   int hit=points.FindLastIndex(p=>Distance(PixelAt(p),e.Location)<17);
   if(hit<0||(ModifierKeys&Keys.Shift)!=0){
    if(points.Count>=32){Warn("Максимум 32 шага.");return;}
    var p=new ComboStep{Wait=points.Count==0?0:150};SetPosition(p,e.Location);points.Add(p);hit=points.Count-1;
   }
   SelectStep(hit);moving=true;canvas.Capture=true;
  }
  void Draw(object s,PaintEventArgs e){
   var g=e.Graphics;var size=app.sz;
   double scale=Math.Min((canvas.Width-18.0)/size.Width,(canvas.Height-18.0)/size.Height);
   int w=(int)(size.Width*scale),h=(int)(size.Height*scale);if(w<1||h<1)return;
   frame=new Rectangle((canvas.Width-w)/2,(canvas.Height-h)/2,w,h);g.DrawImage(app.shot,frame);
   using(var shade=new SolidBrush(Color.FromArgb(70,0,0,0)))g.FillRectangle(shade,frame);
   g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var pen=new Pen(app.mint,2)){pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
    for(int j=1;j<points.Count;j++)g.DrawLine(pen,PixelAt(points[j-1]),PixelAt(points[j]));
   }
   foreach(int j in Enumerable.Range(0,points.Count).OrderBy(n=>n==index?1:0)){
    var p=PixelAt(points[j]);var r=new Rectangle(p.X-16,p.Y-16,32,32);
    using(var brush=new SolidBrush(j==index?app.mint:app.bg))g.FillEllipse(brush,r);
    g.DrawEllipse(Pens.White,r);
    if(points[j].Hold)g.DrawEllipse(Pens.Gold,Rectangle.Inflate(r,3,3));
    TextRenderer.DrawText(g,(j+1).ToString(),Font,r,j==index?app.bg:Color.White,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
   }
  }
  void Apply(){
   if(key==0){Warn("Сначала назначьте клавишу.");return;}
   if(points.Count<2){Warn("Выберите хотя бы две точки на экране.");return;}
   int t=0;var ends=new List<int>();
   foreach(var p in points){
    t+=p.Wait;ends.RemoveAll(end=>end<=t);ends.Add(p.Hold?int.MaxValue:t+p.Duration);
    if(ends.Count>10){Warn("Допускается до 10 касаний одновременно. Увеличьте паузу.");return;}
   }
   result=new Bind(key,points[0].X,points[0].Y){Steps=points,W=source==null?0:source.W,H=source==null?0:source.H};
   result.Caption=comboName.Text.Trim();
   app.FinishCombo(source,result);
  }
 }
}
