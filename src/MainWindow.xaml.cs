using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Xml;
using Forms = System.Windows.Forms;

namespace AltLang
{
    public partial class MainWindow : Window
    {
        private readonly string settingsFile;
        private Preferences saved;
        private LayoutMonitor monitor;
        private Forms.NotifyIcon tray;
        private Forms.ToolStripMenuItem trayPause, trayHeader;
        private System.Drawing.Icon appIcon;
        private bool updating, exiting;
        private string warning;
        private ProgramChoice Program => ProgramBox.SelectedItem as ProgramChoice;
        private LayoutChoice Layout => LayoutBox.SelectedItem as LayoutChoice;

        public MainWindow() : this(Preferences.FileName) { }

        internal MainWindow(string settingsFile)
        {
            this.settingsFile = settingsFile;
            InitializeComponent();
            MaxHeight = SystemParameters.WorkArea.Height;
            try
            {
                saved = Preferences.Load(settingsFile);
                if (saved != null) ChooseProgram(new ProgramChoice(saved.Program));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException ||
                                        ex is XmlException || ex is ArgumentException || ex is InvalidDataException)
            {
                saved = null;
                warning = "Не удалось прочитать настройки. Выберите программу и раскладку заново.";
            }
            SetLanguages(saved?.LayoutId);
            RefreshView();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            monitor = new LayoutMonitor((HwndSource)PresentationSource.FromVisual(this));
            monitor.StateChanged += Report;
            if (saved != null) RunSavedRule();
        }

        private void CreateTray()
        {
            if (tray != null) return;
            appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            var menu = new Forms.ContextMenuStrip();
            trayHeader = new Forms.ToolStripMenuItem { Enabled = false };
            menu.Items.Add(trayHeader);
            menu.Items.Add("Открыть AltLang", null, (s, e) => ShowSettings());
            trayPause = new Forms.ToolStripMenuItem("Приостановить", null, (s, e) => TogglePause());
            menu.Items.Add(trayPause);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Выход", null, (s, e) => Exit());
            tray = new Forms.NotifyIcon { Icon = appIcon, ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) ShowSettings(); };
            tray.BalloonTipClicked += (s, e) => ShowSettings();
        }

        private void RunSavedRule()
        {
            CreateTray();
            var language = LayoutChoice.List().FirstOrDefault(item => item.Id == saved.LayoutId);
            if (saved.Enabled && language != null) monitor.Start(saved.Program, language.Handle);
            else monitor.Stop();

            var name = Path.GetFileName(saved.Program);
            var summary = (name.Length > 30 ? name.Substring(0, 29) + "…" : name) + " → " + (language?.Code ?? "?");
            trayHeader.Text = summary.Replace("&", "&&");
            tray.Text = "AltLang · " + (language == null ? "Нет раскладки" : saved.Enabled ? summary : "На паузе");
            trayPause.Text = saved.Enabled ? "Приостановить" : "Возобновить";
            trayPause.Enabled = language != null;
            RefreshView();
        }

        private void Report(GuardState state)
        {
            string message;
            switch (state)
            {
                case GuardState.Denied:
                    message = "Windows отклонила смену раскладки. Проверьте, что обе программы запущены с одинаковыми правами.";
                    break;
                case GuardState.Unresponsive:
                    message = "Окно не приняло смену раскладки. Проверьте выбранную программу и попробуйте щёлкнуть в поле ввода.";
                    break;
                case GuardState.Missing:
                    message = "Раскладка больше недоступна. Выберите другую или добавьте её в настройках Windows.";
                    break;
                case GuardState.Locked:
                    message = null;
                    break;
                default: return;
            }
            if (warning == message) return;
            warning = message;
            if (message != null && !IsVisible) tray.ShowBalloonTip(5000, "AltLang", message, Forms.ToolTipIcon.Warning);
            RefreshView();
        }

        internal void ShowSettings()
        {
            if (exiting) return;
            if (!IsVisible)
            {
                if (saved != null) ChooseProgram(new ProgramChoice(saved.Program));
                SetLanguages(saved?.LayoutId);
                RefreshView();
                Show();
            }
            WindowState = WindowState.Normal;
            Activate();
        }

        private void ChooseProgram(ProgramChoice item)
        {
            updating = true;
            ProgramBox.ItemsSource = new[] { item };
            ProgramBox.SelectedItem = item;
            updating = false;
        }

        private void ListPrograms(object sender, EventArgs e)
        {
            var path = Program?.Path;
            var windows = ProgramChoice.List(path);
            updating = true;
            ProgramBox.ItemsSource = windows;
            ProgramBox.SelectedItem = windows.FirstOrDefault(item => item.Matches(path));
            updating = false;
            RefreshView();
        }

        private void Browse(object sender, RoutedEventArgs e)
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Выберите исполняемый файл программы",
                Filter = "Программы (*.exe)|*.exe",
                CheckFileExists = true
            };
            if (picker.ShowDialog(this) != true) return;
            var item = new ProgramChoice(picker.FileName);
            if (item.Matches(Assembly.GetExecutingAssembly().Location))
            {
                MessageBox.Show(this, "Выберите программу, в которой нужно закрепить раскладку.",
                    "AltLang", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ChooseProgram(item);
            warning = null;
            RefreshView();
        }

        private void SetLanguages(uint? id)
        {
            updating = true;
            var list = LayoutChoice.List();
            LayoutBox.ItemsSource = list;
            LayoutBox.SelectedItem = id.HasValue ? list.FirstOrDefault(item => item.Id == id)
                : list.FirstOrDefault(item => item.Code == "EN");
            updating = false;
        }

        private void ListLanguages(object sender, EventArgs e)
        {
            SetLanguages(Layout?.Id ?? saved?.LayoutId);
            RefreshView();
        }

        private void SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (updating || !IsInitialized) return;
            warning = null;
            RefreshView();
        }

        private void RefreshView()
        {
            bool configured = saved != null;
            bool enabled = configured && saved.Enabled;
            bool matches = configured && Program != null && Program.Matches(saved.Program) && Layout?.Id == saved.LayoutId;
            bool missing = configured && !LayoutBox.Items.Cast<LayoutChoice>().Any(item => item.Id == saved.LayoutId);
            Keycap.Content = Layout?.Code ?? "?";
            StatusBadge.Visibility = configured ? Visibility.Visible : Visibility.Collapsed;
            StatusBadge.Background = new SolidColorBrush(enabled && !missing
                ? Color.FromRgb(214, 246, 235) : Color.FromRgb(234, 235, 244));
            StatusText.Foreground = new SolidColorBrush(enabled && !missing
                ? Color.FromRgb(10, 112, 80) : Color.FromRgb(79, 84, 111));
            StatusText.Text = missing ? "Нет раскладки" : enabled ? "Включено" : "На паузе";
            PauseButton.Visibility = enabled && matches ? Visibility.Visible : Visibility.Collapsed;
            ApplyButton.IsEnabled = Program != null && Layout != null;
            ApplyLabel.Text = !matches ? "Закрепить и свернуть" : enabled ? "Свернуть в трей" : "Возобновить и свернуть";
            string message = warning;
            if (Layout == null && message == null)
                message = missing ? "Сохранённая раскладка недоступна. Выберите другую или добавьте прежнюю в Windows."
                    : "Выберите раскладку из списка. Если нужна английская, добавьте её в параметрах Windows.";
            NoticeText.Text = message;
            Notice.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
            CloseButton.ToolTip = configured ? "Свернуть в трей" : "Закрыть";
            MinimizeButton.ToolTip = configured ? "Свернуть в трей" : "Свернуть";
        }

        private bool Save(Preferences value)
        {
            try { value.Save(settingsFile); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ShowSettings();
                MessageBox.Show(this, "Не удалось сохранить настройки в " + settingsFile + Environment.NewLine + ex.Message,
                    "AltLang", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            saved = value;
            warning = null;
            RunSavedRule();
            return true;
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            if (Program == null || Layout == null) return;
            if (!new Desktop().Installed(Layout.Handle))
            {
                SetLanguages(Layout.Id);
                RefreshView();
                return;
            }
            if (Save(new Preferences(Program.Path, Layout.Id, true))) Hide();
        }

        private void Pause(object sender, RoutedEventArgs e) => TogglePause();

        private void TogglePause()
        {
            if (saved != null) Save(new Preferences(saved.Program, saved.LayoutId, !saved.Enabled));
        }

        private void Minimize(object sender, RoutedEventArgs e)
        {
            if (saved == null) WindowState = WindowState.Minimized;
            else Hide();
        }

        private void Dismiss(object sender, RoutedEventArgs e) => Close();

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!exiting && saved != null)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnClosing(e);
        }

        private void Exit()
        {
            exiting = true;
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            exiting = true;
            monitor?.Dispose();
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                appIcon.Dispose();
            }
            base.OnClosed(e);
            Application.Current?.Shutdown();
        }
    }
}
