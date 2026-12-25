using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.Globalization;
using System.Xml.Serialization;

public class LayoutData {
 public List<Bind> Points=new List<Bind>();
 public bool TapMode,InvertY;
 public int Radius=13, Speed=100;
}
public class Bind {
 public string Caption="";
 public int Key,X,Y,W,H;
 public int Mode,Delay,Duration=120,OffsetX,OffsetY,SwipeX,SwipeY,EndHold;
 public List<ComboStep> Steps=new List<ComboStep>();
 public Bind Clone(){var b=(Bind)MemberwiseClone();b.Steps=Steps.Select(s=>s.Clone()).ToList();return b;}
 public Bind(){}
 public Bind(int k,int x,int y){Key=k;X=x;Y=y;}
}
class ScreenBox:Panel {
 public ScreenBox(){DoubleBuffered=true; TabStop=false;}
}
partial class ADBPlay:Form, IMessageFilter {
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 static bool smoke;
 static List<string> simulated=new List<string>();
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
 [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
 [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
 static string root=AppDomain.CurrentDomain.BaseDirectory, bin=Path.Combine(root,"runtime"), dir=Path.Combine(root,"profiles");
 static string adb=Path.Combine(bin,"adb.exe");
 static Process Start(string file,string args){
  var p=new Process(); p.StartInfo=new ProcessStartInfo(file,args){WorkingDirectory=bin,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  p.Start();return p;
 }
 static string Run(string args){
  using(var p=Start(adb,args)){
   var a=p.StandardOutput.ReadToEndAsync();var b=p.StandardError.ReadToEndAsync();
   if(!p.WaitForExit(6000)){p.Kill();throw new Exception("Нет ответа ADB");}
   if(p.ExitCode!=0)throw new Exception(b.Result+" "+a.Result);
   return a.Result.Trim();
  }
 }
 static string serial,remote,port;
 static Process server;
 static TcpClient tcp;
 static string A(string args){return Run("-s "+serial+" "+args);}
 static Size SizeNow(){
  // scrcpy creates a scaled virtual display which may be listed before display 0.
  string displays;try{displays=A("shell \"dumpsys window displays | grep -E 'Display: mDisplayId=|init=.*cur='\"");}catch{return AndroidDisplayFallback();}
  var m=Regex.Match(displays,@"Display:\s+mDisplayId=0\b[^\r\n]*[\r\n]+[^\r\n]*?\bcur=(\d+)x(\d+)");
  if(!m.Success)return AndroidDisplayFallback();
  return new Size(int.Parse(m.Groups[1].Value),int.Parse(m.Groups[2].Value));
 }
 static string errors="";
 static void Drain(Process p){
  p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)errors=(errors.Length>1600?"":errors)+e.Data+"\n";};
  p.BeginErrorReadLine();p.BeginOutputReadLine();
 }
 static Size Connect(){
  Size size=SizeNow();
  string id=new Random().Next(1,int.MaxValue).ToString("x8");
  remote="/data/local/tmp/adbplay-"+id+".jar";
  A("push scrcpy-server "+remote);
  port=A("forward tcp:0 localabstract:scrcpy_"+id);
  server=Start(adb,"-s "+serial+" shell CLASSPATH="+remote+" app_process / com.genymobile.scrcpy.Server 3.3.4 scid="+id+" video=true " +current.Options()+" audio=false control=true tunnel_forward=true clipboard_autosync=false cleanup=false power_on=false send_device_meta=false");
  Drain(server);
  for(int i=0;i<80 && !server.HasExited;i++){
   System.Threading.Thread.Sleep(80);
   var c=new TcpClient(){NoDelay=true,ReceiveTimeout=1200,SendTimeout=250};
   try{c.Connect("127.0.0.1",int.Parse(port));if(c.GetStream().ReadByte()==0){stream=c;stream.ReceiveTimeout=0;tcp=new TcpClient(){NoDelay=true,SendTimeout=250};tcp.Connect("127.0.0.1",int.Parse(port));SetDllDirectory(bin);reader=Task.Run((Action)Decode);return size;}}catch(IOException){}catch(SocketException){}
   c.Close();
  }
  throw new Exception("Канал управления не открылся. "+errors);
 }
 static void Stop(Process p){try{if(p!=null&&!p.HasExited&&!p.WaitForExit(400))p.Kill();}catch{}}
 static void Cleanup(){
  if(tcp!=null)tcp.Close();EndStream();Stop(server);
  if(port!=null)try{A("forward --remove tcp:"+port);}catch{}
  if(remote!=null)try{A("shell rm -f "+remote);}catch{}
 }
 static byte[] Packet(int key,int action,Point pt,Size sz){
  var b=new byte[32];b[0]=2;b[1]=(byte)action;
  Action<int,int> put=(i,v)=>{b[i]=(byte)(v>>8);b[i+1]=(byte)v;};
  put(8,key);put(12,pt.X);put(16,pt.Y);put(18,sz.Width);put(20,sz.Height);put(22,action==1?0:65535);return b;
 }
 Dictionary<int,Point> touches=new Dictionary<int,Point>();
 void Send(int id,int act,Point pt){
  if(act==0&&touches.Count>=10){status.Text="Заняты все 10 касаний. Увеличьте интервал между шагами.";return;}
  if(act==0&&touches.ContainsKey(id))return;
  if(act!=0&&!touches.ContainsKey(id))return;
  pt.X=Math.Max(0,Math.Min(sz.Width-1,pt.X));pt.Y=Math.Max(0,Math.Min(sz.Height-1,pt.Y));
  if(act==1)touches.Remove(id);else touches[id]=pt;
  if(act==0&&id<ComboBase&&id!=Look)Flash(id);
  if(smoke){simulated.Add(id+"-"+act);return;}
  try{
   if(live==null)return;
   var pos=new Point(pt.X*live.Width/sz.Width,pt.Y*live.Height/sz.Height);
   var b=Packet(id,act,pos,live.Size);tcp.GetStream().Write(b,0,b.Length);}catch{lost=true;}
 }
 void Up(int k){if(touches.ContainsKey(k))Send(k,1,touches[k]);}
 const int Stick=300,Look=301,Drag=302;
 Size sz;
 ScreenBox box=new ScreenBox();
 Panel bar=new Panel(),tools=new Panel();
 Label status=new Label();

 NumericUpDown radius=new NumericUpDown(),speed=new NumericUpDown();
 Button edit,aim,mode,free;
 bool menu,checking,initializing=true;
 LayoutData data=new LayoutData();
 Bitmap shot;bool editing,locked,lost,ready,busy,fullscreen;
 int placing,pendingX,pendingY;bool pending,rebind;
  Rectangle oldBounds;FormWindowState oldState;
 Timer timer=new Timer(){Interval=8};
 Stopwatch watch=Stopwatch.StartNew();long lastSize,lastMouse;
 Color mint=Color.FromArgb(86,233,200),bg=Color.FromArgb(19,24,38);
 ADBPlay(){
  BuildUI();
  status.Text="Подключение к телефону…";bar.Enabled=false;
  box.Paint+=PaintLive;box.Paint+=PaintMap;box.MouseDown+=MousePress;box.MouseUp+=(s,e)=>{if(!editing)Release(MouseKey(e.Button));else FinishDrag(false);};
  box.MouseMove+=(s,e)=>{if(!editing&&!locked&&touches.ContainsKey(Drag))Send(Drag,2,Phone(e.Location));};
  Application.AddMessageFilter(this);FormClosed+=(s,e)=>{Application.RemoveMessageFilter(this);if(live!=null)live.Dispose();};
  Deactivate+=(s,e)=>{ResetInput();if(ready&&!editing){feedback.ForeColor=Color.LightSalmon;feedback.Text="Окно неактивно";flashUntil=0;status.Text="Для управления щёлкните по панели ADBPlay";}};
  Activated+=(s,e)=>{if(ready&&!editing){feedback.ForeColor=muted;feedback.Text="Ожидание ввода";Hint();}};Resize+=(s,e)=>{if(locked||WindowState==FormWindowState.Minimized)ResetInput();Arrange();};Move+=(s,e)=>{if(locked)ResetInput();};
  FormClosing+=(s,e)=>{if((initializing||busy)&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;status.Text="Дождитесь завершения подключения или снимка";return;}timer.Stop();ResetInput();StopDisplay();};
  ResizeEnd+=(s,e)=>RenderLive();
  Shown+=(s,e)=>DarkTitle();Shown+=Initialize;timer.Tick+=Tick;Arrange();
  radius.ValueChanged+=(s,e)=>ChangeNumber(true);speed.ValueChanged+=(s,e)=>ChangeNumber(false);
  box.MouseMove+=EditMove;box.MouseCaptureChanged+=(s,e)=>{if(!box.Capture&&dragging)FinishDrag(false);};
  MouseWheel+=(s,e)=>{if(comboPanel==null&&editing&&box.ClientRectangle.Contains(box.PointToClient(Cursor.Position)))ResizeSelected(Math.Sign(e.Delta)*120,(ModifierKeys&Keys.Control)!=0,(ModifierKeys&Keys.Shift)!=0);};
 }
 async void Initialize(object sender,EventArgs args){
  try{
   sz=await Task.Run(()=>Connect());LoadMap();Arrange();StartDisplay();
   for(int n=0;n<200&&fault==null&&!Present(true);n++)await Task.Delay(50);
   if(live==null&&!current.Same(prefs.Saved[0])){await OpenPreset(prefs.Saved[0].Copy());Present(true);prefs.Active=current.Copy();WritePreferences();}
   if(live==null)throw new Exception("Нет видео. "+fault+" "+errors);
   initializing=false;ready=true;bar.Enabled=true;FitWindow();Arrange();RenderLive();Activate();Hint();timer.Start();if(GetForegroundWindow()!=Handle)status.Text="Для управления щёлкните по панели ADBPlay";
   if(smoke){
    await Task.Delay(700);long startBench=watch.ElapsedMilliseconds;StartMeasure();await Task.Delay(5000);EndMeasure(watch.ElapsedMilliseconds-startBench);
    var screenSize=SizeNow();
    Console.WriteLine("Display 0 "+screenSize);
    if(Math.Abs(1.0-live.Width*(double)screenSize.Height/(live.Height*screenSize.Width))>.015)throw new Exception("frame size "+live.Size+" vs "+screenSize);
    if(Find(81)!=null)Console.WriteLine("Q target "+Target(Find(81)));
    Console.WriteLine("Native stream "+live.Size);
    if((live.Width>live.Height)!=(sz.Width>sz.Height))throw new Exception("orientation");
    CheckSurface();await TestSwitch();ToggleEdit();for(int i=0;i<100&&busy;i++)await Task.Delay(100);
    if(!editing||surface.Visible||shot==null||shot.Size!=live.Size)throw new Exception(status.Text);
    data=new LayoutData();pendingX=2000;pendingY=7000;Assign(Stick);pendingX=8000;Assign(1);pendingX=5500;Assign(32);
    TestNewControls();TestEditor();TestGestures();TestControlChanges();TestDrag();Down(87);Down(68);Down(1);Down(32);
    if(touches.Count!=3)throw new Exception("multi");
    ResetInput();if(touches.Count!=0)throw new Exception("reset");
    using(var ms=new MemoryStream()){xml.Serialize(ms,data);ms.Position=0;if(((LayoutData)xml.Deserialize(ms)).Points.Count!=3)throw new Exception("profile");}
    Console.WriteLine("editor OK "+string.Join(",",simulated));CancelEdit();ToggleMenu();ToggleMenu();await Task.Delay(250);CheckSurface();Full();await Task.Delay(350);CheckSurface();Full();await Task.Delay(300);CheckSurface();Close();
   }
  }catch(Exception e){initializing=false;if(smoke){Console.WriteLine(e);Environment.ExitCode=1;}else MessageBox.Show(e.Message,"ADBPlay");Close();}
 }
 void Arrange(){
  int w=ClientSize.Width,h=ClientSize.Height;if(WindowState==FormWindowState.Minimized||w<300||h<150)return;
  bar.SetBounds(0,0,Rail,h);status.SetBounds(Rail+14,h-54,Math.Max(1,w-Rail-28),48);
  if(comboPanel!=null)return;
  tools.Visible=editing;play.Visible=!editing&&!graphicsOpen;bar.Visible=status.Visible=!fullscreen;
  if(sz.Width<1||w<1||h<150)return;
  int y=fullscreen?0:16;int space=h-y-(fullscreen?0:58);int offset=fullscreen?0:Rail+16;w-=offset+(fullscreen?0:16);
  Size fit=FitVideo(sz,w,space);int a=fit.Width,b=fit.Height;
  box.SetBounds(offset+(w-a)/2,y+(space-b)/2,a,b);
  if(locked)Cursor.Clip=box.RectangleToScreen(box.ClientRectangle);box.Invalidate();Invalidate();
 }
 void Full(){
  if(editing||!ready)return;ResetInput();
  if(!fullscreen){oldState=WindowState;oldBounds=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;var bounds=Screen.FromControl(this).Bounds;WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;Bounds=bounds;}
  else{FormBorderStyle=FormBorderStyle.Sizable;Bounds=oldBounds;WindowState=oldState;}
  fullscreen=!fullscreen;bar.Visible=status.Visible=!fullscreen;Arrange();RenderLive();
 }
 string MapFile(){return Path.Combine(dir,"1"+(sz.Width>sz.Height?"-wide":"-tall")+".xml");}
 static XmlSerializer xml=new XmlSerializer(typeof(LayoutData));
 void LoadMap(){
  data=new LayoutData();if(File.Exists(MapFile()))using(var f=File.OpenRead(MapFile()))data=(LayoutData)xml.Deserialize(f);
  data.Points.RemoveAll(p=>p.Key==Look);radius.Value=data.Radius;speed.Value=data.Speed;SyncUI();Hint();
 }
 void Hint(){
  SyncUI();
  if(menu){status.Text="Меню игры    •    ЛКМ — обычное касание и перетаскивание    •    F3 — вернуть раскладку";return;}
  status.Text=locked?"Мышь включена. Двигайте мышью для поворота. F1 или Esc — освободить курсор.":"F2 — настроить клавиши   ·   F3 — свободная мышь";
 }
 void ToggleEdit(){
  if(!ready||busy)return;
  if(editing){
   SaveCaption();FinishDrag(false);if(pending){status.Text="Сначала назначьте клавишу или нажмите Esc";return;}
   data.Radius=(int)radius.Value;data.Speed=(int)speed.Value;
   try{SaveMap();}catch(Exception err){status.Text="Не удалось сохранить. "+err.Message;return;}
   CancelEdit();return;
  }
  if(fullscreen)Full();if(menu)ToggleMenu();ResetInput();busy=true;status.Text="Снимок игры для настройки…";bar.Enabled=false;
  try{
   shot=live.Snapshot();LoadMap();editing=true;surface.Visible=false;BeginEditor();
   tools.Visible=true;aim.Enabled=false;edit.Text="F2     Сохранить";Place(0);Arrange();
  }catch(Exception ex){status.Text=ex.Message;}
  finally{busy=false;bar.Enabled=true;}
 }
 void CancelEdit(){
  FinishDrag(true);box.Cursor=Cursors.Default;pending=editing=false;lastSize=-15000;tools.Visible=false;aim.Enabled=true;edit.Text="F2     Настроить клавиши";
  if(shot!=null){shot.Dispose();shot=null;}LoadMap();surface.Visible=renderer!=IntPtr.Zero;Arrange();if(!Present())RenderLive();ActiveControl=null;
 }
 void Place(int k){
  pending=rebind=false;placing=k;SetTool(k);RefreshEditor();
  status.Text=k==0?"Щёлкните по игре и нажмите клавишу. ПКМ по метке — настройки.":k==Stick?"Укажите центр джойстика. Радиус задаётся в % от короткой стороны.":"Щёлкните по метке для удаления.";
  box.Invalidate();
 }
 Point Phone(Point p){return ToDevice(p,sz,box.ClientSize);}
 Point Target(Bind b){return new Point(b.X*sz.Width/10000,b.Y*sz.Height/10000);}
 Point Pixel(Bind b){return new Point((b.X*box.Width+5000)/10000,(b.Y*box.Height+5000)/10000);}
 Bind Find(int k){return data.Points.Find(b=>b.Key==k);}
 static string Named(Bind b){return string.IsNullOrWhiteSpace(b.Caption)?Title(b.Key):Title(b.Key)+" · "+b.Caption;}
 static string Title(int k){
  switch(k){case Stick:return "WASD";case Look:return "Мышь";case 1:return "ЛКМ";case 2:return "ПКМ";case 4:return "СКМ";case 5:return "M4";case 6:return "M5";default:return ((Keys)k).ToString();}
 }
 void Assign(int k){
  if(Find(Stick)!=null&&IsDir(k)){status.Text="WASD заняты джойстиком. Выберите другую клавишу.";return;}
  if(rebind&&selected!=null){
   if(Find(k)!=null&&Find(k)!=selected){status.Text="Клавиша уже занята. Нажмите другую или Esc.";return;}
   Snapshot();selected.Key=k;Place(0);status.Text="Новая клавиша — "+Title(k)+". F2 — сохранить.";return;
  }
  Snapshot();var old=Find(k);
  data.Points.RemoveAll(b=>b.Key==k||(k==Stick&&IsDir(b.Key)));
  selected=old==null?new Bind(k,pendingX,pendingY):old.Clone();MoveBinding(selected,pendingX,pendingY);
  data.Points.Add(selected);Place(0);RefreshEditor();if(k<Stick)status.Text=Title(k)+" назначена. Выберите действие слева и нажмите F2.";
 }
 static int MouseKey(MouseButtons b){return b==MouseButtons.Left?1:b==MouseButtons.Right?2:b==MouseButtons.Middle?4:b==MouseButtons.XButton1?5:6;}
 void MousePress(object s,MouseEventArgs e){
  if(!ready||busy||graphicsOpen)return;ActiveControl=null;int k=MouseKey(e.Button);
  if(editing){EditPress(e);}else if(!menu&&Find(k)!=null)Down(k);else if(k==1&&!locked)Send(Drag,0,Phone(e.Location));
 }
 static double Distance(Point a,Point b){return Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2));}
 static bool IsDir(int k){return k==87||k==65||k==83||k==68;}
 HashSet<int> held=new HashSet<int>();
 void Press(object s,KeyEventArgs e){
  if(!ready||busy||(e.Alt&&e.KeyCode==Keys.F4))return;
  int k=(int)e.KeyCode;
  if(editing&&!pending&&k!=113&&k!=27)return;
  e.SuppressKeyPress=true;
  if(k==27){if(!editing&&jobs.Count>0){ResetInput();return;}if(editing){if(pending||placing!=0)Place(0);else CancelEdit();}else if(locked)ResetInput();else if(fullscreen)Full();return;}
  if(pending&&editing&&(k==112||k==113||k==114||k==119||k==120||k==122)){status.Text="Эта клавиша занята приложением. Выберите другую.";return;}
  if(k==113){ToggleEdit();return;}if(k==119){RotatePhone();return;}if(k==120){FitWindow();return;}if(k==112){ToggleMouse();return;}if(k==122){Full();return;}
  if(k==114){ToggleMenu();return;}
  if(editing){if(pending){blocked.Add(k);Assign(k);}return;}if(!menu&&!blocked.Contains(k))Down(k);
 }
 void Down(int k){
  if(!held.Add(k))return;
  if(IsDir(k)&&Find(Stick)!=null)MoveStick();
  else if(Find(k)!=null){
   Schedule(Find(k),watch.ElapsedMilliseconds);
  }
 }
 void Release(int k){
  if(held.Remove(k)){
   if(k==dragKey){FinishMouseDrag();return;}
   ReleaseComboHolds(k);
   Gesture job;if(jobs.TryGetValue(k,out job)){if(job.Binding.Mode==0||job.Binding.Mode==3)jobs.Remove(k);return;}
   long start;
   if(!smoke&&touches.ContainsKey(k)&&started.TryGetValue(k,out start)&&watch.ElapsedMilliseconds-start<65)deferred[k]=start+65;
   else Up(k);
  }
  if(k==1)Up(Drag);if(IsDir(k)&&Find(Stick)!=null&&!editing)MoveStick();
 }
 int Dir(int k){return held.Contains(k)?1:0;}
 void MoveStick(){
  int x=Dir(68)-Dir(65),y=Dir(83)-Dir(87);
  if(x==0&&y==0){Up(Stick);return;}
  Point p=Target(Find(Stick));if(!touches.ContainsKey(Stick))Send(Stick,0,p);
  double unit=Math.Min(sz.Width,sz.Height)/20000.0/Math.Sqrt(x*x+y*y);
  p.Offset((int)(unit*x*Dim(Find(Stick),true)),(int)(unit*y*Dim(Find(Stick),false)));Send(Stick,2,p);
 }
 Point Center(){return box.PointToScreen(new Point(box.Width/2,box.Height/2));}
 void ToggleMenu(){
  if(!ready||editing||busy)return;
  ResetInput();menu=!menu;free.Text=menu?"F3     Включить кнопки":"F3     Свободная мышь";free.BackColor=menu?Color.Teal:tile;Hint();
 }
 void ResetInput(){
  jobs.Clear();blocked.Clear();carryX=carryY=0;
  if(!smoke)foreach(int k in held)if(k>6&&(GetAsyncKeyState(k)&0x8000)!=0)blocked.Add(k);
  held.Clear();deferred.Clear();foreach(int k in touches.Keys.ToArray())Up(k);
  dragKey=0;if(locked)FreeMouse();if(ready&&!editing)Hint();
 }
 double carryX,carryY;
 async void Tick(object s,EventArgs e){
  // Pick up a final frame that arrived during a presentation, even on a static screen.
  Present();
  if(flashUntil>0&&watch.ElapsedMilliseconds>flashUntil){flashUntil=0;feedback.Text="Ожидание ввода";feedback.ForeColor=muted;}
  if(lost||fault!=null||server==null||server.HasExited){timer.Stop();ResetInput();if(smoke){Console.WriteLine("Connection lost "+fault);Environment.ExitCode=1;Close();return;}MessageBox.Show("Соединение прервано. Проверьте USB и запустите ADBPlay заново.\n"+fault+" "+errors);Close();return;}
  if(!editing&&!graphicsOpen&&!busy&&GetForegroundWindow()==Handle&&WindowState!=FormWindowState.Minimized){
   if(locked)MouseTurn();
   if(!menu&&!smoke){
    foreach(var b in data.Points)if(b.Key>6&&b.Key<256)Poll(b.Key);
    if(Find(Stick)!=null)foreach(int key in directions)Poll(key);
   }
   foreach(int k in held.ToArray())if((GetAsyncKeyState(k)&0x8000)==0)Release(k);
   if(jobs.Count>0){long now=watch.ElapsedMilliseconds;foreach(int key in jobs.OrderBy(p=>p.Value.Active?0:1).ThenBy(p=>p.Value.Due).Select(p=>p.Key).ToArray())Advance(key,now);}
   foreach(int key in deferred.Keys.ToArray())if(watch.ElapsedMilliseconds>=deferred[key]){Up(key);deferred.Remove(key);}
   if(touches.ContainsKey(Drag)&&(GetAsyncKeyState(1)&0x8000)==0)Up(Drag);
  }
  if(!graphicsOpen&&!editing&&!busy&&!checking&&watch.ElapsedMilliseconds-lastSize>10000){
   checking=true;
   lastSize=watch.ElapsedMilliseconds;
   try{var next=await Task.Run(()=>SizeNow());if(!editing&&!busy&&!IsDisposed){if(next!=sz&&live!=null&&(next.Width>next.Height)==(live.Width>live.Height))ApplyDisplay(next);}}catch(Exception ex){if(!IsDisposed)status.Text="Не удалось обновить экран. "+ex.Message;}finally{checking=false;}
  }
 }
 [STAThread] static void Main(string[] args){
  SetProcessDPIAware();Application.EnableVisualStyles();
  bool first;
  using(var once=new System.Threading.Mutex(true,@"Local\ADBPlay_ADB_Window",out first)){
  if(!first){if(args.Length==0)MessageBox.Show("Окно ADBPlay уже открыто. Переключитесь на него через Alt+Tab.");Environment.ExitCode=1;return;}
  timeBeginPeriod(1);
  try{
   ReadPreferences();ChooseDevice(args.Length==0);
   if(args.Length>0&&args[0]=="test"){
    var size=Connect();var bytes=Packet(301,2,new Point(100,300),size);
    if(bytes.Length!=32||bytes[8]!=1||bytes[9]!=45||bytes[17]!=44||bytes[22]!=255)throw new Exception("packet");
    System.Threading.Thread.Sleep(700);
    if(fault!=null||server.HasExited||tcp.Client.Poll(0,SelectMode.SelectRead))throw new Exception("socket "+errors);
    Console.WriteLine("OK "+size);return;
   }
   smoke=args.Length>0&&args[0]=="smoke";
   Application.Run(new ADBPlay());
  }catch(OperationCanceledException){return;}catch(Exception ex){if(args.Length>0){Console.WriteLine(ex);Environment.ExitCode=1;}else MessageBox.Show(ex.Message);}
  finally{Cleanup();timeEndPeriod(1);}
  }
 }
}