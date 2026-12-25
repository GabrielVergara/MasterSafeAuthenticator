// File:    MainViewModel.Pairing.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Backup;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>
/// Joining a computer's sync by its QR code (<see cref="PairingCode"/>): the computer shows a QR code and an 8-digit PIN,
/// the phone scans the code and asks for the PIN, then fills in the WebDAV address, login and sync code and joins.
/// After <see cref="MaxPinTries"/> wrong PINs the scanned code is dropped.
/// </summary>
public sealed partial class MainViewModel
{
    public const int MaxPinTries = 5;

    private string? _pairingText;
    private int _pinTries;

    /// <summary>A computer's QR code was scanned and waits for its PIN.</summary>
    [ObservableProperty]
    private bool _isAskingPin;

    [ObservableProperty]
    private string _pairingPin = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmPairingCommand))]
    private bool _isPairingBusy;

    /// <summary>Scans the QR code that the computer shows under Backup, Sync, Add a phone.</summary>
    [RelayCommand]
    private async Task ScanComputerAsync()
    {
        if (!IsUnlocked || !CanScanQr)
        {
            return;
        }

        string? text;
        try
        {
            text = await PromptAsync(_platform.ScanQrAsync);
        }
        catch (UnauthorizedAccessException)
        {
            SyncStatus = "MasterSafe may not use the camera. Allow it in the phone's settings, or type the details below.";
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            SyncStatus = $"The camera could not be used: {ex.Message}";
            return;
        }

        if (text is null || !IsUnlocked)
        {
            return;
        }

        if (!PairingCode.IsPairing(text.Trim()))
        {
            SyncStatus = "That is not the QR code for adding a phone. On the computer, open Backup and choose ‘Add a phone’ under Sync.";
            return;
        }

        StartPairing(text.Trim());
    }

    /// <summary>Keeps the scanned code and asks for its PIN.</summary>
    public void StartPairing(string text)
    {
        Page = Screen.Sync;
        if (HasSync)
        {
            SyncStatus = "This phone already syncs. To use another computer's sync, stop syncing here first.";
            return;
        }

        _pairingText = text;
        _pinTries = 0;
        PairingPin = string.Empty;
        IsAskingPin = true;
        SyncStatus = "Type the PIN that the computer shows next to the QR code.";
    }

    private bool CanConfirmPairing => !IsPairingBusy;

    [RelayCommand(CanExecute = nameof(CanConfirmPairing))]
    private async Task ConfirmPairingAsync()
    {
        if (_pairingText is not { } text)
        {
            return;
        }

        var pin = PairingCode.CleanPin(PairingPin);
        if (pin.Length != PairingCode.PinLength)
        {
            SyncStatus = $"The PIN has {PairingCode.PinLength} digits.";
            return;
        }

        PairingInfo info;
        byte[] key;
        IsPairingBusy = true;
        SyncStatus = "Checking the PIN...";
        try
        {
            var now = _clock();
            info = await Task.Run(() => PairingCode.Open(text, pin, now));
            key = Convert.FromBase64String(info.Key);
        }
        catch (PairingException ex) when (ex.Error == PairingError.WrongPin)
        {
            PairingPin = string.Empty;
            if (++_pinTries >= MaxPinTries)
            {
                CancelPairing();
                SyncStatus = "Too many wrong PINs. On the computer, choose ‘Add a phone’ again for a new QR code.";
            }
            else
            {
                SyncStatus = $"That PIN is not right. {MaxPinTries - _pinTries} tries left.";
            }

            return;
        }
        catch (PairingException ex) when (ex.Error == PairingError.Expired)
        {
            CancelPairing();
            SyncStatus = "That QR code is too old. On the computer, choose ‘Add a phone’ again.";
            return;
        }
        catch (Exception ex) when (ex is PairingException or FormatException)
        {
            CancelPairing();
            SyncStatus = "That QR code could not be read. On the computer, choose ‘Add a phone’ again.";
            return;
        }
        finally
        {
            IsPairingBusy = false;
        }

        CancelPairing();
        WebDavUrl = info.WebDavUrl;
        WebDavUser = info.WebDavUser;
        WebDavPassword = info.WebDavPassword;
        JoinCode = SyncCode.Format(key);
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
        _settings = _settings with { DeviceId = info.DeviceId, DeviceName = info.DeviceName };
        SaveSettings();
        await JoinSyncAsync();
    }

    [RelayCommand]
    private void CancelPairing()
    {
        _pairingText = null;
        _pinTries = 0;
        PairingPin = string.Empty;
        IsAskingPin = false;
    }
}
