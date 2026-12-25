using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class ADBPlay {
 readonly Dictionary<int,long> started=new Dictionary<int,long>(),deferred=new Dictionary<int,long>();
 readonly HashSet<int> blocked=new HashSet<int>();
 readonly int[] directions={87,65,83,68};
 long flashUntil;

 // Capture only messages addressed to this foreground window and its UI.
 public bool PreFilterMessage(ref Message msg){
  if(!ready||busy||GetForegroundWindow()!=Handle)return false;
  if(comboPanel!=null)return comboPanel.PreFilterMessage(ref msg);
  if(graphicsOpen){if(msg.Msg==256&&msg.WParam.ToInt32()==27){ShowGraphics(false);return true;}return false;}
  if(bindingName.Focused&&msg.WParam.ToInt32()!=113)return false;
  bool down=msg.Msg==256||msg.Msg==260;
  if(!down&&msg.Msg!=257&&msg.Msg!=261)return false;
  int k=msg.WParam.ToInt32();
  if(k==115&&(ModifierKeys&Keys.Alt)!=0)return false;
  if(!down){blocked.Remove(k);if(!editing)Release(k);return false;}
  if(editing&&quickMode.DroppedDown)return false;
  if(editing&&EditorKey((Keys)k))return true;
  if(editing&&!pending&&k!=113&&k!=27)return false;
  if((msg.LParam.ToInt64()&0x40000000L)==0)Press(this,new KeyEventArgs((Keys)k|ModifierKeys));
  return true;
 }
 void Poll(int k){
  if((GetAsyncKeyState(k)&0x8000)==0){blocked.Remove(k);return;}
  if(!blocked.Contains(k)&&!held.Contains(k))Down(k);
 }
 void Flash(int k){
  var binding=Find(k);
  feedback.Text=(k==Drag?"ЛКМ":Title(k))+"   •   "+(binding!=null&&binding.Mode>0?names[Clamp(binding.Mode,0,3)]:data.TapMode&&k<256?"ADB tap":"Касание");
  feedback.ForeColor=mint;flashUntil=watch.ElapsedMilliseconds+900;
 }
 async void Tap(int k,Point pt){
  Flash(k);
  try{await Task.Run(()=>A("shell input tap "+pt.X+" "+pt.Y));}
  catch(Exception e){if(!IsDisposed)status.Text="Ошибка ADB  "+e.Message;}
 }
}
