// File:    MainViewModel.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Core;
using MasterSafe.Crypto;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>
/// The phone app, first version: opens the vault that the computer syncs, read-only, and shows its codes. The vault is
/// read through the system file picker and copied into the app's private folder, so it still opens offline. The phone
/// never writes the vault, so it cannot cause sync conflicts.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    /// <summary>Vault files are far smaller than this.</summary>
    public const long MaxVaultBytes = 64L * 1024 * 1024;

    /// <summary>How long a copied code stays on the clipboard.</summary>
    public static readonly TimeSpan ClipboardTime = TimeSpan.FromSeconds(30);

    private readonly IMobilePlatform _platform;
    private readonly IFilePicker _picker;
    private readonly Func<DateTimeOffset> _clock;
    private readonly string _settingsPath;
    private readonly string _vaultCopyPath;
    private MobileSettings _settings;
    private VaultService? _vault;
    private CancellationTokenSource? _clipboardTimer;

    public MainViewModel(IMobilePlatform platform, IFilePicker picker, Func<DateTimeOffset>? clock = null)
    {
        _platform = platform;
        _picker = picker;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        Directory.CreateDirectory(platform.DataFolder);
        _settingsPath = Path.Combine(platform.DataFolder, "mobile-settings.json");
        _vaultCopyPath = Path.Combine(platform.DataFolder, "vault.sauth");
        _settings = LoadSettings();
        _ = RefreshVaultStateAsync();
    }

    /// <summary>The codes, while unlocked.</summary>
    public ObservableCollection<CodeRow> Codes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVault), nameof(ShowChooseVault), nameof(ShowUnlock))]
    private string? _vaultName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeyFileText))]
    private string? _keyFileName;

    [ObservableProperty]
    private bool _requiresKeyFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChooseVault), nameof(ShowUnlock))]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    private bool _isUnlocked;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    private string _password = string.Empty;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private string _filter = string.Empty;

    /// <summary>True once a vault has been chosen.</summary>
    public bool HasVault => VaultName is not null;

    /// <summary>The first screen: no vault yet.</summary>
    public bool ShowChooseVault => !HasVault && !IsUnlocked;

    /// <summary>The sign-in screen.</summary>
    public bool ShowUnlock => HasVault && !IsUnlocked;

    /// <summary>Which key file will be used.</summary>
    public string KeyFileText => KeyFileName is null ? "No key file chosen yet." : $"Key file: {KeyFileName}";

    partial void OnFilterChanged(string value) => ApplyFilter();

    [RelayCommand]
    private async Task ChooseVaultAsync()
    {
        Message = null;
        var picked = await _picker.PickAsync("Choose your MasterSafe vault (vault.sauth)");
        if (picked is null)
        {
            return;
        }

        var bytes = await _picker.ReadAsync(picked.Bookmark, MaxVaultBytes);
        if (bytes is null)
        {
            Message = "That file could not be read.";
            return;
        }

        await File.WriteAllBytesAsync(_vaultCopyPath, bytes);
        if (!await IsVaultAsync(_vaultCopyPath))
        {
            File.Delete(_vaultCopyPath);
            Message = "That is not a MasterSafe vault.";
            return;
        }

        _settings = _settings with { VaultBookmark = picked.Bookmark, VaultName = picked.Name };
        SaveSettings();
        await RefreshVaultStateAsync();
    }

    [RelayCommand]
    private async Task ChooseKeyFileAsync()
    {
        var picked = await _picker.PickAsync("Choose the vault's key file (.mskey)");
        if (picked is not null)
        {
            _settings = _settings with { KeyFileBookmark = picked.Bookmark, KeyFileName = picked.Name };
            SaveSettings();
            KeyFileName = picked.Name;
            Message = null;
        }
    }

    [RelayCommand]
    private void ForgetVault()
    {
        Lock();
        _settings = new MobileSettings();
        SaveSettings();
        TryDelete(_vaultCopyPath);
        VaultName = KeyFileName = null;
        RequiresKeyFile = false;
    }

    private bool CanUnlock => !IsBusy && !IsUnlocked && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task UnlockAsync()
    {
        IsBusy = true;
        Message = null;
        try
        {
            // The latest copy from the synced folder; the one from last time when it cannot be reached.
            var fresh = _settings.VaultBookmark is null ? null : await _picker.ReadAsync(_settings.VaultBookmark, MaxVaultBytes);
            if (fresh is not null)
            {
                await File.WriteAllBytesAsync(_vaultCopyPath, fresh);
            }

            var vault = NewVault();
            if (await vault.RequiresKeyFileAsync())
            {
                RequiresKeyFile = true;
                var keyFile = await ReadKeyFileAsync();
                if (keyFile is null)
                {
                    return;
                }

                vault.UseKeyFile(keyFile);
            }

            var contents = await Task.Run(() => vault.OpenContentsAsync(SecretText.From(Password)));
            _vault = vault;
            Codes.Clear();
            foreach (var account in contents.Accounts.OrderBy(a => a.Issuer, StringComparer.CurrentCultureIgnoreCase))
            {
                Codes.Add(new CodeRow(account));
            }

            Password = string.Empty;
            IsUnlocked = true;
            Tick();
            ApplyFilter();
            if (fresh is null)
            {
                Message = "The synced vault could not be reached, so this is the copy from last time.";
            }
        }
        catch (InvalidPasswordException)
        {
            Message = "Incorrect master password.";
        }
        catch (KeyFileRequiredException)
        {
            RequiresKeyFile = true;
            Message = "This vault needs its key file. Choose it below the password.";
        }
        catch (InvalidKeyFileException)
        {
            Message = "That is not the key file of this vault. Choose the right one.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or CryptographicException)
        {
            Message = $"The vault could not be opened: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Locks: the codes and the key file are forgotten, and every secret left in memory becomes unreadable.</summary>
    [RelayCommand]
    public void Lock()
    {
        if (!IsUnlocked && _vault is null)
        {
            return;
        }

        Codes.Clear();
        _vault?.UseKeyFile(null);
        _vault = null;
        Password = string.Empty;
        Filter = string.Empty;
        IsUnlocked = false;
        SecretText.ForgetAll();
    }

    [RelayCommand]
    private void Copy(CodeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _platform.CopySecret(row.Code.Replace(" ", string.Empty, StringComparison.Ordinal));
        Message = $"Copied the {row.Issuer} code. It is removed from the clipboard in {ClipboardTime.TotalSeconds:0} seconds.";
        _clipboardTimer?.Cancel();
        _clipboardTimer = new CancellationTokenSource();
        var token = _clipboardTimer.Token;
        _ = Task.Delay(ClipboardTime, token).ContinueWith(
            _ => _platform.ClearClipboard(), token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    /// <summary>Updates the codes and their countdowns; called every second while unlocked.</summary>
    public void Tick()
    {
        var now = _clock();
        foreach (var row in Codes)
        {
            row.Update(now);
        }
    }

    /// <summary>Called when the app goes to the background: the vault locks and the clipboard is emptied.</summary>
    public void OnBackground()
    {
        if (IsUnlocked)
        {
            _clipboardTimer?.Cancel();
            _platform.ClearClipboard();
        }

        Lock();
    }

    public void Dispose()
    {
        _clipboardTimer?.Dispose();
        Lock();
    }

    private void ApplyFilter()
    {
        var text = Filter.Trim();
        foreach (var row in Codes)
        {
            row.IsVisible = text.Length == 0
                || row.Issuer.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || row.Label.Contains(text, StringComparison.CurrentCultureIgnoreCase);
        }
    }

    // Reads the file's header; anything that is not a MasterSafe vault is refused before it is kept.
    private static async Task<bool> IsVaultAsync(string path)
    {
        try
        {
            var vault = await new FileVaultRepository(path).LoadAsync();
            return vault is not null && (vault.Slots.Count > 0 || vault.Salt.Length > 0);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or FormatException or NotSupportedException)
        {
            return false;
        }
    }

    private VaultService NewVault()
        => new(new FileVaultRepository(_vaultCopyPath), new AesGcmEncryptionService(), new MasterPasswordService());

    private async Task<KeyFile?> ReadKeyFileAsync()
    {
        if (_settings.KeyFileBookmark is null)
        {
            Message = "This vault needs its key file. Choose it below the password.";
            return null;
        }

        var bytes = await _picker.ReadAsync(_settings.KeyFileBookmark, KeyFile.MaxFileSize);
        if (bytes is null)
        {
            Message = "The key file could not be read. Choose it again.";
            return null;
        }

        try
        {
            return KeyFile.Parse(bytes);
        }
        catch (InvalidKeyFileException)
        {
            Message = "That is not the key file of this vault. Choose the right one.";
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private async Task RefreshVaultStateAsync()
    {
        var exists = _settings.VaultName is not null && File.Exists(_vaultCopyPath);
        VaultName = exists ? _settings.VaultName : null;
        KeyFileName = exists ? _settings.KeyFileName : null;
        RequiresKeyFile = exists && await NewVault().RequiresKeyFileAsync();
    }

    private MobileSettings LoadSettings()
    {
        try
        {
            return File.Exists(_settingsPath)
                ? JsonSerializer.Deserialize(File.ReadAllText(_settingsPath), MobileJson.Default.MobileSettings) ?? new MobileSettings()
                : new MobileSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new MobileSettings();
        }
    }

    private void SaveSettings()
    {
        var temp = _settingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_settings, MobileJson.Default.MobileSettings));
        File.Move(temp, _settingsPath, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Harmless: it is encrypted, and it is replaced next time.
        }
    }
}

/// <summary>What the phone remembers: bookmarks to the chosen files, never a password or key.</summary>
public sealed record MobileSettings
{
    public string? VaultBookmark { get; init; }
    public string? VaultName { get; init; }
    public string? KeyFileBookmark { get; init; }
    public string? KeyFileName { get; init; }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(MobileSettings))]
internal sealed partial class MobileJson : System.Text.Json.Serialization.JsonSerializerContext;

/// <summary>One account on the codes screen.</summary>
public sealed partial class CodeRow(OtpAccount account) : ObservableObject
{
    public string Issuer { get; } = account.Issuer.Length > 0 ? account.Issuer : account.Label;
    public string Label { get; } = account.Issuer.Length > 0 ? account.Label : string.Empty;

    /// <summary>Counter-based (HOTP) codes need the counter saved after each use, which this read-only version cannot do.</summary>
    public bool IsCounterBased { get; } = account.Type != OtpType.Totp;

    [ObservableProperty]
    private string _code = string.Empty;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private bool _isEndingSoon;

    [ObservableProperty]
    private bool _isVisible = true;

    public void Update(DateTimeOffset now)
    {
        if (IsCounterBased)
        {
            Code = "Use the computer";
            return;
        }

        var code = account.GenerateCode(now);
        Code = code.Length == 6 ? $"{code[..3]} {code[3..]}" : code;
        var remaining = TotpGenerator.RemainingSeconds(now, account.Period);
        Progress = (double)remaining / account.Period;
        IsEndingSoon = remaining <= 5;
    }
}
