namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     The part of the sample in C# 12, which Roslyn 4.4 cannot compile.
/// </summary>
/// <remarks>
///     The part has primary constructors on classes and structs, which MC0003
///     reports. It has a type that a different assembly can call and a type that
///     it cannot. Thus, the fix of MC0003 runs with each of its two keys. The
///     marks are those of <see cref="Sample" />.
/// </remarks>
internal static class SampleCSharp12
{
    /// <summary>The source of the part.</summary>
    public const string Text =
        """
        /* expect: MC0003+fix */
        internal sealed class Account(int balance)
        {
            public int Balance { get; } = balance;
        }

        /* expect: MC0003+fix */
        public sealed class Ledger(int total)
        {
            public int Total { get; } = total;
        }

        /* expect: MC0003+fix MC0003+fix */
        internal readonly struct Interval(int start, int end)
        {
            public int Length { get; } = end - start;
        }

        /* expect: MC0003 */
        internal sealed class Counter(int start)
        {
            public int Next() => start + 1;
        }

        /* expect: MC0003+fix */
        internal readonly ref struct Measure(ReadOnlySpan<int> values)
        {
            public int Length { get; } = values.Length;
        }

        /* expect: MC0003+fix */
        internal readonly partial struct Slice(ReadOnlySpan<int> values)
        {
            public int Length { get; } = values.Length;
        }

        internal ref partial struct Slice
        {
        }

        internal static class Slices
        {
            public static Slice Make(ReadOnlySpan<int> values) => new(values: values);
        }

        internal sealed class Kept(in int level, params int[] rest)
        {
            public int Sum { get; } = level + rest.Length;
        }

        [AttributeUsage(AttributeTargets.All)]
        internal sealed class LevelAttribute(int level) : Attribute
        {
            public int Level { get; } = level;
        }
        """;
}
