// File:    App.axaml.cs
// Project: MasterSafe
// Author:  Gabriel Vergara Ezcurdia
// License: See LICENSE

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using MasterSafe.Mobile.Services;
using MasterSafe.Mobile.ViewModels;
using MasterSafe.Mobile.Views;

namespace MasterSafe.Mobile;

public sealed class App : Application
{
    /// <summary>Set by the Android project before the app starts.</summary>
    public static IMobilePlatform? Platform { get; set; }

    /// <summary>The running app, so the Android activity can lock it when it goes to the background.</summary>
    public static MainViewModel? Main { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime single && Platform is not null)
        {
            Loc.Install();
            SearchBoxes.Install();
            var settings = MobileSettings.Read(Path.Combine(Platform.DataFolder, MobileSettings.FileName));
            Loc.Use(settings.Language, Platform.Language);
            MobileTheme.Apply(settings.Theme, settings.Colour);
            // The screens sit in a holder, so a new language can build them again with every text read in it. The vault
            // stays as it is.
            var holder = new Decorator();
            Main = new MainViewModel(Platform, new StorageFilePicker(() => TopLevel.GetTopLevel(holder)?.StorageProvider));
            holder.Child = new MainView { DataContext = Main };
            single.MainView = holder;
            Main.LanguageChanged += (_, _) => holder.Child = new MainView(showSplash: false) { DataContext = Main };

            // An error that nothing caught is kept and shown instead of closing the app (test version).
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                Main.OnUnexpectedError(e.Exception);
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(e.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (_, e) => CrashLog.Write(e.Exception);

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                if (Main.IsUnlocked)
                {
                    Main.Tick();
                }
            };
            timer.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
