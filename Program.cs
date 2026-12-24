using System;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using DesktopSpider.Model;
using DesktopSpider.Platform;
using DesktopSpider.Sim;
using DesktopSpider.UI;

namespace DesktopSpider
{
    public static class Program
    {
        private static Mutex _mutex;
        private static World _world;
        private static SettingsWindow _settings;
        private static TrayController _tray;
        private static Application _app;

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            _mutex = new Mutex(true, @"Local\DesktopSpider_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                SaveStore.Log("Unhandled: " + e.ExceptionObject);
                try { _world?.Save(); } catch { }
            };

            try
            {
                System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
                _app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                _app.DispatcherUnhandledException += (s, e) =>
                {
                    SaveStore.Log("Dispatcher: " + e.Exception);
                    e.Handled = true;
                };

                _app.Startup += OnStartup;
                _app.Exit += OnExit;
                _app.Run();
            }
            finally
            {
                try { _mutex?.ReleaseMutex(); } catch { }
                _mutex?.Dispose();
            }
        }

        private static void OnStartup(object sender, StartupEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.SessionEnding += OnSessionEnding;

            _world = new World();
            _world.Start();

            _settings = new SettingsWindow(_world, RequestExit);
            _tray = new TrayController(_world, _settings, RequestExit);
        }

        private static void OnDisplayChanged(object sender, EventArgs e)
        {
            _app?.Dispatcher.BeginInvoke(new Action(Monitors.Refresh));
        }

        private static void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            try { _world?.Save(); } catch { }
        }

        private static void RequestExit()
        {
            _app?.Shutdown();
        }

        private static void OnExit(object sender, ExitEventArgs e)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;
            try { _tray?.Dispose(); } catch { }
            try { _settings?.ForceClose(); } catch { }
            try { _world?.Dispose(); } catch { }
        }
    }
}
