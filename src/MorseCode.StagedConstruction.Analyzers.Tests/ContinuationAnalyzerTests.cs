using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using MorseCode.Analyzers.Tests;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.StagedConstruction.Analyzers.Tests;

/// <summary>
///     Compiles samples of code with <see cref="ContinuationAnalyzer" />, and reads
///     what it reports.
/// </summary>
internal sealed class ContinuationAnalyzerTests
{
    // The usual continuation: Construct on the handle, and its result returned.
    [Test]
    public async Task AContinuationThatReturnsConstructGivesNoReport()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfBase(continuation: $"(output, construct) => construct.Construct({Samples.Make})"))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // A Select of the handle is the handle, and so is a local variable that holds one. A local variable
    // can also hold the result.
    [Test]
    public async Task ASelectAndALocalVariableAreTheHandle()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Constructor<Values> selected = construct.Select(selector: static values => values);
                                            Constructed<Thing> made = selected.Construct({{Samples.Make}});

                                            return made;
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // A base with a base of its own gives the handle to the continuation of its subclass. It does
    // that directly, in the function of Stage.From, and in a stage of its own type. The second is the
    // shape of the Workbench sample.
    [Test]
    public async Task ABaseThatGivesItsHandleToTheNextStepGivesNoReport()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.With(
                        code: """
                              public static class Middle
                              {
                                  public static TResult Direct<TResult>(
                                      StageContinuation<string, Constructor<Values>, TResult> continuation) =>
                                      Base.Create(
                                          continuation: (output, construct) =>
                                              continuation(output: output, next: construct.Select(selector: static values => values)));

                                  public static TResult InAStage<TResult>(
                                      StageContinuation<string, Stage<int, string, Constructor<Values>>, TResult> continuation) =>
                                      Base.Create(
                                          continuation: (output, construct) =>
                                              continuation(
                                                  output: output,
                                                  next: Stage.From<int, string, Constructor<Values>>(
                                                      body: input =>
                                                      {
                                                          string text = $"{input}";

                                                          return (Output: text,
                                                              Next: construct.Select(selector: static values => values));
                                                      })));

                                  public static TResult InItsOwnStage<TResult>(
                                      StageContinuation<string, Stage<int, string, Constructor<Values>>, TResult> continuation) =>
                                      Base.Create(
                                          continuation: (output, construct) =>
                                              continuation(output: output, next: new OwnStage(handle: construct)));
                              }
                              """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // Advance uses the handle of a stage, and the continuation of the stage has a handle of its own.
    [Test]
    public async Task AContinuationThatAdvancesAStageGivesNoReport()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfStaged(
                        continuation: $"""
                                       (output, stage) =>
                                           stage.Advance(
                                               input: 1,
                                               continuation: static (second, construct) => construct.Construct({Samples.Make}))
                                       """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // The shape to use for a view model with a loop has the forward reference around the base, and
    // its continuation is the usual one. Two other shapes compile. One has the forward reference in the
    // function of Construct. One has Construct in the forward reference, and keeps the Constructed in a
    // variable. It reads Value from the variable, and not directly from the call. No rule reports one
    // of the three.
    [Test]
    public async Task AViewModelWithALoopGivesNoReport()
    {
        IReadOnlyList<Diagnostic> outside =
            await Analyze(
                    source: Samples.With(
                        code: $$"""
                                public static class Use
                                {
                                    public static Thing Go() =>
                                        ForwardReference<Thing>.WithoutCaptures(
                                            loop => Base.Create(continuation: (output, construct) => construct.Construct({{Samples.Make}})));
                                }
                                """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> inside =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: """
                                      (output, construct) =>
                                          Transaction.Run(
                                              () =>
                                                  construct.Construct(
                                                      constructor: values =>
                                                          ForwardReference<Thing>.WithoutCaptures(loop => new Thing(values: values))))
                                      """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> around =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                            Transaction.Run(
                                                () =>
                                                    ForwardReference<Thing>.WithCaptures(
                                                            loop =>
                                                            {
                                                                Constructed<Thing> made = construct.Construct({{Samples.Make}});

                                                                return (made.Value, made);
                                                            })
                                                        .Captures)
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(outside).IsEmpty();
        await Assert.That(inside).IsEmpty();
        await Assert.That(around).IsEmpty();
    }

    // Each member that the analyzer knows by name calls its function before it returns. A sample that
    // names a member that SodaFlow does not have does not compile. Thus, this test also compares the
    // list of names with the library.
    [Test]
    public async Task EachKnownMemberCanHoldTheHandleInItsFunction()
    {
        string[] calls =
        [
            "Transaction.RunVoid(() => made = construct.Construct(MAKE));",
            "made = Transaction.Run(() => construct.Construct(MAKE));",
            "_ = ForwardReference<int>.WithoutCaptures(loop => { made = construct.Construct(MAKE); return 1; });",
            "made = ForwardReference<int>.WithCaptures(loop => (1, construct.Construct(MAKE))).Captures;",
            "_ = Cell.Loop<int>().WithoutCaptures(loop => { made = construct.Construct(MAKE); return Cell.Constant(1); });",
            "made = Cell.Loop<int>().WithCaptures(loop => (Cell.Constant(1), construct.Construct(MAKE))).Captures;",
            "_ = Stream.Loop<int>().WithoutCaptures(loop => { made = construct.Construct(MAKE); return Stream.Never<int>(); });",
            "made = Stream.Loop<int>().WithCaptures(loop => (Stream.Never<int>(), construct.Construct(MAKE))).Captures;",
            "_ = Behavior.Loop<int>().WithoutCaptures(loop => { made = construct.Construct(MAKE); return Behavior.Constant(1); });",
            "made = Behavior.Loop<int>().WithCaptures(loop => (Behavior.Constant(1), construct.Construct(MAKE))).Captures;"
        ];

        foreach (string call in calls)
        {
            IReadOnlyList<Diagnostic> found =
                await Analyze(
                        source: Samples.OfBase(
                            continuation: $$"""
                                            (output, construct) =>
                                            {
                                                Constructed<Thing>? made = null;
                                                {{call.Replace(oldValue: "MAKE", newValue: Samples.Make)}}

                                                return made ?? throw new InvalidOperationException();
                                            }
                                            """))
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: found)).IsEmpty().Because(message: call);
        }
    }

    // Match, MatchSome, and MatchNone of Maybe, and Match of each Either, call one function before they
    // return. Each has an overload with a state. A sample that names a member that SodaFlow.Functional does
    // not have does not compile. Thus, this test also compares the list of names with the library.
    [Test]
    public async Task EachKnownMatchCanHoldTheHandleInItsFunctions()
    {
        const string some = "SodaFlow.Functional.Maybe.Some(value: 1)";
        const string none = "SodaFlow.Functional.Maybe<int>.None";
        const string result = "construct.Construct(MAKE)";

        string[] names = ["onFirst", "onSecond", "onThird", "onFourth", "onFifth", "onSixth", "onSeventh", "onEighth"];

        IEnumerable<string> calls =
        [
            $"made = {some}.Match(onSome: value => {result}, onNone: () => {result});",
            $"made = {some}.Match(state: 2, onSome: (state, value) => {result}, onNone: state => {result});",
            $"{some}.MatchSome(onSome: value => made = {result});",
            $"{some}.MatchSome(state: 2, onSome: (state, value) => made = {result});",
            $"{none}.MatchNone(onNone: () => made = {result});",
            $"{none}.MatchNone(state: 2, onNone: state => made = {result});",

            // An Either of two types to an Either of eight types, each with a function for each case.
            .. from count in Enumerable.Range(start: 2, count: 7)
            let types = string.Join(separator: ", ", values: Enumerable.Repeat(element: "int", count: count))
            let cases = names.Take(count: count)
            from arguments in new[]
            {
                string.Join(
                    separator: ", ",
                    values: cases.Select(selector: static name => $"{name}: value => {result}")),
                "state: 2, "
                + string.Join(
                    separator: ", ",
                    values: cases.Select(selector: static name => $"{name}: (state, value) => {result}"))
            }
            select $"made = default(SodaFlow.Functional.Either<{types}>).Match({arguments});"
        ];

        foreach (string call in calls)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(
                        statements: $"""
                                     Constructed<Thing>? made = null;
                                     {call.Replace(oldValue: "MAKE", newValue: Samples.Make)}

                                     return made ?? throw new InvalidOperationException();
                                     """)
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: found)).IsEmpty().Because(message: call);
        }
    }

    // MatchVoid of Maybe and of each Either, and Map of Maybe, call one function before they return. Each
    // has an overload with a state.
    [Test]
    public async Task EachKnownMatchVoidAndMapCanHoldTheHandleInItsFunctions()
    {
        const string some = "SodaFlow.Functional.Maybe.Some(value: 1)";
        const string result = "made = construct.Construct(MAKE)";

        string[] names = ["onFirst", "onSecond", "onThird", "onFourth", "onFifth", "onSixth", "onSeventh", "onEighth"];

        IEnumerable<string> calls =
        [
            $"{some}.MatchVoid(onSome: value => {result}, onNone: () => {result});",
            $"{some}.MatchVoid(state: 2, onSome: (state, value) => {result}, onNone: state => {result});",
            $"_ = {some}.Map(f: value => {result});",
            $"_ = {some}.Map(state: 2, f: (state, value) => {result});",

            // An Either of two types to an Either of eight types, each with an action for each case.
            .. from count in Enumerable.Range(start: 2, count: 7)
            let types = string.Join(separator: ", ", values: Enumerable.Repeat(element: "int", count: count))
            let cases = names.Take(count: count)
            from arguments in new[]
            {
                string.Join(
                    separator: ", ",
                    values: cases.Select(selector: static name => $"{name}: value => {result}")),
                "state: 2, "
                + string.Join(
                    separator: ", ",
                    values: cases.Select(selector: static name => $"{name}: (state, value) => {result}"))
            }
            select $"default(SodaFlow.Functional.Either<{types}>).MatchVoid({arguments});"
        ];

        foreach (string call in calls)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(
                        statements: $"""
                                     Constructed<Thing>? made = null;
                                     {call.Replace(oldValue: "MAKE", newValue: Samples.Make)}

                                     return made ?? throw new InvalidOperationException();
                                     """)
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: found)).IsEmpty().Because(message: call);
        }
    }

    // A call through IMaybe or through the interface of an Either runs the same code as a call on the
    // type. The interfaces have Match and MatchVoid, and IMaybe also has MatchSome and MatchNone.
    [Test]
    public async Task EachKnownMemberOfAnInterfaceCanHoldTheHandleInItsFunctions()
    {
        const string maybe = "((SodaFlow.Functional.IMaybe)SodaFlow.Functional.Maybe.Some(value: 1))";
        const string result = "construct.Construct(MAKE)";

        string[] names = ["onFirst", "onSecond", "onThird", "onFourth", "onFifth", "onSixth", "onSeventh", "onEighth"];
        string[] counts = ["Two", "Three", "Four", "Five", "Six", "Seven", "Eight"];

        IEnumerable<string> calls =
        [
            $"made = {maybe}.Match(onSome: value => {result}, onNone: () => {result});",
            $"{maybe}.MatchVoid(onSome: value => made = {result}, onNone: () => made = {result});",
            $"{maybe}.MatchSome(onSome: value => made = {result});",
            $"{maybe}.MatchNone(onNone: () => made = {result});",

            // The interface of an Either of two types to the interface of an Either of eight types.
            .. from count in Enumerable.Range(start: 2, count: 7)
            let types = string.Join(separator: ", ", values: Enumerable.Repeat(element: "int", count: count))
            let either =
                $"((SodaFlow.Functional.IEitherOf{counts[count - 2]})default(SodaFlow.Functional.Either<{types}>))"
            let cases = names.Take(count: count)
            from call in new[]
            {
                $"made = {either}.Match("
                + string.Join(
                    separator: ", ",
                    values: cases.Select(selector: static name => $"{name}: value => {result}"))
                + ");",
                $"{either}.MatchVoid("
                + string.Join(
                    separator: ", ",
                    values: cases.Select(selector: static name => $"{name}: value => made = {result}"))
                + ");"
            }
            select call
        ];

        foreach (string call in calls)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(
                        statements: $"""
                                     Constructed<Thing>? made = null;
                                     {call.Replace(oldValue: "MAKE", newValue: Samples.Make)}

                                     return made ?? throw new InvalidOperationException();
                                     """)
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: found)).IsEmpty().Because(message: call);
        }
    }

    // MatchAsync of Maybe is not on the list of names. Its functions are asynchronous, and such a function
    // can continue after MatchAsync returns.
    [Test]
    public async Task AnAsynchronousMatchIsNotAKnownMember()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing>? made = null;

                                 _ = SodaFlow.Functional.Maybe.Some(value: 1)
                                     .MatchAsync(
                                         onSome: value =>
                                             System.Threading.Tasks.Task.FromResult(
                                                 result: made = construct.Construct({Samples.Make})),
                                         onNone: static () =>
                                             System.Threading.Tasks.Task.FromResult<Constructed<Thing>?>(
                                                 result: null));

                                 return made ?? throw new InvalidOperationException();
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(found[0].GetMessage()).Contains(expected: "is in a lambda that is given to MatchAsync");
    }

    // InstantHandle on a parameter says that the method calls the function before it returns. The
    // analyzer reads the attribute on a method of the same project.
    [Test]
    public async Task AParameterWithInstantHandleCanHoldTheHandleInItsFunction()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfBase(
                        continuation:
                        $"(output, construct) => Helpers.Now(f: () => construct.Construct({Samples.Make}))"))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // A continuation can be a local function or a method that a method group names. Each sample is the body
    // of one continuation, with the parameters output and construct. The test puts the body in a lambda, in
    // a local function, in a static method, and in a method of an instance. The analyzer gives the same
    // reports, with the same text, for each. The samples are one or more for each rule. The last three
    // follow the handle and the result through local variables. That needs the graph of the function.
    [Test]
    [Arguments("MC0101", "return Done.Of(value: construct.Construct(MAKE).Value);")]
    [Arguments("MC0102", "_ = construct.Construct(MAKE); return Done.Of(value: new Thing(values: new Values()));")]
    [Arguments("MC0103", "return Use.Flag ? construct.Construct(MAKE) : null!;")]
    [Arguments("MC0104", "return Transaction.Run(f: () => Use.Flag ? construct.Construct(MAKE) : FOREIGN);")]
    [Arguments("MC0105", "return construct.Construct(constructor: static _ => new Thing(values: new Values()));")]
    [Arguments("MC0105", "return construct.Select(selector: static _ => new Values()).Construct(MAKE);")]
    [Arguments("MC0106 MC0104", "return FOREIGN;")]
    [Arguments("MC0106 MC0103", "return Inner(); static Constructed<Thing> Inner() => null!;")]
    [Arguments("MC0107", "return Helpers.Finish(handle: construct);")]
    [Arguments("MC0107", "return Helpers.Later(f: () => construct.Construct(MAKE));")]
    [Arguments("MC0107", "return Helpers.MakeLater(make: construct.Construct<Thing>);")]
    [Arguments(
        "MC0107 MC0104",
        "Constructor<Values> next = construct; if (Use.Flag) { next = Constructor.From(values: new Values()); } "
        + "return next.Construct(MAKE);")]
    [Arguments(
        "MC0104",
        "Constructed<Thing> made = construct.Construct(MAKE); if (Use.Flag) { made = FOREIGN; } return made;")]
    [Arguments(
        "",
        "Constructor<Values> next = construct.Select(selector: static values => values); "
        + "Constructed<Thing> made = next.Construct(MAKE); return made;")]
    public async Task AContinuationThatAMethodGroupNamesGetsEachRuleAsALambdaDoes(string expected, string body)
    {
        const string parameters = "(string output, Constructor<Values> construct)";

        string statements =
            body.Replace(oldValue: "MAKE", newValue: Samples.Make)
                .Replace(oldValue: "FOREIGN", newValue: Samples.Foreign);

        string block = $"{{ {statements} }}";

        IReadOnlyList<Diagnostic> lambda =
            await Analyze(source: Samples.OfBase(continuation: $"(output, construct) => {block}"))
                .ConfigureAwait(continueOnCapturedContext: false);

        string[] named =
        [
            $$"""
              public static class Use
              {
                  public static bool Flag;

                  public static Thing Go()
                  {
                      return Base.Create<Thing>(continuation: Build);

                      Constructed<Thing> Build{{parameters}} {{block}}
                  }
              }
              """,
            $$"""
              public static class Use
              {
                  public static bool Flag;

                  public static Thing Go() => Base.Create<Thing>(continuation: Build);

                  private static Constructed<Thing> Build{{parameters}} {{block}}
              }
              """,
            $$"""
              public static class Use
              {
                  public static bool Flag;
              }

              public sealed class Maker
              {
                  public Thing Go() => Base.Create<Thing>(continuation: this.Build);

                  private Constructed<Thing> Build{{parameters}} {{block}}
              }
              """
        ];

        await Assert.That(Ids(found: lambda))
            .IsEquivalentTo(
                expected: expected.Split(separator: ' ', options: StringSplitOptions.RemoveEmptyEntries),
                ordering: CollectionOrdering.Matching);

        foreach (string code in named)
        {
            IReadOnlyList<Diagnostic> found =
                await Analyze(source: Samples.With(code: code)).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Reports(found: found))
                .IsEquivalentTo(expected: Reports(found: lambda), ordering: CollectionOrdering.Matching)
                .Because(message: code);
        }
    }

    // The method group can name a method of a different type, or a method with a type parameter. It can
    // also name the two parts of a partial method, or an extension method. The delegate can be a new that
    // names its type. A local function can be static and have an expression for its body. Each sample
    // returns null or the result of Constructor.From, and does not use its handle.
    [Test]
    [Arguments("Base.Create<Thing>(continuation: Named.Build)")]
    [Arguments("Base.Create(continuation: new StageContinuation<string, Constructor<Values>, Thing>(Named.Build))")]
    [Arguments("Base.Create<Thing>(continuation: Named.Generic<Thing>)")]
    [Arguments("Base.Create<Thing>(continuation: Named.InTwoParts)")]
    [Arguments("Base.Create<Thing>(continuation: new Values().Extended)")]
    public async Task AMethodGroupCanNameEachKindOfMethodWithABody(string use)
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.With(
                        code: $$"""
                                public static partial class Named
                                {
                                    public static Constructed<Thing> Build(string output, Constructor<Values> next) =>
                                        null!;

                                    public static Constructed<T> Generic<T>(string output, Constructor<Values> next) =>
                                        null!;

                                    public static partial Constructed<Thing> InTwoParts(
                                        string output,
                                        Constructor<Values> next);

                                    public static partial Constructed<Thing> InTwoParts(
                                        string output,
                                        Constructor<Values> next) =>
                                        null!;

                                    public static Constructed<Thing> Extended(
                                        this Values values,
                                        string output,
                                        Constructor<Values> next) =>
                                        null!;
                                }

                                public static class Use
                                {
                                    public static Thing Go() => {{use}};
                                }
                                """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> local =
            await Analyze(
                    source: Samples.With(
                        code: $$"""
                                public static class Use
                                {
                                    public static Thing Go()
                                    {
                                        return Base.Create<Thing>(continuation: Build);

                                        static Constructed<Thing> Build(string output, Constructor<Values> next) =>
                                            {{Samples.Foreign}};
                                    }
                                }
                                """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0106", "MC0103"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: found))
            .IsEquivalentTo(expected: ["next", "null"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: local))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);
    }

    // The analyzer examines a method for each delegate that names it. Two delegates give the same reports
    // two times, and the compiler writes a report that it has two times only one time.
    [Test]
    public async Task AMethodThatTwoDelegatesNameGetsTheSameReportsForEach()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.With(
                        code: """
                              public static class Use
                              {
                                  public static Thing First() => Base.Create<Thing>(continuation: Build);

                                  public static Thing Second() => Base.Create<Thing>(continuation: Build);

                                  private static Constructed<Thing> Build(string output, Constructor<Values> next) =>
                                      null!;
                              }
                              """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: found).Distinct().Count()).IsEqualTo(expected: 2);

        await Assert.That(Ids(found: found).Distinct())
            .IsEquivalentTo(expected: ["MC0106", "MC0103"], ordering: CollectionOrdering.Matching);
    }

    // A method can be in a different file from the delegate that names it. The analyzer reads the method
    // there, with the model of that file. The method follows its handle through a variable, thus the
    // analyzer also makes the graph of the method. The handle is the handle in the variable, thus the
    // analyzer reports only the null result.
    [Test]
    public async Task AMethodInADifferentFileIsExamined()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeFiles(
                    files:
                    [
                        Samples.With(
                            code: """
                                  public static class Use
                                  {
                                      public static bool Flag;

                                      public static Thing Go() => Base.Create<Thing>(continuation: Named.Build);
                                  }
                                  """),
                        $$"""
                          using MorseCode.StagedConstruction;

                          public static class Named
                          {
                              public static Constructed<Thing> Build(string output, Constructor<Values> construct)
                              {
                                  Constructor<Values> next = construct;

                                  return Use.Flag ? next.Construct({{Samples.Make}}) : null!;
                              }
                          }
                          """
                    ],
                    project: null)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0103"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: found))
            .IsEquivalentTo(expected: ["null"], ordering: CollectionOrdering.Matching);
    }

    // An editor analyzes one file and shows only the reports that are local to that file. A report in a
    // function of the file of the delegate is local to that file. That is also true for a local function
    // and for a named method. The analysis of the whole compilation gives each report one time.
    [Test]
    public async Task AReportInAFunctionOfTheFileOfTheDelegateIsLocalToThatFile()
    {
        (string Code, string[] Expected)[] samples =
        [
            (Samples.With(
                    code: """
                          public static class Use
                          {
                              public static Thing Go() =>
                                  Base.Create<Thing>(continuation: (output, construct) => null!);
                          }
                          """),
                ["MC0106", "MC0103"]),
            (Samples.With(
                    code: $$"""
                            public static class Use
                            {
                                public static Thing Go()
                                {
                                    return Base.Create<Thing>(continuation: Build);

                                    Constructed<Thing> Build(string output, Constructor<Values> construct)
                                    {
                                        Constructor<Values> next = construct;

                                        if (output.Length > 0)
                                        {
                                            next = Constructor.From(values: new Values());
                                        }

                                        return next.Construct({{Samples.Make}});
                                    }
                                }
                            }
                            """),
                ["MC0107", "MC0104"]),
            (Samples.With(
                    code: $$"""
                            public sealed class Maker
                            {
                                public Constructed<Thing> Build(string output, Constructor<Values> construct) => null!;
                            }

                            public static class MakerExtensions
                            {
                                public static Constructed<Thing> Extended(
                                    this Maker maker,
                                    string output,
                                    Constructor<Values> construct) =>
                                    {{Samples.Foreign}};
                            }

                            public static class Use
                            {
                                public static Thing First() => Base.Create<Thing>(continuation: new Maker().Build);

                                public static Thing Second() => Base.Create<Thing>(continuation: new Maker().Extended);
                            }
                            """),
                ["MC0106", "MC0103", "MC0106", "MC0104"])
        ];

        foreach ((string code, string[] expected) in samples)
        {
            IReadOnlyList<Diagnostic> all =
                await AnalyzeFiles(files: [code], project: null).ConfigureAwait(continueOnCapturedContext: false);

            (IReadOnlyList<Diagnostic> local, IReadOnlyList<Diagnostic> other) =
                (await AnalyzeEachFile(files: [code]).ConfigureAwait(continueOnCapturedContext: false))[0];

            await Assert.That(Ids(found: all))
                .IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Matching)
                .Because(message: code);

            await Assert.That(Reports(found: local))
                .IsEquivalentTo(expected: Reports(found: all), ordering: CollectionOrdering.Matching)
                .Because(message: code);

            await Assert.That(other).IsEmpty().Because(message: code);
        }
    }

    // A report in a method of a different file is not local to the file of the delegate. The analysis of
    // the file of the method does not examine the delegate. Thus, an editor that analyzes one file shows
    // the report in neither file. The analysis of the whole compilation gives it.
    [Test]
    public async Task AReportInAMethodOfADifferentFileIsLocalToNoFile()
    {
        string[] files =
        [
            Samples.With(
                code: """
                      public static class Use
                      {
                          public static Thing Go() => Base.Create<Thing>(continuation: Named.Build);
                      }
                      """),
            """
            using MorseCode.StagedConstruction;

            public static class Named
            {
                public static Constructed<Thing> Build(string output, Constructor<Values> construct) => null!;
            }
            """
        ];

        IReadOnlyList<Diagnostic> all =
            await AnalyzeFiles(files: files, project: null).ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<(IReadOnlyList<Diagnostic> Local, IReadOnlyList<Diagnostic> Other)> each =
            await AnalyzeEachFile(files: files).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: all))
            .IsEquivalentTo(expected: ["MC0106", "MC0103"], ordering: CollectionOrdering.Matching);

        await Assert.That(each.SelectMany(selector: static file => file.Local)).IsEmpty();
    }

    // The analyzer reads a method only where the compilation has its body. A method of a compiled library
    // has none, and an abstract method has none. A method of a different project has its body in the
    // compilation of that project. Each sample names such a method, which returns null, and no rule reports
    // it.
    [Test]
    public async Task AMethodWithNoBodyInTheCompilationIsNotExamined()
    {
        const string library =
            """
            using MorseCode.StagedConstruction;

            public static class Library
            {
                public static Constructed<TResult> Build<TValues, TResult>(
                    string output,
                    Constructor<TValues> construct) =>
                    null!;
            }
            """;

        string use =
            Samples.With(
                code: """
                      public static class Use
                      {
                          public static Thing Go() => Base.Create<Thing>(continuation: Library.Build<Values, Thing>);
                      }
                      """);

        IReadOnlyList<Diagnostic> project =
            await AnalyzeFiles(files: [use], project: library).ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> compiled =
            await AnalyzerHarness.Analyze(analyzer: new ContinuationAnalyzer(), source: use, library: library)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> @abstract =
            await Analyze(
                    source: Samples.With(
                        code: """
                              public abstract class Maker
                              {
                                  public Thing Go() => Base.Create<Thing>(continuation: this.Build);

                                  protected abstract Constructed<Thing> Build(string output, Constructor<Values> next);
                              }
                              """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(project).IsEmpty();
        await Assert.That(compiled).IsEmpty();
        await Assert.That(@abstract).IsEmpty();
    }

    // A stage can give a value that is not a handle to its continuation. That continuation has no
    // handle to construct with, thus no rule applies, also when it returns null or the result of
    // Constructor.From.
    [Test]
    public async Task AContinuationWithoutAHandleIsNotExamined()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.With(
                        code: """
                              public static class Use
                              {
                                  public static int Sum() =>
                                      Stage.From<int, int, int>(body: static input => (Output: input, Next: input))
                                          .Advance(input: 1, continuation: static (output, next) => Done.Of(value: output + next))
                                          .Value;

                                  public static Constructed<int> Nothing() =>
                                      Stage.From<int, int, int>(body: static input => (Output: input, Next: input))
                                          .Advance<int>(input: 1, continuation: static (_, _) => null!);
                              }
                              """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // A continuation that only throws returns no value. A function for Construct that only throws
    // returns none either. Neither has a result to get wrong.
    [Test]
    public async Task ALambdaThatOnlyThrowsGivesNoReport()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.With(
                        code: """
                              public static class Use
                              {
                                  public static Thing Discard() =>
                                      Base.Create<Thing>(continuation: static (_, _) => throw new InvalidOperationException());

                                  public static Thing Block() =>
                                      Base.Create<Thing>(
                                          continuation: static (output, construct) =>
                                          {
                                              throw new InvalidOperationException(output);
                                          });

                                  public static Thing Function() =>
                                      Base.Create(
                                          continuation: static (output, construct) =>
                                              construct.Construct<Thing>(
                                                  constructor: static _ => throw new InvalidOperationException()));
                              }
                              """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // MC0101. A read of Value directly from the call does not keep the Constructed. The call is
    // Construct in the first sample, and Advance in the second.
    [Test]
    public async Task ValueReadDirectlyFromTheCallIsReported()
    {
        IReadOnlyList<Diagnostic> construct =
            await Analyze(
                    source: Samples.OfBase(
                        continuation:
                        $"(output, construct) => Done.Of(value: construct.Construct({Samples.Make}).Value)"))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> advance =
            await Analyze(
                    source: Samples.OfStaged(
                        continuation: $"""
                                       (output, stage) =>
                                           Done.Of(
                                               value: stage.Advance(
                                                       input: 1,
                                                       continuation: static (second, construct) => construct.Construct({Samples.Make}))
                                                   .Value)
                                       """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: construct))
            .IsEquivalentTo(expected: ["MC0101"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: construct))
            .IsEquivalentTo(expected: ["Value"], ordering: CollectionOrdering.Matching);

        await Assert.That(construct[0].GetMessage())
            .IsEqualTo(
                expected:
                "Value is read directly from the call to Construct, so the continuation cannot return the result of "
                + "that call: return the result, or keep it in a variable and return that");

        await Assert.That(Ids(found: advance))
            .IsEquivalentTo(expected: ["MC0101"], ordering: CollectionOrdering.Matching);

        await Assert.That(advance[0].GetMessage()).Contains(expected: "the call to Advance");
    }

    // MC0101. Unwrap on the handle gives the value and does not keep the Constructed, as Value does. The handle is
    // a Constructor in the first sample, and a Stage in the second. In the third, a variable keeps the Constructed,
    // thus the call is correct.
    [Test]
    public async Task AnUnwrapDirectlyAroundTheCallIsReported()
    {
        IReadOnlyList<Diagnostic> direct =
            await AnalyzeBody(
                    statements:
                    $"return Done.Of(value: construct.Unwrap(result: construct.Construct({Samples.Make})));")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> ofStage =
            await Analyze(
                    source: Samples.OfStaged(
                        continuation: $"""
                                       (output, stage) =>
                                           Done.Of(
                                               value: stage.Unwrap(
                                                   result: stage.Advance(
                                                       input: 1,
                                                       continuation: static (second, construct) => construct.Construct({Samples.Make}))))
                                       """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> kept =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = construct.Construct({Samples.Make});
                                 Thing thing = construct.Unwrap(result: made);

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: direct))
            .IsEquivalentTo(expected: ["MC0101"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: direct))
            .IsEquivalentTo(expected: ["Unwrap"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: ofStage))
            .IsEquivalentTo(expected: ["MC0101"], ordering: CollectionOrdering.Matching);

        await Assert.That(kept).IsEmpty();
    }

    // MC0101. A conditional access reads Value from the call as a member access does. In the second
    // sample, more members follow Value. In the third, a variable keeps the Constructed, thus the read is
    // correct.
    [Test]
    public async Task ValueReadFromTheCallByAConditionalAccessIsReported()
    {
        IReadOnlyList<Diagnostic> direct =
            await AnalyzeBody(
                    statements: $"""
                                 Thing? thing = construct.Construct({Samples.Make})?.Value;

                                 return Done.Of(value: thing!);
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> longer =
            await AnalyzeBody(
                    statements: $"""
                                 string? text = construct.Construct({Samples.Make})?.Value.Values?.ToString();

                                 return Done.Of(value: new Thing(values: new Values()));
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> kept =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing>? made = construct.Construct({Samples.Make});
                                 Thing? thing = made?.Value;

                                 return made!;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: direct))
            .IsEquivalentTo(
                expected:
                [
                    "MC0101 on Value: Value is read directly from the call to Construct, so the continuation cannot "
                    + "return the result of that call: return the result, or keep it in a variable and return that"
                ],
                ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: longer))
            .IsEquivalentTo(expected: Reports(found: direct), ordering: CollectionOrdering.Matching);

        await Assert.That(kept).IsEmpty();
    }

    // MC0102. A statement that is only the call, and an assignment of the call to a discard.
    [Test]
    public async Task AResultThatIsNotUsedIsReported()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            if (Use.Flag)
                                            {
                                                construct.Construct({{Samples.Make}});
                                            }
                                            else
                                            {
                                                _ = construct.Construct({{Samples.Make}});
                                            }

                                            return Done.Of(value: new Thing(values: new Values()));
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0102", "MC0102"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: found))
            .IsEquivalentTo(expected: ["Construct", "Construct"], ordering: CollectionOrdering.Matching);

        await Assert.That(found[0].GetMessage())
            .IsEqualTo(expected: "The result of the call to Construct is not used: return it from the continuation");
    }

    // MC0102. A Select uses the handle, thus only the handle that it gives can make the result. When the code does
    // not keep that handle, each later call on the first one throws. In a chain, the report is on the last Select.
    // MC0107 does not name the handle too, because MC0102 says what is wrong.
    [Test]
    public async Task ASelectThatIsNotUsedIsReported()
    {
        const string select = "Select(selector: static values => values)";
        const string rest = "return Done.Of(value: new Thing(values: new Values()));";

        string[] samples =
        [
            $"construct.{select}; {rest}",
            $"_ = construct.{select}; {rest}",
            $"construct.{select}.{select}; {rest}",
            $"(Use.Flag ? construct : construct.{select}).{select}; {rest}",
            $"Constructor<Values> next = construct; next.{select}; {rest}",
            $"Transaction.RunVoid(() => construct.{select}); {rest}"
        ];

        foreach (string statements in samples)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: found))
                .IsEquivalentTo(expected: ["MC0102"], ordering: CollectionOrdering.Matching)
                .Because(message: statements);

            await Assert.That(Covered(found: found))
                .IsEquivalentTo(expected: ["Select"], ordering: CollectionOrdering.Matching)
                .Because(message: statements);

            await Assert.That(found[0].GetMessage())
                .IsEqualTo(
                    expected: "The result of the call to Select is not used: call Construct on that result, "
                              + "because Select has used the handle");
        }
    }

    // A Select whose result goes to a call, a variable, or a subsequent step is used. A Select on a different handle
    // does not use the handle of the continuation.
    [Test]
    public async Task ASelectThatIsUsedIsNotReported()
    {
        const string select = "Select(selector: static values => values)";

        string[] samples =
        [
            $"return construct.{select}.Construct({Samples.Make});",
            $"return construct.{select}.{select}.Construct({Samples.Make});",
            $"Constructor<Values> next = construct.{select}; return next.Construct({Samples.Make});",
            $"Constructor<Values> next; next = construct.{select}; return next.Construct({Samples.Make});",
            $"_ = Constructor.From(values: new Values()).{select}; return construct.Construct({Samples.Make});",
            $"Constructor.From(values: new Values()).{select}; return construct.Construct({Samples.Make});"
        ];

        foreach (string statements in samples)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: statements);
        }
    }

    // MC0103. A null on one path, and a continuation that is only a null. The second one does not use
    // its handle either, which is MC0106.
    [Test]
    public async Task ANullReturnIsReported()
    {
        IReadOnlyList<Diagnostic> onePath =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $"(output, construct) => Use.Flag ? construct.Construct({Samples.Make}) : null!"))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> only =
            await Analyze(
                    source: Samples.With(
                        code: """
                              public static class Use
                              {
                                  public static Thing Go() => Base.Create<Thing>(continuation: static (output, _) => default!);
                              }
                              """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: onePath))
            .IsEquivalentTo(expected: ["MC0103"], ordering: CollectionOrdering.Matching);

        await Assert.That(onePath[0].GetMessage())
            .IsEqualTo(expected: "The continuation returns null: return the result of its handle construct");

        await Assert.That(Ids(found: only))
            .IsEquivalentTo(expected: ["MC0106", "MC0103"], ordering: CollectionOrdering.Matching);
    }

    // MC0104. Each sample returns the result of a handle from Constructor.From on one path. The path
    // is one side of a conditional, a catch, a Select with two local variables, and the function of
    // Transaction.Run. On the other path, the continuation uses its own handle, thus no other rule
    // reports.
    [Test]
    public async Task TheResultOfAHandleFromConstructorFromIsReported()
    {
        IReadOnlyList<Diagnostic> onePath =
            await Analyze(
                    source: Samples.OfBase(
                        continuation:
                        $"(output, construct) => Use.Flag ? construct.Construct({Samples.Make}) : {Samples.Foreign}"))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> inACatch =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            try
                                            {
                                                return construct.Construct({{Samples.Make}});
                                            }
                                            catch (InvalidOperationException)
                                            {
                                                return {{Samples.Foreign}};
                                            }
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> throughVariables =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Constructor<Thing> other = Constructor.From(values: new Thing(values: new Values()));

                                            Constructed<Thing> made =
                                                other.Select(selector: static thing => thing).Construct(constructor: static thing => thing);

                                            return Use.Flag ? construct.Construct({{Samples.Make}}) : made;
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> inATransaction =
            await Analyze(
                    source: Samples.OfBase(
                        continuation:
                        $"(output, construct) => Transaction.Run(() => Use.Flag ? construct.Construct({Samples.Make}) : {Samples.Foreign})"))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: onePath))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: onePath))
            .IsEquivalentTo(expected: [Samples.Foreign], ordering: CollectionOrdering.Matching);

        await Assert.That(onePath[0].GetMessage())
            .IsEqualTo(
                expected:
                "The continuation returns the result of a handle from Constructor.From, and not the result of its "
                + "handle construct");

        await Assert.That(Ids(found: inACatch))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: throughVariables))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: throughVariables))
            .IsEquivalentTo(expected: ["made"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: inATransaction))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);
    }

    // MC0104 follows a returned local variable to each value that can get to the return. A subsequent write
    // replaces an earlier write. The analyzer follows a chain of variables, and each path through a branch,
    // a loop, and a try statement counts. An out argument and a write in a lambda give a value that the analyzer cannot
    // know, thus they give no report. Before, the analyzer read only the declaration of the variable. The
    // chain does not use the handle, which is MC0106.
    [Test]
    public async Task AReturnedVariableIsFollowedToEachValueThatCanGetToTheReturn()
    {
        IReadOnlyList<Diagnostic> replaced =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 made = construct.Construct({Samples.Make});
                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> chain =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> first = {Samples.Foreign};
                                 Constructed<Thing> second = first;
                                 return second;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> branch =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = construct.Construct({{Samples.Make}});

                                  if (Use.Flag)
                                  {
                                      made = {{Samples.Foreign}};
                                  }

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> loopThatRunsOnce =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = {{Samples.Foreign}};

                                  do
                                  {
                                      made = construct.Construct({{Samples.Make}});
                                  }
                                  while (Use.Flag);

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> loopLeftAtABreak =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = {{Samples.Foreign}};

                                  while (true)
                                  {
                                      made = construct.Construct({{Samples.Make}});

                                      break;
                                  }

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> tryAndCatch =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = construct.Construct({{Samples.Make}});

                                  try
                                  {
                                      made = {{Samples.Foreign}};
                                  }
                                  catch (InvalidOperationException)
                                  {
                                      made = Done.Of(value: new Thing(values: new Values()));
                                  }

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> outArgument =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 Replace(value: out made);

                                 return made;

                                 void Replace(out Constructed<Thing> value) => value = construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> writtenInALambda =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 _ = Helpers.Now(f: () => made = construct.Construct({Samples.Make}));

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(replaced).IsEmpty();

        await Assert.That(Ids(found: chain))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: chain))
            .IsEquivalentTo(expected: ["construct", "second"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: branch))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(loopThatRunsOnce).IsEmpty();
        await Assert.That(loopLeftAtABreak).IsEmpty();

        await Assert.That(Ids(found: tryAndCatch))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(outArgument).IsEmpty();
        await Assert.That(writtenInALambda).IsEmpty();
    }

    // A write in a finally block and a write through a ref local can occur out of the order of the graph.
    // Thus, the variable gives no value, and no report. A lambda can read a variable of the continuation at
    // any time. Thus, it gets a value only from a variable with one write. In the last sample, that write
    // is the result of a different handle. That sample does not use the handle, which is MC0106.
    [Test]
    public async Task AVariableThatCanChangeOutOfOrderIsNotFollowed()
    {
        IReadOnlyList<Diagnostic> finallyWrite =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = {{Samples.Foreign}};

                                  try
                                  {
                                      made = {{Samples.Foreign}};
                                  }
                                  finally
                                  {
                                      made = construct.Construct({{Samples.Make}});
                                  }

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> refAlias =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 ref Constructed<Thing> alias = ref made;
                                 alias = construct.Construct({Samples.Make});

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> readInALambdaAfterTwoWrites =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = construct.Construct({{Samples.Make}});

                                  if (Use.Flag)
                                  {
                                      made = {{Samples.Foreign}};
                                  }

                                  return Transaction.Run(f: () => made);
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> readInALambdaAfterOneWrite =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};

                                 return Transaction.Run(f: () => made);
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(finallyWrite).IsEmpty();
        await Assert.That(refAlias).IsEmpty();
        await Assert.That(readInALambdaAfterTwoWrites).IsEmpty();

        await Assert.That(Ids(found: readInALambdaAfterOneWrite))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);
    }

    // A deconstruction writes each variable in its tuple. Thus, the declaration does not get to the return. A
    // write through a ref local can occur out of the order of the graph. That is also true when a ref
    // reassignment or a ref conditional makes the ref local. In the last sample, the writes go to other
    // variables and to an element of an array. Thus, the declaration gets to the return.
    [Test]
    public async Task EachKindOfWriteReplacesTheValueOrMakesItUnknown()
    {
        IReadOnlyList<Diagnostic> deconstruction =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 int number;
                                 (made, number) = (construct.Construct({Samples.Make}), 1);

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> refReassignment =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 Constructed<Thing> spare = {Samples.Foreign};
                                 ref Constructed<Thing> alias = ref spare;
                                 alias = ref made;
                                 alias = construct.Construct({Samples.Make});

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> refConditional =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 Constructed<Thing> spare = {Samples.Foreign};
                                 ref Constructed<Thing> either = ref Use.Flag ? ref made : ref spare;
                                 either = construct.Construct({Samples.Make});

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> otherWrites =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = {{Samples.Foreign}};
                                  int count = 0;
                                  count += 1;
                                  string? text = null;
                                  text ??= "a";
                                  int[] items = [count];
                                  Touch(value: ref items[0]);
                                  Take(value: out int fresh);

                                  if ((items, fresh) is ([_, ..] all, _))
                                  {
                                      _ = all;
                                  }

                                  return made;

                                  void Touch(ref int value) => value++;

                                  void Take(out int value) => value = 1;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(deconstruction).IsEmpty();
        await Assert.That(refReassignment).IsEmpty();
        await Assert.That(refConditional).IsEmpty();

        await Assert.That(Ids(found: otherWrites))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);
    }

    // When the value of an assignment holds control flow, the graph of the compiler puts the target in a
    // capture before the branches. Then the target of the write is that capture, and not the variable. The
    // write replaces the earlier value, as an assignment of a simple value does. Thus, the result of the
    // other handle does not get to the return. Each of the four subsequent tests has a value with a
    // different type of control flow.
    [Test]
    public async Task AnAssignmentOfAConditionalReplacesTheEarlierValue()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 made = Use.Flag
                                     ? construct.Construct({Samples.Make})
                                     : construct.Construct({Samples.Make});

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    [Test]
    public async Task AnAssignmentOfANullCoalescingReplacesTheEarlierValue()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing>? cached = null;
                                 Constructed<Thing> made = {Samples.Foreign};
                                 made = cached ?? construct.Construct({Samples.Make});

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    [Test]
    public async Task AnAssignmentOfASwitchExpressionReplacesTheEarlierValue()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = {{Samples.Foreign}};

                                  made = output.Length switch
                                  {
                                      0 => construct.Construct({{Samples.Make}}),
                                      _ => throw new InvalidOperationException()
                                  };

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // The conditional access is in the condition of a conditional.
    [Test]
    public async Task AnAssignmentWithAConditionalAccessInItsValueReplacesTheEarlierValue()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 made = output?.Length > 0
                                     ? construct.Construct({Samples.Make})
                                     : construct.Construct({Samples.Make});

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // The control flow is only in an argument of Select. The variable is then the handle at its read, and no
    // rule reports the Construct on it.
    [Test]
    public async Task AnAssignmentOfASelectWithAConditionalArgumentReplacesTheEarlierValue()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = Constructor.From(values: new Values());
                                 next = construct.Select<Values>(
                                     selector: Use.Flag ? static values => values : static values => new Values());

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // The assignment replaces the handle with a handle from Constructor.From on each path. Thus, the variable
    // is not the handle at its read, and MC0105 does not examine the function of Construct. The result of
    // that Construct is the result of a different handle.
    [Test]
    public async Task AVariableThatGetsAConditionalOfOtherHandlesIsNotTheHandle()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: """
                                Constructor<Values> next = construct;
                                next = Use.Flag
                                    ? Constructor.From(values: new Values())
                                    : Constructor.From(values: new Values());

                                return next.Construct(constructor: static _ => new Thing(values: new Values()));
                                """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);
    }

    // The assignment is the only write of the variable. Each value of its conditional gets to the return, as
    // for a declaration with the same value.
    [Test]
    public async Task AnAssignmentOfAConditionalGivesEachOfItsValuesToTheVariable()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made;
                                 made = Use.Flag ? {Samples.Foreign} : construct.Construct({Samples.Make});

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: found))
            .IsEquivalentTo(expected: ["made"], ordering: CollectionOrdering.Matching);
    }

    // The graph makes a ??= into a test for null and an assignment to a capture of the variable. Thus, the
    // variable can hold the handle from Constructor.From at the call to Construct. The continuation does not
    // use its handle, which is MC0106.
    [Test]
    public async Task ACoalescingAssignmentGivesItsValueToTheVariable()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: """
                                Constructor<Thing>? other = null;
                                other ??= Constructor.From(values: new Thing(values: new Values()));

                                return other.Construct(constructor: static thing => thing);
                                """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);
    }

    // The target of a ??= is a test of the variable for null, and then a write to it. These two do not move
    // the handle, thus MC0107 does not report the target. The target is the handle, which is never null. Thus,
    // the variable never gets the handle from Constructor.From, and the declaration keeps the handle.
    [Test]
    public async Task TheTargetOfACoalescingAssignmentIsNotAUseOfTheHandle()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values>? next = construct;
                                 next ??= Constructor.From(values: new Values());

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // A ??= stores its value in the variable, as an assignment does. In the first sample, each value of
    // the variable is the handle, and the variable keeps it. In the second, the variable can hold a
    // different handle. In the third, the variable can hold null, which is not the handle.
    [Test]
    public async Task ACoalescingAssignmentStoresTheHandleAsAnAssignmentDoes()
    {
        IReadOnlyList<Diagnostic> kept =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values>? next = construct.Select(selector: static values => values);
                                 next ??= construct;

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> different =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values>? next = Constructor.From(values: new Values());
                                 next ??= construct;

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> afterNull =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values>? next = null;
                                 next ??= construct;

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(kept).IsEmpty();

        await Assert.That(Ids(found: different))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(different[0].GetMessage())
            .IsEqualTo(expected: "The handle construct is stored in next, and the analyzer cannot follow it there");

        await Assert.That(Reports(found: afterNull))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct is stored in next, and the analyzer cannot follow "
                    + "it there"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A ??= writes only when its target is null. A target whose values are all the handle is never null.
    // Thus, the value of the ??= is not a value of the variable, also in a loop. A target that can be null
    // gets the value, and the variable can hold the handle from Constructor.From.
    [Test]
    public async Task ACoalescingAssignmentToTheHandleDoesNotWrite()
    {
        const string other = "Constructor.From(values: new Values())";

        string[] kept =
        [
            $"Constructor<Values>? next = construct.Select(selector: static values => values); next ??= {other};",
            $"Constructor<Values>? next = construct; for (int i = 0; i < output.Length; i++) {{ next ??= {other}; }}"
        ];

        foreach (string write in kept)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: $"{write} return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: write);
        }

        IReadOnlyList<Diagnostic> canBeNull =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values>? next = Use.Flag ? construct : null;
                                 next ??= {other};

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: canBeNull))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct is stored in next, and the analyzer cannot follow "
                    + "it there",
                    $"MC0104 on next.Construct({Samples.Make}): The continuation returns the result of a handle "
                    + "from Constructor.From, and not the result of its handle construct"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The graph also puts the target of a different write in a capture when a subsequent operand holds
    // control flow. In the samples, the target is an out argument, a variable of a deconstruction, and the
    // target of a compound assignment. Each is a write with a value that the analyzer cannot know. Thus, the
    // result of the other handle gives no report. In the last sample, each added lambda holds the handle and
    // is not an argument, which is MC0107.
    [Test]
    public async Task AWriteToACaptureWithoutAKnownValueMakesTheValueUnknown()
    {
        IReadOnlyList<Diagnostic> outArgument =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 Replace(value: out made, number: Use.Flag ? 1 : 2);

                                 return made;

                                 void Replace(out Constructed<Thing> value, int number) =>
                                     value = construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> deconstruction =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = {Samples.Foreign};
                                 int number;
                                 (made, number) = (construct.Construct({Samples.Make}), Use.Flag ? 1 : 2);

                                 return made;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> compoundAssignment =
            await AnalyzeBody(
                    statements: $"""
                                 Func<Constructed<Thing>> run = () => {Samples.Foreign};
                                 run += Use.Flag
                                     ? () => construct.Construct({Samples.Make})
                                     : () => construct.Construct({Samples.Make});

                                 return Transaction.Run(f: run);
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(outArgument).IsEmpty();
        await Assert.That(deconstruction).IsEmpty();

        await Assert.That(Ids(found: compoundAssignment))
            .IsEquivalentTo(expected: ["MC0107", "MC0107"], ordering: CollectionOrdering.Matching);
    }

    // Two variables that read each other in a loop end the search at a read that it found before. A write in a
    // try block can get to a catch block with a filter and to the code after the try statement. Thus, each
    // return can give the result of a different handle. A catch after a filter runs only when the filter gives
    // true. Thus, a write in the filter replaces the earlier value for the catch.
    [Test]
    public async Task ALoopOfTwoVariablesAndACatchWithAFilterAreFollowed()
    {
        IReadOnlyList<Diagnostic> loop =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = {{Samples.Foreign}};

                                  while (Use.Flag)
                                  {
                                      Constructed<Thing> other = made;
                                      made = other;
                                  }

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> filter =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = construct.Construct({{Samples.Make}});

                                  try
                                  {
                                      made = {{Samples.Foreign}};
                                  }
                                  catch (InvalidOperationException) when (Use.Flag)
                                  {
                                      return made;
                                  }

                                  return made;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> filterThatWrites =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = {{Samples.Foreign}};

                                  try
                                  {
                                      Use.Flag = !Use.Flag;
                                  }
                                  catch (InvalidOperationException)
                                      when ((made = construct.Construct({{Samples.Make}})) is not null)
                                  {
                                      return made;
                                  }

                                  return construct.Construct({{Samples.Make}});
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: loop))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: loop))
            .IsEquivalentTo(expected: ["construct", "made"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: filter))
            .IsEquivalentTo(expected: ["MC0104", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(filterThatWrites).IsEmpty();
    }

    // A local function has a graph of its own. A read of the handle in it is the handle. A write in it can occur
    // at any time, thus the variable gives no value. A write that cannot run does not get to a read. A
    // conditional access gives the selected handle or a null that only the graph has. The analyzer does not
    // follow a conditional access to the handle. Thus, the selected variable is not the handle, and the
    // handle goes to code that the analyzer cannot follow. A foreach gives its variable the current element,
    // which only the graph has. Thus, a variable that can get that element is not the handle. The handle in
    // its declaration then goes to code that the analyzer cannot follow.
    [Test]
    public async Task ALocalFunctionAWriteThatCannotRunAndAValueOfTheGraphAreRead()
    {
        IReadOnlyList<Diagnostic> readInALocalFunction =
            await AnalyzeBody(
                    statements: $$"""
                                  return Make();

                                  Constructed<Thing> Make()
                                  {
                                      Constructor<Values> next = construct;

                                      return next.Construct({{Samples.Make}});
                                  }
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> writtenInALocalFunction =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = construct.Construct({Samples.Make});
                                 Reset();

                                 return made;

                                 void Reset() => made = {Samples.Foreign};
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> writeThatCannotRun =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructed<Thing> made = construct.Construct({{Samples.Make}});

                                  while (true)
                                  {
                                      return made;
                                      made = {{Samples.Foreign}};
                                  }
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> conditionalAccess =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values>? maybe = construct;
                                 Constructor<Values>? selected = maybe?.Select(selector: static values => values);

                                 return selected!.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> elementOfAForeach =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructor<Values> next = construct;
                                  Constructor<Values>[] handles = [construct];

                                  foreach (Constructor<Values> item in handles)
                                  {
                                      next = item;
                                  }

                                  return next.Construct({{Samples.Make}});
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(readInALocalFunction).IsEmpty();
        await Assert.That(writtenInALocalFunction).IsEmpty();
        await Assert.That(writeThatCannotRun).IsEmpty();

        await Assert.That(Ids(found: conditionalAccess))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: conditionalAccess))
            .IsEquivalentTo(expected: ["maybe"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: elementOfAForeach))
            .IsEquivalentTo(expected: ["MC0107", "MC0107"], ordering: CollectionOrdering.Matching);
    }

    // A local variable is the handle at a read only where each value that can get to the read is the
    // handle. Thus, a write that replaces the handle with a different handle ends the rules for the handle.
    // A write that is not a declaration can start them. A write to the variable and an out argument do
    // not use the handle, thus MC0107 does not report them. Before, the declaration alone made a variable
    // the handle, at each read.
    [Test]
    public async Task AVariableIsTheHandleOnlyWhereEachValueIsTheHandle()
    {
        IReadOnlyList<Diagnostic> replacedThenValue =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = construct;
                                 next = Constructor.From(values: new Values());
                                 _ = next.Construct({Samples.Make}).Value;

                                 return construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> replacedThenDiscarded =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = construct;
                                 next = Constructor.From(values: new Values());
                                 next.Construct({Samples.Make});

                                 return construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> replacedByAnOutArgument =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = construct;
                                 Swap(handle: out next);
                                 _ = next.Construct({Samples.Make}).Value;

                                 return construct.Construct({Samples.Make});

                                 static void Swap(out Constructor<Values> handle) => handle = Constructor.From(values: new Values());
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> replacedOnOnePath =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructor<Values> next = construct;

                                  if (Use.Flag)
                                  {
                                      next = Constructor.From(values: new Values());
                                  }

                                  _ = next.Construct({{Samples.Make}}).Value;

                                  return construct.Construct({{Samples.Make}});
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> assignedThenValue =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next;
                                 next = construct;
                                 _ = next.Construct({Samples.Make}).Value;

                                 return Done.Of(value: new Thing(values: new Values()));
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> selectedInALoop =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructor<Values> next = construct;

                                  for (int step = 0; step < 3; step++)
                                  {
                                      next = next.Select(selector: static values => values);
                                  }

                                  _ = next.Construct({{Samples.Make}}).Value;

                                  return construct.Construct({{Samples.Make}});
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(replacedThenValue).IsEmpty();
        await Assert.That(replacedThenDiscarded).IsEmpty();
        await Assert.That(replacedByAnOutArgument).IsEmpty();

        await Assert.That(Ids(found: replacedOnOnePath))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: replacedOnOnePath))
            .IsEquivalentTo(expected: ["construct"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: assignedThenValue))
            .IsEquivalentTo(expected: ["MC0101"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: selectedInALoop))
            .IsEquivalentTo(expected: ["MC0101"], ordering: CollectionOrdering.Matching);
    }

    // MC0104 also follows a local variable that holds a handle, or a lambda that a returned call runs. In
    // the first sample, the handle in the variable is from Constructor.From on one path. Thus, the read of
    // the variable is not the handle, and the write of the handle into it is MC0107. In the second, a
    // subsequent write replaces the handle from Constructor.From. The read is the handle, thus no rule
    // reports. In the third sample, a subsequent write replaces the lambda that returns the result of the
    // handle. The first lambda holds the handle and is not an argument, which is MC0107.
    [Test]
    public async Task AHandleAndALambdaInAVariableAreFollowedToEachValue()
    {
        IReadOnlyList<Diagnostic> handleOnOnePath =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructor<Values> next = Constructor.From(values: new Values());

                                  if (Use.Flag)
                                  {
                                      next = construct;
                                  }

                                  return next.Construct({{Samples.Make}});
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> handleReplaced =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = Constructor.From(values: new Values());
                                 next = construct;

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> lambdaReplaced =
            await AnalyzeBody(
                    statements: $"""
                                 Func<Constructed<Thing>> run = () => construct.Construct({Samples.Make});
                                 run = () => {Samples.Foreign};

                                 return Transaction.Run(f: run);
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: handleOnOnePath))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(handleReplaced).IsEmpty();

        await Assert.That(Ids(found: lambdaReplaced))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: lambdaReplaced))
            .IsEquivalentTo(expected: ["construct", Samples.Foreign], ordering: CollectionOrdering.Matching);
    }

    // A lambda in an inner continuation is also in the outer continuation. Before, the two continuations
    // took its return as their result. Thus, each value had two reports, and one of them named the handle
    // of the outer continuation.
    [Test]
    public async Task AValueInAnInnerContinuationIsReportedOnceForItsOwnHandle()
    {
        IReadOnlyList<Diagnostic> nullReturned =
            await Analyze(source: Samples.OfStaged(continuation: InnerContinuation(otherPath: "null!")))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> foreignReturned =
            await Analyze(source: Samples.OfStaged(continuation: InnerContinuation(otherPath: Samples.Foreign)))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: nullReturned))
            .IsEquivalentTo(expected: ["MC0103"], ordering: CollectionOrdering.Matching);

        await Assert.That(nullReturned[0].GetMessage())
            .IsEqualTo(expected: "The continuation returns null: return the result of its handle construct");

        await Assert.That(Ids(found: foreignReturned))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(foreignReturned[0].GetMessage())
            .IsEqualTo(
                expected:
                "The continuation returns the result of a handle from Constructor.From, and not the result of its "
                + "handle construct");
    }

    // Each lambda here returns a Constructed, but its value does not get to the result. Two are in
    // variables, and one goes to a call whose value the continuation discards. Before, the analyzer
    // examined the return of each lambda in the body that returns a Constructed.
    [Test]
    public async Task ALambdaWhoseValueIsNotTheResultIsNotExamined()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Func<Constructed<Thing>> later = () => null!;
                                            Func<Constructed<Thing>> other = () => {{Samples.Foreign}};
                                            _ = Helpers.Now(f: () => {{Samples.Foreign}});

                                            return construct.Construct({{Samples.Make}});
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // A call that the continuation returns can give the value of a lambda as the result. This is also
    // true when a local variable holds the lambda or the value of the call. A lambda in a variable also
    // gets MC0107, because the analyzer does not follow the handle into it.
    [Test]
    public async Task ALambdaThatAReturnedCallRunsIsExaminedThroughALocalVariable()
    {
        IReadOnlyList<Diagnostic> lambdaInAVariable =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Func<Constructed<Thing>> run =
                                                () => Use.Flag ? construct.Construct({{Samples.Make}}) : {{Samples.Foreign}};

                                            return Transaction.Run(f: run);
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> valueInAVariable =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Constructed<Thing> made =
                                                Transaction.Run(f: () => Use.Flag ? construct.Construct({{Samples.Make}}) : null!);

                                            return made;
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: lambdaInAVariable))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: valueInAVariable))
            .IsEquivalentTo(expected: ["MC0103"], ordering: CollectionOrdering.Matching);
    }

    // A call of a local variable that holds a lambda gives the value of that lambda, as Transaction.Run
    // does when it gets the variable. The first sample calls the variable by its name. The second calls
    // it with Invoke. In the third, a second variable holds the value of the call. In the fourth, the
    // variable can hold two lambdas. In the fifth, a helper method makes the delegate, thus the analyzer
    // has no lambda to read.
    [Test]
    public async Task ALambdaInAVariableThatTheResultCallsIsExamined()
    {
        const string foreign = $"Func<Constructed<Thing>> make = () => {Samples.Foreign};";

        IReadOnlyList<Diagnostic> called =
            await AnalyzeBody(statements: foreign + " return make();")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> invoked =
            await AnalyzeBody(statements: foreign + " return make.Invoke();")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> kept =
            await AnalyzeBody(statements: foreign + " Constructed<Thing> made = make(); return made;")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> twoLambdas =
            await AnalyzeBody(
                    statements: $$"""
                                  Func<Constructed<Thing>> make = () => construct.Construct({{Samples.Make}});

                                  if (Use.Flag)
                                  {
                                      make = () => null!;
                                  }

                                  return make();
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> fromAHelper =
            await AnalyzeBody(
                    statements: $"""
                                 Func<Constructed<Thing>> make =
                                     Helpers.Now(f: () => (Func<Constructed<Thing>>)(() => {Samples.Foreign}));

                                 return make();
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: called))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: called)[1]).IsEqualTo(expected: Samples.Foreign);

        await Assert.That(Reports(found: invoked))
            .IsEquivalentTo(expected: Reports(found: called), ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: kept))
            .IsEquivalentTo(expected: Reports(found: called), ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: twoLambdas))
            .IsEquivalentTo(expected: ["MC0107", "MC0103"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: twoLambdas))
            .IsEquivalentTo(expected: ["construct", "null"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: fromAHelper))
            .IsEquivalentTo(expected: ["MC0106"], ordering: CollectionOrdering.Matching);
    }

    // A helper method makes the Constructed here. The analyzer cannot prove where it comes from, thus
    // MC0104 does not report it. The continuation does not use its handle, which is MC0106.
    [Test]
    public async Task AResultFromAHelperIsNotReportedAsTheResultOfADifferentHandle()
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: "(output, construct) => Done.Of(value: new Thing(values: new Values()))"))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0106"], ordering: CollectionOrdering.Matching);
    }

    // MC0105. The function for Construct with a discard, and with a parameter that it does not read.
    [Test]
    public async Task AFunctionThatDoesNotReadTheValuesOfTheBaseIsReported()
    {
        IReadOnlyList<Diagnostic> discard =
            await Analyze(
                    source: Samples.OfBase(
                        continuation:
                        "(output, construct) => construct.Construct(constructor: static _ => new Thing(values: new Values()))"))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> named =
            await Analyze(
                    source: Samples.OfBase(
                        continuation:
                        "(output, construct) => construct.Construct(constructor: static unused => new Thing(values: new Values()))"))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: discard))
            .IsEquivalentTo(expected: ["MC0105"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: discard))
            .IsEquivalentTo(expected: ["_"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: named))
            .IsEquivalentTo(expected: ["unused"], ordering: CollectionOrdering.Matching);

        await Assert.That(named[0].GetMessage())
            .IsEqualTo(
                expected:
                "The function given to Construct does not read its parameter unused, so its result does not hold the "
                + "values of the base");
    }

    // MC0105. A Select on the handle gets the values of the base as Construct does. In the first three
    // samples, the function for Select does not read them. The Select is on the handle, on a Select of the
    // handle, and on a variable that holds the handle. In the fourth sample, the function of the Select and
    // the function of Construct do not read them. The last three give no report: a Select on a handle from
    // Constructor.From, a function that only throws, and a method group.
    [Test]
    public async Task ASelectThatDoesNotReadTheValuesOfTheBaseIsReported()
    {
        IReadOnlyList<Diagnostic> onTheHandle =
            await AnalyzeBody(
                    statements:
                    $"return construct.Select(selector: static _ => new Values()).Construct({Samples.Make});")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> onASelect =
            await AnalyzeBody(
                    statements: $"""
                                 return construct.Select(selector: static values => values)
                                     .Select(selector: static unused => new Values())
                                     .Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> onAVariable =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = construct;
                                 next = next.Select(selector: static _ => new Values());

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> both =
            await AnalyzeBody(
                    statements: """
                                return construct.Select(selector: static first => new Values())
                                    .Construct(constructor: static second => new Thing(values: new Values()));
                                """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> foreign =
            await AnalyzeBody(
                    statements: $"""
                                 _ = Constructor.From(values: 1).Select(selector: static _ => 2);

                                 return construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> onlyThrows =
            await AnalyzeBody(
                    statements: $"""
                                 return construct
                                     .Select<Values>(selector: static _ => throw new InvalidOperationException())
                                     .Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> methodGroup =
            await AnalyzeBody(
                    statements: $"""
                                 return construct.Select(selector: Fresh).Construct({Samples.Make});

                                 static Values Fresh(Values values) => new();
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: onTheHandle))
            .IsEquivalentTo(expected: ["MC0105"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: onTheHandle))
            .IsEquivalentTo(expected: ["_"], ordering: CollectionOrdering.Matching);

        await Assert.That(onTheHandle[0].GetMessage())
            .IsEqualTo(
                expected:
                "The function given to Select does not read its parameter _, so its result does not hold the values "
                + "of the base");

        await Assert.That(Ids(found: onASelect))
            .IsEquivalentTo(expected: ["MC0105"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: onASelect))
            .IsEquivalentTo(expected: ["unused"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: onAVariable))
            .IsEquivalentTo(expected: ["MC0105"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: both))
            .IsEquivalentTo(expected: ["MC0105", "MC0105"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: both))
            .IsEquivalentTo(expected: ["first", "second"], ordering: CollectionOrdering.Matching);

        await Assert.That(both[0].GetMessage()).Contains(expected: "The function given to Select");
        await Assert.That(both[1].GetMessage()).Contains(expected: "The function given to Construct");
        await Assert.That(foreign).IsEmpty();
        await Assert.That(onlyThrows).IsEmpty();
        await Assert.That(methodGroup).IsEmpty();
    }

    // MC0106. The handle as a discard, and the handle with a name that the continuation does not read.
    // The second sample also returns the result of Constructor.From, which is MC0104.
    [Test]
    public async Task AHandleThatIsNotUsedIsReported()
    {
        IReadOnlyList<Diagnostic> discard =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: "(output, _) => Done.Of(value: new Thing(values: new Values()))"))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> named =
            await Analyze(source: Samples.OfBase(continuation: $"(output, construct) => {Samples.Foreign}"))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: discard))
            .IsEquivalentTo(expected: ["MC0106"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: discard))
            .IsEquivalentTo(expected: ["_"], ordering: CollectionOrdering.Matching);

        await Assert.That(discard[0].GetMessage())
            .IsEqualTo(
                expected:
                "The continuation returns a value and does not use its handle _: call Construct or Advance on the "
                + "handle and return the result");

        await Assert.That(Ids(found: named))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: named)[0]).IsEqualTo(expected: "construct");
    }

    // MC0107. The handle given to a helper method, to a type that is not a stage or a handle, and to a
    // field. Each is correct code here, and the rule says only that the analyzer stops.
    [Test]
    public async Task AHandleThatGoesToCodeTheAnalyzerDoesNotReadIsReported()
    {
        IReadOnlyList<Diagnostic> method =
            await Analyze(
                    source: Samples.OfBase(continuation: "(output, construct) => Helpers.Finish(handle: construct)"))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> type =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Holder holder = new(handle: construct);

                                            return holder.Handle.Construct({{Samples.Make}});
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> field =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Helpers.Kept = construct;

                                            return Helpers.Kept.Construct({{Samples.Make}});
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: method))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: method))
            .IsEquivalentTo(expected: ["construct"], ordering: CollectionOrdering.Matching);

        await Assert.That(method[0].Severity).IsEqualTo(expected: DiagnosticSeverity.Info);

        await Assert.That(method[0].GetMessage())
            .IsEqualTo(expected: "The handle construct is given to Finish, and the analyzer cannot follow it there");

        await Assert.That(Ids(found: type)).IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);
        await Assert.That(type[0].GetMessage()).Contains(expected: "is given to the constructor of Holder");

        await Assert.That(Ids(found: field))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(field[0].GetMessage()).Contains(expected: "is stored in Helpers.Kept");
    }

    // A conditional in a declaration gives one of its branches to the variable. Thus, the declaration
    // stores a handle that is a branch, and MC0107 examines that store. In the first two samples, each
    // branch is the handle, and the variable keeps it. In the third, one branch is a different handle.
    // In the fourth, the conditional is an argument. It is the handle, thus MC0107 names the method.
    [Test]
    public async Task AConditionalThatADeclarationStoresIsExaminedAsThatStore()
    {
        const string select = "construct.Select(selector: static values => values)";

        IReadOnlyList<Diagnostic> each =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = Use.Flag ? construct : {select};

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> nested =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next =
                                     Use.Flag ? construct : output.Length > 1 ? {select} : (construct);

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> different =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next =
                                     Use.Flag ? construct : Constructor.From(values: new Values());

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> argument =
            await AnalyzeBody(statements: "return Helpers.Finish(handle: Use.Flag ? construct : construct);")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(each).IsEmpty();
        await Assert.That(nested).IsEmpty();

        await Assert.That(Ids(found: different))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(different[0].GetMessage())
            .IsEqualTo(expected: "The handle construct is stored in next, and the analyzer cannot follow it there");

        await Assert.That(Reports(found: argument))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct is given to Finish, and the analyzer cannot follow it "
                    + "there",
                    "MC0107 on construct: The handle construct is given to Finish, and the analyzer cannot follow it "
                    + "there"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // An assignment stores a conditional as a declaration does. In the first sample, each branch is the
    // handle, and the variable keeps it. In the second, the assignment replaces a different handle, which
    // the rules then do not report. In the third, one branch is a different handle, and the reports are
    // the reports of the same conditional in a declaration.
    [Test]
    public async Task AConditionalThatAnAssignmentStoresIsExaminedAsThatStore()
    {
        const string select = "construct.Select(selector: static values => values)";
        const string other = "Constructor.From(values: new Values())";

        IReadOnlyList<Diagnostic> each =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next;
                                 next = Use.Flag ? construct : {select};

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> replaced =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = {other};
                                 next = Use.Flag ? construct : {select};

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> different =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next;
                                 next = Use.Flag ? construct : {other};

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> declared =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = Use.Flag ? construct : {other};

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(each).IsEmpty();
        await Assert.That(replaced).IsEmpty();

        await Assert.That(Ids(found: different))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: different))
            .IsEquivalentTo(expected: Reports(found: declared), ordering: CollectionOrdering.Matching);
    }

    // A null coalescing and a switch expression give one of their values to the variable, as a
    // conditional does. Thus, MC0107 examines the store of a handle that is an operand of a ?? or the value
    // of an arm. Each sample is a declaration and then the same value in an assignment. A variable whose
    // values are all the handle keeps it. When one value is a different handle, the reports are the reports
    // of a conditional with the same values. A ?? that is an argument is not a store. Its left side is the
    // handle, thus the ?? is the handle and goes to Finish. The handle on its right side is in an expression.
    [Test]
    public async Task ACoalescingAndASwitchExpressionThatAVariableGetsAreExaminedAsThatStore()
    {
        const string select = "construct.Select(selector: static values => values)";
        const string other = "Constructor.From(values: new Values())";
        const string first = $"Constructor<Values>? first = {select};";

        string[] kept =
        [
            "first ?? construct",
            $"first ?? (Use.Flag ? construct : {select})",
            "output.Length switch { 0 => construct, 1 => first.Select(selector: static values => values), _ => first ?? construct }"
        ];

        foreach (string value in kept)
        {
            IReadOnlyList<Diagnostic> declared =
                await AnalyzeBody(
                        statements:
                        $"{first} Constructor<Values> next = {value}; return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            IReadOnlyList<Diagnostic> assigned =
                await AnalyzeBody(
                        statements:
                        $"{first} Constructor<Values> next; next = {value}; return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(declared).IsEmpty().Because(message: value);
            await Assert.That(assigned).IsEmpty().Because(message: value);
        }

        IReadOnlyList<Diagnostic> conditional =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = output.Length == 0 ? construct : {other};

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        string[] different =
        [
            $"Constructor<Values> next = output.Length switch {{ 0 => construct, _ => {other} }};",
            $"Constructor<Values> next; next = output.Length switch {{ 0 => construct, _ => {other} }};",
            $"Constructor<Values> next = (Use.Flag ? {other} : null) ?? construct;",
            $"Constructor<Values> next; next = (Use.Flag ? {other} : null) ?? construct;"
        ];

        await Assert.That(Ids(found: conditional))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);

        foreach (string write in different)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: $"{write} return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Reports(found: found))
                .IsEquivalentTo(expected: Reports(found: conditional), ordering: CollectionOrdering.Matching)
                .Because(message: write);
        }

        IReadOnlyList<Diagnostic> argument =
            await AnalyzeBody(statements: $"{first} return Helpers.Finish(handle: first ?? construct);")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(argument.Select(selector: static diagnostic => diagnostic.GetMessage()))
            .IsEquivalentTo(
                expected:
                [
                    "The handle construct is given to Finish, and the analyzer cannot follow it there",
                    "The handle construct is used in an expression, and the analyzer cannot follow it there"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A handle is never null. Thus, a ?? whose left side is the handle always gives that side, and its right
    // side is not a value of the variable. The left side is the parameter, a Select of it, a cast of it, or
    // a variable whose values are all the handle. The right side can be a conditional.
    [Test]
    public async Task TheRightSideOfACoalescingIsNotAValueWhenTheLeftSideIsTheHandle()
    {
        const string other = "Constructor.From(values: new Values())";

        string[] kept =
        [
            $"Constructor<Values> next = construct ?? {other};",
            $"Constructor<Values> next; next = construct ?? {other};",
            $"Constructor<Values> next = construct.Select(selector: static values => values) ?? {other};",
            $"Constructor<Values> next = (Constructor<Values>?)construct ?? {other};",
            $"Constructor<Values> next = construct ?? (Use.Flag ? {other} : {other});",
            $"Constructor<Values> next = construct; next = next ?? {other};",
            "Constructor<Values> next = construct; "
            + $"for (int i = 0; i < output.Length; i++) {{ next = next ?? {other}; }}"
        ];

        foreach (string write in kept)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: $"{write} return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: write);
        }
    }

    // When the left side of a ?? can be null, the right side is a value of the variable. Here the left side
    // is a variable that is null on one path. Thus, next can hold the handle from Constructor.From.
    [Test]
    public async Task TheRightSideOfACoalescingIsAValueWhenTheLeftSideCanBeNull()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values>? first = Use.Flag ? construct : null;
                                 Constructor<Values> next = first ?? Constructor.From(values: new Values());

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: found))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct is stored in first, and the analyzer cannot follow "
                    + "it there",
                    $"MC0104 on next.Construct({Samples.Make}): The continuation returns the result of a handle "
                    + "from Constructor.From, and not the result of its handle construct"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // The left side of a ?? is never null when each value that it can give is the handle. The left side can
    // be a ??, a conditional, or a switch expression with the handle as each result. A branch that throws
    // gives no value. Thus, the right side is not a value of the variable. The last two samples have the
    // ?? as the instance of Construct.
    [Test]
    public async Task TheRightSideOfACoalescingIsNotAValueWhenEachValueOfTheLeftSideIsTheHandle()
    {
        const string select = "construct.Select(selector: static values => values)";
        const string other = "Constructor.From(values: new Values())";
        const string result = $"return next.Construct({Samples.Make});";

        string[] kept =
        [
            $"Constructor<Values> next = (construct ?? {other}) ?? {other}; {result}",
            $"Constructor<Values> next = (Use.Flag ? construct : {select}) ?? {other}; {result}",
            $"Constructor<Values> next; next = (Use.Flag ? construct : {select}) ?? {other}; {result}",
            $"Constructor<Values> next = (output.Length switch {{ 0 => construct, _ => {select} }}) ?? {other}; {result}",
            $"Constructor<Values> next = (Use.Flag ? construct : ({select} ?? {other})) ?? {other}; {result}",
            "Constructor<Values> next = (Use.Flag ? construct : throw new System.InvalidOperationException()) "
            + $"?? {other}; {result}",
            "Constructor<Values> next = construct; for (int i = 0; i < output.Length; i++) "
            + $"{{ next = (Use.Flag ? next : next.Select(selector: static values => values)) ?? {other}; }} {result}",
            $"return ((construct ?? {other}) ?? {other}).Construct({Samples.Make});",
            $"return ((Use.Flag ? construct : {select}) ?? {other}).Construct({Samples.Make});"
        ];

        foreach (string statements in kept)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: statements);
        }
    }

    // When one value of the left side of a ?? can be null or is a different handle, the right side is a value
    // of the variable. The samples have a branch that is null, a field that can hold any handle or null, and
    // a branch that is a different handle.
    [Test]
    public async Task TheRightSideOfACoalescingIsAValueWhenAValueOfTheLeftSideIsNotTheHandle()
    {
        const string other = "Constructor.From(values: new Values())";

        string[] lefts =
        [
            "(Use.Flag ? construct : null)",
            "(Helpers.Kept ?? construct)",
            $"(Use.Flag ? construct : {other})"
        ];

        foreach (string left in lefts)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(
                        statements:
                        $"Constructor<Values> next = {left} ?? {other}; return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Reports(found: found))
                .IsEquivalentTo(
                    expected:
                    [
                        "MC0107 on construct: The handle construct is stored in next, and the analyzer cannot follow "
                        + "it there",
                        $"MC0104 on next.Construct({Samples.Make}): The continuation returns the result of a handle "
                        + "from Constructor.From, and not the result of its handle construct"
                    ],
                    ordering: CollectionOrdering.Matching)
                .Because(message: left);
        }
    }

    // A ?? whose left side is the handle always gives that side. Thus, the ?? is the handle, as a Select of
    // the handle is. The rules examine a call on it as a call on the handle, and MC0107 examines the use of
    // the ??. Here MC0101 reports Value read from Construct on the ??, and MC0107 names Finish.
    [Test]
    public async Task ACoalescingWhoseLeftSideIsTheHandleIsTheHandle()
    {
        const string other = "Constructor.From(values: new Values())";

        string[] kept =
        [
            $"return (construct ?? {other}).Construct({Samples.Make});",
            $"return (construct.Select(selector: static values => values) ?? {other}).Construct({Samples.Make});",
            $"return (construct ?? {other}).Select(selector: static values => values).Construct({Samples.Make});",
            $"Constructor<Values> next = construct; return (next ?? {other}).Construct({Samples.Make});"
        ];

        foreach (string statements in kept)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: statements);
        }

        IReadOnlyList<Diagnostic> value =
            await AnalyzeBody(
                    statements: $"return Done.Of(value: (construct ?? {other}).Construct({Samples.Make}).Value);")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> argument =
            await AnalyzeBody(statements: $"return Helpers.Finish(handle: construct ?? {other});")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: value)).IsEquivalentTo(expected: ["MC0101"], ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: argument))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct is given to Finish, and the analyzer cannot follow it "
                    + "there"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A ?? whose left side can be null or a different handle is not the handle. Thus, Construct on it is not
    // a call on the handle, and MC0107 reports the handle in it. The samples have a variable that is null on
    // one path, a field, and a conditional with a different handle on the left. In the first and the third,
    // Construct can use the handle from Constructor.From, and MC0104 reports that.
    [Test]
    public async Task ACoalescingWhoseLeftSideIsNotTheHandleIsNotTheHandle()
    {
        const string other = "Constructor.From(values: new Values())";
        const string expression = "is used in an expression";

        (string Statements, string Reason, string[] Ids)[] samples =
        [
            ("Constructor<Values>? first = Use.Flag ? construct : null; "
             + $"return (first ?? {other}).Construct({Samples.Make});",
                "is stored in first",
                ["MC0107", "MC0104"]),
            ($"return (Helpers.Kept ?? construct).Construct({Samples.Make});", expression, ["MC0107"]),
            ($"return ((Use.Flag ? construct : {other}) ?? {other}).Construct({Samples.Make});",
                expression,
                ["MC0104", "MC0107"])
        ];

        foreach ((string statements, string reason, string[] ids) in samples)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: found))
                .IsEquivalentTo(expected: ids, ordering: CollectionOrdering.Matching)
                .Because(message: statements);

            await Assert.That(Reports(found: found))
                .Contains(
                    expected:
                    $"MC0107 on construct: The handle construct {reason}, and the analyzer cannot follow it there")
                .Because(message: statements);
        }
    }

    // A conditional or a switch expression is the handle when each value that it can give is the handle. A
    // branch that throws gives no value. The rules examine a call on it as a call on the handle.
    [Test]
    public async Task AChoiceWhoseEachValueIsTheHandleIsTheHandle()
    {
        const string select = "construct.Select(selector: static values => values)";
        const string fail = "throw new System.InvalidOperationException()";
        const string other = "Constructor.From(values: new Values())";
        const string make = $"Construct({Samples.Make})";

        string[] kept =
        [
            $"return (Use.Flag ? construct : {select}).{make};",
            $"return (output.Length switch {{ 0 => construct, _ => {select} }}).{make};",
            $"return (Use.Flag ? construct : {fail}).{make};",
            $"return (output.Length switch {{ 0 => construct, _ => {fail} }}).{make};",
            $"return (Use.Flag ? construct : output.Length > 1 ? {select} : (construct ?? {other})).{make};",
            $"return (Use.Flag ? construct : {select}).Select(selector: static values => values).{make};",
            $"Constructor<Values> next = (Use.Flag ? construct : {select}).Select(selector: static values => values); "
            + $"return next.{make};",
            $"Constructor<Values> next = construct; return (Use.Flag ? next : {select}).{make};",
            "Constructor<Values> next = construct; for (int i = 0; i < output.Length; i++) "
            + $"{{ next = (Use.Flag ? next : construct).Select(selector: static values => values); }} return next.{make};",
            $"return (Use.Flag ? construct : {select}) is var next ? next.{make} : {fail};",
            $"if ((Use.Flag ? construct : {select}) == null) {{ {fail}; }} return construct.{make};"
        ];

        foreach (string statements in kept)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: statements);
        }
    }

    // MC0101, MC0102, and MC0105 report a call on a conditional or a switch expression that is the handle.
    // MC0107 names the place where that expression goes, for each name of the handle in it.
    [Test]
    public async Task ACallOnAChoiceThatIsTheHandleGetsTheRulesOfTheHandle()
    {
        const string select = "construct.Select(selector: static values => values)";
        const string done = "return Done.Of(value: new Thing(values: new Values()));";

        IEnumerable<string> choices =
        [
            $"(Use.Flag ? construct : {select})",
            $"(output.Length switch {{ 0 => construct, _ => {select} }})"
        ];

        IEnumerable<(string Statements, string[] Expected)> samples =
            choices.SelectMany<string, (string Statements, string[] Expected)>(
                selector: static choice =>
                [
                    ($"return Done.Of(value: {choice}.Construct({Samples.Make}).Value);", ["MC0101"]),
                    ($"{choice}.Construct({Samples.Make}); {done}", ["MC0102"]),
                    ($"return {choice}.Construct(constructor: static _ => new Thing(values: new Values()));", ["MC0105"]),
                    ($"return Helpers.Finish(handle: {choice});", ["MC0107", "MC0107"])
                ]);

        foreach ((string statements, string[] expected) in samples)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: found))
                .IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Matching)
                .Because(message: statements);

            await Assert.That(
                    found.Where(predicate: static diagnostic => diagnostic.Id == "MC0107")
                        .All(
                            predicate: static diagnostic =>
                                diagnostic.GetMessage().Contains(value: "is given to Finish")))
                .IsTrue()
                .Because(message: statements);
        }
    }

    // A base gives its handle to the subsequent step, and the function of Stage.From returns one. Each place
    // can get a conditional that is the handle.
    [Test]
    public async Task AChoiceThatIsTheHandleCanGoToTheNextStep()
    {
        const string select = "construct.Select(selector: static values => values)";

        string[] samples =
        [
            Samples.With(
                code: $$"""
                        public static class Middle
                        {
                            public static bool Flag;

                            public static TResult Create<TResult>(
                                StageContinuation<string, Constructor<Values>, TResult> continuation) =>
                                Base.Create<TResult>(
                                    continuation: (output, construct) =>
                                        continuation(output: output, next: Flag ? construct : {{select}}));
                        }
                        """),
            Samples.With(
                code: $$"""
                        public static class Middle
                        {
                            public static bool Flag;

                            public static TResult Create<TResult>(
                                StageContinuation<string, Stage<int, string, Constructor<Values>>, TResult> continuation) =>
                                Base.Create<TResult>(
                                    continuation: (output, construct) =>
                                        continuation(
                                            output: output,
                                            next: Stage.From<int, string, Constructor<Values>>(
                                                body: input => (Output: $"{input}", Next: Flag ? construct : {{select}}))));
                        }
                        """)
        ];

        foreach (string sample in samples)
        {
            IReadOnlyList<Diagnostic> found =
                await Analyze(source: sample).ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: sample);
        }
    }

    // A conditional, a ??, or a switch expression can be the instance of Construct or of Select. When one of
    // its values comes from Constructor.From, MC0104 reports the result, as it does when a variable holds the
    // same expression. A field can hold any handle, thus it gives no MC0104. A value that the compiler knows
    // cannot occur gives none. In each sample, the expected ids are also the ids of MC0104 for the variable.
    [Test]
    public async Task EachValueOfAChoiceThatIsTheInstanceOfConstructIsRead()
    {
        const string select = "construct.Select(selector: static values => values)";
        const string other = "Constructor.From(values: new Values())";
        const string selected = ".Select(selector: static values => values)";

        (string Value, bool IsForeign)[] samples =
        [
            ($"(Use.Flag ? construct : {other})", true),
            ($"(output.Length switch {{ 0 => construct, _ => {other} }})", true),
            ($"({other} ?? construct)", true),
            ($"(Helpers.Kept ?? {other})", true),
            ($"((Use.Flag ? construct : null) ?? {other})", true),
            ($"((Helpers.Kept ?? construct) ?? {other})", true),
            ($"(Use.Flag ? construct : {other}){selected}", true),
            ($"(Use.Flag ? {select} : output.Length > 1 ? construct : {other}{selected})", true),
            ($"(false ? construct : {other})", true),
            ("(Helpers.Kept ?? construct)", false),
            ("(Use.Flag ? construct : Helpers.Kept!)", false),
            ($"(construct ?? {other})", false),
            ($"((Use.Flag ? construct : {select}) ?? {other})", false),
            ($"(true ? construct : {other})", false),
            ($"(false ? {other} : construct)", false)
        ];

        foreach ((string value, bool isForeign) in samples)
        {
            IReadOnlyList<Diagnostic> direct =
                await AnalyzeBody(statements: $"return {value}.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            IReadOnlyList<Diagnostic> stored =
                await AnalyzeBody(
                        statements: $"Constructor<Values> next = {value}; return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(Ids(found: stored).Contains(value: "MC0104"))
                .IsEqualTo(expected: isForeign)
                .Because(message: $"stored: {value}");

            await Assert.That(Ids(found: direct).Contains(value: "MC0104"))
                .IsEqualTo(expected: isForeign)
                .Because(message: $"direct: {value}");
        }
    }

    // An arm of a switch expression that throws gives no value. The graph of the compiler keeps a write
    // for that arm in a block that cannot run, and the analyzer does not read that write. Thus, the reports
    // are the reports of a conditional with the same values. The samples are the handle and a different
    // handle.
    [Test]
    public async Task AnArmOfASwitchExpressionThatThrowsGivesNoValue()
    {
        const string fail = "throw new System.InvalidOperationException()";

        string[] values = ["construct", "Constructor.From(values: new Values())"];

        foreach (string value in values)
        {
            IReadOnlyList<Diagnostic> conditional =
                await AnalyzeBody(
                        statements: $"""
                                     Constructor<Values> next = output.Length == 0 ? {value} : {fail};

                                     return next.Construct({Samples.Make});
                                     """)
                    .ConfigureAwait(continueOnCapturedContext: false);

            string[] writes =
            [
                $"Constructor<Values> next = output.Length switch {{ 0 => {value}, _ => {fail} }};",
                $"Constructor<Values> next; next = output.Length switch {{ 0 => {value}, _ => {fail} }};"
            ];

            foreach (string write in writes)
            {
                IReadOnlyList<Diagnostic> found =
                    await AnalyzeBody(statements: $"{write} return next.Construct({Samples.Make});")
                        .ConfigureAwait(continueOnCapturedContext: false);

                await Assert.That(Reports(found: found))
                    .IsEquivalentTo(expected: Reports(found: conditional), ordering: CollectionOrdering.Matching)
                    .Because(message: write);
            }
        }

        IReadOnlyList<Diagnostic> kept =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructor<Values> next = output.Length switch { 0 => construct, _ => {{fail}} };

                                  return next.Construct({{Samples.Make}});
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(kept).IsEmpty();
    }

    // The compiler knows that a branch of a conditional with a constant condition cannot run. The analyzer
    // reads no value from that branch, as it reads no write of a variable after a constant condition.
    [Test]
    public async Task ABranchOfAConditionalThatCannotRunGivesNoValue()
    {
        const string other = "Constructor.From(values: new Values())";

        string[] writes =
        [
            $"Constructor<Values> next = true ? construct : {other};",
            $"Constructor<Values> next; next = false ? {other} : construct;"
        ];

        foreach (string write in writes)
        {
            IReadOnlyList<Diagnostic> found =
                await AnalyzeBody(statements: $"{write} return next.Construct({Samples.Make});")
                    .ConfigureAwait(continueOnCapturedContext: false);

            await Assert.That(found).IsEmpty().Because(message: write);
        }

        IReadOnlyList<Diagnostic> different =
            await AnalyzeBody(
                    statements:
                    $"Constructor<Values> next = false ? construct : {other}; return next.Construct({Samples.Make});")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: different))
            .IsEquivalentTo(expected: ["MC0107", "MC0104"], ordering: CollectionOrdering.Matching);
    }

    // MC0107. A tuple that holds the handle is not a return, thus the message names the tuple. The first
    // sample makes the tuple for a deconstruction, and the second keeps the tuple in a variable. A
    // lambda that returns the handle keeps the message of a return.
    [Test]
    public async Task AHandleInATupleIsReportedAsInATuple()
    {
        IReadOnlyList<Diagnostic> deconstruction =
            await AnalyzeBody(
                    statements: $"""
                                 (Constructor<Values> next, int count) = (construct, 1);

                                 return next.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> tuple =
            await AnalyzeBody(
                    statements: $"""
                                 (Constructor<Values> Handle, int Count) pair = (construct, 1);

                                 return pair.Handle.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> returned =
            await AnalyzeBody(
                    statements: $"""
                                 Func<Constructor<Values>> get = () => construct;

                                 return get().Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: deconstruction))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct is put in a tuple, and the analyzer cannot follow it "
                    + "there"
                ],
                ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: tuple))
            .IsEquivalentTo(expected: Reports(found: deconstruction), ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: returned))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct is returned from a lambda, and the analyzer cannot "
                    + "follow it there"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // MC0107. A local function that returns the handle is not a lambda, thus the message names the local
    // function. In the second sample, the continuation is a method that a method group names, and the
    // local function is in that method.
    [Test]
    public async Task AHandleThatALocalFunctionReturnsIsReportedWithTheNameOfTheFunction()
    {
        const string expected =
            "MC0107 on construct: The handle construct is returned from the local function Get, and the analyzer "
            + "cannot follow it there";

        IReadOnlyList<Diagnostic> inALambda =
            await AnalyzeBody(
                    statements: $"""
                                 return Get().Construct({Samples.Make});

                                 Constructor<Values> Get() => construct;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> inAMethod =
            await Analyze(
                    source: Samples.With(
                        code: $$"""
                                public static class Use
                                {
                                    public static Thing Go() => Base.Create<Thing>(continuation: Build);

                                    private static Constructed<Thing> Build(
                                        string output,
                                        Constructor<Values> construct)
                                    {
                                        return Get().Construct({{Samples.Make}});

                                        Constructor<Values> Get()
                                        {
                                            return construct;
                                        }
                                    }
                                }
                                """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: inALambda))
            .IsEquivalentTo(expected: [expected], ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: inAMethod))
            .IsEquivalentTo(expected: [expected], ordering: CollectionOrdering.Matching);
    }

    // MC0107. A lambda holds the handle, and nothing says that its receiver calls it before the
    // receiver returns. The receiver is a method without InstantHandle, a function of a cell, and a
    // variable.
    [Test]
    public async Task AHandleInALambdaThatCanRunLaterIsReported()
    {
        IReadOnlyList<Diagnostic> method =
            await Analyze(
                    source: Samples.OfBase(
                        continuation:
                        $"(output, construct) => Helpers.Later(f: () => construct.Construct({Samples.Make}))"))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> cell =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Constructed<Thing>? made = null;

                                            _ = Cell.Constant(1)
                                                .Map(
                                                    value =>
                                                    {
                                                        made ??= construct.Construct({{Samples.Make}});

                                                        return value;
                                                    });

                                            return made ?? throw new InvalidOperationException();
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> variable =
            await Analyze(
                    source: Samples.OfBase(
                        continuation: $$"""
                                        (output, construct) =>
                                        {
                                            Func<Constructed<Thing>> later = () => construct.Construct({{Samples.Make}});

                                            return later();
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: method))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(method[0].GetMessage())
            .IsEqualTo(
                expected: "The handle construct is in a lambda that is given to Later, which can call it after the "
                          + "continuation returns, and the analyzer cannot follow it there");

        await Assert.That(Ids(found: cell)).IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);
        await Assert.That(cell[0].GetMessage()).Contains(expected: "is in a lambda that is given to Map");

        await Assert.That(Ids(found: variable))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(variable[0].GetMessage()).Contains(expected: "is in a lambda that is not an argument");
    }

    // MC0107. A local function runs where the code uses it. A call by its name runs it there, and a
    // delegate made from it runs where the delegate goes, as a lambda does.
    [Test]
    public async Task AHandleInALocalFunctionIsFollowedToEachUseOfTheFunction()
    {
        const string make = $"Constructed<Thing> Make() => construct.Construct({Samples.Make});";

        IReadOnlyList<Diagnostic> later =
            await AnalyzeBody(statements: $"{make}\nreturn Helpers.Later(f: Make);")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> variable =
            await AnalyzeBody(statements: $"{make}\nFunc<Constructed<Thing>> kept = Make;\nreturn kept();")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> inALambda =
            await AnalyzeBody(statements: $"{make}\nreturn Helpers.Later(f: () => Make());")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> byName =
            await AnalyzeBody(statements: $"{make}\nreturn Make();")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> now =
            await AnalyzeBody(statements: $"{make}\nreturn Helpers.Now(f: Make);")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> recursive =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> Make(int count) =>
                                     count > 0 ? Make(count: count - 1) : construct.Construct({Samples.Make});

                                 return Make(count: 2);
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: later))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: later))
            .IsEquivalentTo(expected: ["construct"], ordering: CollectionOrdering.Matching);

        await Assert.That(later[0].GetMessage())
            .IsEqualTo(
                expected: "The handle construct is in the local function Make, which Later gets and can call after "
                          + "the continuation returns, and the analyzer cannot follow it there");

        await Assert.That(Ids(found: variable))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(variable[0].GetMessage())
            .Contains(expected: "is in the local function Make, which is used as a value that is not an argument");

        await Assert.That(Ids(found: inALambda))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(inALambda[0].GetMessage()).Contains(expected: "is in a lambda that is given to Later");
        await Assert.That(byName).IsEmpty();
        await Assert.That(now).IsEmpty();
        await Assert.That(recursive).IsEmpty();
    }

    // MC0107. A method of the handle as a method group makes a delegate that holds the handle. The delegate
    // runs where it goes, as a lambda does. The first three samples give it to a method without
    // InstantHandle: directly, from a variable that holds the handle, and from a Select. The fourth keeps
    // it in a variable. In the last two, the receiver calls it before the receiver returns: a parameter
    // with InstantHandle, and a member on the list of names.
    [Test]
    public async Task AMethodGroupOfTheHandleIsFollowedAsALambdaIs()
    {
        IReadOnlyList<Diagnostic> later =
            await AnalyzeBody(statements: "return Helpers.MakeLater(make: construct.Construct<Thing>);")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> fromAVariable =
            await AnalyzeBody(
                    statements: """
                                Constructor<Values> next = construct;

                                return Helpers.MakeLater(make: next.Construct<Thing>);
                                """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> fromASelect =
            await AnalyzeBody(
                    statements: """
                                return Helpers.MakeLater(
                                    make: construct.Select(selector: static values => values).Construct<Thing>);
                                """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> variable =
            await AnalyzeBody(
                    statements: """
                                Func<Func<Values, Thing>, Constructed<Thing>> make = construct.Construct<Thing>;
                                _ = Helpers.Later(f: () => make);

                                return make(arg: static values => new Thing(values: values));
                                """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> now =
            await AnalyzeBody(statements: "return Helpers.MakeNow(make: construct.Construct<Thing>);")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> known =
            await AnalyzeBody(
                    statements: $"""
                                 _ = Transaction.Run(f: construct.ToString);

                                 return construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: later))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: later))
            .IsEquivalentTo(expected: ["construct"], ordering: CollectionOrdering.Matching);

        await Assert.That(later[0].GetMessage())
            .IsEqualTo(
                expected: "The handle construct is in the method group Construct, which MakeLater gets and can call "
                          + "after the continuation returns, and the analyzer cannot follow it there");

        await Assert.That(Ids(found: fromAVariable))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: fromAVariable))
            .IsEquivalentTo(expected: ["next"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: fromASelect))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(fromASelect[0].GetMessage())
            .Contains(expected: "is in the method group Construct, which MakeLater gets");

        await Assert.That(Ids(found: variable))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(variable[0].GetMessage())
            .Contains(expected: "is in the method group Construct, which is used as a value that is not an argument");

        await Assert.That(now).IsEmpty();
        await Assert.That(known).IsEmpty();
    }

    // MC0103 and MC0104 read the returns of a local function that the continuation calls by its name. They
    // do this when the value of the call is the result. A variable can hold the value of the call. A call
    // whose value is not the result gives no report. A local function that calls itself ends the search. The
    // last three samples put the local function in a local function, in a lambda that a call runs, and make
    // it generic. The analyzer finds the graph of each. None of the samples uses the handle, which is MC0106.
    [Test]
    public async Task TheReturnsOfALocalFunctionThatGivesTheResultAreRead()
    {
        IReadOnlyList<Diagnostic> foreign =
            await AnalyzeBody(
                    statements: $"""
                                 return Inner();

                                 Constructed<Thing> Inner() => {Samples.Foreign};
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> nullReturn =
            await AnalyzeBody(
                    statements: """
                                return Inner();

                                Constructed<Thing> Inner() => null!;
                                """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> variableInTheFunction =
            await AnalyzeBody(
                    statements: $$"""
                                  return Inner();

                                  Constructed<Thing> Inner()
                                  {
                                      Constructed<Thing> made = {{Samples.Foreign}};

                                      return made;
                                  }
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> variableThatHoldsTheCall =
            await AnalyzeBody(
                    statements: $"""
                                 Constructed<Thing> made = Inner();

                                 return made;

                                 Constructed<Thing> Inner() => {Samples.Foreign};
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> notTheResult =
            await AnalyzeBody(
                    statements: $"""
                                 _ = Inner();

                                 return construct.Construct({Samples.Make});

                                 Constructed<Thing> Inner() => {Samples.Foreign};
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> callsItself =
            await AnalyzeBody(
                    statements: $"""
                                 return Inner(count: 3);

                                 Constructed<Thing> Inner(int count) =>
                                     count > 0 ? Inner(count: count - 1) : {Samples.Foreign};
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> inALocalFunction =
            await AnalyzeBody(
                    statements: $$"""
                                  return Outer();

                                  Constructed<Thing> Outer()
                                  {
                                      return Inner();

                                      Constructed<Thing> Inner()
                                      {
                                          Constructed<Thing> made = {{Samples.Foreign}};

                                          return made;
                                      }
                                  }
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> inALambda =
            await AnalyzeBody(
                    statements: $$"""
                                  return Transaction.Run(
                                      f: () =>
                                      {
                                          return Inner();

                                          Constructed<Thing> Inner()
                                          {
                                              Constructed<Thing> made = {{Samples.Foreign}};

                                              return made;
                                          }
                                      });
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> generic =
            await AnalyzeBody(
                    statements: $$"""
                                  return Inner<int>();

                                  Constructed<Thing> Inner<T>()
                                  {
                                      Constructed<Thing> made = {{Samples.Foreign}};

                                      return made;
                                  }
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: foreign))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: nullReturn))
            .IsEquivalentTo(expected: ["MC0106", "MC0103"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: nullReturn))
            .IsEquivalentTo(expected: ["construct", "null"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: variableInTheFunction))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: variableInTheFunction))
            .IsEquivalentTo(expected: ["construct", "made"], ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: variableThatHoldsTheCall))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(notTheResult).IsEmpty();

        await Assert.That(Ids(found: callsItself))
            .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

        IReadOnlyList<Diagnostic>[] inOtherFunctions = [inALocalFunction, inALambda, generic];

        foreach (IReadOnlyList<Diagnostic> found in inOtherFunctions)
        {
            await Assert.That(Ids(found: found))
                .IsEquivalentTo(expected: ["MC0106", "MC0104"], ordering: CollectionOrdering.Matching);

            await Assert.That(Covered(found: found))
                .IsEquivalentTo(expected: ["construct", "made"], ordering: CollectionOrdering.Matching);
        }
    }

    // MC0107 and MC0104. A pattern at the top of a test that declares a variable stores the value that it
    // tests in the variable, as a declaration does. A pattern that declares no variable only tests the value.
    [Test]
    public async Task APatternThatDeclaresAVariableStoresTheValueThatItTests()
    {
        const string fail = "throw new InvalidOperationException();";

        IReadOnlyList<Diagnostic> isVar =
            await AnalyzeBody(statements: $"if (construct is var h)\n{{\nreturn Helpers.Finish(handle: h);\n}}\n{fail}")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> property =
            await AnalyzeBody(
                    statements: $"if (construct is {{ }} h)\n{{\nreturn Helpers.Finish(handle: h);\n}}\n{fail}")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> both =
            await AnalyzeBody(
                    statements:
                    $"if (construct is var h and not null)\n{{\nreturn Helpers.Finish(handle: h);\n}}\n{fail}")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> switchExpression =
            await AnalyzeBody(statements: "return construct switch { var h => Helpers.Finish(handle: h) };")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> switchStatement =
            await AnalyzeBody(
                    statements: $"switch (construct)\n{{\ncase var h:\nreturn Helpers.Finish(handle: h);\n}}\n{fail}")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> kept =
            await AnalyzeBody(
                    statements:
                    $"if (construct is var h)\n{{\nreturn h.Construct({Samples.Make});\n}}\n{fail}")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> keptBySwitch =
            await AnalyzeBody(statements: $"return construct switch {{ var h => h.Construct({Samples.Make}) }};")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> tested =
            await AnalyzeBody(
                    statements:
                    $"if (construct is null)\n{{\n{fail}\n}}\nreturn construct.Construct({Samples.Make});")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> foreign =
            await AnalyzeBody(
                    statements: $$"""
                                  if (Constructor.From(values: new Thing(values: new Values())) is var other)
                                  {
                                      return other.Construct(constructor: static thing => thing);
                                  }

                                  return construct.Construct({{Samples.Make}});
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        foreach (IReadOnlyList<Diagnostic> found in new[] { isVar, property, both, switchExpression, switchStatement })
        {
            await Assert.That(Ids(found: found))
                .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

            await Assert.That(Covered(found: found))
                .IsEquivalentTo(expected: ["h"], ordering: CollectionOrdering.Matching);

            await Assert.That(found[0].GetMessage())
                .IsEqualTo(
                    expected: "The handle construct is given to Finish, and the analyzer cannot follow it there");
        }

        await Assert.That(kept).IsEmpty();
        await Assert.That(keptBySwitch).IsEmpty();
        await Assert.That(tested).IsEmpty();

        await Assert.That(Ids(found: foreign))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);
    }

    // A method group of a local function gives the returns of the function, as a lambda that calls it does. A
    // call can get it directly, in new, or in a variable, and a call of the variable runs it. The local
    // function can be generic. None of the samples uses the handle, which is MC0106.
    [Test]
    [Arguments("return Transaction.Run(Inner);")]
    [Arguments("return Helpers.Later(f: Inner);")]
    [Arguments("return Transaction.Run(new Func<Constructed<Thing>>(Inner));")]
    [Arguments("Func<Constructed<Thing>> make = Inner;\nreturn make();")]
    [Arguments("Func<Constructed<Thing>> make = Inner;\nreturn Transaction.Run(make);")]
    [Arguments("Constructed<Thing> made = Transaction.Run(Inner);\nreturn made;")]
    [Arguments("return Transaction.Run(Generic<int>);")]
    public async Task TheReturnsOfALocalFunctionInAMethodGroupAreRead(string use)
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $$"""
                                  {{use}}

                                  Constructed<Thing> Inner()
                                  {
                                      if (Use.Flag)
                                      {
                                          return null!;
                                      }

                                      return {{Samples.Foreign}};
                                  }

                                  Constructed<Thing> Generic<T>()
                                  {
                                      if (Use.Flag)
                                      {
                                          return null!;
                                      }

                                      return {{Samples.Foreign}};
                                  }
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0106", "MC0103", "MC0104"], ordering: CollectionOrdering.Matching);
    }

    // No report for a method group whose function does not give the result: the variable is not run, the
    // function returns a different type, or the value of the call is not the result. A method group that is a
    // continuation is read for its own handle only, so its return is reported one time.
    [Test]
    public async Task ALocalFunctionInAMethodGroupThatIsNotTheResultIsNotRead()
    {
        IReadOnlyList<Diagnostic> notRun =
            await AnalyzeBody(
                    statements: $"""
                                 Func<Constructed<Thing>> kept = Inner;
                                 _ = Transaction.Run(Inner);
                                 _ = Transaction.Run(Other);

                                 return construct.Construct({Samples.Make});

                                 Constructed<Thing> Inner() => {Samples.Foreign};
                                 Constructed<Thing>? Other() => null;
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> next =
            await Analyze(
                    source: Samples.OfStaged(
                        continuation: $$"""
                                        (output, stage) =>
                                        {
                                            return stage.Advance<Thing>(input: 1, continuation: Next);

                                            Constructed<Thing> Next(string second, Constructor<Values> construct)
                                            {
                                                _ = construct.ToString();

                                                return {{Samples.Foreign}};
                                            }
                                        }
                                        """))
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(notRun).IsEmpty();

        await Assert.That(Reports(found: next))
            .IsEquivalentTo(
                expected:
                [
                    $"MC0104 on {Samples.Foreign}: The continuation returns the result of a handle from "
                    + "Constructor.From, and not the result of its handle construct"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A not at the top of a pattern does not change the value that the variable gets. The code can read the
    // variable only where the pattern in the not matches, and there it holds the value that the is tests.
    // That is also so for two nots, and for a not with an and in it.
    [Test]
    [Arguments("made is not { } r")]
    [Arguments("made is not Constructed<Thing> r")]
    [Arguments("made is not ({ } r and { Value: not null })")]
    [Arguments("Use.Flag || made is not { } r")]
    [Arguments("!(made is not (not { } r))")]
    public async Task AVariableOfANegatedPatternGetsTheTestedValue(string test)
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $$"""
                                  _ = construct.ToString();
                                  Constructed<Thing>? made = {{Samples.Foreign}};

                                  if ({{test}})
                                  {
                                      throw new InvalidOperationException();
                                  }

                                  return r;
                                  """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0104"], ordering: CollectionOrdering.Matching);

        await Assert.That(Covered(found: found)).IsEquivalentTo(expected: ["r"], ordering: CollectionOrdering.Matching);
    }

    // The variable of a negated pattern holds the handle, thus the rules follow the handle in it. The first
    // sample gives it to a helper, the second does not use the result of Construct, and the third is correct.
    [Test]
    public async Task AVariableOfANegatedPatternIsTheHandle()
    {
        const string guard = "if (construct is not { } h)\n{\nthrow new InvalidOperationException();\n}\n";

        IReadOnlyList<Diagnostic> leaves =
            await AnalyzeBody(statements: $"{guard}return Helpers.Finish(handle: h);")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> notUsed =
            await AnalyzeBody(
                    statements:
                    $"{guard}_ = h.Construct({Samples.Make});\nreturn Done.Of(value: new Thing(values: new Values()));")
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> kept =
            await AnalyzeBody(statements: $"{guard}return h.Construct({Samples.Make});")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: leaves))
            .IsEquivalentTo(
                expected:
                ["MC0107 on h: The handle construct is given to Finish, and the analyzer cannot follow it there"],
                ordering: CollectionOrdering.Matching);

        await Assert.That(Ids(found: notUsed))
            .IsEquivalentTo(expected: ["MC0102"], ordering: CollectionOrdering.Matching);

        await Assert.That(kept).IsEmpty();
    }

    // The variable gets a member of the value and not the value, or the pattern matches one of two sides.
    // The compiler refuses the second, but an editor analyzes the code while the user types it. The
    // analyzer does not know the value, thus it reports nothing.
    [Test]
    [Arguments("held is not { Made: { } r }", new string[0])]
    [Arguments("held is not (null or { Made: { } r })", new[] { "CS8780", "CS0165" })]
    [Arguments("held.Made is not (null or { } r)", new[] { "CS8518", "CS8780", "CS0165" })]
    public async Task AVariableOfANegatedPatternWithoutTheTestedValueIsNotFollowed(string test, string[] errors)
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzerHarness.Analyze(
                    analyzer: new ContinuationAnalyzer(),
                    source: Samples.OfBase(
                                continuation: $$"""
                                                (output, construct) =>
                                                {
                                                    _ = construct.ToString();
                                                    Held held = new(made: {{Samples.Foreign}});

                                                    if ({{test}})
                                                    {
                                                        throw new InvalidOperationException();
                                                    }

                                                    return r;
                                                }
                                                """)
                            + """

                              public sealed class Held(in Constructed<Thing> made)
                              {
                                  public Constructed<Thing> Made { get; } = made;
                              }
                              """,
                    errors: errors)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // The parameter gets a new value, and the analyzer does not follow it after that. One MC0107 marks the
    // place, and not a second one for the handle on the right side. The new value can be a Select of the
    // handle, which is correct code, or a different handle.
    [Test]
    [Arguments("construct = construct.Select(selector: static values => values);", "gets a new value in an assignment")]
    [Arguments("construct = Constructor.From(values: new Values());", "gets a new value in an assignment")]
    [Arguments(
        "construct = construct ?? throw new InvalidOperationException();",
        "gets a new value in an assignment")]
    [Arguments("construct = Use.Flag ? construct : Use.Get();", "gets a new value in an assignment")]
    [Arguments("(construct, _) = (Use.Get(), 1);", "gets a new value in an assignment")]
    [Arguments("Use.Take(handle: out construct);", "can get a new value in the call to Take")]
    [Arguments("Use.Change(handle: ref construct);", "can get a new value in the call to Change")]
    [Arguments("_ = new Use.Maker(handle: ref construct);", "can get a new value in the call to the constructor of Maker")]
    public async Task ANewValueForTheHandleParameterIsReportedOneTime(string write, string reason)
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeWrites(statements: $"{write}\nreturn construct.Construct({Samples.Make});")
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: found))
            .IsEquivalentTo(
                expected:
                [$"MC0107 on construct: The handle construct {reason}, and the analyzer cannot follow it there"],
                ordering: CollectionOrdering.Matching);
    }

    // After the new value, the parameter is not the handle: a result that is not used, a Value, and a call
    // to a helper give no report. A loop and a goto can run the write before a read that comes before it in
    // the code. A lambda or a local function can run at any time.
    [Test]
    [Arguments(
        """
        Constructed<Thing> made = construct.Construct(constructor: static values => new Thing(values: values));
        construct = Use.Get();
        _ = construct.Construct(constructor: static values => new Thing(values: values));

        return made;
        """)]
    [Arguments(
        """
        construct = Use.Get();
        Constructor<Values> next = construct;
        _ = next.Construct(constructor: static values => new Thing(values: values)).Value;

        return Helpers.Finish(handle: construct);
        """)]
    [Arguments(
        """
        for (int index = 0; index < 2; index++)
        {
            _ = construct.Construct(constructor: static values => new Thing(values: values));
            construct = Use.Get();
        }

        return Use.Get().Construct(constructor: static values => new Thing(values: values));
        """)]
    [Arguments(
        """
        again:
        _ = construct.Construct(constructor: static values => new Thing(values: values));
        construct = Use.Get();

        if (Use.Flag)
        {
            goto again;
        }

        return Use.Get().Construct(constructor: static values => new Thing(values: values));
        """)]
    [Arguments(
        """
        Action drop = () => _ = construct.Construct(constructor: static values => new Thing(values: values));
        construct = Use.Get();
        drop();

        return Use.Get().Construct(constructor: static values => new Thing(values: values));
        """)]
    [Arguments(
        """
        Transaction.RunVoid(() => construct = Use.Get());
        _ = construct.Construct(constructor: static values => new Thing(values: values));

        return Use.Get().Construct(constructor: static values => new Thing(values: values));
        """)]
    public async Task TheHandleParameterIsNotTheHandleAfterItGetsANewValue(string statements)
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzeWrites(statements: statements).ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: found))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct gets a new value in an assignment, and the analyzer "
                    + "cannot follow it there"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // Before the new value, the parameter is the handle, and each rule applies to it. The right side of the
    // assignment is before the new value too.
    [Test]
    public async Task TheHandleParameterIsTheHandleBeforeItGetsANewValue()
    {
        IReadOnlyList<Diagnostic> before =
            await AnalyzeWrites(
                    statements: $"""
                                 _ = construct.Construct({Samples.Make});
                                 construct = Use.Get();

                                 return construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        IReadOnlyList<Diagnostic> rightSide =
            await AnalyzeWrites(
                    statements: $"""
                                 construct = Use.Wrap(handle: construct);

                                 return construct.Construct({Samples.Make});
                                 """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: before))
            .IsEquivalentTo(expected: ["MC0102", "MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(Reports(found: rightSide))
            .IsEquivalentTo(
                expected:
                [
                    "MC0107 on construct: The handle construct gets a new value in an assignment, and the analyzer "
                    + "cannot follow it there",
                    "MC0107 on construct: The handle construct is given to Wrap, and the analyzer cannot follow it "
                    + "there"
                ],
                ordering: CollectionOrdering.Matching);
    }

    // A member of a C# 14 extension block has the handle as its instance, as a member of the handle does. It
    // is code that the analyzer does not follow, as an extension method with a this parameter is. Each
    // sample gets the report that the same use of such a method gets.
    [Test]
    [Arguments("return construct.Finish();", "construct", "is given to Finish")]
    [Arguments(
        "return construct.Same.Construct(constructor: static values => new Thing(values: values));",
        "construct",
        "is given to Same")]
    [Arguments(
        "return construct.Select(selector: static values => values).Finish();",
        "construct",
        "is given to Finish")]
    [Arguments("Constructor<Values> next = construct;\nreturn next.Finish();", "next", "is given to Finish")]
    [Arguments(
        "return Helpers.Later(f: construct.Finish);",
        "construct",
        "is in the method group Finish, which Later gets and can call after the continuation returns")]
    public async Task AMemberOfAnExtensionBlockThatGetsTheHandleIsReported(
        string statements,
        string covered,
        string reason)
    {
        IReadOnlyList<Diagnostic> found =
            await Analyze(
                    source: Samples.OfBase(continuation: $"(output, construct) =>\n{{\n{statements}\n}}")
                            + """

                              public static class HandleExtensions
                              {
                                  extension(Constructor<Values> handle)
                                  {
                                      public Constructor<Values> Same => handle;

                                      public Constructed<Thing> Finish() => Helpers.Finish(handle: handle);
                                  }
                              }
                              """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: found))
            .IsEquivalentTo(
                expected:
                [$"MC0107 on {covered}: The handle construct {reason}, and the analyzer cannot follow it there"],
                ordering: CollectionOrdering.Matching);
    }

    // The extension block is in a compiled library, where the compiler reads it from the metadata.
    [Test]
    public async Task AMemberOfAnExtensionBlockInALibraryIsReported()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzerHarness.Analyze(
                    analyzer: new ContinuationAnalyzer(),
                    source: Samples.OfBase(
                        continuation: $"(output, construct) => construct.Same().Construct({Samples.Make})"),
                    library: """
                             using MorseCode.StagedConstruction;

                             public static class HandleExtensions
                             {
                                 extension<T>(Constructor<T> handle)
                                 {
                                     public Constructor<T> Same() => handle;
                                 }
                             }
                             """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Reports(found: found))
            .IsEquivalentTo(
                expected:
                ["MC0107 on construct: The handle construct is given to Same, and the analyzer cannot follow it there"],
                ordering: CollectionOrdering.Matching);
    }

    // The attribute is conditional, and a library that does not define its symbol does not have it in
    // its assembly. The analyzer then cannot read it, and it reports the lambda. This is why it knows
    // the members of SodaFlow by name.
    [Test]
    public async Task InstantHandleInACompiledLibraryIsNotRead()
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzerHarness.Analyze(
                    analyzer: new ContinuationAnalyzer(),
                    source: Samples.OfBase(
                        continuation:
                        $"(output, construct) => Library.Now(f: () => construct.Construct({Samples.Make}))"),
                    library: """
                             using System;
                             using JetBrains.Annotations;

                             public static class Library
                             {
                                 public static T Now<T>([InstantHandle] Func<T> f) => f();
                             }
                             """)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(found[0].GetMessage()).Contains(expected: "is in a lambda that is given to Now");
    }

    // The compiler of WPF in the .NET SDK has the ids from MC1000 for its messages. A NoWarn or a severity for an id that
    // both have acts on the two of them. Thus, no rule has an id from MC1000.
    [Test]
    public async Task NoRuleHasAnIdOfTheWpfCompiler()
    {
        IEnumerable<string> ids =
            new ContinuationAnalyzer().SupportedDiagnostics.Select(selector: static rule => rule.Id);

        await Assert.That(ids.Where(predicate: static id => !id.StartsWith(value: "MC0", comparisonType: StringComparison.Ordinal)))
            .IsEmpty();
    }

    // Each rule is a warning, but not MC0107. That one reports where the analyzer stops, and it is information.
    [Test]
    public async Task TheRulesHaveTheirSeverities()
    {
        Dictionary<string, DiagnosticSeverity> severities =
            new ContinuationAnalyzer().SupportedDiagnostics.ToDictionary(
                keySelector: static rule => rule.Id,
                elementSelector: static rule => rule.DefaultSeverity);

        await Assert.That(severities.Keys.OrderBy(keySelector: static id => id))
            .IsEquivalentTo(
                expected: ["MC0101", "MC0102", "MC0103", "MC0104", "MC0105", "MC0106", "MC0107", "MC0108"],
                ordering: CollectionOrdering.Matching);

        await Assert.That(
                severities.Where(predicate: static pair => pair.Value == DiagnosticSeverity.Info)
                    .Select(selector: static pair => pair.Key))
            .IsEquivalentTo(expected: ["MC0107"], ordering: CollectionOrdering.Matching);

        await Assert.That(severities.Values.Count(predicate: static severity => severity == DiagnosticSeverity.Warning))
            .IsEqualTo(expected: 7);
    }

    // Each sample has a local variable that reads its own value in its declaration. That does not compile,
    // but an editor analyzes the code while the user types it. The search for the source of the handle must
    // stop. The time limit makes the test fail if the search does not stop. The continuation does not use
    // its handle, which is MC0106.
    [Test]
    [Timeout(timeoutInMilliseconds: 60_000)]
    [Arguments("Constructor<Values> other = other.Select(selector: static values => values);")]
    [Arguments("Constructor<Values> other = other;")]
    public async Task ALocalVariableThatReadsItselfEndsTheAnalysis(
        string declaration,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Diagnostic> found =
            await AnalyzerHarness.Analyze(
                    analyzer: new ContinuationAnalyzer(),
                    source: Samples.OfBase(
                        continuation:
                        $"(output, construct) => {{ {declaration} return other.Construct({Samples.Make}); }}"),
                    errors: ["CS0165"],
                    cancellationToken: cancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(Ids(found: found))
            .IsEquivalentTo(expected: ["MC0106"], ordering: CollectionOrdering.Matching);
    }

    // Each case of a switch in a loop gives the variable a Select of its own value. Thus, each write can get
    // to each read, and each value of a read is a Select of a different read. The analyzer must find out if
    // each read is the handle without a search of each order of the writes. With the larger number of cases,
    // a search of each order does not end in the time limit. The smaller number is the shape of the
    // measurements, and a search of each order can end in the time limit for it. The variable is the handle
    // at each read, thus no rule reports.
    [Test]
    [Timeout(timeoutInMilliseconds: 60_000)]
    [Arguments(10)]
    [Arguments(16)]
    public async Task AVariableThatEachCaseOfASwitchInALoopSelectsEndsTheAnalysis(
        int cases,
        CancellationToken cancellationToken)
    {
        string writes =
            string.Join(
                separator: "\n",
                values: Enumerable.Range(start: 0, count: cases)
                    .Select(
                        selector: static index =>
                            $"case {index}: next = next.Select(selector: static values => values); break;"));

        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $$"""
                                  Constructor<Values> next = construct;

                                  for (int step = 0; step < output.Length; step++)
                                  {
                                      switch (step)
                                      {
                                          {{writes}}
                                      }
                                  }

                                  return next.Construct({{Samples.Make}});
                                  """,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // Each branch of each if statement gives the variable a Select of its own value. Thus, two writes can
    // get to each read after the first if statement. A search that follows each path through the if
    // statements takes two times as long for each added statement. It does not end in the time limit.
    [Test]
    [Timeout(timeoutInMilliseconds: 60_000)]
    public async Task AVariableThatEachBranchOfManyIfStatementsSelectsEndsTheAnalysis(
        CancellationToken cancellationToken)
    {
        string writes =
            string.Join(
                separator: "\n",
                values: Enumerable.Repeat(
                    element: """
                             if (Use.Flag)
                             {
                                 next = next.Select(selector: static values => values);
                             }
                             else
                             {
                                 next = next.Select(selector: static other => other);
                             }
                             """,
                    count: 40));

        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = construct;
                                 {writes}

                                 return next.Construct({Samples.Make});
                                 """,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // Generated code can have a long sequence of statements that each give the variable a Select of its
    // own value. A search that calls itself for each statement uses all of the stack, and the compiler
    // stops. A rule that finds the writes of each read again for each statement does not end in the time
    // limit. The variable is the handle at each read, thus no rule reports.
    [Test]
    [Timeout(timeoutInMilliseconds: 60_000)]
    public async Task ALongSequenceOfSelectsOfOneVariableDoesNotUseAllOfTheStack(CancellationToken cancellationToken)
    {
        string writes =
            string.Join(
                separator: "\n",
                values: Enumerable.Repeat(
                    element: "next = next.Select(selector: static values => values);",
                    count: 3_000));

        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next = construct;
                                 {writes}

                                 return next.Construct({Samples.Make});
                                 """,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // Generated code can copy the handle through a long sequence of variables, each from the variable
    // before it. A search that calls itself for each variable uses all of the stack, and the compiler stops.
    // Each variable is the handle, thus no rule reports.
    [Test]
    [Timeout(timeoutInMilliseconds: 60_000)]
    public async Task ALongSequenceOfCopiesOfTheHandleDoesNotUseAllOfTheStack(CancellationToken cancellationToken)
    {
        string copies =
            string.Join(
                separator: "\n",
                values: Enumerable.Range(start: 1, count: 3_000)
                    .Select(selector: static index => $"Constructor<Values> next{index} = next{index - 1};"));

        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next0 = construct;
                                 {copies}

                                 return next3000.Construct({Samples.Make});
                                 """,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // Each variable in a long sequence of copies has a read. A search that follows the sequence to its
    // start for each read does not end in the time limit. Its time increases with the square of the
    // length. Each variable is the handle, thus no rule reports.
    [Test]
    [Timeout(timeoutInMilliseconds: 60_000)]
    public async Task ALongSequenceOfCopiesOfTheHandleIsFollowedOneTime(CancellationToken cancellationToken)
    {
        string copies =
            string.Join(
                separator: "\n",
                values: Enumerable.Range(start: 1, count: 20_000)
                    .Select(selector: static index => $"Constructor<Values> next{index} = next{index - 1};"));

        IReadOnlyList<Diagnostic> found =
            await AnalyzeBody(
                    statements: $"""
                                 Constructor<Values> next0 = construct;
                                 {copies}

                                 return next20000.Construct({Samples.Make});
                                 """,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        await Assert.That(found).IsEmpty();
    }

    // A stage whose continuation advances it. Through the function of Transaction.Run, the continuation of
    // the stage returns the result of its own handle on one path. On the other path, it returns the given
    // value.
    private static string InnerContinuation(string otherPath) =>
        $"""
         (output, stage) =>
             stage.Advance(
                 input: 1,
                 continuation: static (second, construct) =>
                     Transaction.Run(f: () => second.Length > 0 ? construct.Construct({Samples.Make}) : {otherPath}))
         """;

    private static Task<IReadOnlyList<Diagnostic>> Analyze(
        string source,
        CancellationToken cancellationToken = default) =>
        AnalyzerHarness.Analyze(
            analyzer: new ContinuationAnalyzer(),
            source: source,
            cancellationToken: cancellationToken);

    // Compiles the files into one compilation, and gives what the analyzer reports. The harness compiles
    // one file.
    private static async Task<IReadOnlyList<Diagnostic>> AnalyzeFiles(IEnumerable<string> files, string? project)
    {
        ImmutableArray<Diagnostic> found =
            await CompileFiles(files: files, project: project)
                .WithAnalyzers(analyzers: [new ContinuationAnalyzer()])
                .GetAnalyzerDiagnosticsAsync()
                .ConfigureAwait(continueOnCapturedContext: false);

        return [.. found.OrderBy(keySelector: static diagnostic => diagnostic.Location.SourceSpan.Start)];
    }

    // What an editor gets for each file: a new analysis of the file alone. It gives the reports that are
    // local to the file and the reports that are not.
    private static async Task<IReadOnlyList<(IReadOnlyList<Diagnostic> Local, IReadOnlyList<Diagnostic> Other)>>
        AnalyzeEachFile(IEnumerable<string> files)
    {
        CSharpCompilation compilation = CompileFiles(files: files, project: null);
        List<(IReadOnlyList<Diagnostic> Local, IReadOnlyList<Diagnostic> Other)> each = [];

        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            AnalysisResult result =
                await compilation.WithAnalyzers(analyzers: [new ContinuationAnalyzer()])
                    .GetAnalysisResultAsync(
                        model: compilation.GetSemanticModel(syntaxTree: tree),
                        filterSpan: null,
                        cancellationToken: CancellationToken.None)
                    .ConfigureAwait(continueOnCapturedContext: false);

            IEnumerable<Diagnostic> local =
                result.SemanticDiagnostics.TryGetValue(
                    key: tree,
                    value: out ImmutableDictionary<DiagnosticAnalyzer, ImmutableArray<Diagnostic>>? byAnalyzer)
                    ? byAnalyzer.Values.SelectMany(selector: static found => found)
                    : [];

            each.Add(
                item: (
                    [.. local.OrderBy(keySelector: static diagnostic => diagnostic.Location.SourceSpan.Start)],
                    [.. result.CompilationDiagnostics.Values.SelectMany(selector: static found => found)]));
        }

        return each;
    }

    // Compiles the files into one compilation. With a project, the compilation references the compilation
    // of that source, and not a compiled assembly. Each compilation must have no error.
    private static CSharpCompilation CompileFiles(IEnumerable<string> files, string? project)
    {
        CSharpCompilation? referenced = project is null ? null : Compile(name: "Project", files: [project]);

        return Compile(name: "Sample", files: files, referenced: referenced?.ToMetadataReference());

        static CSharpCompilation Compile(string name, IEnumerable<string> files, MetadataReference? referenced = null)
        {
            CSharpCompilation compiled =
                CSharpCompilation.Create(
                    assemblyName: name,
                    syntaxTrees: files.Select(
                        selector: static text => CSharpSyntaxTree.ParseText(
                            text: text,
                            options: new CSharpParseOptions(languageVersion: LanguageVersion.Preview))),
                    references: referenced is null
                        ? AnalyzerHarness.Platform
                        : AnalyzerHarness.Platform.Add(item: referenced),
                    options: new CSharpCompilationOptions(
                        outputKind: OutputKind.DynamicallyLinkedLibrary,
                        nullableContextOptions: NullableContextOptions.Enable));

            Diagnostic? error =
                compiled.GetDiagnostics()
                    .FirstOrDefault(predicate: static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

            return error is null
                ? compiled
                : throw new InvalidOperationException(message: $"{name} does not compile: {error}");
        }
    }

    // A continuation of a base whose body is the statements. A test with a time limit gives its own token.
    private static Task<IReadOnlyList<Diagnostic>> AnalyzeBody(
        string statements,
        CancellationToken cancellationToken = default) =>
        Analyze(
            source: Samples.OfBase(continuation: $"(output, construct) =>\n{{\n{statements}\n}}"),
            cancellationToken: cancellationToken);

    // A continuation whose statements can give its parameter a new value with the members of Use.
    private static Task<IReadOnlyList<Diagnostic>> AnalyzeWrites(string statements) =>
        Analyze(
            source: Samples.With(
                code: $$"""
                        public static class Use
                        {
                            public static bool Flag;

                            public static Thing Go() =>
                                Base.Create(
                                    continuation: (output, construct) =>
                                    {
                                        {{statements}}
                                    });

                            public static Constructor<Values> Get() => Constructor.From(values: new Values());

                            public static Constructor<Values> Wrap(Constructor<Values> handle) => handle;

                            public static void Take(out Constructor<Values> handle) => handle = Get();

                            public static void Change(ref Constructor<Values> handle) => handle = Get();

                            public sealed class Maker
                            {
                                public Maker(ref Constructor<Values> handle) => handle = Get();
                            }
                        }
                        """));

    private static List<string> Ids(IEnumerable<Diagnostic> found) =>
    [
        .. found.Select(selector: static diagnostic => diagnostic.Id)
    ];

    // The rule, the covered text, and the message of each report, in the order of the source.
    private static List<string> Reports(IReadOnlyList<Diagnostic> found) =>
    [
        .. Ids(found: found)
            .Zip(second: Covered(found: found), resultSelector: static (id, covered) => $"{id} on {covered}: ")
            .Zip(
                second: found.Select(selector: static diagnostic => diagnostic.GetMessage()),
                resultSelector: static (report, message) => report + message)
    ];

    // The text that each report covers, in the order of the source.
    private static List<string> Covered(IEnumerable<Diagnostic> found) =>
    [
        .. found.Select(
            selector: static diagnostic =>
                diagnostic.Location.SourceTree?.GetText().ToString(span: diagnostic.Location.SourceSpan)
                ?? string.Empty)
    ];
}
