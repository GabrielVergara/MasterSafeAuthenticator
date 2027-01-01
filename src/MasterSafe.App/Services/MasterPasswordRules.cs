// File:    MasterPasswordRules.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using MasterSafe.Core;

namespace MasterSafe.App.Services;

/// <summary>
/// What every new master password must pass, wherever it is chosen (a new vault, Change master password, or a reset with
/// the recovery key): the length and strength rules, and, only when the breach check is allowed in Settings, not being in
/// known data breaches.
/// </summary>
public static class MasterPasswordRules
{
    /// <summary>Why a new master password is too weak, or null when it is long and strong enough.</summary>
    public static string? WhyWeak(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length < ViewModels.LoginViewModel.MinPasswordLength)
        {
            return $"The new master password must be at least {ViewModels.LoginViewModel.MinPasswordLength} characters.";
        }

        return PasswordStrength.Evaluate(password).Score < ViewModels.LoginViewModel.MinCreateScore
            ? "That master password is too easy to guess. Use a longer phrase of several words, or a longer mix of letters, digits and symbols."
            : null;
    }

    /// <summary>
    /// Asks the breach check about a new master password. Returns why it should not be used, or null when it was not
    /// found, the check is off, or the service could not be reached (a new password is never blocked by the network).
    /// </summary>
    /// <param name="password">The new master password.</param>
    /// <param name="count">The breach check, or null when it is not allowed.</param>
    public static async Task<string?> WhyBreachedAsync(SecretText password, Func<SecretText, Task<int>>? count)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (count is null || password.IsEmpty)
        {
            return null;
        }

        try
        {
            var seen = await count(password);
            return seen > 0
                ? $"This password was found {seen:N0} times in known data breaches, so attackers try it early. Choose another master password."
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }
}
