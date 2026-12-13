using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CodexPaw;

static class Desktop
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Device
    {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Target;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Blend
    {
        public byte Operation, Flags, Opacity, AlphaFormat;
    }
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct KeyboardPacket
    {
        public uint Type, Size;
        public IntPtr Device, Param;
        private ushort scan;
        public ushort Flags;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    public static bool ShiftHeld => GetAsyncKeyState((int)Keys.ShiftKey) < 0;

    [DllImport("user32.dll")]
    private static extern bool RegisterRawInputDevices(ref Device device, uint count, uint size);
    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr input, uint command, out KeyboardPacket data, ref uint size, uint header);
    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point position,
        ref Size dimensions, IntPtr src, ref Point origin, uint color, ref Blend blend, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);

    public static bool Keyboard(IntPtr window, bool enable)
    {
        Device keyboard = new() { Page = 1, Usage = 6, Flags = enable ? 0x100u : 1u,
            Target = enable ? window : IntPtr.Zero };
        return RegisterRawInputDevices(ref keyboard, 1, (uint)Marshal.SizeOf<Device>());
    }

    public static bool IsKeyDown(IntPtr input)
    {
        // Read only device type and RI_KEY_BREAK. No key mapping or character conversion.
        uint header = (uint)(8 + 2*IntPtr.Size), size = 64;
        var count = GetRawInputData(input, 0x10000003, out var packet, ref size, header);
        const uint KeyboardType = 1;
        return count != uint.MaxValue && count >= header+4 && packet.Type==KeyboardType && (packet.Flags & 1)==0;
    }

    public static bool Paint(IntPtr window, Bitmap image, Point position, byte opacity = 255)
    {
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var bitmap = image.GetHbitmap(Color.FromArgb(0));
        var old = SelectObject(dc, bitmap);
        try
        {
            Point origin = default;
            var size = image.Size;
            Blend blend = new() { Opacity = opacity, AlphaFormat = 1 };
            return UpdateLayeredWindow(window, IntPtr.Zero, ref position, ref size, dc, ref origin, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(dc, old);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    public static Bitmap Frame(int width, Pose pose, Display status, bool badge = true)
    {
        float scale = width / (float)Scene.Width;
        var image = new Bitmap(width, (int)Math.Ceiling(Scene.Height*scale), PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(image);
        graphics.ScaleTransform(scale,scale);
        new Scene(graphics).Draw(pose, status, badge);
        return image;
    }
}
