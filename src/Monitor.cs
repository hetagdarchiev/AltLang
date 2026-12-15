using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AltLang
{
    internal sealed class LayoutMonitor : IDisposable
    {
        private const uint ForegroundChanged = 3;
        private const int ShellLanguage = 8;
        private static readonly TimeSpan ActiveInterval = TimeSpan.FromMilliseconds(15);
        private static readonly TimeSpan IdleInterval = TimeSpan.FromMilliseconds(500);
        private readonly LayoutGuard guard = new LayoutGuard(new Desktop());
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Input);
        private readonly WinEvent callback;
        private readonly HwndSource source;
        private readonly int shellMessage;
        private IntPtr foregroundHook;
        private bool shellRegistered, pending;
        private GuardState lastState;

        private delegate void WinEvent(IntPtr hook, uint eventType, IntPtr hwnd,
            int objectId, int childId, uint threadId, uint time);

        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint firstEvent,
            uint lastEvent, IntPtr module, WinEvent callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string name);

        internal event Action<GuardState> StateChanged;

        internal LayoutMonitor(HwndSource source)
        {
            this.source = source;
            callback = (hook, e, hwnd, obj, child, thread, time) => ScheduleCheck();
            shellMessage = RegisterWindowMessage("SHELLHOOK");
            timer.Tick += (s, e) => Check();
        }

        internal void Start(string target, IntPtr layout)
        {
            if (!guard.Enabled)
            {
                // Out-of-context notifications. No keyboard hook or injected code.
                foregroundHook = SetWinEventHook(ForegroundChanged, ForegroundChanged,
                    IntPtr.Zero, callback, 0, 0, 0);
                shellRegistered = shellMessage != 0 && RegisterShellHookWindow(source.Handle);
                if (shellRegistered) source.AddHook(Receive);
            }
            guard.Start(target, layout);
            Check();
            timer.Start();
        }

        private IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == shellMessage && wParam.ToInt64() == ShellLanguage) ScheduleCheck();
            return IntPtr.Zero;
        }

        private void ScheduleCheck()
        {
            if (pending || !guard.Enabled) return;
            pending = true;
            timer.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                pending = false;
                Check();
            }));
        }

        private void Check()
        {
            if (!guard.Enabled) return;
            guard.Tick(clock.ElapsedMilliseconds);
            // Some shells don't report language changes. Poll quickly only
            // while working in the selected program.
            var interval = guard.Inside || foregroundHook == IntPtr.Zero ? ActiveInterval : IdleInterval;
            if (timer.Interval != interval) timer.Interval = interval;
            if (guard.State == lastState) return;
            lastState = guard.State;
            StateChanged?.Invoke(lastState);
        }

        internal void Stop()
        {
            timer.Stop();
            guard.Stop();
            lastState = GuardState.Off;
            if (foregroundHook != IntPtr.Zero)
            {
                UnhookWinEvent(foregroundHook);
                foregroundHook = IntPtr.Zero;
            }
            if (shellRegistered)
            {
                if (!source.IsDisposed)
                {
                    source.RemoveHook(Receive);
                    DeregisterShellHookWindow(source.Handle);
                }
                shellRegistered = false;
            }
        }

        public void Dispose() => Stop();
    }
}
