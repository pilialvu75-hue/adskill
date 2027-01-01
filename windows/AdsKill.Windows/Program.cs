using System.Windows.Forms;

namespace AdsKill.Windows;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0) return HostsElevation.ExecuteChild(args);
        ApplicationConfiguration.Initialize();
        BrowserAppearance.ApplyAtStartup();
        // Explicit HOSTS helper commands above remain unchanged. An elevated
        // dashboard never creates an Internet WebView.
        using Form entry = HostsElevation.IsElevated() ? new MainForm() : new BrowserForm();
        Application.Run(entry);
        return 0;
    }
}
