using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace LotusSound.App;

/// <summary>x:Bind helper: check state name (Ok/Warning/Failure/NotVerified) → the token brush of that state.</summary>
public static class StateBrush
{
    public static Brush For(string state) => (Brush)Application.Current.Resources[state switch
    {
        "Ok" => "OkBrush",
        "Warning" => "WarningBrush",
        "Failure" => "FailureBrush",
        _ => "NotVerifiedBrush",
    }];
}
