using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Threading;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;
#if !NET10_0_OR_GREATER
using ReflectionBinding = Avalonia.Data.Binding;
#endif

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

    // SodaFlow's scheduler gives the view the values of a transaction with the priority Normal, and a layout has a
    // lower one. The handler runs in the sequence of those values, thus it runs before the layout that shows them.
    [Test]
    public Task TheHandlerRunsAfterTheBoundValueAndBeforeTheLayoutThatShowsIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                List<string> log = [];
                using ShownValue shown = new(name: "text", log: log);
                log.Clear();

                shown.ValuesCellSink.Send(value: 1);
                Dispatcher.UIThread.RunJobs();

                await Assert.That(log)
                    .IsEquivalentTo(
                        expected: ["text bound 1", "text handler 1", "text layout 1"],
                        ordering: CollectionOrdering.Matching);
            });

    // The two transactions wait in the dispatcher together, and each changes a value of its own. The handler of the
    // first must not find the value of the second in the view. For two changes of one value, the binding gives the
    // view only the last one, and this test does not have that case.
    [Test]
    public Task AHandlerRunsBeforeTheBoundValueOfTheNextTransaction() =>
        TestApplication.Run(
            test: static async () =>
            {
                List<string> log = [];
                using ShownValue first = new(name: "first", log: log);
                using ShownValue second = new(name: "second", log: log);
                log.Clear();

                first.ValuesCellSink.Send(value: 1);
                second.ValuesCellSink.Send(value: 2);
                Dispatcher.UIThread.RunJobs();

                // The two texts are in different windows, and the sequence of their layouts does not matter.
                await Assert.That(log.Take(count: 4))
                    .IsEquivalentTo(
                        expected: ["first bound 1", "first handler 1", "second bound 2", "second handler 2"],
                        ordering: CollectionOrdering.Matching);
            });

    // A handler that needs the size of a control with the new values asks for the layout first.
    [Test]
    public Task AHandlerThatUpdatesTheLayoutGetsTheSizeWithTheNewValue() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownValue shown = new(name: "text", log: []);
                TextBlock text = shown.Text;
                double widthBefore = text.Bounds.Width;
                List<double> widths = [];

                using IListener listener = shown.ValuesCellSink.RunOnDispatcher(
                    dispatcher: Dispatcher.UIThread,
                    handler: _ =>
                    {
                        widths.Add(item: text.Bounds.Width);
                        text.UpdateLayout();
                        widths.Add(item: text.Bounds.Width);
                    });

                Dispatcher.UIThread.RunJobs();
                widths.Clear();
                shown.ValuesCellSink.Send(value: 1_000_000);
                Dispatcher.UIThread.RunJobs();

                await Assert.That(widths[index: 0]).IsEqualTo(expected: widthBefore);
                await Assert.That(widths[index: 1]).IsGreaterThan(minimum: widthBefore);
            });

    // A text in a window that is bound to a cell through the scheduler that an app uses, and a handler of the same
    // cell. The log has each value that gets to the view, each run of the handler, and each layout of the text.
    private sealed class ShownValue : IDisposable
    {
        private readonly Window window;
        private readonly IOneWayBindableValue<int> bindable;
        private readonly IListener listener;

        public ShownValue(string name, List<string> log)
        {
            this.bindable =
                new BindableFactory(bindingScheduler: SynchronizationContextBindingScheduler.Capture())
                    .CreateOneWay(cell: this.ValuesCellSink);

            this.Text = new LoggedText(name: name, log: log) { HorizontalAlignment = HorizontalAlignment.Left };

            this.Text.Bind(
                property: TextBlock.TextProperty,
                binding: new ReflectionBinding(path: "Value") { Source = this.bindable, Mode = BindingMode.OneWay });

            this.window = new Window { Content = this.Text, Width = 300, Height = 200 };
            this.window.Show();

            this.listener = this.ValuesCellSink.RunOnDispatcher(
                dispatcher: Dispatcher.UIThread,
                handler: value => log.Add(item: $"{name} handler {value}"));

            Dispatcher.UIThread.RunJobs();
        }

        public CellSink<int> ValuesCellSink { get; } = Cell.CreateSink(initialValue: 0);

        public TextBlock Text { get; }

        public void Dispose()
        {
            this.listener.Dispose();
            this.window.Close();
            this.bindable.Dispose();
        }
    }

    private sealed class LoggedText(in string name, in List<string> log) : TextBlock
    {
        private readonly string name = name;
        private readonly List<string> log = log;

        protected override Type StyleKeyOverride => typeof(TextBlock);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change: change);

            if (change.Property == TextProperty)
            {
                this.log.Add(item: $"{this.name} bound {this.Text}");
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            this.log.Add(item: $"{this.name} layout {this.Text}");

            return base.MeasureOverride(availableSize: availableSize);
        }
    }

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
