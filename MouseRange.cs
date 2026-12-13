namespace CodexPaw;

// Bounds are fractions of the cursor's monitor, independent of pet location, zoom and DPI.
record MouseRange(string Device, float Left, float Top, float Right, float Bottom)
{
    public static MouseRange LeftHalf(string device) => new(device,0,0,.5f,1);

    public static PointF Relative(Point cursor, Rectangle screen) => new(
        Math.Clamp((cursor.X-screen.Left)/(float)Math.Max(1,screen.Width-1),0,1),
        Math.Clamp((cursor.Y-screen.Top)/(float)Math.Max(1,screen.Height-1),0,1));

    public static PointF Map(PointF point, string device, MouseRange? range)
    {
        if (range == null || range.Device != device)
            return new(2*point.X-1,2*point.Y-1);
        return new(Axis(point.X,range.Left,range.Right), Axis(point.Y,range.Top,range.Bottom));
    }

    private static float Axis(float value, float low, float high)
    {
        if (low < 0 || high > 1 || high-low < .1f) return 2*value-1;
        // Reserve some travel beyond the preferred area so there is no second dead zone.
        float local = Math.Clamp((value-low)/(high-low),0,1);
        return 2*(.8f*local + .2f*value)-1;
    }
}

sealed class MouseCalibration(long start)
{
    public const int Prepare = 2000, Duration = 5000;
    private string? device;
    private float left=1, top=1, right=0, bottom=0;

    public string? Sample(long now, string screen, PointF p)
    {
        long elapsed = now - start - Prepare;
        if (elapsed < 0) return $"移到常用区域  {1+(-elapsed-1)/1000}";
        if (elapsed >= Duration) return null;
        device ??= screen;
        if (screen == device)
        {
            left = Math.Min(left,p.X);
            right = Math.Max(right,p.X);
            top = Math.Min(top,p.Y);
            bottom = Math.Max(bottom,p.Y);
        }
        return $"沿常用范围移动  {1+(Duration-elapsed-1)/1000}";
    }

    public MouseRange? Result()
    {
        if (device is null || (right-left < .1f && bottom-top < .1f)) return null;
        // A horizontal sweep must not amplify incidental vertical jitter.
        return new MouseRange(device, right-left >= .1f ? left : 0, bottom-top >= .1f ? top : 0,
            right-left >= .1f ? right : 1, bottom-top >= .1f ? bottom : 1);
    }
}
