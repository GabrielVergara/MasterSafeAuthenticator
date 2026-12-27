// File:    AppTheme.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.App;

/// <summary>Theme options surfaced in settings.</summary>
public enum AppTheme
{
    System,
    Light,
    Dark,

    /// <summary>Black and white with strong borders, for people who need maximum contrast.</summary>
    HighContrast,
}

/// <summary>
/// The colour of the light and dark themes. Blue, with orange for warnings, stays apart for people with red-green or
/// blue-yellow colour blindness. High contrast keeps its own colours. The phone offers the same.
/// </summary>
public enum AppColour
{
    Teal,
    Blue,
}
