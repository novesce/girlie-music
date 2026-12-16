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
    public static int Main(string[] args)
    {
        if (args is ["--android-probe-worker"]) return AndroidRuntimeProbe.Worker();
        if (args.Length > 0 && args[0] is "--android" or "--install-apkm" or "--install-android-runtime" or "--check-android-runtime" or "--sync-music" or "--android-downloads"
            or "--android-background" or "--stop-android")
            return AndroidPlayer.Command(args).GetAwaiter().GetResult();
        return RunDesktop(args);
    }

    private static int RunDesktop(string[] args) => AppBuilder.Configure<MusicApp>()
        .UsePlatformDetect()
        .With(new FontManagerOptions
        {
            DefaultFamilyName = "avares://girlie-music/assets/fonts#Google Sans",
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
        Resources["ContentControlThemeFontFamily"] = FontManager.Current.DefaultFontFamily;
        foreach (var (key, value) in new Dictionary<string, string>
        {
            ["ButtonBackgroundPointerOver"] = "#22ffffff",
            ["ButtonBackgroundPressed"] = "#36ffffff",
            ["TextControlBackgroundFocused"] = "#19181e",
            ["TextControlBorderBrushFocused"] = "#ffadd3",
            ["TextControlBackgroundPointerOver"] = "#202027",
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
