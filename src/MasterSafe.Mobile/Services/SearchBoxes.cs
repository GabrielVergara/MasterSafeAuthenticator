// File:    SearchBoxes.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace MasterSafe.Mobile.Services;

/// <summary>
/// Search boxes (<c>Classes="search clearButton"</c>) show an x that empties them, and Esc empties them too. Esc in an
/// empty box is left to the page, so it still closes or goes back there.
/// </summary>
public static class SearchBoxes
{
    private static bool _installed;

    /// <summary>Handles Esc in every search box. Safe to call more than once.</summary>
    public static void Install()
    {
        if (_installed)
        {
            return;
        }

        _installed = true;
        InputElement.KeyDownEvent.AddClassHandler<TextBox>((box, e) => OnKeyDown(box, e), RoutingStrategies.Tunnel);
    }

    /// <summary>Empties a search box on Esc; public so tests can call it.</summary>
    public static void OnKeyDown(TextBox box, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && box.Classes.Contains("search") && !string.IsNullOrEmpty(box.Text))
        {
            box.Clear();
            e.Handled = true;
        }
    }
}
