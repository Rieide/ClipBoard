using Avalonia;
using System;
using System.Threading;

namespace ClipBoard
{
    internal sealed class Program
    {
        private const string MutexName = "ClipBoard.SingleInstance.{F4D7B6E0-2A0E-4F33-9D9E-7E84A6B5C8B1}";
        public const string ShowEventName = "ClipBoard.Show.{F4D7B6E0-2A0E-4F33-9D9E-7E84A6B5C8B1}";

        private static Mutex? _mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            _mutex = new Mutex(true, MutexName, out bool created);
            if (!created)
            {
                try
                {
                    if (EventWaitHandle.TryOpenExisting(ShowEventName, out var existing))
                    {
                        existing.Set();
                        existing.Dispose();
                    }
                }
                catch { }
                return;
            }

            try
            {
                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            }
            finally
            {
                try { _mutex.ReleaseMutex(); } catch { }
                _mutex.Dispose();
            }
        }

        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
    }
}
