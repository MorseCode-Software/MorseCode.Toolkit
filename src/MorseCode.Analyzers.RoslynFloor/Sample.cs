namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     The code that the program compiles with the oldest Roslyn that the
///     package supports.
/// </summary>
/// <remarks>
///     <para>
///         The sample is C# 11, which is the language of Roslyn 4.4. C# 11 has no
///         primary constructor on a class or a struct. Thus, MC0003 has nothing to
///         report here, and the sample shows only that its analyzer reads the types
///         of an older language without an error. The program on Roslyn 4.8 adds a
///         part in C# 12 that MC0003 reports.
///     </para>
///     <para>
///         A line with the comment <c>/* expect: ... */</c> marks the reports
///         that the next line must give, each by its identifier. <c>+fix</c> after
///         an identifier says that the provider of the rule must offer a fix for
///         that report. A report with no mark fails the program, and so does a mark
///         with no report.
///     </para>
///     <para>
///         A mark can also give a position. The comment
///         <c>/* at: MC1007 "text" */</c> marks one report that must start at
///         the first token after the comment. The message of that report must hold
///         the text in quotes. The text is optional, and so is <c>+fix</c> after
///         the identifier. Other marks with a position can come between the mark
///         and the token.
///     </para>
/// </remarks>
internal static class Sample
{
    /// <summary>The start of a comment that marks the reports of the next line.</summary>
    public const string Mark = "/* expect:";

    /// <summary>The source of the sample.</summary>
    public const string Text =
        """
        using System;
        using System.Collections;
        using System.Collections.Generic;
        using System.Linq;
        using System.Runtime.CompilerServices;
        using System.Xml.Linq;

        public record Pair(int First, int Second);

        /* expect: MC0001+fix */
        public record Swapped(int Value) : Pair(Second: Value, First: 1);

        [AttributeUsage(AttributeTargets.All, AllowMultiple = true)]
        public sealed class MarkAttribute : Attribute
        {
            public MarkAttribute(int first, params int[] rest) { }

            public int Extra { get; set; }
        }

        [AttributeUsage(AttributeTargets.All)]
        public sealed class TypedAttribute<T> : Attribute
        {
            public TypedAttribute(int first, int second) { }
        }

        public class Grid
        {
            public int this[int row, int column] { get => row * column; set { } }
        }

        public class Root
        {
            public Root(int first, int second) { }

            /* expect: MC0001+fix */
            public Root() : this(second: 1, first: 2) { }
        }

        public class Leaf : Root
        {
            /* expect: MC0001+fix */
            public Leaf() : base(second: 1, first: 2) { }
        }

        public enum Sides : byte { None, Left }

        public sealed class Fahrenheit { }

        public sealed class Celsius
        {
            public static explicit operator Celsius(Fahrenheit value) => new();
        }

        public struct Point
        {
            public int X;
        }

        public ref struct Window
        {
            public Window(scoped ReadOnlySpan<int> values) => this.Length = values.Length;

            public int Length { get; }
        }

        [InterpolatedStringHandler]
        public readonly struct Text
        {
            public Text(int literalLength, int formattedCount, int level) { }

            public void AppendLiteral(string value) { }

            public void AppendFormatted<T>(T value) { }
        }

        public static class Extensions
        {
            public static int Minus(this string self, int first, int second) => first - second;
        }

        /* expect: MC0001+fix */
        [Mark(rest: new[] { 1 }, first: 2, Extra = 3)]
        /* expect: MC0001+fix */
        [Typed<int>(second: 1, first: 2)]
        public static class Calls
        {
            public static int Three(int a, int b, int c) => a + b + c;

            public static int Rest(int first, params int[] rest) => first + rest.Length;

            public static int Optional(int a = 1, int b = 2, int c = 3) => a + b + c;

            public static void Parts(out int first, out int second) => first = second = 0;

            public static int Counted(int count, int value) => count + value;

            public static void Log([InterpolatedStringHandlerArgument("level")] Text message, int level) { }

            public static int Next() => 0;

            public static int When(int a, bool b) => b ? a : 0;

            public static void NamedArguments(Func<int, int, int> function, Grid grid, Grid? maybeGrid, int x)
            {
                /* expect: MC0001+fix */
                Three(c: 3, b: 2, a: 1);
                Three(a: (x), b: checked(x * 2), c: x!);
                /* expect: MC0001+fix */
                Three(a: 1, c: unchecked(3), b: ((2)));
                /* expect: MC0001+fix */
                Three(c: Next(), b: x, a: 1);
                /* expect: MC0001+fix */
                Rest(rest: 1, first: 2);
                Rest(first: 1, 2, 3);
                /* expect: MC0001+fix */
                Optional(c: 3, a: 1);
                Optional(a: 1, c: 3);
                /* expect: MC0001+fix */
                "text".Minus(second: 1, first: 2);
                /* expect: MC0001+fix */
                function(arg2: 1, arg1: 2);
                /* expect: MC0001+fix */
                _ = new Pair(Second: 1, First: 2);
                /* expect: MC0001+fix */
                Pair pair = new(Second: 1, First: 2);
                /* expect: MC0001+fix */
                grid[column: 2, row: 1] += 1;
                /* expect: MC0001+fix */
                _ = maybeGrid?[column: 2, row: 1];
                /* expect: MC0001+fix */
                _ = new Grid { [column: 2, row: 1] = 3 };
                _ = $"{Three(a: 1, b: 2, c: 3)} {x} {pair}";
                int Local(int a, int b = 2) => a + b;
                /* expect: MC0001+fix */
                Local(b: 1, a: 2);
                /* expect: MC0001+fix */
                Three(
                    c: 3,
                    a: 1,
                    b: 2);
                /* expect: MC0001+fix */
                Three(
                    c: 3, // three
                    b: 2, // two
                    a: 1 // one
                );
                Log(level: 3, message: $"a{x}");
                int count = 0;
                /* expect: MC0001+fix */
                Parts(second: out _, first: out _);
                /* expect: MC0001+fix */
                Counted(value: count++, count: 1);
                int written;
                /* expect: MC0001 */
                Three(c: written = 5, b: 1, a: written);
                int parsed;
                /* expect: MC0001 */
                When(b: int.TryParse("1", out parsed), a: parsed);
                /* expect: MC0001 */
                When(b: int.TryParse("1", out int declared), a: declared);
                Point point;
                /* expect: MC0001 */
                Three(c: point.X = 5, b: 1, a: point.X);
            }

            public static void Casts(
                object obj,
                long big,
                int? maybe,
                int small,
                Fahrenheit hot,
                XElement element,
                ArrayList untyped,
                IEnumerable<object> objects,
                IEnumerable<Fahrenheit> readings,
                IEnumerable<int?> maybes,
                IDictionary entries,
                Sides sides)
            {
                /* expect: MC0002 */
                _ = (string)obj;
                /* expect: MC0002 */
                _ = (int)big;
                /* expect: MC0002 */
                _ = (int)maybe;
                /* expect: MC0002 */
                long wide = (long)small;
                /* expect: MC0002 */
                _ = (Celsius)hot;
                /* expect: MC0002 */
                _ = (string)element;
                /* expect: MC0002 */
                _ = (string?)null;
                /* expect: MC0002 MC0002 */
                _ = (int)Math.Abs(value: (long)obj) + wide;
                /* expect: MC0002 */
                foreach (string text in untyped) { _ = text; }
                /* expect: MC0002 */
                foreach (string text in objects) { _ = text; }
                /* expect: MC0002 */
                foreach (Celsius reading in readings) { _ = reading; }
                /* expect: MC0002 */
                foreach (int number in maybes) { _ = number; }
                /* expect: MC0002 */
                foreach (DictionaryEntry entry in entries) { _ = entry; }
                foreach (var value in objects) { _ = value; }
                /* expect: MC0002 */
                _ = from string text in objects select text;
                /* expect: MC0002 */
                _ = from object value in objects join string text in objects on value equals text select text;
                _ = obj as string;
                _ = obj is int matched ? matched : 0;
                byte narrow = 200;
                /* expect: MC0002 */
                narrow += 100;
                small += 1;
                sides -= Sides.Left;
            }
        }
        """;
}
