// File:    KeyFile.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace MasterSafe.Crypto;

/// <summary>
/// A file of 32 random bytes that is needed together with the master password. Argon2id turns the password into a key and
/// HKDF mixes this file's bytes into it, so a stolen vault cannot be opened by guessing the password alone. The bytes live in
/// a pinned array that <see cref="Dispose"/> wipes, and they never pass through a .NET string.
/// </summary>
public sealed class KeyFile : IDisposable
{
    /// <summary>The usual file extension.</summary>
    public const string Extension = ".mskey";

    /// <summary>Key files are this small; anything larger is not one.</summary>
    public const int MaxFileSize = 1024;

    private const int KeySize = 32;
    private const int CheckSize = 16;
    private static readonly byte[] Title = "MasterSafe key file 1"u8.ToArray();
    private static readonly byte[] Header = "MasterSafe key file 1\n"u8.ToArray();
    private static readonly byte[] Footer =
        "\nKeep a copy of this file somewhere safe. Without it the master password does not open the vault.\n"u8.ToArray();
    private static readonly byte[] BindInfo = "MasterSafe.Vault.KeyFile|v1"u8.ToArray();
    private static readonly byte[] CheckLabel = "MasterSafe.KeyFile.Check|v1|"u8.ToArray();

    private readonly byte[] _key;
    private bool _disposed;

    private KeyFile(byte[] key) => _key = key;

    /// <summary>Makes a new key file from 32 random bytes.</summary>
    public static KeyFile Create()
    {
        var key = GC.AllocateUninitializedArray<byte>(KeySize, pinned: true);
        RandomNumberGenerator.Fill(key);
        return new KeyFile(key);
    }

    /// <summary>Reads a key file. Throws <see cref="InvalidKeyFileException"/> when the bytes are not a MasterSafe key file.</summary>
    public static KeyFile Parse(ReadOnlySpan<byte> content)
    {
        if (content.Length > MaxFileSize || !content.StartsWith(Title))
        {
            throw new InvalidKeyFileException("This is not a MasterSafe key file.");
        }

        // An editor may have saved it with Windows line ends.
        var rest = content[Title.Length..];
        rest = rest.StartsWith("\r\n"u8) ? rest[2..] : rest.StartsWith("\n"u8) ? rest[1..] : throw new InvalidKeyFileException("This is not a MasterSafe key file.");
        var end = rest.IndexOfAny((byte)'\r', (byte)'\n');
        var encoded = end < 0 ? rest : rest[..end];
        var key = GC.AllocateUninitializedArray<byte>(KeySize, pinned: true);
        if (Base64.DecodeFromUtf8(encoded, key, out var used, out var written) != System.Buffers.OperationStatus.Done
            || used != encoded.Length || written != KeySize)
        {
            CryptographicOperations.ZeroMemory(key);
            throw new InvalidKeyFileException("This is not a MasterSafe key file.");
        }

        return new KeyFile(key);
    }

    /// <summary>The file's contents, to be written to disk. The array is pinned; wipe it after writing.</summary>
    public byte[] ToFileBytes()
    {
        ThrowIfDisposed();
        var encodedLength = Base64.GetMaxEncodedToUtf8Length(KeySize);
        var bytes = GC.AllocateUninitializedArray<byte>(Header.Length + encodedLength + Footer.Length, pinned: true);
        Header.CopyTo(bytes, 0);
        Base64.EncodeToUtf8(_key, bytes.AsSpan(Header.Length, encodedLength), out _, out _);
        Footer.CopyTo(bytes, Header.Length + encodedLength);
        return bytes;
    }

    /// <summary>Mixes the file into the key derived from the password. The result is a new array; the input is not changed.</summary>
    internal byte[] Bind(byte[] passwordKey, byte[] salt)
    {
        ThrowIfDisposed();
        var bound = GC.AllocateUninitializedArray<byte>(KeySize, pinned: true);
        var info = new byte[BindInfo.Length + salt.Length];
        BindInfo.CopyTo(info, 0);
        salt.CopyTo(info, BindInfo.Length);
        HKDF.DeriveKey(HashAlgorithmName.SHA256, passwordKey, bound, _key, info);
        return bound;
    }

    /// <summary>
    /// A short value stored in the slot so a wrong file is reported before the slow password step. It is an HMAC under the
    /// file's 256-bit key, so it tells nothing about the key or the password.
    /// </summary>
    internal string Check(byte[] salt)
    {
        ThrowIfDisposed();
        var data = new byte[CheckLabel.Length + salt.Length];
        CheckLabel.CopyTo(data, 0);
        salt.CopyTo(data, CheckLabel.Length);
        return Convert.ToBase64String(HMACSHA256.HashData(_key, data).AsSpan(0, CheckSize));
    }

    /// <summary>True when this is the file the check value was made from.</summary>
    internal bool Matches(string check, byte[] salt)
    {
        var expected = Encoding.ASCII.GetBytes(Check(salt));
        var actual = Encoding.ASCII.GetBytes(check);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_disposed)
        {
            CryptographicOperations.ZeroMemory(_key);
            _disposed = true;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}

/// <summary>Thrown when the vault needs a key file and none was given.</summary>
public sealed class KeyFileRequiredException : Exception
{
    public KeyFileRequiredException()
        : base("This vault needs its key file together with the master password.")
    {
    }

    public KeyFileRequiredException(string message)
        : base(message)
    {
    }

    public KeyFileRequiredException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Thrown when a file is not a key file, or not the key file of this vault.</summary>
public sealed class InvalidKeyFileException : Exception
{
    public InvalidKeyFileException()
        : base("This is not the key file of this vault.")
    {
    }

    public InvalidKeyFileException(string message)
        : base(message)
    {
    }

    public InvalidKeyFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
