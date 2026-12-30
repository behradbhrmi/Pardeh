// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: MobilePlaylistEditionTests.cs
// 
// ====================================================

using System.Reflection;

namespace Pardeh.Skinning.Tests;

public class MobilePlaylistEditionTests
{
    private static Type PhoneSkin => Assembly.Load("Pardeh.UI")
        .GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;

    [Fact]
    public void Luna_minimap_is_registered_as_a_phone_skin_and_builds()
    {
        var type = PhoneSkin;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        var sourcePathOf = type.GetMethod("SourcePathOf", BindingFlags.Public | BindingFlags.Static)!;
        var keyOf = type.GetMethod("KeyOf", BindingFlags.Public | BindingFlags.Static)!;
        var build = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;

        Assert.True((bool)isPhoneKey.Invoke(null, ["luna-minimap-phone"])!);
        var source = (string)sourcePathOf.Invoke(null, ["luna-minimap-phone"])!;
        Assert.Equal("luna-minimap-phone", keyOf.Invoke(null, [source]));
        Assert.NotNull(build.Invoke(null, ["luna-minimap-phone"]));
    }
}
