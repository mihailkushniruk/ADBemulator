using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

partial class ADBPlay {
 // Positions are relative to the frame. Both dimensions use its shorter side.
 readonly Stack<LayoutData> undo=new Stack<LayoutData>(), redo=new Stack<LayoutData>();
 Bind selected;
 bool dragging, restoring;
 Point anchor;
 int hx,hy;
 LayoutData initial;
 Button undoBtn,redoBtn,convert,changeKey;
 Label selection,radiusLabel;
 readonly TextBox bindingName=new TextBox();
 bool naming;
 void SaveCaption(){
  if(!naming)return;naming=false;
  if(selected==null||selected.Caption==bindingName.Text.Trim())return;
  Snapshot();selected.Caption=bindingName.Text.Trim();box.Invalidate();
 }
 ComboBox quickMode;
 Button smaller,larger;
 static int Clamp(int x,int a,int b){return Math.Max(a,Math.Min(b,x));}
 static LayoutData Copy(LayoutData d){
  return new LayoutData{Radius=d.Radius,Speed=d.Speed,InvertY=d.InvertY,TapMode=d.TapMode,
   Points=d.Points.Select(b=>b.Clone()).ToList()};
 }
 int Dim(Bind b,bool horizontal){
  int value=horizontal?b.W:b.H;
  if(value>0)return value;
  return b.Key==Stick?data.Radius*200:1150;
 }
 Rectangle Area(Bind b){
  int axis=Math.Min(box.Width,box.Height);
  int w=Math.Max(12,Dim(b,true)*axis/10000),h=Math.Max(12,Dim(b,false)*axis/10000);
  var c=Pixel(b);return new Rectangle(c.X-w/2,c.Y-h/2,w,h);
 }
 void RefreshEditor(){
  actionSettings.Enabled=selected!=null&&selected.Key<Stick&&!pending;
  bool ordinary=actionSettings.Enabled&&selected.Steps.Count==0;
  bool stick=selected!=null&&selected.Key==Stick&&!pending;
  quickMode.Enabled=ordinary;quickMode.Visible=ordinary;
  quickMode.SelectedIndex=ordinary?Clamp(selected.Mode,0,3):-1;
  radius.Visible=radiusLabel.Visible=stick;
  actionSettings.Visible=actionSettings.Enabled;
  smaller.Visible=larger.Visible=selected!=null&&!pending;
  changeKey.Visible=actionSettings.Enabled;
  convert.Visible=ordinary;
  changeKey.Enabled=actionSettings.Enabled;
  bindingName.Visible=actionSettings.Enabled;
  if(!naming)bindingName.Text=selected==null?"":selected.Caption;
  convert.Enabled=actionSettings.Enabled&&selected.Steps.Count==0;
  actionSettings.Text=actionSettings.Enabled?(selected.Steps.Count>0?"ПКМ   Изменить комбо":"ПКМ   Параметры"):"Выберите кнопку";
  undoBtn.Enabled=undo.Count>0;redoBtn.Enabled=redo.Count>0;
  if(selected==null)selection.Text=pending?"Нажмите нужную клавишу":"Щёлкните по месту касания";
  else{
   int n=Math.Min(sz.Width,sz.Height);
   selection.Text=Title(selected.Key)+"  ·  "+(selected.Steps.Count>0?"Комбо ×"+selected.Steps.Count+"  ·  ":"")+(Dim(selected,true)*n/10000)+" × "+(Dim(selected,false)*n/10000);
  }
  box.Invalidate();
 }
 void Snapshot(){undo.Push(Copy(data));redo.Clear();}
 void History(bool forward){
  if(dragging){FinishDrag(true);return;}
  if(pending){Place(0);return;}
  var from=forward?redo:undo;var to=forward?undo:redo;
  if(from.Count==0)return;
  int key=selected==null?-1:selected.Key;
  to.Push(Copy(data));data=from.Pop();selected=Find(key);
  restoring=true;radius.Value=data.Radius;speed.Value=data.Speed;restoring=false;
  Place(0);RefreshEditor();
 }
 void ChangeNumber(bool stick){
  if(!editing||restoring)return;
  Snapshot();
  if(stick){
   data.Radius=(int)radius.Value;var b=Find(Stick);
   if(b!=null){b.W=b.H=0;selected=b;}
  }else data.Speed=(int)speed.Value;
  RefreshEditor();
 }
 void BeginEditor(){
  undo.Clear();redo.Clear();selected=null;rebind=pending=dragging=false;RefreshEditor();
 }
 void DeleteSelected(){
  if(selected==null)return;Snapshot();data.Points.Remove(selected);selected=null;RefreshEditor();
 }
 void ResizeSelected(int step,bool onlyX,bool onlyY){
  if(selected==null||dragging||pending)return;
  Snapshot();
  if(!onlyY)selected.W=Clamp(Dim(selected,true)+step,300,18000);
  if(!onlyX)selected.H=Clamp(Dim(selected,false)+step,300,18000);
  RefreshEditor();
 }
 bool EditorKey(Keys k){
  bool ctrl=(ModifierKeys&Keys.Control)!=0,shift=(ModifierKeys&Keys.Shift)!=0;
  if(k==Keys.Escape&&dragging){FinishDrag(true);return true;}
  if(ctrl&&(k==Keys.Z||k==Keys.Y)){History(k==Keys.Y||shift);return true;}
  if(pending||dragging||radius.ContainsFocus||speed.ContainsFocus)return false;
  if(k==Keys.Enter&&selected!=null){Configure();return true;}
  if(k==Keys.Delete){DeleteSelected();return true;}
  if(selected==null)return false;
  if(k==Keys.Oemplus||k==Keys.Add||k==Keys.OemMinus||k==Keys.Subtract){
   ResizeSelected(k==Keys.Oemplus||k==Keys.Add?120:-120,ctrl,shift);return true;
  }
  int dx=k==Keys.Left?-1:k==Keys.Right?1:0,dy=k==Keys.Up?-1:k==Keys.Down?1:0;
  if(dx==0&&dy==0)return false;
  Snapshot();int step=shift?10:1;
  MoveBinding(selected,Clamp(selected.X+dx*(int)Math.Round(step*10000.0/sz.Width),0,9999),Clamp(selected.Y+dy*(int)Math.Round(step*10000.0/sz.Height),0,9999));
  RefreshEditor();return true;
 }
 bool arrowDrag;
 Point ArrowEnd(Bind b){
  var start=ShiftPoint(Target(b),b.OffsetX,b.OffsetY);
  var end=ShiftPoint(start,b.SwipeX,b.SwipeY);
  return new Point(end.X*box.Width/sz.Width,end.Y*box.Height/sz.Height);
 }
 bool AtArrow(Point p){return selected!=null&&selected.Mode==2&&selected.Steps.Count==0&&Distance(p,ArrowEnd(selected))<=14;}
 bool HandleAt(Point p,out int x,out int y){
  x=y=0;if(selected==null)return false;
  Rectangle r=Area(selected);
  if(!Rectangle.Inflate(r,7,7).Contains(p)||Distance(p,Pixel(selected))<5)return false;
  x=Math.Abs(p.X-r.Left)<=6?-1:Math.Abs(p.X-r.Right)<=6?1:0;
  y=Math.Abs(p.Y-r.Top)<=6?-1:Math.Abs(p.Y-r.Bottom)<=6?1:0;
  return x!=0||y!=0;
 }
 Bind Hit(Point p){
  return data.Points.Where(b=>Area(b).Contains(p)||Distance(Pixel(b),p)<12).OrderBy(b=>Distance(Pixel(b),p)).FirstOrDefault();
 }
 void EditPress(MouseEventArgs e){
  if(pending){Assign(MouseKey(e.Button));return;}
  if(dragging)return;
  if(e.Button==MouseButtons.Left&&placing==0&&AtArrow(e.Location)){
   initial=Copy(data);dragging=arrowDrag=true;box.Capture=true;return;
  }
  Bind hit=Hit(e.Location);
  if(e.Button==MouseButtons.Right){selected=hit;RefreshEditor();if(hit!=null)Configure();return;}
  if(placing==-1){
   if(hit!=null){selected=hit;DeleteSelected();}return;
  }
  if(e.Button!=MouseButtons.Left)return;
  if(placing==0&&(ModifierKeys&Keys.Shift)==0&&(HandleAt(e.Location,out hx,out hy)||hit!=null)){
   if(hx==0&&hy==0)selected=hit;
   anchor=e.Location;initial=Copy(data);dragging=true;box.Capture=true;RefreshEditor();return;
  }
  selected=null;pendingX=Clamp((int)Math.Round(e.X*10000.0/box.Width),0,9999);pendingY=Clamp((int)Math.Round(e.Y*10000.0/box.Height),0,9999);
  if(placing!=0)Assign(placing);else{pending=true;status.Text="Нажмите клавишу или кнопку мыши    •    Esc отменяет назначение";RefreshEditor();}
 }
 void EditMove(object s,MouseEventArgs e){
  if(!editing||pending)return;
  if(!dragging&&AtArrow(e.Location)){box.Cursor=Cursors.Hand;return;}
  if(!dragging){
   int x,y;
   box.Cursor=HandleAt(e.Location,out x,out y)?(x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW):Hit(e.Location)!=null?Cursors.SizeAll:Cursors.Cross;
   return;
  }
  var b=initial.Points.First(t=>t.Key==selected.Key);
  if(arrowDrag){
   Point start=ShiftPoint(Target(selected),selected.OffsetX,selected.OffsetY);
   Point end=Phone(e.Location);
   int sx=Clamp(end.X,0,sz.Width-1)-start.X,sy=Clamp(end.Y,0,sz.Height-1)-start.Y;
   if(sx!=0||sy!=0){selected.SwipeX=sx;selected.SwipeY=sy;}
   status.Text="Свайп    X "+selected.SwipeX+"    Y "+selected.SwipeY+" px    •    Esc — отменить";
   box.Invalidate();return;
  }
  int dx=e.X-anchor.X,dy=e.Y-anchor.Y;
  if(hx==0&&hy==0){
   MoveBinding(selected,Clamp(b.X+(int)Math.Round(dx*10000.0/box.Width),0,9999),Clamp(b.Y+(int)Math.Round(dy*10000.0/box.Height),0,9999));
  }else{
   int n=Math.Max(1,Math.Min(box.Width,box.Height));
   if(hx!=0)selected.W=Clamp(Dim(b,true)+hx*dx*20000/n,300,18000);
   if(hy!=0)selected.H=Clamp(Dim(b,false)+hy*dy*20000/n,300,18000);
  }
  RefreshEditor();
 }
 void FinishDrag(bool cancel){
  if(!dragging)return;
  dragging=arrowDrag=false;box.Capture=false;
  var old=initial.Points.First(b=>b.Key==selected.Key);
  if(cancel){data=initial;selected=old;}
  else if(old.X!=selected.X||old.Y!=selected.Y||old.W!=selected.W||old.H!=selected.H||old.SwipeX!=selected.SwipeX||old.SwipeY!=selected.SwipeY){undo.Push(initial);redo.Clear();}
  initial=null;RefreshEditor();
 }
 void PaintMap(object s,PaintEventArgs e){
  if(!editing||shot==null)return;
  var g=e.Graphics;g.DrawImage(shot,box.ClientRectangle);g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var dim=new SolidBrush(Color.FromArgb(78,3,7,17)))g.FillRectangle(dim,box.ClientRectangle);
  foreach(var b in data.Points.OrderBy(t=>t==selected?1:0).Concat(pending?new[]{new Bind(0,pendingX,pendingY)}:new Bind[0])){
   Rectangle r=Area(b);Point p=Pixel(b);bool active=b==selected;
   Color color=active?Color.White:b.Steps.Count>0?Color.FromArgb(188,163,255):mint;
   using(var fill=new SolidBrush(Color.FromArgb(78,color)))using(var pen=new Pen(color,2)){
    if(b.Key==Stick){g.FillEllipse(fill,r);g.DrawEllipse(pen,r);}
    else using(var shape=Round(r,Math.Min(16,Math.Min(r.Width,r.Height)/2))){g.FillPath(fill,shape);g.DrawPath(pen,shape);}
    if(active){
     using(var guide=new Pen(Color.FromArgb(160,mint))){guide.DashStyle=DashStyle.Dot;g.DrawLine(guide,0,p.Y,box.Width,p.Y);g.DrawLine(guide,p.X,0,p.X,box.Height);}
     foreach(int i in new[]{r.Left,p.X,r.Right})foreach(int j in new[]{r.Top,p.Y,r.Bottom})
      if(i!=p.X||j!=p.Y){g.FillRectangle(Brushes.White,i-4,j-4,8,8);g.DrawRectangle(Pens.Teal,i-4,j-4,8,8);}
    }
    string title=b.Key==0?"?":Named(b)+(b.Steps.Count>0?" ×"+b.Steps.Count:"");
    int w=TextRenderer.MeasureText(title,Font).Width+10;
    Rectangle tag=new Rectangle(Clamp(p.X-w/2,0,box.Width-w),Clamp(p.Y-13,0,box.Height-26),w,26);
    using(var shape=Round(tag,8))using(var brush=new SolidBrush(bg))g.FillPath(brush,shape);
    TextRenderer.DrawText(g,title,Font,tag,color,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    DrawGesture(g,b);
    if(active&&b.Steps.Count>0)DrawSteps(g,b);
   }
  }
 }
}
