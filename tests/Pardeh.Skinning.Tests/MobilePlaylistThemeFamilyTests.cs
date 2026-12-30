// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: MobilePlaylistThemeFamilyTests.cs
// 
// ====================================================

using System.Reflection;
using Pardeh.Skinning.Model;

namespace Pardeh.Skinning.Tests;

[Collection("Avalonia rendering")]
public sealed class MobilePlaylistThemeFamilyTests
{
    [Theory]
    [InlineData("luna-minimap-phone", true, false, "132")]
    [InlineData("luna-panel-phone", false, false, null)]
    [InlineData("luna-combined-phone", false, true, "88")]
    [InlineData("fluent-minimap-phone", true, false, "132")]
    [InlineData("ember-panel-phone", false, false, null)]
    [InlineData("zune-combined-phone", false, true, "88")]
    [InlineData("winamp-combined-phone", false, true, "88")]
    [InlineData("wm6-minimap-phone", true, false, "132")]
    public void Playlist_editions_keep_the_parent_palette_and_generate_the_requested_mode(
        string key, bool minimap, bool combined, string? compactHeight)
    {
        var type = Assembly.Load("Pardeh.UI").GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        var backdrop = type.GetMethod("Backdrop", BindingFlags.Public | BindingFlags.Static)!;
        var build = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        var stem = key[..key.IndexOf('-', StringComparison.Ordinal)];
        var parent = stem + "-phone";

        Assert.True((bool)isPhoneKey.Invoke(null, [key])!);
        Assert.Equal(backdrop.Invoke(null, [parent]), backdrop.Invoke(null, [key]));

        var package = Assert.IsType<SkinPackage>(build.Invoke(null, [key]));
        var script = package.ReadText("phone.js")!;
        Assert.Contains($"var g_minimap = {minimap.ToString().ToLowerInvariant()};", script);
        Assert.Contains($"var g_combined = {combined.ToString().ToLowerInvariant()};", script);

        if (compactHeight is not null)
            Assert.Contains($"Math.min({compactHeight}, Math.max(44, room))", script);
        else
            Assert.Contains("g_combined && !g_exp", script);
    }


    [Theory]
    [InlineData("glass-minimap-phone", true, false, true)]
    [InlineData("glass-panel-phone", false, false, false)]
    [InlineData("glass-combined-phone", false, true, true)]
    public void Glass_playlist_editions_keep_the_glass_queue_and_full_playlist_page(
        string key, bool minimap, bool combined, bool compact)
    {
        var type = Assembly.Load("Pardeh.UI").GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        var backdrop = type.GetMethod("Backdrop", BindingFlags.Public | BindingFlags.Static)!;
        var build = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;

        Assert.True((bool)isPhoneKey.Invoke(null, [key])!);
        Assert.Equal(backdrop.Invoke(null, ["glass-phone"]), backdrop.Invoke(null, [key]));

        var package = Assert.IsType<SkinPackage>(build.Invoke(null, [key]));
        var script = package.ReadText("phone.js")!;
        var layout = package.ReadText("phone.wms")!;
        Assert.Contains($"var g_minimap = {minimap.ToString().ToLowerInvariant()}, g_combined = {combined.ToString().ToLowerInvariant()}, g_compact = {compact.ToString().ToLowerInvariant()};", script);
        Assert.Contains("function ToggleList()", script);
        Assert.Contains("paneQueue", layout);
        Assert.Contains("queueList", layout);
    }

    [Fact]
    public void Every_shared_mobile_parent_registers_all_three_playlist_editions()
    {
        var type = Assembly.Load("Pardeh.UI").GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;
        var keys = (string[])type.GetField("Keys", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;
        var backdrop = type.GetMethod("Backdrop", BindingFlags.Public | BindingFlags.Static)!;

        var parents = keys.Where(k => k.EndsWith("-phone", StringComparison.Ordinal) &&
                                      !k.Contains("-minimap-phone", StringComparison.Ordinal) &&
                                      !k.Contains("-panel-phone", StringComparison.Ordinal) &&
                                      !k.Contains("-combined-phone", StringComparison.Ordinal) &&
                                      !k.StartsWith("glass-", StringComparison.Ordinal) &&
                                      k is not "luna-plus-phone" and not "winamp-plus-phone");
        foreach (var suffix in new[] { "-minimap-phone", "-panel-phone", "-combined-phone" })
        foreach (var parent in parents)
        {
            var stem = parent[..^6];
            var edition = stem + suffix;
            Assert.True((bool)isPhoneKey.Invoke(null, [edition])!, edition);
            Assert.Equal(backdrop.Invoke(null, [parent]), backdrop.Invoke(null, [edition]));
        }
    }

    [Fact]
    public void Legacy_Luna_Plus_and_Winamp_Plus_remain_registered()
    {
        var type = Assembly.Load("Pardeh.UI").GetType("Pardeh.UI.FullMode.PhoneSkin", throwOnError: true)!;
        var isPhoneKey = type.GetMethod("IsPhoneKey", BindingFlags.Public | BindingFlags.Static)!;

        Assert.True((bool)isPhoneKey.Invoke(null, ["luna-plus-phone"])!);
        Assert.True((bool)isPhoneKey.Invoke(null, ["winamp-plus-phone"])!);
        Assert.True((bool)isPhoneKey.Invoke(null, ["luna-panel-phone"])!);
    }
}
