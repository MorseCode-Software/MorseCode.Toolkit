using System;
using System.Threading.Tasks;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.StagedConstruction.Tests;

/// <summary>
///     Checks that a handle gives the value of its own result, and refuses each other result.
/// </summary>
public sealed class UnwrapTests
{
    [Test]
    public async Task UnwrapGivesTheValueOfTheResultOfTheHandle()
    {
        object made = new();
        Constructor<int> construct = Constructor.From(values: 1);
        Constructed<object> result = construct.Construct(constructor: _ => made);

        object first = construct.Unwrap(result: result);
        object second = construct.Unwrap(result: result);

        await Assert.That(first).IsSameReferenceAs(expected: made);
        await Assert.That(second).IsSameReferenceAs(expected: made);
    }

    // The two values are equal, and a struct has no instance. Only the result itself tells the two handles apart.
    [Test]
    public async Task UnwrapRefusesAnEqualValueOfADifferentHandle()
    {
        Constructor<int> construct = Constructor.From(values: 1);
        _ = construct.Construct(constructor: static values => values);
        Constructed<int> other = Constructor.From(values: 1).Construct(constructor: static values => values);

        Exception caught = Catching.Catch(action: () => _ = construct.Unwrap(result: other));

        await Assert.That(caught).IsTypeOf<InvalidOperationException>();
        await Assert.That(caught.Message).Contains(expected: "a result of a different handle");
    }

    [Test]
    public async Task UnwrapRefusesNull()
    {
        Constructor<int> construct = Constructor.From(values: 1);
        _ = construct.Construct(constructor: static values => values);

        Exception caught = Catching.Catch(action: () => _ = construct.Unwrap<int>(result: null));

        await Assert.That(caught).IsTypeOf<InvalidOperationException>();
        await Assert.That(caught.Message).Contains(expected: "returned null");
    }

    // A call that fails does not use the handle.
    [Test]
    public async Task UnwrapBeforeConstructRefusesAndDoesNotUseTheHandle()
    {
        Constructor<int> construct = Constructor.From(values: 1);
        Constructed<int> other = Constructor.From(values: 1).Construct(constructor: static values => values);

        Exception caught = Catching.Catch(action: () => _ = construct.Unwrap(result: other));
        int value = construct.Unwrap(result: construct.Construct(constructor: static values => values + 1));

        await Assert.That(caught).IsTypeOf<InvalidOperationException>();
        await Assert.That(value).IsEqualTo(expected: 2);
    }

    [Test]
    public async Task UnwrapGivesTheValueOfAHandleThatSelectMade()
    {
        Constructor<int> construct = Constructor.From(values: 1);

        Constructed<string> result =
            construct
                .Select(selector: static values => values + 1)
                .Select(selector: static values => $"value {values}")
                .Construct(constructor: static values => values);

        await Assert.That(construct.Unwrap(result: result)).IsEqualTo(expected: "value 2");
    }

    // The override makes a handle that does not know the source.
    [Test]
    public async Task UnwrapGivesTheValueOfAHandleThatAnOverrideOfSelectCoreMade()
    {
        SelectsAtOnce construct = new(values: 1);

        Constructed<int> result =
            construct.Select(selector: static values => values + 1).Construct(constructor: static values => values);

        await Assert.That(construct.Unwrap(result: result)).IsEqualTo(expected: 2);
    }

    // The handle that Select made does the same check.
    [Test]
    public async Task TheHandleThatSelectMadeRefusesAResultOfADifferentHandle()
    {
        Constructor<int> selected = Constructor.From(values: 1).Select(selector: static values => values + 1);
        _ = selected.Construct(constructor: static values => values);
        Constructed<int> other = Constructor.From(values: 2).Construct(constructor: static values => values);

        Exception caught = Catching.Catch(action: () => _ = selected.Unwrap(result: other));

        await Assert.That(caught).IsTypeOf<InvalidOperationException>();
    }

    // The base of the documentation. The continuation keeps the rules of the compiler and breaks the one that only the
    // handle can check.
    [Test]
    public async Task ABaseThatUnwrapsRefusesAContinuationThatDoesNotUseItsHandle()
    {
        string made = CreateBase(continuation: static (output, next) => next.Construct(constructor: values => output + values));

#pragma warning disable MC1004, MC1006 // The continuation that breaks the two rules is the input under test: Unwrap must refuse its result at run time.
        Exception caught =
            Catching.Catch(
                action: static () =>
                    _ = CreateBase(
                        continuation: static (output, _) =>
                            Constructor.From(values: 0).Construct(constructor: values => output + values)));
#pragma warning restore MC1004, MC1006

        await Assert.That(made).IsEqualTo(expected: "value 1");
        await Assert.That(caught).IsTypeOf<InvalidOperationException>();

        return;

        static TResult CreateBase<TResult>(StageContinuation<string, Constructor<int>, TResult> continuation)
        {
            Constructor<int> construct = Constructor.From(values: 1);

            return construct.Unwrap(result: continuation(output: "value ", next: construct));
        }
    }

    [Test]
    public async Task UnwrapOfAStageGivesTheValueThatTheLastStepMade()
    {
        Stage<int, int, Stage<string, string, Constructor<string>>> stage = TwoStages();

        Constructed<string> result =
            stage.Advance(
                input: 1,
                continuation: static (first, second) =>
                    second.Advance(
                        input: $"{first}",
                        continuation: static (output, construct) =>
                            construct
                                .Select(selector: static values => values + "!")
                                .Construct(constructor: values => output + values)));

        await Assert.That(stage.Unwrap(result: result)).IsEqualTo(expected: "[2]2!");
    }

    // The first stage gives this result back, and only the handle of the last step can tell that it is not its own.
    [Test]
    public async Task UnwrapOfAStageRefusesAResultOfADifferentHandleInTheLastStep()
    {
        Stage<int, int, Stage<string, string, Constructor<string>>> stage = TwoStages();

#pragma warning disable MC1004, MC1006 // The continuation that breaks the two rules is the input under test: Unwrap must refuse its result at run time.
        Constructed<string> result =
            stage.Advance(
                input: 1,
                continuation: static (_, second) =>
                    second.Advance(
                        input: "text",
                        continuation: static (output, _) =>
                            Constructor.From(values: "other").Construct(constructor: values => output + values)));
#pragma warning restore MC1004, MC1006

        Exception caught = Catching.Catch(action: () => _ = stage.Unwrap(result: result));

        await Assert.That(caught).IsTypeOf<InvalidOperationException>();
        await Assert.That(caught.Message).Contains(expected: "a result of a different handle");
    }

    [Test]
    public async Task UnwrapOfAStageRefusesNullAndAResultThatItDidNotGiveBack()
    {
        Stage<int, int, Stage<string, string, Constructor<string>>> stage = TwoStages();
        Constructed<string> other = Constructor.From(values: "other").Construct(constructor: static values => values);

        Exception ofNull = Catching.Catch(action: () => _ = stage.Unwrap<string>(result: null));
        Exception ofOther = Catching.Catch(action: () => _ = stage.Unwrap(result: other));

        await Assert.That(ofNull).IsTypeOf<InvalidOperationException>();
        await Assert.That(ofNull.Message).Contains(expected: "returned null");
        await Assert.That(ofOther).IsTypeOf<InvalidOperationException>();
    }

    // A stage of a base makes its own handle for the last step. The stage sees that handle when it goes to the
    // continuation.
    [Test]
    public async Task UnwrapOfAStageOfABaseChecksTheHandleThatTheStageMade()
    {
        StageOfABase stage = new();
        StageOfABase wrong = new();

        Constructed<int> result =
            stage.Advance(
                input: 1,
                continuation: static (_, construct) => construct.Construct(constructor: static values => values));

#pragma warning disable MC1004, MC1006 // The continuation that breaks the two rules is the input under test: Unwrap must refuse its result at run time.
        Constructed<int> wrongResult =
            wrong.Advance(
                input: 1,
                continuation: static (_, _) =>
                    Constructor.From(values: 1).Construct(constructor: static values => values));
#pragma warning restore MC1004, MC1006

        Exception caught = Catching.Catch(action: () => _ = wrong.Unwrap(result: wrongResult));

        await Assert.That(stage.Unwrap(result: result)).IsEqualTo(expected: 1);
        await Assert.That(caught).IsTypeOf<InvalidOperationException>();
    }

    // The next value of a stage can be of a type that is not a handle. Then, only the stage itself can tell.
    [Test]
    public async Task UnwrapOfAStageWhoseNextValueIsNotAHandleAcceptsTheResultThatItGaveBack()
    {
        Stage<int, int, string> stage = Stage.From(body: static (int input) => (Output: input, Next: "text"));
        Constructed<string> made = Constructor.From(values: "made").Construct(constructor: static values => values);

        Constructed<string> result = stage.Advance(input: 1, continuation: (_, _) => made);

        await Assert.That(stage.Unwrap(result: result)).IsEqualTo(expected: "made");
    }

    private static Stage<int, int, Stage<string, string, Constructor<string>>> TwoStages() =>
        Stage.From(
            body: static (int number) =>
            (
                Output: number * 2,
                Next: Stage.From(body: static (string text) => (Output: $"[{text}]", Next: Constructor.From(values: text)))
            ));

    private sealed class StageOfABase : Stage<int, int, Constructor<int>>
    {
        protected override Constructed<TResult> AdvanceCore<TResult>(
            int input,
            StageContinuation<int, Constructor<int>, TResult> continuation) =>
            continuation(output: input, next: Constructor.From(values: input));
    }

    private sealed class SelectsAtOnce(in int values) : Constructor<int>
    {
        private readonly int values = values;

        protected override Constructor<TSelectedValues> SelectCore<TSelectedValues>(
            Func<int, TSelectedValues> selector) =>
            Constructor.From(values: selector(arg: this.values));

        protected override TResult ConstructCore<TResult>(Func<int, TResult> constructor) =>
            constructor(arg: this.values);
    }
}
