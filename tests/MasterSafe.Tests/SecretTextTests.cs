// File:    SecretTextTests.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.Text;
using System.Text.Json;
using FluentAssertions;
using MasterSafe.Core;
using Xunit;

namespace MasterSafe.Tests;

// ForgetAll changes state shared by every secret, so these tests do not run in parallel with the others that use it.
[Collection(SecretTextCollection.Name)]
public sealed class SecretTextTests
{
    private sealed record Holder(SecretText Secret, string Name);

    [Theory]
    [InlineData("hunter2")]
    [InlineData("ñandú €100 🔑 \"quoted\" \\ back\nslash")]
    [InlineData("a")]
    public void Round_trips_the_text(string text)
    {
        var secret = SecretText.From(text);

        secret.Reveal().Should().Be(text);
        secret.Length.Should().Be(text.Length);
        secret.IsEmpty.Should().BeFalse();
        secret.Use(span => span.SequenceEqual(text)).Should().BeTrue();
    }

    [Fact]
    public void Empty_and_null_are_the_empty_secret()
    {
        SecretText.From((string?)null).Should().BeSameAs(SecretText.Empty);
        SecretText.From(string.Empty).Should().BeSameAs(SecretText.Empty);
        SecretText.Empty.Reveal().Should().BeEmpty();
        SecretText.Empty.ToString().Should().BeEmpty();
    }

    [Fact]
    public void The_text_is_not_kept_in_memory_as_plain_bytes()
    {
        var secret = SecretText.From("Correct-Horse-Battery-Staple");
        var field = typeof(SecretText).GetField("_sealed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var stored = (byte[])field.GetValue(secret)!;

        stored.AsSpan().IndexOf(Encoding.Unicode.GetBytes("Correct-Horse")).Should().Be(-1);
        stored.AsSpan().IndexOf(Encoding.UTF8.GetBytes("Correct-Horse")).Should().Be(-1);
    }

    [Fact]
    public void Equal_texts_are_equal_and_share_a_hash()
    {
        SecretText a = "same", b = "same", c = "other";

        (a == b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
        (a == c).Should().BeFalse();
        a.Equals(null).Should().BeFalse();
        new[] { a, b, c }.Distinct().Should().HaveCount(2);
    }

    [Fact]
    public void ToString_never_shows_the_text()
    {
        SecretText secret = "do-not-log-me";

        secret.ToString().Should().NotContain("log");
        $"{secret}".Should().NotContain("log");
    }

    [Fact]
    public void ForgetAll_makes_older_secrets_unreadable()
    {
        SecretText before = "before the lock";

        SecretText.ForgetAll();

        before.IsExpired.Should().BeTrue();
        before.Invoking(s => s.Reveal()).Should().Throw<InvalidOperationException>();
        SecretText.Empty.IsExpired.Should().BeFalse();
        SecretText after = "after the lock";
        after.Reveal().Should().Be("after the lock");
        after.IsExpired.Should().BeFalse();
    }

    [Fact]
    public void Json_keeps_the_vault_format_an_ordinary_string()
    {
        var holder = new Holder("päss \"x\" €", "n");

        var json = JsonSerializer.Serialize(holder);
        json.Should().Be(JsonSerializer.Serialize(new { Secret = "päss \"x\" €", Name = "n" }));

        var back = JsonSerializer.Deserialize<Holder>(json)!;
        back.Secret.Reveal().Should().Be("päss \"x\" €");
        back.Name.Should().Be("n");
    }

    [Theory]
    [InlineData("""{"Secret":null,"Name":"n"}""")]
    [InlineData("""{"Secret":"","Name":"n"}""")]
    public void Json_null_or_empty_reads_as_empty(string json)
        => JsonSerializer.Deserialize<Holder>(json)!.Secret.Should().BeSameAs(SecretText.Empty);

    [Theory]
    [InlineData("""{"Secret":5,"Name":"n"}""")]
    [InlineData("""{"Secret":{},"Name":"n"}""")]
    public void Json_that_is_not_a_string_is_refused(string json)
        => FluentActions.Invoking(() => JsonSerializer.Deserialize<Holder>(json)).Should().Throw<JsonException>();

    [Fact]
    public void Json_escapes_are_decoded()
        => JsonSerializer.Deserialize<Holder>("""{"Secret":"añ\n\"b\"","Name":"n"}""")!.Secret.Reveal().Should().Be("añ\n\"b\"");
}

/// <summary>Runs the tests that call <see cref="SecretText.ForgetAll"/> on their own.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SecretTextCollection
{
    public const string Name = "SecretText";
}
