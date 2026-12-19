namespace LotusSound.App;

/// <summary>Respects "Animation effects" off in Windows (master prompt rule 3).</summary>
public static class Motion
{
    public static bool Enabled
    {
        get
        {
            try { return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled; }
            catch (Exception) { return true; }
        }
    }
}
