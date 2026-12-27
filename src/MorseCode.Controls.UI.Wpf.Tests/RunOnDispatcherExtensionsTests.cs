using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SodaFlow;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks <see cref="RunOnDispatcherExtensions" /> with a true dispatcher on a
///     thread of its own.
/// </summary>
public sealed class RunOnDispatcherExtensionsTests
{
    // The handler gets each value on the thread of the dispatcher, in the sequence of the transactions. A
    // stream has no current value.
    [Test]
    public async Task AStreamGivesEachValueOnTheThreadOfTheDispatcher()
    {
        using DispatcherThread ui = new();
        Dispatcher dispatcher = ui.Dispatcher;
        List<(int Value, bool IsOnTheThread)> found = [];
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();

        using IListener listener = valuesStreamSink.RunOnDispatcher(
            dispatcher: dispatcher,
            handler: value => found.Add(item: (value, dispatcher.CheckAccess())));

        foreach (int value in Enumerable.Range(start: 1, count: 100))
        {
            valuesStreamSink.Send(value: value);
        }

        await ui.Settle();

        await Assert.That(found)
            .IsEquivalentTo(
                expected: Enumerable.Range(start: 1, count: 100).Select(selector: static value => (value, true)),
                ordering: CollectionOrdering.Matching);
    }

    // The handler gets the current value first, and then each update. The current value also waits for the
    // dispatcher, when the caller is on its thread.
    [Test]
    public async Task ACellGivesItsCurrentValueAndEachUpdateAfterTheCall()
    {
        using DispatcherThread ui = new();
        Dispatcher dispatcher = ui.Dispatcher;
        List<int> found = [];
        CellSink<int> valuesCellSink = Cell.CreateSink(initialValue: 1);

        (IListener madeListener, int countAtTheReturn) =
            await dispatcher.InvokeAsync(
                callback: () =>
                (
                    valuesCellSink.RunOnDispatcher(dispatcher: dispatcher, handler: found.Add),
                    found.Count
                ));

        using IListener listener = madeListener;

        valuesCellSink.Send(value: 2);
        valuesCellSink.Send(value: 3);
        await ui.Settle();

        await Assert.That(countAtTheReturn).IsEqualTo(expected: 0);
        await Assert.That(found).IsEquivalentTo(expected: [1, 2, 3], ordering: CollectionOrdering.Matching);
    }

    // The handler runs after the transaction. Thus, it can send, and Send does not wait for a dispatcher that
    // is busy.
    [Test]
    public async Task TheHandlerRunsOutOfTheTransactionAndTheSenderDoesNotWait()
    {
        using DispatcherThread ui = new();
        using ManualResetEventSlim release = new();
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();
        CellSink<int> copyCellSink = Cell.CreateSink(initialValue: 0);

        using IListener listener = valuesStreamSink.RunOnDispatcher(
            dispatcher: ui.Dispatcher,
            handler: copyCellSink.Send);

        _ = ui.Dispatcher.InvokeAsync(callback: release.Wait);
        valuesStreamSink.Send(value: 7);
        int whileBusy = copyCellSink.Sample();

        release.Set();
        await ui.Settle();

        await Assert.That(whileBusy).IsEqualTo(expected: 0);
        await Assert.That(copyCellSink.Sample()).IsEqualTo(expected: 7);
        await Assert.That(ui.Unhandled).IsEmpty();
    }

    // The value waits in the dispatcher when the listener stops on the thread of the dispatcher.
    // A layout waits in the dispatcher when the value comes. It has a lower priority than the handler.
    [Test]
    public async Task TheHandlerRunsBeforeALayoutThatWaits()
    {
        using DispatcherThread ui = new();
        Dispatcher dispatcher = ui.Dispatcher;
        List<string> log = [];
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();

        using IListener listener = valuesStreamSink.RunOnDispatcher(
            dispatcher: dispatcher,
            handler: _ => log.Add(item: "handler"));

        await dispatcher.InvokeAsync(
            callback: () =>
            {
                LoggedElement element = new(log: log);
                element.Measure(availableSize: new Size(width: 100, height: 100));
                element.Arrange(finalRect: new Rect(x: 0, y: 0, width: 100, height: 100));
                log.Clear();

                element.InvalidateMeasure();
                valuesStreamSink.Send(value: 1);
            });

        await ui.Settle();

        await Assert.That(log)
            .IsEquivalentTo(expected: ["handler", "layout"], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AValueThatWaitsDoesNotGetToTheHandlerAfterDispose()
    {
        using DispatcherThread ui = new();
        List<int> found = [];
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();
        IListener listener = valuesStreamSink.RunOnDispatcher(dispatcher: ui.Dispatcher, handler: found.Add);

        await ui.Dispatcher.InvokeAsync(
            callback: () =>
            {
                valuesStreamSink.Send(value: 1);
                listener.Dispose();
            });

        await ui.Settle();

        await Assert.That(found).IsEmpty();
    }

    // The dispatcher must get the exception. InvokeAsync of WPF keeps it in a task, and the application does
    // not see it.
    [Test]
    public async Task AThrowFromTheHandlerGetsToTheDispatcher()
    {
        using DispatcherThread ui = new();
        StreamSink<int> valuesStreamSink = Stream.CreateSink<int>();

        using IListener listener = valuesStreamSink.RunOnDispatcher(
            dispatcher: ui.Dispatcher,
            handler: static value => throw new InvalidOperationException(message: $"Value {value}"));

        valuesStreamSink.Send(value: 1);
        valuesStreamSink.Send(value: 2);
        await ui.Settle();

        await Assert.That(ui.Unhandled.Select(selector: static exception => exception.Message))
            .IsEquivalentTo(expected: ["Value 1", "Value 2"], ordering: CollectionOrdering.Matching);
    }

    // The exception comes at the call, and not at the first value.
    [Test]
    public async Task ANullArgumentIsRefusedAtTheCall()
    {
        using DispatcherThread ui = new();
        Dispatcher dispatcher = ui.Dispatcher;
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

    private sealed class LoggedElement(in List<string> log) : FrameworkElement
    {
        private readonly List<string> log = log;

        protected override Size MeasureOverride(Size availableSize)
        {
            this.log.Add(item: "layout");

            return base.MeasureOverride(availableSize: availableSize);
        }
    }
}
