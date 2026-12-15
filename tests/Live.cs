using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace AltLang.Tests
{
    internal static partial class Tests
    {
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

        private static bool WaitUntil(Func<bool> done, int milliseconds = 1400)
        {
            var sw = Stopwatch.StartNew();
            do
            {
                Forms.Application.DoEvents();
                if (done()) return true;
                Thread.Sleep(3);
            } while (sw.ElapsedMilliseconds < milliseconds);
            return false;
        }

        private static void Press(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Forms.Application.DoEvents();
        }

        // Opt-in smoke test. The probe and the settings window are the only
        // windows the test itself may ask to change input language.
        private static void LiveTest()
        {
            var desktop = new Desktop();
            var original = desktop.Read().Layout;
            Check(desktop.Installed(En) && desktop.Installed(Ru), "EN and RU installed");
            Console.WriteLine("Shared keyboard layout: " + desktop.SharedLayout);
            var view = new MainWindow(tempFile);
            view.Title = "AltLang · проверка";
            view.Show();
            var settings = new WindowInteropHelper(view).Handle;
            Check(WaitUntil(() => desktop.Read().Root == settings, 60000), "test settings activated");
            WaitUntil(() => false, 1200);
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Probe.exe");
            var start = new ProcessStartInfo(path, Process.GetCurrentProcess().Id.ToString()) { UseShellExecute = false };
            using (var probe = Process.Start(start))
            {
                try
                {
                    Check(probe.WaitForInputIdle(3000) && WaitUntil(() =>
                    {
                        probe.Refresh();
                        return probe.MainWindowHandle != IntPtr.Zero;
                    }), "test process started");
                    var target = probe.MainWindowHandle;
                    SetForegroundWindow(target);
                    Check(WaitUntil(() => desktop.Read().Root == target), "test process in foreground");
                    var input = desktop.Read();
                    Check(input.Path.Equals(path, StringComparison.OrdinalIgnoreCase) && input.Focus != input.Root,
                        "native foreground process and focused child");
                    if (input.Layout != Ru) desktop.Request(input, Ru, false);
                    Check(WaitUntil(() => desktop.Inspect(target).Layout == Ru), "set RU in probe before pinning");

                    SetForegroundWindow(settings);
                    Check(WaitUntil(() => desktop.Read().Root == settings), "switch to settings");
                    view.ProgramBox.IsDropDownOpen = true;
                    Check(WaitUntil(() => view.ProgramBox.IsDropDownOpen && view.ProgramBox.Items.Count > 0),
                        "program list opens with no previous selection");
                    view.ProgramBox.SelectedItem = view.ProgramBox.Items.Cast<ProgramChoice>().First(p => p.Matches(path));
                    view.ProgramBox.IsDropDownOpen = false;
                    view.LayoutBox.IsDropDownOpen = true;
                    Check(WaitUntil(() => view.LayoutBox.IsDropDownOpen && view.LayoutBox.Items.Count >= 2),
                        "layout list opens");
                    view.LayoutBox.SelectedItem = view.LayoutBox.Items.Cast<LayoutChoice>().First(p => p.Handle == En);
                    view.LayoutBox.IsDropDownOpen = false;
                    var before = desktop.Inspect(settings).Layout;
                    Press(view.ApplyButton);
                    Check(!view.IsVisible && Preferences.Load(tempFile).Enabled, "apply and hide to tray");
                    SetForegroundWindow(target);
                    Check(WaitUntil(() => desktop.Read().Root == target && desktop.Read().Layout == En),
                        "automatic English on activation");
                    foreach (var delay in new[] { 0, 250, 50, 5, 0 })
                    {
                        if (delay > 0) WaitUntil(() => false, delay);
                        var activeProbe = desktop.Read();
                        Check(activeProbe.Root == target && desktop.Request(activeProbe, Ru, false) == RequestResult.Posted,
                            "request accidental RU in probe");
                        // Hold our message pump briefly to confirm the other process changed.
                        bool changed = SpinWait.SpinUntil(() => desktop.Inspect(target).Layout == Ru, 500);
                        Check(changed, "actual Russian layout observed in probe");
                        var elapsed = Stopwatch.StartNew();
                        Check(WaitUntil(() => desktop.Read().Root == target && desktop.Read().Layout == En),
                            "English restored in another process");
                        Console.WriteLine("Delay before RU: {0} ms, repair after observation: {1} ms", delay, elapsed.ElapsedMilliseconds);
                    }
                    view.ShowSettings();
                    Check(WaitUntil(() => desktop.Read().Root == settings && desktop.Read().Layout == before),
                        "outside layout preserved");
                    WaitUntil(() => false, 150);
                    Check(desktop.Read().Root == settings && desktop.Read().Layout == before,
                        "layout outside the target remains stable");
                    var outside = desktop.Read();
                    var other = before == En ? Ru : En;
                    Check(outside.Root == settings && desktop.Request(outside, other, false) == RequestResult.Posted &&
                        WaitUntil(() => desktop.Inspect(settings).Layout == other), "user can change language in another app");
                    WaitUntil(() => false, 125);
                    outside = desktop.Read();
                    Check(outside.Root == settings && outside.Layout == other, "no enforcement in another app");
                    desktop.Request(outside, before, false);
                    Check(WaitUntil(() => desktop.Inspect(settings).Layout == before), "return test window to original layout");
                    Press(view.CloseButton);
                    Check(!view.IsVisible && Preferences.Load(tempFile).Enabled, "closing configured window keeps rule active");
                    view.ShowSettings();
                    Check(WaitUntil(() => desktop.Read().Root == settings), "reopen settings");
                    Press(view.PauseButton);
                    Check(!Preferences.Load(tempFile).Enabled, "pause from UI");
                    SetForegroundWindow(target);
                    Check(WaitUntil(() => desktop.Read().Root == target), "reactivate test program");
                    var current = desktop.Read();
                    Check(current.Root == target, "probe still focused");
                    if (current.Layout != Ru) desktop.Request(current, Ru, false);
                    Check(WaitUntil(() => desktop.Inspect(target).Layout == Ru), "switch while paused");
                    WaitUntil(() => false, 150);
                    Check(desktop.Inspect(target).Layout == Ru, "no automatic changes during pause");
                }
                finally
                {
                    if (!view.IsVisible) view.ShowSettings();
                    view.Activate();
                    WaitUntil(() => desktop.Read().Root == settings, 300);
                    var active = desktop.Read();
                    if (original != IntPtr.Zero && desktop.SharedLayout && active.Root == settings && active.Layout != original)
                    {
                        desktop.Request(active, original, false);
                        WaitUntil(() => desktop.Inspect(settings).Layout == original, 400);
                    }
                    if (!probe.HasExited) probe.CloseMainWindow();
                    Application.Current.Shutdown();
                    Forms.Application.DoEvents();
                }
            }
        }
    }
}
