// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: MobilePlaylistPanelEditionTests.cs
// 
// ====================================================

using System.Reflection;

namespace Pardeh.Skinning.Tests;

public sealed class MobilePlaylistPanelEditionTests
{
    private static Type PhoneSkin => Assembly.Load("Pardeh.UI")
        .GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;

    [Fact]
    public void Luna_playlist_panel_is_a_distinct_registered_phone_edition()
    {
        var type = PhoneSkin;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        var sourcePathOf = type.GetMethod("SourcePathOf", BindingFlags.Public | BindingFlags.Static)!;
        var keyOf = type.GetMethod("KeyOf", BindingFlags.Public | BindingFlags.Static)!;
        var build = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;

        Assert.True((bool)isPhoneKey.Invoke(null, ["luna-panel-phone"])!);
        var source = (string)sourcePathOf.Invoke(null, ["luna-panel-phone"])!;
        Assert.Equal("luna-panel-phone", keyOf.Invoke(null, [source]));
        Assert.NotNull(build.Invoke(null, ["luna-panel-phone"]));
    }

    [Fact]
    public void Luna_playlist_panel_keeps_the_existing_Luna_Plus_panel_edition_available()
    {
        var type = PhoneSkin;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        Assert.True((bool)isPhoneKey.Invoke(null, ["luna-plus-phone"])!);
    }
}
