using System.Text.Json;

namespace CodexPaw;

static class Program
{
    public static readonly string Sessions = Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"), "sessions");

    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length == 2 && args[0] == "--check") return Checks.Run(args[1]);
        if (args.Length == 2 && args[0] == "--frames") { Checks.Animation(args[1]); return 0; }
        using var mutex = new Mutex(true, @"Local\CodexPaw.Desktop", out bool first);
        if (!first) return 0;
        using var pet = new Pet();
        Application.Run(pet);
        return 0;
    }
}

record Options(int? X = null, int? Y = null, int Zoom = 100, bool Input = true, bool Badge = true,
    MouseRange? Range = null, bool HoverHide = true)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexPaw", "settings.json");

    public static Options Load()
    {
        try { return JsonSerializer.Deserialize<Options>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

sealed class Pet : Form
{
    private readonly System.Windows.Forms.Timer frames = new() { Interval = 15 };
    private readonly NotifyIcon tray = new();
    private readonly Hover hover = new();
    private readonly ContextMenuStrip menu = new();
    private readonly ToolStripMenuItem statusLine = new() { Enabled = false };
    private readonly CodexMonitor monitor = new(Program.Sessions);
    private readonly CancellationTokenSource stop = new();
    private Options options = Options.Load();
    private Display status = new(Phase.Idle);
    private MouseCalibration? calibration;
    private string? rangeHint;
    private long hintUntil, nextDraw;
    private Point lastCursor, dragStart, windowStart;
    private bool dragging, rightPressed, moved, nextRight;
    private float gazeX, gazeY, mouse, lift;
    private long leftAt, rightAt, mouseAt, clickUntil, smileUntil, demoAt, doneAt, activeAt = Environment.TickCount64;
    private static readonly Phase[] Demo = [Phase.Thinking, Phase.Tool, Phase.Editing, Phase.Waiting, Phase.Done];

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x80 | 0x08000000; // layered tool window, never take typing focus
            if (hover.PassThrough) p.ExStyle |= 0x20; // WS_EX_TRANSPARENT
            return p;
        }
    }

    public Pet()
    {
        Text = "戴安娜 · CodexPaw";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        options = options with { Zoom = Math.Clamp(options.Zoom, 65, 150) };
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = options.X is int x && options.Y is int y ? new(x,y) : new(area.Right-300, area.Bottom-270);
        frames.Tick += (_,_) => Render();
        tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray.Text = Text;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_,_) => { if (Visible) Hide(); else Show(); };
        menu.Items.Add(statusLine);
        menu.Items.Add(new ToolStripSeparator());
        var hide = new ToolStripMenuItem("隐藏戴安娜", null, (_,_) => { if (Visible) Hide(); else Show(); });
        menu.Items.Add(hide);
        var avoid = new ToolStripMenuItem("鼠标靠近时隐藏（按住 Shift 操作）")
            { Checked = options.HoverHide, CheckOnClick = true };
        avoid.Click += (_,_) =>
        {
            options = options with { HoverHide = avoid.Checked };
            options.Save();
        };
        menu.Items.Add(avoid);
        var input = new ToolStripMenuItem("键鼠互动") { Checked = options.Input, CheckOnClick = true };
        input.Click += (_,_) =>
        {
            if (!Desktop.Keyboard(Handle, input.Checked)) input.Checked = false;
            if (!input.Checked) { calibration = null; rangeHint = null; }
            options = options with { Input = input.Checked };
            options.Save();
        };
        menu.Items.Add(input);
        var rangeMenu = new ToolStripMenuItem("鼠标范围");
        var auto = new ToolStripMenuItem("自动 · 整个屏幕", null, (_,_) => SetRange(null,"已恢复全屏范围"));
        var leftHalf = new ToolStripMenuItem("左半屏优先", null, (_,_) =>
            SetRange(MouseRange.LeftHalf(Screen.FromRectangle(Bounds).DeviceName),"左半屏优先"));
        var calibrate = new ToolStripMenuItem("校准常用区域 · 5 秒", null, (_,_) =>
        {
            Show();
            calibration = calibration == null ? new MouseCalibration(Environment.TickCount64) : null;
            rangeHint = null;
        });
        rangeMenu.DropDownItems.AddRange(new ToolStripItem[] { auto,leftHalf,calibrate });
        menu.Items.Add(rangeMenu);
        var badge = new ToolStripMenuItem("显示 Codex 状态") { Checked = options.Badge, CheckOnClick = true };
        badge.Click += (_,_) => { options = options with { Badge = badge.Checked }; options.Save(); };
        menu.Items.Add(badge);
        var zoom = new ToolStripMenuItem("大小");
        foreach (int percent in new[] { 65, 80, 100, 125, 150 })
        {
            var choice = new ToolStripMenuItem(percent+"%") { Checked = options.Zoom == percent };
            choice.Click += (_,_) =>
            {
                foreach (ToolStripMenuItem other in zoom.DropDownItems) other.Checked = other == choice;
                var anchor = new Point(Right,Bottom);
                options = options with { Zoom = percent };
                ResizePet();
                Location = new(anchor.X-Width,anchor.Y-Height);
                ClampAndSave();
            };
            zoom.DropDownItems.Add(choice);
        }
        menu.Items.Add(zoom);
        menu.Items.Add("演示状态 · 10 秒", null, (_,_) => { Show(); demoAt = Environment.TickCount64; });
        menu.Items.Add("回到主屏", null, (_,_) => { Show(); ResetPosition(); ClampAndSave(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_,_) => Close());
        menu.Opening += (_,_) =>
        {
            hide.Text = Visible ? "隐藏戴安娜" : "显示戴安娜";
            rangeMenu.Enabled = input.Checked;
            auto.Checked = options.Range == null;
            leftHalf.Checked = options.Range is {Left:0, Top:0, Right:.5f, Bottom:1};
            calibrate.Checked = !auto.Checked && !leftHalf.Checked;
            calibrate.Text = calibration == null ? "校准常用区域 · 5 秒" : "取消校准";
            statusLine.Text = "戴安娜设置   ·   Codex " + Scene.Label(status.Phase);
        };
        VisibleChanged += (_,_) =>
        {
            if (!Visible) calibration = null;
            frames.Enabled = Visible;
        };
        DpiChanged += (_,_) => BeginInvoke(() => { ResizePet(); ClampAndSave(); });
        Shown += (_,_) =>
        {
            ResizePet();
            if (options.X == null || !Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(Bounds))) ResetPosition();
            ClampAndSave();
            if (options.Input && !Desktop.Keyboard(Handle,true))
            {
                options = options with { Input = false };
                input.Checked = false;
            }
            tray.Visible = true;
            Render();
            _ = Track(stop.Token);
        };
    }

    private void SetRange(MouseRange? range, string message)
    {
        calibration = null;
        options = options with { Range = range };
        options.Save();
        rangeHint = message;
        hintUntil = Environment.TickCount64 + 2200;
    }

    private void ResizePet()
    {
        int width = (int)Math.Round(256 * options.Zoom / 100d * DeviceDpi / 96d);
        Size = new(width, (int)Math.Ceiling(width * Scene.Height / (double)Scene.Width));
    }

    private void ResetPosition()
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new(area.Right-Width-18, area.Bottom-Height-10);
    }

    private void ClampAndSave()
    {
        var area = Screen.FromRectangle(Bounds).WorkingArea;
        Location = new(Math.Clamp(Left,area.Left,Math.Max(area.Left,area.Right-Width)),
            Math.Clamp(Top,area.Top,Math.Max(area.Top,area.Bottom-Height)));
        options = options with { X = Left, Y = Top };
        options.Save();
    }

    private async Task Track(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var next = await Task.Run(()=>monitor.Poll(DateTimeOffset.UtcNow), token);
                if (token.IsCancellationRequested) break;
                if (next.Phase != status.Phase)
                {
                    if (next.Phase == Phase.Done) doneAt = Environment.TickCount64;
                    tray.Text = Text + " · " + Scene.Label(next.Phase);
                    activeAt = Environment.TickCount64;
                }
                status = next;
                await Task.Delay(850,token);
            }
        }
        catch (OperationCanceledException) { }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xff && Visible && options.Input && Desktop.IsKeyDown(m.LParam))
        {
            activeAt = Environment.TickCount64;
            nextRight = !nextRight;
            if (nextRight) rightAt = activeAt; else leftAt = activeAt;
            mouseAt = 0;
            nextDraw = 0;
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (options.HoverHide && !Desktop.ShiftHeld) return;
        if (e.Button == MouseButtons.Right) rightPressed = true;
        if (e.Button == MouseButtons.Left)
        {
            dragStart = Cursor.Position;
            windowStart = Location;
            Capture = dragging = true;
            moved = false;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging)
        {
            var delta = Cursor.Position - (Size)dragStart;
            if (Math.Abs(delta.X)+Math.Abs(delta.Y) > 4) moved = true;
            if (moved) Location = windowStart + (Size)delta;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right && rightPressed)
        {
            rightPressed = false;
            menu.Show(Cursor.Position);
        }
        if (e.Button == MouseButtons.Left && dragging)
        {
            Capture = dragging = false;
            if (!moved) smileUntil = Environment.TickCount64 + 1300;
            ClampAndSave();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) dragging = rightPressed = false;
        base.OnMouseCaptureChanged(e);
    }

    internal bool UpdateHover(long now, Point p, bool shift)
    {
        // Keep the timer running at zero alpha: Shift must work with a stationary mouse.
        bool previousPass = hover.PassThrough;
        byte previousOpacity = hover.Opacity;
        hover.Update(now,p,Bounds,DeviceDpi,options.HoverHide,shift,
            dragging || rightPressed,menu.Visible,calibration != null);
        if (previousPass != hover.PassThrough) UpdateStyles();
        return hover.Opacity != previousOpacity;
    }

    private void Render()
    {
        long now = Environment.TickCount64;
        var p = Cursor.Position;
        bool fading = UpdateHover(now,p,Desktop.ShiftHeld);
        if (!fading && hover.Opacity == 0) return;
        if (options.Input && MouseButtons != MouseButtons.None) clickUntil = now + 130;
        bool click = options.Input && now < clickUntil;
        bool moving = options.Input && (p != lastCursor || click);
        if (moving) mouseAt = activeAt = now;
        // Poll cheaply even while asleep, but only repaint immediately on input.
        if (!fading && !moving && now < nextDraw) return;
        lastCursor = p;
        PointF pointer = default;
        if (options.Input)
        {
            var screen = Screen.FromPoint(p);
            var relative = MouseRange.Relative(p,screen.Bounds);
            if (calibration != null)
            {
                rangeHint = calibration.Sample(now,screen.DeviceName,relative);
                if (rangeHint == null)
                {
                    var range = calibration.Result();
                    if (range == null) SetRange(options.Range,"移动太小，保留原设置");
                    else SetRange(range,"校准完成");
                }
            }
            pointer = MouseRange.Map(relative,screen.DeviceName,options.Range);
        }
        if (calibration == null && now >= hintUntil) rangeHint = null;
        gazeX += (pointer.X-gazeX)*.48f;
        gazeY += (pointer.Y-gazeY)*.48f;
        mouse += ((options.Input && now-mouseAt < 600 ? 1 : 0)-mouse)*.58f;
        var shown = status;
        bool demo = demoAt != 0 && now-demoAt < 10000;
        if (demo)
        {
            var phase = Demo[(now-demoAt)/2000];
            shown = new(phase,phase == Phase.Done ? 0 : 1);
        }
        bool celebrating = now < smileUntil || (shown.Phase == Phase.Done &&
            (demo || now - doneAt < 2200) && now - Math.Max(leftAt, rightAt) > 200);
        lift += ((celebrating ? 1f : 0f) - lift) * .28f;
        bool coding = shown.Phase is Phase.Tool or Phase.Editing;
        float Tap(long at) => Math.Clamp((165-(now-at))/115f,0,1);
        float l = Tap(leftAt), r = Tap(rightAt);
        if (coding && now-activeAt>650)
        {
            float beat = (float)Math.Sin(now*.021);
            l = Math.Max(0,beat); r = Math.Max(0,-beat);
        }
        bool idle = shown.Phase == Phase.Idle && now-activeAt>45000;
        nextDraw = now + (now-activeAt < 1100 || coding || lift>.01f ? 25 : idle ? 150 : 66);
        var pose = new Pose(now/1000d, gazeX,gazeY,l,r,mouse,click,
            celebrating, idle, lift, pointer, rangeHint,
            options.Input && now-Math.Max(leftAt,rightAt)<700);
        using var image = Desktop.Frame(Width,pose,shown,options.Badge || demo);
        Desktop.Paint(Handle,image,Location,hover.Opacity);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        stop.Cancel();
        frames.Dispose();
        if (options.Input) Desktop.Keyboard(Handle,false);
        tray.Visible = false;
        tray.Icon?.Dispose();
        tray.Dispose();
        menu.Dispose();
        stop.Dispose();
        base.OnFormClosed(e);
    }
}
