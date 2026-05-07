using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using ClipBoard.Services;
using ClipBoard.ViewModels;
using ClipBoard.Views;

namespace ClipBoard
{
    public partial class App : Application
    {
        private EventWaitHandle? _showSignal;
        private CancellationTokenSource? _signalCts;
        private bool _quitRequested;

        private static LocalizationService Loc => LocalizationService.Instance;

        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                DisableAvaloniaDataAnnotationValidation();
                var vm = new MainWindowViewModel();
                var window = new MainWindow { DataContext = vm };
                desktop.MainWindow = window;
                desktop.ShutdownRequested += (_, _) => vm.Cleanup();
                StartShowSignalListener(window);
                UpdateTrayMenu();
                Loc.PropertyChanged += OnLanguageChanged;
            }

            base.OnFrameworkInitializationCompleted();
        }

        private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
        {
            Dispatcher.UIThread.Post(UpdateTrayMenu);
        }

        private void UpdateTrayMenu()
        {
            var icons = TrayIcon.GetIcons(this);
            if (icons == null || icons.Count == 0) return;
            var trayIcon = icons[0];
            trayIcon.ToolTipText = Loc["tray.tooltip"];
            var menu = trayIcon.Menu as NativeMenu;
            if (menu == null || menu.Items.Count < 3) return;
            ((NativeMenuItem)menu.Items[0]).Header = Loc["tray.show"];
            ((NativeMenuItem)menu.Items[2]).Header = Loc["tray.exit"];
        }

        public bool QuitRequested => _quitRequested;

        private void StartShowSignalListener(MainWindow window)
        {
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
            _signalCts = new CancellationTokenSource();
            var ct = _signalCts.Token;
            _ = System.Threading.Tasks.Task.Run(() =>
            {
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        if (WaitHandle.WaitAny([_showSignal, ct.WaitHandle]) != 0) break;
                        Dispatcher.UIThread.Post(() => ShowAndActivate(window));
                    }
                    catch { break; }
                }
            }, ct);
        }

        public static void ShowAndActivate(Avalonia.Controls.Window window)
        {
            if (!window.IsVisible) window.Show();
            if (window.WindowState == Avalonia.Controls.WindowState.Minimized)
                window.WindowState = Avalonia.Controls.WindowState.Normal;
            window.Activate();
        }

        private void OnTrayClicked(object? sender, EventArgs e)
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow != null)
                ShowAndActivate(desktop.MainWindow);
        }

        private void OnTrayShowClicked(object? sender, EventArgs e) => OnTrayClicked(sender, e);

        private void OnTrayQuitClicked(object? sender, EventArgs e)
        {
            _quitRequested = true;
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                desktop.Shutdown();
        }

        private void DisableAvaloniaDataAnnotationValidation()
        {
            var dataValidationPluginsToRemove =
                BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

            foreach (var plugin in dataValidationPluginsToRemove)
                BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
