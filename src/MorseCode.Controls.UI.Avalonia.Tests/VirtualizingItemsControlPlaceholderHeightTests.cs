using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MorseCode.Controls.UI.Tests;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks a scroll of a shown <see cref="VirtualizingItemsControl" /> whose rows are higher than
///     its placeholders. The first scroll to a position that has no row puts a placeholder on the
///     screen. The rows that come are higher, and they push the position off the screen. The window is
///     200 high.
/// </summary>
public sealed class VirtualizingItemsControlPlaceholderHeightTests
{
    private const string PlaceholderText = "placeholder";

    // A row that is higher than its placeholder, and whose height is not a multiple of the placeholder.
    private const int TallRow = 33;

    // The placeholder with no template is an empty line of text, and each row is higher than that. The
    // control reports the request only when the row of the position is on the screen.
    [Test]
    [Arguments(40, 700)]
    [Arguments(40, 999)]
    [Arguments(40, 30)]
    [Arguments(24, 700)]
    public Task ARequestDownTheListShowsItsRowAndIsReportedOnce(int rowHeight, int position) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: rowHeight);

                model.Request(position: position);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: position);
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [position], ordering: CollectionOrdering.Matching);
            });

    // The same requests, with the source that a view model makes over a collection.
    [Test]
    [Arguments(40, 700)]
    [Arguments(40, 999)]
    [Arguments(40, 30)]
    [Arguments(24, 700)]
    public Task ARequestToASourceOverACollectionShowsItsRow(int rowHeight, int position) =>
        TestApplication.Run(
            test: async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: rowHeight);

                model.ScrollTo.Execute(parameter: position);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: position);
                await Assert.That(model.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The same requests, with rows of different heights.
    [Test]
    [Arguments(300)]
    [Arguments(700)]
    public Task ARequestShowsItsRowWhenTheRowsHaveDifferentHeights(int position) =>
        TestApplication.Run(
            test: async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = WithRowsOfDifferentHeights(model: model);

                model.ScrollTo.Execute(parameter: position);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: position);
                await Assert.That(model.ScrollRequest.Value).IsEqualTo(expected: Maybe<ScrollRequest>.None);
            });

    // The user moves the thumb far down a list whose rows have different heights. The first layout shows
    // placeholders. The rows that come replace them, and the list must stay at those positions. The
    // offset can move by some rows, because Avalonia keeps a row that shows in its place on the screen.
    [Test]
    [Arguments(0.3)]
    [Arguments(0.5)]
    public Task AJumpOfTheUserShowsRowsAndStaysWhenTheRowsHaveDifferentHeights(double partOfTheExtent) =>
        TestApplication.Run(
            test: async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = WithRowsOfDifferentHeights(model: model);

                ScrollViewer scroller = shown.Scroller;
                scroller.Offset = new Vector(x: 0, y: Math.Floor(d: scroller.Extent.Height * partOfTheExtent));
                shown.List.UpdateLayout();

                int[] placeholders = [.. shown.Shown().Select(selector: static pair => pair.Position)];

                shown.Settle();

                IReadOnlyList<(int Position, string Text)> rows = shown.Shown();

                await Assert.That(placeholders).IsNotEmpty();
                await Assert.That(rows).IsNotEmpty();
                await Assert.That(rows[index: 0].Position).IsGreaterThanOrEqualTo(minimum: placeholders[0]);
                await Assert.That(rows[index: 0].Position).IsLessThanOrEqualTo(maximum: placeholders.Last());
                await Assert.That(rows.All(predicate: static pair => pair.Text == $"Row {pair.Position}")).IsTrue();
            });

    // The same jump with the VirtualizingStackPanel of Avalonia. That panel finds its place from an average
    // height. The rows that come change the average, and the layout after them shows a different part of
    // the list at the same offset. A report of that part makes the model drop the rows of the first part,
    // and the two parts then change places without end. The control must scroll back to the first part.
    // The model stops a view that reports without end. Each offset is a jump that did not end before.
    [Test]
    [Arguments(40, 8420)]
    [Arguments(40, 16253)]
    [Arguments(20, 10087)]
    [Arguments(20, 15702)]
    public Task AJumpOfTheUserStaysWithThePanelOfAvaloniaWhenTheRowsHaveDifferentHeights(
        int placeholderHeight,
        int offset) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = WithThePanelOfAvalonia(model: model, placeholderHeight: placeholderHeight);

                shown.Scroller.Offset = new Vector(x: 0, y: offset);
                shown.List.UpdateLayout();

                int[] placeholders = [.. shown.Shown().Select(selector: static pair => pair.Position)];

                shown.Settle();

                IReadOnlyList<(int Position, string Text)> rows = shown.Shown();

                await Assert.That(placeholders).IsNotEmpty();
                await Assert.That(rows).IsNotEmpty();
                await Assert.That(rows[index: 0].Position).IsGreaterThanOrEqualTo(minimum: placeholders[0]);
                await Assert.That(rows[index: 0].Position).IsLessThanOrEqualTo(maximum: placeholders.Last());
                await Assert.That(rows.All(predicate: static pair => pair.Text == $"Row {pair.Position}")).IsTrue();
            });

    // A request with that panel. The scroll for the request shows placeholders, and the layout after their
    // rows shows a different part of the list. The control must not report that part. If it does, the model
    // drops the row of the request, and the control scrolls for the request without end. Each position is
    // a request that did not end before.
    [Test]
    [Arguments(40, 224)]
    [Arguments(40, 644)]
    [Arguments(20, 343)]
    [Arguments(20, 763)]
    public Task ARequestShowsItsRowWithThePanelOfAvaloniaWhenTheRowsHaveDifferentHeights(
        int placeholderHeight,
        int position) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = WithThePanelOfAvalonia(model: model, placeholderHeight: placeholderHeight);

                model.Request(position: position);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: position);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [position], ordering: CollectionOrdering.Matching);
            });

    // The view model is late, and a request far down a longer list shows placeholders there. The count
    // then drops, and the list goes to its end, where the last position has a placeholder. Avalonia puts
    // the end in its place from the last position back, and the rows are higher than the placeholder.
    // Thus, the first container starts before the panel, and the panel puts each position before it there
    // too. A random test of the control found this sequence with the seed 135. The default panel puts each
    // row at the sum of the heights before it, thus it never puts a row before its start. The sequence must
    // also show the row with that panel.
    [Test]
    [Arguments(40, true)]
    [Arguments(90, true)]
    [Arguments(40, false)]
    [Arguments(90, false)]
    public Task ARequestAfterTheCountDropsToTheEndShowsItsRow(int rowHeight, bool isStackPanel) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 12);

                using ShownVirtual shown =
                    ShownVirtual.WithNoPlaceholderTemplate(
                        model: model,
                        rowHeight: rowHeight,
                        panel: () => isStackPanel ? new VirtualizingStackPanel() : new VirtualizingRowPanel());

                model.Hold();
                model.Resize(total: 1000);
                model.Request(position: 416);
                shown.Settle();

                model.Resize(total: 13);
                shown.Settle();

                model.Resize(total: 14);
                model.Release();
                shown.Settle();

                model.Request(position: 6);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 6);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [6], ordering: CollectionOrdering.Matching);
            });

    // A similar sequence in a list from left to right. The control reads the left edge of the container
    // there, and not the top. With these widths, the panel puts position 10 at -12.
    [Test]
    public Task ARequestAfterTheCountDropsToTheEndShowsItsRowFromLeftToRight() =>
        TestApplication.Run(
            test: static async () =>
            {
                const int rowWidth = 90;
                VirtualModel model = new(total: 12);

                VirtualizingItemsControl list =
                    new()
                    {
                        ItemTemplate = new FuncDataTemplate<object>(
                            build: static (_, _) => new TextBlock { Width = rowWidth },
                            supportsRecycling: true),
                        ItemsPanel = new FuncTemplate<Panel?>(
                            func: static () => new VirtualizingStackPanel { Orientation = Orientation.Horizontal }),
                        Source = model
                    };

                ScrollViewer.SetHorizontalScrollBarVisibility(control: list, value: ScrollBarVisibility.Auto);

                Window window = new() { Content = list, Width = 200, Height = 100 };
                window.Show();
                Settle(window: window);

                model.Hold();
                model.Resize(total: 1000);
                model.Request(position: 416);
                Settle(window: window);

                model.Resize(total: 15);
                Settle(window: window);

                model.Resize(total: 16);
                model.Release();
                Settle(window: window);

                model.Request(position: 6);
                Settle(window: window);

                Control? container = list.ContainerFromIndex(index: 6);
                ScrollViewer scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();

                double left =
                    container?.TranslatePoint(point: default, relativeTo: scroller)?.X ?? double.NegativeInfinity;

                await Assert.That(container?.DataContext).IsTypeOf<VirtualRow>();
                await Assert.That(left).IsGreaterThanOrEqualTo(minimum: 0);

                await Assert.That(left + (container?.Bounds.Width ?? 0))
                    .IsLessThanOrEqualTo(maximum: scroller.Bounds.Width);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [6], ordering: CollectionOrdering.Matching);

                window.Close();
            });

    // The check is for the VirtualizingStackPanel of Avalonia only. This panel puts each row 10 before its
    // place, thus the first row starts before the panel. A new measure does not change that, and the
    // control must not wait for it.
    [Test]
    public Task ARequestIsReportedWithAnotherPanelThatPutsARowBeforeItsStart() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 30);
                using ShownVirtual shown = new(model: model, buffer: 0, panel: static () => new RowsUpPanel());

                model.Request(position: 0);
                shown.Settle();

                Control? container = shown.List.ContainerFromIndex(index: 0);

                await Assert.That(container?.Bounds.Top).IsEqualTo(expected: -RowsUpPanel.Shift);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [0], ordering: CollectionOrdering.Matching);
            });

    // The second scroll, after the row came, moves nothing when the heights are equal.
    [Test]
    public Task ARequestWithAPlaceholderAsHighAsARowMovesTheListOneTime() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = ShownVirtual.AsAnAppMakesIt(model: model, rowHeight: 48);

                Moves moves = new(scroller: shown.Scroller);

                model.Request(position: 700);
                shown.Settle();

                await Assert.That(moves.Count).IsEqualTo(expected: 1);
                await TheRowIsOnTheScreen(shown: shown, position: 700);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    // The view model does not answer for some time. The control shows the placeholder of the position
    // and waits. It does not report the request, and it does not scroll again until the row comes.
    [Test]
    public Task ARequestWaitsForItsRowAndTheControlDoesNotScrollWhileItWaits() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                model.Request(position: 700);
                shown.Settle();

                Moves moves = new(scroller: shown.Scroller);
                shown.Settle();
                shown.Settle();

                await Assert.That(TextAt(shown: shown, position: 700)).IsEqualTo(expected: PlaceholderText);
                await Assert.That(model.ScrollReports).IsEmpty();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.Some(value: 700));
                await Assert.That(moves.Count).IsEqualTo(expected: 0);

                model.Release();
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 700);
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    // A scroll of the user is newer than the request. The control stops the wait of the request, and does not scroll
    // back. It does not report the request, because the row did not show. The model keeps it. The panel keeps the
    // container of the row with the focus, also far from the screen. The control does not want a row for that position.
    // Thus, it must scroll there, and not wait for the row.
    [Test]
    public Task ARequestForTheRowWithTheFocusOffTheScreenShowsIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0);

                Control focused = shown.List.ContainerFromIndex(index: 2) ?? throw new InvalidOperationException();
                focused.Focusable = true;
                focused.Focus();
                shown.Scroller.Offset = new Vector(x: 0, y: 10_000);
                shown.Settle();
                await Assert.That(shown.List.ContainerFromIndex(index: 2)).IsNotNull();

                model.Request(position: 2);
                shown.Settle();

                await Assert.That(shown.Shown().Select(selector: static pair => pair.Text)).Contains(expected: "Row 2");
                await Assert.That(model.ScrollReports).IsEquivalentTo(expected: [2]);
            });

    [Test]
    public Task AScrollOfTheUserEndsTheWaitOfARequest() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                model.Request(position: 700);
                shown.Settle();

                int[] offsets = [0, 100, 200];

                foreach (int offset in offsets)
                {
                    shown.Scroller.Offset = new Vector(x: 0, y: offset);
                    shown.Settle();

                    await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: offset);
                    await Assert.That(TextAt(shown: shown, position: 700)).IsEqualTo(expected: "none");
                }

                model.Release();
                shown.Settle();

                await Assert.That(TextAt(shown: shown, position: 700)).IsEqualTo(expected: "none");
                await Assert.That(model.ScrollReports).IsEmpty();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.Some(value: 700));
            });

    // The model keeps the request that the user left. Only a new request scrolls again.
    [Test]
    public Task ANewRequestAfterAScrollOfTheUserScrollsAgain() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                model.Request(position: 700);
                shown.Settle();

                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                model.Request(position: 700);
                shown.Settle();
                model.Release();
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 700);
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    [Test]
    public Task ALaterRequestReplacesOneThatWaitsForItsRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                model.Request(position: 700);
                shown.Settle();

                model.Request(position: 300);
                shown.Settle();
                model.Release();
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 300);
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.None);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [300], ordering: CollectionOrdering.Matching);
            });

    // The request of a source that the control left is not the request of the control. The rows of
    // that source can come later, and the control must not report to it then.
    [Test]
    public Task ANewSourceDropsARequestThatWaitsForItsRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel first = new(total: 1000);
                VirtualModel second = new(total: 1000);
                using ShownVirtual shown = new(model: first, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                first.Hold();
                first.Request(position: 700);
                shown.Settle();

                shown.List.Source = second;
                shown.Settle();
                first.Release();
                shown.Settle();

                await Assert.That(first.ScrollReports).IsEmpty();
                await Assert.That(second.ScrollReports).IsEmpty();
            });

    // The row comes while the control is out of the tree, where it does not follow its source. The
    // control reads the source when it returns, and the request is still there.
    [Test]
    public Task ARequestThatWaitsForItsRowIsReportedAfterTheControlReturnsToTheTree() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                model.Request(position: 700);
                shown.Settle();

                shown.Remove();
                model.Release();

                await Assert.That(model.ScrollReports).IsEmpty();

                shown.Return();

                await TheRowIsOnTheScreen(shown: shown, position: 700);

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [700], ordering: CollectionOrdering.Matching);
            });

    // A request comes after the call of ScrollIntoView. Thus, the control scrolls for the request, and
    // after it does not go back to the position of ScrollIntoView.
    [Test]
    public Task ARequestReplacesThePositionOfScrollIntoView() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                shown.List.ScrollIntoView(index: 900);
                shown.Settle();

                model.Request(position: 100);
                shown.Settle();
                model.Release();
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 100);
                await Assert.That(TextAt(shown: shown, position: 900)).IsEqualTo(expected: "none");

                await Assert.That(model.ScrollReports)
                    .IsEquivalentTo(expected: [100], ordering: CollectionOrdering.Matching);
            });

    // A control that leaves the tree, as a view in a closed tab does, drops the position of
    // ScrollIntoView. After a return, the row that comes does not scroll the list. The model holds its
    // rows from the start. Thus, the panel has no row height, and the rows that come push the position
    // off the screen.
    [Test]
    public Task AControlThatLeavesTheTreeDropsThePositionOfScrollIntoView() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                model.Hold();
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                shown.List.ScrollIntoView(index: 700);
                shown.Settle();

                shown.Remove();
                shown.Return();

                model.Release();
                shown.Settle();

                await Assert.That(TextAt(shown: shown, position: 700)).IsEqualTo(expected: "none");
            });

    // ScrollIntoView of the control has no request to report. It also scrolls again when the row comes.
    [Test]
    [Arguments(40)]
    [Arguments(24)]
    public Task ScrollIntoViewShowsItsRow(int rowHeight) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: rowHeight);

                shown.List.ScrollIntoView(index: 900);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 900);
                await Assert.That(model.ScrollReports).IsEmpty();
            });

    // The sequence of ARequestAfterTheCountDropsToTheEndShowsItsRow, with ScrollIntoView in place of the
    // last request. The row of the position is there, but the panel put it before its start.
    [Test]
    [Arguments(40)]
    [Arguments(90)]
    public Task ScrollIntoViewAfterTheCountDropsToTheEndShowsItsRow(int rowHeight) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: 12);
                using ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: rowHeight);

                model.Hold();
                model.Resize(total: 1000);
                model.Request(position: 416);
                shown.Settle();

                model.Resize(total: 13);
                shown.Settle();

                model.Resize(total: 14);
                model.Release();
                shown.Settle();

                shown.List.ScrollIntoView(index: 6);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 6);
                await Assert.That(model.ScrollReports).IsEmpty();
            });

    // ScrollIntoView waits for its row as a request does. A scroll of the user ends that wait too.
    [Test]
    public Task AScrollOfTheUserEndsTheWaitOfScrollIntoView() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                shown.List.ScrollIntoView(index: 700);
                shown.Settle();

                shown.Scroller.Offset = new Vector(x: 0, y: 0);
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 0);
                await Assert.That(TextAt(shown: shown, position: 700)).IsEqualTo(expected: "none");

                model.Release();
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: 0);
                await Assert.That(TextAt(shown: shown, position: 700)).IsEqualTo(expected: "none");
            });

    // ScrollIntoView is a newer wish of the app than a request that waits. It ends the wait of the
    // request, as a scroll of the user does, and the control keeps the position of ScrollIntoView.
    [Test]
    public Task ScrollIntoViewEndsTheWaitOfARequest() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
                model.Request(position: 700);
                shown.Settle();

                shown.List.ScrollIntoView(index: 100);
                shown.Settle();

                await Assert.That(TextAt(shown: shown, position: 100)).IsEqualTo(expected: PlaceholderText);
                await Assert.That(TextAt(shown: shown, position: 700)).IsEqualTo(expected: "none");

                model.Release();
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 100);
                await Assert.That(model.ScrollReports).IsEmpty();
                await Assert.That(model.CurrentRequest).IsEqualTo(expected: Maybe<int>.Some(value: 700));
            });

    // The user moves the thumb to the end. The placeholders at the end become rows, which are higher,
    // and the list must stay at its end. The user then scrolls back, and the list must stay there.
    [Test]
    public Task AScrollToTheEndShowsTheLastRowAndAScrollBackStays() =>
        TestApplication.Run(
            test: static async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: 40);

                ScrollViewer scroller = shown.Scroller;
                scroller.Offset = new Vector(x: 0, y: scroller.Extent.Height);
                shown.Settle();

                await TheRowIsOnTheScreen(shown: shown, position: 999);

                await Assert.That(scroller.Offset.Y)
                    .IsEqualTo(expected: scroller.Extent.Height - scroller.Viewport.Height);

                double back = scroller.Offset.Y - 100;
                scroller.Offset = new Vector(x: 0, y: back);
                shown.Settle();

                await Assert.That(scroller.Offset.Y).IsEqualTo(expected: back);
            });

    // The rule for the end applies only at the end. Here, the placeholders that show do not reach the
    // end of the list, and the list must stay where the user put it.
    [Test]
    public Task AScrollToAPlaceNearTheEndDoesNotGoToTheEnd() =>
        TestApplication.Run(
            test: static async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: 40);

                ScrollViewer scroller = shown.Scroller;
                double place = scroller.Extent.Height - scroller.Viewport.Height - 400;
                scroller.Offset = new Vector(x: 0, y: place);
                shown.Settle();

                await Assert.That(scroller.Offset.Y).IsEqualTo(expected: place);
                await Assert.That(shown.Shown()[index: 0].Text).IsEqualTo(expected: "Row 985");
                await Assert.That(shown.List.ContainerFromIndex(index: 999)).IsNull();
            });

    // Here, the user stops short of the end, where the placeholders are lower than the rows. A panel that
    // gives each placeholder its own height makes the scroll area shorter, and thus moves the offset to the
    // end before a row comes. The user did not put the list at the end, and the list must stay where the
    // user put it.
    [Test]
    [Arguments(200, 280)]
    [Arguments(800, 1200)]
    public Task AScrollNearTheEndStaysWhenAvaloniaMovesTheOffsetToTheEnd(int windowHeight, int shortOfTheEnd) =>
        TestApplication.Run(
            test: async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: 40);
                shown.SetHeight(height: windowHeight);

                ScrollViewer scroller = shown.Scroller;
                double place = scroller.Extent.Height - scroller.Viewport.Height - shortOfTheEnd;
                scroller.Offset = new Vector(x: 0, y: place);
                shown.Settle();

                await Assert.That(scroller.Offset.Y).IsLessThanOrEqualTo(maximum: place);
                await Assert.That(scroller.Offset.Y).IsGreaterThan(minimum: place - 40);
                await Assert.That(shown.List.ContainerFromIndex(index: 999)).IsNull();
            });

    // The user moves the thumb to the end, the rows come, and the user scrolls back by some rows. The rows
    // that replace the placeholders must not move the row that is nearest to the top of the screen.
    [Test]
    [Arguments(20)]
    [Arguments(1000)]
    public Task RowsThatReplacePlaceholdersDoNotMoveTheRowAtTheTopOfTheScreen(int total) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: total);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: TallRow, placeholderHeight: 20);

                ScrollViewer scroller = shown.Scroller;
                scroller.Offset = new Vector(x: 0, y: scroller.Extent.Height);
                shown.Settle();

                scroller.Offset = new Vector(x: 0, y: Math.Max(val1: 0, val2: scroller.Offset.Y - 77));
                shown.List.UpdateLayout();

                (int position, double top) = NearestToTheTop(shown: shown);

                shown.Settle();

                await Assert.That(TopOf(shown: shown, position: position))
                    .IsBetween(minimum: top - 1, maximum: top + 1);
            });

    // Each row is at the sum of the heights of the rows before it. Here, each row has one height. Thus, the
    // offset and the top of a row on the screen give its position.
    [Test]
    [Arguments(7)]
    [Arguments(20)]
    [Arguments(1000)]
    public Task EachRowIsAtTheSumOfTheHeightsBeforeItAfterAScrollToTheEndAndBack(int total) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: total);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: TallRow, placeholderHeight: 20);

                ScrollViewer scroller = shown.Scroller;
                scroller.Offset = new Vector(x: 0, y: scroller.Extent.Height);
                shown.Settle();

                await TheFirstRowThatShowsIsInItsPlace(shown: shown);

                scroller.Offset = new Vector(x: 0, y: Math.Max(val1: 0, val2: scroller.Offset.Y - 77));
                shown.Settle();

                await TheFirstRowThatShowsIsInItsPlace(shown: shown);
            });

    // A scroll up from the end in steps must not show a space above the first row.
    [Test]
    [Arguments(7)]
    [Arguments(20)]
    public Task TheFirstRowIsNeverBelowTheTopOfTheScreenWhileTheListIsScrolled(int total) =>
        TestApplication.Run(
            test: async () =>
            {
                VirtualModel model = new(total: total);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: TallRow, placeholderHeight: 20);

                ScrollViewer scroller = shown.Scroller;
                scroller.Offset = new Vector(x: 0, y: scroller.Extent.Height);
                shown.Settle();

                for (double offset = scroller.Offset.Y; offset > 0; offset -= 25)
                {
                    scroller.Offset = new Vector(x: 0, y: offset);
                    shown.Settle();

                    if (scroller.Offset.Y > 0 && shown.List.ContainerFromIndex(index: 0) is not null)
                    {
                        await Assert.That(TopOf(shown: shown, position: 0)).IsLessThanOrEqualTo(maximum: 0.5);
                    }
                }
            });

    // Each row is 20 to 92 high, from its position, and each placeholder is an empty line of text. The
    // row template builds a view for each row.
    private static ShownVirtual WithRowsOfDifferentHeights(IVirtualItemsSource model)
    {
        ShownVirtual shown = ShownVirtual.WithNoPlaceholderTemplate(model: model, rowHeight: 20);

        shown.List.ItemTemplate =
            new FuncDataTemplate<VirtualRow>(
                build: static (row, _) => new TextBlock { Text = row.Text, Height = 20 + row.Position % 7 * 12 },
                supportsRecycling: false);

        shown.Settle();

        return shown;
    }

    // The VirtualizingStackPanel of Avalonia, with placeholders of one height. Each row is 20 to 60 high,
    // from its position. The row template builds a view for each row.
    private static ShownVirtual WithThePanelOfAvalonia(IVirtualItemsSource model, int placeholderHeight)
    {
        ShownVirtual shown =
            ShownVirtual.WithNoPlaceholderTemplate(
                model: model,
                rowHeight: 20,
                panel: static () => new VirtualizingStackPanel());

        shown.List.ItemTemplate =
            new FuncDataTemplate<VirtualRow>(
                build: static (row, _) => new TextBlock { Text = row.Text, Height = 20 + row.Position * 4 % 5 * 10 },
                supportsRecycling: false);

        shown.List.PlaceholderTemplate =
            new FuncDataTemplate<object>(
                build: (_, _) => new TextBlock { Text = PlaceholderText, Height = placeholderHeight },
                supportsRecycling: true);

        shown.Settle();

        return shown;
    }

    // The row of the position shows in full, inside the scroll viewer.
    private static async Task TheRowIsOnTheScreen(ShownVirtual shown, int position)
    {
        await Assert.That(TextAt(shown: shown, position: position)).IsEqualTo(expected: $"Row {position}");

        Control? container = shown.List.ContainerFromIndex(index: position);
        ScrollViewer scroller = shown.Scroller;

        double top =
            container?.TranslatePoint(point: default, relativeTo: scroller)?.Y ?? double.NegativeInfinity;

        await Assert.That(top).IsGreaterThanOrEqualTo(minimum: 0);

        await Assert.That(top + (container?.Bounds.Height ?? 0))
            .IsLessThanOrEqualTo(maximum: scroller.Bounds.Height);
    }

    // The first row that shows is at the sum of the heights of the rows before it. Each row is TallRow high.
    private static async Task TheFirstRowThatShowsIsInItsPlace(ShownVirtual shown)
    {
        ScrollViewer scroller = shown.Scroller;

        (int position, double top) =
            shown.List.GetRealizedContainers()
                .Select(
                    selector: container => (
                        Position: shown.List.IndexFromContainer(container: container),
                        Top: TopOf(shown: shown, container: container),
                        container.Bounds.Height))
                .Where(
                    predicate: row =>
                        row.Position >= 0 && row.Top + row.Height > 0 && row.Top < scroller.Viewport.Height)
                .OrderBy(keySelector: static row => row.Position)
                .Select(selector: static row => (row.Position, row.Top))
                .First();

        double place = TallRow * position;

        await Assert.That(scroller.Offset.Y + top).IsEqualTo(expected: place);
    }

    // The realized position whose container has its top nearest to the top of the scroll viewer.
    private static (int Position, double Top) NearestToTheTop(ShownVirtual shown) =>
        shown.List.GetRealizedContainers()
            .Select(
                selector: container => (
                    Position: shown.List.IndexFromContainer(container: container),
                    Top: TopOf(shown: shown, container: container)))
            .Where(predicate: static row => row.Position >= 0)
            .OrderBy(keySelector: static row => Math.Abs(value: row.Top))
            .First();

    // The top of the container of a position, from the top of the scroll viewer.
    private static double TopOf(ShownVirtual shown, int position) =>
        shown.List.ContainerFromIndex(index: position) is { } container
            ? TopOf(shown: shown, container: container)
            : double.NaN;

    private static double TopOf(ShownVirtual shown, Visual container) =>
        container.TranslatePoint(point: default, relativeTo: shown.Scroller)?.Y ?? double.NaN;

    // The text at a position, or "none" for a position with no container.
    private static string TextAt(ShownVirtual shown, int position) =>
        shown.Shown()
            .Where(predicate: pair => pair.Position == position)
            .Select(selector: static pair => pair.Text)
            .DefaultIfEmpty(defaultValue: "none")
            .First();

    // Runs the work of the dispatcher and the layout until nothing is left, as ShownVirtual does.
    private static void Settle(Layoutable window)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    // A stack panel that puts each child a short distance before the place that the stack gives it.
    private sealed class RowsUpPanel : StackPanel
    {
        public const double Shift = 10;

        protected override Size ArrangeOverride(Size finalSize)
        {
            Size arranged = base.ArrangeOverride(finalSize: finalSize);

            foreach (Control child in this.Children)
            {
                Rect slot = LayoutInformation.GetPreviousArrangeBounds(control: child) ?? default;
                child.Arrange(rect: slot.WithY(y: slot.Y - Shift));
            }

            return arranged;
        }
    }

    // Counts the changes of the offset of a scroll viewer from the time that the test makes it.
    private sealed class Moves
    {
        public Moves(AvaloniaObject scroller) =>
            scroller.PropertyChanged +=
                (_, change) => this.Count += change.Property == ScrollViewer.OffsetProperty ? 1 : 0;

        public int Count { get; private set; }
    }
}
