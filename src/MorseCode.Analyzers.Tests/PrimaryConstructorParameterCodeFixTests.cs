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
///     Applies <see cref="PrimaryConstructorParameterCodeFixProvider" /> to
///     what <see cref="PrimaryConstructorParameterAnalyzer" /> reports.
/// </summary>
internal sealed class PrimaryConstructorParameterCodeFixTests
{
    private const string PlainKey = "MC0003";

    private const string ChangesPublicSignatureKey = "MC0003.ChangesPublicSignature";

    // The end of the title of a fix on a constructor that code in a different assembly can call.
    private const string ChangesPublicSignature = ", which changes the public signature of the constructor";

    private const string Mark =
        """
        [System.AttributeUsage(System.AttributeTargets.Parameter)]
        public sealed class MarkAttribute : System.Attribute;

        """;

    // A parameter with no modifier, one after an attribute, and one on a line of its own. Each gets in at the
    // position that C# wants, and the layout of the list does not change. A by-value scoped parameter has no
    // report, thus no fix. Before, the fix wrote scoped in, which limits the reference and not the value. A
    // caller in a different type that returns the result then did not compile. Each type of the sample is
    // public, thus each title says that the fix changes the public signature.
    [Test]
    public async Task TheFixWritesInBeforeTheTypeAndNotOnAScopedParameter()
    {
        const string source =
            Mark
            + """
              public sealed class Plain(int value)
              {
                  public int Value { get; } = value;
              }

              public sealed class Marked([Mark] string name)
              {
                  public string Name { get; } = name;
              }

              public sealed class Wide(
                  int first)
              {
                  public int First { get; } = first;
              }

              public ref struct Window(scoped System.ReadOnlySpan<int> values)
              {
                  public int Length { get; } = values.Length;
              }
              """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(
                expected:
                [
                    "Make the parameter in" + ChangesPublicSignature,
                    "Make the parameter in" + ChangesPublicSignature,
                    "Make the parameter in" + ChangesPublicSignature
                ],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    source.Replace(oldValue: "Plain(int value)", newValue: "Plain(in int value)"),
                    source.Replace(oldValue: "Marked([Mark] string name)", newValue: "Marked([Mark] in string name)"),
                    source.Replace(oldValue: "Wide(\n    int first)", newValue: "Wide(\n    in int first)")
                ],
                ordering: CollectionOrdering.Matching);
    }

    // On a parameter of a ref struct, plain in lets the result of the constructor capture the reference. A caller
    // in a different type that returns the result then does not compile. The check of the fix reads only the
    // parts of the type, thus it does not see the caller. Scoped in keeps each such caller. The harness compiles
    // the full result, thus a fix that writes plain in fails here.
    [Test]
    public async Task TheFixWritesScopedInOnAParameterOfARefStruct()
    {
        const string source =
            """
            using System;

            public ref struct Number(int value)
            {
                public int Value { get; } = value;
            }

            public readonly ref struct Open(ReadOnlySpan<int> values)
            {
                public int Length { get; } = values.Length;
            }

            public static class Callers
            {
                public static Number FromParameter(int input) => new Number(value: input);

                public static Number FromConstant() => new Number(value: 3);

                public static Open FromArray(int[] array) => new Open(values: array);
            }
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(
                expected:
                [
                    "Make the parameter scoped in" + ChangesPublicSignature,
                    "Make the parameter scoped in" + ChangesPublicSignature
                ],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    source.Replace(oldValue: "Number(int value)", newValue: "Number(scoped in int value)"),
                    source.Replace(
                        oldValue: "Open(ReadOnlySpan<int> values)",
                        newValue: "Open(scoped in ReadOnlySpan<int> values)")
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The part with the parameters does not say ref, and the part in a different document does. The caller returns
    // what the constructor makes, thus a fix that writes plain in fails here with CS8347.
    [Test]
    public async Task TheFixWritesScopedInWhenADifferentPartOfTheTypeHasRef()
    {
        const string source =
            """
            using System;

            public partial struct Open(ReadOnlySpan<int> values)
            {
                public int Length { get; } = values.Length;
            }

            public static class Callers
            {
                public static Open FromParameter(ReadOnlySpan<int> input) => new Open(values: input);
            }
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source,
                    others: ["public ref partial struct Open;"])
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers.Select(selector: static offer => offer.Result))
            .IsEquivalentTo(
                expected:
                [
                    source.Replace(
                        oldValue: "Open(ReadOnlySpan<int> values)",
                        newValue: "Open(scoped in ReadOnlySpan<int> values)")
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The compiler refuses in where a member captures the parameter, where a lambda uses it, and where code
    // writes it. It also refuses in where a part of a partial type in a different document captures it. MC0003
    // reports each one, and the provider offers the fix for none.
    [Test]
    public async Task TheFixIsNotOfferedWhereInDoesNotCompile()
    {
        const string source =
            """
            public sealed class Captured(int value)
            {
                public int Read() => value;
            }

            public sealed class Lambda(int value)
            {
                public System.Func<int> Read { get; } = () => value;
            }

            public sealed class Written(int value)
            {
                public int Next { get; } = ++value;
            }

            public sealed partial class Joined(int value)
            {
                public int Value { get; } = value;
            }

            public sealed partial class Joined
            {
                public int Twice() => value * 2;
            }

            public sealed partial class Split(int value)
            {
                public int Value { get; } = value;
            }
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source,
                    others:
                    [
                        """
                        public sealed partial class Split
                        {
                            public int Twice() => value * 2;
                        }
                        """
                    ])
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(offers).IsEmpty();
    }

    // A fix of all reports in the document writes in where it compiles, and does not change the other parameters.
    // Each type of the sample is public, thus the fix of all reports has the key for a public signature.
    [Test]
    public async Task AFixOfAllReportsWritesInWhereItCompiles()
    {
        const string source =
            """
            public sealed class Pair(int first, int second)
            {
                public int Sum { get; } = first + second;
            }

            public sealed class Captured(int value)
            {
                public int Read() => value;
            }

            public sealed class Single(string name)
            {
                public string Name { get; } = name;
            }
            """;

        string result =
            await CodeFixHarness.FixAll(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source,
                    equivalenceKey: ChangesPublicSignatureKey)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(result)
            .IsEqualTo(
                expected: source
                    .Replace(oldValue: "Pair(int first, int second)", newValue: "Pair(in int first, in int second)")
                    .Replace(oldValue: "Single(string name)", newValue: "Single(in string name)"));

        await Assert.That(
                new PrimaryConstructorParameterCodeFixProvider().GetFixAllProvider().GetSupportedFixAllScopes())
            .IsEquivalentTo(
                expected: [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution],
                ordering: CollectionOrdering.Any);
    }

    // In changes the signature of the constructor from a value to a reference. A caller in a different assembly
    // that is not built again then fails when the code runs. Thus, the fix has a second title and a second key
    // where code in a different assembly can call the constructor. The constructor is public or protected
    // there, and so is each type around it. An abstract class has a protected constructor. A type that is
    // internal, private, private protected, or local to a file keeps the first title and key. So does a type in
    // such a type.
    [Test]
    public async Task TheTitleSaysWhenTheConstructorIsVisibleOutsideTheAssembly()
    {
        const string source =
            """
            internal sealed class Hidden(int value)
            {
                public int Value { get; } = value;
            }

            public sealed class Shown(int value)
            {
                public int Value { get; } = value;
            }

            public abstract class Root(int value)
            {
                public int Value { get; } = value;
            }

            public struct Point(int x)
            {
                public int X { get; } = x;
            }

            public class Outer
            {
                public sealed class Nested(int value)
                {
                    public int Value { get; } = value;
                }

                protected sealed class ForDerived(int value)
                {
                    public int Value { get; } = value;
                }

                protected internal sealed class ForEither(int value)
                {
                    public int Value { get; } = value;
                }

                internal sealed class Inside(int value)
                {
                    public int Value { get; } = value;
                }

                private protected sealed class ForBoth(int value)
                {
                    public int Value { get; } = value;
                }

                private sealed class Own(int value)
                {
                    public int Value { get; } = value;
                }
            }

            internal static class Box
            {
                public sealed class Covered(int value)
                {
                    public int Value { get; } = value;
                }
            }

            file sealed class Local(int value)
            {
                public int Value { get; } = value;
            }
            """;

        IReadOnlyList<CodeFixHarness.Offer> offers =
            await CodeFixHarness.Offers(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source)
                .ConfigureAwait(continueOnCapturedContext: false);

        const string plain = "Make the parameter in";
        const string warns = plain + ChangesPublicSignature;

        await Assert.That(offers.Select(selector: static offer => offer.Title))
            .IsEquivalentTo(
                expected: [plain, warns, warns, warns, warns, warns, warns, plain, plain, plain, plain, plain],
                ordering: CollectionOrdering.Matching);

        await Assert.That(offers.Select(selector: static offer => offer.Key ?? string.Empty))
            .IsEquivalentTo(
                expected:
                [
                    PlainKey, ChangesPublicSignatureKey, ChangesPublicSignatureKey, ChangesPublicSignatureKey,
                    ChangesPublicSignatureKey, ChangesPublicSignatureKey, ChangesPublicSignatureKey, PlainKey, PlainKey,
                    PlainKey, PlainKey, PlainKey
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A fix of all reports takes the reports of the key of the fix that the person chose. With the first key, it
    // never changes a constructor that code in a different assembly can call. With the second key, it changes
    // only those. Before, the fix had one key, and a fix of all reports changed each constructor.
    [Test]
    public async Task AFixOfAllReportsTakesTheReportsOfItsKey()
    {
        const string source =
            """
            internal sealed class Hidden(int value)
            {
                public int Value { get; } = value;
            }

            public sealed class Shown(int value)
            {
                public int Value { get; } = value;
            }

            public sealed class Pair(int first, int second)
            {
                public int Sum { get; } = first + second;
            }

            public ref struct Window(int length)
            {
                public int Length { get; } = length;
            }
            """;

        string plain =
            await CodeFixHarness.FixAll(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source,
                    equivalenceKey: PlainKey)
                .ConfigureAwait(continueOnCapturedContext: false);

        string changing =
            await CodeFixHarness.FixAll(
                    analyzer: new PrimaryConstructorParameterAnalyzer(),
                    provider: new PrimaryConstructorParameterCodeFixProvider(),
                    source: source,
                    equivalenceKey: ChangesPublicSignatureKey)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(plain)
            .IsEqualTo(expected: source.Replace(oldValue: "Hidden(int value)", newValue: "Hidden(in int value)"));

        await Assert.That(changing)
            .IsEqualTo(
                expected: source
                    .Replace(oldValue: "Shown(int value)", newValue: "Shown(in int value)")
                    .Replace(oldValue: "Pair(int first, int second)", newValue: "Pair(in int first, in int second)")
                    .Replace(oldValue: "Window(int length)", newValue: "Window(scoped in int length)"));
    }
}
