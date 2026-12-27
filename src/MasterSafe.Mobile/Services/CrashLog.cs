// File:    CrashLog.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Mobile.Services;

/// <summary>
/// Keeps the last unexpected error in the app's private folder, so the test version can show it on the next start and the
/// user can copy it. Only the error's type, message and where it happened are written: never a password, code or key.
/// </summary>
public static class CrashLog
{
    private const int MaxChars = 16_000;

    /// <summary>The file, once the folder is known.</summary>
    public static string? FilePath { get; set; }

    public static void Write(object? error)
    {
        if (FilePath is null || error is null)
        {
            return;
        }

        try
        {
            var text = $"MasterSafe {typeof(CrashLog).Assembly.GetName().Version} {DateTimeOffset.UtcNow:u}\n{error}";
            File.WriteAllText(FilePath, text.Length > MaxChars ? text[..MaxChars] : text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done while the app is failing.
        }
    }

    /// <summary>The error kept from last time, or null.</summary>
    public static string? Read()
    {
        try
        {
            return FilePath is not null && File.Exists(FilePath) ? File.ReadAllText(FilePath) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static void Clear()
    {
        try
        {
            if (FilePath is not null)
            {
                File.Delete(FilePath);
            }
        }
        catch (IOException)
        {
            // It is shown again next time.
        }
    }
}
