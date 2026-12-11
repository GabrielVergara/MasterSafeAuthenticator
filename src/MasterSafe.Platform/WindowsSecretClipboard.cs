// File:    WindowsSecretClipboard.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MasterSafe.Core;

namespace MasterSafe.Platform;

/// <summary>
/// Puts a secret on the Windows clipboard straight from a wiped buffer, so no .NET string of it is made. It adds the same
/// markers the app's other clipboard code uses, which keep the secret out of the clipboard history and the cloud clipboard.
/// </summary>
public static partial class WindowsSecretClipboard
{
    /// <summary>Do not put this in the clipboard history. The value is a DWORD, 0 means no.</summary>
    public const string HistoryFormat = "CanIncludeInClipboardHistory";

    /// <summary>Do not sync this to other devices. The value is a DWORD, 0 means no.</summary>
    public const string CloudFormat = "CanUploadToCloudClipboard";

    /// <summary>Clipboard monitors should not look at this. Present means yes.</summary>
    public const string MonitorFormat = "ExcludeClipboardContentFromMonitorProcessing";

    private const uint UnicodeText = 13;
    private const uint Moveable = 0x0002;

    /// <summary>Writes <paramref name="secret"/>. Returns false when the clipboard is in use by another program.</summary>
    [SupportedOSPlatform("windows")]
    public static bool TryWrite(SecretText secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (!OpenClipboard(IntPtr.Zero))
        {
            return false;
        }

        try
        {
            if (!EmptyClipboard())
            {
                return false;
            }

            var text = secret.Use(static span =>
            {
                var bytes = (nuint)((span.Length + 1) * sizeof(char));
                var handle = GlobalAlloc(Moveable, bytes);
                if (handle == IntPtr.Zero)
                {
                    return IntPtr.Zero;
                }

                var target = GlobalLock(handle);
                if (target == IntPtr.Zero)
                {
                    GlobalFree(handle);
                    return IntPtr.Zero;
                }

                unsafe
                {
                    var destination = new Span<char>((void*)target, span.Length + 1);
                    span.CopyTo(destination);
                    destination[^1] = '\0';
                }

                GlobalUnlock(handle);
                return handle;
            });

            // Once SetClipboardData succeeds the clipboard owns the memory; until then it is ours to free.
            if (text == IntPtr.Zero || SetClipboardData(UnicodeText, text) == IntPtr.Zero)
            {
                if (text != IntPtr.Zero)
                {
                    GlobalFree(text);
                }

                return false;
            }

            SetMarker(HistoryFormat, 0);
            SetMarker(CloudFormat, 0);
            SetMarker(MonitorFormat, 1);
            return true;
        }
        finally
        {
            CloseClipboard();
        }
    }

    [SupportedOSPlatform("windows")]
    private static void SetMarker(string name, uint value)
    {
        var format = RegisterClipboardFormatW(name);
        var handle = GlobalAlloc(Moveable, sizeof(uint));
        if (format == 0 || handle == IntPtr.Zero)
        {
            return;
        }

        var target = GlobalLock(handle);
        if (target != IntPtr.Zero)
        {
            Marshal.WriteInt32(target, (int)value);
            GlobalUnlock(handle);
            if (SetClipboardData(format, handle) != IntPtr.Zero)
            {
                return;
            }
        }

        GlobalFree(handle);
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(IntPtr owner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr SetClipboardData(uint format, IntPtr data);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalAlloc(uint flags, nuint bytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalLock(IntPtr handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(IntPtr handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalFree(IntPtr handle);
}
