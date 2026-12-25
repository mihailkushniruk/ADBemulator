using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading.Tasks;

partial class ADBPlay {
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int id,ref int value,int len);
 void DarkTitle(){int dark=1;try{DwmSetWindowAttribute(Handle,20,ref dark,4);}catch(DllNotFoundException){}}
 const int Rail=292;
 internal static GraphicsPath Round(Rectangle r,int radius){
  int d=Math.Max(1,Math.Min(2*radius,Math.Min(r.Width,r.Height)));
  var path=new GraphicsPath();
  path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
  path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
  path.CloseFigure();return path;
 }
 protected override void OnPaintBackground(PaintEventArgs e){
  if(fullscreen||ClientSize.Width<=Rail||ClientSize.Height<=0){e.Graphics.Clear(Color.Black);return;}
  Rectangle area=new Rectangle(Rail,0,ClientSize.Width-Rail,ClientSize.Height);
  using(var brush=new LinearGradientBrush(area,Color.FromArgb(22,34,48),Color.FromArgb(8,11,19),55f))e.Graphics.FillRectangle(brush,area);
  using(var dot=new SolidBrush(Color.FromArgb(38,120,165,191)))
   for(int y=10;y<area.Bottom;y+=22)for(int x=Rail+10;x<area.Right;x+=22)
    if(!box.Bounds.Contains(x,y))e.Graphics.FillRectangle(dot,x,y,2,2);
  if(!box.Visible)return;
  e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
  using(var frame=Round(Rectangle.Inflate(box.Bounds,5,5),7))
  using(var pen=new Pen(Color.FromArgb(54,75,91),1))e.Graphics.DrawPath(pen,frame);
 }
 void FitWindow(){
  if(!ready||editing||fullscreen||sz.Width<=0||WindowState==FormWindowState.Minimized)return;
  var area=Screen.FromControl(this).WorkingArea;
  if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;
  int chromeW=Width-ClientSize.Width,chromeH=Height-ClientSize.Height;
  double sc=Math.Min((area.Width*.95-Rail-32-chromeW)/sz.Width,(area.Height*.95-74-chromeH)/sz.Height);
  int w=Clamp((int)(sz.Width*sc)+Rail+32+chromeW,MinimumSize.Width,area.Width);
  int h=Clamp((int)(sz.Height*sc)+74+chromeH,Math.Min(746,area.Height),area.Height);
  Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);Arrange();
 }
 void ApplyDisplay(Size next){
  bool flip=(next.Width>next.Height)!=(sz.Width>sz.Height);
  ResetInput();sz=next;LoadMap();
  if(flip&&!fullscreen&&WindowState==FormWindowState.Normal)FitWindow();
  Arrange();
 }
 void RotatePhone(){
  if(!ready||editing||busy||smoke)return;
  ResetInput();
  try{
   tcp.GetStream().WriteByte(11);
   status.Text="Запрошен поворот Android. Некоторые игры фиксируют ориентацию.";
   lastSize=-15000;
  }catch{lost=true;}
 }
 static Size FitVideo(Size display,int width,int height){
  double factor=Math.Min((double)width/display.Width,(double)height/display.Height);
  return new Size(Math.Max(1,(int)Math.Round(display.Width*factor)),Math.Max(1,(int)Math.Round(display.Height*factor)));
 }
 static Point ToDevice(Point p,Size display,Size frame){
  return new Point(p.X*display.Width/Math.Max(1,frame.Width),p.Y*display.Height/Math.Max(1,frame.Height));
 }
 void TestEditor(){
  var original=Copy(data);var key=selected.Key;
  ResizeSelected(300,true,false);
  if(selected.W!=1450||selected.H!=0)throw new Exception("width");
  History(false);if(Find(key).W!=0)throw new Exception("undo");
  History(true);if(Find(key).W!=1450)throw new Exception("redo");
  var pt=Pixel(selected);var x=selected.X;
  EditPress(new MouseEventArgs(MouseButtons.Left,1,pt.X,pt.Y,0));
  EditMove(null,new MouseEventArgs(MouseButtons.Left,1,pt.X-12,pt.Y,0));FinishDrag(false);
  if(selected.X==x)throw new Exception("drag");
  History(false);if(selected.X!=x)throw new Exception("undo drag");
  var edge=Area(selected);int oldW=selected.W;
  EditPress(new MouseEventArgs(MouseButtons.Left,1,edge.Right,Pixel(selected).Y,0));
  EditMove(null,new MouseEventArgs(MouseButtons.Left,1,edge.Right+11,Pixel(selected).Y,0));FinishDrag(false);
  if(selected.W<=oldW||selected.X!=x)throw new Exception("edge resize");
  History(false);if(selected.W!=oldW)throw new Exception("undo resize");
  DeleteSelected();History(false);if(Find(key)==null)throw new Exception("restore");
  data=original;BeginEditor();
  // Geometry remains testable even if the desktop has minimized the test window.
  foreach(Size size in new[]{new Size(2640,1216),new Size(1216,2640),new Size(1920,1080),new Size(1600,2560)}){
   foreach(Size area in new[]{new Size(1476,680),new Size(1920,1080),new Size(800,600)}){
    var frame=FitVideo(size,area.Width,area.Height);
    var pt2=ToDevice(new Point(frame.Width/2,frame.Height/2),size,frame);
    if(frame.Width>area.Width||frame.Height>area.Height||Math.Abs(pt2.X-size.Width/2)>5||Math.Abs(pt2.Y-size.Height/2)>5||Math.Abs(frame.Width-size.Width*(double)frame.Height/size.Height)>2.0)throw new Exception("aspect ratio "+size+" "+frame);
   }
  }
  Console.WriteLine("OK resize, drag, undo/redo, delete, both orientations");
 }
}