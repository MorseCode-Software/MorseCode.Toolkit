using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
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
                await Assert.That(rows[index: 0].Position).IsLessThanOrEqualTo(maximum: placeholders[^1]);
                await Assert.That(rows.All(predicate: static pair => pair.Text == $"Row {pair.Position}")).IsTrue();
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

    // A scroll of the user is newer than the request. The control stops the wait of the request, and does
    // not scroll back. It does not report the request, because the row did not show. The model keeps it.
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
    // ScrollIntoView. After a return, the row that comes does not scroll the list.
    [Test]
    public Task AControlThatLeavesTheTreeDropsThePositionOfScrollIntoView() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualModel model = new(total: 1000);
                using ShownVirtual shown = new(model: model, buffer: 0, rowHeight: 30, placeholderHeight: 20);

                model.Hold();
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

    // Here, the user stops short of the end. Avalonia lays out the low placeholders, makes the scroll
    // area shorter, and thus moves the offset to the end before a row comes. The user did not put the
    // list at the end, and the list must stay where the user put it. When the rows come, Avalonia keeps
    // a row that shows in its place on the screen. Thus, the offset can move by less than one row.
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

                await Assert.That(scroller.Offset.Y).IsLessThan(maximum: place + 40);
                await Assert.That(scroller.Offset.Y).IsGreaterThan(minimum: place - 40);
                await Assert.That(shown.List.ContainerFromIndex(index: 999)).IsNull();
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

    // The text at a position, or "none" for a position with no container.
    private static string TextAt(ShownVirtual shown, int position) =>
        shown.Shown()
            .Where(predicate: pair => pair.Position == position)
            .Select(selector: static pair => pair.Text)
            .DefaultIfEmpty(defaultValue: "none")
            .First();

    // Counts the changes of the offset of a scroll viewer from the time that the test makes it.
    private sealed class Moves
    {
        public Moves(AvaloniaObject scroller) =>
            scroller.PropertyChanged +=
                (_, change) => this.Count += change.Property == ScrollViewer.OffsetProperty ? 1 : 0;

        public int Count { get; private set; }
    }
}
