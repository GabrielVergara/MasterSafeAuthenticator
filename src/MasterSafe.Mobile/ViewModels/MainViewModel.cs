// File:    MainViewModel.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Backup;
using MasterSafe.Core;
using MasterSafe.Crypto;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>
/// The phone app. The phone keeps its own vault in the app's private folder: made on the phone, or a copy of a vault file
/// chosen once. Accounts can be added and deleted (MainViewModel.Accounts.cs), and the vault can sync with the computers
/// through WebDAV, by joining with a sync code or by starting a new sync from the phone (MainViewModel.Sync.cs).
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    /// <summary>Vault files are far smaller than this.</summary>
    public const long MaxVaultBytes = 64L * 1024 * 1024;

    /// <summary>The same rule as on the computer.</summary>
    public const int MinPasswordLength = 12;

    /// <summary>How long a copied code stays on the clipboard: the time chosen under Settings, 30 seconds at first.</summary>
    public TimeSpan ClipboardTime => TimeSpan.FromSeconds(ClipboardSeconds);

    private readonly IMobilePlatform _platform;
    private readonly IFilePicker _picker;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Argon2Parameters? _kdf;
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private MobileSettings _settings;
    private VaultService? _vault;
    private byte[]? _key;
    private VaultContents _contents = new();
    private CancellationTokenSource? _clipboardTimer;

    /// <param name="providerFactory">Makes the sync place from the settings; WebDAV when not given.</param>
    /// <param name="kdf">Argon2id settings for a new vault; the standard ones when not given.</param>
    public MainViewModel(
        IMobilePlatform platform, IFilePicker picker, Func<DateTimeOffset>? clock = null,
        Func<SyncSettings, IBackupProvider>? providerFactory = null, Argon2Parameters? kdf = null)
    {
        _platform = platform;
        _picker = picker;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _providerFactory = providerFactory ?? CreateWebDavProvider;
        _kdf = kdf;
        Directory.CreateDirectory(platform.DataFolder);
        _settingsPath = Path.Combine(platform.DataFolder, MobileSettings.FileName);
        _settings = LoadSettings();
        CrashLog.FilePath = Path.Combine(platform.DataFolder, "last-error.txt");
        CrashReport = CrashLog.Read();
        _ = RefreshVaultStateAsync();
    }

    /// <summary>The screens shown while unlocked.</summary>
    public enum Screen
    {
        Codes,
        Passwords,
        Add,
        Sync,
        More,
        Vaults,
    }

    /// <summary>The codes, while unlocked.</summary>
    public ObservableCollection<CodeRow> Codes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStart), nameof(ShowUnlock))]
    private bool _hasVault;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeyFileText))]
    private string? _keyFileName;

    [ObservableProperty]
    private bool _requiresKeyFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStart), nameof(ShowUnlock), nameof(ShowCodes), nameof(ShowPasswords), nameof(ShowAdd), nameof(ShowSync), nameof(Title))]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand), nameof(CreateVaultCommand))]
    private bool _isUnlocked;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand), nameof(CreateVaultCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand), nameof(CreateVaultCommand))]
    private string _password = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateVaultCommand))]
    private string _confirmPassword = string.Empty;

    /// <summary>The first screen shows the form for a new vault.</summary>
    [ObservableProperty]
    private bool _isCreating;

    /// <summary>Which screen shows while unlocked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStart), nameof(ShowUnlock), nameof(ShowCodes), nameof(ShowPasswords), nameof(ShowAdd), nameof(ShowSync), nameof(ShowMore), nameof(ShowVaults), nameof(Title),
        nameof(ShowMoreMenu), nameof(ShowSettings), nameof(ShowHelp), nameof(ShowAbout))]
    private Screen _page;

    /// <summary>The title of the top bar.</summary>
    public string Title => Page switch
    {
        Screen.More => MorePage switch
        {
            MoreScreen.Settings => "Settings",
            MoreScreen.Help => "Help",
            MoreScreen.About => "About",
            _ => "More",
        },
        Screen.Vaults => "Vaults",
        _ when !IsUnlocked => "MasterSafe",
        Screen.Passwords => "Passwords",
        Screen.Add => "Add an account",
        Screen.Sync => "Sync",
        _ => "Codes",
    };

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private string _filter = string.Empty;

    /// <summary>The error that stopped the app last time, to copy and send. Test version only.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCrashReport))]
    private string? _crashReport;

    public bool HasCrashReport => CrashReport is not null;

    [RelayCommand]
    private void CopyCrashReport()
    {
        if (CrashReport is not null)
        {
            _platform.CopySecret(CrashReport);
            Message = "Copied the error. Paste it in your message.";
        }
    }

    [RelayCommand]
    private void DismissCrashReport()
    {
        CrashLog.Clear();
        CrashReport = null;
    }

    /// <summary>An error nothing else caught: kept for the report and shown, instead of closing the app.</summary>
    public void OnUnexpectedError(Exception error)
    {
        CrashLog.Write(error);
        CrashReport = CrashLog.Read();
        IsBusy = false;
        Message = $"Something went wrong: {error.GetType().Name}: {error.Message}";
    }

    /// <summary>The first screen: no vault on the phone yet.</summary>
    public bool ShowStart => !HasVault && !IsUnlocked && Page is not (Screen.More or Screen.Vaults);

    /// <summary>The sign-in screen.</summary>
    public bool ShowUnlock => HasVault && !IsUnlocked && Page is not (Screen.More or Screen.Vaults);

    public bool ShowCodes => IsUnlocked && Page == Screen.Codes;

    public bool ShowPasswords => IsUnlocked && Page == Screen.Passwords;

    public bool ShowAdd => IsUnlocked && Page == Screen.Add;

    /// <summary>About, and while unlocked the fingerprint setting. Open from the sign-in screen too.</summary>
    public bool ShowMore => Page == Screen.More;

    public bool ShowSync => IsUnlocked && Page == Screen.Sync;

    /// <summary>The vaults on this phone, open while locked too.</summary>
    public bool ShowVaults => Page == Screen.Vaults;

    /// <summary>Which key file will be used.</summary>
    public string KeyFileText => KeyFileName is null ? "No key file chosen yet." : $"Key file: {KeyFileName}";

    partial void OnFilterChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void Show(Screen page)
    {
        Message = null;
        PendingDelete = null;
        CloseEntry();
        MorePage = MoreScreen.Menu;
        Page = page;
    }

    // ------------------------------------------------------------------ first screen

    [RelayCommand]
    private void StartCreate()
    {
        Message = null;
        IsCreating = true;
    }

    [RelayCommand]
    private void CancelCreate()
    {
        IsCreating = false;
        Password = ConfirmPassword = string.Empty;
    }

    private bool CanCreate => !IsBusy && !IsUnlocked && Password.Length > 0 && ConfirmPassword.Length > 0;

    /// <summary>Makes a new, empty vault on the phone and opens it.</summary>
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateVaultAsync()
    {
        if (Password.Length < MinPasswordLength)
        {
            Message = $"The master password must be at least {MinPasswordLength} characters. A phrase of several words works well.";
            return;
        }

        if (!string.Equals(Password, ConfirmPassword, StringComparison.Ordinal))
        {
            Message = "The two passwords are not the same.";
            return;
        }

        IsBusy = true;
        Message = null;
        try
        {
            ForgetQuickUnlock();
            var vault = NewVault();
            var password = SecretText.From(Password);
            await Task.Run(() => vault.CreateAsync(password));
            ConfirmPassword = string.Empty;
            IsCreating = false;
            HasVault = true;
            await OpenAsync(vault, password);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            TryDelete(VaultPath);
            HasVault = false;
            Message = $"The vault could not be made: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Copies a vault file onto the phone once. From then on the phone's copy is its own vault.</summary>
    [RelayCommand]
    private async Task ImportVaultAsync()
    {
        // Only into an empty place: a vault already here is never replaced.
        if (HasVault || IsUnlocked)
        {
            return;
        }

        Message = null;
        var picked = await _picker.PickAsync("Choose a MasterSafe vault file (.sauth)");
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

        ForgetQuickUnlock();
        Directory.CreateDirectory(VaultFolder);
        await File.WriteAllBytesAsync(VaultPath, bytes);
        if (!await IsVaultAsync(VaultPath))
        {
            File.Delete(VaultPath);
            Message = "That is not a MasterSafe vault.";
            return;
        }

        await RefreshVaultStateAsync();
    }

    [RelayCommand]
    private async Task ChooseKeyFileAsync()
    {
        var picked = await _picker.PickAsync("Choose the vault's key file (.mskey)");
        if (picked is not null)
        {
            UpdateCurrentVault(v => v with { KeyFileBookmark = picked.Bookmark, KeyFileName = picked.Name });
            KeyFileName = picked.Name;
            Message = null;
        }
    }

    // ------------------------------------------------------------------ unlock and lock

    private bool CanUnlock => !IsBusy && !IsUnlocked && Password.Length > 0;

    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task UnlockAsync()
    {
        IsBusy = true;
        Message = null;
        try
        {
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

            await OpenAsync(vault, SecretText.From(Password));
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

    private async Task OpenAsync(VaultService vault, SecretText password)
        => await OpenWithKeyAsync(vault, await Task.Run(() => vault.DeriveKeyAsync(password)));

    // Takes the key: it is kept for the session, or wiped when the vault does not open.
    private async Task OpenWithKeyAsync(VaultService vault, byte[] key)
    {
        try
        {
            _contents = await vault.OpenWithKeyAsync(key);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(key);
            throw;
        }

        _vault = vault;
        _key = key;
        Password = string.Empty;
        Page = Screen.Codes;
        IsUnlocked = true;
        ShowEntries();
        LoadSyncForm();
        if (HasSync)
        {
            _ = SyncNowAsync();
        }
    }

    /// <summary>Locks: the codes, the vault key and the key file are forgotten, and every secret left in memory becomes unreadable.</summary>
    [RelayCommand]
    public void Lock()
    {
        if (!IsUnlocked && _vault is null)
        {
            return;
        }

        IsClipboardCounting = false;
        // A message from the open vault ("Copied the GitHub code ...") would stay on the lock screen and name an account.
        Message = null;

        Codes.Clear();
        CloseEntry();
        Passwords.Clear();
        _vault?.UseKeyFile(null);
        _vault = null;
        if (_key is not null)
        {
            CryptographicOperations.ZeroMemory(_key);
            _key = null;
        }

        _contents = new VaultContents();
        ClearForms();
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
        ClearClipboardLater();
    }

    /// <summary>Updates the codes and their countdowns; called every second while unlocked.</summary>
    public void Tick()
    {
        var now = _clock();
        foreach (var row in Codes.Concat(OpenCodes))
        {
            row.Update(now);
        }

        UpdateClipboardCountdown();
    }

    /// <summary>
    /// Called when the app goes to the background: the vault locks and the clipboard is emptied, at once or after the
    /// time chosen under More. When the screen goes off it always locks at once.
    /// </summary>
    public void OnBackground(bool screenOff = false)
    {
        if (_isPrompting)
        {
            return;
        }

        _backgroundLock?.Cancel();
        var delay = TimeSpan.FromSeconds(screenOff ? 0 : LockDelaySeconds);
        if (delay == TimeSpan.Zero || !IsUnlocked)
        {
            LockNow();
            return;
        }

        var cancel = _backgroundLock = new CancellationTokenSource();
        var context = SynchronizationContext.Current;
        _ = Task.Delay(delay, cancel.Token).ContinueWith(_ =>
        {
            if (context is null)
            {
                LockNow();
            }
            else
            {
                context.Post(_ => { if (!cancel.IsCancellationRequested) { LockNow(); } }, null);
            }
        }, cancel.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    /// <summary>Called when the app is on screen again: a lock still waiting is called off.</summary>
    public void OnForeground()
    {
        _backgroundLock?.Cancel();
        _backgroundLock = null;
    }

    private CancellationTokenSource? _backgroundLock;

    /// <summary>Locks now and empties the clipboard.</summary>
    public void LockNow()
    {
        _backgroundLock?.Cancel();
        _backgroundLock = null;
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
        _backgroundLock?.Cancel();
        Lock();
        _saveLock.Dispose();
        _syncLock.Dispose();
    }

    // ------------------------------------------------------------------ helpers

    private void ClearClipboardLater()
    {
        _clipboardTimer?.Cancel();
        _clipboardTimer = new CancellationTokenSource();
        var token = _clipboardTimer.Token;
        _ = Task.Delay(ClipboardTime, token).ContinueWith(
            _ => _platform.ClearClipboard(), token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        StartClipboardCountdown();
    }

    /// <summary>Writes the vault. False, with a message, when it could not be written.</summary>
    private async Task<bool> SaveAsync(VaultContents contents)
    {
        if (_vault is not { } vault || _key is not { } key)
        {
            return false;
        }

        await _saveLock.WaitAsync();
        try
        {
            var next = contents with { SaveCounter = contents.SaveCounter + 1 };
            await vault.SaveWithKeyAsync(key, next);
            _contents = next;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Message = $"Could not save the vault: {ex.Message}";
            return false;
        }
        finally
        {
            _saveLock.Release();
        }
    }

    private void ShowEntries()
    {
        Codes.Clear();
        var icons = SiteIcon.Collect(_contents.Passwords);
        foreach (var account in _contents.Accounts.OrderBy(a => a.Issuer, StringComparer.CurrentCultureIgnoreCase))
        {
            Codes.Add(new CodeRow(account) { Icon = Avatar.Picture(SiteIcon.Find(icons, account.Issuer.Length > 0 ? account.Issuer : account.Label)) });
        }

        Tick();
        ListPasswords();
        ApplyFilter();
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

        foreach (var row in Passwords)
        {
            row.IsVisible = text.Length == 0 || row.Matches(text);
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
        => new(new FileVaultRepository(VaultPath), new AesGcmEncryptionService(), new MasterPasswordService(), _kdf);

    private async Task<KeyFile?> ReadKeyFileAsync()
    {
        if (CurrentVault.KeyFileBookmark is not { } bookmark)
        {
            Message = "This vault needs its key file. Choose it below the password.";
            return null;
        }

        var bytes = await _picker.ReadAsync(bookmark, KeyFile.MaxFileSize);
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
        HasVault = File.Exists(VaultPath);
        KeyFileName = HasVault ? CurrentVault.KeyFileName : null;
        OnPropertyChanged(nameof(VaultName));
        OnPropertyChanged(nameof(HasManyVaults));
        HasQuickUnlock = HasVault && CanQuickUnlock && File.Exists(QuickUnlockPath);
        RequiresKeyFile = HasVault && await NewVault().RequiresKeyFileAsync();
    }

    private MobileSettings LoadSettings() => MobileSettings.Read(_settingsPath);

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

/// <summary>What the phone remembers outside the vault: a bookmark to the key file, never a password or key.</summary>
public sealed record MobileSettings
{
    /// <summary>Before 0.1.0-preview.11 the only vault's key file; now kept in <see cref="Vaults"/>.</summary>
    public string? KeyFileBookmark { get; init; }
    public string? KeyFileName { get; init; }

    /// <summary>The vaults on this phone. Null in settings from before there was a list: then there is only the main one.</summary>
    public List<PhoneVault>? Vaults { get; init; }

    /// <summary>The vault the sign-in screen and autofill open.</summary>
    public string? CurrentVault { get; init; }

    /// <summary>This phone's id in the list of devices, from the computer that added it.</summary>
    public Guid? DeviceId { get; init; }

    /// <summary>How long the vault stays open after leaving the app: 0 (at once), 30, 60 or 300 seconds.</summary>
    public int LockDelaySeconds { get; init; }

    /// <summary>How long a copy stays on the clipboard: 30, 60 or 120 seconds; 0 in older settings means 30.</summary>
    public int ClipboardSeconds { get; init; }

    /// <summary>The app's language: <c>System</c> (the phone's), <c>en</c>, <c>es</c> or <c>fi</c>.</summary>
    public string? Language { get; init; }

    /// <summary>The look: <c>System</c>, <c>Light</c>, <c>Dark</c> or <c>HighContrast</c>.</summary>
    public string? Theme { get; init; }

    /// <summary>The colour: <c>Teal</c> (MasterSafe's) or <c>Blue</c>.</summary>
    public string? Colour { get; init; }

    /// <summary>The file name in the app's data folder.</summary>
    public const string FileName = "mobile-settings.json";

    /// <summary>Reads the settings; a missing or damaged file gives the defaults.</summary>
    public static MobileSettings Read(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllText(path), MobileJson.Default.MobileSettings) ?? new MobileSettings()
                : new MobileSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new MobileSettings();
        }
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(MobileSettings))]
[System.Text.Json.Serialization.JsonSerializable(typeof(PhoneVault))]
internal sealed partial class MobileJson : System.Text.Json.Serialization.JsonSerializerContext;

/// <summary>One account on the codes screen.</summary>
public sealed partial class CodeRow(OtpAccount account) : ObservableObject
{
    public OtpAccount Account { get; } = account;
    public string Issuer { get; } = account.Issuer.Length > 0 ? account.Issuer : account.Label;
    public string Label { get; } = account.Issuer.Length > 0 ? account.Label : string.Empty;
    public string Initial => Avatar.InitialOf(Issuer);
    public Avalonia.Media.IBrush AvatarBrush => Avatar.BrushFor(Issuer);

    /// <summary>The site's icon, from a password of the same site; null for the letter.</summary>
    public Avalonia.Media.Imaging.Bitmap? Icon { get; init; }
    public bool HasIcon => Icon is not null;

    [ObservableProperty]
    private int _secondsLeft;

    /// <summary>The countdown ring, in degrees.</summary>
    [ObservableProperty]
    private double _sweep;

    /// <summary>A counter-based (HOTP) code moves on only when Next code is tapped; it has no countdown.</summary>
    public bool IsCounterBased { get; } = account.Type == OtpType.Hotp;

    /// <summary>The counter of a counter-based code, in words.</summary>
    public string CounterText => string.Format(System.Globalization.CultureInfo.CurrentCulture, Loc.T("Counter: {0}"), Account.Counter);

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
        var code = Account.GenerateCode(now);
        Code = code.Length == 6 ? $"{code[..3]} {code[3..]}" : code;
        if (IsCounterBased)
        {
            return;
        }

        var remaining = TotpGenerator.RemainingSeconds(now, Account.Period);
        Progress = (double)remaining / Account.Period;
        SecondsLeft = remaining;
        Sweep = 360.0 * remaining / Account.Period;
        IsEndingSoon = remaining <= 5;
    }
}

/// <summary>The round letter in front of each account and password, in a colour picked from its name.</summary>
public static class Avatar
{
    private static readonly Avalonia.Media.IBrush[] Colors =
        [.. new uint[] { 0xFF17806B, 0xFF2D6CDF, 0xFF8E44AD, 0xFFC0392B, 0xFFD35400, 0xFF16A085, 0xFF2C3E50, 0xFF7F8C2D }
            .Select(c => (Avalonia.Media.IBrush)new Avalonia.Media.Immutable.ImmutableSolidColorBrush(c))];

    public static string InitialOf(string name)
        => name.Trim() is { Length: > 0 } t ? char.ToUpperInvariant(t[0]).ToString() : "?";

    // A stable hash (FNV-1a), so a name keeps its colour on every start.
    public static Avalonia.Media.IBrush BrushFor(string name)
    {
        var hash = 2166136261u;
        foreach (var c in name.ToUpperInvariant())
        {
            hash = (hash ^ c) * 16777619;
        }

        return Colors[(hash ^ (hash >> 16)) % (uint)Colors.Length];
    }

    private const int MaxIconText = 64 * 1024;
    private static readonly Dictionary<string, Avalonia.Media.Imaging.Bitmap?> Pictures = new(StringComparer.Ordinal);

    /// <summary>
    /// A saved site icon (a small PNG in Base64) as a picture, or null. Each one is read once. The icons were made into a
    /// 32 by 32 PNG by MasterSafe on a computer; anything else, or too large, is left out.
    /// </summary>
    public static Avalonia.Media.Imaging.Bitmap? Picture(string? png)
    {
        if (string.IsNullOrEmpty(png) || png.Length > MaxIconText)
        {
            return null;
        }

        lock (Pictures)
        {
            if (Pictures.TryGetValue(png, out var known))
            {
                return known;
            }

            Avalonia.Media.Imaging.Bitmap? picture = null;
            try
            {
                var bytes = Convert.FromBase64String(png);
                if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]))
                {
                    using var stream = new MemoryStream(bytes);
                    picture = new Avalonia.Media.Imaging.Bitmap(stream);
                    if (picture.PixelSize.Width > 512 || picture.PixelSize.Height > 512)
                    {
                        picture.Dispose();
                        picture = null;
                    }
                }
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or NotSupportedException or IOException)
            {
                picture = null;
            }

            if (Pictures.Count >= 1000)
            {
                Pictures.Clear();
            }

            Pictures[png] = picture;
            return picture;
        }
    }
}
