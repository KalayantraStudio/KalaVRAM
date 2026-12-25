using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace KalaVRAM {
    public class Model {
        public string identifier { get; set; }
        public string modelKey { get; set; }
        public string path { get; set; }
        public int? contextLength { get; set; }
        public int? loadedContextLength { get; set; }
        public string Key() { return !String.IsNullOrEmpty(modelKey) ? modelKey : path; }
        public bool Same(Model m) {
            if (!String.IsNullOrEmpty(path) && !String.IsNullOrEmpty(m.path)) return path == m.path;
            return Key() == m.Key();
        }
        public override string ToString() { return identifier; }
    }

    public interface IModels {
        Model[] List();
        void Release(Model m);
        void Load(Model m);
    }

    public static class Run {
        public static string Tool(string exe, string args, int timeout) {
            var info = new ProcessStartInfo(exe, args) {
                UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true,
                RedirectStandardOutput=true, RedirectStandardInput=true, StandardOutputEncoding=Encoding.UTF8
            };
            using(var p=Process.Start(info)) {
                p.StandardInput.Close();
                var output=p.StandardOutput.ReadToEndAsync();
                var errors=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(timeout)) {
                    try { p.Kill(); } catch (InvalidOperationException) {}
                    throw new IOException("Command timed out. Check LM Studio before retrying.");
                }
                if(p.ExitCode!=0) throw new IOException("Command failed. Check LM Studio and refresh.");
                errors.GetAwaiter().GetResult();
                return output.GetAwaiter().GetResult();
            }
        }
    }

    public class Lms : IModels {
        readonly string exe;
        readonly bool requireDesktop;
        public Lms() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".lmstudio","bin","lms.exe"),true) {}
        internal Lms(string file, bool desktop) { exe=file; requireDesktop=desktop; }
        string Send(string args,int wait) {
            if(!File.Exists(exe)) throw new IOException("LM Studio CLI missing. Install lms and refresh.");
            if(requireDesktop && Watch.Running(new[]{"LM Studio","llmster"}).Length==0)
                throw new IOException("Start LM Studio and click Refresh.");
            return Run.Tool(exe,args,wait);
        }
        public static Model[] Parse(string data) {
            Model[] rows;
            try { rows=new JavaScriptSerializer().Deserialize<Model[]>(data.Trim()); }
            catch(Exception) { throw new IOException("Cannot read the LM Studio model list."); }
            if(rows==null || rows.Any(m=>m==null || String.IsNullOrWhiteSpace(m.identifier) ||
                String.IsNullOrWhiteSpace(m.Key()))) throw new IOException("LM Studio returned incomplete model data.");
            return rows;
        }
        public Model[] List() { return Parse(Send("ps --json",8000)); }
        static string Arg(string s) {
            if(String.IsNullOrWhiteSpace(s) || s.TrimStart().StartsWith("-") || s.EndsWith("\\") ||
               s.Any(c=>Char.IsControl(c) || c=='"')) throw new IOException("Unsupported model identifier.");
            return "\""+s+"\"";
        }
        internal static string RestoreArgs(Model m) {
            int ctx=m.loadedContextLength ?? m.contextLength ?? 0;
            return "load "+Arg(m.Key())+" --identifier "+Arg(m.identifier)+(ctx>0 ? " --context-length "+ctx : "")+" --yes";
        }
        public void Release(Model m) {
            RestoreArgs(m); // Never release a model whose restore command cannot be built.
            Send("unload "+Arg(m.identifier),30000);
        }
        public void Load(Model m) { Send(RestoreArgs(m),150000); }
    }

    public class Video {
        public string Name;
        public int Used, Total, Free;
        public static Video Read() {
            var file=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
            if(!File.Exists(file)) return null;
            string s=Run.Tool(file,"--query-gpu=name,memory.used,memory.total,memory.free --format=csv,noheader,nounits",4000);
            var cols=s.Split('\n')[0].Split(',');
            return new Video {Name=cols[0].Trim(),Used=int.Parse(cols[1]),Total=int.Parse(cols[2]),Free=int.Parse(cols[3])};
        }
    }

    public static class Watch {
        public static string Normalize(string input) {
            var name=(input??"").Trim();
            if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) name=name.Substring(0,name.Length-4).Trim();
            // Blender's installed shortcuts target a launcher which exits at startup.
            if(name.Equals("blender-launcher",StringComparison.OrdinalIgnoreCase))name="blender";
            if(String.IsNullOrWhiteSpace(name) || name.Length>128 || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
               name=="." || name=="..") throw new ArgumentException("Enter an executable name, e.g. Resolve.exe");
            if(new[]{"KalaVRAM","KalaVRAM-0.2","lms","LM Studio","llmster","nvidia-smi"}.Contains(name,StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a work app, not a monitoring process.");
            return name;
        }
        public static string[] Running(IEnumerable<string> apps) {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in Process.GetProcesses()) {
                using(p) {
                    try { names.Add(p.ProcessName); } catch(InvalidOperationException) {}
                }
            }
            return apps.Where(names.Contains).ToArray();
        }
    }

    // Only the exact instance selected by the user may be unloaded. The receipt
    // is written before the request, so a crash never loses a possible restore.
    public class Session {
        readonly IModels backend;
        readonly Action<Model> save;
        public Model Held {get; private set;}
        public Model Target {get; private set;}
        public bool Armed {get {return Target!=null;}}
        public DateTime? Due {get; private set;}
        public Session(IModels models, Action<Model> journal, Model pending) {
            backend=models; save=journal; Held=pending;
        }
        public void Arm(Model target) {
            if(Held!=null || target==null) throw new InvalidOperationException("Select a loaded model first.");
            Target=target;
        }
        public void Pause() { Target=null; Due=null; }
        public string Release(Model selected) {
            if(Held!=null || selected==null) throw new InvalidOperationException("Choose a loaded model first.");
            var snapshot=backend.List();
            var live=snapshot.SingleOrDefault(m=>m.identifier==selected.identifier);
            if(live==null || !live.Same(selected)) throw new IOException("Selection changed. Refresh and select again.");
            if(snapshot.Count(m=>m.Same(live))>1) throw new IOException("Multiple instances of this model. Select a unique one.");
            save(live);
            Held=live;
            backend.Release(live);
            if(backend.List().Any(m=>m.identifier==live.identifier))
                throw new IOException("Unload unconfirmed. Check LM Studio before restoring.");
            return "Released "+live.identifier;
        }
        public string Restore() {
            if(Held==null) return null;
            var models=backend.List();
            if(models.Any(m=>m.identifier==Held.identifier && !m.Same(Held)))
                throw new IOException("Model ID reused. Resolve the conflict in LM Studio.");
            bool already=models.Any(m=>m.Same(Held));
            if(!already) {
                backend.Load(Held);
                if(!backend.List().Any(m=>m.Same(Held))) throw new IOException("Restore unconfirmed. Check LM Studio.");
            }
            var message=(already?"Already loaded. Skipped duplicate of ":"Restored ")+Held.identifier;
            save(null); Held=null; Due=null;
            return message;
        }
        public string Poll(bool active,DateTime now) {
            if(!Armed) return null;
            try {
                if(active) {
                    Due=null;
                    if(Held==null) return Release(Target);
                } else if(Held!=null) {
                    if(!Due.HasValue) Due=now.AddSeconds(8);
                    if(now>=Due.Value) return Restore();
                }
                return null;
            } catch { Pause(); throw; }
        }
    }

    public class Files {
        readonly string dir;
        public Files(string folder) { dir=folder; }
        public T Read<T>(string name) where T:class {
            string file=Path.Combine(dir,name);
            return File.Exists(file)?new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(file)):null;
        }
        public void Write(string name,object obj) {
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,name);
            string temp=file+".new";
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(obj));
            if(File.Exists(file)) File.Replace(temp,file,null);
            else File.Move(temp,file);
        }
    }
}
