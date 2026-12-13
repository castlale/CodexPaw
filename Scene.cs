using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace CodexPaw;

readonly record struct Pose(double Time, float GazeX, float GazeY, float Left, float Right,
    float Mouse, bool Click, bool Happy, bool Sleep, float Lift = 0, PointF Pointer = default,
    string? RangeHint = null, bool Typing = false)
{
    public PointF MouseCenter => new(271+19*Pointer.X,236+9.5f*Pointer.Y+(Click ? 3 : 0));
}

sealed partial class Scene(Graphics graphics)
{
    public const int Width = 320, Height = 282;
    private readonly Graphics g = graphics;
    public static string Label(Phase phase) => phase switch
    {
        Phase.Thinking => "思考中", Phase.Editing => "修改文件", Phase.Tool => "使用工具",
        Phase.Waiting => "等你回复", Phase.Compact => "整理上下文", Phase.Done => "已完成",
        Phase.Interrupted => "已中断", Phase.Error => "出错了", Phase.Offline => "未连接",
        _ => "待命"
    };

    void Badge(Display display, double t, string? rangeHint)
    {
        string label = Label(display.Phase);
        Brush accent = display.Phase switch
        {
            Phase.Waiting or Phase.Interrupted => Crayon.Honey,
            Phase.Error or Phase.Offline => Brushes.IndianRed,
            Phase.Idle => Crayon.Sky, _ => Crayon.Denim
        };
        if (display.Active > 1) label += " ×" + display.Active;
        if (rangeHint != null) label = rangeHint;
        using var font = new Font("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
        using var brand = new Font("Segoe UI", 16, FontStyle.Bold, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Color.FromArgb(29,32,43));
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        float w = 106 + g.MeasureString(label,font).Width;
        var state = g.Save();
        g.TranslateTransform((Width-w)/2,5);
        Patch(Crayon.Paper,2.2f, 11,3, w*.3f,0,w*.76f,4,w-9,1,
            w+4,2,w+3,33,w-6,36, w-23,39,75,35,54,38,
            50,43,46,45,40,46, 42,42,42,40,42,37,
            31,36,12,39,5,36, -2,31,-3,4,11,3);
        Line(Crayon.Mint,6,32,26,40,28,71,23,78,25);
        if (display.Active > 0)
        {
            for (int i=0; i<3; i++)
            {
                float h = 8 + 5*(float)Math.Sin(t*5 - i*1.6);
                float left = 13+i*5;
                Line(accent,3.3f,left-1,19+h/2,left+1,19-h/2);
            }
        }
        else g.FillEllipse(accent,13,14,10,10);
        g.DrawString(rangeHint == null ? "Codex" : "鼠标",rangeHint == null ? brand : font,
            ink,new PointF(54,19),center);
        g.DrawString(label,font,ink,new PointF(83+(w-90)/2,19),center);
        g.Restore(state);
    }

    public void Draw(Pose pose, Display display, bool badge)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var t = pose.Time;
        DrawDiana(pose, display.Phase);
        if (badge || pose.RangeHint != null) Badge(display, t, pose.RangeHint);
    }
}
