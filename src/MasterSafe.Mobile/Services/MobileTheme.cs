// File:    MobileTheme.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia;
using Avalonia.Platform;
using Avalonia.Styling;

namespace MasterSafe.Mobile.Services;

/// <summary>
/// The phone's look: light, dark, the phone's own, or high contrast, in MasterSafe's teal or in blue. Blue, with orange
/// for warnings, stays apart for people with red-green or blue-yellow colour blindness, where teal and red can look alike.
/// The same choices as on the computer.
/// </summary>
public static class MobileTheme
{
    public static readonly ThemeVariant BlueLight = new("BlueLight", ThemeVariant.Light);
    public static readonly ThemeVariant BlueDark = new("BlueDark", ThemeVariant.Dark);
    public static readonly ThemeVariant HighContrast = new("HighContrast", ThemeVariant.Dark);

    /// <summary>The modes offered.</summary>
    public static readonly IReadOnlyList<string> Modes = ["System", "Light", "Dark", "HighContrast"];

    /// <summary>The colours offered.</summary>
    public static readonly IReadOnlyList<string> Colours = ["Teal", "Blue"];

    private static string _mode = "System";
    private static string _colour = "Teal";
    private static bool _listening;

    /// <summary>A known mode, else System.</summary>
    public static string ModeOf(string? mode) => mode is not null && Modes.Contains(mode) ? mode : "System";

    /// <summary>A known colour, else Teal.</summary>
    public static string ColourOf(string? colour) => colour is not null && Colours.Contains(colour) ? colour : "Teal";

    /// <summary>The variant for a mode and colour; <paramref name="systemIsDark"/> settles System.</summary>
    public static ThemeVariant VariantFor(string? mode, string? colour, bool systemIsDark)
    {
        var dark = ModeOf(mode) switch
        {
            "HighContrast" => (bool?)null,
            "Light" => false,
            "Dark" => true,
            _ => systemIsDark,
        };
        var blue = ColourOf(colour) == "Blue";
        return dark switch
        {
            null => HighContrast,
            true => blue ? BlueDark : ThemeVariant.Dark,
            false => blue ? BlueLight : ThemeVariant.Light,
        };
    }

    /// <summary>Applies the choice to the app, and follows the phone when it switches between light and dark.</summary>
    public static void Apply(string? mode, string? colour)
    {
        _mode = ModeOf(mode);
        _colour = ColourOf(colour);
        if (Application.Current is not { } app)
        {
            return;
        }

        // Themes belong to the UI thread; from any other thread the change is passed on to it.
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Apply(_mode, _colour));
            return;
        }

        var platform = app.PlatformSettings;
        if (platform is not null && !_listening)
        {
            _listening = true;
            platform.ColorValuesChanged += (_, _) => Apply(_mode, _colour);
        }

        var systemIsDark = platform?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark;
        var systemHighContrast = platform?.GetColorValues().ContrastPreference == ColorContrastPreference.High;
        app.RequestedThemeVariant = _mode == "System" && systemHighContrast
            ? HighContrast
            : VariantFor(_mode, _colour, systemIsDark);
    }
}
