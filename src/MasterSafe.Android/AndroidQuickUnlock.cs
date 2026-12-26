// File:    AndroidQuickUnlock.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Runtime.Versioning;
using Android.Hardware.Biometrics;
using Android.OS;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using MasterSafe.Mobile.Services;

namespace MasterSafe.Android;

/// <summary>
/// Fingerprint or phone PIN unlock (Android 11 or newer). An AES-256-GCM key in the Android Keystore (in StrongBox when
/// the phone has it) that only works for one operation right after a strong fingerprint or the phone's PIN, pattern or
/// password, only while the phone is unlocked, and that Android deletes when a fingerprint is added. It never leaves the
/// secure hardware. It encrypts the vault key; the blob is 12 bytes of nonce, then the ciphertext and its tag.
/// </summary>
[SupportedOSPlatform("android30.0")]
internal sealed class AndroidQuickUnlock : IQuickUnlock
{
    private const string Alias = "mastersafe-quick-unlock";

    /// <summary>The screen that shows the prompt instead of the app's own, such as the autofill screen.</summary>
    internal static global::Android.App.Activity? PromptHost { get; set; }
    private const string Transformation = "AES/GCM/NoPadding";
    private const int NonceLength = 12;
    private const BiometricManagerAuthenticators Allowed =
        BiometricManagerAuthenticators.BiometricStrong | BiometricManagerAuthenticators.DeviceCredential;

    public bool IsSupported
    {
        get
        {
            var manager = (BiometricManager?)global::Android.App.Application.Context.GetSystemService(global::Android.Content.Context.BiometricService);
            return manager?.CanAuthenticate((int)Allowed) == BiometricCode.Success;
        }
    }

    public async Task<byte[]?> ProtectAsync(string slot, byte[] secret, string title)
    {
        var cipher = Cipher.GetInstance(Transformation)!;
        cipher.Init(CipherMode.EncryptMode, NewKey(AliasOf(slot)));
        var done = await AuthenticateAsync(cipher, title);
        if (done is null)
        {
            return null;
        }

        var sealedBytes = done.DoFinal(secret)!;
        var nonce = done.GetIV()!;
        return [.. nonce, .. sealedBytes];
    }

    public async Task<byte[]?> UnprotectAsync(string slot, byte[] blob, string title)
    {
        ArgumentNullException.ThrowIfNull(blob);
        if (blob.Length <= NonceLength || LoadKey(AliasOf(slot)) is not { } key)
        {
            throw new QuickUnlockInvalidatedException();
        }

        var cipher = Cipher.GetInstance(Transformation)!;
        try
        {
            cipher.Init(CipherMode.DecryptMode, key, new GCMParameterSpec(128, blob[..NonceLength]));
        }
        catch (KeyPermanentlyInvalidatedException ex)
        {
            throw new QuickUnlockInvalidatedException(ex);
        }

        var done = await AuthenticateAsync(cipher, title);
        return done?.DoFinal(blob[NonceLength..]);
    }

    public void Reset(string slot)
    {
        var alias = AliasOf(slot);
        var store = KeyStore.GetInstance("AndroidKeyStore")!;
        store.Load(null);
        if (store.ContainsAlias(alias))
        {
            store.DeleteEntry(alias);
        }
    }

    // The first vault keeps the key name it always had; the others get their own.
    private static string AliasOf(string slot) => slot == Mobile.ViewModels.PhoneVault.MainId ? Alias : $"{Alias}.{slot}";

    private static IKey? LoadKey(string alias)
    {
        var store = KeyStore.GetInstance("AndroidKeyStore")!;
        store.Load(null);
        return store.GetKey(alias, null);
    }

    // A new key each time it is turned on, so an old blob never opens again.
    private IKey NewKey(string alias)
    {
        var store = KeyStore.GetInstance("AndroidKeyStore")!;
        store.Load(null);
        if (store.ContainsAlias(alias))
        {
            store.DeleteEntry(alias);
        }

        try
        {
            return Generate(alias, strongBox: OperatingSystem.IsAndroidVersionAtLeast(28));
        }
        catch (StrongBoxUnavailableException)
        {
            return Generate(alias, strongBox: false);
        }
    }

    private static IKey Generate(string alias, bool strongBox)
    {
        var spec = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
            .SetKeySize(256)
            .SetUserAuthenticationRequired(true)
            .SetUserAuthenticationParameters(0, (int)(KeyPropertiesAuthType.BiometricStrong | KeyPropertiesAuthType.DeviceCredential))
            .SetInvalidatedByBiometricEnrollment(true)
            .SetUnlockedDeviceRequired(true)
            .SetIsStrongBoxBacked(strongBox)
            .Build();
        var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
        generator.Init(spec);
        return generator.GenerateKey()!;
    }

    // The phone's own fingerprint or PIN screen. The cipher it returns may be used once.
    private static Task<Cipher?> AuthenticateAsync(Cipher cipher, string title)
    {
        var activity = PromptHost ?? MainActivity.Current ?? throw new InvalidOperationException("MasterSafe is not on screen.");
        var done = new TaskCompletionSource<Cipher?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var prompt = new BiometricPrompt.Builder(activity)
            .SetTitle(Loc.T(title))
            .SetSubtitle(Loc.T("Fingerprint, or the phone's PIN, pattern or password"))
            .SetAllowedAuthenticators((int)Allowed)
            .Build();
        prompt.Authenticate(new BiometricPrompt.CryptoObject(cipher), new CancellationSignal(), activity.MainExecutor!, new Callback(done));
        return done.Task;
    }

    private sealed class Callback(TaskCompletionSource<Cipher?> done) : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result)
            => done.TrySetResult(result?.CryptoObject?.Cipher);

        // Cancelled, too many tries, or no lock: the master password still works.
        public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
            => done.TrySetResult(null);
    }
}
