// File:    ImportViewModel.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.App.Services;
using MasterSafe.Core;
using MasterSafe.Core.Import;
using MasterSafe.QR;

namespace MasterSafe.App.ViewModels;

/// <summary>
/// Imports authenticator accounts from an <c>otpauth://</c> link, or from a QR code image that was dropped on the
/// window or chosen with a file picker.
/// </summary>
public sealed partial class ImportViewModel : ViewModelBase
{
    /// <summary>Most images imported in one drop.</summary>
    public const int MaxImagesPerDrop = 20;

    private readonly QrCodeImporter _importer = new();

    [ObservableProperty]
    private string _manualUri = string.Empty;

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private OtpAccount? _importedAccount;

    /// <summary>Imports from a KeePass or KeePassXC export, with a preview.</summary>
    public KeePassImportViewModel KeePass { get; } = new();

    /// <summary>Raised for each account that was imported and should be added to the vault.</summary>
    public event EventHandler<OtpAccount>? AccountImported;

    /// <summary>File pickers; set by the shell. Without it the "Choose an image" button does nothing.</summary>
    public IFileDialogs? Dialogs { get; set; }

    /// <summary>Reads the screen with MasterSafe out of the way; set by the shell.</summary>
    public Func<Task<ScreenPixels?>>? CaptureScreen { get; set; }

    /// <summary>The picture on the clipboard as a PNG stream; set by the shell.</summary>
    public Func<Task<Stream?>>? PastedImage { get; set; }

    /// <summary>The screen can be read on this system (not on Wayland).</summary>
    public bool CanScanScreen { get; } = ScreenCapture.WhyNot is null;

    /// <summary>Why the screen cannot be read here, or null.</summary>
    public string? ScreenNote { get; } = ScreenCapture.WhyNot;

    /// <summary>
    /// Looks for authenticator QR codes on the whole screen, for example a site's set-up page. Only otpauth codes are
    /// kept; the picture is wiped once read.
    /// </summary>
    [RelayCommand]
    private async Task ScanScreenAsync()
    {
        if (CaptureScreen is null)
        {
            return;
        }

        Status = "Looking for a QR code on the screen...";
        var shot = await CaptureScreen();
        if (shot is null)
        {
            Status = ScreenCapture.WhyNot ?? "The screen could not be read. Take a screenshot and paste it instead.";
            return;
        }

        try
        {
            ImportTexts(await Task.Run(() => _importer.DecodeAllTexts(shot.Bgra, shot.Width, shot.Height)), "on the screen");
        }
        catch (QrImportException ex)
        {
            Status = ex.Message;
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(shot.Bgra);
        }
    }

    /// <summary>Looks for authenticator QR codes in the picture on the clipboard, such as a screenshot.</summary>
    [RelayCommand]
    private async Task PasteImageAsync()
    {
        if (PastedImage is null)
        {
            return;
        }

        await using var stream = await PastedImage();
        if (stream is null)
        {
            Status = "There is no picture on the clipboard. Take a screenshot of the QR code first.";
            return;
        }

        try
        {
            ImportTexts(_importer.DecodeAllTexts(stream), "in the pasted picture");
        }
        catch (QrImportException ex)
        {
            Status = ex.Message;
        }
    }

    /// <summary>Adds the accounts of the QR codes found; other QR codes are ignored. Returns how many were added.</summary>
    public int ImportTexts(IReadOnlyList<string> texts, string where)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (texts.Count == 0)
        {
            Status = $"No QR code was found {where}. Make the code larger on the screen and try again.";
            return 0;
        }

        var added = 0;
        var authenticator = 0;
        foreach (var text in texts)
        {
            if (OtpAuthParser.TryParse(text, out var account) && account is not null)
            {
                authenticator++;
                added += Accept(account, where) ? 1 : 0;
            }
            else if (GoogleMigration.TryParse(text, out _))
            {
                authenticator++;
                added += AcceptMigration(text) ? 1 : 0;
            }
        }

        if (authenticator == 0)
        {
            Status = $"The QR code {where} is not an authenticator code.";
        }
        else if (texts.Count > 1)
        {
            Status = $"Found {authenticator} authenticator QR codes {where} and added {added}.";
        }

        return added;
    }

    /// <summary>Returns true when the account is already in the vault; set by the shell.</summary>
    public Func<OtpAccount, bool>? IsDuplicate { get; set; }

    [RelayCommand]
    private void ImportUri()
    {
        if (ImportFromUri())
        {
            ManualUri = string.Empty;
        }
    }

    [RelayCommand]
    private async Task BrowseImageAsync()
    {
        if (Dialogs is null)
        {
            return;
        }

        var path = await Dialogs.OpenFileAsync("Choose a QR code image", "Images", "*.png", "*.jpg", "*.jpeg", "*.bmp");
        if (path is not null)
        {
            ImportFromImage(path);
        }
    }

    /// <summary>Imports an account from the <c>otpauth://</c> link typed or pasted by the user.</summary>
    public bool ImportFromUri()
    {
        if (OtpAuthParser.TryParse(ManualUri.Trim(), out var account) && account is not null)
        {
            return Accept(account, "from the link");
        }

        if (AcceptMigration(ManualUri.Trim()))
        {
            return true;
        }

        Status = "Not a valid otpauth:// link.";
        return false;
    }

    /// <summary>Imports an account from a QR code image file.</summary>
    public bool ImportFromImage(string path)
    {
        if (!QrImageFormats.IsSupported(path))
        {
            Status = $"{Path.GetFileName(path)} is not a PNG, JPG or BMP image.";
            return false;
        }

        try
        {
            if (_importer.TryImportFromFile(path, out var account) && account is not null)
            {
                return Accept(account, "from the image");
            }

            if (_importer.DecodeText(path) is { } text && AcceptMigration(text))
            {
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or QrImportException or NotSupportedException)
        {
            Status = $"Could not read {Path.GetFileName(path)}: {ex.Message}";
            return false;
        }

        Status = $"No valid authenticator QR code was found in {Path.GetFileName(path)}.";
        return false;
    }

    /// <summary>
    /// Imports every QR code image in <paramref name="paths"/> (up to <see cref="MaxImagesPerDrop"/>). The status
    /// summarises the result. Returns the number of accounts added.
    /// </summary>
    public int ImportFromImages(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var files = paths.Take(MaxImagesPerDrop + 1).ToList();
        if (files.Count == 0)
        {
            Status = "No file was dropped.";
            return 0;
        }

        var tooMany = files.Count > MaxImagesPerDrop;
        files = files.Take(MaxImagesPerDrop).ToList();

        if (files.Count == 1)
        {
            return ImportFromImage(files[0]) ? 1 : 0;
        }

        var imported = 0;
        foreach (var file in files)
        {
            if (ImportFromImage(file))
            {
                imported++;
            }
        }

        Status = $"Imported {imported} of {files.Count} images."
            + (tooMany ? $" Only the first {MaxImagesPerDrop} were read." : string.Empty);
        return imported;
    }

    /// <summary>Imports an account from a QR code image stream.</summary>
    public bool ImportFromStream(Stream stream)
    {
        try
        {
            return Accept(_importer.ImportFromStream(stream), "from the image");
        }
        catch (QrImportException ex)
        {
            Status = ex.Message;
            return false;
        }
    }

    // A Google Authenticator export holds several accounts in one link.
    private bool AcceptMigration(string text)
    {
        if (!GoogleMigration.TryParse(text, out var accounts))
        {
            return false;
        }

        var added = accounts.Count(a => Accept(a, "from the export"));
        Status = $"Imported {added} of {accounts.Count} accounts from the Google Authenticator export.";
        return added > 0;
    }

    private bool Accept(OtpAccount account, string source)
    {
        var name = string.IsNullOrWhiteSpace(account.Issuer) ? account.Label : $"{account.Issuer} ({account.Label})";

        if (IsDuplicate?.Invoke(account) == true)
        {
            Status = $"{name} is already in your vault.";
            return false;
        }

        // The status is set first so whoever handles the event can show it.
        ImportedAccount = account;
        Status = $"Imported {name} {source}.";
        AccountImported?.Invoke(this, account);
        return true;
    }
}
