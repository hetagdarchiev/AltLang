using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Probe
{
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);

    [STAThread]
    private static void Main(string[] args)
    {
        using (var form = new Form { Text = "AltLang — проверка", Width = 260, Height = 105,
                                     StartPosition = FormStartPosition.CenterScreen })
        using (var timer = new Timer { Interval = 12000 })
        {
            form.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                Text = "Проверка смены раскладки AltLang" });
            int testProcess;
            if (args.Length == 1 && int.TryParse(args[0], out testProcess) && testProcess > 0)
                form.Activated += (s, e) => AllowSetForegroundWindow(testProcess);
            timer.Tick += (s, e) => form.Close();
            timer.Start();
            Application.Run(form);
        }
    }
}
