// File:    PairingCode.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MasterSafe.Core;
using MasterSafe.Crypto;

namespace MasterSafe.Backup;

/// <summary>What a computer gives a phone so it can join its sync.</summary>
public sealed record PairingInfo
{
    public required string WebDavUrl { get; init; }
    public string WebDavUser { get; init; } = string.Empty;
    public string WebDavPassword { get; init; } = string.Empty;

    /// <summary>The sync key, base64, as in <see cref="SyncSettings.Key"/>.</summary>
    public required string Key { get; init; }

    /// <summary>A new id for the phone, so the list of devices can tell it apart.</summary>
    public Guid DeviceId { get; init; } = Guid.NewGuid();

    public string DeviceName { get; init; } = "Phone";

    public DateTimeOffset ExpiresUtc { get; init; }
}

/// <summary>Why a pairing QR code could not be opened.</summary>
public enum PairingError
{
    NotPairing,
    WrongPin,
    Expired,
}

public sealed class PairingException(PairingError error) : Exception(error.ToString())
{
    public PairingError Error { get; } = error;
}

/// <summary>
/// The QR code a computer shows to add a phone to its sync, and the PIN shown next to it. The QR code holds the WebDAV
/// address, login and sync key, encrypted with AES-256-GCM under a key made from the 8-digit PIN with Argon2id (128 MiB,
/// 3 passes by default), so a photo of the QR code alone opens nothing: trying all 100 million PINs costs 100 million
/// Argon2id runs. It stops working after <see cref="Lifetime"/>. Text: <c>mastersafe-pair:1:</c> then base64url of
/// salt (16) | memory KiB (4, big-endian) | passes (1) | lanes (1) | nonce (12) | ciphertext | tag (16).
/// </summary>
public static class PairingCode
{
    public const string Prefix = "mastersafe-pair:1:";
    public const int PinLength = 8;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    // Clocks of a phone and a computer can differ a little.
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(3);
    private const int SaltLength = 16;
    private const int HeaderLength = SaltLength + 4 + 1 + 1;
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int MaxTextLength = 4096;

    public static bool IsPairing(string? text) => text?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>A random 8-digit PIN.</summary>
    public static string NewPin() => RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The PIN as shown: 1234 5678.</summary>
    public static string FormatPin(string pin) => pin.Length == PinLength ? $"{pin[..4]} {pin[4..]}" : pin;

    /// <summary>Only the digits of what was typed.</summary>
    public static string CleanPin(string typed) => new([.. typed.Where(char.IsAsciiDigit)]);

    public static string Create(PairingInfo info, string pin, Argon2Parameters? kdf = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        var parameters = kdf ?? Argon2Parameters.Default;
        var salt = RandomNumberGenerator.GetBytes(SaltLength);
        var header = new byte[HeaderLength];
        salt.CopyTo(header, 0);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(SaltLength), parameters.MemorySizeKib);
        header[SaltLength + 4] = (byte)parameters.Iterations;
        header[SaltLength + 5] = (byte)parameters.DegreeOfParallelism;

        var plain = ToJson(info);
        var key = DeriveKey(pin, salt, parameters);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(NonceLength);
            var sealedBytes = new byte[plain.Length];
            var tag = new byte[TagLength];
            using (var aes = new AesGcm(key, TagLength))
            {
                aes.Encrypt(nonce, plain, sealedBytes, tag, Associated(header));
            }

            return Prefix + Base64Url([.. header, .. nonce, .. sealedBytes, .. tag]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <exception cref="PairingException">Not a pairing code, a wrong PIN, or too old.</exception>
    public static PairingInfo Open(string text, string pin, DateTimeOffset now)
    {
        if (!IsPairing(text) || text.Length > MaxTextLength || FromBase64Url(text[Prefix.Length..]) is not { } data
            || data.Length < HeaderLength + NonceLength + TagLength + 2)
        {
            throw new PairingException(PairingError.NotPairing);
        }

        var header = data[..HeaderLength];
        var memory = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(SaltLength));
        int passes = header[SaltLength + 4], lanes = header[SaltLength + 5];

        // A made-up code must not make the phone run out of memory or time.
        if (memory is < 8192 or > 1024 * 1024 || passes is < 1 or > 10 || lanes is < 1 or > 16)
        {
            throw new PairingException(PairingError.NotPairing);
        }

        var nonce = data.AsSpan(HeaderLength, NonceLength);
        var sealedBytes = data.AsSpan(HeaderLength + NonceLength, data.Length - HeaderLength - NonceLength - TagLength);
        var tag = data.AsSpan(data.Length - TagLength);
        var parameters = new Argon2Parameters { MemorySizeKib = memory, Iterations = passes, DegreeOfParallelism = lanes, KeyLength = 32 };
        var key = DeriveKey(CleanPin(pin), header[..SaltLength], parameters);
        var plain = new byte[sealedBytes.Length];
        try
        {
            using (var aes = new AesGcm(key, TagLength))
            {
                aes.Decrypt(nonce, sealedBytes, tag, plain, Associated(header));
            }

            var info = FromJson(plain) ?? throw new PairingException(PairingError.NotPairing);
            if (now > info.ExpiresUtc + ClockSkew || info.ExpiresUtc > now + Lifetime + ClockSkew)
            {
                throw new PairingException(PairingError.Expired);
            }

            return info;
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new PairingException(PairingError.WrongPin);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            throw new PairingException(PairingError.NotPairing);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static byte[] DeriveKey(string pin, byte[] salt, Argon2Parameters parameters)
        => new MasterPasswordService().DeriveKey(SecretText.From(pin), salt, parameters with { KeyLength = 32 });

    private static byte[] Associated(byte[] header) => [.. Encoding.ASCII.GetBytes(Prefix), .. header];

    // Written by hand (no reflection), so the phone's trimmed build reads it the same way.
    private static byte[] ToJson(PairingInfo info)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("url", info.WebDavUrl);
            json.WriteString("user", info.WebDavUser);
            json.WriteString("password", info.WebDavPassword);
            json.WriteString("key", info.Key);
            json.WriteString("device", info.DeviceId);
            json.WriteString("name", info.DeviceName);
            json.WriteString("expires", info.ExpiresUtc.UtcDateTime);
            json.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static PairingInfo? FromJson(byte[] plain)
    {
        using var document = JsonDocument.Parse(plain);
        var root = document.RootElement;
        string Text(string name) => root.GetProperty(name).GetString() ?? string.Empty;
        return new PairingInfo
        {
            WebDavUrl = Text("url"),
            WebDavUser = Text("user"),
            WebDavPassword = Text("password"),
            Key = Text("key"),
            DeviceId = root.GetProperty("device").GetGuid(),
            DeviceName = Text("name"),
            ExpiresUtc = new DateTimeOffset(root.GetProperty("expires").GetDateTime().ToUniversalTime()),
        };
    }

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? FromBase64Url(string text)
    {
        var b64 = text.Replace('-', '+').Replace('_', '/');
        b64 += (b64.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
        try
        {
            return Convert.FromBase64String(b64);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
