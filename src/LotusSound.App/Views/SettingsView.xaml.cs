using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Configurações: Modo bandeja and the confirmation sound (M5). The rest of the section arrives in M11.</summary>
public sealed partial class SettingsView : UserControl
{
    public SettingsView(SettingsViewModel viewModel, UIElement automation)
    {
        ViewModel = viewModel;
        InitializeComponent();
        AutomationSlot.Content = automation;
    }

    public SettingsViewModel ViewModel { get; }
}
