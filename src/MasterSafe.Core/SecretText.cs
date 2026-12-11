// File:    SecretText.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MasterSafe.Core;

/// <summary>Reads a secret as characters; the span is wiped as soon as the call returns.</summary>
public delegate T SecretReader<out T>(ReadOnlySpan<char> secret);

/// <summary>
/// A secret (a password, an authenticator key, a secret field) kept encrypted in memory. A .NET string cannot be wiped and
/// stays readable until the memory is reused; a <see cref="SecretText"/> holds only ciphertext under a random key for this
/// run of the program. <see cref="ForgetAll"/> (called on lock) wipes that key, so every secret left in memory after a lock
/// is unreadable. The text is decrypted only for the length of a <see cref="Use{T}"/> call, into a pinned buffer that is
/// wiped afterwards. <see cref="Reveal"/> makes an ordinary string and is only for the places that need one (a text box
/// being edited, the clipboard); keep those few and short-lived.
/// <para>Limit: while unlocked, the key and the ciphertext are both in this process, so this does not protect against a
/// program that can read MasterSafe's memory at that moment. It stops secrets outliving the lock, and stops them showing
/// up in plain text in crash dumps, swap and hibernation files taken after a lock.</para>
/// </summary>
[JsonConverter(typeof(SecretTextJsonConverter))]
[DebuggerDisplay("SecretText, {Length} characters")]
public sealed class SecretText : IEquatable<SecretText>
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int FingerprintSize = 16;

    private static readonly Lock Gate = new();
    private static byte[] _key = NewKey();
    private static long _generation;

    private readonly byte[] _sealed;
    private readonly byte[] _fingerprint;
    private readonly long _generationAtCreation;

    /// <summary>The empty secret. It never expires.</summary>
    public static SecretText Empty { get; } = new([], [], 0, -1);

    private SecretText(byte[] sealedData, byte[] fingerprint, int length, long generation)
    {
        _sealed = sealedData;
        _fingerprint = fingerprint;
        Length = length;
        _generationAtCreation = generation;
    }

    /// <summary>Number of characters.</summary>
    public int Length { get; }

    /// <summary>True when there is no text.</summary>
    public bool IsEmpty => Length == 0;

    /// <summary>True when the secret was made before the last <see cref="ForgetAll"/> and can no longer be read.</summary>
    public bool IsExpired
    {
        get
        {
            lock (Gate)
            {
                return !IsEmpty && _generationAtCreation != _generation;
            }
        }
    }

    /// <summary>Encrypts <paramref name="text"/>. The caller should wipe its own buffer afterwards.</summary>
    public static SecretText From(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return Empty;
        }

        var plain = MemoryMarshal.AsBytes(text);
        var sealedData = new byte[NonceSize + TagSize + plain.Length];
        var nonce = sealedData.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        var fingerprint = new byte[FingerprintSize];
        lock (Gate)
        {
            using (var aes = new AesGcm(_key, TagSize))
            {
                aes.Encrypt(nonce, plain, sealedData.AsSpan(NonceSize + TagSize), sealedData.AsSpan(NonceSize, TagSize));
            }

            Span<byte> mac = stackalloc byte[HMACSHA256.HashSizeInBytes];
            HMACSHA256.HashData(_key, plain, mac);
            mac[..FingerprintSize].CopyTo(fingerprint);
            CryptographicOperations.ZeroMemory(mac);
            return new SecretText(sealedData, fingerprint, text.Length, _generation);
        }
    }

    /// <summary>Encrypts a string that already exists, for example one typed into a text box or read from an import.</summary>
    public static SecretText From(string? text) => From((text ?? string.Empty).AsSpan());

    /// <summary>Lets the existing string-based code and tests build a secret directly. There is no conversion back.</summary>
    public static implicit operator SecretText(string? text) => From(text);

    /// <summary>
    /// Wipes the key and starts a new one. Every secret made before is unreadable from then on (<see cref="IsExpired"/>).
    /// Call it when the vault locks.
    /// </summary>
    public static void ForgetAll()
    {
        lock (Gate)
        {
            CryptographicOperations.ZeroMemory(_key);
            _key = NewKey();
            _generation++;
        }
    }

    /// <summary>Decrypts into a pinned buffer, passes it to <paramref name="reader"/> and wipes the buffer.</summary>
    /// <exception cref="InvalidOperationException">The secret expired with a lock.</exception>
    public T Use<T>(SecretReader<T> reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (IsEmpty)
        {
            return reader([]);
        }

        var plain = GC.AllocateUninitializedArray<byte>(Length * sizeof(char), pinned: true);
        try
        {
            Decrypt(plain);
            return reader(MemoryMarshal.Cast<byte, char>(plain.AsSpan()));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>
    /// Makes an ordinary string. It cannot be wiped, so use it only where a string is unavoidable (a text box that is
    /// being edited, the clipboard) and do not keep it.
    /// </summary>
    public string Reveal() => Use(static span => new string(span));

    /// <summary>
    /// The text as UTF-8 in a pinned array that the garbage collector never moves or copies. The caller must wipe it
    /// with <see cref="CryptographicOperations.ZeroMemory(Span{byte})"/> after use.
    /// </summary>
    public byte[] ToUtf8() => Use(static span =>
    {
        var bytes = GC.AllocateUninitializedArray<byte>(System.Text.Encoding.UTF8.GetByteCount(span), pinned: true);
        System.Text.Encoding.UTF8.GetBytes(span, bytes);
        return bytes;
    });

    /// <summary>True when both hold the same text. Compares keyed fingerprints in constant time without decrypting.</summary>
    public bool Equals(SecretText? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other) || (IsEmpty && other.IsEmpty))
        {
            return true;
        }

        if (Length != other.Length || IsEmpty || other.IsEmpty)
        {
            return false;
        }

        if (_generationAtCreation != other._generationAtCreation)
        {
            // Fingerprints from different keys cannot be compared; decrypt both (throws if either expired).
            var mine = GC.AllocateUninitializedArray<byte>(Length * sizeof(char), pinned: true);
            var theirs = GC.AllocateUninitializedArray<byte>(Length * sizeof(char), pinned: true);
            try
            {
                Decrypt(mine);
                other.Decrypt(theirs);
                return CryptographicOperations.FixedTimeEquals(mine, theirs);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(mine);
                CryptographicOperations.ZeroMemory(theirs);
            }
        }

        return CryptographicOperations.FixedTimeEquals(_fingerprint, other._fingerprint);
    }

    /// <summary>
    /// Orders secrets by their text, ordinally, the same on every computer (fingerprints differ between runs). Decrypts
    /// both into wiped buffers. Used where a stable order must not depend on the run, such as merging sync copies.
    /// </summary>
    public static IComparer<SecretText> OrdinalComparer { get; } = Comparer<SecretText>.Create(CompareOrdinal);

    /// <summary>Compares two secrets by their text, ordinally (see <see cref="OrdinalComparer"/>).</summary>
    public static int CompareOrdinal(SecretText? left, SecretText? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null || right is null)
        {
            return left is null ? -1 : 1;
        }

        var a = GC.AllocateUninitializedArray<byte>(left.Length * sizeof(char), pinned: true);
        var b = GC.AllocateUninitializedArray<byte>(right.Length * sizeof(char), pinned: true);
        try
        {
            if (!left.IsEmpty)
            {
                left.Decrypt(a);
            }

            if (!right.IsEmpty)
            {
                right.Decrypt(b);
            }

            return MemoryMarshal.Cast<byte, char>(a.AsSpan()).SequenceCompareTo(MemoryMarshal.Cast<byte, char>(b.AsSpan()));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(a);
            CryptographicOperations.ZeroMemory(b);
        }
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SecretText other && Equals(other);

    /// <summary>A keyed hash: equal secrets share it, and it says nothing about the text without the key.</summary>
    public override int GetHashCode() => IsEmpty ? 0 : BitConverter.ToInt32(_fingerprint);

    /// <summary>Never shows the text, so a secret cannot end up in a log or on screen by accident.</summary>
    public override string ToString() => IsEmpty ? string.Empty : "••••••";

    /// <summary>True when both are equal (see <see cref="Equals(SecretText?)"/>).</summary>
    public static bool operator ==(SecretText? left, SecretText? right) => left is null ? right is null : left.Equals(right);

    /// <summary>True when they differ.</summary>
    public static bool operator !=(SecretText? left, SecretText? right) => !(left == right);

    private void Decrypt(Span<byte> plain)
    {
        lock (Gate)
        {
            if (_generationAtCreation != _generation)
            {
                throw new InvalidOperationException("The vault was locked, so this secret can no longer be read.");
            }

            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(_sealed.AsSpan(0, NonceSize), _sealed.AsSpan(NonceSize + TagSize), _sealed.AsSpan(NonceSize, TagSize), plain);
        }
    }

    private static byte[] NewKey()
    {
        var key = GC.AllocateUninitializedArray<byte>(32, pinned: true);
        RandomNumberGenerator.Fill(key);
        return key;
    }
}

/// <summary>
/// Reads and writes a <see cref="SecretText"/> as an ordinary JSON string, so the vault format does not change. Reading
/// copies the characters straight from the JSON into a pinned buffer that is wiped, so no string is made.
/// </summary>
public sealed class SecretTextJsonConverter : JsonConverter<SecretText>
{
    /// <summary>Longest secret accepted, in characters (the whole vault is limited to 16 MiB anyway).</summary>
    public const int MaxChars = 1024 * 1024;

    /// <inheritdoc/>
    public override bool HandleNull => true;

    /// <inheritdoc/>
    public override SecretText Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return SecretText.Empty;
        }

        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("A secret must be a JSON string.");
        }

        var max = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (max > MaxChars * 6L)
        {
            throw new JsonException("The secret is too long.");
        }

        // An unescaped string never has more UTF-16 characters than its UTF-8 bytes.
        var buffer = GC.AllocateUninitializedArray<char>((int)max, pinned: true);
        try
        {
            var count = reader.CopyString(buffer);
            if (count > MaxChars)
            {
                throw new JsonException("The secret is too long.");
            }

            return SecretText.From(buffer.AsSpan(0, count));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(buffer.AsSpan()));
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, SecretText value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is null)
        {
            writer.WriteStringValue(string.Empty);
            return;
        }

        value.Use(span =>
        {
            writer.WriteStringValue(span);
            return 0;
        });
    }
}
