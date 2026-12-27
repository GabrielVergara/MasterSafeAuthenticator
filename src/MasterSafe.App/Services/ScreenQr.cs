// File:    ScreenQr.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace MasterSafe.App.Services;

/// <summary>
/// Gets a picture to look for a QR code in: the screen with MasterSafe out of the way, or the picture on the clipboard.
/// Both stay in memory only.
/// </summary>
public static class ScreenQr
{
    /// <summary>Most bytes read from a pasted picture.</summary>
    private const int MaxPastedBytes = 64 * 1024 * 1024;

    /// <summary>
    /// True while MasterSafe is minimised to read the screen. That short minimise was asked for by the person, so
    /// "Lock when minimised" does not lock for it.
    /// </summary>
    public static bool IsScanning { get; private set; }

    /// <summary>Minimises the window, reads the screen and brings the window back.</summary>
    public static async Task<ScreenPixels?> CaptureAsync(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var state = window.WindowState;
        IsScanning = true;
        try
        {
            window.WindowState = WindowState.Minimized;
            await Task.Delay(500); // time for the window to leave the screen
            return await Task.Run(ScreenCapture.Capture);
        }
        finally
        {
            // Back in front with the result. Windows does not let a window in the background take the focus, but one that is
            // briefly on top of the others is seen, and Activate then gives it the focus as the person just clicked it.
            window.Show();
            window.WindowState = state == WindowState.Minimized ? WindowState.Normal : state;
            window.Topmost = true;
            window.Activate();
            window.Topmost = false;
            IsScanning = false;
        }
    }

    /// <summary>The picture on the clipboard as a PNG stream, or null when there is none.</summary>
    public static async Task<Stream?> PastedImageAsync(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.Clipboard is not { } clipboard)
        {
            return null;
        }

        using var bitmap = await clipboard.TryGetBitmapAsync();
        if (bitmap is null || (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height > ScreenCapture.MaxPixels)
        {
            return null;
        }

        var stream = new MemoryStream();
        bitmap.Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        if (stream.Length > MaxPastedBytes)
        {
            await stream.DisposeAsync();
            return null;
        }

        stream.Position = 0;
        return stream;
    }
}
