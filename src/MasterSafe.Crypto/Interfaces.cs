// File:    Interfaces.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Crypto;

/// <summary>
/// Derives a key-encryption-key (KEK) from a master password.
/// </summary>
public interface IMasterPasswordService
{
    /// <summary>
    /// Derives a 32-byte KEK from the password and salt using Argon2id.
    /// </summary>
    byte[] DeriveKey(MasterSafe.Core.SecretText masterPassword, byte[] salt, Argon2Parameters? parameters = null);

    /// <summary>Generates a cryptographically secure random salt.</summary>
    byte[] GenerateSalt(int length = 32);
}

/// <summary>
/// Authenticated encryption of arbitrary payloads using AES-256-GCM.
/// </summary>
public interface IEncryptionService
{
    /// <summary>Encrypts <paramref name="plaintext"/> with a 32-byte key.</summary>
    EncryptedPayload Encrypt(ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> key, ReadOnlySpan<byte> associatedData = default);

    /// <summary>Decrypts a previously produced payload. Throws on tamper/wrong key.</summary>
    byte[] Decrypt(EncryptedPayload payload, ReadOnlySpan<byte> key, ReadOnlySpan<byte> associatedData = default);
}

/// <summary>
/// Repository abstraction for persisting the encrypted vault blob.
/// </summary>
public interface IVaultRepository
{
    /// <summary>Loads the raw encrypted vault file, or null if none exists.</summary>
    Task<VaultFile?> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Persists the encrypted vault file.</summary>
    Task SaveAsync(VaultFile vault, CancellationToken cancellationToken = default);

    /// <summary>Returns true if a vault already exists.</summary>
    Task<bool> ExistsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes earlier copies of the vault kept for safety. Every unlock method of a copy still opens it, and it holds the same
    /// data key as the current vault, so copies must go when a password is changed or an unlock method is removed.
    /// </summary>
    Task ForgetOldCopiesAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>
/// High-level vault operations: open, save, add records, rotate keys.
/// </summary>
public interface IVaultService
{
    /// <summary>Creates a brand-new empty vault protected by the master password.</summary>
    Task CreateAsync(MasterSafe.Core.SecretText masterPassword, CancellationToken cancellationToken = default);

    /// <summary>Opens the vault, decrypting all records. Throws <see cref="InvalidPasswordException"/> on bad password.</summary>
    Task<IReadOnlyList<MasterSafe.Core.OtpAccount>> OpenAsync(MasterSafe.Core.SecretText masterPassword, CancellationToken cancellationToken = default);

    /// <summary>Derives and verifies the vault key for the password (throws <see cref="InvalidPasswordException"/> if wrong).</summary>
    Task<byte[]> DeriveKeyAsync(MasterSafe.Core.SecretText masterPassword, CancellationToken cancellationToken = default);

    /// <summary>Opens the vault with an already derived key (quick unlock).</summary>
    Task<VaultContents> OpenWithKeyAsync(byte[] key, CancellationToken cancellationToken = default);

    /// <summary>Saves contents using an already derived key and the existing salt.</summary>
    Task SaveWithKeyAsync(byte[] key, VaultContents contents, CancellationToken cancellationToken = default);

    /// <summary>True when a vault has already been created.</summary>
    Task<bool> ExistsAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens the vault returning OTP accounts and password entries.</summary>
    Task<VaultContents> OpenContentsAsync(MasterSafe.Core.SecretText masterPassword, CancellationToken cancellationToken = default);

    /// <summary>Encrypts and persists the full vault contents (accounts and passwords).</summary>
    Task SaveContentsAsync(MasterSafe.Core.SecretText masterPassword, VaultContents contents, CancellationToken cancellationToken = default);

    /// <summary>Encrypts and persists the supplied OTP records, preserving stored passwords.</summary>
    Task SaveAsync(MasterSafe.Core.SecretText masterPassword, IEnumerable<MasterSafe.Core.OtpAccount> accounts, CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-encrypts the vault under a new master password. With <paramref name="kdf"/> the new password slot uses those
    /// key-derivation settings, which is how an existing vault is moved to stronger ones. With <paramref name="newDataKey"/>
    /// the contents are also encrypted with a new random data key, so anyone who learned the old key or has an old copy and
    /// the old password cannot read what is saved from now on. Hardware unlock methods hold the old key and are removed then.
    /// </summary>
    Task<KeyRotation> RotateMasterPasswordAsync(MasterSafe.Core.SecretText currentPassword, MasterSafe.Core.SecretText newPassword, Argon2Parameters? kdf = null, bool newDataKey = false, CancellationToken cancellationToken = default);

    /// <summary>The random identifier of the vault, or null for a legacy vault or when there is none.</summary>
    Task<string?> GetVaultIdAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists the unlock methods of the vault (empty for legacy vaults).</summary>
    Task<IReadOnlyList<KeySlotInfo>> ListSlotsAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds (or replaces) a hardware or OS unlock method using the unlocked data key.</summary>
    Task AddSlotAsync(byte[] dataKey, ISecretProvider provider, string label, CancellationToken cancellationToken = default);

    /// <summary>Unlocks the vault with a hardware or OS method and returns the data key.</summary>
    Task<byte[]> UnlockWithProviderAsync(ISecretProvider provider, CancellationToken cancellationToken = default);

    /// <summary>
    /// The key file for this session, used with the master password from now on; null forgets it. The service takes the file
    /// and wipes it when it is replaced or forgotten, so call this with null when the vault locks.
    /// </summary>
    void UseKeyFile(KeyFile? keyFile);

    /// <summary>True when the master password of this vault only works together with a key file.</summary>
    Task<bool> RequiresKeyFileAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns the key file on (<paramref name="newKeyFile"/> given) or off (null) for the master password. The current key
    /// file, if any, must be in use. Old copies of the vault file are forgotten, since they open without the new file. Once this
    /// succeeds the service takes <paramref name="newKeyFile"/> and uses it for this session; on failure the caller keeps it.
    /// </summary>
    Task SetKeyFileAsync(MasterSafe.Core.SecretText masterPassword, KeyFile? newKeyFile, CancellationToken cancellationToken = default);

    /// <summary>Removes an unlock method. The master password slot cannot be removed.</summary>
    Task RemoveSlotAsync(byte[] dataKey, string slotId, ISecretProvider? provider = null, CancellationToken cancellationToken = default);
}
