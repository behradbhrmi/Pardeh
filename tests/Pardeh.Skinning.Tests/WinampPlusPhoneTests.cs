// ====================================================
//
// > Solution: Pardeh
//
// > Project: Pardeh.Skinning.Tests
//
// > FileName: WinampPlusPhoneTests.cs
//
// ====================================================

using System.Reflection;

namespace Pardeh.Skinning.Tests;

public sealed class WinampPlusPhoneTests
{
    [Fact]
    public void Winamp_plus_is_a_distinct_mobile_phone_skin_and_builds()
    {
        var type = Assembly.Load("Pardeh.UI").GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        var sourcePathOf = type.GetMethod("SourcePathOf", BindingFlags.Public | BindingFlags.Static)!;
        var keyOf = type.GetMethod("KeyOf", BindingFlags.Public | BindingFlags.Static)!;
        var build = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;

        Assert.True((bool)isPhoneKey.Invoke(null, ["winamp-plus-phone"])!);
        var source = (string)sourcePathOf.Invoke(null, ["winamp-plus-phone"])!;
        Assert.Equal("winamp-plus-phone", keyOf.Invoke(null, [source]));
        Assert.NotNull(build.Invoke(null, ["winamp-plus-phone"]));
    }

    [Fact]
    public void Original_Winamp_phone_remains_available()
    {
        var type = Assembly.Load("Pardeh.UI").GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        Assert.True((bool)isPhoneKey.Invoke(null, ["winamp-phone"])!);
    }
}
