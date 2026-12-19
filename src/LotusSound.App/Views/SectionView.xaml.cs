using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>M0 placeholder for a section ("Em desenvolvimento"). Each milestone replaces its section with the real view.</summary>
public sealed partial class SectionView : UserControl
{
    public SectionView(SectionViewModel section, ShellViewModel shell)
    {
        Section = section;
        Shell = shell;
        InitializeComponent();
    }

    public SectionViewModel Section { get; }
    public ShellViewModel Shell { get; }
}
