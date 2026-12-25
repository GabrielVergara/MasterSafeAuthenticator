// File:    MainView.axaml.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace MasterSafe.Mobile.Views;

public sealed partial class MainView : UserControl
{
    public MainView() => AvaloniaXamlLoader.Load(this);
}
