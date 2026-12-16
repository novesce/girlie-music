// SPDX-License-Identifier: GPL-3.0-only
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private void OpenTools()
    {
        Button Tool(string title, string detail, string icon, Action open)
        {
            var button = Btn("", open);
            button.HorizontalContentAlignment = button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Padding = new(14, 12);
            button.Height = 66;
            button.Background = Ink("#10ffffff");
            button.Content = Line("Auto,*,Auto", Icon(icon, 23, Accent),
                Col(3, Txt(title, 17, bold: true), Txt(detail, 13, "#c6c2cf")), Icon("right", 16));
            AutomationProperties.SetName(button, title);
            return button;
        }
        var panel = Col(10,
            Line("*,Auto", DisplayText("music tools", 34), Btn("", CloseDialog, "close", hint: "Close")),
            Caption("Listening", Accent),
            Tool("Lyrics & listening", "Synced lyrics, smart playlists and listening stats", "music", OpenListening),
            Tool("Audio studio", "Ten-band equalizer and live spectrum", "sound", OpenStudio),
            Tool("Audio output", "This computer and available network speakers", "radio", OpenOutputs),
            SpeedControls(),
            Caption("Sharing & library", Accent),
            Tool("Listening room", following != null ? "Following " + followingAt : room?.Active == true ? "Hosting  ·  " + requests.Count + " pending requests" :
                "Remote control and shared song requests", "queue", OpenRoom),
            Tool("Apple playlists", "Create a playlist or add songs from Girlie", "list", () => OpenApplePlaylists()),
            Tool("Apple Music API", ApiPersonal ? "Library connected" : ApiConnected ?
                "Catalog connected" : "Connect your catalog and library", "user", OpenApiSetup));
        Dialog(new ScrollViewer { Content = panel }, 560);
    }

    private ListeningRoom? room;
    private bool guestControls;
    private readonly List<string> requests = [];
    private event Action? requestsChanged;
    private long lastGuestCommand;

    private void StopRoom()
    {
        room?.Dispose();
        room = null;
        requests.Clear();
        guestControls = false;
        requestsChanged?.Invoke();
    }

    private async Task<string?> RoomCommand(ListeningRoom sender, string command, string id) =>
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (closing || room != sender || !sender.Active) return null;
            if (command == "suggest")
            {
                if (!requests.Contains(id))
                {
                    if (requests.Count >= 20) return null;
                    requests.Add(id);
                    requestsChanged?.Invoke();
                    Toast("New song request in Music tools → Listening room");
                }
            }
            else if (command != "state")
            {
                if (!guestControls || Environment.TickCount64 - lastGuestCommand < 450) return null;
                lastGuestCommand = Environment.TickCount64;
                if (command == "toggle") Toggle();
                else if (command == "next" || command == "previous") Advance(command == "previous");
            }
            return ListeningRoom.State(isLocal ? "Local playback" : TextOf(nowPlaying, "title"),
                isLocal ? "" : TextOf(nowPlaying, "artist"), playing, guestControls, position, requests,
                !isLocal && !apple.Preview && apple.EffectiveSpeed == 1 && FavoriteSongs.Eligible(current) ?
                    TextOf(current, "id") : "");
        });

    private void OpenRoom()
    {
        var heading = Line("*,Auto", DisplayText("listening room", 31), Btn("", CloseDialog, "close", hint: "Close"));
        if (following != null)
        {
            Dialog(Col(14, heading, Caption("Following " + followingAt, Accent),
                PageNote("Playback follows this room. Leave to return to individual controls."),
                Btn("Leave room", () => { LeaveRoom(); Pause(); CloseDialog(); }, "close", true)));
            return;
        }
        if (room?.Active != true)
        {
            StopRoom();
            var addresses = ListeningRoom.Addresses().ToArray();
            var selector = new ComboBox { ItemsSource = addresses.Select((a,i) => i == 0 ? "Only this PC" : "Local network  ·  " + a).ToArray(),
                SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(selector, "Network for the room");
            void Host()
            {
                if (selector.SelectedIndex < 0) return;
                try { room = new ListeningRoom(addresses[selector.SelectedIndex], RoomCommand); }
                catch (Exception) { Toast("Couldn’t start the room. Check the selected network."); return; }
                OpenRoom();
            }
            var invite = Input("Paste a Girlie room invitation");
            invite.PasswordChar = '●'; invite.IsUndoEnabled = false; invite.MaxLength = 150;
            Dialog(Col(14, heading, PageNote("Guests can request songs. You choose what enters the queue. Other Girlie players can follow with their own subscription."),
                Caption("Network", Accent), selector,
                PageNote("Use a trusted network. Invitations and commands use plain HTTP. Anyone with the link can join until you stop the room or two hours pass."),
                Btn("Start room", Host, "radio", true),
                Caption("Join another player", Accent),
                Line("*,Auto", invite, Btn("Join", () => JoinRoom(invite.Text ?? ""), "right"))), 540);
            return;
        }
        var active = room;
        var controls = new CheckBox { Content = "Allow guests to play, pause and skip", IsChecked = guestControls };
        controls.IsCheckedChanged += (_, _) => guestControls = controls.IsChecked == true;
        var rows = Col(6);
        void Refresh()
        {
            rows.Children.Clear();
            if (room != active) { rows.Children.Add(Txt("Room closed")); return; }
            if (requests.Count == 0) rows.Children.Add(PageNote("No requests yet."));
            foreach (string id in requests)
            {
                var track = CatalogLink.Track(id, KnownSongs());
                string label = Flag(track, "pendingMetadata") ? "Apple song " + id : TextOf(track, "title");
                void Remove() { requests.Remove(id); Refresh(); }
                rows.Children.Add(Line("*,Auto,Auto", Txt(label),
                    Btn("Queue", () => { Send("enqueue", new { track }); Remove(); }, "plus"),
                    Btn("", Remove, "close", hint: "Decline request")));
            }
        }
        var panel = Col(14, heading, Caption("Hosting  ·  " + new Uri(active.Invite).Authority, Accent),
            PageNote("Only share this link with trusted guests. Closing this panel keeps the room open."),
            Row(8, Btn("Copy invitation", () => Copy(active.Invite), "link", true),
                Btn("Stop room", () => { StopRoom(); CloseDialog(); }, "close")),
            controls, Caption("Song requests", Accent), rows);
        requestsChanged += Refresh;
        panel.DetachedFromVisualTree += (_, _) => requestsChanged -= Refresh;
        Refresh();
        Dialog(new ScrollViewer { Content = panel }, 560);
    }
}
