using LotusSound.Core.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Storage.Pickers;

namespace LotusSound.App.Views;

/// <summary>Equalizador (M8). The curve is drawn here; every rule lives in EqualizerViewModel / EqualizerService.</summary>
public sealed partial class EqualizerView : UserControl
{
    private static readonly double[] GridFrequencies = [50, 100, 200, 500, 1000, 2000, 5000, 10000];
    private readonly Func<nint> windowHandle;
    private EqBandViewModel? dragging;

    public EqualizerView(EqualizerViewModel viewModel, Func<nint> windowHandle)
    {
        ViewModel = viewModel;
        this.windowHandle = windowHandle;
        // x:Bind indexes only dictionaries: the texts this page uses, in the current language.
        T = LotusSound.Core.Localization.TextCatalog.Resources.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true)!
            .Cast<System.Collections.DictionaryEntry>().Select(d => (string)d.Key).Where(k => k.StartsWith("Eq_", StringComparison.Ordinal))
            .ToDictionary(k => k, k => viewModel.Text[k]);
        InitializeComponent();
        Root.DataContext = viewModel;
        viewModel.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(EqualizerViewModel.Curve)) Draw(); };
        CompareButton.AddHandler(PointerPressedEvent, new PointerEventHandler(async (_, _) => await ViewModel.CompareAsync(false)), true);
        CompareButton.AddHandler(PointerReleasedEvent, new PointerEventHandler(async (_, _) => await ViewModel.CompareAsync(true)), true);
        CompareButton.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(async (_, _) => await ViewModel.CompareAsync(true)), true);
    }

    public EqualizerViewModel ViewModel { get; }
    public Dictionary<string, string> T { get; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Activate(); Draw();
        XamlRoot.Changed += OnRootChanged;
        StartSpectrum();
        DrawScenes();
    }

    private static readonly (LotusSound.Core.Eq.TestScenes.Scene Scene, string Glyph)[] Scenes =
    [
        (LotusSound.Core.Eq.TestScenes.Scene.Footsteps, "\uE805"), (LotusSound.Core.Eq.TestScenes.Scene.Gunfight, "\uE7FC"),
        (LotusSound.Core.Eq.TestScenes.Scene.Voices, "\uE8F2"), (LotusSound.Core.Eq.TestScenes.Scene.Ambience, "\uE909"), (LotusSound.Core.Eq.TestScenes.Scene.Music, "\uE8D6"),
    ];

    /// <summary>One chip per scene; the one playing is lit and shows a stop icon.</summary>
    private void DrawScenes()
    {
        SceneRow.Children.Clear();
        foreach (var (scene, glyph) in Scenes)
        {
            var on = ViewModel.Playing == scene;
            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            label.Children.Add(new FontIcon { Glyph = on ? "\uE71A" : glyph, FontSize = 14 });
            label.Children.Add(new TextBlock { Text = T["Eq_Scene_" + scene] });
            var chip = new Button { Content = label, Padding = new Thickness(14, 8, 14, 8), CornerRadius = new CornerRadius(18) };
            if (on) chip.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(chip, "EqScene_" + scene);
            chip.Click += (_, _) => { ViewModel.ToggleScene(scene); DrawScenes(); };
            SceneRow.Children.Add(chip);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) { ViewModel.StopScene(); if (XamlRoot is { } root) root.Changed -= OnRootChanged; StopSpectrum(); }

    // Window hidden (tray) or minimized: no capture. Rule: work only while the screen is visible.
    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) { if (sender.IsHostVisible) StartSpectrum(); else { StopSpectrum(); ViewModel.StopScene(); DrawScenes(); } }

    private CancellationTokenSource? spectrum;
    private readonly List<Rectangle> bars = [];

    private void StartSpectrum()
    {
        if (spectrum is not null || ViewModel.Spectrum is not { } source || XamlRoot is not { IsHostVisible: true }) return;
        spectrum = new CancellationTokenSource();
        var token = spectrum.Token;
        _ = source.RunAsync(levels => DispatcherQueue.TryEnqueue(() => { if (!token.IsCancellationRequested) DrawSpectrum(levels); }), token);
    }

    private void StopSpectrum()
    {
        spectrum?.Cancel(); spectrum = null;
        SpectrumLayer.Children.Clear(); bars.Clear();
    }

    /// <summary>Bars on the same log axis as the curve, faint, from the bottom; the curve stays on top.</summary>
    private void DrawSpectrum(float[] levels)
    {
        if (CurveHost.ActualWidth <= 0) return;
        if (bars.Count != levels.Length)
        {
            SpectrumLayer.Children.Clear(); bars.Clear();
            var fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
            fill.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x55, 0xE8, 0x57, 0x8F), Offset = 0 });
            fill.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x08, 0xE8, 0x57, 0x8F), Offset = 1 });
            for (var i = 0; i < levels.Length; i++) { var r = new Rectangle { Fill = fill, RadiusX = 2, RadiusY = 2 }; bars.Add(r); SpectrumLayer.Children.Add(r); }
        }
        var slot = W / levels.Length;
        for (var i = 0; i < levels.Length; i++)
        {
            var x = EqualizerViewModel.X(LotusSound.Core.Eq.SpectrumAnalyzer.Centre(i)) / 1000 * W;
            var h = Math.Max(1, levels[i] * (H - 18));
            bars[i].Width = Math.Max(2, slot - 3); bars[i].Height = h;
            Canvas.SetLeft(bars[i], x - bars[i].Width / 2); Canvas.SetTop(bars[i], H - 18 - h);
        }
    }

    /// <summary>Pink fading away from the 0 dB line both ways (boosts above, cuts below).</summary>
    private static LinearGradientBrush AreaBrush(double zero)
    {
        var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        brush.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x50, 0xE8, 0x57, 0x8F), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x10, 0xE8, 0x57, 0x8F), Offset = Math.Clamp(zero, 0, 1) });
        brush.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(0x30, 0xE8, 0x57, 0x8F), Offset = 1 });
        return brush;
    }

    private void OnCurveSize(object sender, SizeChangedEventArgs e) => Draw();

    private double W => Math.Max(1, CurveHost.ActualWidth);
    private double H => Math.Max(1, CurveHost.ActualHeight);

    private void Draw()
    {
        if (CurveHost.ActualWidth <= 0) return;
        Grid0.Children.Clear();
        Plot.Children.Clear();
        var faint = new SolidColorBrush(ColorHelper.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        foreach (var f in GridFrequencies)
        {
            var x = EqualizerViewModel.X(f) / 1000 * W;
            Grid0.Children.Add(new Line { X1 = x, X2 = x, Y1 = 0, Y2 = H, Stroke = faint, StrokeThickness = 1 });
            var label = new TextBlock { Text = f >= 1000 ? $"{f / 1000:0}k" : $"{f:0}", FontSize = 10, Foreground = (Brush)Application.Current.Resources["SecondaryTextBrush"] };
            Canvas.SetLeft(label, x + 3); Canvas.SetTop(label, H - 15);
            Grid0.Children.Add(label);
        }
        foreach (var db in new[] { -10.0, 0, 10 })
        {
            var y = EqualizerViewModel.Y(db) / 200 * H;
            var tag = new TextBlock { Text = db == 0 ? "0 dB" : (db > 0 ? "+" : "\u2212") + Math.Abs(db).ToString("0"), FontSize = 10, Foreground = (Brush)Application.Current.Resources["TertiaryTextBrush"] };
            Canvas.SetLeft(tag, 4); Canvas.SetTop(tag, y - 15);
            Grid0.Children.Add(tag);
            Grid0.Children.Add(new Line { X1 = 0, X2 = W, Y1 = y, Y2 = y, Stroke = db == 0 ? new SolidColorBrush(ColorHelper.FromArgb(0x55, 0xF2, 0xA7, 0xBE)) : faint, StrokeThickness = 1 });
        }
        // The curve: a soft area between it and 0 dB, a wide faint glow, then the sharp line on top.
        var zero = EqualizerViewModel.Y(0) / 200 * H;
        var points = ViewModel.Curve.Select(p => new Windows.Foundation.Point(p.X / 1000 * W, p.Y / 200 * H)).ToList();
        if (points.Count > 1)
        {
            var area = new Polygon { Fill = AreaBrush(zero / H) };
            area.Points.Add(new(points[0].X, zero));
            foreach (var p in points) area.Points.Add(p);
            area.Points.Add(new(points[^1].X, zero));
            Plot.Children.Add(area);
        }
        var glow = new Polyline { Stroke = (Brush)Application.Current.Resources["PinkBrush"], StrokeThickness = 9, Opacity = 0.14, StrokeLineJoin = PenLineJoin.Round };
        var line = new Polyline { Stroke = (Brush)Application.Current.Resources["AccentGradientBrush"], StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
        foreach (var p in points) { glow.Points.Add(p); line.Points.Add(p); }
        Plot.Children.Add(glow);
        Plot.Children.Add(line);
        foreach (var band in ViewModel.Bands)
        {
            var dot = new Ellipse
            {
                Width = 16, Height = 16, Fill = new SolidColorBrush(ColorHelper.FromArgb(0xFF, 0x16, 0x14, 0x17)), Stroke = (Brush)Application.Current.Resources["PinkBrush"], StrokeThickness = 3,
                Tag = band, Opacity = band.Enabled ? 1 : 0.4,
            };
            ToolTipService.SetToolTip(dot, $"{band.Title} · {band.FrequencyText} · {band.Gain:0.0} dB · Q {band.Q:0.00}");
            AutomationProperties_SetName(dot, band.Title);
            Canvas.SetLeft(dot, EqualizerViewModel.X(band.Frequency) / 1000 * W - 8);
            Canvas.SetTop(dot, EqualizerViewModel.Y(band.HasGain ? band.Gain : 0) / 200 * H - 8);
            dot.PointerPressed += OnDotPressed;
            dot.PointerMoved += OnDotMoved;
            dot.PointerReleased += OnDotReleased;
            Plot.Children.Add(dot);
        }
    }

    private static void AutomationProperties_SetName(UIElement e, string name) => Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(e, name);

    private void OnDotPressed(object sender, PointerRoutedEventArgs e)
    {
        if (sender is not Ellipse { Tag: EqBandViewModel band } dot) return;
        dragging = band;
        dot.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnDotMoved(object sender, PointerRoutedEventArgs e)
    {
        if (dragging is null || sender is not Ellipse dot) return;
        var p = e.GetCurrentPoint(CurveHost).Position;
        var band = dragging;
        band.Change(band.Band with
        {
            Frequency = Math.Round(EqualizerViewModel.FrequencyAt(p.X / W * 1000)),
            Gain = band.HasGain ? EqualizerViewModel.GainAt(p.Y / H * 200) : band.Gain,
        });
        dragging = band; // Draw() rebuilt the dots; keep dragging the same band
        e.Handled = true;
    }

    private void OnDotReleased(object sender, PointerRoutedEventArgs e)
    {
        dragging = null;
        (sender as UIElement)?.ReleasePointerCaptures();
    }

    private void OnCurveWheel(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(CurveHost);
        var nearest = ViewModel.Bands.OrderBy(b => Math.Abs(EqualizerViewModel.X(b.Frequency) / 1000 * W - p.Position.X)).FirstOrDefault();
        if (nearest is null) return;
        var step = p.Properties.MouseWheelDelta > 0 ? 1.15 : 1 / 1.15;
        nearest.Q = Math.Round(nearest.Q * step, 2);
        e.Handled = true;
    }

    private async void OnApply(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = T["Eq_Confirm_Title"], Content = new TextBlock { Text = ViewModel.ConfirmText, TextWrapping = TextWrapping.WrapWholeWords },
            PrimaryButtonText = T["Eq_Confirm_Yes"], CloseButtonText = T["Eq_Confirm_No"], DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await ViewModel.ApplyAsync();
        PowerSwitch.IsOn = ViewModel.Power; // the switch shows what Equalizer APO really has, read back
    }

    /// <summary>On = apply the current preset (same confirmation as Aplicar); off = take Lotus Sound out of Equalizer APO (an undo, no question).</summary>
    private async void OnPower(object sender, RoutedEventArgs e)
    {
        var toggle = (ToggleSwitch)sender;
        if (toggle.IsOn == ViewModel.Power) return;
        if (toggle.IsOn) OnApply(sender, e); else await ViewModel.SetPowerAsync(false);
        toggle.IsOn = ViewModel.Power;
    }

    private void OnToneReset(object sender, RoutedEventArgs e) => ViewModel.ResetTone();

    private async void OnUndo(object sender, RoutedEventArgs e) => await ViewModel.UndoAsync();
    private void OnAddBand(object sender, RoutedEventArgs e) { ViewModel.AddBand(); Draw(); }
    private void OnRemoveBand(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is EqBandViewModel b) ViewModel.RemoveBand(b); }
    private void OnSaveMine(object sender, RoutedEventArgs e) => ViewModel.SaveAsMine();
    private async void OnInstallEngine(object sender, RoutedEventArgs e) => await ConfirmEngineAsync(true);
    private async void OnRemoveEngine(object sender, RoutedEventArgs e) => await ConfirmEngineAsync(false);

    /// <summary>Says exactly what changes before the administrator prompt; nothing happens without "Sim".</summary>
    private async Task ConfirmEngineAsync(bool install)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = T[install ? "Eq_Engine_ConfirmTitle" : "Eq_Engine_RemoveTitle"],
            Content = new TextBlock { Text = string.Format(T[install ? "Eq_Engine_ConfirmText" : "Eq_Engine_RemoveText"], ViewModel.Device?.Name ?? ""), TextWrapping = TextWrapping.WrapWholeWords },
            PrimaryButtonText = T[install ? "Eq_Engine_Yes_Install" : "Eq_Engine_Yes_Remove"], CloseButtonText = T["Eq_Confirm_No"], DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await ViewModel.InstallEngineAsync(install);
    }
    private async void OnOfficialSite(object sender, RoutedEventArgs e) => await Windows.System.Launcher.LaunchUriAsync(new Uri(EqualizerViewModel.OfficialSite));

    private async void OnImportAutoEq(object sender, RoutedEventArgs e)
    {
        if (await Pick(".txt") is { } file) ViewModel.ImportAutoEq(await File.ReadAllTextAsync(file.Path), file.Name);
    }

    private async void OnImportFile(object sender, RoutedEventArgs e)
    {
        if (await Pick(LotusSound.Core.Eq.EqFile.Extension) is { } file) ViewModel.ImportFile(await File.ReadAllTextAsync(file.Path));
    }

    private async void OnExport(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker { SuggestedFileName = ViewModel.Name };
        picker.FileTypeChoices.Add("Lotus Sound EQ", [LotusSound.Core.Eq.EqFile.Extension]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, windowHandle());
        if (await picker.PickSaveFileAsync() is { } file) await File.WriteAllTextAsync(file.Path, ViewModel.Export());
    }

    private async Task<Windows.Storage.StorageFile?> Pick(string extension)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(extension);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, windowHandle());
        return await picker.PickSingleFileAsync();
    }
}
