using System.Drawing;

namespace AdsKill.Windows;

// Pair all custom chrome surfaces and foregrounds. A high-contrast theme
// always wins over a saved dark selection, and retains exact OS colors.
internal readonly record struct BrowserChromePalette(
    Color FieldBack, Color FieldText, Color FieldHover, Color FieldPressed,
    Color ButtonBack, Color ButtonText, Color ButtonHover, Color ButtonPressed, Color Border)
{
    internal static BrowserChromePalette System() => new(
        SystemColors.Window, SystemColors.WindowText, SystemColors.Window, SystemColors.Window,
        SystemColors.Control, SystemColors.ControlText, SystemColors.Control, SystemColors.Control,
        SystemColors.WindowText);

    internal static BrowserChromePalette Select(bool dark, bool highContrast, BrowserChromePalette system) =>
        !dark || highContrast ? system : new(
            Color.FromArgb(36,36,36), Color.FromArgb(245,245,245),
            Color.FromArgb(58,58,58), Color.FromArgb(70,70,70),
            Color.FromArgb(48,48,48), Color.FromArgb(245,245,245),
            Color.FromArgb(64,64,64), Color.FromArgb(76,76,76), Color.FromArgb(147,147,147));
}
