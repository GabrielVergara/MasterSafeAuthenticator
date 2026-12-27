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

    /// <summary>How long the start screen shows.</summary>
    public static readonly TimeSpan SplashTime = TimeSpan.FromSeconds(1.4);

    private readonly bool _showSplash;

    public MainView()
        : this(showSplash: true)
    {
    }

    public MainView(bool showSplash)
    {
        _showSplash = showSplash;
        AvaloniaXamlLoader.Load(this);
    }

    // The start screen fades out, then leaves the tree so it costs nothing.
    protected override async void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (this.FindControl<Border>("Splash") is not { } splash || splash.Parent is not Panel root)
        {
            return;
        }

        if (!_showSplash)
        {
            root.Children.Remove(splash);
            return;
        }

        await Task.Delay(SplashTime);
        splash.Opacity = 0;
        await Task.Delay(400);
        root.Children.Remove(splash);
    }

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
