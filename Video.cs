using System;
using System.IO;
using System.Windows.Forms;
using System.Net.Sockets;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

// Pinned to the x64 ABI shipped in scrcpy 3.3.4 (FFmpeg 7, SDL2).
partial class ADBPlay {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern bool SetDllDirectory(string path);
 [DllImport(Util)]static extern int av_image_copy_to_buffer(IntPtr dst,int capacity,IntPtr planes,IntPtr strides,int pixelFormat,int width,int height,int align);
 const string Codec="avcodec-61.dll",Util="avutil-59.dll";
 [DllImport(Codec)]static extern IntPtr avcodec_find_decoder_by_name(string name);
 [DllImport(Codec)]static extern IntPtr avcodec_alloc_context3(IntPtr codec);
 [DllImport(Codec)]static extern int avcodec_open2(IntPtr context,IntPtr codec,IntPtr opts);
 [DllImport(Codec)]static extern void avcodec_free_context(ref IntPtr context);
 [DllImport(Codec)]static extern IntPtr av_packet_alloc();
 [DllImport(Codec)]static extern int av_new_packet(IntPtr packet,int size);
 [DllImport(Codec)]static extern void av_packet_unref(IntPtr packet);
 [DllImport(Codec)]static extern void av_packet_free(ref IntPtr packet);
 [DllImport(Codec)]static extern int avcodec_send_packet(IntPtr ctx,IntPtr packet);
 [DllImport(Codec)]static extern int avcodec_receive_frame(IntPtr ctx,IntPtr frame);
 [DllImport(Util)]static extern IntPtr av_frame_alloc();
 [DllImport(Util)]static extern void av_frame_free(ref IntPtr frame);
 [DllImport(Util)]static extern void av_frame_unref(IntPtr frame);
 [DllImport("SDL2.dll")]static extern int SDL_ConvertPixels(int w,int h,uint fmt,IntPtr source,int stride,uint to,IntPtr output,int pitch);
 static TcpClient stream;
 static volatile bool stopping;
 static Task reader;
 static readonly object frames=new object();
 [DllImport(Util)]static extern IntPtr av_frame_clone(IntPtr frame);
 [DllImport(Util)]static extern int av_opt_set(IntPtr context,string name,string value,int flags);
 static Picture latest;
 sealed class Picture:IDisposable {
  public IntPtr ptr;
  public Size Size;
  public int Width{get{return Size.Width;}}
  public int Height{get{return Size.Height;}}
  public long arrival;
  public Picture(IntPtr frame,int w,int h,long received){
   ptr=av_frame_clone(frame);if(ptr==IntPtr.Zero)throw new OutOfMemoryException();
   Size=new Size(w,h);arrival=received;
  }
  public void Dispose(){if(ptr!=IntPtr.Zero)av_frame_free(ref ptr);}
  public IntPtr Plane(int p){return Marshal.ReadIntPtr(ptr,p*8);}
  public int Stride(int p){return Marshal.ReadInt32(ptr,64+4*p);}
  public Bitmap Snapshot(){
   var bmp=new Bitmap(Width,Height,PixelFormat.Format32bppRgb);
   try{Convert(bmp);return bmp;}catch{bmp.Dispose();throw;}
  }
  public void Convert(Bitmap bmp){
   int bytes=Width*Height*3/2;
   if(capacity<bytes){var fresh=Marshal.AllocHGlobal(bytes);Marshal.FreeHGlobal(planes);planes=fresh;capacity=bytes;}
   if(av_image_copy_to_buffer(planes,capacity,ptr,IntPtr.Add(ptr,64),Marshal.ReadInt32(ptr,116),Width,Height,1)!=bytes)throw new Exception("Ошибка YUV");
   var bits=bmp.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
   try{if(SDL_ConvertPixels(Width,Height,0x56555949,planes,Width,0x16362004,bits.Scan0,bits.Stride)!=0)throw new Exception("Ошибка преобразования видео");}
   finally{bmp.UnlockBits(bits);}
  }
 }
 static int capacity;
 static IntPtr planes;
 static long Now(){return System.Diagnostics.Stopwatch.GetTimestamp();}
 static long receivedCount,shownCount,delayTicks,paintTicks,decodeTicks;
 static volatile bool measuring;
 static void StartMeasure(){receivedCount=shownCount=delayTicks=paintTicks=decodeTicks=0;measuring=true;}
 void EndMeasure(long elapsed){
  measuring=false;double unit=1000.0/System.Diagnostics.Stopwatch.Frequency;
  Console.WriteLine("size="+live.Size+" box="+box.Size+" GPU="+(renderer!=IntPtr.Zero)+" interval="+elapsed+"ms decoded="+receivedCount+" drawn="+shownCount+" decode="+(decodeTicks*unit/Math.Max(receivedCount,1)).ToString("F2")+"ms paint="+(paintTicks*unit/Math.Max(shownCount,1)).ToString("F2")+"ms arrival-to-paint="+(delayTicks*unit/Math.Max(shownCount,1)).ToString("F2")+"ms");
 }
 static string fault;
 Picture live;
 static void ReadAll(Stream s,byte[] buf,int count){
  int pos=0;while(pos<count){int n=s.Read(buf,pos,count-pos);if(n==0)throw new EndOfStreamException();pos+=n;}
 }
 static int Read32(byte[] b,int offset){return b[offset]<<24|b[offset+1]<<16|b[offset+2]<<8|b[offset+3];}
 static void Decode(){
  IntPtr ctx=IntPtr.Zero,frame=IntPtr.Zero,packet=IntPtr.Zero;
  try{
   var input=stream.GetStream();var hdr=new byte[12];ReadAll(input,hdr,12);
   if(Read32(hdr,0)!=0x68323634)throw new Exception("Ожидался H.264");
   var codec=avcodec_find_decoder_by_name("h264");if(codec==IntPtr.Zero)throw new Exception("Нет декодера H.264");
   ctx=avcodec_alloc_context3(codec);frame=av_frame_alloc();packet=av_packet_alloc();
   if(ctx==IntPtr.Zero||packet==IntPtr.Zero||frame==IntPtr.Zero)throw new OutOfMemoryException();
   av_opt_set(ctx,"thread_type","slice",0);av_opt_set(ctx,"threads","2",0);av_opt_set(ctx,"flags","+low_delay",0);
   if(avcodec_open2(ctx,codec,IntPtr.Zero)<0)throw new Exception("Ошибка FFmpeg");
   byte[] buffer=new byte[65536],empty=new byte[0],config=empty;
   while(!stopping){
    ReadAll(input,hdr,12);int len=Read32(hdr,8);
    if(len<=0||len>16777216)throw new Exception("Повреждён пакет видео");
    if((hdr[0]&128)!=0){config=new byte[len];ReadAll(input,config,len);continue;}
    if(buffer.Length<len)buffer=new byte[len];ReadAll(input,buffer,len);long received=Now();
    if(av_new_packet(packet,config.Length+len)<0)throw new OutOfMemoryException();
    IntPtr dest=Marshal.ReadIntPtr(packet,24);
    if(config.Length>0)Marshal.Copy(config,0,dest,config.Length);
    Marshal.Copy(buffer,0,IntPtr.Add(dest,config.Length),len);config=empty;
    int result=avcodec_send_packet(ctx,packet);av_packet_unref(packet);
    if(result<0)continue;
    while(avcodec_receive_frame(ctx,frame)==0){
     int w=Marshal.ReadInt32(frame,104),h=Marshal.ReadInt32(frame,108),fmt=Marshal.ReadInt32(frame,116);
     if(w<=0||h<=0||w>8192||h>8192||w*h>20000000||(w&1)!=0||(h&1)!=0||(fmt!=0&&fmt!=12))throw new Exception("Неверный формат кадра "+w+"x"+h+" / "+fmt);
     var picture=new Picture(frame,w,h,received);av_frame_unref(frame);
     if(measuring){receivedCount++;decodeTicks+=Now()-received;}
     Picture old;lock(frames){old=latest;latest=picture;}
     if(old!=null)old.Dispose();
     var receiver=frameSignal;if(receiver!=null)receiver.Notify();
    }
   }
  }catch(Exception ex){if(!stopping)fault=ex.Message;}
  finally{
   if(packet!=IntPtr.Zero)av_packet_free(ref packet);if(frame!=IntPtr.Zero)av_frame_free(ref frame);
   if(ctx!=IntPtr.Zero)avcodec_free_context(ref ctx);
  }
 }
 static void EndStream(){
  stopping=true;if(stream!=null)stream.Close();if(reader!=null)reader.Wait();
  lock(frames){if(latest!=null)latest.Dispose();latest=null;if(planes!=IntPtr.Zero)Marshal.FreeHGlobal(planes);planes=IntPtr.Zero;capacity=0;}
 }
 bool Present(bool force=false){
  if(editing||busy||(!force&&WindowState==System.Windows.Forms.FormWindowState.Minimized))return false;
  lock(frames){
   if(latest==null)return false;
   if(live!=null)live.Dispose();live=latest;latest=null;
  }
  bool landscape=live.Width>live.Height;
  if(landscape!=(sz.Width>sz.Height)){
   ApplyDisplay(new Size(sz.Height,sz.Width));lastSize=-15000;
  }
  RenderLive();return true;
 }
 // One queued notification at most. A slow renderer never accumulates a frame queue.
 static volatile FrameSignal frameSignal;
 sealed class FrameSignal:NativeWindow {
  readonly ADBPlay owner;int posted;
  [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,int message,IntPtr wp,IntPtr lp);
  public FrameSignal(ADBPlay app){owner=app;CreateHandle(new CreateParams{Parent=new IntPtr(-3)});}
  public void Notify(){
   if(System.Threading.Interlocked.Exchange(ref posted,1)==0)PostMessage(Handle,0x8061,IntPtr.Zero,IntPtr.Zero);
  }
  protected override void WndProc(ref Message m){
   if(m.Msg!=0x8061){base.WndProc(ref m);return;}
   try{if(owner.ready&&!owner.IsDisposed)owner.Present();}
   finally{System.Threading.Interlocked.Exchange(ref posted,0);}
  }
 }
 const string SDL="SDL2.dll";
 [DllImport(SDL)]static extern int SDL_InitSubSystem(uint f);
 [DllImport(SDL)]static extern int SDL_SetHint(string name,string value);
 [DllImport(SDL)]static extern IntPtr SDL_CreateWindowFrom(IntPtr hwnd);
 [DllImport(SDL)]static extern IntPtr SDL_CreateRenderer(IntPtr window,int index,uint flags);
 [DllImport(SDL)]static extern IntPtr SDL_CreateTexture(IntPtr renderer,uint format,int access,int width,int height);
 [DllImport(SDL)]static extern int SDL_UpdateYUVTexture(IntPtr texture,IntPtr rect,IntPtr y,int strideY,IntPtr u,int strideU,IntPtr v,int strideV);
 [DllImport(SDL)]static extern int SDL_RenderCopy(IntPtr renderer,IntPtr texture,IntPtr src,IntPtr dst);
 [DllImport(SDL)]static extern void SDL_RenderPresent(IntPtr renderer);
 [DllImport(SDL)]static extern void SDL_FlushEvents(uint first,uint last);
 [DllImport(SDL)]static extern void SDL_DestroyTexture(IntPtr texture);
 [DllImport(SDL)]static extern void SDL_DestroyRenderer(IntPtr renderer);
 [DllImport(SDL)]static extern void SDL_DestroyWindow(IntPtr window);
 [DllImport(SDL)]static extern void SDL_QuitSubSystem(uint flags);
 sealed class Surface:Control {
  public Surface(){SetStyle(ControlStyles.Opaque,true);Enabled=false;TabStop=false;Dock=DockStyle.Fill;}
  protected override void WndProc(ref Message m){
   if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
   base.WndProc(ref m);
  }
 }
 Surface surface;
 IntPtr window,renderer,texture;
 Size texSize;bool gpuStarted;
 Bitmap fallback;
 void StartDisplay(){
  surface=new Surface();box.Controls.Add(surface);
  SDL_SetHint("SDL_RENDER_DRIVER","direct3d11");
  SDL_SetHint("SDL_RENDER_SCALE_QUALITY","linear");
  SDL_SetHint("SDL_RENDER_VSYNC","0");
  if(SDL_InitSubSystem(32)==0){
   gpuStarted=true;window=SDL_CreateWindowFrom(surface.Handle);
   if(window!=IntPtr.Zero)renderer=SDL_CreateRenderer(window,-1,2);
  }
  if(renderer==IntPtr.Zero)DisableGpu();
  frameSignal=new FrameSignal(this);
 }
 void DisableGpu(){
  if(texture!=IntPtr.Zero)SDL_DestroyTexture(texture);
  if(renderer!=IntPtr.Zero)SDL_DestroyRenderer(renderer);
  if(window!=IntPtr.Zero)SDL_DestroyWindow(window);
  texture=renderer=window=IntPtr.Zero;
  if(surface!=null)surface.Visible=false;
  if(gpuStarted){SDL_QuitSubSystem(32);gpuStarted=false;}
 }
 void StopDisplay(){
  ready=false;var signal=frameSignal;frameSignal=null;if(signal!=null)signal.DestroyHandle();
  DisableGpu();if(fallback!=null)fallback.Dispose();
 }
 bool Upload(){
  if(texture==IntPtr.Zero||texSize!=live.Size){
   if(texture!=IntPtr.Zero)SDL_DestroyTexture(texture);
   texSize=live.Size;texture=SDL_CreateTexture(renderer,0x56555949,1,live.Width,live.Height);
  }
  if(texture==IntPtr.Zero||SDL_UpdateYUVTexture(texture,IntPtr.Zero,live.Plane(0),live.Stride(0),live.Plane(1),live.Stride(1),live.Plane(2),live.Stride(2))<0)return false;
  if(SDL_RenderCopy(renderer,texture,IntPtr.Zero,IntPtr.Zero)<0)return false;
  SDL_RenderPresent(renderer);SDL_FlushEvents(0,65535);return true;
 }
 void RenderLive(){
  if(editing||live==null||surface==null||IsDisposed)return;
  long begin=Now();
  if(renderer!=IntPtr.Zero&&!Upload())DisableGpu();
  if(renderer==IntPtr.Zero){
   if(fallback==null||fallback.Size!=live.Size){if(fallback!=null)fallback.Dispose();fallback=new Bitmap(live.Width,live.Height,PixelFormat.Format32bppRgb);}
   live.Convert(fallback);box.Invalidate();box.Update();
  }
  if(graphicsOpen)LiveStats(Now()-live.arrival);
  if(measuring){long end=Now();paintTicks+=end-begin;delayTicks+=end-live.arrival;shownCount++;}
 }
 [DllImport(SDL)]static extern int SDL_GetRendererOutputSize(IntPtr r,out int w,out int h);
 [DllImport("user32.dll")]static extern IntPtr ChildWindowFromPointEx(IntPtr parent,Point pt,uint flags);
 void CheckSurface(){
  if(renderer==IntPtr.Zero)return;
  int w,h;
  if(SDL_GetRendererOutputSize(renderer,out w,out h)!=0||w!=box.Width||h!=box.Height||!surface.Visible)
   throw new Exception("Surface "+w+"x"+h+" vs "+box.Size);
  var hit=ChildWindowFromPointEx(box.Handle,new Point(w/2,h/2),7);
  if(hit!=box.Handle)throw new Exception("Input surface blocked");
  Console.WriteLine("OK video and input area "+w+"x"+h);
 }
 void PaintLive(object sender,PaintEventArgs e){
  if(editing||fallback==null)return;
  e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Bilinear;
  e.Graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
  e.Graphics.DrawImage(fallback,box.ClientRectangle);
 }
}