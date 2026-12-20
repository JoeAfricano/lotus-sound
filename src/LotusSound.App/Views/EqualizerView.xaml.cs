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

    private void OnLoaded(object sender, RoutedEventArgs e) { ViewModel.Activate(); Draw(); }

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
            Grid0.Children.Add(new Line { X1 = 0, X2 = W, Y1 = y, Y2 = y, Stroke = db == 0 ? new SolidColorBrush(ColorHelper.FromArgb(0x55, 0xF2, 0xA7, 0xBE)) : faint, StrokeThickness = 1 });
        }
        var line = new Polyline { Stroke = (Brush)Application.Current.Resources["AccentGradientBrush"], StrokeThickness = 2.5 };
        foreach (var (x, y) in ViewModel.Curve) line.Points.Add(new Windows.Foundation.Point(x / 1000 * W, y / 200 * H));
        Plot.Children.Add(line);
        foreach (var band in ViewModel.Bands)
        {
            var dot = new Ellipse
            {
                Width = 16, Height = 16, Fill = (Brush)Application.Current.Resources["PinkBrush"], Stroke = new SolidColorBrush(Colors.White), StrokeThickness = 1.5,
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
    }

    private async void OnUndo(object sender, RoutedEventArgs e) => await ViewModel.UndoAsync();
    private void OnAddBand(object sender, RoutedEventArgs e) { ViewModel.AddBand(); Draw(); }
    private void OnRemoveBand(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is EqBandViewModel b) ViewModel.RemoveBand(b); }
    private void OnSaveMine(object sender, RoutedEventArgs e) => ViewModel.SaveAsMine();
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
