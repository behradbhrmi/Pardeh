// ====================================================
// 
// > Solution: Pardeh
// 
// > Project: Pardeh.Skinning
// 
// > FileName: FastExpression.cs
// 
// ====================================================

using System.Globalization;
using Acornima;
using Acornima.Ast;
using Jint.Native;

namespace Pardeh.Skinning.Runtime.Scripting;

/// <summary>
///     An attribute expression compiled to .NET delegates, for the kinds skins mostly write: names and member paths, calls
///     of
///     host methods and of the skin's own functions, <c>Math</c>, operators and <c>?:</c>. A look re-evaluates all of its
///     live
///     expressions on every tick, and through the script engine each one costs about 1.4 KB and a dozen calls back from
///     JavaScript; compiled like this they cost next to nothing.
/// </summary>
/// <remarks>
///     The results must be those of the engine (<c>FastExpressionTests</c> compares them for every expression of every
///     look).
///     So nothing is guessed: syntax that is not listed here does not compile, and a value whose JavaScript behaviour is
///     not
///     reproduced here (see <see cref="Unsupported" />) hands the expression back to the engine for good.
/// </remarks>
internal sealed class FastExpression
{

    /// <summary>JavaScript's <c>undefined</c> while an expression is being worked out (null is JavaScript's null).</summary>
    private static readonly object Undefined = new Marker("undefined");

    /// <summary>The result of something this evaluator does not reproduce: the engine has to do the whole expression.</summary>
    public static readonly object Unsupported = new Marker("unsupported");

    private readonly Node _root;

    private FastExpression(Node root)
    {
        _root = root;
    }

    /// <summary>The value (in the engine's .NET shapes), <see cref="Unsupported" /> or a <see cref="Failure" />.</summary>
    public object? Evaluate(ScriptHost host, IScriptable self)
    {
        var value = _root(host, self);

        if (ReferenceEquals(value, Undefined))
            return null;

        return value is JsValue js ? host.FromJs(js) : value;
    }

    /// <summary>The compiled form, or null when the expression uses something only the engine can do.</summary>
    public static FastExpression? TryCompile(string expression)
    {
        try
        {
            var script = new Parser().ParseScript(expression);

            return script.Body.Count == 1 && CompileStatement(script.Body[0]) is { } root
                ? new FastExpression(root)
                : null;
        }
        catch (ParseErrorException)
        {
            return null; // statements used as a value, which old JScript allows
        }
    }

    private static bool Stops(object? value)
    {
        return ReferenceEquals(value, Unsupported) || value is Failure;
    }

    /// <summary>
    ///     The value a statement completes with. Old JScript skins use one as a value ("if(a){1}else{2}"); only a single
    ///     expression per branch is taken here.
    /// </summary>
    private static Node? CompileStatement(Statement? statement)
    {
        switch (statement)
        {
            case ExpressionStatement expression:
                return Compile(expression.Expression);
            case BlockStatement block:
                return block.Body.Count == 1 ? CompileStatement(block.Body[0]) : null;
            case IfStatement branch:
            {
                if (Compile(branch.Test) is not { } test || CompileStatement(branch.Consequent) is not { } yes)
                    return null;
                var no = branch.Alternate is null ? (_, _) => Undefined : CompileStatement(branch.Alternate);

                if (no is null)
                    return null;

                return (host, self) =>
                {
                    var value = test(host, self);

                    if (Stops(value))
                        return value;

                    return Truthy(value) ? yes(host, self) : no(host, self);
                };
            }

            default:
                return null;
        }
    }

    private static Node? Compile(Expression expression)
    {
        switch (expression)
        {
            case Literal literal:
            {
                var value = literal.Value switch
                {
                    null when literal.Raw == "null" => null,
                    bool b => b,
                    string s => s,
                    double d => d,
                    int i => (double)i,
                    long l => (double)l,
                    _ => Unsupported
                };

                return ReferenceEquals(value, Unsupported) ? null : (_, _) => value;
            }

            case Identifier identifier:
            {
                var name = identifier.Name;

                if (name == "undefined")
                    return (_, _) => Undefined;
                if (name is "arguments" or "this" or "__self")
                    return null;

                return (host, self) => self.GetMemberKind(name) switch
                {
                    // The element's own members come first, as in the engine's "with" scope.
                    MemberKind.Property => Normalize(self.GetMember(name)),
                    MemberKind.Method => Unsupported,
                    _ => host.TryReadGlobal(name, out var global) ? global : Unsupported
                };
            }

            case MemberExpression { Computed: false, Optional: false, Property: Identifier property } member:
            {
                if (Compile(member.Object) is not { } target)
                    return null;
                var name = property.Name;

                return (host, self) =>
                {
                    var value = target(host, self);

                    return Stops(value) ? value : ReadMember(value, name);
                };
            }

            case CallExpression { Optional: false } call:
                return CompileCall(call);

            case NonLogicalBinaryExpression binary:
                return CompileBinary(binary);

            case LogicalExpression logical:
            {
                if (Compile(logical.Left) is not { } left || Compile(logical.Right) is not { } right)
                    return null;
                var and = logical.Operator == Operator.LogicalAnd;

                if (!and && logical.Operator != Operator.LogicalOr)
                    return null;

                // The value of the operand that decided, not a boolean.
                return (host, self) =>
                {
                    var first = left(host, self);

                    if (Stops(first))
                        return first;

                    return Truthy(first) == and ? right(host, self) : first;
                };
            }

            case UnaryExpression unary and not UpdateExpression:
            {
                if (Compile(unary.Argument) is not { } argument)
                    return null;

                switch (unary.Operator)
                {
                    case Operator.LogicalNot:
                        return (host, self) =>
                        {
                            var value = argument(host, self);

                            return Stops(value) ? value : !Truthy(value);
                        };
                    case Operator.UnaryNegation:
                    case Operator.UnaryPlus:
                        var sign = unary.Operator == Operator.UnaryNegation ? -1d : 1d;

                        return (host, self) =>
                        {
                            var value = argument(host, self);

                            if (Stops(value))
                                return value;

                            return ToNumber(value) is { } number ? sign * number : Unsupported;
                        };
                    default:
                        return null;
                }
            }

            case ConditionalExpression conditional:
            {
                if (Compile(conditional.Test) is not { } test || Compile(conditional.Consequent) is not { } yes
                                                              || Compile(conditional.Alternate) is not { } no)
                    return null;

                return (host, self) =>
                {
                    var value = test(host, self);

                    if (Stops(value))
                        return value;

                    return Truthy(value) ? yes(host, self) : no(host, self);
                };
            }

            default:
                return null;
        }
    }

    private static Node? CompileCall(CallExpression call)
    {
        var arguments = new Node[call.Arguments.Count];

        for (var i = 0; i < arguments.Length; i++)
        {
            if (Compile(call.Arguments[i]) is not { } compiled)
                return null;
            arguments[i] = compiled;
        }

        // The values in the shapes host methods take (what FromJs gives), or the value that stops the call.
        object? Gather(ScriptHost host, IScriptable self, out object?[] values)
        {
            values = arguments.Length == 0 ? [] : new object?[arguments.Length];

            for (var i = 0; i < arguments.Length; i++)
            {
                var value = arguments[i](host, self);

                if (Stops(value))
                    return value;
                if (value is JsValue)
                    return Unsupported;
                values[i] = ReferenceEquals(value, Undefined) ? null : value;
            }

            return null;
        }

        if (call.Callee is MemberExpression
            {
                Computed: false, Optional: false, Object: Identifier { Name: "Math" }, Property: Identifier mathName
            })
        {
            Func<double[], double>? math = mathName.Name switch
            {
                "max" => v => v.Length == 0 ? double.NegativeInfinity : v.Aggregate(Math.Max),
                "min" => v => v.Length == 0 ? double.PositiveInfinity : v.Aggregate(Math.Min),
                "round" => v => v.Length == 0 ? double.NaN : Math.Floor(v[0] + 0.5), // JavaScript rounds .5 upwards
                "floor" => v => v.Length == 0 ? double.NaN : Math.Floor(v[0]),
                "ceil" => v => v.Length == 0 ? double.NaN : Math.Ceiling(v[0]),
                "abs" => v => v.Length == 0 ? double.NaN : Math.Abs(v[0]),
                _ => null
            };

            if (math is null)
                return null;

            return (host, self) =>
            {
                if (self.GetMemberKind("Math") != MemberKind.None)
                    return Unsupported;
                if (Gather(host, self, out var values) is { } stop)
                    return stop;
                var numbers = new double[values.Length];

                for (var i = 0; i < values.Length; i++)
                {
                    if (ToNumber(values[i]) is not { } number)
                        return Unsupported;
                    numbers[i] = number;
                }

                return math(numbers);
            };
        }

        if (call.Callee is MemberExpression { Computed: false, Optional: false, Property: Identifier method } member)
        {
            if (Compile(member.Object) is not { } target)
                return null;
            var name = method.Name;

            return (host, self) =>
            {
                var owner = target(host, self);

                if (Stops(owner))
                    return owner;
                if (owner is not IScriptable scriptable)
                    return owner is null || ReferenceEquals(owner, Undefined) ? Missing(name, owner) : Unsupported;
                if (scriptable.GetMemberKind(name) != MemberKind.Method)
                    return Unsupported;

                return Gather(host, self, out var values) is { } stop
                    ? stop
                    : Normalize(scriptable.InvokeMember(name, values));
            };
        }

        if (call.Callee is Identifier function)
        {
            var name = function.Name;

            return (host, self) =>
            {
                var kind = self.GetMemberKind(name);

                if (kind == MemberKind.Property)
                    return Unsupported;
                if (Gather(host, self, out var values) is { } stop)
                    return stop;

                return kind == MemberKind.Method
                    ? Normalize(self.InvokeMember(name, values))
                    : host.TryCallGlobal(name, values, out var result)
                        ? result
                        : Unsupported;
            };
        }

        return null;
    }

    private static Failure Missing(string member, object? owner)
    {
        return new Failure($"Cannot read properties of {(owner is null ? "null" : "undefined")} (reading '{member}')");
    }

    private static object? ReadMember(object? owner, string name)
    {
        return owner switch
        {
            IScriptable scriptable => scriptable.GetMemberKind(name) switch
            {
                MemberKind.Property => Normalize(scriptable.GetMember(name)),
                MemberKind.None => Undefined,
                _ => Unsupported
            },
            null => Missing(name, owner),
            _ when ReferenceEquals(owner, Undefined) => Missing(name, owner),
            string text when name == "length" => (double)text.Length,
            _ => Unsupported
        };
    }

    /// <summary>A host value in the shape it would have after a round trip through the engine.</summary>
    private static object? Normalize(object? value)
    {
        return value switch
        {
            null or bool or double or string or IScriptable or JsValue or object?[] => value,
            int i => (double)i,
            long l => (double)l,
            float f => (double)f,
            _ => value.ToString() ?? string.Empty
        };
    }

    private static bool Truthy(object? value)
    {
        return value switch
        {
            null => false,
            bool b => b,
            double d => d != 0 && !double.IsNaN(d),
            string s => s.Length > 0,
            _ => !ReferenceEquals(value, Undefined)
        };
    }

    /// <summary>JavaScript's ToNumber for the values handled here; null when the engine has to do it.</summary>
    private static double? ToNumber(object? value)
    {
        switch (value)
        {
            case double d:
                return d;
            case bool b:
                return b ? 1 : 0;
            case null:
                return 0;
            case string s:
                var text = s.Trim();

                if (text.Length == 0)
                    return 0;

                // Plain decimal numbers only: hexadecimal and "Infinity" are left to the engine.
                foreach (var c in text)
                    if (!char.IsAsciiDigit(c) && c is not ('.' or '-' or '+' or 'e' or 'E'))
                        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                               text.Contains("Infinity", StringComparison.Ordinal)
                            ? null
                            : double.NaN;

                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : double.NaN;
            default:
                return ReferenceEquals(value, Undefined) ? double.NaN : null;
        }
    }

    /// <summary>JavaScript's ToString for primitives; null when the engine has to do it (an object).</summary>
    private static string? ToText(object? value)
    {
        return value switch
        {
            string s => s,
            bool b => b ? "true" : "false",
            // Whole numbers format the same in both; the engine formats the others, whose rules differ.
            double d when d == Math.Floor(d) && Math.Abs(d) < 1e15 => ((long)d).ToString(CultureInfo.InvariantCulture),
            double d => new JsNumber(d).ToString(),
            null => "null",
            _ => ReferenceEquals(value, Undefined) ? "undefined" : null
        };
    }

    private static bool IsPrimitive(object? value)
    {
        return value is null or bool or double or string || ReferenceEquals(value, Undefined);
    }

    private static Node? CompileBinary(NonLogicalBinaryExpression binary)
    {
        if (Compile(binary.Left) is not { } left || Compile(binary.Right) is not { } right)
            return null;

        Func<object?, object?, object?>? apply = binary.Operator switch
        {
            Operator.Addition => Add,
            Operator.Subtraction => (a, b) => Arithmetic(a, b, static (x, y) => x - y),
            Operator.Multiplication => (a, b) => Arithmetic(a, b, static (x, y) => x * y),
            Operator.Division => (a, b) => Arithmetic(a, b, static (x, y) => x / y),
            Operator.Remainder => (a, b) => Arithmetic(a, b, static (x, y) => x % y),
            Operator.LessThan => (a, b) => Compare(a, b, static order => order < 0),
            Operator.GreaterThan => (a, b) => Compare(a, b, static order => order > 0),
            Operator.LessThanOrEqual => (a, b) => Compare(a, b, static order => order <= 0),
            Operator.GreaterThanOrEqual => (a, b) => Compare(a, b, static order => order >= 0),
            Operator.Equality => (a, b) => LooseEquals(a, b),
            Operator.Inequality => (a, b) => LooseEquals(a, b) is bool equal ? !equal : Unsupported,
            Operator.StrictEquality => (a, b) => StrictEquals(a, b),
            Operator.StrictInequality => (a, b) => StrictEquals(a, b) is bool equal ? !equal : Unsupported,
            _ => null
        };

        if (apply is null)
            return null;

        return (host, self) =>
        {
            var a = left(host, self);

            if (Stops(a))
                return a;
            var b = right(host, self);

            return Stops(b) ? b : apply(a, b);
        };
    }

    private static object? Add(object? a, object? b)
    {
        if (!IsPrimitive(a) || !IsPrimitive(b))
            return Unsupported;
        if (a is string || b is string)
            return ToText(a) is { } first && ToText(b) is { } second ? first + second : Unsupported;

        return Arithmetic(a, b, static (x, y) => x + y);
    }

    private static object? Arithmetic(object? a, object? b, Func<double, double, double> operation)
    {
        return ToNumber(a) is { } x && ToNumber(b) is { } y ? operation(x, y) : Unsupported;
    }

    private static object? Compare(object? a, object? b, Func<int, bool> test)
    {
        if (a is string first && b is string second)
            return test(Math.Sign(string.CompareOrdinal(first, second)));
        if (ToNumber(a) is not { } x || ToNumber(b) is not { } y)
            return Unsupported;

        return !double.IsNaN(x) && !double.IsNaN(y) && test(x.CompareTo(y));
    }

    private static object? StrictEquals(object? a, object? b)
    {
        return (a, b) switch
        {
            (null, null) => true,
            (bool x, bool y) => x == y,
            (double x, double y) => x == y,
            (string x, string y) => string.Equals(x, y, StringComparison.Ordinal),
            (IScriptable x, IScriptable y) => ReferenceEquals(x, y),
            _ when a is JsValue or object?[] || b is JsValue or object?[] => Unsupported,
            _ => ReferenceEquals(a, Undefined) && ReferenceEquals(b, Undefined)
        };
    }

    private static object? LooseEquals(object? a, object? b)
    {
        var aNothing = a is null || ReferenceEquals(a, Undefined);
        var bNothing = b is null || ReferenceEquals(b, Undefined);

        if (aNothing || bNothing)
            return a is JsValue || b is JsValue ? Unsupported : aNothing && bNothing;
        if (a!.GetType() == b!.GetType() || (a is IScriptable && b is IScriptable))
            return StrictEquals(a, b);
        if (!IsPrimitive(a) || !IsPrimitive(b))
            return Unsupported;

        return ToNumber(a) is { } x && ToNumber(b) is { } y ? x == y : Unsupported;
    }

    private sealed class Marker(string name)
    {

        public override string ToString()
        {
            return name;
        }

    }

    /// <summary>A TypeError, such as reading a member of null. It travels up as a value: throwing on every tick would be dear.</summary>
    public sealed record Failure(string Message);

    private delegate object? Node(ScriptHost host, IScriptable self);

}