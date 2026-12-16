// SPDX-License-Identifier: GPL-3.0-only
using Avalonia.Controls;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private void OpenGecko()
    {
        var installed = GeckoInstaller.InstalledBuild;
        var details = PageNote("", size: 14);
        var progress = PageNote("", Accent, 14);
        Button button = null!;
        var dismiss = Btn("Close", CloseDialog);
        var active = new CancellationTokenSource();
        var token = active.Token;
        button = Btn(installed == null ? "Install Nightly" : "Check for updates", () => Run(Install()), "download", true);
        var panel = Col(14,
            Line("*,Auto", DisplayText("Private Gecko", 30), Btn("", CloseDialog, "close", hint: "Close")),
            Card(Col(9, Caption("Firefox Nightly", Accent), details), padding: 15),
            PageNote("Girlie downloads a Linux x86-64 copy of Firefox Nightly directly from Mozilla and verifies its signature before installing it in your Girlie data folder."),
            PageNote("Audio and library access run in the background. Sign-in and videos use a visible window. Nightly has a separate profile, so you may need to sign in once."),
            PageNote("Each install or update check downloads about 100 MB. You’ll need GnuPG, tar and xz. Check here for new Nightly builds.", size: 13),
            progress, Line("*,Auto", dismiss, button));
        panel.DetachedFromVisualTree += (_, _) => { active.Cancel(); active.Dispose(); };
        Describe();
        Dialog(new ScrollViewer { Content = panel }, 540);

        void Describe()
        {
            details.Text = installed == null ? "No private runtime installed. You can also use a system browser." : $"Installed build {installed}.";
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GIRLIE_FIREFOX")))
                details.Text += " GIRLIE_FIREFOX overrides automatic selection.";
            else if (installed != null)
                details.Text += " Girlie uses this copy before any system browser.";
        }

        async Task Install()
        {
            if (!button.IsEnabled || token.IsCancellationRequested) return;
            button.IsEnabled = false;
            dismiss.Content = Txt("Cancel", 14);
            progress.Text = "Checking Mozilla’s latest build…";
            var reporter = new Progress<string>(message =>
            {
                if (!token.IsCancellationRequested && !button.IsEnabled) progress.Text = message;
            });
            try
            {
                await GeckoInstaller.InstallAsync(reporter, token);
                if (token.IsCancellationRequested) return;
                var prior = installed;
                installed = GeckoInstaller.InstalledBuild;
                Describe();
                progress.Text = prior == installed ? "Your copy is up to date." :
                    "Nightly is ready. If the player is open, restart Girlie when you’re done listening.";
                if (page == "Preferences") RefreshPage();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (IOException e) { progress.Text = e.Message; }
            catch (Exception) { progress.Text = "Couldn’t install Nightly. Check your connection and available space."; }
            finally
            {
                dismiss.Content = Txt("Close", 14);
                button.Content = Txt(installed == null ? "Install Nightly" : "Check for updates", 14, "#30172b", true);
                button.IsEnabled = true;
            }
        }
    }
}
