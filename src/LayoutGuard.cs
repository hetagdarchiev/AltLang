using System;

namespace AltLang
{
    internal struct Foreground
    {
        internal IntPtr Root, Focus, Layout;
        internal uint ProcessId, ThreadId;
        internal string Path;
    }

    internal enum RequestResult { Posted, Moved, Denied, Failed }
    internal enum GuardState { Off, Waiting, Switching, Locked, Denied, Missing, Unresponsive }

    internal interface IDesktop
    {
        bool SharedLayout { get; }
        bool Installed(IntPtr layout);
        Foreground Read();
        RequestResult Request(Foreground window, IntPtr layout, bool useRoot);
    }

    // All state is confined to the UI dispatcher. Only one visit to the selected
    // executable is tracked, even if it opens a series of palettes or dialogs.
    internal sealed class LayoutGuard
    {
        private readonly IDesktop desktop;
        private string target;
        private IntPtr wanted, previous, lastFocus;
        private bool posted;
        private int attempts;
        private long retryAt;

        internal GuardState State { get; private set; }
        internal bool Inside { get; private set; }
        internal bool Enabled { get { return target != null; } }

        internal LayoutGuard(IDesktop desktop)
        {
            this.desktop = desktop;
        }

        internal void Start(string path, IntPtr layout)
        {
            if (string.IsNullOrEmpty(path) || layout == IntPtr.Zero)
                throw new ArgumentException("Выберите программу и раскладку.");

            if (Enabled && target == path && wanted == layout) return;
            Stop();
            target = path;
            wanted = layout;
            State = GuardState.Waiting;
        }

        internal void Stop()
        {
            if (Inside) Leave(desktop.Read());
            target = null;
            State = GuardState.Off;
        }

        private void Leave(Foreground next)
        {
            // In per-window mode Windows owns the transition. In shared mode
            // undo our own change once, only if the pinned layout is still active.
            if (posted && previous != IntPtr.Zero && previous != wanted &&
                next.Layout == wanted && desktop.SharedLayout && desktop.Installed(previous))
                desktop.Request(next, previous, false);

            Inside = posted = false;
            lastFocus = previous = IntPtr.Zero;
            attempts = 0;
        }

        internal void Tick(long now)
        {
            if (!Enabled) return;
            var window = desktop.Read();
            // During Alt+Tab and desktop transitions Windows can briefly report no window.
            if (window.Root == IntPtr.Zero || window.Layout == IntPtr.Zero) return;

            if (!string.Equals(target, window.Path, StringComparison.OrdinalIgnoreCase))
            {
                if (Inside) Leave(window);
                State = GuardState.Waiting;
                return;
            }

            if (!Inside)
            {
                Inside = true;
                previous = desktop.SharedLayout ? window.Layout : IntPtr.Zero;
            }
            if (window.Layout == wanted)
            {
                attempts = 0;
                State = GuardState.Locked;
                return;
            }

            if (lastFocus != window.Focus)
            {
                attempts = 0;
                lastFocus = window.Focus;
            }
            if (attempts > 0 && now < retryAt) return;
            if (!desktop.Installed(wanted))
            {
                State = GuardState.Missing;
                attempts = 1;
                retryAt = now + 1500;
                return;
            }

            // A custom edit control may swallow the request. Retry on its main
            // window, then back off so a hung window cannot build up a queue.
            var result = desktop.Request(window, wanted, attempts % 2 == 1);
            if (result == RequestResult.Moved) return;
            attempts++;
            if (result == RequestResult.Posted)
            {
                posted = true;
                State = attempts <= 3 ? GuardState.Switching : GuardState.Unresponsive;
            }
            else
            {
                State = result == RequestResult.Denied ? GuardState.Denied : GuardState.Unresponsive;
            }
            // Another hotkey can be pressed before the first success is sampled.
            // Allow one early retry, even if both changes happened between ticks.
            retryAt = now + (State != GuardState.Switching ? 1500 : attempts == 1 ? 12 : 60);
        }
    }
}
