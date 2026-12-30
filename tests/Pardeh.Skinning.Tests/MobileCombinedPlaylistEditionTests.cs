// ====================================================
//
// > Solution: Pardeh
//
// > Project: Pardeh.Skinning.Tests
//
// > FileName: MobileCombinedPlaylistEditionTests.cs
//
// ====================================================

using System.Reflection;

namespace Pardeh.Skinning.Tests;

public sealed class MobileCombinedPlaylistEditionTests
{
    [Fact]
    public void Luna_combined_playlist_is_registered_and_builds_a_skin_package()
    {
        var type = Assembly.Load("Pardeh.UI").GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        var sourcePathOf = type.GetMethod("SourcePathOf", BindingFlags.Public | BindingFlags.Static)!;
        var keyOf = type.GetMethod("KeyOf", BindingFlags.Public | BindingFlags.Static)!;
        var build = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;

        Assert.True((bool)isPhoneKey.Invoke(null, ["luna-combined-phone"])!);
        var source = (string)sourcePathOf.Invoke(null, ["luna-combined-phone"])!;
        Assert.Equal("luna-combined-phone", keyOf.Invoke(null, [source]));
        Assert.NotNull(build.Invoke(null, ["luna-combined-phone"]));
    }
}
