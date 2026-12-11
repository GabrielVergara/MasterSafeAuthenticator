// File:    SecretTextBox.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using MasterSafe.Core;

namespace MasterSafe.App.Views;

/// <summary>
/// A text box for passwords and other secrets. A normal text box gives its plain text to accessibility clients even when
/// it shows dots, so a screen reader could speak the master password and any program using UI Automation could read it.
/// This one reports dots instead, so a screen reader user still hears that something was typed, and how much.
/// <para>
/// It can also show a stored secret (<see cref="StoredSecret"/>) without holding its text: the box stays empty and shows
/// one dot per character. Only when the box gets the focus or the secret is revealed is the text put into the box, and
/// <see cref="StoredSecret"/> is set to null, so from then on the text in the box is what counts. A secret that is only
/// looked at, or copied, is never turned into a string.
/// </para>
/// </summary>
public class SecretTextBox : TextBox
{
    /// <summary>A secret to show as dots until the user starts to edit or reveals it. Bound two-way.</summary>
    public static readonly StyledProperty<SecretText?> StoredSecretProperty =
        AvaloniaProperty.Register<SecretTextBox, SecretText?>(nameof(StoredSecret), defaultBindingMode: BindingMode.TwoWay);

    private string? _placeholder;

    static SecretTextBox()
    {
        StoredSecretProperty.Changed.AddClassHandler<SecretTextBox>((box, _) => box.ShowStored());
        RevealPasswordProperty.Changed.AddClassHandler<SecretTextBox>((box, e) =>
        {
            if (e.NewValue is true)
            {
                box.LoadStored();
            }
        });
    }

    public SecretTextBox() => PasswordChar = '●';

    /// <summary>The stored secret shown as dots, or null when the text in the box is what counts.</summary>
    public SecretText? StoredSecret
    {
        get => GetValue(StoredSecretProperty);
        set => SetValue(StoredSecretProperty, value);
    }

    /// <summary>Looks exactly like a text box.</summary>
    protected override Type StyleKeyOverride => typeof(TextBox);

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new SecretPeer(this);

    /// <inheritdoc />
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        LoadStored();
        base.OnGotFocus(e);
    }

    // Shows the stored secret as dots in the placeholder, which is drawn but is not the box's text.
    private void ShowStored()
    {
        if (StoredSecret is { IsEmpty: false } stored)
        {
            _placeholder ??= PlaceholderText;
            PlaceholderText = new string(PasswordChar, Math.Min(stored.Length, 64));
        }
        else if (_placeholder is not null)
        {
            PlaceholderText = _placeholder;
            _placeholder = null;
        }
    }

    // The user is about to edit or read the secret: from here on the box holds its text.
    private void LoadStored()
    {
        if (StoredSecret is not { } stored)
        {
            return;
        }

        var text = stored.IsExpired ? string.Empty : stored.Reveal();
        StoredSecret = null;
        Text = text;
        CaretIndex = text.Length;
    }

    private int ShownLength => StoredSecret?.Length ?? Text?.Length ?? 0;

    private sealed class SecretPeer(SecretTextBox owner) : ControlAutomationPeer(owner), IValueProvider
    {
        public bool IsReadOnly => owner.IsReadOnly;

        public string Value => new('●', owner.ShownLength);

        // Voice input and other assistive tools may still type into the box.
        public void SetValue(string? value)
        {
            owner.StoredSecret = null;
            owner.Text = value;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;
    }
}
