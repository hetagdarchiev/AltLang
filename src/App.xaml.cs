using System;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("AltLang")]
[assembly: AssemblyProduct("AltLang")]
[assembly: AssemblyDescription("Закрепление раскладки клавиатуры для одной программы")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: InternalsVisibleTo("AltLang.Tests")]

namespace AltLang
{
    public partial class App : Application
    {
        private EventWaitHandle showSettings;
        private RegisteredWaitHandle listener;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("ru-RU");
            bool first;
            showSettings = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\AltLang.Show.58e995cd-d325-428e-9694-68745ebc4781", out first);
            if (!first)
            {
                showSettings.Set();
                Shutdown();
                return;
            }

            var window = new MainWindow();
            MainWindow = window;
            listener = ThreadPool.RegisterWaitForSingleObject(showSettings,
                (state, timeout) => Dispatcher.BeginInvoke(new Action(window.ShowSettings)),
                null, Timeout.Infinite, false);
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            listener?.Unregister(null);
            showSettings?.Dispose();
            base.OnExit(e);
        }
    }
}
