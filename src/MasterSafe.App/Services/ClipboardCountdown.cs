// File:    ClipboardCountdown.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MasterSafe.App.Services;

/// <summary>
/// The bar at the bottom of the window that counts down until a copied secret leaves the clipboard, with a button to
/// clear it at once. It is ticked once a second while shown. Screen readers hear only <see cref="Announcement"/>, the
/// result at the end, not every second (the copy message already said how long the wait is).
/// </summary>
/// <param name="clock">Milliseconds that only go forward, so a changed clock does not change the wait.</param>
public sealed partial class ClipboardCountdown(ElapsedClock clock) : ObservableObject
{
    /// <summary>How long the result stays on the bar after the wait.</summary>
    public static readonly TimeSpan ResultTime = TimeSpan.FromSeconds(5);

    private long _start;
    private long _doneAt;
    private TimeSpan _total;

    /// <summary>The bar of the window.</summary>
    public static ClipboardCountdown Shared { get; } = new(ElapsedClock.System);

    /// <summary>Clears the copied secret now; set by the clipboard code.</summary>
    public Func<Task>? ClearNow { get; set; }

    /// <summary>True while a copied secret waits to be cleared.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    [NotifyCanExecuteChangedFor(nameof(ClearAtOnceCommand))]
    private bool _isCounting;

    /// <summary>True while the result of the last wait is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    private bool _isShowingResult;

    /// <summary>The share of the wait that is left, from 1 down to 0.</summary>
    [ObservableProperty]
    private double _fraction;

    /// <summary>What the bar says.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>How the last wait ended, shown and told to screen readers.</summary>
    [ObservableProperty]
    private string _announcement = string.Empty;

    /// <summary>Whole seconds left, rounded up.</summary>
    public int SecondsLeft { get; private set; }

    /// <summary>True while the bar should be shown.</summary>
    public bool IsVisible => IsCounting || IsShowingResult;

    /// <summary>True while the bar needs a tick every second.</summary>
    public bool NeedsTicks => IsVisible;

    /// <summary>Starts (or restarts) the countdown for a secret that was just copied.</summary>
    public void Start(TimeSpan total)
    {
        _start = clock.Now();
        _total = total <= TimeSpan.Zero ? TimeSpan.FromSeconds(1) : total;
        IsShowingResult = false;
        Announcement = string.Empty;
        IsCounting = true;
        Tick();
    }

    /// <summary>Moves the bar on; called once a second while <see cref="NeedsTicks"/>.</summary>
    public void Tick()
    {
        if (IsCounting)
        {
            var left = _total - clock.Since(_start);
            var seconds = Math.Max(0, (int)Math.Ceiling(left.TotalSeconds));
            Fraction = Math.Clamp(left / _total, 0, 1);
            if (seconds != SecondsLeft || Text.Length == 0)
            {
                SecondsLeft = seconds;
                Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, Loc.T("The clipboard clears in {0} s."), seconds);
            }
        }
        else if (IsShowingResult && clock.Since(_doneAt) >= ResultTime)
        {
            IsShowingResult = false;
        }
    }

    /// <summary>Shows how the wait ended: true when cleared, false when something else was there, null when the clipboard stayed busy.</summary>
    public void Finish(bool? cleared)
    {
        if (!IsCounting)
        {
            return;
        }

        IsCounting = false;
        Fraction = 0;
        SecondsLeft = 0;
        IsShowingResult = true;
        Announcement = Loc.T(cleared switch
        {
            true => "The clipboard was cleared.",
            false => "The clipboard holds something else now, so it was left alone.",
            null => "The clipboard could not be cleared: another program is using it. Copy something else to replace it.",
        });
        _doneAt = clock.Now();
    }

    [RelayCommand(CanExecute = nameof(IsCounting))]
    private Task ClearAtOnce() => ClearNow?.Invoke() ?? Task.CompletedTask;
}
