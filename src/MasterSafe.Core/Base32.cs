// File:    Base32.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

namespace MasterSafe.Core;

/// <summary>
/// RFC 4648 Base32 encoding/decoding used for OTP shared secrets.
/// </summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>
    /// Decodes a Base32 string (case-insensitive, optional padding, spaces and dashes) to bytes.
    /// </summary>
    public static byte[] Decode(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Decode(input.AsSpan());
    }

    /// <summary>
    /// Decodes Base32 characters (case-insensitive, optional padding, spaces and dashes) to bytes without making any
    /// intermediate string, so a secret read from a <see cref="SecretText"/> leaves no copy behind. The caller wipes the result.
    /// </summary>
    public static byte[] Decode(ReadOnlySpan<char> input)
    {
        input = input.Trim().TrimEnd('=');
        var count = 0;
        foreach (var c in input)
        {
            if (c is not (' ' or '-'))
            {
                count++;
            }
        }

        if (count == 0)
        {
            return [];
        }

        var output = new byte[count * 5 / 8];
        var buffer = 0;
        var bitsLeft = 0;
        var written = 0;
        foreach (var c in input)
        {
            if (c is ' ' or '-')
            {
                continue;
            }

            var index = Alphabet.IndexOf(char.ToUpperInvariant(c), StringComparison.Ordinal);
            if (index < 0)
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(output);
                throw new FormatException("Invalid Base32 character.");
            }

            buffer = ((buffer << 5) | index) & 0xFFFF;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                output[written++] = (byte)((buffer >> bitsLeft) & 0xFF);
            }
        }

        buffer = 0;
        return output;
    }

    /// <summary>
    /// Encodes bytes to an unpadded Base32 string.
    /// </summary>
    public static string Encode(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0)
        {
            return string.Empty;
        }

        var result = new System.Text.StringBuilder((data.Length + 4) / 5 * 8);
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                bitsLeft -= 5;
                result.Append(Alphabet[(buffer >> bitsLeft) & 0x1F]);
            }
        }

        if (bitsLeft > 0)
        {
            result.Append(Alphabet[(buffer << (5 - bitsLeft)) & 0x1F]);
        }

        return result.ToString();
    }

    /// <summary>
    /// Returns true if the supplied string is a valid, non-empty Base32 secret.
    /// </summary>
    public static bool IsValid(string? input) => input is not null && IsValid(input.AsSpan());

    /// <summary>Returns true if the characters are a valid, non-empty Base32 secret. The decoded bytes are wiped.</summary>
    public static bool IsValid(ReadOnlySpan<char> input)
    {
        if (input.IsWhiteSpace())
        {
            return false;
        }

        try
        {
            var bytes = Decode(input);
            var ok = bytes.Length > 0;
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
            return ok;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// The secret without spaces or dashes and in upper case, the way authenticator keys are stored, made without an
    /// intermediate string.
    /// </summary>
    public static SecretText Normalise(SecretText secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return secret.Use(static s =>
        {
            var buffer = GC.AllocateUninitializedArray<char>(s.Length, pinned: true);
            try
            {
                var n = 0;
                foreach (var c in s)
                {
                    if (c is not (' ' or '-'))
                    {
                        buffer[n++] = char.ToUpperInvariant(c);
                    }
                }

                return SecretText.From(buffer.AsSpan(0, n));
            }
            finally
            {
                Array.Clear(buffer);
            }
        });
    }

    /// <summary>True when the secret holds valid, non-empty Base32.</summary>
    public static bool IsValid(SecretText? secret) => secret is not null && secret.Use(static s => IsValid(s));
}
