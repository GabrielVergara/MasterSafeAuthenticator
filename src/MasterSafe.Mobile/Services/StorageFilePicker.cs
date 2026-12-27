// File:    StorageFilePicker.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia.Platform.Storage;

namespace MasterSafe.Mobile.Services;

/// <summary><see cref="IFilePicker"/> over Avalonia's storage provider, which on Android is the system file picker.</summary>
public sealed class StorageFilePicker(Func<IStorageProvider?> provider) : IFilePicker
{
    /// <inheritdoc />
    public async Task<PickedFile?> PickAsync(string title)
    {
        var storage = provider();
        if (storage is null)
        {
            return null;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false });
        if (files.Count == 0)
        {
            return null;
        }

        using var file = files[0];
        var bookmark = file.CanBookmark ? await file.SaveBookmarkAsync() : null;
        return bookmark is null ? null : new PickedFile(file.Name, bookmark);
    }

    /// <inheritdoc />
    public async Task<byte[]?> ReadAsync(string bookmark, long maxBytes)
    {
        var storage = provider();
        if (storage is null)
        {
            return null;
        }

        try
        {
            using var file = await storage.OpenFileBookmarkAsync(bookmark);
            if (file is null)
            {
                return null;
            }

            await using var stream = await file.OpenReadAsync();
            using var copy = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
            {
                if (copy.Length + read > maxBytes)
                {
                    throw new InvalidDataException("The file is too large.");
                }

                copy.Write(buffer, 0, read);
            }

            return copy.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }
}
