using System.Windows.Forms;

namespace AdsKill.Windows;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
#if ADSKILL_UI_SMOKE
        if (args.Length == 1 && args[0] == "--qa-browser") {
            BrowserForm.SmokeLog("MANAGED_ENTRY=True");
            var elevated = HostsElevation.IsElevated();
            BrowserForm.SmokeLog("MANAGED_ELEVATED=" + elevated);
            if (elevated) return 6;
            ApplicationConfiguration.Initialize();
            using var browser = new BrowserForm();
            browser.Shown += async (_, _) => await browser.RunSmokeAsync();
            Application.Run(browser);
            return browser.SmokeResult;
        }
#endif
        if (args.Length != 0) return HostsElevation.ExecuteChild(args);
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
