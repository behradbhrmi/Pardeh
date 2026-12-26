// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning.Tests
// 
// > FileName: FastExpressionTests.cs
// 
// ====================================================

using Pardeh.Core.Playback;
using Pardeh.Skinning.Model;
using Pardeh.Skinning.Runtime;
using Pardeh.Skinning.Runtime.Elements;
using Pardeh.Skinning.Runtime.Scripting;
using Pardeh.Skinning.Wmp;
using Pardeh.UI.FullMode;
using Pardeh.UI.Rendering;

namespace Pardeh.Skinning.Tests;

/// <summary>The compiled form of a skin expression must give exactly what the script engine gives.</summary>
[Collection("Avalonia rendering")]
public sealed class FastExpressionTests
{
    private sealed class Probe : ScriptableObject
    {
        public Probe()
        {
            Property("count", () => 3);
            Property("name", () => "Song");
            Property("empty", () => string.Empty);
            Property("none", () => null);
            Property("yes", () => true);
            Property("ratio", () => 1.5);
            Property("child", () => this);
            Method("twice", args => 2 * SkinValue.ToDouble(Arg(args, 0)));
            Method("kindOf", args => Arg(args, 0)?.GetType().Name ?? "null");
        }
    }

    private static ScriptHost Host()
    {
        var host = new ScriptHost(_ => { });
        host.Execute("var g_width = 40, g_name = 'G', g_flag = false, g_none = null; function g_add(a, b) { return a + b; }", "test");
        host.SetGlobal("probe", new Probe());
        return host;
    }

    public static TheoryData<string> Expressions =>
    [
        "1 + 2 * 3", "10 / 4", "7 % 3", "-count", "+'12'", "!yes", "!empty", "!none", "!child",
        "count", "name", "none", "ratio", "child.child.name", "name.length", "child.nothing",
        "count + ' items'", "'' + ratio", "'' + 0.1", "0.1 + 0.2 + 'x'", "'a' + none", "'a' + child.nothing", "'a' + yes", "'n' + 1e21", "'' + (0/0)", "'' + (1/0)", "'' + -0",
        "count == 3", "count == '3'", "count === '3'", "count != 4", "none == undefined", "none === undefined", "none == 0", "empty == 0", "yes == 1",
        "count < 4", "count >= 3", "'abc' < 'abd'", "'10' < 9", "none < 1", "child.nothing < 1",
        "yes && name", "empty || 'fallback'", "none && missingIsNotRead", "name || 1", "0 || ''",
        "yes ? name : 'no'", "count > 2 ? count == 3 ? 'three' : 'more' : 'less'",
        "twice(4)", "probe.twice('5')", "probe.kindOf(child.nothing)", "probe.kindOf(count)",
        "g_width - 8", "g_name + g_width", "g_flag", "g_none", "g_add(g_width, 2)", "g_add('a', 1.5)",
        "Math.max(g_width - 50, 1)", "Math.min(3, 1, 2)", "Math.round(2.5)", "Math.round(-2.5)", "Math.floor(-1.5)", "Math.ceil(1.2)", "Math.abs(-4)", "Math.max()",
        "if (yes) { 1 } else { 2 }", "if(empty){name}else{-g_width}", "if (twice(1) > 1) 155; else 205", "if (!yes) 1",
        "probe.name", "probe.child.count * 2", "(count - 1) * (ratio + 1)", "'5' - 2", "'5' * '2'", "'x' * 2",
    ];

    [Theory]
    [MemberData(nameof(Expressions))]
    public void Gives_what_the_engine_gives(string expression)
    {
        var host = Host();
        var self = new Probe();

        var fast = host.EvaluateIn(self, expression);

        Assert.True(host.IsCompiled(expression), "the engine did this one");
        var engine = host.EvaluateWithEngine(self, expression);
        AssertSame(engine, fast, expression);
    }

    [Theory]
    [InlineData("none.name")]
    [InlineData("child.nothing.name")]
    [InlineData("none.twice(1)")]
    public void Reading_a_member_of_nothing_gives_nothing_without_the_engine(string expression)
    {
        var host = Host();

        Assert.Null(host.EvaluateIn(new Probe(), expression));
        Assert.True(host.IsCompiled(expression));
    }

    [Theory]
    [InlineData("typeof count")]
    [InlineData("[1, 2].length")]
    [InlineData("(function () { return 4; })()")]
    [InlineData("var x = 1")]
    [InlineData("if (yes) { count; name }")]
    [InlineData("undeclared + 1")]
    [InlineData("Math.PI")]
    [InlineData("name.toUpperCase()")]
    [InlineData("count = 4")]
    [InlineData("1; 2")]
    public void Anything_else_goes_to_the_engine(string expression)
    {
        var host = Host();
        var self = new Probe();

        var value = host.EvaluateIn(self, expression);

        Assert.False(host.IsCompiled(expression));
        AssertSame(host.EvaluateWithEngine(self, expression), value, expression);
    }

    private static void AssertSame(object? expected, object? actual, string what)
    {
        if (expected is double e && actual is double a && double.IsNaN(e))
            Assert.True(double.IsNaN(a), what);
        else if (expected is object?[] list)
            Assert.Equal(list, Assert.IsType<object?[]>(actual));
        else
            Assert.True(Equals(expected, actual), $"{what}: the engine gives {expected ?? "null"} ({expected?.GetType().Name}), compiled {actual ?? "null"} ({actual?.GetType().Name})");
    }

    private static IEnumerable<(string Key, Func<SkinPackage> Build)> Looks()
    {
        foreach (var key in PhoneSkin.Keys)
            yield return (key, () => PhoneSkin.Build(key));
        yield return ("ember", EmberSkin.Build);
        yield return ("aero10", TenSkin.Build);
        yield return ("horizon", HorizonSkin.Build);
        yield return ("pardeh", () => FullModeSkin.Build(null));
        foreach (var design in FullModeDesign.All.Where(d => d.Key != "horizon"))
            yield return (design.Key, () => FullModeDesigner.Build(design));
        // The imported original, where this machine has it.
        if (WmpResources.Find() is { } resources)
            yield return ("wmp9", () => WmzLoader.FromNode(
                MainAppSkin.Adapt(new WszDecoder(resources.GetText("res://wmploc/RT_TEXT/MAINAPPSKIN.WSZ")!, resources.GetString).Decode()),
                "wmp9://mainappskin"));
    }

    [Fact]
    public void Every_live_expression_of_every_look_gives_what_the_engine_gives()
    {
        TestPlatform.Ensure();
        var compiled = 0;
        var total = 0;
        var problems = new List<string>();
        foreach (var (key, build) in Looks())
        {
            var engine = new FakeEngine();
            var player = new MediaPlayer(engine, new FakeInfoReader());
            using var session = new SkinSession(build(), player, new FakeHost(), new AvaloniaImageDecoder(), new MemoryPreferences()) { Resources = WmpResources.Find() };
            session.Start();

            // The states that take different branches: nothing open, playing, muted and quiet, a longer queue, stopped.
            Action[] states =
            [
                () => { },
                () => player.OpenFiles(["C:/media/song.mp3"]),
                () => { player.Mute = true; player.Volume = 20; engine.Position = TimeSpan.FromSeconds(75.4); },
                () => { player.Mute = false; player.OpenFiles(["C:/media/a.mp3", "C:/media/b.mp3", "C:/media/c.mp3"]); },
                player.Stop,
            ];
            foreach (var state in states)
            {
                state();
                for (var i = 0; i < 20; i++)
                    session.Tick(TimeSpan.FromMilliseconds(100));
                Check(session.CurrentView!);
            }

            void Check(SkinView view)
            {
                foreach (var (element, expression) in view.LiveExpressions)
                {
                    var fast = view.Script.EvaluateIn(element.ScriptTarget, expression);
                    total++;
                    if (!view.Script.IsCompiled(expression))
                        continue;
                    compiled++;
                    var slow = view.Script.EvaluateWithEngine(element.ScriptTarget, expression);
                    if (!Equals(fast, slow))
                        problems.Add($"{key}: {expression} → compiled {fast ?? "null"}, engine {slow ?? "null"}");
                }

                foreach (var pane in view.Elements.OfType<HostAreaElement>())
                {
                    if (pane.Embedded is { } embedded)
                        Check(embedded);
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join('\n', problems.Distinct().Take(30)));
        Assert.True(compiled >= total * 0.95, $"only {compiled} of {total} evaluations were compiled");
        TestContext.Current.TestOutputHelper?.WriteLine($"{compiled} of {total} evaluations compiled");
    }
}
