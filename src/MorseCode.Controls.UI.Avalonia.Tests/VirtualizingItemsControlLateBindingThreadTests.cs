using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using MorseCode.Mvvm;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Collections;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks the scroll protocol of a <see cref="VirtualizingItemsControl" /> when the binding thread
///     is behind the graph. The source is the one that <c>CreateVirtualItemsSource</c> makes, with
///     a binding scheduler that holds its posts until the test runs them.
/// </summary>
public sealed class VirtualizingItemsControlLateBindingThreadTests
{
    // The report of the first request clears the request in the graph. The second request for the same
    // position comes before the binding thread ran that clear. A binding thread that keeps only the
    // last value of the two then shows the control a request, and never none. The number of the
    // request makes it a different value, thus the control scrolls again.
    [Test]
    public Task ARequestMadeAgainBeforeTheBindingThreadRunsScrollsAgain() =>
        TestApplication.Run(
            test: static async () =>
            {
                HeldScheduler scheduler = new();
                StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

                Cell<IReadOnlyList<VirtualRow>> rowsCell =
                    Cell.Constant<IReadOnlyList<VirtualRow>>(
                    [
                        .. Enumerable.Range(start: 0, count: 1000)
                            .Select(selector: static position => new VirtualRow(Position: position))
                    ]);

                (ViewModelBase viewModel, IVirtualItemsSource<VirtualRow> source) =
                    ViewModelBase.CreateBase(
                        bindingScheduler: scheduler,
                        continuation: (output, construct) =>
                        {
                            IVirtualItemsSource<VirtualRow> made =
                                output.CreateVirtualItemsSource(
                                    rowsCell: rowsCell,
                                    scrollRequestsStream: requestsStreamSink);

                            return construct.Construct(constructor: viewModelBase => (viewModelBase, made));
                        });

                using ViewModelBase owner = viewModel;
                using ShownVirtual shown = new(model: source, buffer: 0);

                Drain(scheduler: scheduler, shown: shown);

                requestsStreamSink.Send(value: 700);
                scheduler.Run();
                shown.Settle();

                await Assert.That(shown.Shown().Any(predicate: static pair => pair.Text == "Row 700")).IsTrue();
                await Assert.That(source.ScrollRequest.Cell.Sample()).IsEqualTo(expected: Maybe<ScrollRequest>.None);

                // The user scrolls away. The scheduler holds the clear of the request.
                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                await Assert.That(shown.Shown()[0].Text).IsEqualTo(expected: "Row 0");

                requestsStreamSink.Send(value: 700);
                Drain(scheduler: scheduler, shown: shown);

                await Assert.That(shown.Shown().Any(predicate: static pair => pair.Text == "Row 700")).IsTrue();
                await Assert.That(source.ScrollRequest.Cell.Sample()).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The source by key moves a request that waits when an edit moves its key. The user did not scroll,
    // thus the control follows the key.
    [Test]
    public Task AnEditThatMovesTheKeyOfAWaitingRequestScrollsToItsNewPosition() =>
        TestApplication.Run(
            test: static async () =>
            {
                KeyedList list = new();
                using ViewModelBase owner = list.ViewModel;
                using ShownVirtual shown = new(model: list.Source, buffer: 0);
                Drain(scheduler: list.Scheduler, shown: shown);

                list.RequestsStreamSink.Send(value: 299);
                list.Scheduler.Run();
                shown.Settle();

                list.AddOnTop(key: 1000);
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(PositionOf(shown: shown, text: "Row 299")).IsEqualTo(expected: 701);
                await Assert.That(list.Request).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The user scrolls away while the row of the request is on its way. The source keeps the request, and
    // each edit above the key gives it a new position with the same number. That is not a new request, thus
    // the list stays where the user put it.
    [Test]
    public Task AnEditThatMovesTheKeyOfARequestThatTheUserLeftDoesNotScroll() =>
        TestApplication.Run(
            test: static async () =>
            {
                KeyedList list = new();
                using ViewModelBase owner = list.ViewModel;
                using ShownVirtual shown = new(model: list.Source, buffer: 0);
                AskAndLeave(list: list, shown: shown);

                for (int key = 1000; key < 1003; key++)
                {
                    list.AddOnTop(key: key);
                    Drain(scheduler: list.Scheduler, shown: shown);

                    await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 6000);
                }

                await Assert.That(list.Request)
                    .IsEqualTo(
                        expected: Maybe<ScrollRequest>.Some(
                            value: new ScrollRequest(Position: 703, Number: 0, Attempt: 0)));

                // A new request for the same key has a new number, and the control scrolls for it.
                list.RequestsStreamSink.Send(value: 299);
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(PositionOf(shown: shown, text: "Row 299")).IsEqualTo(expected: 703);
                await Assert.That(list.Request).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The request is none while the collection does not have the key, and it comes back with the key. The
    // user can scroll away before the key leaves, or while it is not there. In the second case, the
    // control holds no request at the scroll.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task AKeyThatReturnsAfterTheUserScrolledAwayDoesNotScroll(bool scrollsWhileTheKeyIsAway) =>
        TestApplication.Run(
            test: async () =>
            {
                KeyedList list = new();
                using ViewModelBase owner = list.ViewModel;
                using ShownVirtual shown = new(model: list.Source, buffer: 0);
                Drain(scheduler: list.Scheduler, shown: shown);

                list.RequestsStreamSink.Send(value: 299);
                list.Scheduler.Run();
                shown.Settle();

                if (!scrollsWhileTheKeyIsAway)
                {
                    ScrollAsTheUser(shown: shown);
                }

                list.Remove(key: 299);
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(list.Source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);

                if (scrollsWhileTheKeyIsAway)
                {
                    ScrollAsTheUser(shown: shown);
                }

                list.AddOnTop(key: 299);
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(list.Request)
                    .IsEqualTo(
                        expected: Maybe<ScrollRequest>.Some(
                            value: new ScrollRequest(Position: 700, Number: 0, Attempt: 0)));

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 6000);
            });

    // The control reports the request just after its key left the collection. The source refuses the report
    // and keeps the request. The user scrolls away, and then the key returns.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task AKeyThatReturnsAfterALateReportScrollsOnlyIfTheUserStayed(bool scrollsAway) =>
        TestApplication.Run(
            test: async () =>
            {
                KeyedList list = new();
                using ViewModelBase owner = list.ViewModel;
                using ShownVirtual shown = new(model: list.Source, buffer: 0);
                AskAndReportLate(list: list, shown: shown, edit: static list => list.Remove(key: 299));
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(list.Source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);

                if (scrollsAway)
                {
                    ScrollAsTheUser(shown: shown);
                }

                // The rows on top move the key, thus a list that does not scroll does not show it.
                for (int key = 1000; key < 1050; key++)
                {
                    list.AddOnTop(key: key);
                }

                list.AddOnTop(key: 299);
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(list.Request.HasValue()).IsEqualTo(expected: scrollsAway);

                await Assert.That(PositionOf(shown: shown, text: "Row 299"))
                    .IsEqualTo(expected: scrollsAway ? -1 : 750);

                if (scrollsAway)
                {
                    await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 6000);
                }

                // A new request scrolls in each case.
                list.RequestsStreamSink.Send(value: 99);
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(PositionOf(shown: shown, text: "Row 99")).IsEqualTo(expected: 950);
                await Assert.That(list.Request).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The key moves just before the report, and the user scrolls before the request comes back.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task AKeyThatMovedBeforeALateReportScrollsOnlyIfTheUserStayed(bool scrollsAway) =>
        TestApplication.Run(
            test: async () =>
            {
                KeyedList list = new();
                using ViewModelBase owner = list.ViewModel;
                using ShownVirtual shown = new(model: list.Source, buffer: 0);

                AskAndReportLate(
                    list: list,
                    shown: shown,
                    edit: static list =>
                    {
                        for (int key = 1000; key < 1050; key++)
                        {
                            list.AddOnTop(key: key);
                        }
                    });

                if (scrollsAway)
                {
                    ScrollAsTheUser(shown: shown);
                }

                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(list.Request.HasValue()).IsEqualTo(expected: scrollsAway);

                await Assert.That(PositionOf(shown: shown, text: "Row 299"))
                    .IsEqualTo(expected: scrollsAway ? -1 : 750);
            });

    // Asks for key 299, and edits the collection after its row came and before the control reports it.
    private static void AskAndReportLate(KeyedList list, ShownVirtual shown, Action<KeyedList> edit)
    {
        Drain(scheduler: list.Scheduler, shown: shown);

        list.RequestsStreamSink.Send(value: 299);
        list.Scheduler.Run();
        shown.Settle();
        list.Scheduler.Run();

        edit(obj: list);
        shown.Settle();
    }

    // ScrollIntoView ends the wait of the request as a scroll of the user does. An edit then moves the key
    // of the request before the row of ScrollIntoView comes. The control must keep the position of
    // ScrollIntoView. The rows are higher than the placeholders, and the panel gives each placeholder its own
    // height. Thus, the first scroll does not show the row.
    [Test]
    public Task AnEditThatMovesTheKeyOfAnEndedRequestKeepsThePositionOfScrollIntoView() =>
        TestApplication.Run(
            test: static async () =>
            {
                KeyedList list = new();
                using ViewModelBase owner = list.ViewModel;

                using ShownVirtual shown =
                    ShownVirtual.WithNoPlaceholderTemplate(
                        model: list.Source,
                        rowHeight: 60,
                        panel: static () => new VirtualizingStackPanel());

                list.RequestsStreamSink.Send(value: 299);
                list.Scheduler.Run();
                shown.Settle();

                shown.List.ScrollIntoView(index: 900);
                shown.Settle();

                list.AddOnTop(key: 1000);
                Drain(scheduler: list.Scheduler, shown: shown);

                await Assert.That(list.Request)
                    .IsEqualTo(
                        expected: Maybe<ScrollRequest>.Some(
                            value: new ScrollRequest(Position: 701, Number: 0, Attempt: 0)));

                Control? container = shown.List.ContainerFromIndex(index: 900);
                double top = container?.TranslatePoint(point: default, relativeTo: shown.Scroller)?.Y ?? double.NaN;

                await Assert.That(top).IsGreaterThanOrEqualTo(minimum: 0);
                await Assert.That(top).IsLessThanOrEqualTo(maximum: shown.Scroller.Viewport.Height - 60);
            });

    // The numbers of each source start at 0. The user left the request 0 of the first source, and the
    // request 0 of the second source is a different request.
    [Test]
    public Task ANewSourceForgetsTheRequestThatTheUserLeft() =>
        TestApplication.Run(
            test: static async () =>
            {
                KeyedList first = new();
                KeyedList second = new();
                using ViewModelBase firstOwner = first.ViewModel;
                using ViewModelBase secondOwner = second.ViewModel;
                using ShownVirtual shown = new(model: first.Source, buffer: 0);
                AskAndLeave(list: first, shown: shown);

                shown.List.Source = second.Source;
                Drain(scheduler: second.Scheduler, shown: shown);

                second.RequestsStreamSink.Send(value: 99);
                Drain(scheduler: second.Scheduler, shown: shown);

                await Assert.That(PositionOf(shown: shown, text: "Row 99")).IsEqualTo(expected: 900);
                await Assert.That(second.Request).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The user scrolls the list of the second source before that source has a request. The user left no request
    // of it, thus its request 0 scrolls the list.
    [Test]
    public Task AScrollBeforeTheFirstRequestOfANewSourceDoesNotLeaveThatRequest() =>
        TestApplication.Run(
            test: static async () =>
            {
                KeyedList first = new();
                KeyedList second = new();
                using ViewModelBase firstOwner = first.ViewModel;
                using ViewModelBase secondOwner = second.ViewModel;
                using ShownVirtual shown = new(model: first.Source, buffer: 0);
                AskAndLeave(list: first, shown: shown);

                shown.List.Source = second.Source;
                Drain(scheduler: second.Scheduler, shown: shown);

                shown.Scroller.Offset = new Vector(x: 0, y: 3000);
                shown.Settle();

                second.RequestsStreamSink.Send(value: 99);
                Drain(scheduler: second.Scheduler, shown: shown);

                await Assert.That(PositionOf(shown: shown, text: "Row 99")).IsEqualTo(expected: 900);
                await Assert.That(second.Request).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The second source has a request that equals the request of the first, thus the value of the control
    // does not change with the source. The user leaves the request of the second source too.
    [Test]
    public Task ARequestOfANewSourceThatEqualsTheLastOneCanAlsoBeLeft() =>
        TestApplication.Run(
            test: static async () =>
            {
                KeyedList first = new();
                KeyedList second = new();
                using ViewModelBase firstOwner = first.ViewModel;
                using ViewModelBase secondOwner = second.ViewModel;
                using ShownVirtual shown = new(model: first.Source, buffer: 0);
                AskAndLeave(list: first, shown: shown);

                second.RequestsStreamSink.Send(value: 299);
                second.Scheduler.Run();
                shown.List.Source = second.Source;
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsGreaterThan(minimum: 13000);

                ScrollAsTheUser(shown: shown);
                second.AddOnTop(key: 1000);
                Drain(scheduler: second.Scheduler, shown: shown);

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 6000);
            });

    // Asks for key 299, which is at position 700, and scrolls away before the scheduler gives its row.
    private static void AskAndLeave(KeyedList list, ShownVirtual shown)
    {
        Drain(scheduler: list.Scheduler, shown: shown);

        list.RequestsStreamSink.Send(value: 299);
        list.Scheduler.Run();
        shown.Settle();

        ScrollAsTheUser(shown: shown);
        Drain(scheduler: list.Scheduler, shown: shown);
    }

    private static void ScrollAsTheUser(ShownVirtual shown)
    {
        shown.Scroller.Offset = new Vector(x: 0, y: 6000);
        shown.Settle();
    }

    // The position that shows the text, or -1.
    private static int PositionOf(ShownVirtual shown, string text) =>
        shown.Shown()
            .Where(predicate: pair => pair.Text == text)
            .Select(selector: static pair => pair.Position)
            .DefaultIfEmpty(defaultValue: -1)
            .First();

    // A post of the scheduler can make work for the dispatcher, and that work can post again.
    private static void Drain(HeldScheduler scheduler, ShownVirtual shown)
    {
        for (int pass = 0; pass < 6; pass++)
        {
            scheduler.Run();
            shown.Settle();
        }
    }

    // ReSharper disable once InheritdocConsiderUsage - The summary of IBindingScheduler does not say that this one holds its posts.
    private sealed class HeldScheduler : IBindingScheduler
    {
        private readonly Queue<Action> held = new();

        /// <inheritdoc />
        public bool CheckAccess() => true;

        /// <inheritdoc />
        public void Post(Action action) => this.held.Enqueue(item: action);

        public void Run()
        {
            while (this.held.Count > 0)
            {
                this.held.Dequeue()();
            }
        }
    }

    /// <summary>
    ///     A list of the keys from 0 to 999, with the highest key on top as in a log. Its source takes
    ///     scroll requests by key. The key 299 is at position 700.
    /// </summary>
    private sealed class KeyedList
    {
        private readonly StreamSink<CollectionEdit<int, int, int>> editsStreamSink =
            Stream.CreateSink<CollectionEdit<int, int, int>>();

        public KeyedList()
        {
            ReactiveCollection<int, int, int> collection =
                ReactiveCollection<int, int, int>.Create(
                        keySelector: static identity => identity,
                        initialItems:
                        [
                            .. Enumerable.Range(start: 0, count: 1000)
                                .Select(selector: static key => new Item<int, int>(identity: key, state: 0))
                        ],
                        this.editsStreamSink)
                    .SortByKeyDescending();

            (this.ViewModel, this.Source) =
                ViewModelBase.CreateBase(
                    bindingScheduler: this.Scheduler,
                    continuation: (output, construct) =>
                    {
                        IVirtualItemsSource made =
                            output.CreateVirtualItemsSourceByKey(
                                collection: collection,
                                project: static key => new VirtualRow(Position: key),
                                scrollRequestsStream: this.RequestsStreamSink);

                        return construct.Construct(constructor: viewModelBase => (viewModelBase, made));
                    });
        }

        public HeldScheduler Scheduler { get; } = new();

        public StreamSink<int> RequestsStreamSink { get; } = Stream.CreateSink<int>();

        public ViewModelBase ViewModel { get; }

        public IVirtualItemsSource Source { get; }

        /// <summary>
        ///     Gets the request that the graph holds now.
        /// </summary>
        public Maybe<ScrollRequest> Request => this.Source.ScrollRequest.Cell.Sample();

        public void AddOnTop(int key) =>
            this.editsStreamSink.Send(
                value: CollectionEdit<int, int, int>.Add(new Item<int, int>(identity: key, state: 0)));

        public void Remove(int key) => this.editsStreamSink.Send(value: CollectionEdit<int, int, int>.Remove(key));
    }
}
