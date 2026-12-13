using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace CodexPaw;

static class Checks
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int WindowStyle(IntPtr hwnd, int index);

    private static void CheckHover(Pet window, Bitmap frame, List<string> result)
    {
        var h = new Hover();
        var bounds = new Rectangle(100,100,320,282);
        void Step(int ms, int x, bool shift=false, bool pressed=false, bool menu=false,
            bool calibrating=false, bool enabled=true) =>
            h.Update(ms,new Point(x,200),bounds,96,enabled,shift,pressed,menu,calibrating);
        void Expect(int opacity, bool pass, string action)
        {
            if (h.Opacity!=opacity || h.PassThrough!=pass) throw new Exception("Hover failed: "+action);
        }
        Step(0,20);
        Expect(255,true,"default click through");
        Step(10,94);
        Step(80,94);
        Expect(128,true,"fade out");
        Step(150,94);
        Step(180,88);
        Expect(0,true,"edge hysteresis");
        Step(190,88,true);
        Expect(255,false,"stationary Shift");
        Step(200,160,pressed:true);
        Expect(255,false,"button capture after Shift release");
        Step(210,160,menu:true);
        Expect(255,true,"menu");
        Step(220,160);
        Step(370,160);
        Expect(0,true,"resume after menu");
        Step(380,20);
        Step(560,20);
        Expect(255,true,"restore after leaving");
        Step(570,200,enabled:false);
        Expect(255,false,"opt out");
        Step(580,200,calibrating:true);
        Expect(255,true,"calibration remains readable");
        if (!JsonSerializer.Deserialize<Options>("{\"Zoom\":125}")!.HoverHide)
            throw new Exception("Existing settings must enable hover by default");
        result.Add("OK  Hover fade, edge, Shift, capture, menu, opt-out, calibration, migration");

        // Exercise the actual layered window without moving the system cursor or sending keys.
        var handle = window.Handle;
        bool enabled = Options.Load().HoverHide;
        foreach (bool shift in new[]{false,true,false})
        {
            window.UpdateHover(0,window.Location,shift);
            window.UpdateHover(300,window.Location,shift);
            int style = WindowStyle(handle,-20);
            bool pass = !shift && enabled;
            if (window.Handle!=handle || ((style & 0x20)!=0)!=pass || (style&0x80000)==0 ||
                !Desktop.Paint(handle,frame,window.Location,pass ? (byte)0 : (byte)255))
                throw new Exception($"Window hit testing failed: shift={shift} style={style:X}");
        }
        result.Add("OK  Native layered window click-through -> interactive -> click-through");
    }

    public static void Animation(string output)
    {
        Directory.CreateDirectory(output);
        for (int i = 0; i < 144; i++)
        {
            float t = i / 20f;
            float Ramp(float start) => Math.Clamp((t-start)*3.5f,0,1);
            var phase = t switch
            {
                < 1.9f => Phase.Thinking, < 4.1f => Phase.Editing, < 5.1f => Phase.Waiting,
                < 6.85f => Phase.Done, _ => Phase.Idle
            };
            float reach = Ramp(.3f)-Ramp(1.6f);
            float beat = phase == Phase.Editing ? (float)Math.Sin(t*19) : 0;
            float lift = Ramp(5.1f)-Ramp(6.55f);
            var pointer = new PointF((float)Math.Sin(t*4)*reach, -(float)Math.Cos(t*4)*reach);
            Pose pose = new(t+.6, pointer.X,pointer.Y,
                Math.Max(0,beat), Math.Max(0,-beat), reach, t>1 && t<1.3f,lift>.5f,false,lift,pointer);
            using var frame = Desktop.Frame(320,pose,new(phase, t < 5.1f ? 1 : 0));
            frame.Save(Path.Combine(output,$"{i:000}.png"),ImageFormat.Png);
        }
    }

    private static void CheckPointer(string output, List<string> result)
    {
        var main = new Rectangle(0,0,2560,1440);
        var other = new Rectangle(-1920,-100,1920,1080);
        var left = MouseRange.LeftHalf("A");
        PointF At(int x, int y, MouseRange? range = null) =>
            MouseRange.Map(MouseRange.Relative(new Point(x,y),main),"A",range);
        if (At(0,0)!=new PointF(-1,-1) || At(2559,1439)!=new PointF(1,1)
            || Math.Abs(At(1280,720).X)>.001 || At(1279,720,left).X < .79f)
            throw new Exception("Unexpected pointer range");
        foreach (var range in new MouseRange?[] { null,left })
            for(int x=1;x<main.Width;x++)
                if (At(x,100,range).X<=At(x-1,100,range).X)
                    throw new Exception($"Horizontal dead zone at {x}");
        if (MouseRange.Map(MouseRange.Relative(new(-1920,-100),other),"B",left)!=new PointF(-1,-1)
            || MouseRange.Map(MouseRange.Relative(new(-1,979),other),"B",left)!=new PointF(1,1)
            || Math.Abs(MouseRange.Map(MouseRange.Relative(new(-960,440),other),"B",left).X)>.001f)
            throw new Exception("Monitor origin or range isolation failed");
        var calibration = new MouseCalibration(0);
        calibration.Sample(1500,"B",new(1,1));
        calibration.Sample(2000,"A",new(.05f,.5f));
        calibration.Sample(3200,"B",new(.95f,.05f));
        calibration.Sample(6999,"A",new(.45f,.51f));
        var selected = calibration.Result();
        if (calibration.Sample(7000,"A",new(1,1))!=null
            || selected!=new MouseRange("A",.05f,0,.45f,1)
            || JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(new Options(Range:selected)))?.Range!=selected
            || new MouseCalibration(0).Result()!=null)
            throw new Exception("Calibration sampling or persistence failed");
        var vertical = new MouseRange("A",0,.1f,1,.6f);
        for(int y=1;y<main.Height;y++)
            if (At(100,y,vertical).Y<=At(100,y-1,vertical).Y)
                throw new Exception($"Vertical dead zone at {y}");
        foreach (int x in new[]{ -1,1 })
        foreach (int y in new[]{ -1,1 })
        {
            var edge=new Pose(1,x,y,0,0,1,true,false,false,0,new PointF(x,y),"沿常用范围移动  5");
            using var frame=Desktop.Frame(320,edge,new(Phase.Thinking,1),false);
            for (int i=0;i<frame.Height;i++)
                if (frame.GetPixel(frame.Width-1,i).A!=0) throw new Exception("Right edge clipped");
            for (int i=0;i<frame.Width;i++)
                if (frame.GetPixel(i,frame.Height-1).A!=0) throw new Exception("Bottom edge clipped");
            if(x==1 && y==1) frame.Save(Path.Combine(output,"calibrating.png"),ImageFormat.Png);
        }
        result.Add("OK  Full width, left priority, negative monitor, timed calibration and settings");
        using var sheet = new Bitmap(960,564);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(239,244,240));
        for(int row=0;row<2;row++)
        for(int col=0;col<3;col++)
        {
            var pointer=At(col*640,720,row==0?null:left);
            var pose=new Pose(1,pointer.X,pointer.Y,0,0,1,false,false,false,0,pointer,
                row==0?"自动 · 全屏":"左半屏优先");
            using var frame=Desktop.Frame(320,pose,new(Phase.Idle));
            g.DrawImageUnscaled(frame,col*320,row*282);
            result.Add($"Mode {row}, screen X {col*640}, mouse X {pose.MouseCenter.X:F2}");
        }
        sheet.Save(Path.Combine(output,"pointer.png"),ImageFormat.Png);
    }

    public static int Run(string output)
    {
        Directory.CreateDirectory(output);
        var result = new List<string>();
        string dir = Path.Combine(output, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var first = Path.Combine(dir,"rollout-first.jsonl");
        var second = Path.Combine(dir,"rollout-second.jsonl");
        try
        {
            CheckPointer(output,result);
            var start = DateTimeOffset.UtcNow;
            var monitor = new CodexMonitor(dir);
            void Add(string file, int sec, string type, string kind="event_msg", string? name=null)
            {
                File.AppendAllText(file,JsonSerializer.Serialize(new { timestamp=start.AddSeconds(sec),
                    type=kind, payload=new { type, name } }) + "\n");
            }
            void Expect(int sec, Phase phase, int count=0)
            {
                var actual = monitor.Poll(start.AddSeconds(sec));
                if (actual != new Display(phase,count)) throw new Exception($"Expected {phase} ×{count}, got {actual}");
                result.Add($"OK  {actual}");
            }
            File.WriteAllText(first,"invalid\n");
            File.WriteAllText(second,"");
            Expect(0, Phase.Idle);
            Add(first,1,"task_started");
            Expect(1,Phase.Thinking,1);
            Add(first,2,"custom_tool_call","response_item","exec");
            Expect(2,Phase.Tool,1);
            Add(second,3,"custom_tool_call","response_item","apply_patch");
            Expect(3,Phase.Editing,2);
            Add(first,4,"function_call","response_item","request_user_input");
            Expect(4,Phase.Waiting,2);
            Add(first,5,"task_complete");
            Expect(5,Phase.Editing,1);
            File.AppendAllText(second,"{\"timestamp\":\""+start.AddSeconds(6).ToString("O")+"\",");
            Expect(6,Phase.Editing,1);
            File.AppendAllText(second,"\"type\":\"event_msg\",\"payload\":{\"type\":\"task_complete\"}}\n");
            Expect(7,Phase.Done);
            Expect(20,Phase.Idle);
            Add(first,21,"turn_aborted");
            Expect(21,Phase.Interrupted);
            Add(first,22,"error");
            Expect(22,Phase.Error);
            Add(first,23,"task_started");
            Expect(630,Phase.Idle);
            var current = new CodexMonitor(Program.Sessions).Poll(DateTimeOffset.UtcNow);
            result.Add("Local Codex: " + current);
            Pose still = new(1,0,0,0,0,0,false,false,false);
            using (var expressions = new Bitmap(960,564))
            using (var canvas = Graphics.FromImage(expressions))
            {
                canvas.Clear(Color.FromArgb(239,244,240));
                Phase[] states = [Phase.Idle,Phase.Thinking,Phase.Editing,Phase.Waiting,Phase.Error,Phase.Done];
                for (int i=0; i<states.Length; i++)
                {
                    var pose = states[i] switch
                    {
                        Phase.Done => still with { Happy=true, Lift=1 },
                        Phase.Editing => still with { Left=1 },
                        _ => still
                    };
                    using var frame=Desktop.Frame(320,pose,new(states[i]));
                    canvas.DrawImageUnscaled(frame,i%3*320,i/3*282);
                }
                expressions.Save(Path.Combine(output,"expressions.png"),ImageFormat.Png);
            }
            using var sheet = new Bitmap(1080,340);
            using var g = Graphics.FromImage(sheet);
            g.Clear(Color.FromArgb(238,235,228));
            void Sample(int x, Pose pose, Display status)
            {
                using var frame = Desktop.Frame(320,pose,status);
                g.DrawImageUnscaled(frame,x,28);
                if (frame.GetPixel(0,0).A!=0 || frame.GetPixel(146,158).A!=255)
                    throw new Exception("Incorrect alpha");
            }
            Sample(20,still with { GazeX=-.6f, Mouse=1, Click=true, Pointer=new(-.6f,0) },new(Phase.Thinking,1));
            Sample(380,still with { Left=1, Right=.2f, GazeX=.55f, GazeY=.6f },new(Phase.Editing,2));
            Sample(740,still with { Happy=true, Lift=1 },new(Phase.Done));
            sheet.Save(Path.Combine(output,"preview.png"),ImageFormat.Png);
            using var actual = Desktop.Frame(256,still,new(Phase.Idle));
            actual.Save(Path.Combine(output,"desktop-size.png"),ImageFormat.Png);
            using var waiting = Desktop.Frame(640,still,new(Phase.Waiting,1));
            waiting.Save(Path.Combine(output,"waiting.png"),ImageFormat.Png);
            using var big = Desktop.Frame(640,still,new(Phase.Idle));
            big.Save(Path.Combine(output,"idle.png"),ImageFormat.Png);
            using var icon = new Bitmap(64,64);
            using (var ig = Graphics.FromImage(icon))
            {
                ig.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                ig.DrawImage(big,new Rectangle(0,0,64,64),new Rectangle(143,99,350,350),GraphicsUnit.Pixel);
            }
            var hIcon = icon.GetHicon();
            using (var file = File.Create(Path.Combine(output,"paw.ico")))
            using (var ico = Icon.FromHandle(hIcon)) ico.Save(file);
            Desktop.DestroyIcon(hIcon);
            using var window = new Pet();
            if (!Desktop.Paint(window.Handle, big, new Point(-2000,-2000)))
                throw new Exception("UpdateLayeredWindow failed");
            CheckHover(window,big,result);
            result.Add("OK  Win32 layered window");
            if (!Desktop.Keyboard(window.Handle,true) || !Desktop.Keyboard(window.Handle,false))
                throw new Exception("Raw Input registration failed");
            result.Add("OK  Keyboard registration + deregistration, alpha and preview");
            return 0;
        }
        catch (Exception e) { result.Add(e.ToString()); return 1; }
        finally
        {
            File.WriteAllLines(Path.Combine(output,"check.log"),result);
            File.Delete(first);
            File.Delete(second);
            Directory.Delete(dir);
        }
    }
}
