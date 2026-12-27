// File:    ScreenCapture.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Runtime.InteropServices;

namespace MasterSafe.App.Services;

/// <summary>The screen's pixels, 4 bytes each in blue, green, red, alpha order, top row first.</summary>
public sealed record ScreenPixels(byte[] Bgra, int Width, int Height);

/// <summary>
/// Reads the whole screen (every monitor) into memory, only to look for a QR code on it: nothing is saved, and the pixels
/// are wiped once read. Windows through GDI, Linux through X11. On Wayland apps may not read the screen; there the
/// person takes a screenshot and pastes it instead.
/// </summary>
public static class ScreenCapture
{
    /// <summary>Most pixels read (four 4K screens).</summary>
    public const long MaxPixels = 4L * 3840 * 2160;

    /// <summary>Null when the screen can be read here, else why not.</summary>
    public static string? WhyNot
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return null;
            }

            if (!OperatingSystem.IsLinux())
            {
                return "Reading the screen is not available on this system. Take a screenshot and paste it instead.";
            }

            return string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase)
                   || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
                ? "On Wayland, apps may not read the screen. Take a screenshot (Print Screen), then choose Paste a QR image."
                : null;
        }
    }

    /// <summary>Reads the screen, or returns null when it cannot.</summary>
    public static ScreenPixels? Capture()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return CaptureWindows();
            }

            return WhyNot is null ? CaptureX11() : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException or OutOfMemoryException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ Windows (GDI)

    private static ScreenPixels? CaptureWindows()
    {
        var left = GetSystemMetrics(76);
        var top = GetSystemMetrics(77);
        var width = GetSystemMetrics(78);
        var height = GetSystemMetrics(79);
        if (width <= 0 || height <= 0 || (long)width * height > MaxPixels)
        {
            return null;
        }

        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        var old = SelectObject(memory, bitmap);
        try
        {
            if (!BitBlt(memory, 0, 0, width, height, screen, left, top, 0x00CC0020 | 0x40000000))
            {
                return null;
            }

            var info = new BitmapInfoHeader
            {
                Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                Width = width,
                Height = -height, // top row first
                Planes = 1,
                BitCount = 32,
            };
            var pixels = new byte[width * height * 4];
            SelectObject(memory, old);
            return GetDIBits(memory, bitmap, 0, (uint)height, pixels, ref info, 0) == height ? new ScreenPixels(pixels, width, height) : null;
        }
        finally
        {
            SelectObject(memory, old);
            DeleteObject(bitmap);
            DeleteDC(memory);
            _ = ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;

        // GetDIBits writes a colour table after the header for some formats; 32-bit RGB has none, the room is spare.
        public uint Spare0;
        public uint Spare1;
        public uint Spare2;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr gdiObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(IntPtr dc);

    // ------------------------------------------------------------------ Linux (X11)

    private static ScreenPixels? CaptureX11()
    {
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var root = XDefaultRootWindow(display);
            if (XGetWindowAttributes(display, root, out var attributes) == 0
                || attributes.Width <= 0 || attributes.Height <= 0 || (long)attributes.Width * attributes.Height > MaxPixels)
            {
                return null;
            }

            var image = XGetImage(display, root, 0, 0, (uint)attributes.Width, (uint)attributes.Height, nuint.MaxValue, 2 /* ZPixmap */);
            if (image == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var header = Marshal.PtrToStructure<XImage>(image);
                if (header.BitsPerPixel != 32 || header.Data == IntPtr.Zero)
                {
                    return null;
                }

                // 32-bit TrueColor on a little-endian computer is blue, green, red, unused: the same order as Windows.
                var width = header.Width;
                var height = header.Height;
                var pixels = new byte[width * height * 4];
                for (var y = 0; y < height; y++)
                {
                    Marshal.Copy(header.Data + (y * header.BytesPerLine), pixels, y * width * 4, width * 4);
                }

                return new ScreenPixels(pixels, width, height);
            }
            finally
            {
                // XDestroyImage is a macro: it calls the image's own destroy function.
                var destroy = Marshal.PtrToStructure<XImage>(image).DestroyImage;
                if (destroy != IntPtr.Zero)
                {
                    Marshal.GetDelegateForFunctionPointer<DestroyImageFunction>(destroy)(image);
                }
            }
        }
        finally
        {
            _ = XCloseDisplay(display);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DestroyImageFunction(IntPtr image);

    [StructLayout(LayoutKind.Sequential)]
    private struct XImage
    {
        public int Width;
        public int Height;
        public int XOffset;
        public int Format;
        public IntPtr Data;
        public int ByteOrder;
        public int BitmapUnit;
        public int BitmapBitOrder;
        public int BitmapPad;
        public int Depth;
        public int BytesPerLine;
        public int BitsPerPixel;
        public nuint RedMask;
        public nuint GreenMask;
        public nuint BlueMask;
        public IntPtr ObData;
        public IntPtr CreateImage;
        public IntPtr DestroyImage;
        public IntPtr GetPixel;
        public IntPtr PutPixel;
        public IntPtr SubImage;
        public IntPtr AddPixel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWindowAttributes
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int BorderWidth;
        public int Depth;
        public IntPtr Visual;
        public IntPtr Root;
        public int Class;
        public int BitGravity;
        public int WinGravity;
        public int BackingStore;
        public nuint BackingPlanes;
        public nuint BackingPixel;
        public int SaveUnder;
        public IntPtr Colormap;
        public int MapInstalled;
        public int MapState;
        public nint AllEventMasks;
        public nint YourEventMask;
        public nint DoNotPropagateMask;
        public int OverrideRedirect;
        public IntPtr Screen;
    }

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(IntPtr name);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XDefaultRootWindow(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XGetWindowAttributes(IntPtr display, IntPtr window, out XWindowAttributes attributes);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XGetImage(IntPtr display, IntPtr drawable, int x, int y, uint width, uint height, nuint planeMask, int format);
}
