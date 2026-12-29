// File:    OtpItemViewModel.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using CommunityToolkit.Mvvm.ComponentModel;
using MasterSafe.App.Services;
using MasterSafe.Core;

namespace MasterSafe.App.ViewModels;

/// <summary>
/// A single account tile on the dashboard: issuer, live OTP code and progress to next refresh.
/// </summary>
public sealed partial class OtpItemViewModel : ViewModelBase
{
    private readonly OtpAccount _account;

    /// <summary>The site's icon, from a password of the same site; null for the letter.</summary>
    [ObservableProperty]
    private string? _iconPng;

    /// <summary>How long a code stays shown after it was clicked.</summary>
    public static readonly TimeSpan RevealTime = TimeSpan.FromSeconds(20);

    private DateTimeOffset _now;
    private DateTimeOffset _hideAt;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayCode))]
    private string _code = string.Empty;

    /// <summary>True while the code is covered until it is clicked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayCode), nameof(IsCovered), nameof(RevealText))]
    private bool _isHidden;

    /// <summary>True when the "show code" button is offered.</summary>
    [ObservableProperty]
    private bool _canHide;

    /// <summary>True when the code is shown as dots.</summary>
    public bool IsCovered => IsHidden;

    /// <summary>The text of the button that shows or hides the code.</summary>
    public string RevealText => IsHidden ? "Show code" : "Hide code";

    /// <summary>Shows a hidden code for a short time, or hides it again.</summary>
    public void ToggleReveal()
    {
        IsHidden = !IsHidden;
        _hideAt = _now + RevealTime;
    }

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimerText))]
    private int _secondsRemaining;

    /// <summary>The last seconds of a code, when the ring warns that a new code is coming.</summary>
    public const int EndingSeconds = 5;

    /// <summary>True in the last seconds of a time-based code.</summary>
    [ObservableProperty]
    private bool _isEndingSoon;

    /// <summary>True for a time-based code, which has a timer. A counter-based code changes only when asked.</summary>
    public bool IsTimed => _account.Type == OtpType.Totp;

    /// <summary>True for a counter-based (HOTP) code, which moves on only when the user asks for the next one.</summary>
    public bool IsCounterBased => _account.Type == OtpType.Hotp;

    /// <summary>The counter of a counter-based code, in words.</summary>
    public string CounterText => string.Format(System.Globalization.CultureInfo.CurrentCulture, Loc.T("Counter: {0}"), _account.Counter);

    /// <summary>The time left in words, for screen readers.</summary>
    public string TimerText => string.Format(System.Globalization.CultureInfo.CurrentCulture, Loc.T("{0} seconds until the next code"), SecondsRemaining);

    public OtpItemViewModel(OtpAccount account)
    {
        _account = account ?? throw new ArgumentNullException(nameof(account));
    }

    public Guid Id => _account.Id;

    /// <summary>The underlying account model.</summary>
    public OtpAccount Account => _account;

    public string Issuer => string.IsNullOrEmpty(_account.Issuer) ? "(no issuer)" : _account.Issuer;

    public string Label => _account.Label;

    /// <summary>The group of the account; empty for none.</summary>
    public string Group => _account.Group;

    /// <summary>True when the account is in a group.</summary>
    public bool HasGroup => _account.Group.Length > 0;

    public int Period => _account.Period;

    /// <summary>Recomputes the code and progress for the supplied time.</summary>
    public void Update(DateTimeOffset now)
    {
        _now = now;
        if (CanHide && !IsHidden && now >= _hideAt)
        {
            IsHidden = true;
        }

        Code = _account.GenerateCode(now);

        if (_account.Type == OtpType.Totp)
        {
            SecondsRemaining = TotpGenerator.RemainingSeconds(now, _account.Period);
            Progress = (double)SecondsRemaining / _account.Period;
            IsEndingSoon = SecondsRemaining <= EndingSeconds;
        }
        else
        {
            SecondsRemaining = 0;
            Progress = 1.0;
            IsEndingSoon = false;
        }
    }

    /// <summary>The formatted code grouped for readability, e.g. "123 456".</summary>
    public string DisplayCode => IsHidden
        ? (Code.Length == 6 ? "••• •••" : new string('•', Code.Length))
        : Code.Length == 6 ? $"{Code[..3]} {Code[3..]}" : Code;
}
