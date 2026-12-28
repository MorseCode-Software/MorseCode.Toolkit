using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using MorseCode.Analyzers.Tests;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.StagedConstruction.Analyzers.Tests;

/// <summary>
///     Compiles continuations that use a handle more than one time, and reads what MC0108 reports. The rule reports a
///     call only when each path to it already used the same handle. Each sample marks such a call with
///     <c>/* again */</c> before its name.
/// </summary>
internal sealed class SecondUseTests
{
    private const string Mark = "/* again */ ";

    private const string Select = "Select(selector: static values => values)";

    private const string Make = $"Construct({Samples.Make})";

    // Two calls in a sequence. The parameter, each local variable that holds it, and a ?? or a conditional that gives
    // only it are the same handle. Select gives a new handle, thus a call on its result is not a second use.
    [Test]
    [Arguments($"_ = construct.{Make}; return construct.{Mark}{Make};")]
    [Arguments($"Constructed<Thing> made = construct.{Make}; _ = construct.{Mark}{Make}; return made;")]
    [Arguments($"_ = construct.{Select}; return construct.{Mark}{Make};")]
    [Arguments($"Constructed<Thing> made = construct.{Make}; _ = construct.{Mark}{Select}; return made;")]
    [Arguments($"Constructor<Values> next = construct; _ = next.{Make}; return construct.{Mark}{Make};")]
    [Arguments($"_ = construct.{Make}; Constructor<Values> next = construct; return next.{Mark}{Make};")]
    [Arguments($"_ = construct.{Make}; return (construct ?? throw new Exception()).{Mark}{Make};")]
    [Arguments($"_ = construct.{Make}; return (Use.Flag ? construct : construct).{Mark}{Make};")]
    [Arguments($"_ = construct.{Make}; _ = construct.{Mark}{Make}; return construct.{Mark}{Make};")]
    [Arguments($"Constructor<Values> next = construct.{Select}; _ = next.{Make}; return next.{Mark}{Make};")]
    [Arguments($"return Pick.First(construct.{Make}, construct.{Mark}{Make});")]
    [Arguments($"return Pick.First(second: construct.{Make}, first: construct.{Mark}{Make});")]
    public Task ACallAfterACallOnTheSameHandleIsReported(string statements) => Check(statements: statements);

    [Test]
    [Arguments($"return construct.{Make};")]
    [Arguments($"return construct.{Select}.{Make};")]
    [Arguments($"return construct.{Select}.{Select}.{Make};")]
    [Arguments($"Constructor<Values> next = construct.{Select}; return next.{Make};")]
    [Arguments($"Constructor<Values> next = construct; next = next.{Select}; next = next.{Select}; return next.{Make};")]
    [Arguments($"Constructor<Values> other = Constructor.From(values: new Values()); _ = other.{Make}; return construct.{Make};")]
    [Arguments($"construct = construct.{Select}; return construct.{Make};")]
    public Task ACallOnADifferentHandleIsNotReported(string statements) => Check(statements: statements);

    // Unwrap reads the result of a handle and does not use the handle. Thus, it is no second use after a call, no matter
    // how many times it comes, and no first use before a call. A second call is reported with an Unwrap between the two.
    [Test]
    [Arguments($"Constructed<Thing> made = construct.{Make}; _ = construct.Unwrap(made); return made;")]
    [Arguments($"Constructed<Thing> made = construct.{Make}; _ = construct.Unwrap(made); _ = construct.Unwrap(made); return made;")]
    [Arguments($"Constructed<Thing> made = construct.{Select}.{Make}; _ = construct.Unwrap(made); return made;")]
    [Arguments($"try {{ _ = construct.Unwrap<Thing>(null!); }} catch (InvalidOperationException) {{ }} return construct.{Make};")]
    [Arguments($"_ = construct.Unwrap<Thing>(null!); return construct.{Select}.{Make};")]
    [Arguments($"Constructed<Thing> made = construct.{Make}; _ = construct.Unwrap(made); return construct.{Mark}{Make};")]
    [Arguments($"Constructed<Thing> made = construct.{Select}.{Make}; _ = construct.Unwrap(made); return construct.{Mark}{Make};")]
    [Arguments($"_ = construct.Unwrap(construct.{Make}); return construct.{Mark}{Make};")]
    [Arguments($"return Pick.First(construct.{Make}, Done.Of(construct.Unwrap(construct.{Mark}{Make})));")]
    public Task AnUnwrapIsNoUseOfTheHandle(string statements) => Check(statements: statements);

    // Two branches. Only one of them runs, thus the calls in them are not two uses. A call after the two branches is
    // the second use when each branch that comes to it has a call.
    [Test]
    [Arguments($"if (Use.Flag) {{ return construct.{Make}; }} else {{ return construct.{Make}; }}")]
    [Arguments($"if (Use.Flag) {{ return construct.{Make}; }} return construct.{Make};")]
    [Arguments($"return Use.Flag ? construct.{Make} : construct.{Make};")]
    [Arguments($"switch (output.Length) {{ case 0: return construct.{Make}; case 1: return construct.{Make}; default: return construct.{Make}; }}")]
    [Arguments($"return output.Length switch {{ 0 => construct.{Make}, 1 => construct.{Make}, _ => construct.{Make} }};")]
    [Arguments($"if (Use.Flag) {{ _ = construct.{Make}; }} return construct.{Make};")]
    [Arguments($"_ = Use.Flag && construct.{Make} is not null; return construct.{Make};")]
    [Arguments($"_ = output ?? $\"{{construct.{Make}}}\"; return construct.{Make};")]
    [Arguments($"Constructed<Thing>? made = null; if (Use.Flag) {{ made = construct.{Make}; }} return made ?? construct.{Make};")]
    [Arguments($"if (Use.Flag) {{ _ = construct.{Make}; }} else {{ _ = construct.{Make}; }} return construct.{Mark}{Make};")]
    [Arguments($"if (Use.Flag) {{ _ = construct.{Make}; }} else {{ throw new Exception(); }} return construct.{Mark}{Make};")]
    [Arguments($"_ = construct.{Make}; if (Use.Flag) {{ return construct.{Mark}{Make}; }} return construct.{Mark}{Make};")]
    [Arguments($"switch (output.Length) {{ case 0: _ = construct.{Make}; break; default: _ = construct.{Make}; break; }} return construct.{Mark}{Make};")]
    [Arguments($"switch (output.Length) {{ case 0: _ = construct.{Make}; break; case 1: _ = construct.{Make}; break; }} return construct.{Make};")]
    [Arguments($"if (false) {{ _ = construct.{Make}; }} return construct.{Make};")]
    [Arguments($"if (true) {{ _ = construct.{Make}; }} return construct.{Mark}{Make};")]
    public Task ACallAfterBranchesIsReportedOnlyWhenEachBranchUsesTheHandle(string statements) =>
        Check(statements: statements);

    // An exception can occur before the call in the try block uses the handle. Thus, the retry in the catch is not
    // certain. A call before the try block is certain in each handler. A call after a try block that completed is too.
    [Test]
    [Arguments($"try {{ return construct.{Make}; }} catch (Exception) {{ return construct.{Make}; }}")]
    [Arguments($"try {{ return construct.{Make}; }} catch (Exception) when (Use.Flag) {{ return construct.{Make}; }}")]
    [Arguments($"try {{ _ = construct.{Make}; }} catch (Exception) {{ }} return construct.{Make};")]
    [Arguments($"try {{ Use.Go(); }} finally {{ _ = construct.{Make}; }} return construct.{Make};")]
    [Arguments($"try {{ return construct.{Make}; }} finally {{ _ = construct.{Make}; }}")]
    [Arguments($"_ = construct.{Make}; try {{ Use.Go(); }} catch (Exception) {{ return construct.{Mark}{Make}; }} throw new Exception();")]
    [Arguments($"_ = construct.{Make}; try {{ Use.Go(); }} catch (Exception) when (construct.{Mark}{Make} is null) {{ }} throw new Exception();")]
    [Arguments($"Constructed<Thing> made = construct.{Make}; try {{ Use.Go(); }} finally {{ _ = construct.{Mark}{Make}; }} return made;")]
    [Arguments($"try {{ _ = construct.{Make}; }} catch (Exception) {{ throw; }} return construct.{Mark}{Make};")]
    [Arguments($"try {{ _ = construct.{Make}; }} finally {{ Use.Go(); }} return construct.{Mark}{Make};")]
    [Arguments($"try {{ _ = construct.{Make}; Use.Go(); _ = construct.{Mark}{Make}; }} catch (Exception) {{ }} throw new Exception();")]
    public Task ACallAfterATryIsReportedOnlyWhenTheHandleIsCertainlyUsed(string statements) =>
        Check(statements: statements);

    // A second pass of a loop is not certain, thus one call in a loop is not reported. Two calls in the body are. A
    // Select in a loop gives a new handle in each pass.
    [Test]
    [Arguments($"while (Use.Flag) {{ _ = construct.{Make}; }} throw new Exception();")]
    [Arguments($"while (true) {{ _ = construct.{Make}; }}")]
    [Arguments($"for (int step = 0; step < 3; step++) {{ _ = construct.{Make}; }} return construct.{Make};")]
    [Arguments($"foreach (char letter in output) {{ return construct.{Make}; }} return construct.{Make};")]
    [Arguments($"Constructor<Values> next = construct; while (Use.Flag) {{ next = next.{Select}; }} return next.{Make};")]
    [Arguments($"Constructor<Values> next = construct; while (Use.Flag) {{ next = next.{Select}; Constructor<Values> step = next; next = step.{Select}; }} return next.{Make};")]
    [Arguments($"while (true) {{ if (Use.Flag) {{ return construct.{Make}; }} }}")]
    [Arguments($"while (Use.Flag) {{ _ = construct.{Make}; _ = construct.{Mark}{Make}; }} throw new Exception();")]
    [Arguments($"_ = construct.{Make}; while (Use.Flag) {{ _ = construct.{Mark}{Make}; }} throw new Exception();")]
    [Arguments($"do {{ _ = construct.{Make}; }} while (Use.Flag); return construct.{Mark}{Make};")]
    [Arguments($"while (true) {{ _ = construct.{Make}; if (Use.Flag) {{ break; }} }} return construct.{Mark}{Make};")]
    [Arguments($"int step = 0; again: if (step > 0) {{ return construct.{Make}; }} step++; goto again;")]
    public Task ACallInOrAfterALoopIsReportedOnlyWhenTheHandleIsCertainlyUsed(string statements) =>
        Check(statements: statements);

    // The analyzer does not know if a lambda or a local function runs. Thus, a call in one is not an earlier use for the
    // code around it. A lambda can only run after the code makes it. Thus, a use before that is certain in the lambda.
    [Test]
    [Arguments($"_ = Transaction.Run(() => construct.{Make}); return construct.{Make};")]
    [Arguments($"Constructed<Thing> First() => construct.{Make}; Constructed<Thing> Second() => construct.{Make}; return Use.Flag ? First() : Second();")]
    [Arguments($"Func<Constructed<Thing>> later = () => construct.{Make}; if (Use.Flag) {{ return later(); }} return construct.{Make};")]
    [Arguments($"Constructed<Thing> made = construct.{Make}; Constructed<Thing> Again() => construct.{Make}; return Use.Flag ? made : Again();")]
    [Arguments($"_ = construct.{Make}; return Transaction.Run(() => construct.{Mark}{Make});")]
    [Arguments($"_ = construct.{Make}; return Transaction.Run(() => Transaction.Run(() => construct.{Mark}{Make}));")]
    [Arguments($"return Transaction.Run(() => {{ _ = construct.{Make}; return construct.{Mark}{Make}; }});")]
    [Arguments($"return Make(); Constructed<Thing> Make() {{ _ = construct.{Make}; return construct.{Mark}{Make}; }}")]
    public Task ACallInAFunctionIsReportedOnlyWhenTheHandleIsCertainlyUsed(string statements) =>
        Check(statements: statements);

    // A handle and the result of Construct are never null. Thus, code that runs only when one is null does not run, and
    // the rule does not report a call in it. Code after the test can run, and a call there is reported.
    [Test]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; return made ?? construct.{Make};")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; made ??= construct.{Make}; return made;")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; if (made is null) {{ return construct.{Make}; }} return made;")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; if (made == null) {{ return construct.{Make}; }} return made;")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; if (null != made) {{ return made; }} return construct.{Make};")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; if (made is not null) {{ return made; }} return construct.{Make};")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; if (made is {{ }}) {{ return made; }} return construct.{Make};")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; if (!(made is null)) {{ return made; }} return construct.{Make};")]
    [Arguments($"Constructor<Values>? next = construct.{Select}; return (next ?? construct.{Select}).{Make};")]
    [Arguments($"Constructor<Values>? next = construct.{Select}; if (next is null) {{ next = construct.{Select}; }} return next.{Make};")]
    [Arguments($"Constructed<Thing>? made = construct.{Make}; if (made is null) {{ Use.Go(); }} return construct.{Mark}{Make};")]
    [Arguments($"_ = construct.{Make}; if (output is null) {{ return construct.{Mark}{Make}; }} return construct.{Mark}{Make};")]
    public Task ACallThatNeedsAHandleOrAResultToBeNullIsNotReported(string statements) => Check(statements: statements);

    // Advance uses the handle of a continuation that gets a stage.
    [Test]
    public async Task ASecondAdvanceIsReported()
    {
        const string advance =
            $"Advance(input: 1, continuation: static (text, construct) => construct.{Make})";

        await CheckAll(
                source: Samples.OfStaged(
                    continuation: $"(output, stage) => {{ _ = stage.{advance}; return stage.{Mark}{advance}; }}"))
            .ConfigureAwait(continueOnCapturedContext: false);

        await CheckAll(
                source: Samples.OfStaged(
                    continuation: $"(output, stage) => output.Length > 0 ? stage.{advance} : stage.{advance}"))
            .ConfigureAwait(continueOnCapturedContext: false);
    }

    [Test]
    public async Task AnUnwrapOfAStageIsNoUseOfTheStage()
    {
        const string advance =
            $"Advance(input: 1, continuation: static (text, construct) => construct.{Make})";

        await CheckAll(
                source: Samples.OfStaged(
                    continuation:
                    $"(output, stage) => {{ var made = stage.{advance}; _ = stage.Unwrap(made); return made; }}"))
            .ConfigureAwait(continueOnCapturedContext: false);

        await CheckAll(
                source: Samples.OfStaged(
                    continuation:
                    $"(output, stage) => {{ _ = stage.Unwrap(stage.{advance}); return stage.{Mark}{advance}; }}"))
            .ConfigureAwait(continueOnCapturedContext: false);
    }

    [Test]
    public async Task TheMessageNamesTheCall()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(source: Source(statements: $"_ = construct.{Select}; return construct.{Make};"))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found.Select(selector: static diagnostic => (diagnostic.Severity, diagnostic.GetMessage())))
            .IsEquivalentTo(
                expected:
                [
                    (DiagnosticSeverity.Warning,
                        "The call to Construct uses a handle that an earlier call already used, and it throws: use the "
                        + "result of the earlier call")
                ],
                ordering: CollectionOrdering.Matching);
    }

    private static Task Check(string statements) => CheckAll(source: Source(statements: statements));

    // The reports of MC0108 must be at the marks and at no other place.
    private static async Task CheckAll(string source)
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(source: source).ConfigureAwait(continueOnCapturedContext: false);

        List<int> expected = [];

        for (int at = source.IndexOf(value: Mark, comparisonType: System.StringComparison.Ordinal);
             at >= 0;
             at = source.IndexOf(value: Mark, startIndex: at + 1, comparisonType: System.StringComparison.Ordinal))
        {
            expected.Add(item: at + Mark.Length);
        }

        await Assert.That(found.Select(selector: static diagnostic => diagnostic.Location.SourceSpan.Start))
            .IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Any)
            .Because(message: source[source.IndexOf(value: "public static class Use", comparisonType: System.StringComparison.Ordinal)..]);
    }

    private static async Task<IReadOnlyList<Diagnostic>> Analyze(string source) =>
    [
        .. (await AnalyzerHarness.Analyze(analyzer: new ContinuationAnalyzer(), source: source)
            .ConfigureAwait(continueOnCapturedContext: false))
        .Where(predicate: static diagnostic => diagnostic.Id is "MC0108" or "AD0001")
    ];

    private static string Source(string statements) =>
        Samples.With(
            code: $$"""
                    public static class Pick
                    {
                        public static T First<T>(T first, T second) => first;
                    }

                    public static class Use
                    {
                        public static bool Flag;

                        // The type of the result is in the code, because some samples only throw.
                        public static Thing Go() =>
                            Base.Create<Thing>(
                                continuation: (output, construct) =>
                                {
                                    {{statements}}
                                });
                    }
                    """);
}
