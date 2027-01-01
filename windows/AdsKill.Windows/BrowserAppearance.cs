using Microsoft.Web.WebView2.Core;
using System.Runtime.InteropServices;

namespace AdsKill.Windows;

internal enum AppearancePreference { System, Light, Dark }

internal static class BrowserAppearance
{
    internal static AppearancePreference StartupPreference { get; private set; } = AppearancePreference.System;
    internal static bool NativeDarkAtStartup { get; private set; }
    internal static bool HighContrastAtStartup { get; private set; }

    internal static string Name(AppearancePreference preference) => preference switch {
        AppearancePreference.Light => "Chiaro",
        AppearancePreference.Dark => "Scuro",
        _ => "Sistema"
    };

    internal static AppearancePreference Read()
    {
        try {
            var path = WindowsAppData.PathFor("appearance-v1.txt");
            if (!File.Exists(path) || new FileInfo(path).Length > 32) return AppearancePreference.System;
            return File.ReadAllText(path).Trim() switch {
                "light" => AppearancePreference.Light,
                "dark" => AppearancePreference.Dark,
                _ => AppearancePreference.System
            };
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return AppearancePreference.System;
        }
    }

    internal static bool TrySave(AppearancePreference preference)
    {
        string? temporary = null;
        try {
            var path = WindowsAppData.PathFor("appearance-v1.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var value = preference switch {
                AppearancePreference.Light => "light",
                AppearancePreference.Dark => "dark",
                AppearancePreference.System => "system",
                _ => throw new ArgumentOutOfRangeException(nameof(preference))
            };
            temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporary, value);
            File.Move(temporary, path, overwrite: true);
            return true;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return false;
        } finally {
            if (temporary is not null) {
                try { File.Delete(temporary); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    // .NET 10 WinForms documents that color mode must be set before UI creation.
    // Never force a restart or rebuild visible controls while tabs are open.
    internal static void ApplyAtStartup()
    {
        StartupPreference = Read();
        Application.SetColorMode(StartupPreference switch {
            AppearancePreference.Light => SystemColorMode.Classic,
            AppearancePreference.Dark => SystemColorMode.Dark,
            _ => SystemColorMode.System
        });
        HighContrastAtStartup = SystemInformation.HighContrast;
        NativeDarkAtStartup = Application.IsDarkModeEnabled;
    }

    internal static void ApplyWebView(CoreWebView2 core)
    {
        try {
            var profile = core.Profile;
            if (profile.IsInPrivateModeEnabled) return;
            profile.PreferredColorScheme = HighContrastAtStartup
                ? CoreWebView2PreferredColorScheme.Auto
                : StartupPreference switch {
                    AppearancePreference.Light => CoreWebView2PreferredColorScheme.Light,
                    AppearancePreference.Dark => CoreWebView2PreferredColorScheme.Dark,
                    _ => CoreWebView2PreferredColorScheme.Auto
                };
        } catch (Exception ex) when (ex is COMException or InvalidOperationException or NotImplementedException) {
            // A runtime without optional appearance support must still navigate.
            // No page script, DOM style, network or protection changes.
        }
    }
}
