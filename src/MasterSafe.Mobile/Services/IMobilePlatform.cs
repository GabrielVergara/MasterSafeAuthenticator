// File:    IMobilePlatform.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Mobile.Services;

/// <summary>What the phone app needs from the operating system, so the screens can be tested without a phone.</summary>
public interface IMobilePlatform
{
    /// <summary>The app's private folder. Other apps cannot read it and it is not backed up.</summary>
    string DataFolder { get; }

    /// <summary>Copies a code, marked as sensitive so the system does not show it in clipboard previews.</summary>
    void CopySecret(string text);

    /// <summary>Empties the clipboard.</summary>
    void ClearClipboard();

    /// <summary>Opens a web page in the browser.</summary>
    void OpenUrl(string url);

    /// <summary>Unlock with a fingerprint or the phone's PIN; null where the phone cannot do it.</summary>
    IQuickUnlock? QuickUnlock { get; }

    /// <summary>The phone has a camera to scan QR codes with.</summary>
    bool CanScanQr { get; }

    /// <summary>Asks for the camera the first time, then reads one QR code. Null when cancelled.</summary>
    /// <exception cref="UnauthorizedAccessException">The camera was not allowed.</exception>
    Task<string?> ScanQrAsync();

    /// <summary>The app's screen is showing (not in the background).</summary>
    bool IsOnScreen { get; }

    /// <summary>Closes the app.</summary>
    void Exit();

    /// <summary>The phone's name, for the list of devices, for example Galaxy A34 5G.</summary>
    string DeviceName { get; }

    /// <summary>The phone can fill passwords into other apps with a service such as MasterSafe.</summary>
    bool CanAutofill => false;

    /// <summary>MasterSafe is the phone's autofill service.</summary>
    bool IsAutofillOn => false;

    /// <summary>Opens the phone's setting to choose MasterSafe for autofill.</summary>
    void OpenAutofillSettings()
    {
    }

    /// <summary>
    /// The system keeps a history of copies that apps cannot empty, as Samsung's One UI does with any keyboard.
    /// </summary>
    bool KeepsClipboardHistory => false;

    /// <summary>The phone's language, for example <c>es</c>.</summary>
    string Language => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
}

/// <summary>A file chosen by the user: its name and a bookmark to open it again later.</summary>
public sealed record PickedFile(string Name, string Bookmark);

/// <summary>Chooses and reads files through the system's file picker (on Android, the Storage Access Framework).</summary>
public interface IFilePicker
{
    /// <summary>Asks for a file. Null when cancelled.</summary>
    Task<PickedFile?> PickAsync(string title);

    /// <summary>Reads a file chosen before. Null when it is no longer reachable. At most <paramref name="maxBytes"/>.</summary>
    Task<byte[]?> ReadAsync(string bookmark, long maxBytes);
}
