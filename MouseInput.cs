using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class ADBPlay {
 [StructLayout(LayoutKind.Sequential)]
 struct RawDevice {public ushort Page,Usage; public uint Flags; public IntPtr Target;}
 [DllImport("user32.dll")]static extern bool RegisterRawInputDevices(RawDevice[] devices,uint count,uint size);
 [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr h,uint command,IntPtr buffer,ref uint bytes,uint header);
 bool relative;
 int mouseX,mouseY;
 bool hasMotion;
 IntPtr rawBuffer;
 Point returnCursor;
 Label sensitivityLabel;
 TrackBar sensitivity;
 CheckBox invert;
 void MouseControls(){
  sensitivityLabel=LabelAt(play,19,44,246,24,"Чувствительность",muted,9.5f,true);
  sensitivity=new TrackBar{Minimum=10,Maximum=500,TickStyle=TickStyle.None,AutoSize=false,SmallChange=5,LargeChange=25,TabStop=false,BackColor=bg};
  sensitivity.SetBounds(12,69,263,28);play.Controls.Add(sensitivity);
  invert=new CheckBox{Text="Инвертировать ось Y",ForeColor=muted,TabStop=false,AutoSize=true};
  invert.Location=new Point(20,101);play.Controls.Add(invert);
  sensitivity.Scroll+=(s,e)=>{data.Speed=sensitivity.Value;SyncMouse();};
  sensitivity.MouseUp+=(s,e)=>{ActiveControl=null;SaveMap();};
  invert.CheckedChanged+=(s,e)=>{if(data.InvertY!=invert.Checked){data.InvertY=invert.Checked;SaveMap();ActiveControl=null;}};
 }
 void SyncMouse(){
  sensitivity.Value=Clamp(data.Speed,10,500);invert.Checked=data.InvertY;
  sensitivityLabel.Text="Чувствительность     "+sensitivity.Value+" %";
  aim.Text=locked?"F1     Мышь  ·  ВКЛ":"F1     Мышь  ·  ВЫКЛ";
  aim.BackColor=locked?Color.Teal:tile;
 }
 void ToggleMouse(){
  if(!ready||editing||busy)return;
  if(locked){ResetInput();return;}
  if(menu)ToggleMenu();
  GrabMouse();
 }
 void GrabMouse(){
  Up(Drag);mouseX=mouseY=0;hasMotion=false;returnCursor=Cursor.Position;
  rawBuffer=Marshal.AllocHGlobal(64);
  relative=RegisterRawInputDevices(new[]{new RawDevice{Page=1,Usage=2,Target=Handle}},1,(uint)Marshal.SizeOf(typeof(RawDevice)));
  locked=true;Cursor.Clip=box.RectangleToScreen(box.ClientRectangle);Cursor.Position=Center();Cursor.Hide();Hint();
 }
 void FreeMouse(){
  locked=false;
  if(relative)RegisterRawInputDevices(new[]{new RawDevice{Page=1,Usage=2,Flags=1}},1,(uint)Marshal.SizeOf(typeof(RawDevice)));
  relative=false;Marshal.FreeHGlobal(rawBuffer);rawBuffer=IntPtr.Zero;
  Cursor.Clip=Rectangle.Empty;Cursor.Position=returnCursor;Cursor.Show();
 }
 protected override void WndProc(ref Message msg){
  if(msg.Msg==0xFF&&locked&&relative&&msg.WParam==IntPtr.Zero){
   uint n=64;
   // The return value is the number of bytes copied. n may remain the buffer capacity.
   uint copied=GetRawInputData(msg.LParam,0x10000003,rawBuffer,ref n,24);
   if(copied>=48&&copied<=64&&Marshal.ReadInt32(rawBuffer)==0){
    // RAWINPUTHEADER is 24 bytes on x64. Ignore absolute moves from remote devices.
    if((Marshal.ReadInt16(rawBuffer,24)&1)==0){
     int dx=Marshal.ReadInt32(rawBuffer,36),dy=Marshal.ReadInt32(rawBuffer,40);
     if(dx!=0||dy!=0){mouseX+=dx;mouseY+=dy;hasMotion=true;}
    }
   }
  }
  base.WndProc(ref msg);
 }
 void MouseTurn(){
  Point c=Center(),m=Cursor.Position;
  bool useRaw=relative&&hasMotion;
  int dx=useRaw?mouseX:m.X-c.X,dy=useRaw?mouseY:m.Y-c.Y;
  hasMotion=false;
  mouseX=mouseY=0;if(m!=c)Cursor.Position=c;
  if(dragKey!=0){DragBy(dx,dy);return;}
  if(dx==0&&dy==0){if(watch.ElapsedMilliseconds-lastMouse>110)Up(Look);return;}
  lastMouse=watch.ElapsedMilliseconds;
  TurnBy(dx,dy);
 }
 int dragKey;
 bool temporaryCapture;
 void BeginMouseDrag(int key,Point origin){
  if(dragKey!=0){status.Text="Сначала отпустите текущую кнопку перетаскивания.";return;}
  Up(Look);Up(Drag);carryX=carryY=0;mouseX=mouseY=0;hasMotion=false;
  Send(key,0,origin);if(!touches.ContainsKey(key))return;
  temporaryCapture=!locked;
  if(temporaryCapture&&!smoke)GrabMouse();
  dragKey=key;
  status.Text=Title(key)+"   ·   Ведите мышь. Отпустите кнопку, чтобы отпустить точку.";
 }
 void DragBy(int x,int y){
  Point p;if(dragKey==0||!touches.TryGetValue(dragKey,out p))return;
  double gain=data.Speed/100.0;
  carryX+=x*gain;carryY+=y*gain;
  int dx=(int)Math.Round(carryX),dy=(int)Math.Round(carryY);carryX-=dx;carryY-=dy;
  Point next=ShiftPoint(p,dx,dy);
  if(next!=p)Send(dragKey,2,next);
 }
 void FinishMouseDrag(){
  if(!smoke&&locked)MouseTurn();
  Up(dragKey);dragKey=0;carryX=carryY=0;
  if(temporaryCapture&&locked)FreeMouse();
  temporaryCapture=false;Hint();
 }
 void TestDrag(){
  int n=simulated.Count;int old=data.Speed;data.Speed=100;
  var binding=new Bind(69,5000,5000){Mode=3};
  held.Add(69);Schedule(binding,10);
  var origin=Target(binding);DragBy(14,-21);DragBy(0,0);
  if(touches[69]!=new Point(origin.X+14,origin.Y-21))throw new Exception("drag motion");
  DragBy(10000,10000);DragBy(-11,-15);
  if(touches[69]!=new Point(sz.Width-12,sz.Height-16))throw new Exception("drag boundary");
  Release(69);
  var path=string.Join(",",simulated.GetRange(n,simulated.Count-n));
  if(path!="69-0,69-2,69-2,69-2,69-1"||touches.Count!=0||dragKey!=0)throw new Exception(path);
  binding.Delay=100;held.Add(69);Schedule(binding,20);Release(69);Advance(69,120);
  if(dragKey!=0||jobs.Count!=0)throw new Exception("cancel drag");
  data.Speed=old;Console.WriteLine("OK continuous drag: "+path);
 }
 void TurnBy(int x,int y){
  int axis=Math.Min(sz.Width,sz.Height);
  double gain=data.Speed/100.0;
  carryX+=x*gain;carryY+=y*gain*(data.InvertY?-1:1);
  int dx=(int)Math.Round(carryX),dy=(int)Math.Round(carryY);carryX-=dx;carryY-=dy;
  if(dx==0&&dy==0)return;
  var center=new Point(sz.Width*62/100,sz.Height/2);
  int r=Math.Max(1,axis*30/100);
  // Split large movements into consecutive swipes instead of stopping at a screen edge.
  int limit=Math.Max(Math.Abs(dx),Math.Abs(dy));
  if(limit>8*r){double scale=8.0*r/limit;dx=(int)Math.Round(dx*scale);dy=(int)Math.Round(dy*scale);}
  for(int n=0;n<10&&(dx!=0||dy!=0);n++){
   if(!touches.ContainsKey(Look))Send(Look,0,center);
   if(!touches.ContainsKey(Look))return;
   var p=touches[Look];
   double f=1;
   if(dx!=0)f=Math.Min(f,((double)center.X+Math.Sign(dx)*r-p.X)/dx);
   if(dy!=0)f=Math.Min(f,((double)center.Y+Math.Sign(dy)*r-p.Y)/dy);
   int sx=(int)Math.Round(dx*f),sy=(int)Math.Round(dy*f);
   if(sx!=0||sy!=0){p.Offset(sx,sy);Send(Look,2,p);dx-=sx;dy-=sy;}
   if(f<1||Math.Abs(p.X-center.X)>=r||Math.Abs(p.Y-center.Y)>=r)Up(Look);
  }
 }
}
