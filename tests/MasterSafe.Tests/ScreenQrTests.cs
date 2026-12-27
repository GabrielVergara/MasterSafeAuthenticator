// File:    ScreenQrTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using FluentAssertions;
using MasterSafe.App.ViewModels;
using MasterSafe.QR;
using SkiaSharp;
using Xunit;

namespace MasterSafe.Tests;

/// <summary>Reading QR codes from screen pixels and from a pasted picture. The real screen is never read.</summary>
public sealed class ScreenQrTests
{
    private const string Uri = "otpauth://totp/GitHub:alice@example.com?secret=JBSWY3DPEHPK3PXP&issuer=GitHub";
    private readonly QrCodeGenerator _generator = new();
    private readonly QrCodeImporter _importer = new();

    /// <summary>Puts a QR code in the middle of a wide "screen" and returns its BGRA pixels.</summary>
    private (byte[] Bgra, int Width, int Height) Screen(params string[] texts)
    {
        const int width = 1600, height = 600;
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            for (var i = 0; i < texts.Length; i++)
            {
                using var qr = SKBitmap.Decode(_generator.GeneratePng(texts[i], 300));
                using var image = SKImage.FromBitmap(qr);
                canvas.DrawImage(image, 200 + (i * 700), 150, SKSamplingOptions.Default);
            }
        }

        return (bitmap.Bytes, width, height);
    }

    [Fact]
    public void DecodeAllTexts_FindsTheCodeOnAScreen()
    {
        var (bgra, w, h) = Screen(Uri);
        _importer.DecodeAllTexts(bgra, w, h).Should().ContainSingle().Which.Should().Be(Uri);
    }

    [Fact]
    public void DecodeAllTexts_FindsTwoCodes()
    {
        var other = Uri.Replace("GitHub", "GitLab", StringComparison.Ordinal);
        var (bgra, w, h) = Screen(Uri, other);
        _importer.DecodeAllTexts(bgra, w, h).Should().BeEquivalentTo([Uri, other]);
    }

    [Fact]
    public void DecodeAllTexts_EmptyScreen_FindsNothing()
    {
        var (bgra, w, h) = Screen();
        _importer.DecodeAllTexts(bgra, w, h).Should().BeEmpty();
    }

    [Fact]
    public void DecodeAllTexts_RejectsPixelsThatDoNotMatchTheSize()
    {
        var act = () => _importer.DecodeAllTexts(new byte[10], 100, 100);
        act.Should().Throw<QrImportException>();
    }

    [Fact]
    public void DecodeAllTexts_ReadsAPastedPng()
    {
        using var stream = new MemoryStream(_generator.GeneratePng(Uri, 300));
        _importer.DecodeAllTexts(stream).Should().ContainSingle().Which.Should().Be(Uri);
    }

    [Fact]
    public void ImportTexts_AddsAuthenticatorCodes_AndIgnoresOthers()
    {
        var import = new ImportViewModel();
        var found = new List<string>();
        import.AccountImported += (_, a) => found.Add(a.Issuer);

        import.ImportTexts([Uri, "https://example.com/not-a-code"], "on the screen").Should().Be(1);

        found.Should().Equal("GitHub");
        import.Status.Should().Contain("Found 1 authenticator QR codes on the screen and added 1.");
    }

    [Fact]
    public void ImportTexts_ExplainsWhenNothingUseful()
    {
        var import = new ImportViewModel();
        import.ImportTexts([], "on the screen").Should().Be(0);
        import.Status.Should().StartWith("No QR code was found on the screen.");

        import.ImportTexts(["hello"], "on the screen").Should().Be(0);
        import.Status.Should().Be("The QR code on the screen is not an authenticator code.");
    }
}
