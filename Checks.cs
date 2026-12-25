using KalaVRAM;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

class Checks {
    static int checks;
    static void Check(bool value,string name) {
        if(!value)throw new Exception("FAILED: "+name);
        Console.WriteLine("OK  "+name);checks++;
    }
    static readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    static string json {get{return Path.Combine(root,"fixture.json");}}
    static string trace {get{return Path.Combine(root,"events.txt");}}
    const string first=@"{""identifier"":""demo/local-model"",""modelKey"":""example/model@q4"",""path"":""demo/model.gguf"",""loadedContextLength"":8192}";
    const string second=@"{""identifier"":""other"",""modelKey"":""example/other""}";
    const string both="["+first+","+second+"]";
    const string onlyOther="["+second+"]";

    // Child CLI with filesystem state scoped to the copied test executable.
    static int Sim(string[] args) {
        if(args[0]=="wait") {Thread.Sleep(25000);return 0;}
        if(!File.Exists(json))return 41;
        if(args.SequenceEqual(new[]{"ps","--json"})) {Console.Write(File.ReadAllText(json));return 0;}
        if(args.SequenceEqual(new[]{"unload","demo/local-model"})) {
            File.WriteAllText(json,onlyOther);File.AppendAllText(trace,"U");return 0;
        }
        if(args.SequenceEqual(new[]{"load","example/model@q4","--identifier","demo/local-model","--context-length","8192","--yes"})) {
            if(File.Exists(Path.Combine(root,"fail")))return 42;
            File.WriteAllText(json,both);File.AppendAllText(trace,"L");return 0;
        }
        return 43;
    }
    static void Stop(Process p) {if(!p.HasExited){p.Kill();p.WaitForExit();}p.Dispose();}
    static Process Spawn(string file) {
        return Process.Start(new ProcessStartInfo(file,"wait"){UseShellExecute=false,CreateNoWindow=true});
    }
    static void Draw(DpiForm ui,string name,int dpi=120) {
        ui.ShowInTaskbar=false;ui.StartPosition=FormStartPosition.Manual;
        ui.Location=new Point(-5000,-5000);ui.Opacity=0;
        if(!ui.Visible)ui.Show();
        Application.DoEvents();
        if(dpi>0)ui.ApplyDpi(dpi);
        Application.DoEvents();
        using(var bmp=new Bitmap(ui.Width,ui.Height)) {
            ui.DrawToBitmap(bmp,new Rectangle(0,0,bmp.Width,bmp.Height));
            bmp.Save(Path.Combine(root,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    [STAThread] static int Main(string[] args) {
        try {return Execute(args);}catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
    static int Execute(string[] args) {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        if(args.Length>0 && args[0]=="--read-only") {
            Console.WriteLine("LM Studio: {0} loaded instances",new Lms().List().Length);
            Console.WriteLine("GPU: "+Video.Read().Name);
            var scan=System.Threading.Tasks.Task.Run(()=>AppIndex.Discover()).Result;
            foreach(var group in scan.Matches("").GroupBy(entry=>entry.Source))
                Console.WriteLine("{0} {1}",group.Key,group.Count());
            Console.WriteLine("Blender source: "+scan.Matches("blender.exe").First().Source);
            Check(!scan.Matches("").Any(app=>app.Process.Equals("blender-launcher",StringComparison.OrdinalIgnoreCase)),"launcher never offered as an independent process");
            Check(!scan.Matches("").Any(app=>app.Process.Equals("LM Studio",StringComparison.OrdinalIgnoreCase)),"model server excluded from workload picker");
            return 0;
        }
        if(args.Length>0)return Sim(args);
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        string id=Guid.NewGuid().ToString("N").Substring(0,6);
        var folder=Path.Combine(root,"fixture-"+id);Directory.CreateDirectory(folder);
        string cli=Path.Combine(folder,"modelStub.exe");
        string[] names={"Paint"+id,"Edit"+id};
        string[] paths=names.Select(n=>Path.Combine(folder,n+".exe")).ToArray();
        foreach(var path in paths.Concat(new[]{cli}))File.Copy(Application.ExecutablePath,path);
        string state=Path.Combine(folder,"fixture.json"),log=Path.Combine(folder,"events.txt");
        File.WriteAllText(state,both);
        var api=new Lms(cli,false);
        var files=new Files(folder);
        Action<Model> journal=m=>files.Write("restore.json",m);
        var controller=new Session(api,journal,null);
        var target=api.List().First();
        var now=DateTime.UtcNow;
        Check(!controller.Armed && controller.Poll(true,now)==null && !File.Exists(log),"monitor-only start");
        Check(Watch.Normalize("AfterFX.EXE")=="AfterFX" && Watch.Normalize("UnrealEditor")=="UnrealEditor","exe and process names");
        try { Watch.Normalize(@"..\example.exe");throw new Exception("path accepted"); }catch(ArgumentException){Check(true,"invalid names rejected");}
        try { Lms.RestoreArgs(new Model{modelKey="demo",identifier="--all"});throw new Exception("flag accepted"); }catch(IOException){Check(true,"CLI flags rejected as model names");}
        controller.Arm(target);
        Process a=null,b=null;
        try {
            a=Spawn(paths[0]);b=Spawn(paths[1]);Thread.Sleep(280);
            var found=Watch.Running(names);
            Check(found.Length==2,"two real Windows processes detected");
            controller.Poll(found.Any(),now);
            Check(File.ReadAllText(log)=="U" && File.ReadAllText(state)==onlyOther,"only the selected instance is unloaded");
            Stop(a);a=null;
            var remaining=Watch.Running(names);
            controller.Poll(remaining.Any(),now.AddSeconds(12));
            Check(remaining.Length==1 && !controller.Due.HasValue && File.ReadAllText(log)=="U","second app keeps model released");
            Stop(b);b=null;
            controller.Poll(Watch.Running(names).Any(),now.AddSeconds(15));
            Check(controller.Due.HasValue,"cooldown begins on last app exit");
            controller.Poll(true,now.AddSeconds(19));
            Check(!controller.Due.HasValue,"quick relaunch cancels restore");
            controller.Poll(false,now.AddSeconds(21));controller.Poll(false,now.AddSeconds(28));
            Check(File.ReadAllText(log)=="U","no early restore");
            controller.Poll(false,now.AddSeconds(29));controller.Poll(false,now.AddSeconds(95));
            Check(File.ReadAllText(log)=="UL" && controller.Held==null,"restore once with ID, model and context");
        }finally {if(a!=null)Stop(a);if(b!=null)Stop(b);}
        controller.Pause();
        controller.Release(target);
        var recovered=files.Read<Model>("restore.json");
        Check(recovered.identifier==target.identifier,"manual release persisted through restart");
        controller=new Session(api,journal,recovered);
        File.WriteAllText(Path.Combine(folder,"fail"),"test");
        try {controller.Restore();throw new Exception("failed reload accepted");}
        catch(IOException){Check(controller.Held!=null,"failed restore stays recoverable");}
        File.WriteAllText(state,both);
        controller.Restore();
        Check(controller.Held==null && File.ReadAllText(log)=="ULU","external reload does not duplicate");
        File.WriteAllText(state,onlyOther);controller.Arm(target);
        try{controller.Poll(true,now);throw new Exception("stale selection accepted");}
        catch(IOException){Check(!controller.Armed && controller.Held==null && File.ReadAllText(log)=="ULU","stale selection disarms safely");}
        File.WriteAllText(state,both);
        controller.Arm(target);controller.Poll(true,now);controller.Poll(false,now);
        try{controller.Poll(false,now.AddSeconds(10));throw new Exception("auto retry loop");}
        catch(IOException){Check(!controller.Armed && controller.Held!=null,"restore failure pauses automation");}
        try{Lms.Parse("not a list");throw new Exception("bad JSON accepted");}
        catch(IOException){Check(true,"malformed CLI output rejected");}
        Video actual=null;
        try {actual=Video.Read();} catch(Exception ex){Console.WriteLine(ex.Message);}
        Console.WriteLine(actual==null?"GPU unavailable":actual.Name+"  "+actual.Total+" MiB");
        var previewStore=new Files(Path.Combine(folder,"preview"));
        using(var dash=new Dashboard(previewStore,api,true)) {
            dash.SetRows(new Model[0]);dash.Display(actual,new string[0]);Draw(dash,"first-run");
            var controls=dash.Controls.OfType<Panel>().SelectMany(p=>p.Controls.Cast<Control>()).ToList();
            Check(!controls.Single(c=>c.Text=="Start automatic mode").Enabled,"auto disabled without selected model");
            Check(dash.ClientSize.Width==1040 && dash.ClientSize.Height==770,"125% native client area");
            Draw(dash,"dpi-150",144);
            Draw(dash,"dpi-100",96);
            Check(dash.ClientSize.Width==832 && dash.ClientSize.Height==616,"DPI change geometry round trip");
            var catalog=new AppIndex();catalog.Presets();
            catalog.Add("Blender 5.2","blender-launcher.exe",1);
            Check(catalog.Matches("blender").Single().Process=="blender" && catalog.Matches("blender").Single().Rank==1,"Blender shortcut maps to persistent executable");
            catalog.Add("Resolve","Resolve",0);
            catalog.Add("Editor","Editor",1);
            using(var picker=new AppPicker(new[]{"blender"},catalog)){
                Draw(picker,"choose-apps");
                var search=picker.Controls.OfType<TextBox>().Single();
                var options=picker.Controls.OfType<ListView>().Single();
                search.Text="Resolve";
                Check(options.Items.Count==1 && options.Items[0].SubItems[2].Text=="Running","search by friendly name and process");
                options.Items[0].Checked=true;
                search.Text="editor.exe";
                options.Items.Cast<ListViewItem>().First(x=>x.Text=="Editor").Checked=true;
                search.Clear();
                Check(options.CheckedItems.Count==3 && picker.Selection.Count==3,"multiple checks retained after filtering");
                search.Text="editor.exe";
                picker.Controls.OfType<Button>().First(btn=>btn.Text=="Add by name").PerformClick();
                Check(picker.Selection.Count==3,"manual case-insensitive duplicate guard");
                search.Text="specialApp.exe";
                picker.Controls.OfType<Button>().First(btn=>btn.Text=="Add by name").PerformClick();
                Check(picker.Selection.Count==4 && picker.Selection.Contains("specialApp"),"manual entry still available");
                options.Items.Cast<ListViewItem>().First(x=>x.Text=="Blender").Checked=false;
                Check(!picker.Selection.Contains("blender"),"uncheck removes selected process");
            }
            controls.OfType<ListBox>().Single().SelectedIndex=0;
            controls.OfType<Button>().Single(btn=>btn.Text=="Remove").PerformClick();
            Check(previewStore.Read<string[]>("apps.json").Length==0,"UI remove and save");
        }
        previewStore.Write("apps.json",new[]{"blender","Resolve","Photoshop"});
        using(var dash=new Dashboard(previewStore,api,true)) {
            dash.SetRows(Lms.Parse(both));
            dash.Display(new Video{Name="NVIDIA GPU (example)",Used=4710,Free=3247,Total=8188},new[]{"blender","Resolve"});
            dash.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<ComboBox>()).First().SelectedIndex=1;
            Draw(dash,"preview");
        }
        Check(File.Exists(Path.Combine(root,"preview.png")),"UI previews generated");
        Console.WriteLine(checks+" checks passed. No live model operations.");return 0;
    }
}
