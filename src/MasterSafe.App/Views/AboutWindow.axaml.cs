// File:    AboutWindow.axaml.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using MasterSafe.App.Services;
using MasterSafe.App.ViewModels;

namespace MasterSafe.App.Views;

public partial class AboutWindow : Window
{
    private const double BaseWidth = 560;

    public AboutWindow()
        : this(1.0, null)
    {
    }

    /// <summary>
    /// Opens at the text size of the main window. The height follows the content, so nothing is cut off, and stops at the
    /// screen: only then does the content scroll.
    /// </summary>
    public AboutWindow(double scale, Screen? screen)
    {
        InitializeComponent();
        DataContext = new AboutViewModel();

        scale = Math.Clamp(scale, 0.5, 4.0);
        this.FindControl<LayoutTransformControl>("ZoomHost")!.LayoutTransform = new ScaleTransform(scale, scale);

        var maxWidth = double.PositiveInfinity;
        if (screen is not null)
        {
            maxWidth = screen.WorkingArea.Width / screen.Scaling * 0.95;
            MaxHeight = screen.WorkingArea.Height / screen.Scaling * 0.9;
        }

        Width = Math.Min(maxWidth, BaseWidth * scale);
        MinWidth = Math.Min(Width, MinWidth * scale);
        SpinCrest();
    }

    // The crest turns slowly like a coin, as on the author's site. Not when the system asks for less motion.
    private void SpinCrest()
    {
        if (MotionPreference.IsReduced() || this.FindControl<Image>("Crest")?.RenderTransform is not ScaleTransform turn)
        {
            return;
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) => turn.ScaleX = Math.Cos(clock.Elapsed.TotalSeconds * Math.PI * 2 / CrestTurnSeconds);
        Opened += (_, _) => timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    private const double CrestTurnSeconds = 6;

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();
}
