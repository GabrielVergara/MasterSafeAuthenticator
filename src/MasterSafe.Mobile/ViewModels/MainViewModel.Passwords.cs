// File:    MainViewModel.Passwords.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Core;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>The passwords from the vault, to look up and copy. Adding and changing them is done on the computer for now.</summary>
public sealed partial class MainViewModel
{
    public ObservableCollection<PasswordRow> Passwords { get; } = [];

    /// <summary>The sign-in codes of the open password's site, to copy or to read and type on another device.</summary>
    public ObservableCollection<CodeRow> OpenCodes { get; } = [];

    public bool HasOpenCodes => OpenCodes.Count > 0;

    /// <summary>The fields of the open password.</summary>
    public ObservableCollection<FieldRow> OpenFields { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPasswordOpen), nameof(OpenNotes), nameof(HasOpenNotes), nameof(OpenTitle))]
    private PasswordRow? _openPassword;

    public bool IsPasswordOpen => OpenPassword is not null;

    public string OpenTitle => OpenPassword?.Title ?? string.Empty;

    public string OpenNotes => OpenPassword?.Entry.Notes ?? string.Empty;

    public bool HasOpenNotes => OpenNotes.Length > 0;

    public bool HasNoPasswords => Passwords.Count == 0;

    [RelayCommand]
    private void OpenEntry(PasswordRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var e = row.Entry;
        OpenFields.Clear();
        AddField("User name", e.UserName, false);
        AddField("Password", e.Password, true);
        AddField("Website", e.Url, false);
        foreach (var field in e.Fields)
        {
            AddField(field.Name, field.Value, field.IsSecret);
        }

        OpenCodes.Clear();
        foreach (var account in SiteCodes.ForEntry(_contents.Accounts, e))
        {
            var code = new CodeRow(account);
            code.Update(_clock());
            OpenCodes.Add(code);
        }

        OnPropertyChanged(nameof(HasOpenCodes));
        OpenPassword = row;
        Message = null;
    }

    [RelayCommand]
    private void CloseEntry()
    {
        OpenFields.Clear();
        OpenCodes.Clear();
        OnPropertyChanged(nameof(HasOpenCodes));
        OpenPassword = null;
    }

    [RelayCommand]
    private void CopyField(FieldRow field)
    {
        ArgumentNullException.ThrowIfNull(field);
        _platform.CopySecret(field.Value.Reveal());
        Message = $"Copied the {field.Name.ToLowerInvariant()}. It is removed from the clipboard in {ClipboardTime.TotalSeconds:0} seconds.";
        ClearClipboardLater();
    }

    [RelayCommand]
    private static void ToggleField(FieldRow field) => field.IsShown = !field.IsShown;

    private void AddField(string name, SecretText value, bool secret)
    {
        if (!value.IsEmpty)
        {
            OpenFields.Add(new FieldRow(name, value, secret));
        }
    }

    // After a sync the open password stays open, with what the sync brought.
    private void ListPasswords()
    {
        var openId = OpenPassword?.Entry.Id;
        CloseEntry();
        Passwords.Clear();
        foreach (var entry in _contents.Passwords.Where(p => !p.IsDeleted).OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            Passwords.Add(new PasswordRow(entry));
        }

        if (Passwords.FirstOrDefault(r => r.Entry.Id == openId) is { } again)
        {
            OpenEntry(again);
        }

        OnPropertyChanged(nameof(HasNoPasswords));
    }
}

/// <summary>One password in the list.</summary>
public sealed partial class PasswordRow(PasswordEntry entry) : ObservableObject
{
    public PasswordEntry Entry { get; } = entry;
    public string Title { get; } = entry.Title;
    public string Initial => Avatar.InitialOf(Title);
    public Avalonia.Media.IBrush AvatarBrush => Avatar.BrushFor(Title);
    public Avalonia.Media.Imaging.Bitmap? Icon { get; } = Avatar.Picture(entry.IconPng);
    public bool HasIcon => Icon is not null;
    public string Detail { get; } = string.Join(" · ", new[] { entry.UserName, entry.Folder }.Where(s => s.Length > 0));

    [ObservableProperty]
    private bool _isVisible = true;

    public bool Matches(string text)
        => Title.Contains(text, StringComparison.CurrentCultureIgnoreCase)
        || Entry.UserName.Contains(text, StringComparison.CurrentCultureIgnoreCase)
        || Entry.Url.Contains(text, StringComparison.CurrentCultureIgnoreCase)
        || Entry.Folder.Contains(text, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>One field of an open password. Secret fields stay hidden until shown.</summary>
public sealed partial class FieldRow(string name, SecretText value, bool isSecret) : ObservableObject
{
    public string Name { get; } = name;
    public SecretText Value { get; } = value;
    public bool IsSecret { get; } = isSecret;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Shown))]
    private bool _isShown;

    public string Shown => IsSecret && !IsShown ? "••••••••" : Value.Reveal();
}
