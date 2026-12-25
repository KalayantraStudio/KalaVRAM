using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KalaVRAM {
    public class AppEntry {
        public string Name, Process, Source;
        public int Rank;
    }

    public class AppIndex {
        readonly Dictionary<string,AppEntry> all=new Dictionary<string,AppEntry>(StringComparer.OrdinalIgnoreCase);
        public void Add(string name,string process,int rank) {
            try {
                string key=Watch.Normalize(process);
                AppEntry prev;
                if(all.TryGetValue(key,out prev)) {
                    if(prev.Rank<=rank)return;
                    if(prev.Name!=prev.Process)name=prev.Name;
                }
                all[key]=new AppEntry{ Name=name, Process=key, Rank=rank,
                    Source=new[]{"Running","Installed","Common","By name"}[rank] };
            }catch(ArgumentException){}
        }
        public IEnumerable<AppEntry> Matches(string query) {
            string[] words=query.Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            return all.Values.Where(a=>words.All(w=>(a.Name+" "+a.Process+".exe "+a.Source)
                .IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0)).OrderBy(a=>a.Rank).ThenBy(a=>a.Name);
        }
        public void Presets() {
            Add("Blender","blender",2);
            Add("DaVinci Resolve","Resolve",2);
            Add("Adobe Premiere Pro","Adobe Premiere Pro",2);
            Add("Adobe Photoshop","Photoshop",2);
            Add("After Effects","AfterFX",2);
            Add("Unreal Editor","UnrealEditor",2);
            Add("Cinema 4D","Cinema 4D",2);
            Add("Autodesk Maya","maya",2);
            Add("3ds Max","3dsmax",2);
            Add("Unity Editor","Unity",2);
            Add("Krita","krita",2);
            Add("OBS Studio","obs64",2);
        }
        void Installed(string label,string path) {
            if(String.IsNullOrWhiteSpace(path))return;
            path=Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if(!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || path.Length<4 || path[1]!=':' ||
               path.IndexOf("unins",StringComparison.OrdinalIgnoreCase)>=0 || !File.Exists(path))return;
            var exe=Path.GetFileNameWithoutExtension(path);
            Add(String.IsNullOrWhiteSpace(label)?exe:label,exe,1);
        }
        public static AppIndex Discover() {
            var index=new AppIndex();index.Presets();
            foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}) {
                try {
                    using(var paths=hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths")) {
                        if(paths==null)continue;
                        foreach(string entry in paths.GetSubKeyNames()) {
                            try {using(var app=paths.OpenSubKey(entry)) if(app!=null)
                                index.Installed(null,app.GetValue(null) as string);} catch(Exception){}
                        }
                    }
                }catch(Exception){}
            }
            // Read existing Start menu shortcuts without launching or saving them.
            try {
                var type=Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell=Activator.CreateInstance(type);
                foreach(var root in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}) {
                    string folder=Environment.GetFolderPath(root);
                    if(!Directory.Exists(folder))continue;
                    try {
                        foreach(string file in Directory.EnumerateFiles(folder,"*.lnk",SearchOption.AllDirectories).Take(1200)){
                            try {
                                dynamic link=shell.CreateShortcut(file);
                                string target=link.TargetPath;
                                index.Installed(Path.GetFileNameWithoutExtension(file),target);
                                System.Runtime.InteropServices.Marshal.ReleaseComObject(link);
                            } catch(Exception){}
                        }
                    }catch(Exception){}
                }
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            } catch(Exception){}
            int current;
            using(var host=Process.GetCurrentProcess())current=host.Id;
            foreach(var p in Process.GetProcesses())using(p){
                try {if(p.MainWindowHandle!=IntPtr.Zero && p.Id!=current)
                    index.Add(p.ProcessName,p.ProcessName,0);}
                catch(Exception){}
            }
            return index;
        }
    }

    public class AppPicker:DpiForm {
        readonly Color ink=Color.FromArgb(241,245,250),muted=Color.FromArgb(180,195,214),
            mint=Color.FromArgb(100,229,191),card=Color.FromArgb(27,37,50),line=Color.FromArgb(43,58,77);
        readonly ListView choices=new ListView();
        readonly TextBox search=new TextBox();
        readonly Button save;
        readonly Label note;
        AppIndex index;
        bool updating;
        public readonly List<string> Selection;
        public AppPicker(IEnumerable<string> selected,AppIndex initial=null) {
            Selection=selected.ToList();
            Text="KalaVRAM   /   Choose apps";AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(620,510);
            MaximizeBox=false;MinimizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
            BackColor=Color.FromArgb(16,21,29);ForeColor=ink;Font=new Font("Segoe UI",10);
            StartPosition=FormStartPosition.CenterParent;
            Heading("Choose apps to watch",20,11,573,37,16,ink);
            Heading("Search by app or file name. Common apps may not be installed.",22,51,578,23,9,muted);
            search.AccessibleName="Search apps or enter an executable name";
            search.SetBounds(24,83,393,30);search.BorderStyle=BorderStyle.FixedSingle;search.BackColor=card;
            search.ForeColor=ink;search.Font=new Font("Segoe UI",12);Controls.Add(search);
            Button browse=Make("Browse for .exe",430,80,166,false);
            browse.Click+=(s,e)=>{
                using(var dialog=new OpenFileDialog{Filter="Applications (*.exe)|*.exe",Title="Choose an executable"}){
                    if(dialog.ShowDialog(this)==DialogResult.OK)AddName(Path.GetFileName(dialog.FileName));
                }
            };
            Heading("APPLICATION",28,124,196,19,8,muted);
            Heading("PROCESS",259,124,168,19,8,muted);
            Heading("SOURCE",477,124,105,19,8,muted);
            choices.Bounds=new Rectangle(24,149,572,232);choices.CheckBoxes=true;choices.HeaderStyle=ColumnHeaderStyle.None;
            choices.View=View.Details;choices.FullRowSelect=true;choices.MultiSelect=false;choices.HideSelection=false;
            choices.BackColor=card;choices.ForeColor=ink;choices.BorderStyle=BorderStyle.None;choices.AccessibleName="Available apps";
            choices.Columns.Add("Application",231);choices.Columns.Add("Process",219);choices.Columns.Add("Source",96);
            choices.ItemChecked+=(s,e)=>{
                if(updating)return;
                string value=(string)e.Item.Tag;
                Set(value,e.Item.Checked);UpdateText();
            };
            choices.MouseClick+=(s,e)=>{
                if(e.Button!=MouseButtons.Left)return;
                var hit=choices.HitTest(e.Location);
                if(hit.Item!=null && (hit.Location & ListViewHitTestLocations.StateImage)==0)hit.Item.Checked=!hit.Item.Checked;
            };
            Controls.Add(choices);
            note=Heading("Looking for applications…",22,389,410,38,9,muted);
            var custom=Make("Add by name",430,391,166,false);
            custom.Click+=(s,e)=>AddName(search.Text);
            var cancel=Make("Cancel",283,453,119,false);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
            save=Make("Save watch list",412,453,184,true);save.DialogResult=DialogResult.OK;
            search.TextChanged+=(s,e)=>Render();
            Shown+=async(s,e)=>{
                SetCue(search.Handle,0x1501,(IntPtr)1,"Search apps  (e.g. Blender, Photoshop)");
                search.Focus();
                if(initial!=null)return;
                try {
                    var apps=await Task.Run(()=>AppIndex.Discover());
                    if(!IsDisposed){index=apps;Render();}
                }catch(Exception){if(!IsDisposed)note.Text="App lookup failed. Browse or add by name.";}
            };
            index=initial??new AppIndex();
            if(initial==null)index.Presets();
            Render();
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="SendMessageW", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SetCue(IntPtr hwnd,int msg,IntPtr show,string value);
        protected override void AdjustDrawing() {
            choices.Columns[0].Width=Px(231);choices.Columns[1].Width=Px(219);choices.Columns[2].Width=Px(94);
            var old=choices.SmallImageList;
            choices.SmallImageList=new ImageList{ImageSize=new Size(1,Px(31))};
            if(old!=null)old.Dispose();
        }
        Label Heading(string text,int x,int y,int w,int h,float pt,Color color){
            var t=new Label{Text=text,ForeColor=color,Bounds=new Rectangle(x,y,w,h),
                Font=new Font("Segoe UI",pt,pt==9?FontStyle.Regular:FontStyle.Bold),TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(t);return t;
        }
        Button Make(string title,int x,int y,int w,bool main){
            var b=new Button{Text=title,Bounds=new Rectangle(x,y,w,35),FlatStyle=FlatStyle.Flat,
                BackColor=main?mint:line,ForeColor=main?BackColor:ink,Font=new Font("Segoe UI",10,FontStyle.Bold),Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;Controls.Add(b);return b;
        }
        void AddName(string text) {
            try {
                var key=Watch.Normalize(text);
                Set(key,true);index.Add(key,key,3);search.Clear();Render();
            }catch(ArgumentException e){note.Text=e.Message;}
        }
        void Set(string name,bool enabled) {
            if(enabled) {if(!Selection.Contains(name,StringComparer.OrdinalIgnoreCase))Selection.Add(name);}
            else Selection.RemoveAll(n=>String.Equals(n,name,StringComparison.OrdinalIgnoreCase));
        }
        void UpdateText(){
            save.Text="Save watch list ("+Selection.Count+")";
            note.Text=choices.Items.Count==0?"No match. Enter the exact .exe name or browse.":"Check multiple apps. Uncheck an app to remove it.";
        }
        void Render() {
            updating=true;choices.BeginUpdate();
            try {
                foreach(string name in Selection)index.Add(name,name,3);
                choices.Items.Clear();
                foreach(var a in index.Matches(search.Text).OrderByDescending(e=>Selection.Contains(e.Process,StringComparer.OrdinalIgnoreCase))){
                    var row=new ListViewItem(a.Name){Tag=a.Process,Checked=Selection.Contains(a.Process,StringComparer.OrdinalIgnoreCase)};
                    row.UseItemStyleForSubItems=false;row.SubItems.Add(a.Process+".exe").ForeColor=muted;
                    row.SubItems.Add(a.Source).ForeColor=a.Rank==0?mint:muted;
                    choices.Items.Add(row);
                }
            }finally{choices.EndUpdate();updating=false;}
            UpdateText();
        }
    }
}
