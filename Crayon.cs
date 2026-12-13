using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CodexPaw;

// The grain belongs to the drawing, not to the clock. Each articulated part
// carries the same local texture when it moves.
static class Crayon
{

    // Keep the supplied drawing intact. Local brushes pick up the grain of
    // each material, including the different stroke directions on the sleeves.
    private static readonly Bitmap Artwork = LoadArtwork();
    private static Bitmap LoadArtwork()
    {
        using var source = typeof(Crayon).Assembly.GetManifestResourceStream("Diana.Avatar")!;
        using var image = Image.FromStream(source);
        return new Bitmap(image);
    }

    private static TextureBrush Swatch(int x, int y, int w, int h, float scale)
    {
        var brush = new TextureBrush(Artwork, WrapMode.TileFlipXY, new Rectangle(x,y,w,h));
        brush.ScaleTransform(scale,scale);
        return brush;
    }

    public static readonly TextureBrush PortraitInk = new(Artwork);
    public static readonly TextureBrush Hair = Swatch(63,172,32,66,1);
    public static readonly TextureBrush Face = Swatch(164,110,48,76,.7f);
    public static readonly TextureBrush Blue = Swatch(29,321,77,68,.78f);
    public static readonly TextureBrush RightBlue = Swatch(306,305,51,44,.93f);
    public static readonly TextureBrush Denim = Swatch(144,266,43,53,.77f);
    public static readonly TextureBrush Mint = Swatch(314,10,68,85,.8f);
    public static readonly TextureBrush Outline = Wax(0x08080A,.15,0);
    public static readonly TextureBrush Honey = Wax(0xF8C63A,.24,-1);
    public static readonly TextureBrush Blush = Wax(0xFF9481,.3,1);
    public static readonly TextureBrush Paper = Wax(0xFFF9EB,.12,0);
    public static readonly TextureBrush Sky = Wax(0x8CB4FC,.33,1);
    private static TextureBrush Wax(int rgb, double gaps, int direction)
    {
        const int size = 256;
        using var tile = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var rng = new Random(rgb);
        var pixels = new int[size*size];
        var streaks = new double[size];
        for (int i=0; i<size; i++) streaks[i] = rng.NextDouble();
        var toothMap = new double[size/2,size/2];
        for(int y=0;y<size/2;y++)
        for(int x=0;x<size/2;x++) toothMap[x,y]=rng.NextDouble();
        for (int y=0; y<size; y++)
        for (int x=0; x<size; x++)
        {
            int band = (x - direction*y + (int)(4*Math.Sin(y*.075+x*.02))) & 255;
            double streak = direction == 0 ? .5 : streaks[band];
            double tooth = rng.NextDouble() + .72*(streak-.5) + .55*(toothMap[x/2,y/2]-.5);
            double mix = tooth < gaps ? .35+.65*rng.NextDouble() : Math.Max(0,.17*(1-tooth));
            if (rgb == 0x08080A) mix *= .78;
            int Channel(int value) => (int)(value + mix*(255-value));
            pixels[y*size+x] = unchecked((int)0xff000000) | (Channel(rgb>>16)<<16)
                | (Channel(rgb>>8 & 255)<<8) | Channel(rgb & 255);
        }
        var bits = tile.LockBits(new Rectangle(0,0,size,size), ImageLockMode.WriteOnly, tile.PixelFormat);
        Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);
        tile.UnlockBits(bits);
        var brush = new TextureBrush(tile,WrapMode.TileFlipXY);
        brush.ScaleTransform(.79f,.79f);
        return brush;
    }
}

sealed partial class Scene
{

    // Trace a tapered, slightly broken ribbon. Sampling by segment rather than
    // by frame keeps the same nicks and pressure changes as a joint moves.
    void Stroke(Brush pigment, float width, float[] c)
    {
        int steps = width < 2 ? 8 : 26;
        int segments = c.Length==4 ? 1 : (c.Length-2)/6;
        int count = steps*segments+1;
        var strip = new PointF[2*count];
        uint seed = (uint)(c.Length*313 + width*273);
        float Jitter()
        {
            seed = seed*1664525u + 1013904223u;
            return (seed >> 8) / 16777216f - .5f;
        }
        float drift = 0, pressure = 0;
        for(int k=0; k<count; k++)
        {
            int seg = Math.Min(k/steps, segments-1), i=seg*6;
            float t=(k-seg*steps)/(float)steps, u=1-t;
            PointF a=new(c[i],c[i+1]), b=new(c[i+2],c[i+3]);
            PointF d=c.Length==4 ? a : new(c[i+4],c[i+5]);
            PointF e=c.Length==4 ? b : new(c[i+6],c[i+7]);
            float x,y,dx,dy;
            if(c.Length==4)
            {
                dx=b.X-a.X; dy=b.Y-a.Y; x=a.X+t*dx; y=a.Y+t*dy;
            }
            else
            {
                x=u*u*u*a.X + 3*u*u*t*b.X + 3*u*t*t*d.X + t*t*t*e.X;
                y=u*u*u*a.Y + 3*u*u*t*b.Y + 3*u*t*t*d.Y + t*t*t*e.Y;
                dx=u*u*(b.X-a.X)+2*u*t*(d.X-b.X)+t*t*(e.X-d.X);
                dy=u*u*(b.Y-a.Y)+2*u*t*(d.Y-b.Y)+t*t*(e.Y-d.Y);
            }
            float length = MathF.Max(.001f, MathF.Sqrt(dx*dx+dy*dy));
            float nx=-dy/length, ny=dx/length;
            drift = drift*.77f+Jitter()*.42f;
            pressure = pressure*.85f+Jitter()*.2f;
            float offset=width*(drift+Jitter()*.28f);
            float radius=width*Math.Clamp(.47f+pressure+Jitter()*.39f,.15f,.87f);
            strip[k] = new(x+nx*(offset+radius),y+ny*(offset+radius));
            strip[strip.Length-1-k] = new(x+nx*(offset-radius),y+ny*(offset-radius));
        }
        g.FillPolygon(pigment,strip,FillMode.Winding);
        if (pigment != Crayon.Outline) return;
        using var dust = new Pen(Color.FromArgb(47,27,22,34), width*.52f) { LineJoin=LineJoin.Round };
        g.DrawPolygon(dust,strip);
    }

    void Line(Brush pigment, float w, params float[] coords) => Stroke(pigment,w,coords);

    void Patch(Brush pigment, float width, params float[] coords)
    {
        using GraphicsPath path = new();
        for (int i=2; i<coords.Length; i+=6)
            path.AddBezier(coords[i-2],coords[i-1],coords[i],coords[i+1],
                coords[i+2],coords[i+3],coords[i+4],coords[i+5]);
        path.CloseFigure();
        g.FillPath(pigment,path);
        if (width>0) Stroke(Crayon.Outline,width,coords);
    }
}
