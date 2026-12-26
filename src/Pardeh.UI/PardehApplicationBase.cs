// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.UI
// 
// > FileName: PardehApplicationBase.cs
// 
// ====================================================

using Avalonia;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Pardeh.UI;

/// <summary>The Avalonia application every head shares (name, theme); heads add their own lifetime handling.</summary>
public abstract class PardehApplicationBase : Application
{

    public override void Initialize()
    {
        Name = "Pardeh";
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Light;
    }

}