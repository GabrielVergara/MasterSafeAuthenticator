// File:    MainViewModel.Accounts.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Core;
using MasterSafe.Core.Import;
using MasterSafe.Crypto;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>Adding and deleting accounts on the phone. Each change is saved at once and, with sync set up, sent on.</summary>
public sealed partial class MainViewModel
{
    /// <summary>An otpauth:// link, pasted from a QR code reader or a website.</summary>
    [ObservableProperty]
    private string _addLink = string.Empty;

    [ObservableProperty]
    private string _addIssuer = string.Empty;

    [ObservableProperty]
    private string _addLabel = string.Empty;

    [ObservableProperty]
    private string _addSecret = string.Empty;

    /// <summary>The account waiting for "Delete" to be confirmed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DeleteQuestion), nameof(IsAskingDelete))]
    private CodeRow? _pendingDelete;

    public bool IsAskingDelete => PendingDelete is not null;

    public string DeleteQuestion => PendingDelete is null
        ? string.Empty
        : $"Delete {PendingDelete.Issuer}? Sign-in codes for it will stop working here and, after a sync, on your other devices.";

    public bool CanScanQr => _platform.CanScanQr;

    /// <summary>Reads the site's QR code with the camera and adds its account (or all accounts of a Google Authenticator export).</summary>
    [RelayCommand]
    private async Task ScanQrAsync()
    {
        if (!IsUnlocked || !CanScanQr)
        {
            return;
        }

        Message = null;
        string? text;
        try
        {
            text = await PromptAsync(_platform.ScanQrAsync);
        }
        catch (UnauthorizedAccessException)
        {
            Message = "MasterSafe may not use the camera. Allow it in the phone's settings, or paste the link instead.";
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message = $"The camera could not be used: {ex.Message}";
            return;
        }

        if (text is not null && IsUnlocked)
        {
            await AddScannedAsync(text.Trim());
        }
    }

    /// <summary>Adds what a QR code holds: an otpauth:// link, or an otpauth-migration:// export. Accounts already here are skipped.</summary>
    public async Task AddScannedAsync(string text)
    {
        if (MasterSafe.Backup.PairingCode.IsPairing(text))
        {
            StartPairing(text); // the computer's QR code for adding a phone
            return;
        }

        List<OtpAccount> found = [];
        if (text.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase))
        {
            if (GoogleMigration.TryParse(text, out var accounts))
            {
                found = accounts;
            }
        }
        else if (OtpAuthParser.TryParse(text, out var one) && one is not null)
        {
            found = [one];
        }

        found = found.Where(a => a.IsValid(out _)).ToList();
        if (found.Count == 0)
        {
            Message = "That QR code holds no sign-in code. Scan the QR code the site shows when you turn on two-step sign-in.";
            return;
        }

        var fresh = found.Where(a => !_contents.Accounts.Any(b => b.Secret == a.Secret && b.Issuer == a.Issuer && b.Label == a.Label)).ToList();
        if (fresh.Count == 0)
        {
            Message = found.Count == 1 ? "That account is already here." : "Those accounts are already here.";
            return;
        }

        if (await SaveAsync(_contents with { Accounts = [.. _contents.Accounts, .. fresh] }))
        {
            ClearAddForm();
            ShowEntries();
            Page = Screen.Codes;
            Message = fresh.Count == 1 ? $"Added {NameOf(fresh[0])}." : $"Added {fresh.Count} accounts.";
            SyncAfterChange();
        }
    }

    private static string NameOf(OtpAccount account) => account.Issuer.Length > 0 ? account.Issuer : account.Label;

    /// <summary>Adds the account from the link, or else from the issuer, name and secret key.</summary>
    [RelayCommand]
    private async Task AddAccountAsync()
    {
        OtpAccount? account;
        string? error = null;
        if (AddLink.Trim().Length > 0)
        {
            if (!OtpAuthParser.TryParse(AddLink.Trim(), out account) || account is null)
            {
                Message = "That is not an otpauth:// link. Copy the link again, or type the secret key below.";
                return;
            }
        }
        else
        {
            account = new OtpAccount
            {
                Issuer = AddIssuer.Trim(),
                Label = AddLabel.Trim(),
                Secret = SecretText.From(AddSecret.AsSpan().Trim()),
            };
        }

        if (!account.IsValid(out error))
        {
            Message = error;
            return;
        }

        if (await SaveAsync(_contents with { Accounts = [.. _contents.Accounts, account] }))
        {
            ClearAddForm();
            ShowEntries();
            Page = Screen.Codes;
            Message = $"Added {NameOf(account)}.";
            SyncAfterChange();
        }
    }

    /// <summary>
    /// Moves a counter-based (HOTP) account on to its next code, after the one shown was used, and saves the vault. The
    /// counter only goes up, here and in sync, so a used code is never shown again.
    /// </summary>
    [RelayCommand]
    private async Task NextCodeAsync(CodeRow? row)
    {
        if (row is not { IsCounterBased: true } || _contents.Accounts.FirstOrDefault(a => a.Id == row.Account.Id) is not { } account)
        {
            return;
        }

        if (account.Counter == long.MaxValue)
        {
            Message = "This account has no more codes.";
            return;
        }

        PendingDelete = null;
        var next = account.WithCounter(account.Counter + 1);
        if (await SaveAsync(_contents with { Accounts = [.. _contents.Accounts.Select(a => a.Id == next.Id ? next : a)] }))
        {
            ShowEntries();
            Message = $"Next code for {row.Issuer}.";
            SyncAfterChange();
        }
    }

    [RelayCommand]
    private void AskDelete(CodeRow row) => PendingDelete = row;

    [RelayCommand]
    private void CancelDelete() => PendingDelete = null;

    /// <summary>Deletes the account. A tombstone tells the other devices to delete it too.</summary>
    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        if (PendingDelete is not { } row)
        {
            return;
        }

        PendingDelete = null;
        var id = row.Account.Id;
        var contents = _contents with
        {
            Accounts = _contents.Accounts.Where(a => a.Id != id).ToList(),
            Tombstones = _contents.Tombstones.Prepend(new Tombstone { Id = id, DeletedUtc = _clock() }).Take(Tombstone.MaxKept).ToList(),
        };

        if (await SaveAsync(contents))
        {
            ShowEntries();
            Message = $"Deleted {row.Issuer}.";
            SyncAfterChange();
        }
    }

    private void ClearAddForm() => AddLink = AddIssuer = AddLabel = AddSecret = string.Empty;

    private void ClearForms()
    {
        ClearAddForm();
        ClearSyncForm();
        EndEdit();
        EditTitle = EditUserName = EditUrl = EditNotes = string.Empty;
        PendingDelete = null;
        CancelPairing();
        Password = ConfirmPassword = string.Empty;
        Page = Screen.Codes;
    }
}
