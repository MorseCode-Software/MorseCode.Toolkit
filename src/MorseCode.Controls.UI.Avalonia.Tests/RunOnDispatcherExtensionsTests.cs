using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using SodaFlow;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks <see cref="RunOnDispatcherExtensions" /> with a dispatcher that holds
///     its posts, and with the dispatcher of the headless application.
/// </summary>
public sealed class RunOnDispatcherExtensionsTests
{
    // The handler gets no value before the dispatcher runs, and then each value in the sequence of the
    // transactions. A stream has no current value.
    [Test]
    public async Task AStreamGivesEachValueWhenTheDispatcherRuns()
    {
        HeldDispatcher dispatcher = new();
        List<int> found = [];
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();

        using IListener listener = valuesStreamSink.RunOnDispatcher(dispatcher: dispatcher, handler: found.Add);

        valuesStreamSink.Send(value: 1);
        valuesStreamSink.Send(value: 2);
        int before = found.Count;
        dispatcher.Run();

        await Assert.That(before).IsEqualTo(expected: 0);
        await Assert.That(found).IsEquivalentTo(expected: [1, 2], ordering: CollectionOrdering.Matching);
    }

    // The current value also waits for the dispatcher.
    [Test]
    public async Task ACellGivesItsCurrentValueAndEachUpdateWhenTheDispatcherRuns()
    {
        HeldDispatcher dispatcher = new();
        List<int> found = [];
        CellSink<int> valuesCellSink = Cell.CreateSink(initialValue: 1);

        using IListener listener = valuesCellSink.RunOnDispatcher(dispatcher: dispatcher, handler: found.Add);

        valuesCellSink.Send(value: 2);
        int before = found.Count;
        dispatcher.Run();

        await Assert.That(before).IsEqualTo(expected: 0);
        await Assert.That(found).IsEquivalentTo(expected: [1, 2], ordering: CollectionOrdering.Matching);
    }

    // The handler runs after the transaction, thus it can send.
    [Test]
    public async Task TheHandlerCanSend()
    {
        HeldDispatcher dispatcher = new();
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();
        CellSink<int> copyCellSink = Cell.CreateSink(initialValue: 0);

        using IListener listener = valuesStreamSink.RunOnDispatcher(
            dispatcher: dispatcher,
            handler: copyCellSink.Send);

        valuesStreamSink.Send(value: 7);
        dispatcher.Run();

        await Assert.That(copyCellSink.Sample()).IsEqualTo(expected: 7);
    }

    [Test]
    public async Task AValueThatWaitsDoesNotGetToTheHandlerAfterDispose()
    {
        HeldDispatcher dispatcher = new();
        List<int> found = [];
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();
        IListener listener = valuesStreamSink.RunOnDispatcher(dispatcher: dispatcher, handler: found.Add);

        valuesStreamSink.Send(value: 1);
        listener.Dispose();
        dispatcher.Run();

        await Assert.That(found).IsEmpty();
    }

    // The exception comes at the call, and not at the first value.
    [Test]
    public async Task ANullArgumentIsRefusedAtTheCall()
    {
        HeldDispatcher dispatcher = new();
        StreamSink<int> streamSink = Stream.CreateSink<int>();
        CellSink<int> cellSink = Cell.CreateSink(initialValue: 0);

        // ReSharper disable NullableWarningSuppressionIsUsed - The null is the input under test.
        await Assert.That(() => streamSink.RunOnDispatcher(dispatcher: null!, handler: static _ => { }))
            .Throws<ArgumentNullException>();

        await Assert.That(() => cellSink.RunOnDispatcher(dispatcher: null!, handler: static _ => { }))
            .Throws<ArgumentNullException>();

        await Assert.That(() => streamSink.RunOnDispatcher(dispatcher: dispatcher, handler: null!))
            .Throws<ArgumentNullException>();

        await Assert.That(() => cellSink.RunOnDispatcher(dispatcher: dispatcher, handler: null!))
            .Throws<ArgumentNullException>();
        // ReSharper restore NullableWarningSuppressionIsUsed
    }

    // Values from a different thread get to the handler on the thread of the user interface, in sequence.
    [Test]
    public Task ValuesFromADifferentThreadGetToTheUserInterfaceThread() =>
        TestApplication.Run(
            test: static async () =>
            {
                Dispatcher dispatcher = Dispatcher.UIThread;
                List<(int Value, bool IsOnTheThread)> found = [];
                StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();
                TaskCompletionSource<bool> last = new();

                using IListener listener = valuesStreamSink.RunOnDispatcher(
                    dispatcher: dispatcher,
                    handler: value =>
                    {
                        found.Add(item: (value, dispatcher.CheckAccess()));

                        if (value == 100)
                        {
                            last.SetResult(result: true);
                        }
                    });

                await Task.Run(
                    action: () =>
                    {
                        foreach (int value in Enumerable.Range(start: 1, count: 100))
                        {
                            valuesStreamSink.Send(value: value);
                        }
                    });

                await last.Task;

                await Assert.That(found)
                    .IsEquivalentTo(
                        expected: Enumerable.Range(start: 1, count: 100)
                            .Select(selector: static value => (value, true)),
                        ordering: CollectionOrdering.Matching);
            });

    // The dispatcher gets the exception, and the code that sends does not. After an event handler of the
    // dispatcher handles it, the listener gives the next value.
    [Test]
    public Task AThrowFromTheHandlerRaisesUnhandledExceptionOfTheDispatcher() =>
        TestApplication.Run(
            test: static async () =>
            {
                Dispatcher dispatcher = Dispatcher.UIThread;
                List<string> unhandled = [];
                List<int> found = [];
                StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();

                using IListener listener = valuesStreamSink.RunOnDispatcher(
                    dispatcher: dispatcher,
                    handler: value =>
                    {
                        if (value == 1)
                        {
                            throw new InvalidOperationException(message: "Value 1");
                        }

                        found.Add(item: value);
                    });

                dispatcher.UnhandledException += Handle;

                try
                {
                    valuesStreamSink.Send(value: 1);
                    valuesStreamSink.Send(value: 2);
                    dispatcher.RunJobs();
                }
                finally
                {
                    dispatcher.UnhandledException -= Handle;
                }

                await Assert.That(unhandled)
                    .IsEquivalentTo(expected: ["Value 1"], ordering: CollectionOrdering.Matching);

                await Assert.That(found).IsEquivalentTo(expected: [2], ordering: CollectionOrdering.Matching);

                return;

                void Handle(object sender, DispatcherUnhandledExceptionEventArgs args)
                {
                    unhandled.Add(item: args.Exception.Message);
                    args.Handled = true;
                }
            });

    // A dispatcher that keeps each post until the test runs them.
    // ReSharper disable once InheritdocConsiderUsage - The summary of IDispatcher does not say that this one waits for the test.
    private sealed class HeldDispatcher : IDispatcher
    {
        private readonly Queue<Action> posts = new();

        public bool CheckAccess() => false;

        public void VerifyAccess()
        {
        }

        public void Post(Action action, DispatcherPriority priority = default) => this.posts.Enqueue(item: action);

        public void Run()
        {
            while (this.posts.Count > 0)
            {
                this.posts.Dequeue()();
            }
        }
    }
}
