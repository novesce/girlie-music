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
    public static int Main(string[] args) => args is ["--install-gecko"]
        ? InstallGecko() : AppBuilder.Configure<MusicApp>()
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

    private static int InstallGecko()
    {
        using var stop = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stop.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            GeckoInstaller.InstallAsync(new Progress<string>(Console.WriteLine), stop.Token).GetAwaiter().GetResult();
            Console.WriteLine("Private Firefox Nightly build " + GeckoInstaller.InstalledBuild + " is ready.");
            return 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 130; }
        catch (IOException e) { Console.Error.WriteLine(e.Message); return 1; }
        catch (Exception) { Console.Error.WriteLine("Unable to install the private runtime."); return 1; }
        finally { Console.CancelKeyPress -= cancel; }
    }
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
