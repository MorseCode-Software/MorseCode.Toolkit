using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CodeFixes;
using MorseCode.Analyzers.CodeFixes;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Analyzers.Tests;

/// <summary>
///     Applies <see cref="NamedArgumentOrderCodeFixProvider" /> to what
///     <see cref="NamedArgumentOrderAnalyzer" /> reports.
/// </summary>
internal sealed class NamedArgumentOrderCodeFixTests
{
    private const string InOrder = "Put the arguments in the order of the parameters";

    private const string InOrderAndChangesEvaluation =
        "Put the arguments in the order of the parameters, which changes the order in which they run";

    private const string KeepsEvaluationKey = "MC0001";

    private const string ChangesEvaluationKey = "MC0001.ChangesEvaluationOrder";

    // The declarations that the samples call. Each sample is the body of Sample.Run, after them.
    private const string Declarations =
        """
        using System;
        using System.Collections.Generic;

        public static class Calls
        {
            public static int Pair(int a, int b) => a - b;

            public static int Three(int a, int b, int c) => a + b + c;

            public static int Rest(int first, params int[] rest) => first + rest.Length;

            public static int Next() => 0;

            public static int Use(int a, Func<int> b) => a + b();

            public static int Store(int a, out int b)
            {
                b = a;
                return a;
            }

            public static int Both(out int a, out int b) => a = b = 1;

            public static int When(int a, bool b) => b ? a : 0;

            public static int Bump(ref int a) => a++;

            public static int Configure(object options, int b) => options.GetHashCode() + b;
        }

        public record Shape(int X)
        {
            public int Size { get; init; }
        }

        public sealed class Options
        {
            public int Rows { get; set; }

            public Grid Inner { get; } = new();
        }

        public static class First
        {
            public const int Limit = 3;

            public static readonly int Value;

            public static readonly Grid Shared = new();

            static First() => Value = Calls.Next();
        }

        public static class Second
        {
            public static readonly int Value;

            static Second() => Value = Calls.Next();
        }

        public static class Plain
        {
            public static readonly int Value = 4;
        }

        public sealed class Grid
        {
            public int Rows = 2;

            public int this[int row, int column] => row * column;

            public int Size() => this.Rows;
        }

        public struct Point
        {
            public int X;

            public int Y;

            public Depth Inner;

            public Grid Owner;
        }

        public struct Depth
        {
            public int Z;
        }

        public class Base(int a, int b)
        {
            public int Sum { get; } = a + b;
        }

        [AttributeUsage(AttributeTargets.All)]
        public sealed class MarkAttribute(int a, int b) : Attribute
        {
            public int A { get; } = a;

            public int B { get; } = b;

            public int Extra { get; set; }
        }

        public static class Sample
        {
            public static int Field;

            public static void Run(int x, Grid grid)
            {
                int result;

        """;

    private const string End =
        """
            }
        }
        """;

    // The declarations for the samples with an await. Each parameter a takes its argument in a different way.
    private const string AwaitDeclarations =
        """
        using System;
        using System.Collections.Generic;
        using System.Runtime.CompilerServices;
        using System.Threading.Tasks;

        public struct Pack
        {
            public int X;

            public int[] Items;

            public Core Core;

            public Cells Cells;

            public int Size => X;
        }

        public struct Core { public int X; }

        [InlineArray(2)]
        public struct Cells { private int first; }

        public ref struct View
        {
            public int X;

            public int? Maybe;

            public bool Flag;

            public string Name;

            public nint Address;

            public (int First, int Second) Pair;

            public Pack Inner;

            public ref int Place;

            public static int Count;
        }

        public sealed class Box
        {
            public int V;

            public Pack Inner;

            public ref int this[int index] => ref V;

            public ref int Item0 => ref V;
        }

        public static class Take
        {
            public static int Span(Span<int> a, int b) => a.Length + b;

            public static int Text(ReadOnlySpan<char> a, int b) => a.Length + b;

            public static int Any<T>(T a, int b) where T : allows ref struct => b;

            public static int Write(ref DefaultInterpolatedStringHandler a, int b) => b;

            public static int Middle(int c, Span<int> a, int b) => a.Length + b + c;

            public static int Value(int a, int b) => a + b;

            public static int Ref(ref int a, int b) => a + b;

            public static int In(in int a, int b) => a + b;

            public static int InText(in string a, int b) => a.Length + b;

            public static int InAny<T>(in T a, int b) => b;

            public static int Out(out int a, int b) => a = b;

            public static int OutSpan(out Span<int> a, int b) { a = default; return b; }

            public static ref int Get(Box box) => ref box.V;

            public static ref Pack GetPack(Box box) => ref box.Inner;

            public static View NewView() => default;

            public static T New<T>() where T : allows ref struct => default!;

            public static int Late(Func<Task<int>> run) => run().Result;
        }

        public static class Sample
        {
            private static int field;

            public static async Task<int> Run<T, TRef>(
                Box box,
                int[] d,
                int n,
                string text,
                bool q,
                Pack[] packs,
                string[] texts,
                List<Pack> list)
                where TRef : allows ref struct
            {
                await Task.Yield();
                int result = Take.CALL;
                return result + field;
            }
        }
        """;

    // Arguments with no effect: constants, a parameter, and a field. A positional argument keeps its position,
    // and the values of a params array keep their order. Each fix keeps the evaluation, and its title says
    // only that it puts the arguments in order.
    [Test]
    public async Task ArgumentsWithNoEffectArePutInOrder()
    {
        const string body =
            """
                    result = Calls.Pair(b: 2, a: 1);
                    result = Calls.Pair(b: x, a: Field);
                    result = Calls.Three(1, c: 3, b: 2);
                    result = Calls.Rest(rest: [2, 3], first: 1);
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(expected: [InOrder, InOrder, InOrder, InOrder], ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Key ?? string.Empty))
            .IsEquivalentTo(
                expected: [KeepsEvaluationKey, KeepsEvaluationKey, KeepsEvaluationKey, KeepsEvaluationKey],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    Source(body: body.Replace(oldValue: "Pair(b: 2, a: 1)", newValue: "Pair(a: 1, b: 2)")),
                    Source(body: body.Replace(oldValue: "Pair(b: x, a: Field)", newValue: "Pair(a: Field, b: x)")),
                    Source(body: body.Replace(oldValue: "Three(1, c: 3, b: 2)", newValue: "Three(1, b: 2, c: 3)")),
                    Source(
                        body: body.Replace(
                            oldValue: "Rest(rest: [2, 3], first: 1)",
                            newValue: "Rest(first: 1, rest: [2, 3])"))
                ],
                ordering: CollectionOrdering.Matching);
    }

    // An argument in a wrapper keeps its wrapper, and goes to the position of its parameter. A call in order
    // with such an argument gets no fix. Before, the analyzer gave the wrapped argument the last parameter.
    // Thus, the fix moved a call in order out of order, or put a positional argument after a named one, which
    // does not compile.
    [Test]
    public async Task AnArgumentInsideAWrapperGoesToThePositionOfItsParameter()
    {
        const string body =
            """
                    result = Calls.Three(b: 2, a: (x), c: 3);
                    result = Calls.Three(1, c: checked(3 * 1), b: (2));
                    result = Calls.Three(a: (x), b: 2, c: 3);
                    result = Calls.Three((x), b: 2, c: 3);
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    Source(body: body.Replace(oldValue: "Three(b: 2, a: (x), c: 3)", newValue: "Three(a: (x), b: 2, c: 3)")),
                    Source(
                        body: body.Replace(
                            oldValue: "Three(1, c: checked(3 * 1), b: (2))",
                            newValue: "Three(1, b: (2), c: checked(3 * 1))"))
                ],
                ordering: CollectionOrdering.Matching);
    }

    // One argument with an effect with only constants keeps the evaluation, because a constant cannot see the
    // effect. An effect with a read of a variable, or two effects, can change what runs first, and the title
    // says so, with a different key.
    [Test]
    public async Task TheTitleSaysWhenTheOrderOfEvaluationChanges()
    {
        const string body =
            """
                    result = Calls.Pair(b: Calls.Next(), a: 1);
                    result = Calls.Pair(b: Calls.Next(), a: x);
                    result = Calls.Pair(b: Calls.Next(), a: Calls.Next());
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(
                expected: [InOrder, InOrderAndChangesEvaluation, InOrderAndChangesEvaluation],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Key ?? string.Empty))
            .IsEquivalentTo(
                expected: [KeepsEvaluationKey, ChangesEvaluationKey, ChangesEvaluationKey],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    Source(
                        body: body.Replace(
                            oldValue: "Pair(b: Calls.Next(), a: 1)",
                            newValue: "Pair(a: 1, b: Calls.Next())")),
                    Source(
                        body: body.Replace(
                            oldValue: "Pair(b: Calls.Next(), a: x)",
                            newValue: "Pair(a: x, b: Calls.Next())")),
                    Source(
                        body: body.Replace(
                            oldValue: "Pair(b: Calls.Next(), a: Calls.Next())",
                            newValue: "Pair(a: Calls.Next(), b: Calls.Next())"))
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The other kinds of call that the rule reads: an indexer, a new, and the base type of a primary
    // constructor. An indexer in an object initializer is also one. An attribute keeps the assignments of its
    // properties after its constructor arguments.
    [Test]
    public async Task EachKindOfArgumentListIsFixed()
    {
        const string extra =
            """

            public sealed class Derived() : Base(b: 2, a: 1);

            [Mark(b: 2, a: 1, Extra = 3)]
            public sealed class Marked;

            public sealed class Board
            {
                public int this[int row, int column] { get => row * column; set { } }

                public static Board Make() => new() { [column: 2, row: 1] = 3 };
            }
            """;

        const string source =
            Declarations
            + """
                      result = grid[column: 2, row: 1];
                      result = new Base(b: 2, a: 1).Sum;
              """
            + "\n"
            + End
            + extra;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: source)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    source.Replace(oldValue: "grid[column: 2, row: 1]", newValue: "grid[row: 1, column: 2]"),
                    source.Replace(oldValue: "new Base(b: 2, a: 1)", newValue: "new Base(a: 1, b: 2)"),
                    source.Replace(oldValue: "Base(b: 2, a: 1);", newValue: "Base(a: 1, b: 2);"),
                    source.Replace(
                        oldValue: "[Mark(b: 2, a: 1, Extra = 3)]",
                        newValue: "[Mark(a: 1, b: 2, Extra = 3)]"),
                    source.Replace(oldValue: "[column: 2, row: 1] = 3", newValue: "[row: 1, column: 2] = 3")
                ],
                ordering: CollectionOrdering.Matching);
    }

    // An argument list on more than one line keeps the line of each position, thus the result has the layout of
    // the source.
    [Test]
    public async Task TheLayoutOfTheListStays()
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(
                    body: """
                                  result = Calls.Three(
                                      c: 3,
                                      a: 1,
                                      b: 2);
                          """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => Changed(result: offer.Result)))
            .IsEquivalentTo(
                expected: ["result = Calls.Three(\n            a: 1,\n            b: 2,\n            c: 3);"],
                ordering: CollectionOrdering.Matching);
    }

    // A directive between two arguments guards the argument at its position. Before, the fix moved the arguments
    // and left the directive. Thus, the directive guarded a different argument. The provider offers no fix for
    // such a list. The second call has no directive, and gets its fix. The analyzer reports the two calls.
    [Test]
    public async Task NoFixIsOfferedWhereADirectiveIsBetweenTheArguments()
    {
        const string body =
            """
                    result = Calls.Pair(
            #if !NOT_DEFINED
                        b: 2,
            #endif
                        a: 1);
                    result = Calls.Pair(b: 2, a: 1);
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected: [Source(body: body.Replace(oldValue: "Pair(b: 2, a: 1)", newValue: "Pair(a: 1, b: 2)"))],
                ordering: CollectionOrdering.Matching);
    }

    // A comment goes with its argument, and the whitespace stays at its position. That is so for a comment in the
    // argument, for a comment on the line above it, and for a comment after its comma. Before, each comment
    // stayed at its position and then described a different argument. A comment to the end of the line cannot
    // go before a closing parenthesis on the same line. Thus, the provider offers no fix for the third call.
    [Test]
    public async Task CommentsMoveWithTheirArguments()
    {
        const string body =
            """
                    result = Calls.Pair(b: 2 /* second */, a: 1 /* first */);
                    result = Calls.Three(
                        // the third
                        c: 3, // three
                        a: 1, // one
                        b: 2
                    );
                    result = Calls.Pair(
                        b: 2, // two
                        a: 1);
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    Source(
                        body: body.Replace(
                            oldValue: "Pair(b: 2 /* second */, a: 1 /* first */)",
                            newValue: "Pair(a: 1 /* first */, b: 2 /* second */)")),
                    Source(
                        body: body.Replace(
                            oldValue: """
                                      Three(
                                                  // the third
                                                  c: 3, // three
                                                  a: 1, // one
                                                  b: 2
                                              );
                                      """,
                            newValue: """
                                      Three(
                                                  a: 1, // one
                                                  b: 2,
                                                  // the third
                                                  c: 3 // three
                                              );
                                      """))
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The last argument has a comment to the end of its line, and its new position has a comma. Directly after
    // the argument, the comment contains the comma. Thus, the comment goes after the comma, and stays on the
    // line of its argument. Before, the provider offered no fix for a list with such a comment on each line.
    [Test]
    [Arguments(
        "result = Calls.Three(\n    c: 3, // three\n    b: 2, // two\n    a: 1 // one\n);",
        "result = Calls.Three(\n    a: 1, // one\n    b: 2, // two\n    c: 3 // three\n);")]
    [Arguments(
        "result = Calls.Three(\n    a: 1, // one\n    c: 3, // three\n    b: 2 // two\n);",
        "result = Calls.Three(\n    a: 1, // one\n    b: 2, // two\n    c: 3 // three\n);")]
    [Arguments(
        "result = Calls.Pair(\n    b: 2, /* comma */ // two\n    a: 1 /* first */ // one\n);",
        "result = Calls.Pair(\n    a: 1 /* first */, // one\n    b: 2 /* comma */ // two\n);")]
    [Arguments(
        "result = Calls.Pair(\n    b: 2,\n    a: 1 // one\n);",
        "result = Calls.Pair(\n    a: 1, // one\n    b: 2\n);")]
    public async Task ACommentToTheEndOfALineGoesAfterTheCommaOfItsNewPosition(string statement, string expected)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: InRun(statement: statement)).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(expected: [InOrder], ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => Changed(result: offer.Result)))
            .IsEquivalentTo(
                expected: [InRun(statement: expected).Trim()],
                ordering: CollectionOrdering.Matching);
    }

    // The comment goes after a comma only when the line ends after that comma. In the first two samples, the
    // new position of the comment of c is before the closing parenthesis on the same line. In the next two, the
    // comma of the new position has an argument after it on its line, and the comment then contains that
    // argument. In the last, the comma of the argument has such a comment of its own, and the two become one
    // comment. The provider offers no fix for each of them.
    [Test]
    [Arguments("result = Calls.Three(\n    c: 3, // three\n    b: 2, // two\n    a: 1 /* one */);")]
    [Arguments("result = Calls.Three(\n    c: 3, // three\n    b: 2, // two\n    a: 1);")]
    [Arguments("result = Calls.Three(c: 3, b: 2, a: 1 // one\n);")]
    [Arguments("result = Calls.Pair(\n    b: 2, a: 1 // one\n);")]
    [Arguments("result = Calls.Three(\n    c: 3,\n    a: 1 // one\n    , // comma\n    b: 2);")]
    public async Task NoFixIsOfferedWhereACommentToTheEndOfALineWouldHaveNoLineBreak(string statement)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: InRun(statement: statement)).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // A fix of all reports also moves each such comment after its comma. It leaves the third call, where the
    // new position of a comment is before the closing parenthesis on the same line.
    [Test]
    public async Task AFixOfAllReportsPutsEachCommentToTheEndOfALineAfterItsComma()
    {
        const string first = "result = Calls.Three(\n    c: 3, // three\n    b: 2, // two\n    a: 1 // one\n);";
        const string second = "result = Calls.Pair(\n    b: Calls.Pair(b: 4, a: 3), // inner\n    a: 1 // one\n);";
        const string third = "result = Calls.Three(\n    c: 3, // three\n    b: 2, // two\n    a: 1 /* one */);";

        string result =
            await CodeFixHarness.FixAll(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: Source(body: InRun(statement: first + "\n" + second + "\n" + third)),
                    equivalenceKey: KeepsEvaluationKey)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Changed(result: result))
            .IsEqualTo(
                expected: InRun(
                        statement:
                        "result = Calls.Three(\n    a: 1, // one\n    b: 2, // two\n    c: 3 // three\n);\n"
                        + "result = Calls.Pair(\n    a: 1, // one\n    b: Calls.Pair(a: 3, b: 4) // inner\n);\n"
                        + third)
                    .Trim());
    }

    // A cast that can throw, such as an unbox, is an effect. With a second effect, the new order can change which
    // exception the call throws, thus the title says that the order of evaluation changes. Before, the fix read
    // the cast as its operand, which is a constant here, and kept the title that says it does not.
    [Test]
    public async Task ACastThatCanThrowIsAnEffect()
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: """        result = Calls.Pair(b: Calls.Next(), a: (int)(object)"text");""")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(expected: [InOrderAndChangesEvaluation], ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Key ?? string.Empty))
            .IsEquivalentTo(expected: [ChangesEvaluationKey], ordering: CollectionOrdering.Matching);
    }

    // A delegate from a method of an instance throws ArgumentException when the instance is null, and a field read
    // through that instance throws NullReferenceException. Thus, the new order can change the type of the exception.
    // The delegate is an effect, with a method group, with new, and with a cast. A delegate from a static method,
    // or from a method of a value, cannot throw. Two field reads can only throw NullReferenceException in each order,
    // thus they keep the title that says the order stays. Before, the fix read a delegate with new or with a cast as
    // a read, and kept that title. It read each method group as an effect, also a static method and a value.
    [Test]
    public async Task ADelegateFromAMethodOfAnInstanceIsAnEffect()
    {
        const string body =
            """
                    result = Calls.Use(b: grid.Size, a: grid.Rows);
                    result = Calls.Use(b: new Func<int>(grid.Size), a: grid.Rows);
                    result = Calls.Use(b: (Func<int>)grid.Size, a: grid.Rows);
                    result = Calls.Use(b: Calls.Next, a: grid.Rows);
                    result = Calls.Use(b: x.GetHashCode, a: grid.Rows);
                    result = Calls.Pair(b: grid.Rows, a: grid.Rows);
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(
                expected:
                [
                    InOrderAndChangesEvaluation, InOrderAndChangesEvaluation, InOrderAndChangesEvaluation, InOrder,
                    InOrder, InOrder
                ],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Key ?? string.Empty))
            .IsEquivalentTo(
                expected:
                [
                    ChangesEvaluationKey, ChangesEvaluationKey, ChangesEvaluationKey, KeepsEvaluationKey,
                    KeepsEvaluationKey, KeepsEvaluationKey
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The first read of a static field runs the static constructor of its type. Thus, that read is an effect, also
    // through a field of the value. With a second effect or a read, the title says that the order changes. Before,
    // it said only that the fix puts the arguments in order. A constant does not run the static constructor. A type
    // that has only initializers sets no time for them, thus a read of its field stays a read.
    [Test]
    [Arguments("Pair(b: Second.Value, a: First.Value)", InOrderAndChangesEvaluation)]
    [Arguments("Pair(b: Second.Value, a: x)", InOrderAndChangesEvaluation)]
    [Arguments("Pair(b: First.Shared.Rows, a: x)", InOrderAndChangesEvaluation)]
    [Arguments("Pair(b: Second.Value, a: First.Limit)", InOrder)]
    [Arguments("Pair(b: First.Limit, a: x)", InOrder)]
    [Arguments("Pair(b: Plain.Value, a: x)", InOrder)]
    public async Task AReadOfAStaticFieldIsAnEffectWhenItsTypeHasAStaticConstructor(string call, string title)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: $"        result = Calls.{call};").ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(expected: [title], ordering: CollectionOrdering.Matching);
    }

    // The static constructor of a type has started before code of that type runs. Thus, a read of its static field
    // there is only a read, also in a lambda and in a local function. The code of a nested type and of a derived type
    // can run before it. The same generic type with a different type argument has its own static constructor. In each
    // of those, the read stays an effect. The code of an interface can also run before its static constructor.
    [Test]
    [Arguments("class Q { static int f; static int g; static Q() { f = 1; g = 2; } static int R() => CALL; }", InOrder)]
    [Arguments("struct Q { static int f; static int g; static Q() { f = 1; g = 2; } int R() => CALL; }", InOrder)]
    [Arguments("class Q { static int f; static int g; static Q() { g = 2; f = CALL; } }", InOrder)]
    [Arguments("class Q { static int f; static int g; static Q() { f = 1; } int h = CALL; }", InOrder)]
    [Arguments(
        "class Q(int v) : Calls2(CALL) { static int f; static int g; static Q() { f = 1; } int W => v; }",
        InOrder)]
    [Arguments(
        "class Q { static int f; static int g; static Q() { f = 1; } static System.Func<int> R() => () => CALL; }",
        InOrder)]
    [Arguments(
        "class Q { static int f; static int g; static Q() { f = 1; } static int R() { return L(); int L() => CALL; } }",
        InOrder)]
    [Arguments("class Q<T> { static int f; static int g; static Q() { f = 1; } static int R() => CALL; }", InOrder)]
    [Arguments(
        "class Q<T> { static int f; static int g; static Q() { f = 1; } "
        + "static int R() => Calls2.Pair(b: Q<int>.f, a: Q<int>.g); }",
        InOrderAndChangesEvaluation)]
    [Arguments(
        "class Q { static int f; static int g; static Q() { f = 1; } class N { static int R() => CALL; } }",
        InOrderAndChangesEvaluation)]
    [Arguments(
        "class Q { protected static int f; protected static int g; static Q() { f = 1; } } "
        + "class D : Q { static int R() => CALL; }",
        InOrderAndChangesEvaluation)]
    [Arguments(
        "interface Q { static int f; static int g; static Q() { f = 1; } int R() => CALL; }",
        InOrderAndChangesEvaluation)]
    public async Task AReadOfAStaticFieldInCodeOfItsTypeIsARead(string type, string title)
    {
        string source =
            "class Calls2(int v) { public int V { get; } = v; public static int Pair(int a, int b) => a - b; } "
            + type.Replace(oldValue: "CALL", newValue: "Calls2.Pair(b: f, a: g)");

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: source)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(expected: [title], ordering: CollectionOrdering.Matching);
    }

    // An async method cannot keep a ref struct, or a reference that a call returns, while an await runs. A new order
    // can put such an argument before the one with the await, and the result of the fix did not compile (CS4007,
    // CS8178, or CS8325). Thus, the provider offers no fix.
    [Test]
    [Arguments("Span(b: await Task.FromResult(3), a: d.AsSpan())")]
    [Arguments("Span(b: await Task.FromResult(3), a: d)")]
    [Arguments("Span(b: await Task.FromResult(3), a: default)")]
    [Arguments("Text(b: await Task.FromResult(3), a: text)")]
    [Arguments("Text(b: await Task.FromResult(3), a: \"x\")")]
    [Arguments("Any(b: await Task.FromResult(3), a: d.AsSpan())")]
    [Arguments("Write(b: await Task.FromResult(3), a: $\"{n}\")")]
    [Arguments("Span(b: q ? await Task.FromResult(3) : 1, a: d)")]
    [Arguments("Middle(b: await Task.FromResult(3), c: 1, a: d)")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref Take.Get(box))")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref (Take.Get(box)))")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref box[0])")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref box.Item0)")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref Take.GetPack(box).X)")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref d.AsSpan()[0])")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref (q ? ref n : ref d[0]))")]
    [Arguments("In(b: await Task.FromResult(3), a: in Take.Get(box))")]
    [Arguments("In(b: await Task.FromResult(3), a: d.AsSpan()[0])")]
    [Arguments("In(b: await Task.FromResult(3), a: (d.AsSpan()[0]))")]
    [Arguments("In(b: await Task.FromResult(3), a: d.AsSpan()[^1])")]
    [Arguments("In(b: await Task.FromResult(3), a: Take.NewView().X)")]
    [Arguments("Out(b: await Task.FromResult(3), a: out Take.Get(box))")]
    [Arguments("In(b: await Task.FromResult(3), a: packs.AsSpan()[0].X)")]
    [Arguments("In(b: await Task.FromResult(3), a: packs.AsSpan()[0].Core.X)")]
    [Arguments("In(b: await Task.FromResult(3), a: packs.AsSpan(1)[^1].X)")]
    [Arguments("In(b: await Task.FromResult(3), a: Take.NewView().Inner.X)")]
    [Arguments("In(b: await Task.FromResult(3), a: checked(d.AsSpan()[0]))")]
    [Arguments("In(b: await Task.FromResult(3), a: unchecked((d.AsSpan()[0])))")]
    [Arguments("InText(b: await Task.FromResult(3), a: texts.AsSpan()[0]!)")]
    [Arguments("In(b: await Task.FromResult(3), a: Take.GetPack(box).Cells[0])")]
    [Arguments("Any(b: await Task.FromResult(3), a: Take.New<TRef>())")]
    [Arguments("Any(b: await Task.FromResult(3), a: default(TRef))")]
    public async Task NoFixIsOfferedWhenAnAwaitWouldComeAfterAReferenceOrARefStruct(string call)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: AwaitDeclarations.Replace(oldValue: "CALL", newValue: call))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // The compiler removes an operation that changes nothing, such as a cast to the same type or a sum with 0. An "in"
    // parameter then takes the field of the ref struct itself, and the result of the fix did not compile (CS4007). A
    // conversion with no cast can also change nothing, such as one to a tuple with different names.
    [Test]
    [Arguments("InAny(b: await Task.FromResult(3), a: (int)Take.NewView().X)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: (int)(int)Take.NewView().Inner.Core.X)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: checked((int)Take.NewView().Inner.X))")]
    [Arguments("InAny(b: await Task.FromResult(3), a: ((Pack)Take.NewView().Inner).X)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: (string)Take.NewView().Name)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: Take.NewView().Name as string)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: (IntPtr)Take.NewView().Address)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: (int?)Take.NewView().Maybe)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: (int)Take.NewView().Pair.First)")]
    [Arguments("InAny<(int, int)>(b: await Task.FromResult(3), a: Take.NewView().Pair)")]
    [Arguments("InAny<IntPtr>(b: await Task.FromResult(3), a: Take.NewView().Address)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: +Take.NewView().X)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: Take.NewView().X + 0)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: 1 * Take.NewView().X)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: Take.NewView().Place - 0)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: Take.NewView().X << 0)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: Take.NewView().Flag || false)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: true == Take.NewView().Flag)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: true ? Take.NewView().X : 0)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: null ?? Take.NewView().Name)")]
    [Arguments("InAny(b: await Task.FromResult(3), a: (+Take.NewView().X) * 1 + 0)")]
    public async Task NoFixIsOfferedWhenAnOperationOnAFieldOfARefStructChangesNothing(string call)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: AwaitDeclarations.Replace(oldValue: "CALL", newValue: call))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // An override repeats no constraint. Thus, only the type parameter of the base says that it can be a ref struct.
    [Test]
    public async Task NoFixIsOfferedWhenAnOverrideHasATypeParameterThatCanBeARefStruct()
    {
        const string source =
            """
            using System.Threading.Tasks;

            public abstract class Base
            {
                public abstract Task<int> Run<T>() where T : allows ref struct;

                protected static T New<T>() where T : allows ref struct => default!;

                protected static int Any<T>(T a, int b) where T : allows ref struct => b;
            }

            public sealed class Derived : Base
            {
                public override async Task<int> Run<T>() => Any(b: await Task.FromResult(3), a: New<T>());
            }
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: source)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // The async method can keep the place of a variable, of an element of an array, and of a field of an object. It
    // copies the value for a parameter with in and no keyword, and for a parameter that takes a value. An await in a
    // lambda does not run during the call. An argument with a ref struct can also move to a place after the await, and
    // two arguments that keep their order do not count. Each of these results compiles.
    [Test]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref n)", "Ref(a: ref n, b: await Task.FromResult(3))")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref (n))", "Ref(a: ref (n), b: await Task.FromResult(3))")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref d[0])", "Ref(a: ref d[0], b: await Task.FromResult(3))")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref box.V)", "Ref(a: ref box.V, b: await Task.FromResult(3))")]
    [Arguments("Ref(b: await Task.FromResult(3), a: ref field)", "Ref(a: ref field, b: await Task.FromResult(3))")]
    [Arguments(
        "Ref(b: await Task.FromResult(3), a: ref box.Inner.X)",
        "Ref(a: ref box.Inner.X, b: await Task.FromResult(3))")]
    [Arguments(
        "Ref(b: await Task.FromResult(3), a: ref Take.GetPack(box).Items[0])",
        "Ref(a: ref Take.GetPack(box).Items[0], b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: Take.Get(box))",
        "In(a: Take.Get(box), b: await Task.FromResult(3))")]
    [Arguments("In(b: await Task.FromResult(3), a: box[0])", "In(a: box[0], b: await Task.FromResult(3))")]
    [Arguments(
        "Value(b: await Task.FromResult(3), a: d.AsSpan()[0])",
        "Value(a: d.AsSpan()[0], b: await Task.FromResult(3))")]
    [Arguments(
        "Value(b: await Task.FromResult(3), a: Take.Get(box))",
        "Value(a: Take.Get(box), b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: packs.AsSpan()[0].Items[0])",
        "In(a: packs.AsSpan()[0].Items[0], b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: Take.GetPack(box).X)",
        "In(a: Take.GetPack(box).X, b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: text.AsSpan().Length)",
        "In(a: text.AsSpan().Length, b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: packs.AsSpan()[0].Size)",
        "In(a: packs.AsSpan()[0].Size, b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: (int)d.AsSpan()[0])",
        "In(a: (int)d.AsSpan()[0], b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: packs.AsSpan()[0].X + 1)",
        "In(a: packs.AsSpan()[0].X + 1, b: await Task.FromResult(3))")]
    [Arguments(
        "In(b: await Task.FromResult(3), a: text.AsSpan().Length + 0)",
        "In(a: text.AsSpan().Length + 0, b: await Task.FromResult(3))")]
    [Arguments(
        "InAny<long>(b: await Task.FromResult(3), a: Take.NewView().X)",
        "InAny<long>(a: Take.NewView().X, b: await Task.FromResult(3))")]
    [Arguments(
        "Value(b: await Task.FromResult(3), a: Take.NewView().X + 0)",
        "Value(a: Take.NewView().X + 0, b: await Task.FromResult(3))")]
    [Arguments("In(b: await Task.FromResult(3), a: list[0].X)", "In(a: list[0].X, b: await Task.FromResult(3))")]
    [Arguments("In(b: await Task.FromResult(3), a: View.Count)", "In(a: View.Count, b: await Task.FromResult(3))")]
    [Arguments(
        "Any(b: await Task.FromResult(3), a: Take.New<T>())",
        "Any(a: Take.New<T>(), b: await Task.FromResult(3))")]
    [Arguments(
        "InAny(b: await Task.FromResult(3), a: default(T))",
        "InAny(a: default(T), b: await Task.FromResult(3))")]
    [Arguments("Out(b: await Task.FromResult(3), a: out _)", "Out(a: out _, b: await Task.FromResult(3))")]
    [Arguments(
        "OutSpan(b: await Task.FromResult(3), a: out Span<int> s)",
        "OutSpan(a: out Span<int> s, b: await Task.FromResult(3))")]
    [Arguments(
        "Span(b: Take.Late(async () => await Task.FromResult(3)), a: d)",
        "Span(a: d, b: Take.Late(async () => await Task.FromResult(3)))")]
    [Arguments(
        "Middle(b: n, c: await Task.FromResult(3), a: d)",
        "Middle(c: await Task.FromResult(3), a: d, b: n)")]
    [Arguments(
        "Middle(a: [1, 2], b: await Task.FromResult(3), c: 1)",
        "Middle(c: 1, a: [1, 2], b: await Task.FromResult(3))")]
    public async Task AnArgumentThatStaysWhileAnAwaitRunsGetsTheFix(string call, string expected)
    {
        string source = AwaitDeclarations.Replace(oldValue: "CALL", newValue: call);

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: source)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected: [source.Replace(oldValue: call, newValue: expected)],
                ordering: CollectionOrdering.Matching);
    }

    // One argument declares a variable, and a different argument names it. A new order can put the use before the
    // declaration, thus the provider offers no fix.
    [Test]
    public async Task NoFixIsOfferedWhenAMoveWouldUseAVariableBeforeItIsDeclared()
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: "        result = Calls.Store(b: out int stored, a: stored = 1);")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // One argument writes a variable that exists, and a different argument names it. A new order can put the read
    // before the write. The variable of the first two samples has no value before the call, and the result of
    // the fix did not compile (CS0165). Thus, the provider offers no fix. The samples show each type of write:
    // an assignment, an out argument, a compound assignment, an increment, a decrement, a ref argument, and a
    // deconstruction. The guard reads only the syntax. Thus, the field that the sample after them writes by its
    // name alone counts too. The compiler tracks each field of a struct local with no value. Thus, a write to a
    // field counts as a write to the local, also through a field of a struct in it. The result of the fix did not
    // compile for the last three samples (CS0170).
    [Test]
    [Arguments("int n; result = Calls.Three(c: n = 5, b: 1, a: n);")]
    [Arguments("int n; result = Calls.When(b: int.TryParse(\"1\", out n), a: n);")]
    [Arguments("int n = 1; result = Calls.Three(c: n += 5, b: 1, a: n);")]
    [Arguments("int n = 1; result = Calls.Three(c: n++, b: 1, a: n);")]
    [Arguments("int n = 1; result = Calls.Three(c: --n, b: 1, a: n);")]
    [Arguments("int n = 1; result = Calls.Pair(b: Calls.Bump(ref n), a: n);")]
    [Arguments("int n = 1; result = Calls.Store(b: out n, a: n);")]
    [Arguments("int n; int m; result = Calls.Pair(b: ((n, m) = (5, 6)).Item2, a: n);")]
    [Arguments("int n; result = Calls.Three(c: (n) = 5, b: 1, a: n);")]
    [Arguments("result = Calls.Pair(b: Field = 5, a: Field);")]
    [Arguments("int _ = 1; result = Calls.Pair(b: _ = 5, a: _);")]
    [Arguments("Point s; result = Calls.Pair(b: s.X = 5, a: s.X);")]
    [Arguments("Point s; s.Y = 1; result = Calls.Three(c: (s.X = 5) + s.Y, b: 1, a: s.X);")]
    [Arguments("Point s; result = Calls.Pair(b: s.Inner.Z = 5, a: s.Inner.Z);")]
    public async Task NoFixIsOfferedWhenAMoveWouldReadAVariableBeforeItsWrite(string statements)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: "        " + statements).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // An argument that calls a local function runs its body, and the compiler follows the variables through that
    // body. Thus, a write or a read there counts as one in the argument, also through a second local function. The
    // result of the fix did not compile for the first six samples (CS0165). A local function that goes to a
    // delegate counts too, because the compiler needs a value for each variable that it reads at that place. The
    // last two samples show that a walk through functions that call themselves or each other ends.
    [Test]
    [Arguments("int n; result = Calls.Pair(b: Set(), a: n); int Set() { n = 5; return 1; }")]
    [Arguments("int n; result = Calls.Pair(b: Outer(), a: n); int Outer() => Set(); int Set() { n = 5; return 1; }")]
    [Arguments("int n; result = Calls.Pair(b: Set(), a: Get()); int Set() { n = 5; return 1; } int Get() => n;")]
    [Arguments("int n; result = Calls.Pair(b: n = 5, a: Get()); int Get() => n;")]
    [Arguments("int n; result = Calls.Pair(b: n = 5, a: Calls.Use(0, Get)); int Get() => n;")]
    [Arguments("int n; result = Calls.Pair(b: Set<int>(), a: n); int Set<T>() { n = 5; return 1; }")]
    [Arguments("int n = 1; result = Calls.Pair(b: Down(2), a: n); int Down(int v) => v == 0 ? n = 5 : Down(v - 1);")]
    [Arguments(
        "int n = 1; result = Calls.Pair(b: Even(2), a: n); "
        + "int Even(int v) => v == 0 ? 1 : Odd(v - 1); int Odd(int v) => v == 0 ? n = 5 : Even(v - 1);")]
    public async Task NoFixIsOfferedWhenALocalFunctionUsesAVariableThatADifferentArgumentUses(string statements)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: "        " + statements).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // A local function that writes no variable from outside its body does not stop the fix. Its own parameters and
    // variables are not the ones of the call, also when they have the same name.
    [Test]
    [Arguments("Format(n)", "static int Format(int v) => v + 1;")]
    [Arguments("Format(n)", "static int Format(int n) { n++; return n; }")]
    [Arguments("Format()", "static int Format() { int n = 1; n++; return n; }")]
    [Arguments("Format()", "int Format() => n + 1;")]
    [Arguments("Format()", "int Format() { m = 5; return m; }")]
    [Arguments("Format(2)", "static int Format(int v) => v == 0 ? 0 : Format(v - 1);")]
    [Arguments(
        "Format(2)",
        "static int Format(int v) => v == 0 ? 1 : Other(v - 1); static int Other(int v) => v == 0 ? 0 : Format(v - 1);")]
    public async Task ALocalFunctionThatWritesNoVariableOfADifferentArgumentGetsTheFix(string call, string function)
    {
        string body = $"        int n = 1; int m = 2; result = Calls.Pair(b: {call}, a: n) + m; {function}";

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => (offer.Key ?? string.Empty, offer.Result)))
            .IsEquivalentTo(
                expected:
                [
                    (ChangesEvaluationKey,
                        Source(body: body.Replace(oldValue: $"b: {call}, a: n", newValue: $"a: n, b: {call}")))
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A variable of a local function that the argument calls belongs to that function, also when a local function in it
    // uses the variable. Thus, it is not the variable of the call that has the same name. Before, the provider offered
    // no fix for these samples. In the last one, the function calls itself, and each call has its own variable.
    [Test]
    [Arguments(
        "Outer()",
        "static int Outer() { int n = 2; return Inner() + n; int Inner() { n = 5; return n; } }")]
    [Arguments(
        "Outer(2)",
        "static int Outer(int n) { return Inner() + n; int Inner() { n = 5; return Deep(); int Deep() => n++; } }")]
    [Arguments(
        "Outer(2)",
        "static int Outer(int n) { return n == 0 ? 0 : Inner(); int Inner() { n--; return Outer(n); } }")]
    public async Task AVariableOfALocalFunctionAroundADifferentOneDoesNotStopTheFix(string call, string function)
    {
        string body = $"        int n = 1; result = Calls.Pair(b: {call}, a: n); {function}";

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => (offer.Key ?? string.Empty, offer.Result)))
            .IsEquivalentTo(
                expected:
                [
                    (ChangesEvaluationKey,
                        Source(body: body.Replace(oldValue: $"b: {call}, a: n", newValue: $"a: n, b: {call}")))
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The call is in a local function, and a function that it calls also calls the function around the call. That
    // function is thus one that the argument names, but its variable is still the one of the call. The result of the
    // fix did not compile for the first sample (CS0165) without that difference.
    [Test]
    [Arguments(
        "int Outer(int v) { int n; return v == 0 ? 0 : Calls.Pair(b: Inner(), a: n); "
        + "int Inner() { n = 5; return Outer(0); } }")]
    [Arguments(
        "int Outer(int v) { int n = 1; return v == 0 ? 0 : Calls.Pair(b: Inner(), a: n); "
        + "int Inner() { return Set() + Outer(0); int Set() { n = 5; return 1; } } }")]
    public async Task NoFixIsOfferedWhenAFunctionWritesAVariableOfTheFunctionAroundTheCall(string function)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: $"        result = Outer(1); {function}")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // No other argument names the variable that the first call writes, thus no read can come before the write,
    // and the call gets its fix. The second call writes a field of an object, which is not a name alone. The third
    // call writes a field of an object that a struct local refers to. That write does not write the local.
    [Test]
    public async Task AWriteThatNoOtherArgumentNamesGetsTheFix()
    {
        const string body =
            """
                    int n;
                    result = Calls.Three(c: n = 5, b: 1, a: x);
                    result = Calls.Pair(b: grid.Rows = 3, a: grid.Rows);
                    Point p = new() { Owner = grid };
                    result = Calls.Pair(b: p.Owner.Rows = 3, a: p.Owner.Rows);
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Key ?? string.Empty))
            .IsEquivalentTo(
                expected: [ChangesEvaluationKey, ChangesEvaluationKey, ChangesEvaluationKey],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    Source(
                        body: body.Replace(
                            oldValue: "Three(c: n = 5, b: 1, a: x)",
                            newValue: "Three(a: x, b: 1, c: n = 5)")),
                    Source(
                        body: body.Replace(
                            oldValue: "Pair(b: grid.Rows = 3, a: grid.Rows)",
                            newValue: "Pair(a: grid.Rows, b: grid.Rows = 3)")),
                    Source(
                        body: body.Replace(
                            oldValue: "Pair(b: p.Owner.Rows = 3, a: p.Owner.Rows)",
                            newValue: "Pair(a: p.Owner.Rows, b: p.Owner.Rows = 3)"))
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A member of an object initializer or of a with expression belongs to the object that the argument makes. The
    // name of a member of an anonymous object belongs to it too. None of them writes or reads a variable, thus a
    // different argument can have the same name. Before, the provider offered no fix for each of these calls.
    [Test]
    [Arguments(
        "Configure(b: grid.Rows, options: new Options { Rows = 1 })",
        "Configure(options: new Options { Rows = 1 }, b: grid.Rows)")]
    [Arguments(
        "Configure(b: Rows++, options: new Options { Rows = 1 })",
        "Configure(options: new Options { Rows = 1 }, b: Rows++)")]
    [Arguments(
        "Configure(b: grid.Rows, options: new Options { Inner = { Rows = 1 } })",
        "Configure(options: new Options { Inner = { Rows = 1 } }, b: grid.Rows)")]
    [Arguments(
        "Configure(b: X, options: shape with { X = 5 })",
        "Configure(options: shape with { X = 5 }, b: X)")]
    [Arguments(
        "Configure(b: Rows++, options: new { Rows = 2 })",
        "Configure(options: new { Rows = 2 }, b: Rows++)")]
    public async Task TheNameOfAMemberThatAnInitializerSetsDoesNotStopTheFix(string call, string expected)
    {
        string body = $"        int Rows = 1; int X = 2; Shape shape = new(X: X); result = Calls.{call} + Rows;";

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected: [Source(body: body.Replace(oldValue: call, newValue: expected))],
                ordering: CollectionOrdering.Matching);
    }

    // An initializer can also write a variable. An element of an array or of a collection can be an assignment, and
    // so can the value that a member gets. An anonymous object can read a variable in the value of a member. The
    // provider offers no fix when a different argument names that variable.
    [Test]
    [Arguments("int y; result = Calls.Configure(b: new[] { y = 5, 2 }.Length, options: y);")]
    [Arguments("int y; result = Calls.Configure(b: new List<int> { (y = 5), 2 }.Count, options: y);")]
    [Arguments("int y; result = Calls.Configure(b: new Options { Rows = (y = 5) }.Rows, options: y);")]
    [Arguments("int y; result = Calls.Configure(b: new Options { Rows = y = 5 }.Rows, options: y);")]
    [Arguments("int y; result = Calls.Configure(b: y = 5, options: new { y });")]
    [Arguments("int y; result = Calls.Configure(b: y = 5, options: new { Rows = y });")]
    [Arguments("int y; result = Calls.Configure(b: y = 5, options: new Options { Rows = y });")]
    public async Task NoFixIsOfferedWhenAnInitializerUsesAVariableThatADifferentArgumentUses(string statements)
    {
        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: "        " + statements).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // A discard is not a variable, thus two of them do not name each other. A name before a colon is the name of a
    // parameter, and it does not read the variable that has the same name.
    [Test]
    [Arguments("Both(b: out _, a: out _)", "Both(a: out _, b: out _)", KeepsEvaluationKey)]
    [Arguments("Pair(b: _ = 5, a: _ = 6)", "Pair(a: _ = 6, b: _ = 5)", ChangesEvaluationKey)]
    [Arguments("Pair(b: a++, a: 1)", "Pair(a: 1, b: a++)", KeepsEvaluationKey)]
    [Arguments("Pair(b: a++, a: Calls.Bump(a: ref x))", "Pair(a: Calls.Bump(a: ref x), b: a++)", ChangesEvaluationKey)]
    public async Task ADiscardAndTheNameOfAParameterDoNotStopTheFix(string call, string expected, string key)
    {
        string body = $"        int a = 0; result = Calls.{call} + a;";

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await Offers(body: body).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => (offer.Key ?? string.Empty, offer.Result)))
            .IsEquivalentTo(
                expected: [(key, Source(body: body.Replace(oldValue: call, newValue: expected)))],
                ordering: CollectionOrdering.Matching);
    }

    // A fix of all reports with the key that changes the evaluation uses the same guard. Thus, it leaves each call
    // that writes a variable or a field of a struct local that a different argument names. It fixes the last
    // call. Before, it moved all of them, and the result did not compile.
    [Test]
    public async Task AFixOfAllReportsLeavesAWriteThatADifferentArgumentNames()
    {
        const string body =
            """
                    int n;
                    result = Calls.Three(c: n = 5, b: 1, a: n);
                    int m;
                    result = Calls.When(b: int.TryParse("1", out m), a: m);
                    Point s;
                    result = Calls.Pair(b: s.X = 5, a: s.X);
                    result = Calls.Pair(b: Calls.Next(), a: x);
            """;

        string changing =
            await CodeFixHarness.FixAll(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: Source(body: body),
                    equivalenceKey: ChangesEvaluationKey)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(changing)
            .IsEqualTo(
                expected: Source(
                    body: body.Replace(
                        oldValue: "Pair(b: Calls.Next(), a: x)",
                        newValue: "Pair(a: x, b: Calls.Next())")));
    }

    // A fix of all reports with the key that keeps the evaluation does not change a report that changes the
    // evaluation. It fixes an argument list in a different list in the same change. With the other key, it fixes all.
    [Test]
    public async Task AFixOfAllReportsTakesTheReportsOfItsKey()
    {
        const string body =
            """
                    result = Calls.Pair(b: Calls.Pair(b: 4, a: 3), a: 1);
                    result = Calls.Pair(b: Calls.Next(), a: x);
            """;

        string source = Source(body: body);

        string keeping =
            await CodeFixHarness.FixAll(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: source,
                    equivalenceKey: KeepsEvaluationKey)
                .ConfigureAwait(continueOnCapturedContext: false);

        string changing =
            await CodeFixHarness.FixAll(
                    analyzer: new NamedArgumentOrderAnalyzer(),
                    provider: new NamedArgumentOrderCodeFixProvider(),
                    source: source,
                    equivalenceKey: ChangesEvaluationKey)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Changed(result: keeping))
            .IsEqualTo(
                expected: "result = Calls.Pair(a: 1, b: Calls.Pair(a: 3, b: 4));\n"
                          + "        result = Calls.Pair(b: Calls.Next(), a: x);");

        await Assert.That(Changed(result: changing))
            .IsEqualTo(
                expected: "result = Calls.Pair(a: 1, b: Calls.Pair(a: 3, b: 4));\n"
                          + "        result = Calls.Pair(a: x, b: Calls.Next());");

        await Assert.That(new NamedArgumentOrderCodeFixProvider().GetFixAllProvider().GetSupportedFixAllScopes())
            .IsEquivalentTo(
                expected: [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution],
                ordering: CollectionOrdering.Any);
    }

    private static Task<IReadOnlyList<CodeFixHarness.Offer>> Offers(string body) =>
        CodeFixHarness.Offers(
            analyzer: new NamedArgumentOrderAnalyzer(),
            provider: new NamedArgumentOrderCodeFixProvider(),
            source: Source(body: body));

    private static string Source(string body) => Declarations + body + "\n" + End;

    // The statements with the indent of the body of Sample.Run on each line.
    private static string InRun(string statement) =>
        string.Join(
            separator: "\n",
            values: statement.Split(separator: '\n').Select(selector: static line => "        " + line));

    // The statements of Sample.Run in a result, without the indent of the first.
    private static string Changed(string result)
    {
        int start =
            result.IndexOf(value: "int result;", comparisonType: System.StringComparison.Ordinal)
            + "int result;".Length;

        int end = result.LastIndexOf(value: End, comparisonType: System.StringComparison.Ordinal);

        return result[start..end].Trim();
    }
}
