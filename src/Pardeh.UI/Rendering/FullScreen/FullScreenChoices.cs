// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: FullScreenChoices.cs
// 
// ====================================================

namespace Pardeh.UI.Rendering;

/// <summary>The choices of full-screen layout, shared by the desktop options and the phone settings.</summary>
internal static class FullScreenChoices
{

    public static readonly string[] LayoutKeys =
        [nameof(FullScreenLayout.Cinema), nameof(FullScreenLayout.Panel), nameof(FullScreenLayout.Bar)];

    public static readonly string[] LayoutNames = ["Cinema", "Floating panel", "Bar"];

    public static int LayoutIndex(AppSettings settings)
    {
        return (int)FullScreenControls.LayoutOf(settings.FullScreenLayout);
    }

}