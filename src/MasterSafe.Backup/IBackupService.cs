// File:    IBackupService.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using MasterSafe.Core;
using MasterSafe.Crypto;

namespace MasterSafe.Backup;

/// <summary>
/// Destination for an encrypted vault backup.
/// </summary>
public interface IBackupProvider
{
    /// <summary>Human-readable provider name (e.g. "Local Folder").</summary>
    string Name { get; }

    /// <summary>Writes the encrypted backup bytes under the given file name.</summary>
    Task<string> UploadAsync(string fileName, byte[] encryptedContent, CancellationToken cancellationToken = default);

    /// <summary>Reads the encrypted backup bytes for the given file name.</summary>
    Task<byte[]> DownloadAsync(string fileName, CancellationToken cancellationToken = default);

    /// <summary>Lists available backup file names.</summary>
    Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Exports and imports encrypted <c>.sauth</c> vault backups. No plaintext export is ever produced.
/// </summary>
public interface IBackupService
{
    /// <summary>Exports accounts to an encrypted <c>.sauth</c> backup via the provider.</summary>
    Task<string> ExportAsync(
        IEnumerable<OtpAccount> accounts,
        SecretText masterPassword,
        IBackupProvider provider,
        CancellationToken cancellationToken = default);

    /// <summary>Exports everything in the vault to an encrypted <c>.sauth</c> file protected by <paramref name="password"/>.</summary>
    Task<string> ExportContentsAsync(
        VaultContents contents,
        SecretText password,
        IBackupProvider provider,
        CancellationToken cancellationToken = default);

    /// <summary>Reads an encrypted backup, in either format: everything, or accounts only from before 1.6.</summary>
    Task<VaultContents> ImportContentsAsync(
        string fileName,
        SecretText password,
        IBackupProvider provider,
        CancellationToken cancellationToken = default);

    /// <summary>Imports accounts from an encrypted <c>.sauth</c> backup via the provider.</summary>
    Task<IReadOnlyList<OtpAccount>> ImportAsync(
        string fileName,
        SecretText masterPassword,
        IBackupProvider provider,
        CancellationToken cancellationToken = default);
}
