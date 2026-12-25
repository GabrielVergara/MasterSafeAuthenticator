// File:    MainView.axaml.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using MasterSafe.Mobile.ViewModels;

namespace MasterSafe.Mobile.Views;

public sealed partial class MainView : UserControl
{
    private MainViewModel? _model;

    public MainView() => AvaloniaXamlLoader.Load(this);

    // The crest turns on every frame, so it is only on screen while About shows; hidden, it would keep the phone busy.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _model?.PropertyChanged -= OnModelChanged;
        _model = DataContext as MainViewModel;
        _model?.PropertyChanged += OnModelChanged;
        UpdateCrest();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ShowMore))
        {
            UpdateCrest();
        }
    }

    private void UpdateCrest()
    {
        if (this.FindControl<Panel>("CrestHost") is not { } host)
        {
            return;
        }

        if (_model?.ShowMore != true)
        {
            host.Children.Clear();
        }
        else if (host.Children.Count == 0)
        {
            host.Children.Add(new SpinningCrest { Height = 68 });
        }
    }
}
