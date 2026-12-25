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
