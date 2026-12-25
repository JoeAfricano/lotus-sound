using LotusSound.Core.Profiles;
using LotusSound.Core.QuickSwitch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;

namespace LotusSound.App.Views;

/// <summary>Início › Meus sons: the profile cards, one-tap activation and the editor (name, cover, output, preset).</summary>
public sealed partial class HomeView
{
    private const double CoverWidth = 208, CoverHeight = 116;
    private SoundProfilesViewModel? profiles;
    private Func<nint>? windowHandle;

    private void InitProfiles(SoundProfilesViewModel model, Func<nint> handle)
    {
        profiles = model; windowHandle = handle;
        ProfilesCard.Visibility = Visibility.Visible;
        ProfilesTitle.Text = model["Profile_Title"];
        ProfilesHint.Text = model["Profile_Hint"];
        ProfileNewText.Text = model["Profile_New"];
        model.Items.CollectionChanged += (_, _) => DrawProfiles();
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SoundProfilesViewModel.Status)) { ProfileStatus.Text = model.Status; ProfileStatus.Visibility = model.Status.Length > 0 ? Visibility.Visible : Visibility.Collapsed; }
            if (e.PropertyName == nameof(SoundProfilesViewModel.CanAdd)) ProfileNew.IsEnabled = model.CanAdd;
        };
        model.Load();
        DrawProfiles();
    }

    private SwitchTarget? current;

    /// <summary>The featured sound at the top: the active sound (if it plays where it should), else the place playing now,
    /// drawn big over its cover. Built-in art for a place: headphones or speaker.</summary>
    private void UpdateHero()
    {
        if (profiles is null) return;
        var active = profiles.Items.FirstOrDefault(i => i.Active)?.Profile;
        if (active is not null && active.Target is { } key && current is not null && current.Key != key) active = null; // the player moved the sound elsewhere since
        var role = current is null ? null : TargetLabel(current);
        var cover = active?.Cover ?? SoundProfile.Art(Array.IndexOf(SoundProfile.Palettes, "footsteps"), 1,
            Array.IndexOf(SoundProfile.Arts, current?.Realtek == LotusSound.Core.Realtek.OutputTarget.Headphones ? "headphones" : "speaker"));
        HeroArt.Child = CoverArt.Build(cover, 960, 300, profiles.CoversFolder);
        HeroEyebrow.Text = profiles["Hero_NowPlaying"];
        HeroTitle.Text = active?.Name ?? role ?? ViewModel.CurrentOutputName;
        var preset = active?.PresetId is { } id ? profiles.Presets().FirstOrDefault(p => p.Id == id)?.Name : null;
        HeroPreset.Text = preset is null ? "" : "· " + preset;
        HeroDevice.Visibility = HeroTitle.Text == ViewModel.CurrentOutputName ? Visibility.Collapsed : Visibility.Visible; // no repeated line
    }

    private void DrawProfiles()
    {
        if (profiles is null) return;
        ProfileRow.Children.Clear();
        foreach (var item in profiles.Items) ProfileRow.Children.Add(Card(item));
        if (profiles.IsEmpty) ProfileRow.Children.Add(EmptyCard());
        UpdateHero();
    }

    private FrameworkElement Card(SoundProfileItem item)
    {
        var res = Application.Current.Resources;
        var p = item.Profile;
        var cover = CoverArt.Build(p.Cover, CoverWidth, CoverHeight, profiles!.CoversFolder);
        var name = new TextBlock { Text = p.Name, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(12, 0, 40, 10), VerticalAlignment = VerticalAlignment.Bottom };
        var coverHost = new Grid { CornerRadius = new(10), Width = CoverWidth, Height = CoverHeight };
        coverHost.Children.Add(cover);
        coverHost.Children.Add(name);
        if (item.Active)
        {
            var badge = new Border { Width = 26, Height = 26, CornerRadius = new(13), Background = (Brush)res["PinkBrush"], HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 10, 10),
                Child = new FontIcon { Glyph = "\uE73E", FontSize = 12, Foreground = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0xFF, 0x1A, 0x0A, 0x12)) } };
            coverHost.Children.Add(badge);
        }
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(coverHost);
        body.Children.Add(new TextBlock { Text = item.Subtitle, FontSize = 12, Foreground = (Brush)res["SecondaryTextBrush"], TextTrimming = TextTrimming.CharacterEllipsis, Width = CoverWidth, Margin = new(2, 0, 0, 0) });
        var button = new Button
        {
            Content = body, Padding = new(6), CornerRadius = new(14), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderBrush = item.Active ? (Brush)res["PinkBrush"] : new SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new(2),
        };
        AutomationProperties.SetAutomationId(button, "Profile_" + p.Name);
        AutomationProperties.SetName(button, $"{p.Name}, {item.Subtitle}");
        button.Click += async (_, _) => { await profiles!.ActivateAsync(p); DrawProfiles(); await RefreshPickerAsync(); };
        var menu = new MenuFlyout();
        var edit = new MenuFlyoutItem { Text = profiles!["Profile_Edit"], Icon = new FontIcon { Glyph = "\uE70F" } };
        edit.Click += async (_, _) => await EditAsync(p);
        var delete = new MenuFlyoutItem { Text = profiles["Profile_Delete"], Icon = new FontIcon { Glyph = "\uE74D" } };
        delete.Click += async (_, _) => await DeleteAsync(p);
        menu.Items.Add(edit); menu.Items.Add(delete);
        button.ContextFlyout = menu;
        // A visible way to edit too (right-click is not obvious): a small pencil over the cover.
        var pencil = new Button { Width = 30, Height = 30, Padding = new(0), CornerRadius = new(8), Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(0x55, 0, 0, 0)), BorderThickness = new(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 14, 14, 0), Flyout = menu,
            Content = new FontIcon { Glyph = "\uE712", FontSize = 13, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) } };
        AutomationProperties.SetName(pencil, profiles["Profile_Edit"]);
        AutomationProperties.SetAutomationId(pencil, "ProfileMenu_" + p.Name);
        var host = new Grid();
        host.Children.Add(button);
        host.Children.Add(pencil);
        return host;
    }

    private FrameworkElement EmptyCard()
    {
        var res = Application.Current.Resources;
        var panel = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 22, Foreground = (Brush)res["PinkBrush"] });
        panel.Children.Add(new TextBlock { Text = profiles!["Profile_Empty"], FontSize = 13, TextWrapping = TextWrapping.WrapWholeWords, TextAlignment = TextAlignment.Center, Width = 180, Foreground = (Brush)res["SecondaryTextBrush"] });
        var button = new Button { Content = panel, Width = CoverWidth + 12, Height = CoverHeight + 34, CornerRadius = new(14), Background = (Brush)res["SlotBrush"], BorderBrush = (Brush)res["CardBorderBrush"] };
        button.Click += (s, e) => OnNewProfile(s, e);
        return button;
    }

    private async void OnNewProfile(object sender, RoutedEventArgs e) => await EditAsync(null);

    private async Task DeleteAsync(SoundProfile p)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = string.Format(profiles!["Profile_DeleteTitle"], p.Name), Content = profiles["Profile_DeleteText"],
            PrimaryButtonText = profiles["Profile_Delete"], CloseButtonText = profiles["Profile_Cancel"], DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) profiles.Delete(p.Id);
    }

    /// <summary>The editor: name, cover (colour + drawing, or an image), where the sound plays and the preset. Nothing changes in Windows here.</summary>
    private async Task EditAsync(SoundProfile? existing)
    {
        var m = profiles!;
        var res = Application.Current.Resources;
        var targets = await m.TargetsAsync();
        var presets = m.Presets();
        var cover = existing?.Cover ?? SoundProfile.Art(Random.Shared.Next(SoundProfile.Palettes.Length), Random.Shared.Next(3), 2);
        // The three choices of a built-in cover; an image of their own replaces them until another one is picked.
        int Pick(string[] list, int part, int fallback) { var i = Array.IndexOf(list, Part(cover, part)); return i < 0 ? fallback : i; }
        var artChosen = existing is not null;
        void SetArt(int? palette = null, int? motif = null, int? art = null) =>
            cover = SoundProfile.Art(palette ?? Pick(SoundProfile.Palettes, 1, 0), motif ?? Pick(SoundProfile.Motifs, 2, 0), art ?? Pick(SoundProfile.Arts, 3, SoundProfile.Arts.Length - 1));

        var nameBox = new TextBox { Header = m["Profile_Name"], Text = existing?.Name ?? "", PlaceholderText = m["Profile_NamePlaceholder"], MaxLength = 30 };
        AutomationProperties.SetAutomationId(nameBox, "ProfileName");
        var preview = new Border { CornerRadius = new(10), HorizontalAlignment = HorizontalAlignment.Left };
        void ShowCover() => preview.Child = CoverArt.Build(cover, CoverWidth, CoverHeight, m.CoversFolder);
        ShowCover();

        var colours = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = false };
        for (var i = 0; i < SoundProfile.Palettes.Length; i++)
        {
            var index = i;
            var swatch = new Button { Width = 34, Height = 34, Padding = new(0), CornerRadius = new(17), Background = PresetLook.Cover(SoundProfile.Palettes[i]), BorderThickness = new(0) };
            swatch.Click += (_, _) => { SetArt(palette: index); ShowCover(); };
            colours.Items.Add(swatch);
        }
        var motifs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        for (var k = 0; k < SoundProfile.Motifs.Length; k++)
        {
            var index = k;
            var b = new Button { Content = m["Profile_Motif_" + SoundProfile.Motifs[k]] };
            b.Click += (_, _) => { SetArt(motif: index); ShowCover(); };
            motifs.Children.Add(b);
        }
        var arts = new GridView { SelectionMode = ListViewSelectionMode.None };
        for (var a = 0; a < SoundProfile.Arts.Length; a++)
        {
            var index = a;
            var tile = new Grid { Width = 58, Height = 40, CornerRadius = new(8), Background = (Brush)res["SlotBrush"] };
            tile.Children.Add(CoverArt.Illustration(SoundProfile.Arts[a], 58, 40));
            var b = new Button { Content = tile, Padding = new(0), CornerRadius = new(8), BorderThickness = new(0) };
            AutomationProperties.SetName(b, m["Profile_Art_" + SoundProfile.Arts[a]]);
            AutomationProperties.SetAutomationId(b, "ProfileArt_" + SoundProfile.Arts[a]);
            ToolTipService.SetToolTip(b, m["Profile_Art_" + SoundProfile.Arts[a]]);
            b.Click += (_, _) => { artChosen = true; SetArt(art: index); ShowCover(); };
            arts.Items.Add(b);
        }
        var image = new Button { Content = m["Profile_Image"] };
        AutomationProperties.SetAutomationId(image, "ProfileImage");
        image.Click += async (_, _) => { if (await PickImageAsync() is { } file) { cover = "file:" + file; ShowCover(); } };
        motifs.Children.Add(image);

        var output = new ComboBox { Header = m["Profile_Output"], HorizontalAlignment = HorizontalAlignment.Stretch };
        output.Items.Add(m["Profile_AnyOutput"]);
        foreach (var t in targets) output.Items.Add(TargetLabel(t));
        var targetIndex = existing?.Target is { } key ? targets.ToList().FindIndex(t => t.Key == key) : -1;
        // A saved output that is not plugged in now still shows, so editing does not lose it.
        if (existing?.Target is not null && targetIndex < 0) { output.Items.Add(existing.TargetName ?? existing.Target); targetIndex = targets.Count; }
        output.SelectedIndex = targetIndex + 1;

        var preset = new ComboBox { Header = m["Profile_Preset"], HorizontalAlignment = HorizontalAlignment.Stretch };
        preset.Items.Add(m["Profile_NoPreset"]);
        foreach (var p in presets) preset.Items.Add(p.Name);
        preset.SelectedIndex = existing?.PresetId is { } pid ? presets.ToList().FindIndex(p => p.Id == pid) + 1 : 0;
        // Until the player picks a drawing, the cover follows the preset (Passos = mira, Filme = claquete...).
        preset.SelectionChanged += (_, _) =>
        {
            if (artChosen || cover.StartsWith("file:", StringComparison.Ordinal)) return;
            var id = preset.SelectedIndex > 0 ? presets[preset.SelectedIndex - 1].Id : null;
            SetArt(palette: id is null ? null : Math.Max(0, Array.IndexOf(SoundProfile.Palettes, id)), art: SoundProfile.ArtFor(id));
            ShowCover();
        };

        var form = new StackPanel { Spacing = 14, Width = 440 };
        form.Children.Add(nameBox);
        form.Children.Add(new TextBlock { Text = m["Profile_Cover"], FontSize = 14 });
        form.Children.Add(preview);
        form.Children.Add(arts);
        form.Children.Add(colours);
        form.Children.Add(motifs);
        form.Children.Add(output);
        form.Children.Add(preset);
        form.Children.Add(new TextBlock { Text = m["Profile_EditorNote"], FontSize = 12, Foreground = (Brush)res["SecondaryTextBrush"], TextWrapping = TextWrapping.WrapWholeWords });

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = m[existing is null ? "Profile_NewTitle" : "Profile_EditTitle"],
            Content = new ScrollViewer { Content = form, MaxHeight = 560 },
            PrimaryButtonText = m["Profile_Save"], CloseButtonText = m["Profile_Cancel"], DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

        var name = string.IsNullOrWhiteSpace(nameBox.Text) ? m["Profile_DefaultName"] : nameBox.Text.Trim();
        string? target = null, targetName = null;
        if (output.SelectedIndex > 0 && output.SelectedIndex <= targets.Count) { var t = targets[output.SelectedIndex - 1]; target = t.Key; targetName = TargetLabel(t); }
        else if (output.SelectedIndex > targets.Count) { target = existing?.Target; targetName = existing?.TargetName; }
        var presetId = preset.SelectedIndex > 0 ? presets[preset.SelectedIndex - 1].Id : null;
        m.Save(new SoundProfile(existing?.Id ?? Guid.NewGuid().ToString("N")[..10], name, cover, target, targetName, presetId));
    }

    private static string Part(string cover, int i) { var parts = cover.Split(':'); return parts.Length > i ? parts[i] : ""; }

    private string TargetLabel(SwitchTarget t) => t.Realtek switch
    {
        LotusSound.Core.Realtek.OutputTarget.Speakers => ViewModel["Role_Speakers"],
        LotusSound.Core.Realtek.OutputTarget.Headphones => ViewModel["Role_Headphones"],
        _ => t.Name,
    };

    /// <summary>An image of the player's own, copied into the app's covers folder (the original is never touched). Up to 15 MB.</summary>
    private async Task<string?> PickImageAsync()
    {
        if (windowHandle is null) return null;
        var picker = new FileOpenPicker { ViewMode = PickerViewMode.Thumbnail, SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }) picker.FileTypeFilter.Add(ext);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, windowHandle());
        var file = await picker.PickSingleFileAsync();
        if (file is null) return null;
        var info = new FileInfo(file.Path);
        if (!info.Exists || info.Length > 15 * 1024 * 1024) return null;
        Directory.CreateDirectory(profiles!.CoversFolder);
        var name = Guid.NewGuid().ToString("N")[..12] + info.Extension.ToLowerInvariant();
        File.Copy(info.FullName, Path.Combine(profiles.CoversFolder, name));
        return name;
    }
}
