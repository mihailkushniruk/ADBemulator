using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class ADBPlay {
 static void ChooseDevice(bool interactive){
  string report=Run("devices -l");
  var devices=Regex.Matches(report,@"(?m)^([a-zA-Z0-9._:-]+)[ \t]+device(?:[ \t]+([^\r\n]*))?\r?$").Cast<Match>().ToArray();
  if(devices.Length==0)throw new Exception(report.Contains("unauthorized")?
   "Разблокируйте устройство Android и подтвердите доступ к отладке.":
   "Нет доступных устройств Android. Проверьте подключение и вывод adb devices.");
  if(devices.Length==1){serial=devices[0].Groups[1].Value;return;}
  if(!interactive)throw new Exception("Для автоматического теста подключите одно устройство.");
  using(var picker=new Form{Text="ADB Play — устройство Android",StartPosition=FormStartPosition.CenterScreen,
    ClientSize=new Size(500,248),MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
   var list=new ListBox{Dock=DockStyle.Fill,Font=new Font("Segoe UI",11)};
   foreach(var row in devices){
    string model=Regex.Match(row.Groups[2].Value,@"model:([^ ]+)").Groups[1].Value.Replace('_',' ');
    list.Items.Add(model+"   ·   "+row.Groups[1].Value);
   }
   list.SelectedIndex=0;
   var ok=new Button{Text="Подключить",Dock=DockStyle.Bottom,Height=44,DialogResult=DialogResult.OK};
   picker.Controls.Add(list);picker.Controls.Add(ok);picker.AcceptButton=ok;
   if(picker.ShowDialog()!=DialogResult.OK)throw new OperationCanceledException();
   serial=devices[list.SelectedIndex].Groups[1].Value;
  }
 }
 static Size AndroidDisplayFallback(){
  try{
   var viewport=Regex.Match(A("shell dumpsys input"),@"displayId=0\b[^\r\n]*?logicalFrame=\[0,\s*0,\s*(\d+),\s*(\d+)\]");
   if(viewport.Success)return new Size(int.Parse(viewport.Groups[1].Value),int.Parse(viewport.Groups[2].Value));
  }catch{}
  var matches=Regex.Matches(A("shell wm size"),@"(\d+)x(\d+)");
  if(matches.Count==0)throw new Exception("Android не сообщил размеры дисплея.");
  var size=matches[matches.Count-1];
  // The orientation is reconciled with the first decoded video frame.
  return new Size(int.Parse(size.Groups[1].Value),int.Parse(size.Groups[2].Value));
 }
 async Task TestSwitch(){
  var original=current.Copy();
  var alternate=new VideoPreset{Name="Test",Edge=original.Edge==1280?1440:1280,Rate=8,Fps=30};
  await SwitchStream(alternate);
  if(live==null||Math.Max(live.Width,live.Height)>alternate.Edge+16||fault!=null)throw new Exception("graphics switch "+(live==null?"null":live.Size.ToString())+" fault="+fault+" window="+WindowState+" "+current.Options());
  Console.WriteLine("OK switched "+live.Size+" "+alternate.Options());
  await SwitchStream(original);
  if(!current.Same(original)||fault!=null)throw new Exception("restore video");
  Console.WriteLine("OK restored "+live.Size+" "+current.Options());
 }
 void TestNewControls(){
  var saved=Copy(data);int key=selected.Key;
  selected.Mode=2;selected.SwipeX=50;selected.SwipeY=-110;
  var p=ArrowEnd(selected);
  EditPress(new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0));
  EditMove(null,new MouseEventArgs(MouseButtons.Left,1,p.X+25,p.Y+11,0));FinishDrag(false);
  if(selected.SwipeX==50)throw new Exception("swipe handle");
  History(false);if(selected.SwipeX!=50)throw new Exception("swipe undo");
  data=saved;BeginEditor();selected=Find(key);
  EditCombo(selected);
  if(comboPanel==null||comboPanel.Parent!=this||!comboPanel.Visible)throw new Exception("inline editor");
  comboPanel.Close();
  if(comboPanel!=null||!box.Visible)throw new Exception("cancel combo");
  selected=Find(key);RefreshEditor();
  using(var file=new MemoryStream()){
   var test=VideoPreferences.Defaults();test.Saved.Add(new VideoPreset{Name="Мой пресет",Edge=1440,Fps=90});
   prefXml.Serialize(file,test);file.Position=0;
   var restored=(VideoPreferences)prefXml.Deserialize(file);
   if(restored.Saved[3].Name!="Мой пресет"||restored.Saved[3].Fps!=90)throw new Exception("presets");
  }
  Console.WriteLine("OK inline combo, swipe handle, undo, named preset XML");
 }
}