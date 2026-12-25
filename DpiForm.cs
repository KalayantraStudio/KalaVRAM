using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KalaVRAM {
    // Preserve the original 96-DPI geometry. Rebuild from it on monitor changes
    // so moving between displays never multiplies rounded pixel dimensions.
    public class DpiForm : Form {
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
        readonly List<Action<float>> layout=new List<Action<float>>();
        readonly Dictionary<Tuple<float,FontStyle,float>,Font> scaledFonts=new Dictionary<Tuple<float,FontStyle,float>,Font>();
        Size original;
        protected float zoom=1;
        protected int Px(int n){return (int)Math.Round(n*zoom);}
        static Font Scaled(float points,FontStyle style,float scale) {
            return new Font("Segoe UI",points*scale*96f/72f,style,GraphicsUnit.Pixel);
        }
        void Remember(Control c) {
            var face=c.Font;float size=face.SizeInPoints;var weight=face.Style;
            var r=c.Bounds;
            layout.Add(scale=>{
                var key=Tuple.Create(size,weight,scale);
                Font f;
                if(!scaledFonts.TryGetValue(key,out f))scaledFonts[key]=f=Scaled(size,weight,scale);
                c.Font=f;
                if(c!=this)c.Bounds=Rectangle.FromLTRB(Px(r.Left),Px(r.Top),Px(r.Right),Px(r.Bottom));
            });
            foreach(Control child in c.Controls) Remember(child);
        }
        protected virtual void AdjustDrawing(){}
        internal void ApplyDpi(int dpi) {
            if(layout.Count==0)return;
            SuspendLayout();
            zoom=dpi/96f;
            ClientSize=new Size(Px(original.Width),Px(original.Height));
            foreach(var apply in layout)apply(zoom);
            AdjustDrawing();
            ResumeLayout(true);Invalidate(true);
        }
        protected override void OnLoad(EventArgs args){
            original=ClientSize;Remember(this);
            int dpi=(int)GetDpiForWindow(Handle);
            if(dpi==0)dpi=96;
            ApplyDpi(dpi);
            if(StartPosition==FormStartPosition.CenterScreen)CenterToScreen();
            if(StartPosition==FormStartPosition.CenterParent)CenterToParent();
            base.OnLoad(args);
        }
        protected override void WndProc(ref Message m) {
            base.WndProc(ref m);
            if(m.Msg==0x02E0 && layout!=null && layout.Count>0)
                ApplyDpi((int)m.WParam & 0xffff);
        }
        protected override void Dispose(bool disposing) {
            base.Dispose(disposing);
            if(disposing) {foreach(var f in scaledFonts.Values)f.Dispose();scaledFonts.Clear();}
        }
    }
}
