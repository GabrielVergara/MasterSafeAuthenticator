// File:    SyncViewModel.Devices.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Backup;
using MasterSafe.Crypto;

namespace MasterSafe.App.ViewModels;

/// <summary>One line in the list of devices.</summary>
public sealed record DeviceRow(Guid Id, string Name, string Detail, bool IsThisDevice, bool IsPhone)
{
    /// <summary>A device other than this one can be removed.</summary>
    public bool CanRemove => !IsThisDevice;
}

/// <summary>The list of devices that sync this vault, removing one, and a new sync code that shuts the others out.</summary>
public sealed partial class SyncViewModel
{
    private IReadOnlyList<SyncDevice> _devices = [];

    /// <summary>The devices shown.</summary>
    public ObservableCollection<DeviceRow> DeviceRows { get; } = [];

    /// <summary>True when there is a list to show.</summary>
    public bool HasDevices => DeviceRows.Count > 0;

    /// <summary>True while the question about a new sync code is shown.</summary>
    [ObservableProperty]
    private bool _isAskingNewCode;

    /// <summary>The list as stored in the vault.</summary>
    public IReadOnlyList<SyncDevice> Devices
    {
        get => _devices;
        set
        {
            _devices = value ?? [];
            ListDevices();
        }
    }

    /// <summary>The name this computer writes in the list.</summary>
    public static SyncSelf ThisComputer => new(Environment.MachineName, IsPhone: false);

    private void ListDevices()
    {
        DeviceRows.Clear();
        var me = Settings?.DeviceId;
        foreach (var d in _devices.Where(d => d.IsListed))
        {
            var detail = string.Format(CultureInfo.InvariantCulture, d.IsPhone ? "Phone, added {0:yyyy-MM-dd}, last seen {1:yyyy-MM-dd}" : "Computer, added {0:yyyy-MM-dd}, last seen {1:yyyy-MM-dd}",
                d.AddedUtc.ToLocalTime(), d.LastSeenUtc.ToLocalTime());
            DeviceRows.Add(new DeviceRow(d.Id, d.Name, detail, d.Id == me, d.IsPhone));
        }

        OnPropertyChanged(nameof(HasDevices));
    }

    /// <summary>Takes a device off the list. It can still sync until the sync code is changed.</summary>
    [RelayCommand]
    private async Task RemoveDeviceAsync(DeviceRow? row)
    {
        if (row is null || row.IsThisDevice || Settings is null)
        {
            return;
        }

        Devices = SyncDevices.Remove(_devices, row.Id, Clock());
        if (SettingsChanged is not null)
        {
            await SettingsChanged(Settings);
        }

        Status = "Removed from the list. To stop it syncing, make a new sync code.";
    }

    [RelayCommand]
    private void AskNewCode() => IsAskingNewCode = Settings is not null;

    [RelayCommand]
    private void CancelNewCode() => IsAskingNewCode = false;

    /// <summary>
    /// Makes a new random sync code. Files from then on can only be read with it, so every other device must join again;
    /// they are taken off the list. Old files stay on the server, readable with the old code.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task NewCodeAsync()
    {
        IsAskingNewCode = false;
        if (Settings is not { } settings)
        {
            return;
        }

        EndPairing();
        ShownCode = null;
        var key = SyncCode.NewKey();
        Settings = settings with { Key = Convert.ToBase64String(key), LastStateHash = null };
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
        var now = Clock();
        var devices = _devices;
        foreach (var other in devices.Where(d => d.IsListed && d.Id != settings.DeviceId).ToList())
        {
            devices = SyncDevices.Remove(devices, other.Id, now);
        }

        Devices = devices;
        if (SettingsChanged is not null)
        {
            await SettingsChanged(Settings);
        }

        await RunAsync(Settings, joining: false);
        Status = "New sync code made. Your other computers must join again with it, and a phone with Add a phone.";
    }
}
