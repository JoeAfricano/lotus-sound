using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Configurações: Modo bandeja and the confirmation sound (M5). Automation (M9) and language, updates, Restaurar tudo and history (M11) are embedded below.</summary>
public sealed partial class SettingsView : UserControl
{
    public SettingsView(SettingsViewModel viewModel, UIElement automation, UIElement maintenance)
    {
        ViewModel = viewModel;
        InitializeComponent();
        AutomationSlot.Content = automation;
        MaintenanceSlot.Content = maintenance;
    }

    public SettingsViewModel ViewModel { get; }
}
