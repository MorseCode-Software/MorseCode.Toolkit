using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using MorseCode.Mvvm;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks that a <see cref="VirtualizingItemsControl" /> asks for rows only at the positions that show,
///     and that those rows replace the placeholders.
/// </summary>
public sealed class VirtualizingItemsControlTests
{
    private const string Placeholder = "placeholder";

    private static readonly int[] Source = [1, 2, 3];

    /// <summary>
    ///     The states in which a list cannot scroll.
    /// </summary>
    public enum CannotScroll
    {
        BeforeTheWindowShows,
        HiddenFromTheStart,
        Hidden,
        HiddenByAParent,
        OutOfTheTree
    }

    [Test]
    public Task AFirstLayoutBuildsOnlyTheRowsThatShow() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                await Assert.That(model.Built)
                    .IsEquivalentTo(
                        expected: [.. Enumerable.Range(start: 0, count: 10)],
                        ordering: CollectionOrdering.Matching);

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(
                        expected: [.. Enumerable.Range(start: 0, count: 10).Select(static i => $"Row {i}")],
                        ordering: CollectionOrdering.Matching);
            });

    // A list that has all of its rows, from the overload for such a list. The control shows the rows of the
    // first screen and no placeholder. It scrolls to a position that the view model asks for. Then it reports
    // that it handled the request, which clears it. The source gives the view model the rows on the screen.
    [Test]
    public Task AWholeListShowsItsRowsAndScrollsToARequest() =>
        TestApplication.Run(
            test: static async () =>
            {
                StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

                IReadOnlyList<VirtualRow> rows =
                [
                    .. Enumerable.Range(start: 0, count: 600)
                        .Select(selector: static position => new VirtualRow(Position: position))
                ];

                (IVirtualItemsSource<VirtualRow> source, ViewModelBase viewModel) =
                    ViewModelBase.CreateBase(
                        bindingScheduler: BindingScheduler.Immediate,
                        continuation: (output, construct) =>
                            construct.Construct(
                                constructor: viewModelBase =>
                                    (output.CreateVirtualItemsSource(
                                        rowsCell: Cell.Constant(rows),
                                        scrollRequestsStream: requestsStreamSink), viewModelBase)));

                using ViewModelBase owner = viewModel;
                using ShownVirtual shown = new(model: source, buffer: 0);

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(
                        expected: [.. Enumerable.Range(start: 0, count: 10).Select(static i => $"Row {i}")],
                        ordering: CollectionOrdering.Matching);

                await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Text))
                    .IsEquivalentTo(expected: Texts(shown: shown), ordering: CollectionOrdering.Matching);

                requestsStreamSink.Send(value: 300);
                shown.Settle();

                await Assert.That(Texts(shown: shown)).Contains(expected: "Row 300");
                await Assert.That(Texts(shown: shown)).DoesNotContain(expected: Placeholder);
                await Assert.That(source.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);

                await Assert.That(source.VisibleRowsCell.Sample().Select(selector: static row => row.Text))
                    .IsEquivalentTo(expected: Texts(shown: shown), ordering: CollectionOrdering.Matching);
            });

    [Test]
    public Task TheBufferWidensTheRangeThatTheViewReports() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 5);

                await Assert.That(model.Writes.Last()).IsEqualTo(expected: new ItemRange(First: 0, Count: 15));
                await Assert.That(model.Built.Count).IsEqualTo(expected: 15);

                await Assert.That(shown.List.ReportedRange.Constructed)
                    .IsEqualTo(expected: new ItemRange(First: 0, Count: 15));

                await Assert.That(shown.List.ReportedRange.Visible)
                    .IsEqualTo(expected: new ItemRange(First: 0, Count: 10));
            });

    [Test]
    public Task TheViewReportsOneRangeForOneLayout() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.Settle();

                await Assert.That(model.Writes.Count).IsEqualTo(expected: 1);
            });

    [Test]
    public Task AnAnswerThatIsLateShowsPlaceholdersAtTheSameHeightUntilItComes() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                model.Hold();
                using ShownVirtual shown = new(model: model, buffer: 0);

                await Assert.That(Texts(shown: shown).Distinct().ToList())
                    .IsEquivalentTo(expected: [Placeholder], ordering: CollectionOrdering.Matching);

                // A placeholder is as high as a row, thus the control did not ask for more than a screen.
                await Assert.That(Texts(shown: shown).Count).IsEqualTo(expected: 10);
                await Assert.That(model.Built).IsEmpty();

                model.Release();
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");
                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == Placeholder)).IsFalse();
            });

    [Test]
    public Task TheScrollAreaIsAsLongAsTheWholeList() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                await Assert.That(shown.Scroller.Extent.Height).IsEqualTo(expected: 20000);
            });

    [Test]
    public Task AScrollBuildsTheRowsThatItReachesAndNoRowBetween() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.Scroller.Offset = new Vector(x: 0, y: 10000);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 500");
                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == Placeholder)).IsFalse();

                // The first screen and the screen at 500 are the only ones that anything built.
                await Assert.That(model.Built.Count).IsEqualTo(expected: 20);
                await Assert.That(model.Built.Any(predicate: static position => position is > 9 and < 500)).IsFalse();
            });

    [Test]
    public Task AScrollBackFindsTheRowsThatTheModelKept() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.Scroller.Offset = new Vector(x: 0, y: 10000);
                shown.Settle();
                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");
                await Assert.That(model.Built.Count).IsEqualTo(expected: 20);
            });

    [Test]
    public Task ScrollIntoViewShowsARowThatNothingBuiltYet() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.List.ScrollIntoView(index: 700);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.Built.Any(predicate: static position => position is > 9 and < 690)).IsFalse();
            });

    [Test]
    public Task AListThatShrinksShowsOnlyThePositionsThatAreLeft() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Resize(total: 4);
                shown.Settle();

                await Assert.That(Texts(shown: shown))
                    .IsEquivalentTo(
                        expected: ["Row 0", "Row 1", "Row 2", "Row 3"],
                        ordering: CollectionOrdering.Matching);

                // The extent of a scroll viewer is never less than its viewport, thus the panel gives the height.
                await Assert.That(shown.List.ItemsPanelRoot?.DesiredSize.Height).IsEqualTo(expected: 80);
            });

    [Test]
    public Task AListThatGrowsLengthensTheScrollAreaAndBuildsNothingNew() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);
                int built = model.Built.Count;

                model.Resize(total: 3000);
                shown.Settle();

                await Assert.That(shown.Scroller.Extent.Height).IsEqualTo(expected: 60000);
                await Assert.That(model.Built.Count).IsEqualTo(expected: built);
            });

    [Test]
    public Task AnEmptyListShowsNothingAndReportsAnEmptyRange() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 0);
                using ShownVirtual shown = new(model: model, buffer: 3);

                await Assert.That(Texts(shown: shown)).IsEmpty();
                await Assert.That(model.Built).IsEmpty();
            });

    [Test]
    public Task AnItemsSourceThatTheCallerSetsIsRefused() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualizingItemsControl list = new();

                await Assert.That(() => list.ItemsSource = Source).Throws<InvalidOperationException>();
            });

    // The view model made the request before the control was bound. The control keeps nothing of its
    // own. The binding gives it the request when it binds, and it scrolls at the Loaded event.
    [Test]
    public Task ARequestMadeBeforeTheControlIsBoundScrollsAndIsCleared() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                model.Request(position: 700);
                using ShownVirtual shown = new(model: model, buffer: 0);

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    [Test]
    public Task ARequestMadeAfterTheControlIsShownScrollsAndIsCleared() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 700);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);

                await Assert.That(model.Built.Any(predicate: static position => position is > 9 and < 690)).IsFalse();
            });

    // A request for a position that the list does not have yet is not lost. It waits for the count.
    [Test]
    public Task ARequestBeyondTheCountWaitsForTheCount() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 100);
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 500);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.Some(value: 500));
                await Assert.That(model.ScrollReports).IsEmpty();

                model.Resize(total: 1000);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 500")).IsTrue();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);
            });

    // A panel that is not visible does not scroll. Thus, the control keeps the request while the list does
    // not show, and scrolls and reports it when the list shows. A hidden parent hides the list as its own
    // visible value does.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task ARequestMadeWhileTheListIsHiddenScrollsWhenTheListShows(bool hiddenByAParent) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                Visual hidden = hiddenByAParent ? shown.PutInAParent() : shown.List;
                hidden.IsVisible = false;
                shown.Settle();

                model.Request(position: 700);
                shown.Settle();

                await Assert.That(model.ScrollReports).IsEmpty();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.Some(value: 700));

                hidden.IsVisible = true;
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    // A list that the view hides from the start has no template, thus it has no panel at the Loaded event. The
    // request stays until the list shows and its panel exists.
    [Test]
    public Task ARequestToAListThatIsHiddenFromTheStartScrollsWhenTheListShows() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = ShownVirtual.HiddenAtTheStart(model: model, buffer: 0);

                model.Request(position: 700);
                shown.Settle();

                await Assert.That(shown.List.IsLoaded).IsTrue();
                await Assert.That(shown.List.ItemsPanelRoot).IsNull();
                await Assert.That(model.ScrollReports).IsEmpty();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.Some(value: 700));

                shown.List.IsVisible = true;
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    // A list that cannot scroll yet keeps the position of ScrollIntoView, as it keeps a request. It does so
    // also when each row is there and no placeholder shows. The list then ends at the same place as a list
    // that builds its rows on demand.
    [Test]
    [Arguments(CannotScroll.BeforeTheWindowShows, true)]
    [Arguments(CannotScroll.BeforeTheWindowShows, false)]
    [Arguments(CannotScroll.HiddenFromTheStart, true)]
    [Arguments(CannotScroll.HiddenFromTheStart, false)]
    [Arguments(CannotScroll.Hidden, true)]
    [Arguments(CannotScroll.Hidden, false)]
    [Arguments(CannotScroll.HiddenByAParent, true)]
    [Arguments(CannotScroll.HiddenByAParent, false)]
    [Arguments(CannotScroll.OutOfTheTree, true)]
    [Arguments(CannotScroll.OutOfTheTree, false)]
    public Task ScrollIntoViewOfAListThatCannotScrollYetScrollsWhenItCan(CannotScroll state, bool hasAllRows) =>
        TestApplication.Run(
            test: async () =>
            {
                IVirtualItemsSource model = hasAllRows ? AllRows(count: 1000) : new VirtualModel(total: 1000);

                if (state == CannotScroll.BeforeTheWindowShows)
                {
                    VirtualizingItemsControl list = new() { Source = model };

                    list.ItemTemplate = list.PlaceholderTemplate =
                        new FuncDataTemplate<object>(
                            build: static (_, _) => new Border { Height = 20 },
                            supportsRecycling: true);

                    Window window = new() { Content = list, Width = 300, Height = 200 };
                    list.ScrollIntoView(index: 500);
                    window.Show();

                    for (int pass = 0; pass < 8; pass++)
                    {
                        Dispatcher.UIThread.RunJobs();
                        window.UpdateLayout();
                    }

                    double offset = list.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y;
                    window.Close();

                    await Assert.That(offset).IsEqualTo(expected: 9820);

                    return;
                }

                using ShownVirtual shown =
                    state == CannotScroll.HiddenFromTheStart
                        ? ShownVirtual.HiddenAtTheStart(model: model, buffer: 0)
                        : new ShownVirtual(model: model, buffer: 0);

                Visual hidden = state == CannotScroll.HiddenByAParent ? shown.PutInAParent() : shown.List;

                if (state == CannotScroll.OutOfTheTree)
                {
                    shown.Remove();
                }
                else
                {
                    hidden.IsVisible = false;
                }

                shown.Settle();
                shown.List.ScrollIntoView(index: 500);
                shown.Settle();

                if (state == CannotScroll.OutOfTheTree)
                {
                    shown.Return();
                }

                hidden.IsVisible = true;
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 9820);

                // The scroll occurs one time. The user can then scroll away, and the list stays there after it
                // goes away and shows again.
                shown.Scroller.Offset = new Vector(x: 0, y: 100);
                shown.Settle();
                hidden.IsVisible = false;
                shown.Settle();
                hidden.IsVisible = true;
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 100);
            });

    // The panel of a list that cannot scroll does nothing, thus Avalonia does not check the thread there. The
    // control checks the thread before it changes anything. The request that waits thus stays, and the list
    // scrolls to it.
    [Test]
    [Arguments(CannotScroll.HiddenFromTheStart)]
    [Arguments(CannotScroll.Hidden)]
    public Task ScrollIntoViewOnAnotherThreadThrowsAndKeepsTheRequestThatWaits(CannotScroll state) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);

                using ShownVirtual shown =
                    state == CannotScroll.HiddenFromTheStart
                        ? ShownVirtual.HiddenAtTheStart(model: model, buffer: 0)
                        : new ShownVirtual(model: model, buffer: 0);

                VirtualizingItemsControl list = shown.List;

                list.IsVisible = false;
                model.Request(position: 700);
                shown.Settle();

                await Assert.That(() => Task.Run(action: () => list.ScrollIntoView(index: 500)))
                    .Throws<InvalidOperationException>();

                list.IsVisible = true;
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    [Test]
    public Task ScrollIntoViewOnAnotherThreadThrowsForAListThatWasNeverShown() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualizingItemsControl list = new() { Source = AllRows(count: 1000) };

                await Assert.That(() => Task.Run(action: () => list.ScrollIntoView(index: 500)))
                    .Throws<InvalidOperationException>();
            });

    // The position goes away with the row. A list that gets long again after that does not scroll to it.
    [Test]
    public Task ScrollIntoViewOfAHiddenListForgetsAPositionThatTheListLoses() =>
        TestApplication.Run(
            test: static async () =>
            {
                GivenRowsModel model = AllRows(count: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.List.IsVisible = false;
                shown.Settle();
                shown.List.ScrollIntoView(index: 500);
                shown.Settle();

                model.Give(value: RowsOf(count: 100));
                shown.List.IsVisible = true;
                shown.Settle();
                model.Give(value: RowsOf(count: 1000));
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 0);
            });

    // The method of ItemsControl that takes an item does nothing for a list that cannot scroll.
    [Test]
    [Arguments(CannotScroll.HiddenFromTheStart)]
    [Arguments(CannotScroll.Hidden)]
    public Task ScrollIntoViewOfAnItemOfAHiddenListScrollsWhenTheListShows(CannotScroll state) =>
        TestApplication.Run(
            test: async () =>
            {
                GivenRowsModel model = AllRows(count: 1000);

                using ShownVirtual shown =
                    state == CannotScroll.HiddenFromTheStart
                        ? ShownVirtual.HiddenAtTheStart(model: model, buffer: 0)
                        : new ShownVirtual(model: model, buffer: 0);

                shown.List.IsVisible = false;
                shown.Settle();
                shown.List.ScrollIntoView(item: new VirtualRow(Position: 500));
                shown.Settle();
                shown.List.IsVisible = true;
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 9820);
            });

    // The list has the row two times.
    [Test]
    public Task ScrollIntoViewOfAnItemGoesToItsFirstPosition() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualRow twice = new(Position: 1000);
                GivenRowsModel model = new();

                model.Give(
                    value: new VirtualRows(
                        TotalCount: 1000,
                        Offset: 0,
                        Items:
                        [
                            .. Enumerable.Range(start: 0, count: 1000)
                                .Select(
                                    selector: position =>
                                        position is 300 or 600 ? twice : new VirtualRow(Position: position))
                        ]));

                using ShownVirtual shown = new(model: model, buffer: 0);
                shown.List.ScrollIntoView(item: twice);
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 5820);
            });

    // Row 500 is in the list, but the source did not give it. For the control, that is the same as an item that is
    // not in the list. A call for no position ends the wait of a request, and this call must not.
    [Test]
    [Arguments(500)]
    [Arguments(5000)]
    public Task ScrollIntoViewOfAnItemWithNoRowDoesNothingAndKeepsTheRequestThatWaits(int position) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);
                shown.List.IsVisible = false;
                model.Request(position: 700);
                shown.Settle();

                shown.List.ScrollIntoView(item: new VirtualRow(Position: position));
                shown.List.IsVisible = true;
                shown.Settle();

                await Assert.That(Texts(shown: shown)).Contains(expected: "Row 700");

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    [Test]
    public Task ScrollIntoViewOfAnItemOnAnotherThreadThrows() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualizingItemsControl list = new() { Source = AllRows(count: 1000) };

                await Assert.That(
                        () => Task.Run(action: () => list.ScrollIntoView(item: new VirtualRow(Position: 500))))
                    .Throws<InvalidOperationException>();
            });

    // The newer of a request and a call of ScrollIntoView wins, also while the list does not show. Each row
    // is there, thus only the hidden list makes the two wait.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task TheNewerOfARequestAndScrollIntoViewWinsWhileTheListIsHidden(bool requestIsNewer) =>
        TestApplication.Run(
            test: async () =>
            {
                StreamSink<int> requestsStreamSink = Stream.CreateSink<int>();

                (ViewModelBase viewModel, IVirtualItemsSource source) =
                    ViewModelBase.CreateBase(
                        bindingScheduler: BindingScheduler.Immediate,
                        continuation: (output, construct) =>
                        {
                            IVirtualItemsSource made =
                                output.CreateVirtualItemsSource(
                                    rowsCell: Cell.Constant<IReadOnlyList<VirtualRow>>(
                                    [
                                        .. Enumerable.Range(start: 0, count: 1000)
                                            .Select(selector: static position => new VirtualRow(Position: position))
                                    ]),
                                    scrollRequestsStream: requestsStreamSink);

                            return construct.Construct(constructor: viewModelBase => (viewModelBase, made));
                        });

                using ViewModelBase owner = viewModel;
                using ShownVirtual shown = new(model: source, buffer: 0);

                shown.List.IsVisible = false;
                shown.Settle();

                if (requestIsNewer)
                {
                    shown.List.ScrollIntoView(index: 500);
                    requestsStreamSink.Send(value: 700);
                }
                else
                {
                    requestsStreamSink.Send(value: 700);
                    shown.List.ScrollIntoView(index: 500);
                }

                shown.Settle();
                shown.List.IsVisible = true;
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: requestIsNewer ? 13820 : 9820);

                // ScrollIntoView ends the wait of the request, and the control does not report it.
                await Assert.That(source.ScrollRequest.Value.HasValue()).IsEqualTo(expected: !requestIsNewer);
            });

    // The request and the count change in one turn of the dispatcher, before the posted scroll runs. The
    // second change finds the scroll already posted, and the scroll reads both values when it runs.
    [Test]
    public Task ARequestAndACountThatChangeInOneTurnScrollOnce() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 100);
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 500);
                model.Resize(total: 1000);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 500")).IsTrue();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [500], ordering: CollectionOrdering.Matching);
            });

    // A negative position can never apply, thus the control clears it and does not scroll.
    [Test]
    public Task ANegativeRequestIsClearedWithoutScrolling() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: -1);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);
            });

    // The view model keeps the last request. Two requests before the dispatcher runs give one scroll,
    // to the second position.
    [Test]
    public Task ALaterRequestReplacesOneThatWaits() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 300);
                model.Request(position: 700);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.Built.Any(predicate: static position => position is > 9 and < 690)).IsFalse();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);
            });

    // The reset makes the same request possible again.
    [Test]
    public Task TheSameRequestScrollsAgainAfterTheControlClearedIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 700);
                shown.Settle();
                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");

                model.Request(position: 700);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.ScrollReports.Count).IsEqualTo(expected: 2);
            });

    // The view model clears the request when the report reaches it, and that can be later than a change of
    // the count. The control must not scroll again to a request that it already handled.
    [Test]
    public Task ARequestThatTheViewModelHasNotClearedYetDoesNotScrollAgainWhenTheCountChanges() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000) { KeepsHandledRequest = true };
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 700);
                shown.Settle();
                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                model.Resize(total: 1001);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    // A request that replaces a handled one, before the view model clears the old one, is a new request.
    [Test]
    public Task ANewRequestAfterAHandledOneScrollsEvenWhileTheOldOneIsNotCleared() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000) { KeepsHandledRequest = true };
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 300);
                shown.Settle();
                model.Request(position: 700);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [300, 700], ordering: CollectionOrdering.Matching);
            });

    // The view model holds a handled request, and asks for the same position again. Thus, the
    // control sees no none between the two requests, as with a binding thread that took the clear and
    // the second request together. The second request has a different number, and the control scrolls.
    [Test]
    public Task ASecondRequestForAPositionScrollsAgainWhenTheControlSawNoNoneBetweenTheTwo() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000) { KeepsHandledRequest = true };
                using ShownVirtual shown = new(model: model, buffer: 0);

                model.Request(position: 700);
                shown.Settle();
                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");

                model.Request(position: 700);
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700, 700], ordering: CollectionOrdering.Matching);
            });

    // The first source keeps its request, as when its clear has not reached the control. Each source numbers
    // its requests from 0. Thus, the first request of the second source equals the request that the control
    // handled. The value of the request does not change, but the control must scroll.
    [Test]
    public Task ANewSourceWhoseRequestEqualsTheHandledRequestScrolls() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel first = new(total: 1000) { KeepsHandledRequest = true };
                using ShownVirtual shown = new(model: first, buffer: 0);

                first.Request(position: 700);
                shown.Settle();
                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                await Assert.That(Texts(shown: shown)[0]).IsEqualTo(expected: "Row 0");

                VirtualModel second = new(total: 1000);
                second.Request(position: 700);
                shown.List.Source = second;
                shown.Settle();

                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(second.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(second.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);

                await Assert.That(first.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    // The control reads the count from its source. A new source replaces the old one, and the old one
    // no longer reaches the control. A control with no source shows nothing.
    [Test]
    public Task ANewSourceReplacesTheOldOneAndNoSourceShowsNothing() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel first = new(total: 1000);
                VirtualModel second = new(total: 50);
                using ShownVirtual shown = new(model: first, buffer: 0);
                VirtualizingItemsControl list = shown.List;

                await Assert.That(list.Rows.TotalCount).IsEqualTo(expected: 1000);

                list.Source = second;

                await Assert.That(list.Rows.TotalCount).IsEqualTo(expected: 50);

                first.Resize(total: 2000);

                await Assert.That(list.Rows.TotalCount).IsEqualTo(expected: 50);

                second.Resize(total: 60);

                await Assert.That(list.Rows.TotalCount).IsEqualTo(expected: 60);

                list.Source = null;
                second.Resize(total: 70);

                await Assert.That(list.Rows.TotalCount).IsEqualTo(expected: 0);
                await Assert.That(list.ScrollRequest).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // A view model can outlive its view: a tab closes, a page navigates away, and the view model stays.
    // The control follows its source only while it is in a visual tree. A control that left the tree
    // ignores the source, and reads it again when it returns.
    [Test]
    public Task AControlThatLeftTheTreeDoesNotFollowItsSourceUntilItReturns() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                shown.Remove();
                model.Resize(total: 2000);
                model.Request(position: 700);
                shown.Settle();

                await Assert.That(shown.List.Rows.TotalCount).IsEqualTo(expected: 1000);
                await Assert.That(shown.List.ScrollRequest).IsEqualTo(expected: Maybe<ScrollRequest>.None);
                await Assert.That(model.ScrollReports).IsEmpty();

                shown.Return();

                await Assert.That(shown.List.Rows.TotalCount).IsEqualTo(expected: 2000);
                await Assert.That(Texts(shown: shown).Any(predicate: static text => text == "Row 700")).IsTrue();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);
            });

    // The handlers on the values of the source are the only references from the source to the control.
    // A control that left the tree removes them. Otherwise, a view model that outlives its view keeps
    // every control that was bound to it, and the rows that each of them holds.
    [Test]
    public Task AControlThatLeftTheTreeIsNotKeptAliveByItsSource() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                WeakReference<VirtualizingItemsControl> control = ShowAndRemove(model: model);

                // A job of the dispatcher that the window left behind can hold the control for one more
                // turn. A leak holds it for all of them.
                for (int attempt = 0; attempt < 50 && IsAlive(control: control); attempt++)
                {
                    await Task.Delay(millisecondsDelay: 10);
                    Dispatcher.UIThread.RunJobs();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                await Assert.That(IsAlive(control: control)).IsFalse();

                // The source must be alive while the collector runs, because the source is what could
                // keep the control.
                GC.KeepAlive(obj: model);
            });

#if !NETFRAMEWORK // net472 does not have GC.GetAllocatedBytesForCurrentThread.
    // A list can have as many positions as an int can count. The panel keeps the lengths only of the rows
    // that showed. Thus, the memory that a show, a jump, and a request take does not grow with the count.
    // These steps take about 2 MB with the VirtualizingStackPanel of Avalonia.
    [Test]
    public Task AListOfTheLargestCountTakesMemoryOnlyForTheRowsThatShow() =>
        TestApplication.Run(
            test: static async () =>
            {
                const long mostBytes = 16 * 1024 * 1024;
                long start = GC.GetAllocatedBytesForCurrentThread();

                VirtualModel model = new(total: int.MaxValue);
                using ShownVirtual shown = new(model: model, buffer: 3);
                shown.Scroller.Offset = new Vector(x: 0, y: Math.Floor(d: shown.Scroller.Extent.Height / 2));
                shown.Settle();
                model.Request(position: int.MaxValue - 1);
                shown.Settle();

                long allocated = GC.GetAllocatedBytesForCurrentThread() - start;

                await Assert.That(Texts(shown: shown).Contains(item: "Row 2147483646")).IsTrue();
                await Assert.That(allocated).IsLessThan(maximum: mostBytes);
            });
#endif

    // The control and the window must not stay on the stack of the test. Thus, a separate method makes
    // them, and the frame of the test does not hold them.
    [MethodImpl(methodImplOptions: MethodImplOptions.NoInlining)]
    private static WeakReference<VirtualizingItemsControl> ShowAndRemove(IVirtualItemsSource model)
    {
        ShownVirtual shown = new(model: model, buffer: 0);
        WeakReference<VirtualizingItemsControl> control = new(target: shown.List);

        shown.Remove();
        shown.Dispose();

        // A report or a scroll that the control posted holds the control until the dispatcher runs it.
        Dispatcher.UIThread.RunJobs();

        return control;
    }

    // TryGetTarget gives a strong reference. In the frame of the test, that reference stays in a slot of
    // the stack until the method returns, and the collector sees it. In a frame of its own, it is gone
    // when the call returns.
    [MethodImpl(methodImplOptions: MethodImplOptions.NoInlining)]
    private static bool IsAlive(WeakReference<VirtualizingItemsControl> control) =>
        control.TryGetTarget(target: out _);

    private static List<string> Texts(ShownVirtual shown) =>
    [
        .. shown.Shown().Select(selector: static pair => pair.Text)
    ];

    // A source that has each of its rows from the start.
    private static GivenRowsModel AllRows(int count)
    {
        GivenRowsModel model = new();
        model.Give(value: RowsOf(count: count));

        return model;
    }

    private static VirtualRows RowsOf(int count) =>
        new(
            TotalCount: count,
            Offset: 0,
            Items:
            [
                .. Enumerable.Range(start: 0, count: count)
                    .Select(selector: static position => new VirtualRow(Position: position))
            ]);
}
