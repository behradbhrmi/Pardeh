// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: ScriptHost.cs
// 
// ====================================================

using System.Diagnostics;
using System.Text.Json;
using Acornima.Ast;
using Jint;
using Jint.Native;
using Jint.Native.Function;

namespace Pardeh.Skinning.Runtime.Scripting;

/// <summary>
///     Sandboxed JavaScript engine for one skin view. Host objects are exposed through JS Proxies so member
///     lookup is case-insensitive (COM semantics) and works inside <c>with</c> scopes for event handlers.
///     Scripts get no CLR, file, network or process access: only the objects registered here.
/// </summary>
public sealed class ScriptHost
{

    private const string Bootstrap = """
                                     var __wrap = function (id) {
                                         return new Proxy({}, {
                                             get: function (t, k) {
                                                 if (typeof k !== 'string') return undefined;
                                                 var kind = __hk(id, k);
                                                 if (kind === 2) return function () { return __hc(id, k, Array.prototype.slice.call(arguments)); };
                                                 if (kind === 1) return __hg(id, k);
                                                 return undefined;
                                             },
                                             set: function (t, k, v) { if (typeof k === 'string') __hs(id, k, v); return true; },
                                             has: function (t, k) { return typeof k === 'string' && __hk(id, k) !== 0; }
                                         });
                                     };
                                     var __emptyScope = {};
                                     """;

    private readonly Dictionary<string, JsValue> _attributeCache = new(StringComparer.Ordinal);

    private readonly SuspendableDeadline _deadline = new(TimeSpan.FromSeconds(3));

    private readonly JsValue _emptyScope;

    private readonly Engine _engine;

    private readonly Dictionary<string, Prepared<Script>> _expressionCache = new(StringComparer.Ordinal);

    private readonly Dictionary<string, FastExpression?> _fast = new(StringComparer.Ordinal);

    private readonly Dictionary<string, JsValue> _handlerCache = new(StringComparer.Ordinal);

    private readonly Action<string> _log;

    private readonly Dictionary<string, JsString> _names = new(StringComparer.Ordinal);

    private readonly List<IScriptable> _objects = [];

    private readonly Dictionary<IScriptable, JsValue> _proxies = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<JsValue, IScriptable> _reverse = new(ReferenceEqualityComparer.Instance);

    private readonly JsValue _wrap;

    public ScriptHost(Action<string> log)
    {
        // Bindings re-run every tick: report each distinct error once.
        var reported = new HashSet<string>(StringComparer.Ordinal);
        _log = message =>
        {
            if (reported.Count < 500 && reported.Add(message))
                log(message);
        };
        SkinView.Trace?.Invoke("engine: creating");
        _engine = new Engine(options =>
        {
            options.Strict = false;
            options.Constraints.Constraints.Add(_deadline);
            options.Constraints.MaxRecursionDepth = 256;
        });

        _engine.SetValue("__hk", new Func<int, string, int>((id, name) => (int)_objects[id].GetMemberKind(name)));
        _engine.SetValue("__hg", new Func<int, string, JsValue>((id, name) => ToJs(_objects[id].GetMember(name))));
        _engine.SetValue("__hs",
            new Action<int, string, JsValue>((id, name, value) => _objects[id].SetMember(name, FromJs(value))));
        _engine.SetValue("__hc", new Func<int, string, JsValue, JsValue>((id, name, args) =>
        {
            var list = FromJs(args) as object?[] ?? [];

            return ToJs(_objects[id].InvokeMember(name, list));
        }));

        SkinView.Trace?.Invoke("engine: created, host objects set");
        _engine.Execute(Bootstrap);
        SkinView.Trace?.Invoke("engine: bootstrap done");
        _wrap = _engine.GetValue("__wrap");
        _emptyScope = _engine.GetValue("__emptyScope");
    }

    /// <summary>
    ///     Pauses the script time limit while the host shows something modal (a file dialog, a message box)
    ///     on behalf of a script, so a user taking their time doesn't abort the script.
    /// </summary>
    public IDisposable SuspendLimits()
    {
        return _deadline.Suspend();
    }

    /// <summary>
    ///     Builds and runs a throw-away script engine on a worker thread so the (slow, JIT-bound) first engine start overlaps
    ///     the rest of the application start-up instead of delaying the first skin.
    /// </summary>
    public static Task Prewarm()
    {
        return Task.Run(() =>
        {
            try
            {
                // (the warm-up is left out of the trace)
                new ScriptHost(_ => { }).Execute(
                    "var warm = [1, 2, 3].map(function (x) { return x * 2; }).join(',') + 'a'.length;", "warm-up");
            }
            catch (Exception)
            {
                // Only a warm-up.
            }
        });
    }

    /// <summary>Defines a global variable.</summary>
    public void SetGlobal(string name, object? value)
    {
        try
        {
            _engine.SetValue(name, ToJs(value));
        }
        catch (Exception ex)
        {
            _log($"Cannot define global '{name}': {ex.Message}");
        }
    }

    /// <summary>Runs a script file (function declarations become globals).</summary>
    public void Execute(string code, string sourceName)
    {
        try
        {
            _engine.Execute(code, sourceName);
        }
        catch (Exception ex)
        {
            _log($"Script error in {sourceName}: {ex.Message}");
        }
    }

    /// <summary>Evaluates an expression. Returns null (and logs) on error.</summary>
    public object? Evaluate(string expression)
    {
        try
        {
            if (!_expressionCache.TryGetValue(expression, out var prepared))
            {
                prepared = Engine.PrepareScript(expression);
                _expressionCache[expression] = prepared;
            }

            return FromJs(_engine.Evaluate(prepared));
        }
        catch (Exception ex)
        {
            _log($"Expression error in '{expression}': {ex.Message}");

            return null;
        }
    }

    /// <summary>
    ///     Evaluates an attribute expression with <paramref name="self" />'s members in scope
    ///     (so <c>width="JScript:parent.width-left"</c> sees the element's own <c>left</c>).
    /// </summary>
    public object? EvaluateIn(IScriptable self, string expression)
    {
        // Every live expression of the look comes here on every tick: the simple ones never reach the engine.
        try
        {
            if (!_fast.TryGetValue(expression, out var fast))
                _fast[expression] = fast = FastExpression.TryCompile(expression);

            if (fast is not null)
            {
                var value = fast.Evaluate(this, self);

                if (value is FastExpression.Failure failure)
                {
                    _log($"Expression error in '{Shorten(expression)}': {failure.Message}");

                    return null;
                }

                if (!ReferenceEquals(value, FastExpression.Unsupported))
                    return value;
                _fast[expression] = null; // something in it is the engine's to do
            }
        }
        catch (Exception ex)
        {
            _log($"Expression error in '{Shorten(expression)}': {ex.Message}");

            return null;
        }

        return EvaluateWithEngine(self, expression);
    }

    /// <summary>Whether the expression is still being worked out without the engine (tests and measurements).</summary>
    internal bool IsCompiled(string expression)
    {
        return _fast.GetValueOrDefault(expression) is not null;
    }

    /// <summary><see cref="EvaluateIn" /> by the engine alone: the fallback, and what the compiled form is checked against.</summary>
    internal object? EvaluateWithEngine(IScriptable self, string expression)
    {
        try
        {
            if (!_attributeCache.TryGetValue(expression, out var function))
            {
                try
                {
                    function = _engine.Evaluate(
                        $"(function (__self) {{ with (__self) {{ return (\n{expression}\n); }} }})");
                }
                catch (Exception ex) when (ex.GetType().Name.Contains("Parse", StringComparison.Ordinal) ||
                                           ex.Message.Contains("Unexpected", StringComparison.Ordinal))
                {
                    // Old JScript skins use statements as values ("if(a){1}else{2}"): take the completion value, as eval does.
                    var literal = JsonEncode(expression);
                    function = _engine.Evaluate(
                        $"(function (__self) {{ with (__self) {{ return eval({literal}); }} }})");
                }

                _attributeCache[expression] = function;
            }

            return FromJs(_engine.Invoke(function, JsValue.Undefined, [ToJs(self)]));
        }
        catch (Exception ex)
        {
            _log($"Expression error in '{Shorten(expression)}': {ex.Message}");

            return null;
        }
    }

    /// <summary>
    ///     Runs event handler code with <paramref name="self" />'s members in scope (so <c>value</c>, <c>down</c> … work)
    ///     and the named event arguments (e.g. <c>NewState</c>) defined.
    /// </summary>
    public void RunHandler(IScriptable? self, string code, IReadOnlyList<(string Name, object? Value)> args)
    {
        var key = args.Count == 0 ? code : code + "\u0001" + string.Join(",", args.Select(a => a.Name));

        try
        {
            if (!_handlerCache.TryGetValue(key, out var function))
            {
                var parameters = string.Concat(args.Select(a => ", " + a.Name));
                function = _engine.Evaluate($"(function (__self{parameters}) {{ with (__self) {{\n{code}\n}} }})");
                _handlerCache[key] = function;
            }

            var jsArgs = new JsValue[args.Count + 1];
            jsArgs[0] = self is null ? _emptyScope : ToJs(self);
            for (var i = 0; i < args.Count; i++)
                jsArgs[i + 1] = ToJs(args[i].Value);

            _engine.Invoke(function, JsValue.Undefined, jsArgs);
        }
        catch (Exception ex)
        {
            _log($"Handler error in '{Shorten(code)}': {ex.Message}");
        }
    }

    private JsValue? ReadGlobalValue(string name)
    {
        if (!_names.TryGetValue(name, out var key))
            _names[name] = key = new JsString(name);

        // "Not there" (a ReferenceError, or a let / const that only the engine can see) is for the engine to report.
        return _engine.Global.HasProperty(key) ? _engine.Global.Get(key) : null;
    }

    /// <summary>A global variable of the scripts, as a primitive, a host object or the script value itself.</summary>
    internal bool TryReadGlobal(string name, out object? value)
    {
        value = null;

        if (ReadGlobalValue(name) is not { } js || js.IsUndefined())
            return false;
        if (js.IsNull())
            return true;
        value = js.IsBoolean() ? js.AsBoolean()
            : js.IsNumber() ? js.AsNumber()
            : js.IsString() ? js.AsString()
            : _reverse.TryGetValue(js, out var scriptable) ? scriptable
            : js;

        return true;
    }

    /// <summary>Calls a function the skin's scripts declared. False when there is no such function.</summary>
    internal bool TryCallGlobal(string name, object?[] args, out object? result)
    {
        result = null;

        if (ReadGlobalValue(name) is not Function function)
            return false;
        var values = new JsValue[args.Length];
        for (var i = 0; i < args.Length; i++)
            values[i] = ToJs(args[i]);
        result = FromJs(_engine.Invoke(function, JsValue.Undefined, values));

        return true;
    }

    public JsValue ToJs(object? value)
    {
        switch (value)
        {
            case null:
                return JsValue.Null;
            case JsValue js:
                return js;
            case IScriptable scriptable:
                if (!_proxies.TryGetValue(scriptable, out var proxy))
                {
                    _objects.Add(scriptable);
                    proxy = _engine.Invoke(_wrap, _objects.Count - 1);
                    _proxies[scriptable] = proxy;
                    _reverse[proxy] = scriptable;
                }

                return proxy;
            case string s:
                return new JsString(s);
            case bool b:
                return b ? JsBoolean.True : JsBoolean.False;
            case double d:
                return new JsNumber(d);
            case int i:
                return new JsNumber(i);
            case long l:
                return new JsNumber(l);
            case float f:
                return new JsNumber(f);
            case object?[] array:
            {
                var items = array.Select(ToJs).ToArray();

                return new JsArray(_engine, items);
            }

            default:
                return new JsString(value.ToString() ?? string.Empty);
        }
    }

    public object? FromJs(JsValue value)
    {
        if (value.IsUndefined() || value.IsNull())
            return null;
        if (value.IsBoolean())
            return value.AsBoolean();
        if (value.IsNumber())
            return value.AsNumber();
        if (value.IsString())
            return value.AsString();
        if (_reverse.TryGetValue(value, out var scriptable))
            return scriptable;

        if (value.IsArray())
        {
            var array = value.AsArray();
            var length = (int)array.Length;
            var result = new object?[length];
            for (var i = 0; i < length; i++)
                result[i] = FromJs(array[(uint)i]);

            return result;
        }

        return value.ToString();
    }

    private static string JsonEncode(string text)
    {
        return JsonSerializer.Serialize(text);
    }

    private static string Shorten(string code)
    {
        code = code.Replace('\n', ' ').Replace('\r', ' ').Trim();

        return code.Length > 60 ? code[..60] + "…" : code;
    }

    /// <summary>Stops runaway scripts (infinite loops) while letting modal host calls take as long as they need.</summary>
    private sealed class SuspendableDeadline(TimeSpan limit) : Constraint
    {

        private int _depth;

        private long _pauseStart;

        private long _pausedTicks;

        private long _start = Stopwatch.GetTimestamp();

        public override void Reset()
        {
            if (_depth > 0)
                return; // a nested call during a modal operation must not restart the outer clock
            _start = Stopwatch.GetTimestamp();
            _pausedTicks = 0;
        }

        public override void Check()
        {
            if (_depth > 0)
                return;
            var elapsed = Stopwatch.GetTimestamp() - _start - _pausedTicks;

            if (elapsed > limit.TotalSeconds * Stopwatch.Frequency)
                throw new TimeoutException($"Script ran longer than {limit.TotalSeconds:0} seconds.");
        }

        public IDisposable Suspend()
        {
            if (_depth++ == 0)
                _pauseStart = Stopwatch.GetTimestamp();

            return new Resume(this);
        }

        private sealed class Resume(SuspendableDeadline owner) : IDisposable
        {

            private bool _done;

            public void Dispose()
            {
                if (_done)
                    return;
                _done = true;
                if (--owner._depth == 0)
                    owner._pausedTicks += Stopwatch.GetTimestamp() - owner._pauseStart;
            }

        }

    }

}