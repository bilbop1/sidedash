// Hidden launcher. Only an explicit Menu command creates a visible window.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Web.Script.Serialization;

class DeskTranscript : Form
{
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    public class Config { public string pythonw { get; set; } }
    public class Status { public string state { get; set; } public int seconds { get; set; } public double updated { get; set; } public string notice { get; set; } }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static Status Read()
    {
        try {
            string file = Path.Combine(Root, "status.json");
            if (new FileInfo(file).Length <= 8192) {
                Status s = Json.Deserialize<Status>(File.ReadAllText(file));
                double age = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000.0 - s.updated;
                if (age >= -1 && age < 8) return s;
            }
        } catch { }
        return new Status {state="off"};
    }
    static bool Active(Status s) {
        return s.state=="ready" || s.state=="buffering" || s.state=="copying" || s.state=="error" || s.state=="paused";
    }
    static int Run(string command)
    {
        if (command != "resume" && command != "start" && command != "stop" && command != "copy 2" &&
            command != "copy 3" && command != "copy 4" && command != "copy 5") return 2;
        Config cfg = Json.Deserialize<Config>(File.ReadAllText(Path.Combine(Root,"local.json")));
        if (!Path.IsPathRooted(cfg.pythonw) || !File.Exists(cfg.pythonw) ||
            !String.Equals(Path.GetFileName(cfg.pythonw),"pythonw.exe",StringComparison.OrdinalIgnoreCase))
            return 4;
        var start = new ProcessStartInfo(cfg.pythonw, "-B -E desk_worker.py " + command) {
            UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=Root,
            WindowStyle=ProcessWindowStyle.Hidden
        };
        using (var p = Process.Start(start)) {
            if (p == null) return 5;
            if (command != "start" && command != "resume") return p.WaitForExit(4000) ? p.ExitCode : 6;
            // Only the controller gets a tray icon. Resume is opt-in.
            using (var icon = new NotifyIcon()) {
                icon.Icon=SystemIcons.Information;
                icon.Text="Transcript | Starting mic + PC audio";
                icon.MouseClick += (sender,e) => { if (Application.OpenForms.Count == 0) new DeskTranscript().Show(); };
                icon.Visible=true;
                try {
                    int ticks = 0;
                    while (!p.WaitForExit(Application.OpenForms.Count == 0 ? 200 : 24)) {
                        Application.DoEvents();
                        if (unchecked(Environment.TickCount-ticks) < 950 && ticks != 0) continue;
                        ticks = Environment.TickCount;
                        Status s = Read();
                        string label = "Mic + PC | " + s.state + " | " + s.seconds + "s | Click for controls";
                        if (icon.Text != label) icon.Text=label;
                    }
                    return p.ExitCode;
                } finally { icon.Visible=false; }
            }
        }
    }

    readonly Rectangle[] areas = {
        new Rectangle(126,55,78,58), new Rectangle(211,124,78,58),
        new Rectangle(126,193,78,58), new Rectangle(41,124,78,58),
        new Rectangle(38,285,254,38), new Rectangle(282,7,40,36)
    };
    readonly Timer timer=new Timer { Interval=600 };
    readonly long opened=Stopwatch.GetTimestamp();
    Status data=Read();
    int hover=-1;

    DeskTranscript()
    {
        Text="Transcript"; FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
        DoubleBuffered=true; TopMost=true; AutoScaleMode=AutoScaleMode.None;
        BackColor=Color.FromArgb(18,24,39);
        ClientSize=new Size(330,346); StartPosition=FormStartPosition.Manual;
        var pt=Cursor.Position;
        var wa=Screen.FromPoint(pt).WorkingArea;
        Location=new Point(Math.Max(wa.Left,Math.Min(wa.Right-Width,pt.X-165)),
                           Math.Max(wa.Top,Math.Min(wa.Bottom-Height,pt.Y-153)));
        timer.Tick += (a,b) => {
            if ((Stopwatch.GetTimestamp()-opened)/Stopwatch.Frequency >= 20) { Close(); return; }
            data=Read(); Invalidate();
        };
        timer.Start();
        FormClosed += (a,b) => timer.Dispose();
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var cp=base.CreateParams; cp.ExStyle|=0x08000080; return cp; }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg==0x21) { m.Result=(IntPtr)3; return; }
        base.WndProc(ref m);
    }
    bool Allowed(int i) {
        return i==5 || (i==4 && (Active(data)||data.state=="off")) ||
               (i>=0 && i<4 && data.state=="ready" && data.seconds>=(i+2)*60);
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        int i=Array.FindIndex(areas, r=>r.Contains(e.Location));
        if (i!=hover) { hover=i; Cursor=i>=0 && Allowed(i)?Cursors.Hand:Cursors.Default; Invalidate(); }
    }
    protected override void OnMouseClick(MouseEventArgs e) {
        if (e.Button!=MouseButtons.Left) { Close(); return; }
        int i=Array.FindIndex(areas, r=>r.Contains(e.Location));
        if (i==5) { Close(); return; }
        if (i<0 || !Allowed(i)) return;
        string command=i==4 ? (Active(data)?"stop":"start") : "copy "+(i+2);
        // Do not convert a Stop click into Start if state changed under the cursor.
        if (Active(Read())!=Active(data)) { Close(); return; }
        Close();
        var launch=new ProcessStartInfo(Application.ExecutablePath,command) {
            WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
        };
        using(var p=Process.Start(launch)) {}
    }
    void Label(Graphics g,string text,Rectangle r,int px,Color color) {
        using(var font=new Font("Segoe UI",px,FontStyle.Bold,GraphicsUnit.Pixel))
            TextRenderer.DrawText(g,text,font,r,color,TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
        var cyan=Color.FromArgb(84,232,218); var pink=Color.FromArgb(255,151,189);
        var dim=Color.FromArgb(142,158,178);
        Label(g,"COPY TRANSCRIPT",new Rectangle(20,10,290,30),15,Color.White);
        using(var pen=new Pen(Color.FromArgb(51,70,92),2)) g.DrawEllipse(pen,80,82,170,143);
        for(int i=0;i<6;i++) {
            bool live=Allowed(i);
            var color=i==4 && Active(data)?pink:cyan;
            using(var brush=new SolidBrush(hover==i && live ? Color.FromArgb(54,73,93):Color.FromArgb(29,40,59))) {
                if (i<4) g.FillEllipse(brush,areas[i]); else g.FillRectangle(brush,areas[i]);
            }
            var title=i<4?(i+2)+" min":i==5?"X":Active(data)?"Stop and clear audio":"Start mic + PC audio";
            Label(g,title,areas[i],15,live?color:dim);
        }
        Label(g,Active(data) ? (data.state=="copying"?"Working":data.seconds+"s"):"Off",
              new Rectangle(120,123,90,60),16,Active(data)?pink:dim);
        Label(g,!String.IsNullOrEmpty(data.notice)?data.notice:Active(data)?"Mic + PC audio in memory":"Start only with everyone\x27s consent",
              new Rectangle(4,253,322,25),13,Color.White);
        Label(g,"5 min in RAM   /   Copied text stays in Win+V",new Rectangle(2,322,326,23),11,dim);
    }
    [STAThread] static int Main(string[] args) {
        try {
            if (args.Length==1 && args[0]=="menu") {
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.Run(new DeskTranscript());
                return 0;
            }
            if (args.Length == 1 && args[0]=="resume" && !File.Exists(Path.Combine(Root, "enabled"))) return 0;
            return Run(String.Join(" ",args));
        } catch { return 1; }
    }
}
