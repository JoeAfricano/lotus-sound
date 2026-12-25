using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>
/// Configurações in four parts (no new tab): Geral (Modo bandeja, atalho, som de confirmação, iniciar com o Windows,
/// travar saída, idioma), Automação, Atualizações, and Restaurar e histórico.
/// </summary>
public sealed partial class SettingsView : UserControl
{
    public SettingsView(SettingsViewModel viewModel, UIElement automation, Func<MaintenanceView> maintenance)
    {
        ViewModel = viewModel;
        InitializeComponent();
        GeneralTab.Text = viewModel.TabGeneral;
        AutomationTab.Text = viewModel.TabAutomation;
        UpdatesTab.Text = viewModel.TabUpdates;
        SafetyTab.Text = viewModel.TabSafety;
        AutomationSlot.Content = automation;
        LanguageSlot.Content = maintenance().Only(MaintenanceView.Part.Language);
        updates = maintenance().Only(MaintenanceView.Part.Updates);
        safety = maintenance().Only(MaintenanceView.Part.Safety);
    }

    private readonly MaintenanceView updates, safety;

    public SettingsViewModel ViewModel { get; }

    /// <summary>"Ver novidades" on the update bar opens this part.</summary>
    public void ShowUpdates() => Parts.SelectedItem = UpdatesTab;

    private void OnPart(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var part = sender.SelectedItem;
        GeneralPart.Visibility = part == GeneralTab ? Visibility.Visible : Visibility.Collapsed;
        AutomationSlot.Visibility = part == AutomationTab ? Visibility.Visible : Visibility.Collapsed;
        MaintenanceSlot.Content = part == UpdatesTab ? updates : part == SafetyTab ? safety : null;
        MaintenanceSlot.Visibility = MaintenanceSlot.Content is null ? Visibility.Collapsed : Visibility.Visible;
        Scroller.ChangeView(null, 0, null, true);
    }
}
