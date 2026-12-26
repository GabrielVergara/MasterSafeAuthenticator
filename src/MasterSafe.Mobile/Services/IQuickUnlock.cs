// File:    IQuickUnlock.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Mobile.Services;

/// <summary>
/// Unlock with the phone's own lock: a fingerprint or the phone's PIN, pattern or password. The vault key is encrypted
/// with a key that lives in the phone's secure hardware and is only usable right after the phone checks the person.
/// </summary>
public interface IQuickUnlock
{
    /// <summary>True when the phone has a secure lock (a strong fingerprint or a PIN) that can guard a key.</summary>
    bool IsSupported { get; }

    /// <summary>
    /// Asks for the fingerprint or PIN, then encrypts <paramref name="secret"/> with a new hardware key for
    /// <paramref name="slot"/> (one per vault, so turning it on for one vault leaves the others as they are). Null when cancelled.
    /// </summary>
    Task<byte[]?> ProtectAsync(string slot, byte[] secret, string title);

    /// <summary>Asks for the fingerprint or PIN, then decrypts. Null when cancelled.</summary>
    /// <exception cref="QuickUnlockInvalidatedException">The phone's fingerprints or lock changed, so the key is gone.</exception>
    Task<byte[]?> UnprotectAsync(string slot, byte[] blob, string title);

    /// <summary>Deletes the hardware key of <paramref name="slot"/>.</summary>
    void Reset(string slot);
}

/// <summary>The hardware key can no longer be used (a fingerprint was added or the phone's lock was removed).</summary>
public sealed class QuickUnlockInvalidatedException(Exception? inner = null)
    : Exception("The phone's fingerprints or lock changed.", inner);
