// File:    MainViewModel.Sync.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Backup;
using MasterSafe.Crypto;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>
/// Sync through WebDAV, the same way as between computers (<see cref="SyncService"/>): the phone joins with the sync code
/// from a computer, or starts a new sync and shows the code to type on the computers. The server only ever sees encrypted
/// files. The address, login and sync key are kept inside the encrypted vault, never in a settings file.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly Func<SyncSettings, IBackupProvider> _providerFactory;
    private readonly SyncService _syncService = new(new AesGcmEncryptionService());
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSyncForm))]
    private bool _hasSync;

    [ObservableProperty]
    private string _webDavUrl = string.Empty;

    [ObservableProperty]
    private string _webDavUser = string.Empty;

    [ObservableProperty]
    private string _webDavPassword = string.Empty;

    [ObservableProperty]
    private string _joinCode = string.Empty;

    /// <summary>The sync code, while it is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCodeShown))]
    private string? _shownCode;

    [ObservableProperty]
    private string? _syncStatus;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartSyncCommand), nameof(JoinSyncCommand), nameof(SyncNowCommand))]
    private bool _isSyncing;

    public bool ShowSyncForm => !HasSync;

    public bool IsCodeShown => ShownCode is not null;

    private bool CanSync => !IsSyncing;

    /// <summary>The standard place: a WebDAV folder, with this login and no redirects.</summary>
    public static IBackupProvider CreateWebDavProvider(SyncSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new WebDavBackupProvider(WebDavBackupProvider.CreateClient(settings.WebDavUser, settings.WebDavPassword), new Uri(settings.WebDavUrl));
    }

    /// <summary>Joins the sync that a computer set up, with its sync code.</summary>
    [RelayCommand(CanExecute = nameof(CanSync))]
    private async Task JoinSyncAsync()
    {
        var key = SyncCode.TryParse(JoinCode);
        if (key is null)
        {
            SyncStatus = "That sync code is not right. On the computer, open Backup and choose ‘Show the sync code’ under Sync.";
            return;
        }

        if (SettingsFromForm(key) is { } settings && await RunSyncAsync(settings, joining: true))
        {
            JoinCode = string.Empty;
        }
    }

    /// <summary>Starts a new sync from the phone, for a vault made here. A new random key is made.</summary>
    [RelayCommand(CanExecute = nameof(CanSync))]
    private async Task StartSyncAsync()
    {
        var key = SyncCode.NewKey();
        if (SettingsFromForm(key) is { } settings && await RunSyncAsync(settings, joining: false))
        {
            ShownCode = SyncCode.Format(key);
        }

        CryptographicOperations.ZeroMemory(key);
    }

    [RelayCommand(CanExecute = nameof(CanSync))]
    private async Task SyncNowAsync()
    {
        if (_contents.Sync is { UseWebDav: true } settings)
        {
            await RunSyncAsync(settings, joining: false);
        }
    }

    [RelayCommand]
    private void ToggleSyncCode()
    {
        if (ShownCode is not null || _contents.Sync is not { } settings)
        {
            ShownCode = null;
            return;
        }

        var key = Convert.FromBase64String(settings.Key);
        ShownCode = SyncCode.Format(key);
        CryptographicOperations.ZeroMemory(key);
    }

    [RelayCommand]
    private void CopySyncCode()
    {
        if (ShownCode is not null)
        {
            _platform.CopySecret(ShownCode);
            SyncStatus = $"Copied the sync code. It is removed from the clipboard in {ClipboardTime.TotalSeconds:0} seconds.";
            ClearClipboardLater();
        }
    }

    /// <summary>Stops syncing on the phone. Nothing is deleted, here or on the server.</summary>
    [RelayCommand]
    private async Task StopSyncAsync()
    {
        if (await SaveAsync(_contents with { Sync = null }))
        {
            ShownCode = null;
            LoadSyncForm();
            SyncStatus = "Sync is off on this phone. Nothing was deleted.";
        }
    }

    private void SyncAfterChange()
    {
        if (HasSync)
        {
            _ = SyncNowAsync();
        }
    }

    private SyncSettings? SettingsFromForm(byte[] key)
    {
        // http only to this device itself (a test server), as WebDavBackupProvider allows.
        if (!Uri.TryCreate(WebDavUrl.Trim(), UriKind.Absolute, out var uri)
            || !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            SyncStatus = "Enter the WebDAV folder address. It must start with https://.";
            return null;
        }

        return new SyncSettings
        {
            UseWebDav = true,
            WebDavUrl = WebDavUrl.Trim(),
            WebDavUser = WebDavUser.Trim(),
            WebDavPassword = WebDavPassword,
            Key = Convert.ToBase64String(key),
            Automatic = true,
        };
    }

    /// <summary>Runs one sync and saves what came back. True when the settings work.</summary>
    private async Task<bool> RunSyncAsync(SyncSettings settings, bool joining)
    {
        if (_key is null)
        {
            return false;
        }

        await _syncLock.WaitAsync();
        IsSyncing = true;
        SyncStatus = "Syncing...";
        try
        {
            var session = _key;
            var before = _contents;
            settings = settings with { DeviceId = settings.DeviceId ?? _settings.DeviceId };
            var self = new SyncSelf(_platform.DeviceName, IsPhone: true);
            var result = await Task.Run(() => _syncService.RunAsync(before with { Sync = settings }, _providerFactory(settings), self));

            // Locked during the wait: what came back must not be shown or saved.
            if (!ReferenceEquals(session, _key))
            {
                SyncStatus = null;
                return false;
            }

            if (joining && result.Rejected > 0 && result.Accepted == 0)
            {
                SyncStatus = "The files there were not made with this sync code, so nothing was changed. Check the code.";
                return false;
            }

            var merged = result.Contents;
            if (!ReferenceEquals(before, _contents))
            {
                // Something was saved while the sync ran. Merging keeps both.
                (merged, _) = VaultMerger.Merge(_contents with { Sync = merged.Sync }, merged);
            }

            if (!await SaveAsync(merged))
            {
                SyncStatus = Message;
                return false;
            }

            ShowEntries();
            LoadSyncForm();
            var s = result.Summary;
            SyncStatus = result.UploadError is not null
                ? $"Synced, but the vault could not be sent: {result.UploadError}"
                : s.NothingChanged
                    ? "Synced. Nothing new."
                    : $"Synced: {s.Added} added, {s.Updated} updated, {s.Removed} deleted, {s.Conflicts} changed on both sides.";
            return true;
        }
        catch (Exception ex) when (ex is BackupProviderException or HttpRequestException or IOException or UnauthorizedAccessException
            or UriFormatException or ArgumentException or TaskCanceledException or FormatException or InvalidDataException)
        {
            SyncStatus = $"Sync failed. Nothing was lost. {ex.Message}";
            return false;
        }
        catch (Exception ex)
        {
            // Anything else must not close the app: it is kept so the error can be sent.
            CrashLog.Write(ex);
            CrashReport = CrashLog.Read();
            SyncStatus = $"Sync failed. Nothing was lost. {ex.GetType().Name}: {ex.Message}";
            return false;
        }
        finally
        {
            IsSyncing = false;
            _syncLock.Release();
        }
    }

    /// <summary>The computers and phones that sync this vault. Removing one is done on a computer.</summary>
    public ObservableCollection<DeviceLine> Devices { get; } = [];

    public bool HasDevices => Devices.Count > 0;

    private void LoadSyncForm()
    {
        var sync = _contents.Sync;
        Devices.Clear();
        foreach (var d in sync is null ? [] : SyncDevices.Shown(_contents.Devices, sync.DeviceId))
        {
            Devices.Add(new DeviceLine(d.Name, $"{(d.IsPhone ? "Phone" : "Computer")} · last seen {d.LastSeenUtc.ToLocalTime():d}", d.Id == sync!.DeviceId));
        }

        OnPropertyChanged(nameof(HasDevices));
        HasSync = sync is { UseWebDav: true };
        WebDavUrl = sync?.WebDavUrl ?? string.Empty;
        WebDavUser = sync?.WebDavUser ?? string.Empty;
        WebDavPassword = string.Empty;
        SyncStatus = sync switch
        {
            { UseWebDav: false } => "This vault syncs through a folder on the computer, which the phone cannot use. Join the WebDAV sync below.",
            { LastSyncUtc: { } last } => $"Last sync: {last.ToLocalTime():g}",
            _ => null,
        };
    }

    private void ClearSyncForm()
    {
        WebDavUrl = WebDavUser = WebDavPassword = JoinCode = string.Empty;
        ShownCode = SyncStatus = null;
        HasSync = false;
        Devices.Clear();
        OnPropertyChanged(nameof(HasDevices));
    }
}

/// <summary>One device in the list.</summary>
public sealed record DeviceLine(string Name, string Detail, bool IsThisPhone);
