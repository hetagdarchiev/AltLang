using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AltLang.Tests
{
    internal static partial class Tests
    {
        private static readonly IntPtr En = new IntPtr(0x04090409);
        private static readonly IntPtr Ru = new IntPtr(0x04190419);
        private static readonly IntPtr Fr = new IntPtr(0x040C040C);
        private const string Target = @"C:\Apps\Пример\Editor.exe";
        private const string Other = @"C:\Other\Editor.exe";
        private static int passed;
        private static string tempFile;

        private sealed class Fake : IDesktop
        {
            public bool SharedLayout { get; set; } = true;
            public bool Available = true;
            public Foreground Window = new Foreground
            {
                Root = new IntPtr(1), Focus = new IntPtr(2), Layout = Ru, Path = Other
            };
            public readonly List<IntPtr> Requests = new List<IntPtr>();
            public bool Root;
            public RequestResult Result = RequestResult.Posted;
            public bool Installed(IntPtr layout) => Available;
            public Foreground Read() => Window;
            public RequestResult Request(Foreground window, IntPtr layout, bool useRoot)
            {
                Root = useRoot;
                Requests.Add(layout);
                return Result;
            }
        }

        private static void Check(bool success, string label)
        {
            if (!success) throw new Exception("FAIL: " + label);
            Console.WriteLine("OK    " + label);
            passed++;
        }

        private static void GuardTests()
        {
            var d = new Fake();
            var guard = new LayoutGuard(d);
            guard.Start(Target, En);
            guard.Tick(0);
            Check(d.Requests.Count == 0 && !guard.Inside, "same filename, different executable");

            d.Window.Path = Target.ToUpperInvariant();
            guard.Tick(1);
            Check(d.Requests.SequenceEqual(new[] { En }) && !d.Root, "enter by full path, prefer focused control");
            guard.Tick(7);
            Check(d.Requests.Count == 1, "asynchronous request is not repeated on every tick");
            guard.Tick(16);
            Check(d.Root && d.Requests.Count == 2, "fall back to root for a custom control");
            d.Window.Layout = En;
            guard.Tick(90);
            Check(guard.State == GuardState.Locked && d.Requests.Count == 2, "no work while correct");
            d.Window.Layout = Ru;
            guard.Tick(91);
            Check(d.Requests.Count == 3 && d.Requests.Last() == En, "repair a second accidental change immediately");
            d.Window.Layout = En;
            d.Window.Root = IntPtr.Zero;
            guard.Tick(92);
            Check(guard.Inside && d.Requests.Count == 3, "transient null foreground is ignored");
            d.Window.Root = new IntPtr(3);
            d.Window.Focus = new IntPtr(4);
            guard.Tick(93);
            Check(guard.Inside && d.Requests.Count == 3, "same program dialog retains original language");
            d.Window.Path = Other;
            guard.Tick(100);
            guard.Tick(110);
            Check(d.Requests.Count == 4 && d.Requests.Last() == Ru, "restore a shared layout just once");

            foreach (bool local in new[] { true, false })
            {
                d.SharedLayout = !local;
                d.Window.Path = Target;
                d.Window.Layout = Ru;
                guard.Tick(200);
                int requests = d.Requests.Count;
                d.Window.Path = Other;
                d.Window.Layout = local ? En : Fr;
                guard.Tick(215);
                Check(d.Requests.Count == requests, local ? "leave per-window layouts alone" : "respect third language on exit");
            }
            d.Window.Path = Target;
            d.Window.Layout = Ru;
            d.Result = RequestResult.Denied;
            guard.Tick(300);
            int before = d.Requests.Count;
            guard.Tick(475);
            Check(guard.State == GuardState.Denied && before == d.Requests.Count, "permission failure and backoff");
            guard.Stop();
            guard.Tick(5000);
            Check(!guard.Enabled && before == d.Requests.Count, "pause");
            d.Result = RequestResult.Posted;
            d.Available = false;
            guard.Start(Target, En);
            guard.Tick(5100);
            Check(guard.State == GuardState.Missing && before == d.Requests.Count, "missing layout");
            d.Available = true;
            guard.Tick(6700);
            d.Window.Layout = En;
            guard.Tick(6720);
            guard.Stop();
            Check(d.Requests.Count == before + 2 && d.Requests.Last() == Ru, "stop after recovery");
        }

        private static void StoreTests()
        {
            Check(Preferences.Load(tempFile) == null, "empty preferences");
            new Preferences(Target, 0x04090409, true).Save(tempFile);
            var value = Preferences.Load(tempFile);
            Check(value.Program == Target && value.Enabled && value.LayoutId == 0x04090409, "Unicode settings round trip");
            new Preferences(Target, 0x04190419, false).Save(tempFile);
            Check(!Preferences.Load(tempFile).Enabled, "persist pause");
            File.WriteAllText(tempFile, "<AltLang/>");
            bool rejected = false;
            try { Preferences.Load(tempFile); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "reject malformed configuration");
            File.Delete(tempFile);
        }

        private static void Render(FrameworkElement element, string name, int dpi = 96)
        {
            var size = new Size(534, double.PositiveInfinity);
            element.Measure(size);
            element.Arrange(new Rect(0, 0, size.Width, element.DesiredSize.Height));
            element.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * dpi / 96),
                (int)Math.Ceiling(element.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
            bmp.Render(element);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var stream = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name + ".png")))
                png.Save(stream);
        }

        private static void UiTests()
        {
            var view = new MainWindow(tempFile);
            view.Surface.Background = view.Background;
            Check(!view.ApplyButton.IsEnabled && view.ProgramBox.SelectedIndex == -1, "select an app before enabling");
            var languages = LayoutChoice.List();
            if (languages.Any(item => item.Code == "EN"))
                Check(((LayoutChoice)view.LayoutBox.SelectedItem).Code == "EN", "English default");
            Render(view.Surface, "FirstRun");
            if (languages.Count > 0)
            {
                var name = new string('W', 120) + ".exe";
                new Preferences(@"C:\Very long path\" + name, languages[0].Id, true).Save(tempFile);
                var configured = new MainWindow(tempFile);
                configured.Surface.Background = configured.Background;
                Render(configured.Surface, "Enabled", 144);
                Check(configured.ApplyButton.IsEnabled && configured.PauseButton.Visibility == Visibility.Visible,
                    "saved app and pause button");
                File.Delete(tempFile);
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            tempFile = Path.Combine(Path.GetTempPath(), "AltLang-Test-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                GuardTests();
                StoreTests();
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/AltLang;component/Controls.xaml", UriKind.Relative)
                });
                UiTests();
                if (args.Contains("--live")) LiveTest();
                Console.WriteLine("Passed " + passed + " checks.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally { if (File.Exists(tempFile)) File.Delete(tempFile); }
        }
    }
}
