// File:    PasswordsViewModel.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.App.Services;
using MasterSafe.Core;
using MasterSafe.Crypto;

namespace MasterSafe.App.ViewModels;

/// <summary>
/// KeePass-style password manager page: searchable list plus an add/edit form with a generator.
/// </summary>
public sealed partial class PasswordsViewModel : ViewModelBase
{
    private readonly List<PasswordEntry> _all = [];
    private Guid? _editingId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _userName = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    /// <summary>
    /// The password of the entry being edited, while the box only shows it as dots. It becomes null when the user puts the
    /// focus in the box or reveals it, and from then on <see cref="Password"/> is what counts. So a password that is only
    /// looked at is never turned into a string.
    /// </summary>
    [ObservableProperty]
    private SecretText? _storedPassword;

    [ObservableProperty]
    private string _url = string.Empty;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private string _tags = string.Empty;

    [ObservableProperty]
    private string? _status;

    /// <summary>Entries matching the current search.</summary>
    public BulkObservableCollection<PasswordEntry> Entries { get; } = [];

    /// <summary>The same entries as rows with a check box, which is what the page shows.</summary>
    public BulkObservableCollection<PasswordRow> Rows { get; } = [];

    private readonly HashSet<Guid> _selected = [];

    /// <summary>How many of the shown entries are ticked.</summary>
    public int SelectedCount => _selected.Count;

    /// <summary>The text of the button that deletes the ticked entries.</summary>
    public string DeleteSelectedText => $"Delete selected ({SelectedCount})";

    /// <summary>True when at least one entry is ticked.</summary>
    public bool HasSelection => _selected.Count > 0;

    /// <summary>True while deleting the ticked entries waits for confirmation.</summary>
    [ObservableProperty]
    private bool _isConfirmingBulkDelete;

    /// <summary>Question shown while deleting the ticked entries waits for confirmation.</summary>
    public string BulkDeleteQuestion => IsInBin
        ? $"Delete {SelectedCount} selected {(SelectedCount == 1 ? "password" : "passwords")} for good? This cannot be undone."
        : $"Move {SelectedCount} selected {(SelectedCount == 1 ? "password" : "passwords")} to the recycle bin? You can restore {(SelectedCount == 1 ? "it" : "them")} for {PasswordVersion.BinRetentionDays} days.";

    /// <summary>Ticks all the entries that are currently shown.</summary>
    [RelayCommand]
    private void SelectAll()
    {
        foreach (var row in Rows)
        {
            row.IsSelected = true;
        }
    }

    /// <summary>Unticks everything.</summary>
    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var row in Rows)
        {
            row.IsSelected = false;
        }

        _selected.Clear();
        NotifySelectionChanged();
    }

    [RelayCommand]
    private void RequestDeleteSelected()
    {
        if (HasSelection)
        {
            PendingDelete = null;
            IsConfirmingBulkDelete = true;
            OnPropertyChanged(nameof(BulkDeleteQuestion));
        }
    }

    [RelayCommand]
    private void CancelDeleteSelected() => IsConfirmingBulkDelete = false;

    [RelayCommand]
    private void ConfirmDeleteSelected()
    {
        IsConfirmingBulkDelete = false;
        var ids = _selected.ToHashSet();
        var forGood = IsInBin;
        var removed = 0;
        if (forGood)
        {
            Forget(_all.Where(e => ids.Contains(e.Id) && e.IsDeleted));
            removed = _all.RemoveAll(e => ids.Contains(e.Id) && e.IsDeleted);
        }
        else
        {
            var now = DateTimeOffset.UtcNow;
            for (var i = 0; i < _all.Count; i++)
            {
                if (ids.Contains(_all[i].Id) && !_all[i].IsDeleted)
                {
                    _all[i] = _all[i].WithDeleted(now);
                    removed++;
                }
            }
        }

        _selected.Clear();
        if (removed == 0)
        {
            NotifySelectionChanged();
            return;
        }

        var what = removed == 1 ? "password" : "passwords";
        Status = forGood ? $"Deleted {removed} {what} for good." : $"Moved {removed} {what} to the recycle bin.";
        PruneBlobs();
        ApplyFilter();
        EntriesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SelectionChanged(PasswordRow row)
    {
        if (row.IsSelected)
        {
            _selected.Add(row.Entry.Id);
        }
        else
        {
            _selected.Remove(row.Entry.Id);
        }

        if (_selected.Count == 0)
        {
            IsConfirmingBulkDelete = false;
        }

        NotifySelectionChanged();
    }

    private void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(DeleteSelectedText));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(BulkDeleteQuestion));
    }

    /// <summary>The entry waiting for the user to confirm its deletion.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingDelete))]
    private PasswordEntry? _pendingDelete;

    /// <summary>True while a deletion waits for confirmation.</summary>
    public bool HasPendingDelete => PendingDelete is not null;

    [RelayCommand]
    private void RequestDelete(PasswordEntry? entry) => PendingDelete = entry;

    [RelayCommand]
    private void CancelDelete() => PendingDelete = null;

    [RelayCommand]
    private void ConfirmDelete()
    {
        var entry = PendingDelete;
        PendingDelete = null;
        Delete(entry);
    }

    /// <summary>True when no entries match, so the view can show its empty state.</summary>
    public bool IsEmpty => Entries.Count == 0;

    /// <summary>Creates the view model and keeps <see cref="IsEmpty"/> in sync with the entries.</summary>
    public PasswordsViewModel()
    {
        Entries.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Raised after an entry is added, updated or deleted so the vault can be saved.</summary>
    public event EventHandler? EntriesChanged;

    /// <summary>Raised when the view should copy text to the clipboard (and clear it later).</summary>
    public event EventHandler<SecretText>? CopyRequested;

    /// <summary>Replaces all entries and empty folders (used when the vault is unlocked).</summary>
    public void Load(
        IEnumerable<PasswordEntry> entries,
        IEnumerable<string>? folders = null,
        IReadOnlyDictionary<Guid, byte[]>? attachments = null,
        IReadOnlyDictionary<string, string>? folderIcons = null,
        IEnumerable<Tombstone>? tombstones = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        LoadTombstones(tombstones);
        ClearBlobs();
        _all.Clear();
        _all.AddRange(entries.Select(WithCleanFolder));
        PurgeOldBinEntries();
        foreach (var attachment in _all.SelectMany(e => e.Attachments))
        {
            if (attachments is not null && attachments.TryGetValue(attachment.Id, out var bytes))
            {
                _blobs[attachment.Id] = bytes;
            }
        }

        _icons.Clear();
        foreach (var (path, key) in folderIcons ?? new Dictionary<string, string>())
        {
            var clean = FolderPath.Normalize(path);
            if (clean.Length > 0 && FolderIconCatalog.IsKnown(key))
            {
                _icons[clean] = key;
            }
        }

        _emptyFolders.Clear();
        foreach (var folder in (folders ?? []).Select(FolderPath.Normalize).Where(f => f.Length > 0))
        {
            _emptyFolders.Add(folder);
        }

        _selected.Clear();
        IsConfirmingBulkDelete = false;
        SelectedNode = null;
        ApplyFilter(null);
        ClearForm();
    }

    /// <summary>A vault file is untrusted, so a folder path in it is cleaned up before it is used.</summary>
    private static PasswordEntry WithCleanFolder(PasswordEntry entry)
    {
        var clean = FolderPath.Normalize(entry.Folder);
        return clean == entry.Folder ? entry : entry.WithCleanedFolder(clean);
    }

    /// <summary>
    /// Adds several entries (with their attachments, when supplied) and saves once. Returns how many attachments
    /// were left out because of the size limits.
    /// </summary>
    public int AddRange(IEnumerable<PasswordEntry> entries, IReadOnlyDictionary<Guid, byte[]>? attachments = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var before = _all.Count;
        var (fitted, dropped) = FitAttachments(entries.Select(WithCleanFolder), attachments);
        _all.AddRange(fitted);
        if (_all.Count > before)
        {
            ApplyFilter();
            EntriesChanged?.Invoke(this, EventArgs.Empty);
        }

        return dropped;
    }

    /// <summary>Returns a copy of all entries for persistence.</summary>
    public IReadOnlyList<PasswordEntry> Snapshot() => _all.ToList();

    partial void OnSearchTextChanged(string value)
    {
        // A tick on an entry that the new search hides could delete something the user can no longer see.
        _selected.Clear();
        IsConfirmingBulkDelete = false;

        // Typing changes which entries show, not the folders, so they are left alone.
        FilterEntries();
    }

    [RelayCommand]
    private void Generate()
    {
        StoredPassword = null;
        Password = PasswordGenerator.Generate();
    }

    [RelayCommand]
    private void Save()
    {
        var entry = new PasswordEntry
        {
            Id = _editingId ?? Guid.NewGuid(),
            Title = Title.Trim(),
            UserName = UserName.Trim(),
            Password = StoredPassword ?? SecretText.From(Password),
            Url = Url.Trim(),
            Notes = Notes,
            Tags = Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Folder = FolderPath.Normalize(FormFolder?.Path),
            Attachments = FormAttachments.Select(r => r.Attachment).ToList(),
            Kind = FormKind.Kind,
            Fields = FieldsFromForm(),
            ExpiresUtc = FormExpires is { } date ? new DateTimeOffset(DateTime.SpecifyKind(date.Date.AddHours(12), DateTimeKind.Utc)) : null,
            IconPng = _formIcon,
            ModifiedUtc = DateTimeOffset.UtcNow,
        };

        if (!entry.IsValid(out var error))
        {
            Status = error;
            return;
        }

        var index = _all.FindIndex(e => e.Id == entry.Id);
        if (index >= 0)
        {
            entry = entry.WithHistory(BuildHistory(_all[index], entry));
        }

        if (index >= 0)
        {
            _all[index] = entry;
        }
        else
        {
            _all.Add(entry);
        }

        Status = $"Saved {entry.Title}.";
        ClearForm();
        ApplyFilter();
        EntriesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows an entry in the form (used by the health page). Does nothing for an unknown or deleted entry.</summary>
    public void EditEntryById(Guid id)
    {
        var entry = _all.Find(e => e.Id == id && !e.IsDeleted);
        if (entry is null)
        {
            return;
        }

        SearchText = string.Empty;
        SelectedNode = FolderNodes.FirstOrDefault(n => n.Path is null && !n.IsBin) ?? SelectedNode;
        EditCommand.Execute(entry);
    }

    /// <summary>The authenticator codes, from the codes page, so an open password can show the code of its site.</summary>
    public Func<IEnumerable<OtpItemViewModel>>? CodeSource { get; set; }

    /// <summary>Copies a code the way the codes page does (with its clipboard rules).</summary>
    public System.Windows.Input.ICommand? CopyCodeAction { get; set; }

    /// <summary>The codes of the open password's site.</summary>
    public System.Collections.ObjectModel.ObservableCollection<OtpItemViewModel> SiteCodeItems { get; } = [];

    public bool HasSiteCodes => SiteCodeItems.Count > 0;

    [RelayCommand]
    private void CopySiteCode(OtpItemViewModel? item)
    {
        if (item is not null && CopyCodeAction?.CanExecute(item) == true)
        {
            CopyCodeAction.Execute(item);
        }
    }

    private void ShowSiteCodes(PasswordEntry? entry)
    {
        SiteCodeItems.Clear();
        if (entry is not null && CodeSource?.Invoke() is { } items)
        {
            var list = items.ToList();
            var ids = SiteCodes.ForEntry(list.Select(i => i.Account), entry).Select(a => a.Id).ToHashSet();
            foreach (var item in list.Where(i => ids.Contains(i.Id)))
            {
                SiteCodeItems.Add(item);
            }
        }

        OnPropertyChanged(nameof(HasSiteCodes));
    }

    [RelayCommand]
    private void Edit(PasswordEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        ShowSiteCodes(entry);
        _editingId = entry.Id;
        SetCurrent(entry);
        Title = entry.Title;
        UserName = entry.UserName;
        Password = string.Empty;
        StoredPassword = entry.Password.IsEmpty ? null : entry.Password;
        Url = entry.Url;
        Notes = entry.Notes;
        Tags = string.Join(", ", entry.Tags);
        FormFolder = ChoiceFor(entry.Folder) ?? FolderChoices.FirstOrDefault();
        FormAttachments.Clear();
        foreach (var attachment in entry.Attachments)
        {
            FormAttachments.Add(new AttachmentRow(attachment));
        }

        ShowHistory(entry);
        ShowExtras(entry);

        PruneBlobs();
        Status = $"Editing {entry.Title}.";
    }

    [RelayCommand]
    private void Delete(PasswordEntry? entry)
    {
        var index = entry is null ? -1 : _all.FindIndex(e => e.Id == entry.Id);
        if (index < 0)
        {
            return;
        }

        var current = _all[index];
        if (current.IsDeleted)
        {
            Forget([current]);
            _all.RemoveAt(index);
            Status = $"Deleted {current.Title} for good.";
        }
        else
        {
            _all[index] = current.WithDeleted(DateTimeOffset.UtcNow);
            Status = $"Moved {current.Title} to the recycle bin. You can restore it for {PasswordVersion.BinRetentionDays} days.";
        }

        PruneBlobs();
        ApplyFilter();
        EntriesChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CopyPassword(PasswordEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        CopyRequested?.Invoke(this, entry.Password);
        Status = $"Copied password for {entry.Title}. The clipboard clears in {ClipboardPolicy.ClearAfterText}.";
    }

    [RelayCommand]
    private void CopyUserName(PasswordEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        CopyRequested?.Invoke(this, SecretText.From(entry.UserName));
        Status = $"Copied user name for {entry.Title}.";
    }

    [RelayCommand]
    private void ClearForm()
    {
        _editingId = null;
        ShowSiteCodes(null);
        Title = UserName = Password = Url = Notes = Tags = string.Empty;
        StoredPassword = null;
        ClearExtras();
        FormFolder = ChoiceFor(SelectedNode?.Path ?? string.Empty) ?? FolderChoices.FirstOrDefault();
        FormAttachments.Clear();
        FormHistory.Clear();
        OnPropertyChanged(nameof(HasHistory));
        PruneBlobs();
    }

    /// <summary>Refreshes the folder list and the shown entries, keeping the selected folder (or the recycle bin).</summary>
    private void ApplyFilter() => ApplyFilter(SelectedNode?.Path, SelectedNode?.IsBin == true);

    /// <summary>Refreshes the folder list and the shown entries, selecting <paramref name="folder"/> (null is "All passwords").</summary>
    private void ApplyFilter(string? folder, bool bin = false)
    {
        RebuildFolders(folder, bin);
        RebuildTags();
        FilterEntries();
    }

    private void FilterEntries()
    {
        var q = SearchText.Trim();
        var folder = SelectedNode?.Path;
        var inBin = SelectedNode?.IsBin == true;
        _selected.IntersectWith(_all.Select(e => e.Id));
        var shown = Sorted(_all
            .Where(e => e.IsDeleted == inBin)
            .Where(e => folder is null || FolderPath.IsInside(e.Folder, folder))
            .Where(MatchesTag)
            .Where(e => q.Length == 0
                || e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Folder.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.UserName.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Url.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))
                || e.Fields.Any(f => f.Name.Contains(q, StringComparison.OrdinalIgnoreCase))), inBin)
            .ToList();

        // The next letter often leaves the same entries. Then the screen has nothing to redo.
        var same = shown.Count == Rows.Count && _selected.Count == 0 && !Rows.Any(r => r.IsSelected)
            && shown.Select((e, i) => ReferenceEquals(e, Rows[i].Entry)).All(match => match);
        if (!same)
        {
            Entries.ReplaceAll(shown);
            Rows.ReplaceAll(shown.Select(e => new PasswordRow(e, _selected.Contains(e.Id), SelectionChanged) { IsCurrent = e.Id == _currentId }));
        }

        NotifySelectionChanged();
    }
}

/// <summary>One entry in the list with its check box.</summary>
public sealed partial class PasswordRow(PasswordEntry entry, bool isSelected, Action<PasswordRow> changed) : ObservableObject
{
    /// <summary>The entry.</summary>
    public PasswordEntry Entry { get; } = entry;

    /// <summary>True while the entry is in the recycle bin.</summary>
    public bool IsDeleted => Entry.IsDeleted;

    /// <summary>True while the entry is in use (not in the recycle bin).</summary>
    public bool IsActive => !Entry.IsDeleted;

    /// <summary>True for an item that has a password to copy.</summary>
    public bool HasPassword => IsActive && Entry.Password.Length > 0;

    /// <summary>True for an item that has a user name to copy.</summary>
    public bool HasUserName => IsActive && Entry.UserName.Length > 0;

    /// <summary>The kind of item in words, for notes, cards and identities.</summary>
    public string KindText => Entry.Kind switch
    {
        EntryKind.Note => "Secure note",
        EntryKind.Card => "Payment card",
        EntryKind.Identity => "Identity",
        _ => string.Empty,
    };

    /// <summary>True when the kind is worth showing.</summary>
    public bool ShowKind => Entry.Kind != EntryKind.Login;

    /// <summary>True when files are attached to the entry.</summary>
    public bool HasAttachments => Entry.Attachments.Count > 0;

    /// <summary>For example "2 attached files".</summary>
    public string AttachmentsText => Entry.Attachments.Count == 1 ? "1 attached file" : $"{Entry.Attachments.Count} attached files";

    /// <summary>True for the entry that keyboard shortcuts act on.</summary>
    [ObservableProperty]
    private bool _isCurrent;

    /// <summary>True while the entry is ticked.</summary>
    [ObservableProperty]
    private bool _isSelected = isSelected;

    partial void OnIsSelectedChanged(bool value) => changed(this);
}
