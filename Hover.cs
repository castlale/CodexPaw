namespace CodexPaw;

sealed class Hover
{
    private bool avoiding;
    private byte startOpacity = 255;
    private long transitionAt;
    public byte Opacity { get; private set; } = 255;
    public bool PassThrough { get; private set; } = true;

    public void Update(long now, Point cursor, Rectangle bounds, int dpi, bool enabled,
        bool shift, bool pressed, bool menuOpen, bool calibrating)
    {
        // A drag owns the pointer until button-up. The menu owns its own input.
        PassThrough = enabled && !shift && !pressed;
        if (!PassThrough || menuOpen || calibrating)
        {
            avoiding = false;
            Opacity = startOpacity = 255;
            return;
        }

        // Leave a wider margin on the way out so a jittery cursor can't toggle visibility.
        int margin = (avoiding ? 16 : 8)*dpi/96;
        bool near = Rectangle.Inflate(bounds,margin,margin).Contains(cursor);
        if (near != avoiding)
        {
            avoiding = near;
            startOpacity = Opacity;
            transitionAt = now;
        }
        int target = avoiding ? 0 : 255;
        if (Opacity == target) return;
        double duration = (avoiding ? 140 : 180)*Math.Abs(target-startOpacity)/255d;
        double t = Math.Clamp((now-transitionAt)/duration,0,1);
        Opacity = (byte)Math.Round(startOpacity+(target-startOpacity)*t*t*(3-2*t));
    }
}
