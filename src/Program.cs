// SPDX-License-Identifier: GPL-3.0-only
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace GirlieMusic;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) => AppBuilder.Configure<MusicApp>()
        .UsePlatformDetect().WithInterFont()
        .With(new FontManagerOptions
        {
            FontFallbacks = [
                new FontFallback { FontFamily = new FontFamily("Noto Sans Thai") },
                new FontFallback { FontFamily = new FontFamily("Noto Sans CJK JP") }
            ]
        })
        .With(new X11PlatformOptions { WmClass = "girlie-music" })
        .StartWithClassicDesktopLifetime(args);
}

internal sealed class MusicApp : Application
{
    public override void Initialize()
    {
        Name = "Girlie Music";
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        foreach (var (key, value) in new Dictionary<string, string>
        {
            ["ButtonBackgroundPointerOver"] = "#44384e",
            ["ButtonBackgroundPressed"] = "#553951",
            ["TextControlBackgroundFocused"] = "#211b29",
            ["TextControlBorderBrushFocused"] = "#ffadd3",
            ["TextControlBackgroundPointerOver"] = "#292230",
            ["TextControlForegroundFocused"] = "#faf6ff"
        }) Resources[key] = Brush.Parse(value);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(desktop.Args ?? []);
        base.OnFrameworkInitializationCompleted();
    }
}
