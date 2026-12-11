// File:    AppServices.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using MasterSafe.Backup;

namespace MasterSafe.App.Services;

/// <summary>
/// The services the vault management and recovery screens need. When this is absent (design and test mode)
/// those screens show that they are not available.
/// </summary>
/// <param name="Paths">Where the app keeps its files.</param>
/// <param name="Catalog">The vault files and which one is in use.</param>
/// <param name="SettingsStore">Saved settings.</param>
/// <param name="Dialogs">File and folder pickers.</param>
/// <param name="RecoveryKeys">Creates and opens recovery key files.</param>
/// <param name="RecoveryBackups">Creates and reads recovery backups.</param>
public sealed record AppServices(
    AppPaths Paths,
    VaultCatalog Catalog,
    ISettingsStore SettingsStore,
    IFileDialogs Dialogs,
    RecoveryKeyService RecoveryKeys,
    RecipientBackupService RecoveryBackups)
{
    /// <summary>
    /// Called when the vault locks to make every secret left in memory unreadable (<see cref="MasterSafe.Core.SecretText.ForgetAll"/>).
    /// The key is shared by the whole program, so tests that run side by side replace it with an action that does nothing.
    /// </summary>
    public Action ForgetSecrets { get; init; } = MasterSafe.Core.SecretText.ForgetAll;
}
