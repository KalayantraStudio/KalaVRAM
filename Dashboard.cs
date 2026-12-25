using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

namespace KalaVRAM {
    class Surface:Panel {
        public Surface() { DoubleBuffered=true; }
    }

    class ActionButton:Button {
        protected override void OnPaint(PaintEventArgs e) {
            if(Enabled){base.OnPaint(e);return;}
            e.Graphics.Clear(Color.FromArgb(35,46,60));
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Color.FromArgb(151,168,189),
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }

    public class Dashboard:DpiForm {
        static Color Hex(string rgb) {return ColorTranslator.FromHtml("#"+rgb);}
        static readonly Color Base=Hex("10151D"), Card=Hex("19212D"), Ink=Hex("F1F5FA"), Sub=Hex("AEBED1"),
            Line=Hex("2A384A"), Mint=Hex("64E5BF"), Blue=Hex("86B9FF"), Sun=Hex("FFC47B");
        readonly Files files;
        readonly IModels api;
        readonly Session session;
        List<string> apps;
        string[] running=new string[0];
        Video video;
        bool busy, preview, sampling;
        readonly Timer clock=new Timer{Interval=2500};
        Label status, gpu, total, free, active, hint, notice, recent, time;
        Button arm, manual, refresh, choose, remove;
        ListBox list;
        ComboBox models;
        Surface meter;
        bool editing {get{return !busy && !session.Armed;}}
        string stamp {get{return preview?"12:00:00":DateTime.Now.ToString("HH:mm:ss");}}

        public Dashboard(Files store,IModels backend,bool isPreview) {
            files=store; api=backend; preview=isPreview;
            apps=(store.Read<List<string>>("apps.json")??new List<string>{"blender"})
                .Select(n=>n.Equals("blender-launcher",StringComparison.OrdinalIgnoreCase)?"blender":n)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            session=new Session(api,m=>files.Write("restore.json",m),files.Read<Model>("restore.json"));
            BackColor=Base; ForeColor=Ink; Font=Face(10); Text="KalaVRAM 0.2";
            AutoScaleMode=AutoScaleMode.None; ClientSize=new Size(832,616);
            FormBorderStyle=FormBorderStyle.FixedSingle; MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
            DoubleBuffered=true;
            var mark=new Surface{Bounds=new Rectangle(25,22,41,41),BackColor=Mint};
            mark.Paint+=(s,e)=>{
                e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
                e.Graphics.ScaleTransform(zoom,zoom);
                using(var b=new SolidBrush(Base)) {
                    for(int k=0;k<3;k++) {
                        int x=8+8*k, y=11+k*5;
                        e.Graphics.FillPolygon(b,new[]{new Point(x,y),new Point(x+6,y),new Point(x+10,31),new Point(x+4,31)});
                    }
                }
            };
            Controls.Add(mark);
            Txt(this,"KalaVRAM",77,16,195,38,20,Ink,true);
            Txt(this,"GPU MEMORY MANAGER     /     0.2",80,51,337,17,8,Sub,true);
            status=Txt(this,"MONITOR ONLY",545,27,258,28,10,Mint,true);
            status.TextAlign=ContentAlignment.MiddleRight;
            var hero=Box(24,84,784,139);
            Txt(hero,"VIDEO MEMORY",20,13,182,22,9,Sub,true);
            gpu=Txt(hero,"Reading GPU…",201,12,562,23,10,Sub,false);
            gpu.TextAlign=ContentAlignment.MiddleRight;
            free=Txt(hero,"—",18,36,420,47,23,Ink,true);
            total=Txt(hero,"",440,47,322,30,11,Ink,false);
            total.TextAlign=ContentAlignment.MiddleRight;
            meter=new Surface{Bounds=new Rectangle(21,94,742,22),BackColor=Card};
            meter.Paint+=(s,e)=> {
                int used=video==null?0:(int)Math.Round(62.0*video.Used/Math.Max(video.Total,1));
                using(var full=new SolidBrush(used>55?Sun:Mint))
                using(var idle=new SolidBrush(Hex("374659")))
                    for(int i=0;i<62;i++) e.Graphics.FillRectangle(i<used?full:idle,Px(i*12),0,Px(9),meter.Height);
            };
            hero.Controls.Add(meter);

            var left=Box(24,239,378,260);
            Txt(left,"Watched apps",17,12,192,32,14,Ink,true);
            active=Txt(left,"",213,17,147,23,9,Mint,true);active.TextAlign=ContentAlignment.MiddleRight;
            Txt(left,"Release memory when any of these apps opens.",18,47,350,22,9,Sub,false);
            list=new ListBox{Bounds=new Rectangle(20,75,338,123),BackColor=Card,ForeColor=Ink,
                BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=30,IntegralHeight=false};
            list.DrawItem+=DrawProcess; left.Controls.Add(list);
            list.SelectedIndexChanged+=(s,e)=>remove.Enabled=editing && list.SelectedIndex>=0;
            choose=Btn(left,"+  Choose apps",20,209,212,38,false,()=>{
                using(var picker=new AppPicker(apps)) {
                    if(picker.ShowDialog(this)==DialogResult.OK) SaveApps(picker.Selection);
                }
            });
            choose.ForeColor=Mint;
            remove=Btn(left,"Remove",242,209,116,38,false,()=>{
                if(list.SelectedIndex<0)return;
                var copy=new List<string>(apps);copy.RemoveAt(list.SelectedIndex);SaveApps(copy);
            });

            var right=Box(418,239,390,260);
            Txt(right,"LM Studio",17,12,226,32,14,Ink,true);
            refresh=Btn(right,"Refresh",268,14,102,30,false,()=>RefreshModels());
            Txt(right,"Select a loaded model to release from memory.",18,47,353,22,9,Sub,false);
            models=new ComboBox{Bounds=new Rectangle(20,79,350,32),DropDownStyle=ComboBoxStyle.DropDownList,
                FlatStyle=FlatStyle.Flat,BackColor=Line,ForeColor=Ink,Font=Face(10)};
            right.Controls.Add(models);models.AccessibleName="Loaded LM Studio model";
            models.SelectedIndexChanged+=(s,e)=>SyncButtons();
            hint=Txt(right,"",18,111,354,51,9.5f,Sub,false);
            arm=Btn(right,"Start automatic mode",20,166,350,40,true,()=>ToggleAuto());
            manual=Btn(right,"Release now",20,213,350,34,false,()=>Manual());

            var footer=Box(24,515,784,80);
            time=Txt(footer,"",17,13,80,23,9,Mint,true);
            notice=Txt(footer,"Ready",103,12,661,25,10,Ink,true);
            recent=Txt(footer,"",18,42,747,24,9,Sub,false);
            SyncList();SyncButtons();
            if(session.Held!=null) Log("Restore pending. Check LM Studio before continuing.",true);
            else Log("Monitoring only. Choose a model to enable automatic release.");
            clock.Tick+=(s,e)=>TickOnce();
            Shown+=(s,e)=>{if(!preview){clock.Start();TickOnce(true);}};
            FormClosing+=(s,e)=>{
                if(preview)return;
                if(busy && (session.Armed || session.Held!=null || changing)) {e.Cancel=true;Log("Please wait for the operation to finish.");return;}
                if(session.Held!=null && !Confirm("The selected model may still be unloaded. Close and restore it manually on your next launch?"))
                    e.Cancel=true;
                if(!e.Cancel)clock.Stop();
            };
        }
        protected override void AdjustDrawing() {
            list.ItemHeight=Px(30);
            models.ItemHeight=Px(22);
        }
        static Font Face(float size,bool bold=false) {return new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular);}
        Panel Box(int x,int y,int w,int h) {
            var p=new Surface{Bounds=new Rectangle(x,y,w,h),BackColor=Card}; Controls.Add(p);return p;
        }
        Label Txt(Control parent,string text,int x,int y,int w,int h,float size,Color ink,bool bold) {
            var t=new Label{Bounds=new Rectangle(x,y,w,h),Text=text,ForeColor=ink,Font=Face(size,bold),
                TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false};
            parent.Controls.Add(t);return t;
        }
        Button Btn(Control p,string title,int x,int y,int w,int h,bool accent,Action act) {
            var b=new ActionButton{Bounds=new Rectangle(x,y,w,h),Text=title,FlatStyle=FlatStyle.Flat,
                Font=Face(accent?10:9,true),BackColor=accent?Mint:Line,ForeColor=accent?Base:Ink,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>act();p.Controls.Add(b);return b;
        }
        void DrawProcess(object sender, DrawItemEventArgs e) {
            if(e.Index<0 || e.Index>=apps.Count)return;
            var name=apps[e.Index]; bool live=running.Contains(name);
            var g=e.Graphics; var r=e.Bounds;
            using(var b=new SolidBrush((e.State&DrawItemState.Selected)!=0?Line:Card))g.FillRectangle(b,r);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var b=new SolidBrush(live?Mint:Sub))g.FillEllipse(b,Px(8),r.Y+Px(11),Px(8),Px(8));
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g,name+".exe",Font,new Rectangle(Px(21),r.Y,r.Width-Px(110),r.Height),Ink,flags);
            TextRenderer.DrawText(g,live?"Running":"Idle",Font,new Rectangle(r.Width-Px(83),r.Y,Px(77),r.Height),live?Mint:Sub,flags|TextFormatFlags.Right);
        }
        void Log(string message,bool error=false) {
            recent.Text=time.Text.Length==0?"":time.Text+"   "+notice.Text;time.Text=stamp;notice.Text=message;notice.ForeColor=error?Sun:Ink;
        }
        void SaveApps(List<string> copy) {
            try {files.Write("apps.json",copy);apps=copy;SyncList();SyncButtons();Log("Watch list saved.");}
            catch(Exception e){Log(e.Message,true);}
        }
        void SyncList() {list.Items.Clear();list.Items.AddRange(apps.Cast<object>().ToArray());}
        public void Display(Video v,string[] names) {
            video=v;running=names;list.Invalidate();meter.Invalidate();
            gpu.Text=v==null?"NVIDIA telemetry unavailable":v.Name;
            free.Text=v==null?"No GPU reading":(v.Free/1024.0).ToString("0.00")+" GiB free";
            total.Text=v==null?"Process monitoring still works":v.Used.ToString("N0")+" MiB used  /  "+v.Total.ToString("N0")+" MiB total";
            active.Text=names.Length+" RUNNING";
        }
        Model Selected {get{return models.SelectedItem as Model;}}
        bool changing;
        void SyncButtons() {
            if(arm==null || remove==null)return;
            bool held=session.Held!=null;bool ready=Selected!=null;
            choose.Enabled=list.Enabled=editing;
            remove.Enabled=editing && list.SelectedIndex>=0;
            arm.Enabled=!busy && (session.Armed || (!held && ready && apps.Count>0));
            arm.Text=session.Armed?"Pause automatic mode":"Start automatic mode";
            manual.Text=held?"Restore now":"Release now";
            manual.Enabled=editing && (held||ready);
            refresh.Enabled=editing && !held;models.Enabled=!session.Armed && !held && !busy;
            status.Text=changing?"WORKING…":(session.Armed?(held?"MODEL RELEASED":"AUTO  /  WATCHING"):(held?"RESTORE PENDING":"MONITOR ONLY"));
            status.ForeColor=held?Sun:Mint;
            hint.Text=held?(session.Armed?(session.Due.HasValue?"All apps closed. Restoring after 8 quiet seconds.":"Waiting for all watched apps to close."):"Check LM Studio, then restore the saved model."):
                session.Armed?"Watching for any listed app. Pause to change settings.":
                ready?"Releases this model only. Automatic mode restores it after all watched apps close.":"Load a model in LM Studio, then click Refresh. App and GPU monitoring work independently.";
        }
        bool Confirm(string message) {
            clock.Stop();busy=true;
            try{return MessageBox.Show(this,message,"KalaVRAM",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
            finally{busy=false;if(!preview)clock.Start();}
        }
        void ToggleAuto() {
            if(session.Armed){session.Pause();Log("Automation paused. Any pending restore is now manual.");SyncButtons();return;}
            if(Selected==null || !Confirm("Automatically unload "+Selected.identifier+" when any watched app runs? This can interrupt active requests. Use only a model you control. Restore uses LM Studio defaults for some settings."))return;
            session.Arm(Selected);Log("Automatic mode enabled for this session.");SyncButtons();TickOnce();
        }
        async void Manual() {
            var target=Selected;bool restore=session.Held!=null;
            if(!restore && (target==null || !Confirm("Unload "+target.identifier+" now? This can interrupt active requests. You can restore it manually.")))return;
            busy=changing=true;SyncButtons();Log(restore?"Restoring model…":"Releasing model…");
            try {Log(await Task.Run(()=>restore?session.Restore():session.Release(target)));}
            catch(Exception e) {Log(e.Message,true);}
            finally {busy=changing=false;SyncButtons();}
            if(restore && session.Held==null)RefreshModels();
        }
        public void SetRows(Model[] rows) {
            models.Items.Clear();models.Items.Add(rows.Length==0?"No models loaded":"Choose a model…");
            models.Items.AddRange(rows.Cast<object>().ToArray());models.SelectedIndex=0;
        }
        async void RefreshModels() {
            if(session.Held!=null || busy)return;
            busy=true;SyncButtons();
            try {var rows=await Task.Run(()=>api.List());if(!IsDisposed) SetRows(rows);}
            catch(Exception e){if(!IsDisposed){SetRows(new Model[0]);models.Items[0]="LM Studio unavailable";Log(e.Message,true);}}
            finally {busy=false;if(!IsDisposed)SyncButtons();}
        }
        async void TickOnce(bool first=false) {
            if(busy || sampling)return;
            sampling=true;
            try {
                var watched=apps.ToArray();
                var found=await Task.Run(()=>Watch.Running(watched));
                if(IsDisposed || busy || !watched.SequenceEqual(apps))return;
                if(session.Armed) {
                    var now=DateTime.UtcNow;
                    if((found.Length>0 && session.Held==null) || (found.Length==0 && session.Due.HasValue && now>=session.Due.Value)){
                        busy=changing=true;SyncButtons();
                        try {
                            var result=await Task.Run(()=>session.Poll(found.Length>0,now));
                            if(result!=null)Log(result);
                        } finally{busy=changing=false;}
                    } else session.Poll(found.Length>0,now);
                    SyncButtons();
                }
                Video reading=await Task.Run(()=>{try{return Video.Read();}catch{return null;}});
                if(!IsDisposed)Display(reading,found);
            } catch(Exception e){if(!IsDisposed){session.Pause();Log(e.Message,true);SyncButtons();}}
            finally{sampling=false;}
            if(first && !IsDisposed) {
                if(session.Held==null)RefreshModels();
                else {models.Items.Add(session.Held);models.SelectedIndex=0;}
            }
        }
    }

    class Program {
        [STAThread] static void Main() {
            bool first;
            using(var gate=new Mutex(true,@"Local\KalaVRAM.Prototype",out first)) {
                if(!first) {MessageBox.Show("KalaVRAM is already open.");return;}
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                var files=new Files(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KalaVRAM"));
                try {Application.Run(new Dashboard(files,new Lms(),false));}
                catch(Exception e){MessageBox.Show(e.Message,"KalaVRAM could not start");}
            }
        }
    }
}
