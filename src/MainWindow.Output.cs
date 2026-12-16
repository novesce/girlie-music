// SPDX-License-Identifier: GPL-3.0-only
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private void OutputDisconnected()
    {
        if (closing) return;
        spatialChanged?.Invoke();
        Toast("Girlie lost its output connection and switched to the system default.");
    }

    private void OpenOutputs()
    {
        spatial.OutputChanged -= OutputDisconnected;
        spatial.OutputChanged += OutputDisconnected;
        var devices = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MaxDropDownHeight = 280 };
        AutomationProperties.SetName(devices, "Girlie playback device");
        var currentOutput = Txt("", 18, Accent, true);
        var detail = PageNote("", size: 13);
        var status = PageNote("", size: 13);
        List<SpatialOutput.Destination> outputs = [];
        bool busy = false, closedPanel = false;
        Button refresh = null!, apply = null!;
        refresh = Btn("Refresh", Refresh, "reload");
        apply = Btn("Use output", Apply, "sound", true);
        var panel = Col(14,
            Line("*,Auto", DisplayText("audio output", 30), Btn("", CloseDialog, "close", hint: "Close outputs")),
            Caption("Girlie Music only"), currentOutput, devices, detail,
            PageNote("Choose a speaker already available to Linux. AirPlay receivers appear when your audio service exposes them as outputs. Network audio may have a delay.", size: 13),
            status, Line("*,Auto,Auto", new Border(), refresh, apply));
        devices.SelectionChanged += (_, _) => Update();
        panel.Loaded += (_, _) =>
        {
            spatial.OutputChanged += Refresh;
            spatialChanged += Update;
            Refresh();
        };
        panel.Unloaded += (_, _) =>
        {
            closedPanel = true;
            spatial.OutputChanged -= Refresh;
            spatialChanged -= Update;
        };
        Dialog(new ScrollViewer { Content = panel }, 530);

        SpatialOutput.Destination? Choice() => devices.SelectedIndex > 0 && devices.SelectedIndex <= outputs.Count
            ? outputs[devices.SelectedIndex - 1] : null;
        void Update()
        {
            if (closedPanel) return;
            currentOutput.Text = spatial.Output?.Label ?? "System default";
            devices.IsEnabled = !busy && !spatialBusy;
            refresh.IsEnabled = !busy && !spatialBusy;
            apply.IsEnabled = devices.IsEnabled && devices.SelectedIndex >= 0 && Choice() != spatial.Output;
            detail.Text = Choice()?.Name ?? "Follow the desktop’s audio output.";
        }
        async void Refresh()
        {
            if (busy || closedPanel) return;
            busy = true;
            status.Text = "Checking available outputs…";
            Update();
            try
            {
                outputs = await SpatialOutput.ListOutputs();
                status.Text = outputs.Count == 0 ? "No additional speakers available." :
                    "This selection lasts until you quit Girlie or the device disconnects.";
            }
            catch (Exception)
            {
                outputs = [];
                status.Text = "Couldn’t list outputs. Check pactl and the PipeWire Pulse service.";
            }
            if (closedPanel) return;
            devices.ItemsSource = outputs.Select(d => d.Network ? "Network · " + d.Label : d.Label)
                .Prepend("System default").ToArray();
            devices.SelectedIndex = spatial.Output is { } active ? outputs.IndexOf(active) + 1 : 0;
            busy = false;
            Update();
        }
        async void Apply()
        {
            if (busy || closedPanel || closing || spatialBusy) return;
            var target = Choice();
            busy = spatialBusy = true;
            spatialChanged?.Invoke();
            status.Text = "Switching audio…";
            try
            {
                await spatial.SelectOutput(target);
                if (closedPanel || closing) return;
                status.Text = "Selected " + (target?.Label ?? "the system default") + " for this session.";
            }
            catch (Exception)
            {
                status.Text = "Couldn’t switch devices. Check the connection and refresh the list.";
                if (closedPanel) Toast(status.Text);
            }
            finally
            {
                busy = spatialBusy = false;
                if (!closing) spatialChanged?.Invoke();
            }
        }
    }
}
