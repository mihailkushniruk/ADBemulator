using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Linq;

class SoftButton:Button {
 bool hover;
 public SoftButton(){
  FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;TabStop=false;Cursor=Cursors.Hand;
  MouseEnter+=(s,e)=>{hover=true;Invalidate();};MouseLeave+=(s,e)=>{hover=false;Invalidate();};
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent.BackColor);
  using(var path=new GraphicsPath()){
   int d=16;path.AddArc(0,0,d,d,180,90);path.AddArc(Width-d-1,0,d,d,270,90);
   path.AddArc(Width-d-1,Height-d-1,d,d,0,90);path.AddArc(0,Height-d-1,d,d,90,90);path.CloseFigure();
   using(var fill=new SolidBrush(hover?ControlPaint.Light(BackColor,.18f):BackColor))g.FillPath(fill,path);
  }
  var parts=Text.Split(new[]{"   "},2,StringSplitOptions.RemoveEmptyEntries);
  var fg=Enabled?ForeColor:Color.FromArgb(110,123,147);
  if(parts.Length==2){
   using(var fill=new SolidBrush(Color.FromArgb(42,fg)))using(var shape=ADBPlay.Round(new Rectangle(9,7,43,Height-15),7))g.FillPath(fill,shape);
   TextRenderer.DrawText(g,parts[0],Font,new Rectangle(8,0,45,Height),fg,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
  }
  int x=parts.Length==2?62:12;
  TextRenderer.DrawText(g,parts.Length==2?parts[1].Trim():Text,Font,new Rectangle(x,0,Width-x-3,Height),fg,TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.EndEllipsis);
 }
}
partial class ADBPlay {
 Panel play=new Panel();
 Label feedback,device,mapped;
 Button controls,stickTool,removeTool;
 Color tile=Color.FromArgb(34,44,63), muted=Color.FromArgb(159,175,201);
 Label LabelAt(Control host,int x,int y,int w,int h,string t,Color c,float size,bool bold=false){
  var l=new Label{Text=t,ForeColor=c,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",size*1.52f,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)};
  l.SetBounds(x,y,w,h);host.Controls.Add(l);return l;
 }
 Button ActionAt(Control host,int y,string text,Action act){
  var b=new SoftButton{Text=text,BackColor=tile,ForeColor=Color.White,Font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel)};
  b.SetBounds(18,y,251,41);host.Controls.Add(b);b.Click+=(s,e)=>{ActiveControl=null;act();};return b;
 }
 void Number(NumericUpDown n,int y,int lo,int hi,string name){
  radiusLabel=LabelAt(tools,20,y,160,28,name,muted,9.5f);
  n.Minimum=lo;n.Maximum=hi;n.BackColor=tile;n.ForeColor=Color.White;n.BorderStyle=BorderStyle.FixedSingle;
  n.SetBounds(182,y,86,28);tools.Controls.Add(n);
 }
 void BuildUI(){
  Text="ADB Play   •   Android";BackColor=Color.FromArgb(11,15,25);ForeColor=Color.White;
  Font=new Font("Segoe UI",16,GraphicsUnit.Pixel);DoubleBuffered=true;StartPosition=FormStartPosition.CenterScreen;
  ClientSize=new Size(Math.Min(1270,Screen.PrimaryScreen.WorkingArea.Width-40),Math.Min(800,Screen.PrimaryScreen.WorkingArea.Height-70));
  MinimumSize=new Size(590,480);
  bar.BackColor=bg;bar.AutoScroll=true;Controls.Add(bar);
  var logo=new PictureBox();logo.SetBounds(19,20,36,36);bar.Controls.Add(logo);
  logo.Paint+=(s,e)=>{
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var b=new LinearGradientBrush(new Rectangle(0,0,36,36),mint,Color.FromArgb(74,161,255),50f))using(var shape=Round(new Rectangle(0,0,35,35),11))g.FillPath(b,shape);
   using(var pen=new Pen(bg,4)){pen.LineJoin=LineJoin.Round;g.DrawLines(pen,new[]{new Point(8,11),new Point(16,25),new Point(27,9)});}
  };
  LabelAt(bar,64,13,193,44,"ADB Play",Color.White,18,true);
  device=LabelAt(bar,20,63,254,22,"Подключение…",mint,9,true);
  edit=ActionAt(bar,96,"F2     Настроить клавиши",ToggleEdit);edit.BackColor=mint;edit.ForeColor=bg;
  foreach(Panel p in new[]{play,tools}){p.BackColor=bg;p.SetBounds(0,146,270,586);bar.Controls.Add(p);}
  aim=ActionAt(play,0,"F1     Мышь  ·  ВЫКЛ",ToggleMouse);MouseControls();
  free=ActionAt(play,137,"F3     Свободная мышь",ToggleMenu);
  ActionAt(play,182,"F11   На весь экран",Full);
  ActionAt(play,317,"←      Назад в Android",()=>{if(ready&&!editing)Task.Run(()=>{try{A("shell input keyevent 4");}catch{}});});
  ActionAt(play,227,"F8     Поворот экрана",RotatePhone);
  ActionAt(play,272,"F9     Подогнать окно",FitWindow);
  ActionAt(play,362,"Графика и пресеты",()=>ShowGraphics(true)).ForeColor=mint;BuildGraphics();
  controls=ActionAt(play,407,"",()=>{ResetInput();data.TapMode=!data.TapMode;SaveMap();Hint();});
  feedback=LabelAt(play,19,451,247,28,"Ожидание ввода",muted,10,true);
  LabelAt(play,19,485,247,20,"НАЗНАЧЕННЫЕ КЛАВИШИ",muted,8,true);
  mapped=LabelAt(play,19,512,248,59,"",Color.White,10);mapped.AutoEllipsis=true;mapped.TextAlign=ContentAlignment.TopLeft;
  mode=ActionAt(tools,0,"＋    Назначить клавишу",()=>Place(0));
  stickTool=ActionAt(tools,45,"✥    Джойстик WASD",()=>Place(Stick));
  ActionAt(tools,90,"＋    Создать комбо",()=>EditCombo(null)).ForeColor=mint;
  removeTool=ActionAt(tools,135,"Del    Удалить метку",()=>{if(selected!=null&&!pending)DeleteSelected();else Place(-1);});removeTool.ForeColor=Color.LightSalmon;
  selection=LabelAt(tools,20,183,246,24,"",mint,9.3f,true);
  quickMode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=tile,ForeColor=Color.White,TabStop=false};
  quickMode.Items.AddRange(names);quickMode.SetBounds(18,213,251,31);tools.Controls.Add(quickMode);
  quickMode.SelectionChangeCommitted+=(s,e)=>{
   var bnd=selected;if(bnd==null||!quickMode.Enabled||quickMode.SelectedIndex==bnd.Mode)return;
   Snapshot();bnd.Mode=quickMode.SelectedIndex;ActiveControl=null;
   if(bnd.Mode==2&&bnd.SwipeX==0&&bnd.SwipeY==0)bnd.SwipeY=(bnd.Y<5000?1:-1)*Math.Min(250,sz.Height/3);
   RefreshEditor();
   status.Text=bnd.Mode==3?"Удерживайте "+Title(bnd.Key)+" и ведите мышь. F2 — сохранить.":bnd.Mode==2?"Потяните жёлтый конец стрелки. ПКМ — длительность и задержка.":"F2 — сохранить и вернуться к игре.";
  };
  actionSettings=ActionAt(tools,251,"Настроить действие",Configure);
  actionSettings.BackColor=Color.FromArgb(36,85,91);
  smaller=ActionAt(tools,299,"− Меньше",()=>ResizeSelected(-160,false,false));smaller.Width=121;
  larger=ActionAt(tools,299,"+ Больше",()=>ResizeSelected(160,false,false));larger.SetBounds(147,299,122,41);
  Number(radius,216,2,45,"Радиус WASD, %");speed.Minimum=10;speed.Maximum=500;
  changeKey=ActionAt(tools,346,"Сменить клавишу",()=>{
   if(selected==null||pending)return;
   pendingX=selected.X;pendingY=selected.Y;pending=rebind=true;RefreshEditor();
   status.Text="Нажмите новую клавишу или кнопку мыши на изображении. Esc — отменить.";
  });
  undoBtn=ActionAt(tools,392,"↶ Отменить",()=>History(false));undoBtn.Width=121;
  redoBtn=ActionAt(tools,392,"↷ Вернуть",()=>History(true));redoBtn.SetBounds(147,392,122,41);
  ActionAt(tools,484,"Esc    Без сохранения",CancelEdit);var caption=LabelAt(tools,20,535,50,24,"Имя",muted,9.5f);bindingName.VisibleChanged+=(s,e)=>caption.Visible=bindingName.Visible;convert=ActionAt(tools,438,"Сделать комбо из кнопки",()=>EditCombo(selected));tools.Visible=false;
  bindingName.SetBounds(70,536,197,28);bindingName.BackColor=tile;bindingName.ForeColor=Color.White;bindingName.MaxLength=32;
  tools.Controls.Add(bindingName);
  bindingName.Enter+=(s,e)=>naming=true;
  bindingName.Leave+=(s,e)=>SaveCaption();
  bindingName.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Escape){if(e.KeyCode==Keys.Escape&&selected!=null)bindingName.Text=selected.Caption;ActiveControl=null;e.SuppressKeyPress=true;}};
  status.BackColor=Color.Transparent;status.TextAlign=ContentAlignment.MiddleCenter;status.ForeColor=muted;status.Font=new Font("Segoe UI",14,GraphicsUnit.Pixel);
  Controls.Add(status);Controls.Add(box);box.BackColor=BackColor;
 }
 void SyncUI(){
  device.Text="●  USB   ·   "+sz.Width+" × "+sz.Height+(sz.Width>sz.Height?"   ↔":"   ↕");
  mapped.Text=data.Points.Count==0?"Пока нет. Нажмите F2":string.Join("    ",data.Points.Select(b=>Named(b)+(b.Steps.Count>0?" ×"+b.Steps.Count:b.Mode==3?" ↔":b.Mode==2?" ↗":b.Mode==1?" ●":"")+(b.Delay>0?" +"+b.Delay+" мс":"")));
  controls.Text=data.TapMode?"⇄    ADB tap":"⇄    Мультитач";
  SyncMouse();
 }
 void SetTool(int k){
  foreach(var b in new[]{mode,stickTool,removeTool})b.BackColor=tile;
  (k==0?mode:k==Stick?stickTool:removeTool).BackColor=Color.Teal;
 }
 void SaveMap(){
  System.IO.Directory.CreateDirectory(dir);using(var f=System.IO.File.Create(MapFile()+".tmp"))xml.Serialize(f,data);
  if(System.IO.File.Exists(MapFile()))System.IO.File.Replace(MapFile()+".tmp",MapFile(),null);else System.IO.File.Move(MapFile()+".tmp",MapFile());
 }
}
