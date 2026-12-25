using System;
using System.IO;
using System.Xml.Serialization;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

public class VideoPreset {
 public string Name="Баланс";
 public int Edge=1600,Rate=14,Fps=60;
 public VideoPreset Copy(){return (VideoPreset)MemberwiseClone();}
 public bool Same(VideoPreset p){return Edge==p.Edge&&Rate==p.Rate&&Fps==p.Fps;}
 public bool Valid(){return !string.IsNullOrWhiteSpace(Name)&&(Edge==0||Edge>=320&&Edge<=4096)&&Rate>=1&&Rate<=100&&Fps>=10&&Fps<=144;}
 public override string ToString(){return Name;}
 public string Options(){
  if(!Valid())throw new InvalidDataException("Проверьте параметры графики");
  return "max_size="+Edge+" max_fps="+Fps+" video_bit_rate="+(Rate*1000000);
 }
}
public class VideoPreferences {
 public VideoPreset Active=new VideoPreset();
 public List<VideoPreset> Saved=new List<VideoPreset>();
 public static VideoPreferences Defaults(){
  var p=new VideoPreferences();p.Saved.Add(p.Active.Copy());
  p.Saved.Add(new VideoPreset{Name="Быстрая игра",Edge=1280,Rate=8});
  p.Saved.Add(new VideoPreset{Name="Детали",Edge=1920,Rate=20});
  return p;
 }
}
partial class ADBPlay {
 static VideoPreferences prefs=VideoPreferences.Defaults();
 static VideoPreset current=prefs.Active.Copy();
 static string PrefPath{get{return Path.Combine(dir,"graphics.xml");}}
 static readonly XmlSerializer prefXml=new XmlSerializer(typeof(VideoPreferences));
 static void ReadPreferences(){
  if(File.Exists(PrefPath)){
   using(var f=File.OpenRead(PrefPath)){
    var p=(VideoPreferences)prefXml.Deserialize(f);
    if(p.Active==null||!p.Active.Valid()||p.Saved.Count==0||p.Saved.Any(x=>!x.Valid()))throw new InvalidDataException("Некорректный graphics.xml");
    prefs=p;
   }
  }else WritePreferences();
  current=prefs.Active.Copy();
 }
 static void WritePreferences(){
  Directory.CreateDirectory(dir);
  using(var f=File.Create(PrefPath+".tmp"))prefXml.Serialize(f,prefs);
  if(File.Exists(PrefPath))File.Replace(PrefPath+".tmp",PrefPath,null);
  else File.Move(PrefPath+".tmp",PrefPath);
 }
 readonly Panel graphicsPanel=new Panel();
 readonly ComboBox presetList=new ComboBox();
 readonly TextBox presetName=new TextBox();
 readonly NumericUpDown edge=new NumericUpDown(),rate=new NumericUpDown(),fps=new NumericUpDown();
 Label streamInfo,graphicsHint;
 bool graphicsOpen;
 int framesDrawn;long sampleTime,cost;
 void LiveStats(long ticks){
  if(!graphicsOpen||streamInfo==null||busy)return;
  framesDrawn++;cost+=ticks;
  long elapsed=watch.ElapsedMilliseconds-sampleTime;
  if(elapsed<900)return;
  streamInfo.Text=live.Width+" × "+live.Height+"   ·   "+Math.Round(framesDrawn*1000.0/elapsed)+" FPS\nОбработка на ПК   "+(cost*1000.0/System.Diagnostics.Stopwatch.Frequency/framesDrawn).ToString("F1")+" мс";
  framesDrawn=0;cost=0;sampleTime=watch.ElapsedMilliseconds;
 }
 void GraphicField(NumericUpDown n,int y,string caption,int min,int max,int step){
  LabelAt(graphicsPanel,20,y,151,28,caption,muted,9.5f);
  n.Minimum=min;n.Maximum=max;n.Increment=step;n.BackColor=tile;n.ForeColor=Color.White;n.BorderStyle=BorderStyle.FixedSingle;
  n.SetBounds(173,y,95,28);graphicsPanel.Controls.Add(n);
 }
 void BuildGraphics(){
  graphicsPanel.SetBounds(0,92,270,627);graphicsPanel.BackColor=bg;bar.Controls.Add(graphicsPanel);
  LabelAt(graphicsPanel,19,0,240,30,"Графика",Color.White,14,true);
  streamInfo=LabelAt(graphicsPanel,19,31,248,48,"",mint,10,true);
  LabelAt(graphicsPanel,19,88,232,22,"ПРЕСЕТ",muted,8,true);
  presetList.DropDownStyle=ComboBoxStyle.DropDownList;presetList.FlatStyle=FlatStyle.Flat;
  presetList.SetBounds(19,113,249,30);graphicsPanel.Controls.Add(presetList);
  presetList.SelectedIndexChanged+=(s,e)=>{var p=presetList.SelectedItem as VideoPreset;if(p!=null)FillPreset(p);};
  LabelAt(graphicsPanel,19,150,240,22,"ИМЯ",muted,8,true);
  presetName.SetBounds(19,174,249,30);presetName.MaxLength=36;presetName.BackColor=tile;presetName.ForeColor=Color.White;
  graphicsPanel.Controls.Add(presetName);
  GraphicField(edge,217,"Длинная сторона",0,4096,80);
  LabelAt(graphicsPanel,20,245,251,29,"320–4096 px или 0 для исходного",muted,8.5f);
  GraphicField(rate,282,"Битрейт, Мбит/с",1,100,1);
  GraphicField(fps,322,"Лимит FPS",10,144,5);
  var apply=ActionAt(graphicsPanel,363,"Применить",ApplyGraphics);apply.BackColor=mint;apply.ForeColor=bg;
  var add=ActionAt(graphicsPanel,409,"Сохранить как",()=>SavePreset(false));add.Width=137;
  var update=ActionAt(graphicsPanel,409,"Обновить",()=>SavePreset(true));update.SetBounds(160,409,109,41);
  var remove=ActionAt(graphicsPanel,455,"Удалить",RemovePreset);remove.Width=111;remove.ForeColor=Color.LightSalmon;
  var back=ActionAt(graphicsPanel,455,"Назад",()=>ShowGraphics(false));back.SetBounds(135,455,134,41);
  graphicsHint=LabelAt(graphicsPanel,18,503,250,104,"",muted,9.3f);
  graphicsPanel.Visible=false;
 }
 void ShowGraphics(bool show){
  if(busy||editing)return;
  ResetInput();graphicsOpen=show;graphicsPanel.Visible=show;edit.Visible=play.Visible=!show;
  ActiveControl=null;bar.AutoScrollPosition=Point.Empty;
  if(show){
   graphicsPanel.BringToFront();ReloadPresets(current);
   streamInfo.Text=live.Width+" × "+live.Height+"   ·   до "+current.Fps+" FPS";
   framesDrawn=0;cost=0;sampleTime=watch.ElapsedMilliseconds;
   graphicsHint.Text="Применить — проверить настройки. Чтобы сохранить копию, задайте новое имя. Обновить — заменить выбранный пресет.";
   status.Text="FPS зависит от движения на экране. Время на ПК не включает USB и монитор.";
  }else Hint();
 }
 void ReloadPresets(VideoPreset p){
  presetList.Items.Clear();presetList.Items.AddRange(prefs.Saved.ToArray());
  presetList.SelectedIndex=prefs.Saved.FindIndex(x=>x.Name==p.Name&&x.Same(p));FillPreset(p);
 }
 void FillPreset(VideoPreset p){presetName.Text=p.Name;edge.Value=p.Edge;rate.Value=p.Rate;fps.Value=p.Fps;}
 VideoPreset ReadFields(){
  var p=new VideoPreset{Name=presetName.Text.Trim(),Edge=(int)edge.Value,Rate=(int)rate.Value,Fps=(int)fps.Value};
  if(!p.Valid())throw new InvalidDataException("Введите имя. Размер — от 320 до 4096 или 0.");
  return p;
 }
 void SavePreset(bool update){
  try{
   var p=ReadFields();int idx=update?presetList.SelectedIndex:-1;
   if(update&&idx<0)throw new InvalidDataException("Сначала выберите пресет из списка.");
   if(idx==0)throw new InvalidDataException("«Баланс» сохранён как исходный. Для копии введите другое имя и нажмите «Сохранить как».");
   int found=prefs.Saved.FindIndex(x=>string.Equals(x.Name,p.Name,StringComparison.OrdinalIgnoreCase));
   if(found>=0&&found!=idx)throw new InvalidDataException("Имя уже занято. Введите другое или обновите выбранный пресет.");
   if(update)prefs.Saved[idx]=p;else prefs.Saved.Add(p);
   if(p.Same(current))prefs.Active=current=p.Copy();
   WritePreferences();ReloadPresets(p);graphicsHint.Text="Пресет сохранён. Нажмите «Применить», чтобы использовать его.";
  }catch(Exception ex){graphicsHint.Text=ex.Message;}
 }
 void RemovePreset(){
  int idx=presetList.SelectedIndex;
  if(idx<1){graphicsHint.Text="Выберите пользовательский пресет. «Баланс» защищён.";return;}
  if(MessageBox.Show(this,"Удалить «"+prefs.Saved[idx].Name+"»?","Графика",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  prefs.Saved.RemoveAt(idx);WritePreferences();ReloadPresets(current);graphicsHint.Text="Пресет удалён. Параметры текущего потока не изменились.";
 }
 async void ApplyGraphics(){
  try{
   var p=ReadFields();graphicsHint.Text="Перезапуск трансляции…";
   if(!p.Same(current))await SwitchStream(p);
   current=p.Copy();prefs.Active=p.Copy();WritePreferences();
   graphicsHint.Text="Применено. Эти параметры загрузятся при следующем запуске.";
   streamInfo.Text=live.Width+" × "+live.Height+"   ·   до "+current.Fps+" FPS";
  }catch(Exception ex){graphicsHint.Text=ex.Message;}
 }
 static void RestartConnection(VideoPreset preset){
  Cleanup();stream=null;tcp=null;server=null;port=remote=null;reader=null;fault=null;errors="";
  stopping=false;current=preset;Connect();
 }
 async Task OpenPreset(VideoPreset p){
  await Task.Run(()=>RestartConnection(p));
  for(int n=0;n<200;n++){
   if(fault!=null||server.HasExited)break;
   lock(frames){if(latest!=null)return;}
   await Task.Delay(50);
  }
  throw new Exception("Нет кадров с выбранными настройками.");
 }
 async Task SwitchStream(VideoPreset p){
  var previous=current;ResetInput();timer.Stop();busy=true;bar.Enabled=false;
  try{
   bool failed=false;
   try{await OpenPreset(p);}catch{failed=true;}
   if(failed){await OpenPreset(previous);throw new Exception("Не удалось применить настройки. Восстановлены предыдущие.");}
  }finally{
   busy=false;bar.Enabled=true;framesDrawn=0;cost=0;sampleTime=watch.ElapsedMilliseconds;
   Present(true);timer.Start();lastSize=-15000;
  }
 }
}