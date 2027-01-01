namespace AdsKill.Windows;

internal sealed class AppearanceDialog : Form
{
    internal AppearanceDialog()
    {
        Text = "Aspetto";
        Width = 480; Height = 350;
        MinimumSize = new(450, 320);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        var root = new FlowLayoutPanel {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new(14), AutoScroll = true
        };
        Controls.Add(root);
        root.Controls.Add(new Label {
            Text = "Scegli il tema di ADS Kill. Le pagine web mantengono il proprio stile.",
            Width = 425, Height = 42
        });
        var system = new RadioButton { Text = "Sistema", AutoSize = true, AccessibleDescription = "Segue il tema di Windows all'avvio" };
        var light = new RadioButton { Text = "Chiaro", AutoSize = true };
        var dark = new RadioButton { Text = "Scuro", AutoSize = true };
        root.Controls.Add(system);
        root.Controls.Add(light);
        root.Controls.Add(dark);
        var selected = BrowserAppearance.Read();
        system.Checked = selected == AppearancePreference.System;
        light.Checked = selected == AppearancePreference.Light;
        dark.Checked = selected == AppearancePreference.Dark;
        var nativeTheme = BrowserAppearance.HighContrastAtStartup ? "Contrasto elevato Windows"
            : BrowserAppearance.NativeDarkAtStartup ? "Scuro" : "Chiaro";
        var nativePreference = Application.ColorMode switch {
            SystemColorMode.Dark => AppearancePreference.Dark,
            SystemColorMode.Classic => AppearancePreference.Light,
            _ => AppearancePreference.System
        };
        root.Controls.Add(new Label {
            Text = "Preferenza applicata all'avvio: " + BrowserAppearance.Name(nativePreference),
            Width = 425, Height = 24
        });
        root.Controls.Add(new Label {
            Text = "Tema nativo all'avvio: " + nativeTheme, Width = 425, Height = 24
        });
        var status = new Label {
            Text = "Riapri ADS Kill per applicare una nuova scelta o un cambiamento del tema di Windows.",
            Width = 425, Height = 46
        };
        root.Controls.Add(status);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var save = new Button { Text = "Salva tema", AutoSize = true };
        var close = new Button { Text = "Chiudi", AutoSize = true, DialogResult = DialogResult.OK };
        buttons.Controls.Add(save); buttons.Controls.Add(close); root.Controls.Add(buttons);
        CancelButton = close;
        save.Click += (_, _) => {
            var preference = light.Checked ? AppearancePreference.Light : dark.Checked ? AppearancePreference.Dark : AppearancePreference.System;
            if (!BrowserAppearance.TrySave(preference)) {
                status.Text = "Impossibile salvare la preferenza di aspetto.";
                return;
            }
            status.Text = "Tema salvato. Riapri ADS Kill per applicare la scelta.";
        };
    }
}
