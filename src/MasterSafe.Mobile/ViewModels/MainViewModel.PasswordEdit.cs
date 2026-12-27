// File:    MainViewModel.PasswordEdit.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Core;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>
/// Adding and changing sign-ins on the phone, as on the computer: title, user name, password (typed or generated),
/// address and notes. A changed password keeps the old one in the entry's history, and a deleted one goes to the recycle
/// bin, so sync brings both changes to the computers. Cards, identities, extra fields and files stay as they are.
/// </summary>
public sealed partial class MainViewModel
{
    private Guid? _editingId;

    [ObservableProperty]
    private bool _isEditingPassword;

    [ObservableProperty]
    private string _editTitle = string.Empty;

    [ObservableProperty]
    private string _editUserName = string.Empty;

    [ObservableProperty]
    private string _editPassword = string.Empty;

    [ObservableProperty]
    private string _editUrl = string.Empty;

    [ObservableProperty]
    private string _editNotes = string.Empty;

    [ObservableProperty]
    private bool _isEditPasswordShown;

    [ObservableProperty]
    private bool _isAskingDeletePassword;

    public char EditPasswordChar => IsEditPasswordShown ? '\0' : '●';

    partial void OnIsEditPasswordShownChanged(bool value) => OnPropertyChanged(nameof(EditPasswordChar));

    public string EditHeading => _editingId is null ? "New password" : "Change password";

    /// <summary>The list, the open password or the form: one at a time.</summary>
    public bool ShowPasswordList => !IsPasswordOpen && !IsEditingPassword;

    public bool ShowOpenPassword => IsPasswordOpen && !IsEditingPassword;

    partial void OnIsEditingPasswordChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowPasswordList));
        OnPropertyChanged(nameof(ShowOpenPassword));
    }

    partial void OnOpenPasswordChanged(PasswordRow? value)
    {
        OnPropertyChanged(nameof(ShowPasswordList));
        OnPropertyChanged(nameof(ShowOpenPassword));
    }

    [RelayCommand]
    private void NewPassword()
    {
        Page = Screen.Passwords;
        CloseEntry();
        _editingId = null;
        EditTitle = EditUserName = EditPassword = EditUrl = EditNotes = string.Empty;
        IsEditPasswordShown = false;
        IsEditingPassword = true;
        Message = null;
        OnPropertyChanged(nameof(EditHeading));
    }

    [RelayCommand]
    private void EditOpenPassword()
    {
        if (OpenPassword?.Entry is not { } e)
        {
            return;
        }

        _editingId = e.Id;
        EditTitle = e.Title;
        EditUserName = e.UserName;
        EditPassword = e.Password.Reveal();
        EditUrl = e.Url;
        EditNotes = e.Notes;
        IsEditPasswordShown = false;
        IsEditingPassword = true;
        Message = null;
        OnPropertyChanged(nameof(EditHeading));
    }

    [RelayCommand]
    private void GeneratePassword()
    {
        EditPassword = PasswordGenerator.Generate();
        IsEditPasswordShown = true;
    }

    [RelayCommand]
    private void CancelEditPassword() => EndEdit();

    [RelayCommand]
    private async Task SavePasswordAsync()
    {
        var now = _clock();
        var existing = _editingId is { } id ? _contents.Passwords.FirstOrDefault(p => p.Id == id) : null;
        var password = SecretText.From(EditPassword);
        var entry = existing is not null
            ? existing.WithSignIn(EditTitle.Trim(), EditUserName.Trim(), password, EditUrl.Trim(), EditNotes, now)
            : new PasswordEntry
            {
                Title = EditTitle.Trim(),
                UserName = EditUserName.Trim(),
                Password = password,
                Url = EditUrl.Trim(),
                Notes = EditNotes,
                ModifiedUtc = now,
            };

        if (!entry.IsValid(out var error))
        {
            Message = error;
            return;
        }

        var contents = _contents with { Passwords = [.. _contents.Passwords.Where(p => p.Id != entry.Id), entry] };
        if (await SaveAsync(contents))
        {
            EndEdit();
            ListPasswords();
            if (Passwords.FirstOrDefault(r => r.Entry.Id == entry.Id) is { } row)
            {
                OpenEntry(row);
            }

            Message = $"Saved {entry.Title}.";
            SyncAfterChange();
        }
    }

    [RelayCommand]
    private void AskDeletePassword() => IsAskingDeletePassword = OpenPassword is not null;

    [RelayCommand]
    private void CancelDeletePassword() => IsAskingDeletePassword = false;

    /// <summary>Moves the open password to the recycle bin, on the computers too after a sync.</summary>
    [RelayCommand]
    private async Task ConfirmDeletePasswordAsync()
    {
        IsAskingDeletePassword = false;
        if (OpenPassword?.Entry is not { } e)
        {
            return;
        }

        var contents = _contents with { Passwords = [.. _contents.Passwords.Where(p => p.Id != e.Id), e.WithDeleted(_clock())] };
        if (await SaveAsync(contents))
        {
            ListPasswords();
            Message = $"Moved {e.Title} to the recycle bin.";
            SyncAfterChange();
        }
    }

    private void EndEdit()
    {
        IsEditingPassword = false;
        IsAskingDeletePassword = false;
        _editingId = null;
        EditPassword = string.Empty;
        IsEditPasswordShown = false;
    }
}
