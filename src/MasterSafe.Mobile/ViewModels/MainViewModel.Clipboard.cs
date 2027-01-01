// File:    MainViewModel.Clipboard.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Mobile.ViewModels;

/// <summary>The bar that counts down until a copied secret leaves the clipboard, with Clear now.</summary>
public partial class MainViewModel
{
    private DateTimeOffset _clipboardClearsAt;
    private TimeSpan _clipboardWait;

    /// <summary>True while a copied secret waits to be removed from the clipboard.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearClipboardNowCommand))]
    private bool _isClipboardCounting;

    /// <summary>The share of the wait that is left, from 1 down to 0.</summary>
    [ObservableProperty]
    private double _clipboardFraction;

    /// <summary>What the bar says, for example "The clipboard clears in 24 s."</summary>
    [ObservableProperty]
    private string _clipboardText = string.Empty;

    /// <summary>Starts (or restarts) the bar for a secret that was just copied.</summary>
    private void StartClipboardCountdown()
    {
        _clipboardWait = ClipboardTime;
        _clipboardClearsAt = _clock() + _clipboardWait;
        IsClipboardCounting = true;
        UpdateClipboardCountdown();
    }

    /// <summary>Moves the bar on; called every second with the codes.</summary>
    private void UpdateClipboardCountdown()
    {
        if (!IsClipboardCounting)
        {
            return;
        }

        var left = _clipboardClearsAt - _clock();
        if (left <= TimeSpan.Zero)
        {
            IsClipboardCounting = false;
            Message = "The clipboard was cleared.";
            return;
        }

        ClipboardFraction = Math.Clamp(left / _clipboardWait, 0, 1);
        ClipboardText = string.Format(System.Globalization.CultureInfo.CurrentCulture, Loc.T("The clipboard clears in {0} s."),
            (int)Math.Ceiling(left.TotalSeconds));
    }

    [RelayCommand(CanExecute = nameof(IsClipboardCounting))]
    private void ClearClipboardNow()
    {
        _clipboardTimer?.Cancel();
        _platform.ClearClipboard();
        IsClipboardCounting = false;
        Message = "The clipboard was cleared.";
    }
}
