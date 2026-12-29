// File:    DashboardViewModel.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.App.Services;
using MasterSafe.Core;

namespace MasterSafe.App.ViewModels;

/// <summary>
/// Dashboard: lists accounts with auto-refreshing OTP codes and progress rings.
/// </summary>
public sealed partial class DashboardViewModel : ViewModelBase, IDisposable
{
    private readonly Func<DateTimeOffset> _timeProvider;
    private readonly DispatcherTimer? _timer;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string? _statusMessage;

    public BulkObservableCollection<OtpItemViewModel> Accounts { get; } = [];

    /// <summary>Raised when the view should copy a code to the clipboard (and clear it later).</summary>
    public event EventHandler<string>? CopyRequested;

    /// <summary>The account waiting for the user to confirm its deletion.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingDelete), nameof(PendingDeleteQuestion))]
    private OtpItemViewModel? _pendingDelete;

    /// <summary>True while a deletion waits for confirmation.</summary>
    public bool HasPendingDelete => PendingDelete is not null;

    /// <summary>The question asked before an account is deleted.</summary>
    public string PendingDeleteQuestion => $"Delete {PendingDelete?.Issuer}? You may lose access to that account if you cannot sign in to it another way.";

    [RelayCommand]
    private void RequestDelete(OtpItemViewModel? item) => PendingDelete = item;

    [RelayCommand]
    private void CancelDelete() => PendingDelete = null;

    [RelayCommand]
    private void ConfirmDelete()
    {
        var item = PendingDelete;
        PendingDelete = null;
        Delete(item);
    }

    /// <summary>True when there are no accounts, so the view can show its empty state.</summary>
    public bool IsEmpty => Accounts.Count == 0;

    /// <summary>Creates a dashboard. The timer is only started when <paramref name="startTimer"/> is true.</summary>
    public DashboardViewModel(Func<DateTimeOffset>? timeProvider = null, bool startTimer = true)
    {
        _timeProvider = timeProvider ?? (() => DateTimeOffset.UtcNow);
        Accounts.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsEmpty));
            RebuildShown();
            OnPropertyChanged(nameof(ShowSearch));
        };

        if (startTimer && Dispatcher.UIThread.CheckAccess())
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, _) => Refresh();
            _timer.Start();
        }
    }

    /// <summary>Loads accounts into the dashboard and renders an initial code.</summary>
    public void Load(IEnumerable<OtpAccount> accounts, IEnumerable<MasterSafe.Crypto.Tombstone>? tombstones = null)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        _tombstones.Clear();
        foreach (var tombstone in tombstones ?? [])
        {
            _tombstones[tombstone.Id] = tombstone.DeletedUtc;
        }

        Accounts.ReplaceAll(accounts.Select(NewItem));
        RebuildGroups();

        Refresh();
    }

    /// <summary>Raised after an account is added or removed so the vault can be saved.</summary>
    public event EventHandler? AccountsChanged;

    /// <summary>Adds an account and notifies listeners.</summary>
    public void Add(OtpAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Accounts.Add(NewItem(account));
        RebuildGroups();
        Refresh();
        StatusMessage = $"Added {account.Issuer}.";
        AccountsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Adds several accounts and saves once.</summary>
    public void AddRange(IEnumerable<OtpAccount> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var added = accounts.Select(NewItem).ToList();
        Accounts.AddRange(added);
        if (added.Count > 0)
        {
            RebuildGroups();
            Refresh();
            AccountsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void Delete(OtpItemViewModel? item)
    {
        if (item is null || !Accounts.Remove(item))
        {
            return;
        }

        _tombstones[item.Id] = _timeProvider();
        RebuildGroups();
        StatusMessage = $"Deleted {item.Issuer}.";
        AccountsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Recomputes all codes for the current time.</summary>
    public void Refresh()
    {
        var now = _timeProvider();
        foreach (var item in Accounts)
        {
            item.Update(now);
        }
    }

    /// <summary>
    /// Moves a counter-based (HOTP) account on to its next code, after the one shown was used, and saves the vault.
    /// The counter only goes up, here and in sync, so a used code is never shown again.
    /// </summary>
    [RelayCommand]
    private void NextCode(OtpItemViewModel? item)
    {
        var index = item is null || !item.IsCounterBased ? -1 : Accounts.IndexOf(item);
        if (index < 0)
        {
            return;
        }

        if (item!.Account.Counter == long.MaxValue)
        {
            StatusMessage = "This account has no more codes.";
            return;
        }

        PendingDelete = null;
        var next = NewItem(item.Account.WithCounter(item.Account.Counter + 1));
        Accounts[index] = next;
        if (Editing == item)
        {
            Editing = null;
        }

        Refresh();
        if (!item.IsHidden && next.IsHidden)
        {
            // A code the user had shown stays shown, for the usual short time.
            next.ToggleReveal();
        }

        StatusMessage = $"Next code for {item.Issuer}.";
        AccountsChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CopyCode(OtpItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        CopyRequested?.Invoke(this, item.Code);
        StatusMessage = $"Copied code for {item.Issuer}. The clipboard clears in {ClipboardPolicy.ClearAfterText}.";
    }

    public void Dispose()
    {
        _timer?.Stop();
    }
}
