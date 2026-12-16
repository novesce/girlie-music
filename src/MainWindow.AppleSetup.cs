// SPDX-License-Identifier: GPL-3.0-only
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private void OpenApiSetup()
    {
        var stop = new CancellationTokenSource();
        var token = stop.Token;
        bool saved = AppleCredentials.Saved, available = AppleCredentials.Available;
        var developer = Secret("Developer token");
        var user = Secret("Music User Token");
        var team = Input("Team ID");
        var key = Input("Key ID");
        AutomationProperties.SetName(team, "Team ID");
        AutomationProperties.SetName(key, "Key ID");
        var status = PageNote("", Accent, 13);
        var form = Col(10);
        var keyForm = Card(new Border(), padding: 14);
        keyForm.Child = Col(9,
            PageNote("Use your Media Services key with MusicKit enabled. Girlie signs a 30-day token on this device. The private key stays in its original file.", size: 13),
            Line("*,*", team, key), Btn("Choose .p8 and generate", Generate, "open"));
        keyForm.IsVisible = false;
        var generate = Btn("Use a .p8 key", () => keyForm.IsVisible = !keyForm.IsVisible);
        var forget = Btn("Forget", Forget);
        forget.IsVisible = ApiConnected || saved;
        var load = Btn("Load saved", () => Connect(loadSaved: true));
        load.IsVisible = saved && available;
        var save = Btn("Check and save", () => Connect(save: true), primary: true);
        save.IsVisible = available;
        var once = Btn("Use once", () => Connect(), primary: !available);
        string keyring = !available
            ? "For saving, install secret-tool and enable a desktop keyring. Use once keeps tokens in memory."
            : saved ? "Use once leaves your saved connection unchanged. Forget removes saved tokens and disconnects."
            : "Girlie checks the connection first. Save uses your desktop keyring. Use once lasts until you quit.";
        form.Children.AddRange([
            Line("*,Auto", Txt("Developer token", bold: true), generate),
            developer, keyForm,
            Txt("Music User Token  ·  optional", bold: true), user,
            PageNote("Add a Music User Token authorized through MusicKit for library access and favorites. Leave it blank for the catalog only.", size: 13),
            PageNote(keyring, size: 13),
            Line("*,Auto", Row(3, forget, load), Row(4, once, save))]);
        var content = Col(12,
            Line("*,Auto", DisplayText("Apple Music API", 28), Btn("", CloseDialog, "close", hint: "Close")),
            Line("*,Auto", Caption(ApiPersonal ? "Library connected" : ApiConnected ? "Catalog connected" :
                saved ? "Connection saved" : "Set up a connection", Accent), Btn("Apple documentation", Docs)),
            PageNote("Use your own MusicKit credentials. Keep your Apple Account password and verification codes out of these fields."),
            form, status);
        content.DetachedFromVisualTree += (_, _) =>
        {
            stop.Cancel();
            developer.Clear();
            user.Clear();
            stop.Dispose();
        };
        Dialog(new ScrollViewer { Content = content }, 580);

        TextBox Secret(string title)
        {
            var field = Input("Paste token");
            field.PasswordChar = '●';
            field.IsUndoEnabled = false;
            field.MaxLength = AppleCredentials.MaxLength;
            AutomationProperties.SetName(field, title);
            return field;
        }

        async void Docs()
        {
            try
            {
                if (await Launcher.LaunchUriAsync(new Uri("https://developer.apple.com/documentation/applemusicapi/generating-developer-tokens"))) return;
            }
            catch (Exception) { }
            if (!token.IsCancellationRequested) status.Text = "See Generating Developer Tokens on developer.apple.com.";
        }

        async void Generate()
        {
            var teamId = team.Text?.Trim().ToUpperInvariant() ?? "";
            var keyId = key.Text?.Trim().ToUpperInvariant() ?? "";
            if (teamId.Length != 10 || keyId.Length != 10)
            {
                status.Text = "Enter your 10-character Team ID and Key ID first.";
                return;
            }
            form.IsEnabled = false;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose your MusicKit private key", AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Media Services key") { Patterns = ["*.p8"] }]
                });
                if (files.Count == 0 || token.IsCancellationRequested) return;
                using var file = files[0];
                var path = file.TryGetLocalPath() ?? throw new IOException();
                var value = await AppleCredentials.SignAsync(teamId, keyId, path, token);
                if (token.IsCancellationRequested) return;
                developer.Text = value;
                keyForm.IsVisible = false;
                status.Text = "Developer token ready. Choose how to connect below.";
            }
            catch (Exception) { status.Text = "Check both IDs and choose a local Apple MusicKit .p8 private key."; }
            finally { form.IsEnabled = true; }
        }

        async void Connect(bool loadSaved = false, bool save = false)
        {
            var dev = developer.Text?.Trim() ?? "";
            var personal = user.Text?.Trim() ?? "";
            if (!loadSaved && dev.Length == 0)
            {
                status.Text = "Paste a developer token or generate one with your .p8 key.";
                developer.Focus();
                return;
            }
            form.IsEnabled = false;
            status.Text = "Checking your connection…";
            try
            {
                AppleApi api;
                try
                {
                    api = loadSaved ? await AppleCredentials.UnlockAsync(token) : new AppleApi(dev, personal);
                }
                catch (Exception)
                {
                    status.Text = loadSaved ? "Unlock your desktop keyring and try again." : "Check the format of both tokens.";
                    return;
                }
                token.ThrowIfCancellationRequested();
                try { await api.ValidateAsync(Market, token); }
                catch (IOException e) { status.Text = e.Message; return; }
                token.ThrowIfCancellationRequested();
                if (save)
                {
                    status.Text = "Saving in your desktop keyring…";
                    try { await AppleCredentials.SaveAsync(dev, personal, token); }
                    catch (Exception)
                    {
                        status.Text = "Apple accepted the tokens. Unlock your desktop keyring to save them or choose Use once.";
                        return;
                    }
                }
                if (token.IsCancellationRequested || closing) return;
                CloseDialog();
                ApplyApi(api);
                Toast(api.Personal ? "Apple Music library connected." : "Apple Music catalog connected.");
            }
            catch (Exception) { status.Text = "Couldn’t reach Apple Music. Check your connection and try again."; }
            finally { form.IsEnabled = true; }
        }

        async void Forget()
        {
            form.IsEnabled = false;
            status.Text = "Disconnecting…";
            try
            {
                await AppleCredentials.ForgetAsync(token);
                if (token.IsCancellationRequested || closing) return;
                CloseDialog();
                ApplyApi(null);
                Toast("Apple Music API disconnected.");
            }
            catch (Exception) { status.Text = "Couldn’t remove saved credentials. Unlock your keyring and try again."; }
            finally { form.IsEnabled = true; }
        }
    }
}
