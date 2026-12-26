// File:    MainViewModel.Vaults.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>
/// Several vaults on one phone. Each has its own folder with its vault file and fingerprint unlock, its own hardware key
/// and its own key file; its sync settings are inside the vault itself. Only one is open at a time: opening another locks
/// the first. The first vault stays where the phone always kept it, so nothing moves for a phone that had one.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The vaults, for the Vaults screen.</summary>
    public ObservableCollection<VaultRow> Vaults { get; } = [];

    /// <summary>The name of the vault the sign-in screen opens.</summary>
    public string VaultName => CurrentVault.DisplayName;

    /// <summary>More than one vault: the sign-in screen says which one it opens.</summary>
    public bool HasManyVaults => PhoneVault.All(_settings).Count > 1;

    /// <summary>The new name typed for the open vault.</summary>
    [ObservableProperty]
    private string _vaultNameText = string.Empty;

    /// <summary>The vault waiting for "Remove" to be confirmed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAskingRemoveVault), nameof(RemoveVaultQuestion))]
    private VaultRow? _pendingRemoveVault;

    public bool IsAskingRemoveVault => PendingRemoveVault is not null;

    public string RemoveVaultQuestion => PendingRemoveVault is null ? string.Empty
        : $"Remove {PendingRemoveVault.Name} from this phone? Its accounts and passwords are deleted here. They stay only where it syncs to, or in a backup.";

    private PhoneVault CurrentVault => PhoneVault.Current(_settings);

    private string VaultFolder => CurrentVault.FolderIn(_platform.DataFolder);

    private string VaultPath => Path.Combine(VaultFolder, PhoneVault.VaultFile);

    private string QuickUnlockPath => Path.Combine(VaultFolder, PhoneVault.QuickUnlockFile);

    private string QuickSlot => CurrentVault.Id;

    [RelayCommand]
    private void OpenVaults()
    {
        Show(Screen.Vaults);
        PendingRemoveVault = null;
        VaultNameText = CurrentVault.DisplayName;
        ListVaults();
    }

    /// <summary>Opens another vault's sign-in screen. The open vault locks first.</summary>
    [RelayCommand]
    private async Task OpenVaultAsync(VaultRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (IsBusy)
        {
            return;
        }

        if (row.Id == CurrentVault.Id && IsUnlocked)
        {
            Show(Screen.Codes);
            return;
        }

        await SwitchToAsync(row.Id);
    }

    /// <summary>Adds an empty vault and shows its first screen: make it, or bring a vault file.</summary>
    [RelayCommand]
    private async Task AddVaultAsync()
    {
        if (IsBusy || PhoneVault.All(_settings).Count >= PhoneVault.MaxVaults)
        {
            return;
        }

        var list = PhoneVault.All(_settings);
        var number = list.Count + 1;
        while (list.Any(v => v.Name == string.Format(CultureInfo.InvariantCulture, "Vault {0}", number)))
        {
            number++;
        }

        // Kept in English and shown in the app's language, until the person gives it a name.
        var vault = new PhoneVault { Id = Guid.NewGuid().ToString("N"), Name = string.Format(CultureInfo.InvariantCulture, "Vault {0}", number) };
        Directory.CreateDirectory(vault.FolderIn(_platform.DataFolder));
        _settings = _settings with { Vaults = [.. list, vault] };
        await SwitchToAsync(vault.Id);
    }

    [RelayCommand]
    private void RenameVault()
    {
        var name = PhoneVault.CleanName(VaultNameText);
        if (name.Length == 0)
        {
            Message = "Type a name for the vault.";
            return;
        }

        UpdateCurrentVault(v => v with { Name = name });
        VaultNameText = name;
        ListVaults();
        Message = $"The vault is now called {name}.";
    }

    [RelayCommand]
    private void AskRemoveVault(VaultRow row) => PendingRemoveVault = row;

    [RelayCommand]
    private void CancelRemoveVault() => PendingRemoveVault = null;

    /// <summary>Deletes a vault from this phone: its file, its fingerprint unlock and its hardware key.</summary>
    [RelayCommand]
    private async Task ConfirmRemoveVaultAsync()
    {
        if (PendingRemoveVault is not { } row || IsBusy || PhoneVault.All(_settings).FirstOrDefault(v => v.Id == row.Id) is not { } vault)
        {
            PendingRemoveVault = null;
            return;
        }

        PendingRemoveVault = null;
        if (vault.Id == CurrentVault.Id)
        {
            Lock();
        }

        var folder = vault.FolderIn(_platform.DataFolder);
        TryDelete(Path.Combine(folder, PhoneVault.VaultFile));
        TryDelete(Path.Combine(folder, PhoneVault.QuickUnlockFile));
        if (vault.Id != PhoneVault.MainId)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Its vault file is gone already; an empty folder is harmless.
            }
        }

        try
        {
            _platform.QuickUnlock?.Reset(vault.Id);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            CrashLog.Write(ex);
        }

        var rest = PhoneVault.All(_settings).Where(v => v.Id != vault.Id).ToList();
        if (rest.Count == 0)
        {
            rest.Add(PhoneVault.NewMain());
        }

        _settings = _settings with { Vaults = rest, CurrentVault = vault.Id == CurrentVault.Id ? rest[0].Id : CurrentVault.Id };
        SaveSettings();
        await RefreshVaultStateAsync();
        VaultNameText = CurrentVault.DisplayName;
        ListVaults();
        Message = $"Removed {vault.DisplayName} from this phone.";
    }

    private async Task SwitchToAsync(string id)
    {
        Lock();
        Password = ConfirmPassword = string.Empty;
        IsCreating = false;

        // A vault added but never made is not kept once another is chosen.
        var list = PhoneVault.All(_settings)
            .Where(v => v.Id == id || File.Exists(Path.Combine(v.FolderIn(_platform.DataFolder), PhoneVault.VaultFile)))
            .ToList();
        _settings = _settings with { Vaults = list, CurrentVault = id };
        SaveSettings();
        await RefreshVaultStateAsync();
        Show(Screen.Codes);
        ListVaults();
    }

    private void UpdateCurrentVault(Func<PhoneVault, PhoneVault> change)
    {
        var id = CurrentVault.Id;
        _settings = _settings with
        {
            Vaults = [.. PhoneVault.All(_settings).Select(v => v.Id == id ? change(v) : v)],
            CurrentVault = id,
        };
        SaveSettings();
        OnPropertyChanged(nameof(VaultName));
    }

    private void ListVaults()
    {
        Vaults.Clear();
        var current = CurrentVault.Id;
        foreach (var v in PhoneVault.All(_settings))
        {
            var folder = v.FolderIn(_platform.DataFolder);
            var detail = !File.Exists(Path.Combine(folder, PhoneVault.VaultFile)) ? "Not made yet"
                : File.Exists(Path.Combine(folder, PhoneVault.QuickUnlockFile)) ? "Fingerprint or PIN unlock is on"
                : "Unlocks with the master password";
            Vaults.Add(new VaultRow(v.Id, v.DisplayName, detail, v.Id == current));
        }

        OnPropertyChanged(nameof(HasManyVaults));
        OnPropertyChanged(nameof(VaultName));
    }
}

/// <summary>One vault on the phone.</summary>
public sealed record PhoneVault
{
    /// <summary>The first vault, kept in the app's data folder itself.</summary>
    public const string MainId = "main";

    public const string VaultFile = "vault.sauth";
    public const string QuickUnlockFile = "quick-unlock.bin";
    public const int MaxNameLength = 40;
    public const int MaxVaults = 20;

    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>The name to show: the names MasterSafe gave in the app's language, the person's own as typed.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayName => Name == "Main vault" || Name == "Vault"
        || Name.StartsWith("Vault ", StringComparison.Ordinal) && Name.Length > 6 && Name[6..].All(char.IsAsciiDigit)
        ? Loc.T(Name) : Name;

    /// <summary>A bookmark to this vault's key file, never the file itself.</summary>
    public string? KeyFileBookmark { get; init; }
    public string? KeyFileName { get; init; }

    /// <summary>The folder of this vault. Only <see cref="MainId"/> or 32 hex letters are ever used as a folder name.</summary>
    public string FolderIn(string dataFolder) => Id == MainId ? dataFolder : Path.Combine(dataFolder, "vaults", Id);

    public static PhoneVault NewMain() => new() { Id = MainId, Name = "Main vault" };

    /// <summary>The vaults in the settings: unusable or repeated entries left out, never empty.</summary>
    public static List<PhoneVault> All(MobileSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Vaults is null)
        {
            // Settings from before the list: the one vault, with the key file it had.
            return [NewMain() with { KeyFileBookmark = settings.KeyFileBookmark, KeyFileName = settings.KeyFileName }];
        }

        var list = settings.Vaults
            .Where(v => v is not null && IsValidId(v.Id))
            .DistinctBy(v => v.Id)
            .Take(MaxVaults)
            .Select(v => v with { Name = CleanName(v.Name) is { Length: > 0 } n ? n : "Vault" })
            .ToList();
        return list.Count > 0 ? list : [NewMain()];
    }

    /// <summary>The vault the sign-in screen and autofill open.</summary>
    public static PhoneVault Current(MobileSettings settings)
    {
        var list = All(settings);
        return list.FirstOrDefault(v => v.Id == settings.CurrentVault) ?? list[0];
    }

    // A settings file changed by hand must not point outside the app's folder.
    private static bool IsValidId(string? id) => id == MainId || id is { Length: 32 } && id.All(char.IsAsciiHexDigitLower);

    public static string CleanName(string? name)
    {
        var clean = new string((name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > MaxNameLength ? clean[..MaxNameLength].Trim() : clean;
    }
}

/// <summary>One line on the Vaults screen.</summary>
public sealed record VaultRow(string Id, string Name, string Detail, bool IsCurrent)
{
    public bool IsOther => !IsCurrent;
}
