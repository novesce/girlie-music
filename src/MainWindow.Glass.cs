// SPDX-License-Identifier: GPL-3.0-only
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Bitmap = Avalonia.Media.Imaging.Bitmap;

namespace GirlieMusic;

internal sealed partial class MainWindow
{
    private bool GlassEnabled => Flag(prefs, "liquidGlass");
    private int GlassAmount => (int)Math.Clamp(Num(prefs, "glassAmount", 70), 0, 100);
    private readonly Border glassScene = new() { IsHitTestVisible = false };
    private string glassCover = "";
    private uint[]? glassArt;
    private CancellationTokenSource? glassJob;
    private readonly DispatcherTimer glassDelay = new() { Interval = TimeSpan.FromMilliseconds(65) };
    private readonly Dictionary<Border, Bitmap> surfaces = [];

    private void InitGlass()
    {
        glassDelay.Tick += (_, _) => { glassDelay.Stop(); RenderGlass(); };
        foreach (var border in new[] { frame, footer, rail })
            border.SizeChanged += (_, _) => RefreshGlass();
    }

    private void RefreshGlass()
    {
        glassDelay.Stop();
        glassJob?.Cancel();
        if (closing || !GlassEnabled)
        {
            foreach (var target in surfaces.Keys.ToArray()) ClearSurface(target);
            glassCover = "";
            glassArt = null;
            return;
        }
        glassDelay.Start();
    }

    private void ClearSurface(Border target)
    {
        if (!surfaces.Remove(target, out var old)) return;
        if (target.Background is ImageBrush brush && brush.Source == old) target.Background = null;
        old.Dispose();
    }

    private async void GlassArtwork(string url)
    {
        if (!GlassEnabled || glassCover == url) return;
        glassCover = url;
        glassArt = null;
        RefreshGlass();
        if (url.Length == 0) return;
        try
        {
            var art = await covers.Get(url, 120);
            if (closing || !GlassEnabled || glassCover != url || art == null) return;
            using var small = art.CreateScaledBitmap(new PixelSize(64, 64));
            glassArt = Pixels(small);
            RefreshGlass();
        }
        catch (Exception) { /* The procedural backdrop also works offline. */ }
    }

    private static unsafe uint[] Pixels(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var pixels = new uint[checked(size.Width * size.Height)];
        // Render targets and decoded covers need not share channel order.
        using var converted = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = converted.Lock();
        bitmap.CopyPixels(buffer, AlphaFormat.Premul);
        for (int y = 0; y < size.Height; y++)
            new ReadOnlySpan<uint>((byte*)buffer.Address + y * buffer.RowBytes, size.Width)
                .CopyTo(pixels.AsSpan(y * size.Width));
        return pixels;
    }

    private unsafe void PaintGlass(Border target, uint[] pixels, int w, int h)
    {
        Bitmap image;
        fixed (uint* ptr = pixels)
            image = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Unpremul, (nint)ptr,
                new PixelSize(w, h), new Vector(96, 96), w * 4);
        ClearSurface(target);
        surfaces[target] = image;
        target.Background = new ImageBrush(image) { Stretch = Stretch.Fill };
    }

    private async void RenderGlass()
    {
        if (closing || !GlassEnabled || frame.Bounds.Width < 2 || frame.Bounds.Height < 2) return;
        using var job = glassJob = new CancellationTokenSource();
        try
        {
            var area = frame.Bounds.Size;
            double ratio = Math.Min(.333, 680 / Math.Max(area.Width, area.Height));
            int w = Math.Max(2, (int)Math.Round(area.Width * ratio)), h = Math.Max(2, (int)Math.Round(area.Height * ratio));
            float strength = GlassAmount / 100f;
            bool light = colors.Light;
            uint background = Color.Parse(colors.Background).ToUInt32(), accent = Color.Parse(Accent).ToUInt32();
            var art = glassArt;
            var panels = new List<(Border Target, LiquidGlass.Surface Shape)>();
            void Add(Border target, string color, double radius)
            {
                if (!target.IsEffectivelyVisible || target.Bounds.Width < 2 || target.Bounds.Height < 2 ||
                    target.TranslatePoint(new Point(), frame) is not { } origin) return;
                var size = target.Bounds.Size;
                double density = Math.Min(1.25, Math.Min(3072 / Math.Max(size.Width, size.Height),
                    Math.Sqrt(720000 / (size.Width * size.Height))));
                int pw = Math.Max(2, (int)(size.Width * density)), ph = Math.Max(2, (int)(size.Height * density));
                panels.Add((target, new(pw, ph, (float)(radius * density),
                    new((float)(origin.X * ratio), (float)(origin.Y * ratio)),
                    new((float)(size.Width * ratio), (float)(size.Height * ratio)),
                    Color.Parse(color).ToUInt32(), strength, light)));
            }
            Add(rail, colors.Sidebar, 23);
            Add(footer, colors.Player, mini ? 19 : 28);
            Border? modal = overlay.IsVisible && overlay.Children.Count == 1 ? overlay.Children[0] as Border : null;
            uint[]? under = null;
            if (modal != null)
            {
                Add(modal, colors.Panel, 26);
                // The overlay is a sibling of frame. Never sample another
                // window or the dialog itself, even during a resize.
                try
                {
                    using var snapshot = new RenderTargetBitmap(new PixelSize(w,h), new Vector(96 * ratio, 96 * ratio));
                    snapshot.Render(frame);
                    under = Pixels(snapshot);
                }
                catch (Exception) { /* Software backends may lack readback. */ }
            }
            var token = job.Token;
            var (field, panes) = await Task.Run(() =>
            {
                var field = LiquidGlass.Backdrop(w, h, background, accent, art, strength);
                var backdrop = new LiquidGlass(w, h, field);
                var panes = new List<uint[]>(panels.Count);
                foreach (var panel in panels)
                {
                    var glass = panel.Target == modal && under != null ? new LiquidGlass(w, h, under) : backdrop;
                    panes.Add(glass.Render(panel.Shape, token));
                }
                return (field, panes);
            }, token);
            if (job.IsCancellationRequested || closing) return;
            PaintGlass(glassScene, field, w, h);
            glassScene.Opacity = (Translucent && CanBlend ? WindowFill / 100d : 1) * .88;
            for (int i = 0; i < panels.Count; i++)
            {
                var (target, shape) = panels[i];
                PaintGlass(target, panes[i], shape.Width, shape.Height);
                if (target == rail && rail.Background is ImageBrush brush) brush.Opacity = SidebarOpacity / 100d;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!closing) Toast("Liquid Ass unavailable on this display. Using the theme colors."); }
        finally { if (glassJob == job) glassJob = null; }
    }

    private Control GlassControls()
    {
        var toggle = StyledToggle("Liquid Ass", GlassEnabled);
        var slider = DeckSlider("Liquid Ass intensity");
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.IsSnapToTickEnabled = true;
        slider.TickFrequency = 5;
        slider.Value = GlassAmount;
        var value = Txt($"{GlassAmount}%", 14, Accent);
        value.Width = 48;
        var adjust = Line("*,1.3*,Auto", Txt("Liquid Ass intensity"), slider, value);
        var detail = PageNote("Refract album colors through the sidebar and player. Dialogs use the view behind them.", size: 13);
        adjust.IsVisible = detail.IsVisible = GlassEnabled;
        toggle.IsCheckedChanged += (_, _) =>
        {
            prefs["liquidGlass"] = toggle.IsChecked == true;
            adjust.IsVisible = detail.IsVisible = GlassEnabled;
            SaveSettings();
            RefreshGlass();
            Sidebar(); BuildDeck(); UpdatePlayback();
        };
        slider.ValueChanged += (_, _) =>
        {
            prefs["glassAmount"] = (int)slider.Value;
            value.Text = $"{GlassAmount}%";
            RefreshGlass();
        };
        slider.PointerCaptureLost += (_, _) => SaveSettings();
        slider.LostFocus += (_, _) => SaveSettings();
        return Col(4, Line("*,Auto", Txt("Liquid Ass"), toggle), adjust, detail);
    }
}
