// SPDX-License-Identifier: GPL-3.0-only
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    // Adjust only the fill. Labels, icons and focus outlines stay fully opaque.
    private int SidebarOpacity => (int)Math.Clamp(Math.Round(Num(prefs, "sidebarOpacity", 50)), 0, 100);
    private IBrush SidebarBrush() => new SolidColorBrush(Color.FromArgb(
        (byte)Math.Round(SidebarOpacity * 255d / 100), 0x2a, 0x28, 0x31));

    private Control SidebarOpacityRow()
    {
        var value = Txt($"{SidebarOpacity}%", 14, Accent);
        value.Width = 48;
        value.TextAlignment = TextAlignment.Right;
        var slider = DeckSlider("Sidebar opacity");
        slider.Maximum = 100;
        slider.TickFrequency = slider.SmallChange = 1;
        slider.LargeChange = 10;
        slider.IsSnapToTickEnabled = true;
        slider.Value = SidebarOpacity;
        slider.MaxWidth = 220;
        slider.Margin = new Thickness(0);
        slider.HorizontalAlignment = HorizontalAlignment.Stretch;
        slider.IsEnabled = Flag(prefs, "showSide", true);
        var save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        save.Tick += (_, _) =>
        {
            save.Stop();
            if (!closing) SaveSettings();
        };
        slider.ValueChanged += (_, _) =>
        {
            prefs["sidebarOpacity"] = (int)Math.Round(slider.Value);
            value.Text = $"{SidebarOpacity}%";
            rail.Background = SidebarBrush();
            save.Stop();
            save.Start();
        };
        return Line("*,1.3*,Auto", Txt("Sidebar opacity"), slider, value);
    }

    private static readonly FilePickerFileType ThemeFile = new("Girlie Music theme")
    {
        Patterns = ["*.json"], MimeTypes = ["application/json"]
    };

    private async void ImportTheme()
    {
        try
        {
            using var file = (await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import a Girlie Music theme", FileTypeFilter = [ThemeFile], AllowMultiple = false
            })).FirstOrDefault();
            if (closing || file == null) return;
            await using var input = await file.OpenReadAsync();
            var theme = await ThemePreset.Read(input);
            if (closing) return;
            theme.Apply(prefs);
            ApplySettings();
            Toast("Theme applied.");
        }
        catch (InvalidDataException) { Toast("Choose a valid Girlie Music theme JSON file."); }
        catch (Exception) { Toast("Couldn’t open the theme. Check the file and your desktop portal."); }
    }

    private async void ExportTheme()
    {
        try
        {
            var data = ThemePreset.Export(prefs);
            using var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export this Girlie Music theme", SuggestedFileName = "girlie-theme.json",
                DefaultExtension = "json", FileTypeChoices = [ThemeFile], ShowOverwritePrompt = true
            });
            if (closing || file == null) return;
            await using (var output = await file.OpenWriteAsync())
            {
                if (output.CanSeek) output.SetLength(0);
                await output.WriteAsync(data);
            }
            Toast("Theme exported.");
        }
        catch (Exception) { Toast("Couldn’t save the theme. Check the destination and your desktop portal."); }
    }
}
