using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks a <see cref="VirtualizingRowPanel" /> in an items control of Avalonia, with no
///     <see cref="VirtualizingItemsControl" />. Each item is the length of its row. The window is 300 wide
///     and 200 high.
/// </summary>
public sealed class VirtualizingRowPanelTests
{
    private const double RowLength = 30;

    // The rows have different heights. A scroll in steps that are shorter than the screen measures each row between the
    // two offsets. Thus, each row that shows is at the sum of the measured heights before it.
    [Test]
    public Task EachRowStartsAtTheSumOfTheHeightsOfTheRowsBeforeIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] heights =
                [
                    .. Enumerable.Range(start: 0, count: 200).Select(selector: static i => 20.0 + i % 5 * 10)
                ];

                using ShownPanel shown = new(lengths: heights, orientation: Orientation.Vertical);

                for (double offset = 0; offset < 2000; offset += 150)
                {
                    shown.ScrollTo(offset: offset);

                    foreach (int index in shown.Realized())
                    {
                        await Assert.That(shown.Offset + shown.StartOf(index: index))
                            .IsEqualTo(expected: heights.Take(count: index).Sum());
                    }
                }
            });

    // Row 10 is above the screen, except for 5 at its end. Row 11 is the row nearest to the top of the
    // screen. Row 10 grows by 50, and the offset grows by the same distance. The scroll in steps measures
    // each row above the screen. Thus, the estimate does not move them.
    [Test]
    public Task ARowAboveTheScreenThatGrowsMovesTheOffsetAndNotTheRowsOnTheScreen() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 150);
                shown.ScrollTo(offset: 10 * RowLength + 25);

                await Assert.That(shown.StartOf(index: 11)).IsEqualTo(expected: 5);

                shown.Resize(index: 10, length: RowLength + 50);

                await Assert.That(shown.Offset).IsEqualTo(expected: 10 * RowLength + 25 + 50);
                await Assert.That(shown.StartOf(index: 10)).IsEqualTo(expected: -75);
                await Assert.That(shown.StartOf(index: 11)).IsEqualTo(expected: 5);
                await Assert.That(shown.StartOf(index: 12)).IsEqualTo(expected: 5 + RowLength);
            });

    // Row 10 is at the top of the screen. It grows, and the rows after it move down.
    [Test]
    public Task ARowAtTheTopOfTheScreenThatGrowsMovesTheRowsAfterIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 150);
                shown.ScrollTo(offset: 10 * RowLength);

                shown.Resize(index: 10, length: RowLength + 50);

                await Assert.That(shown.Offset).IsEqualTo(expected: 10 * RowLength);
                await Assert.That(shown.StartOf(index: 10)).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 11)).IsEqualTo(expected: RowLength + 50);
            });

    // Row 13 is lower on the screen. It shrinks, and only the rows after it move.
    [Test]
    public Task ARowBelowTheTopOfTheScreenThatShrinksMovesOnlyTheRowsAfterIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 150);
                shown.ScrollTo(offset: 10 * RowLength);

                shown.Resize(index: 13, length: 10);

                await Assert.That(shown.Offset).IsEqualTo(expected: 10 * RowLength);
                await Assert.That(shown.StartOf(index: 12)).IsEqualTo(expected: 2 * RowLength);
                await Assert.That(shown.StartOf(index: 13)).IsEqualTo(expected: 3 * RowLength);
                await Assert.That(shown.StartOf(index: 14)).IsEqualTo(expected: 3 * RowLength + 10);
            });

    // Rows that come and go above the screen move the offset. The rows on the screen stay where they are.
    [Test]
    public Task RowsAddedAndRemovedAboveTheScreenDoNotMoveTheRowsOnTheScreen() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 150);
                shown.ScrollTo(offset: 10 * RowLength);

                shown.Insert(index: 0, lengths: [RowLength, RowLength, RowLength]);

                await Assert.That(shown.Offset).IsEqualTo(expected: 13 * RowLength);
                await Assert.That(shown.StartOf(index: 13)).IsEqualTo(expected: 0);

                shown.RemoveAt(index: 0, count: 5);

                await Assert.That(shown.Offset).IsEqualTo(expected: 8 * RowLength);
                await Assert.That(shown.StartOf(index: 8)).IsEqualTo(expected: 0);
                await Assert.That(shown.Extent).IsEqualTo(expected: 98 * RowLength);
            });

    // A row added below the screen and a row removed below the screen change only the scroll area.
    [Test]
    public Task RowsAddedAndRemovedBelowTheScreenChangeOnlyTheScrollArea() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 150);
                shown.ScrollTo(offset: 10 * RowLength);

                shown.Insert(index: 50, lengths: [RowLength]);
                shown.RemoveAt(index: 90, count: 3);

                await Assert.That(shown.Offset).IsEqualTo(expected: 10 * RowLength);
                await Assert.That(shown.StartOf(index: 10)).IsEqualTo(expected: 0);
                await Assert.That(shown.Extent).IsEqualTo(expected: 98 * RowLength);
            });

    // The rows above the first one that the panel measured have the estimate, which is too high here. A
    // scroll back up measures them. The panel then puts the first row at the top of the panel, and never
    // below it while the offset is above zero.
    [Test]
    public Task TheFirstRowIsAtTheTopOfThePanelWhenTheRowsAboveTheScreenAreLowerThanTheEstimate() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 100).Select(selector: static i => i < 30 ? 10.0 : 50.0)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 3000);

                while (shown.Offset > 0)
                {
                    shown.ScrollTo(offset: Math.Max(val1: 0, val2: shown.Offset - 40));

                    if (shown.Realized().Contains(value: 0))
                    {
                        await Assert.That(shown.StartOf(index: 0)).IsLessThanOrEqualTo(maximum: 0);
                    }
                }

                await Assert.That(shown.StartOf(index: 0)).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 1)).IsEqualTo(expected: 10);
            });

    // ScrollIntoView of a position that has no container makes one and shows it in full.
    [Test]
    public Task ScrollIntoViewShowsAPositionFarDownTheList() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 10_000).Select(selector: static i => 20.0 + i % 3 * 25)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);

                shown.Items.ScrollIntoView(index: 7000);

                await Assert.That(shown.Realized()).Contains(expected: 7000);
                await Assert.That(shown.StartOf(index: 7000)).IsGreaterThanOrEqualTo(minimum: 0);
                await Assert.That(shown.StartOf(index: 7000) + lengths[7000]).IsLessThanOrEqualTo(maximum: 200);
            });

    // A list from left to right puts each column at the sum of the widths before it, and makes only the
    // containers that fit.
    [Test]
    public Task AListFromLeftToRightPutsEachColumnAtTheSumOfTheWidthsBeforeIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] widths =
                [
                    .. Enumerable.Range(start: 0, count: 200).Select(selector: static i => 20.0 + i % 4 * 15)
                ];

                using ShownPanel shown = new(lengths: widths, orientation: Orientation.Horizontal);

                await Assert.That(shown.Realized().Length).IsLessThan(maximum: 20);

                for (double offset = 0; offset < 3000; offset += 250)
                {
                    shown.ScrollTo(offset: offset);

                    foreach (int index in shown.Realized())
                    {
                        await Assert.That(shown.Offset + shown.StartOf(index: index))
                            .IsEqualTo(expected: widths.Take(count: index).Sum());
                    }
                }

                shown.Resize(index: shown.Realized()[0] + 3, length: 100);

                await Assert.That(shown.Offset).IsEqualTo(expected: 2750);
            });

    // The keys move from a row to the row next to it along the list, and a key across the list stays on the
    // row. First and Last go to the ends. A key after an end goes to the other end only with wrap.
    [Test]
    public Task AKeyMovesToTheRowNextToItInTheDirectionOfTheList() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                INavigableContainer navigable = shown.Panel;
                ILogicalScrollable scrollable = shown.Panel;
                Control third = shown.ContainerOf(index: 3);
                Control first = shown.ContainerOf(index: 0);

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Down, from: third, wrap: false))
                    .IsSameReferenceAs(expected: shown.ContainerOf(index: 4));

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Up, from: third, wrap: false))
                    .IsSameReferenceAs(expected: shown.ContainerOf(index: 2));

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Next, from: third, wrap: false))
                    .IsSameReferenceAs(expected: shown.ContainerOf(index: 4));

                await Assert.That(
                        navigable.GetControl(direction: NavigationDirection.Previous, from: third, wrap: false))
                    .IsSameReferenceAs(expected: shown.ContainerOf(index: 2));

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Left, from: third, wrap: false))
                    .IsSameReferenceAs(expected: third);

                await Assert.That(scrollable.GetControlInDirection(direction: NavigationDirection.Down, from: third))
                    .IsSameReferenceAs(expected: shown.ContainerOf(index: 4));

                await Assert.That(navigable.GetControl(direction: NavigationDirection.First, from: null, wrap: false))
                    .IsSameReferenceAs(expected: first);

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Down, from: null, wrap: false))
                    .IsNull();

                await Assert.That(
                        navigable.GetControl(direction: NavigationDirection.PageDown, from: third, wrap: false))
                    .IsNull();

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Up, from: first, wrap: false))
                    .IsNull();

                IInputElement? last = navigable.GetControl(direction: NavigationDirection.Up, from: first, wrap: true);

                await Assert.That(last).IsSameReferenceAs(expected: shown.Items.ContainerFromIndex(index: 99));
                await Assert.That(shown.Realized()).Contains(expected: 99);

                shown.ScrollTo(offset: 0);
                IInputElement? end = navigable.GetControl(direction: NavigationDirection.Last, from: null, wrap: false);

                await Assert.That(end).IsSameReferenceAs(expected: shown.Items.ContainerFromIndex(index: 99));
                await Assert.That(shown.Realized()).Contains(expected: 99);
                await Assert.That(shown.Realized()).DoesNotContain(expected: 0);
            });

    // In a list from left to right, Left and Right move along the list. Up and Down stay on the row. A list
    // with no row has no row to move to.
    [Test]
    public Task AKeyInAListFromLeftToRightMovesAlongTheListAndAListWithNoRowHasNoTarget() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 20), orientation: Orientation.Horizontal);
                INavigableContainer navigable = shown.Panel;
                Control third = shown.ContainerOf(index: 3);

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Right, from: third, wrap: false))
                    .IsSameReferenceAs(expected: shown.ContainerOf(index: 4));

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Left, from: third, wrap: false))
                    .IsSameReferenceAs(expected: shown.ContainerOf(index: 2));

                await Assert.That(navigable.GetControl(direction: NavigationDirection.Down, from: third, wrap: false))
                    .IsSameReferenceAs(expected: third);

                await Assert.That(shown.Items.ContainerFromIndex(index: 20)).IsNull();
                await Assert.That(shown.Items.ContainerFromIndex(index: -1)).IsNull();

                shown.RemoveAt(index: 0, count: 20);

                await Assert.That(navigable.GetControl(direction: NavigationDirection.First, from: null, wrap: false))
                    .IsNull();
            });

    // The scroll viewer sets the directions that the panel can scroll in. A value that does not change
    // asks for no measure. A new count raises ScrollInvalidated, and the panel does not call a handler
    // that the test removed. The panel cannot bring into view a control that is not in the panel.
    [Test]
    public Task TheScrollMembersFollowTheScrollViewer() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                VirtualizingRowPanel panel = shown.Panel;
                ILogicalScrollable scrollable = panel;
#if !NET10_0_OR_GREATER
                // Avalonia 11 has the two directions on ILogicalScrollable only.
                ILogicalScrollable plain = panel;
#else
                IScrollable plain = panel;
#endif

                await Assert.That(plain.CanVerticallyScroll).IsTrue();
                await Assert.That(plain.CanHorizontallyScroll).IsTrue();

                scrollable.CanVerticallyScroll = true;

                await Assert.That(panel.IsMeasureValid).IsTrue();

                scrollable.CanVerticallyScroll = false;

                await Assert.That(panel.IsMeasureValid).IsFalse();

                scrollable.CanVerticallyScroll = true;

                int removedCalls = 0;
                int keptCalls = 0;
                scrollable.ScrollInvalidated += Removed;
                scrollable.ScrollInvalidated += Kept;
                scrollable.ScrollInvalidated -= Removed;

                shown.ScrollTo(offset: 300);
                shown.Insert(index: 90, lengths: [RowLength]);

                await Assert.That(removedCalls).IsEqualTo(expected: 0);
                await Assert.That(keptCalls).IsGreaterThan(minimum: 0);

                Rect rect = new(x: 0, y: 0, width: 10, height: 10);

                await Assert.That(scrollable.BringIntoView(target: new Border(), targetRect: rect))
                    .IsFalse();

                await Assert.That(shown.Offset).IsEqualTo(expected: 300);

                return;

                void Removed(object? sender, EventArgs e) => removedCalls++;

                void Kept(object? sender, EventArgs e) => keptCalls++;
            });

    // Avalonia asks for this when a control in a row gets the focus. The row is in part before the start of the screen
    // or after its end, and the list scrolls by the part that does not show.
    [Test]
    [Arguments(Orientation.Vertical, 310, 10, 300)]
    [Arguments(Orientation.Vertical, 300, 16, 310)]
    [Arguments(Orientation.Horizontal, 310, 10, 300)]
    [Arguments(Orientation.Horizontal, 310, 20, 330)]
    public Task ARowThatShowsInPartComesIntoViewInFull(
        Orientation orientation,
        double offset,
        int index,
        double expected) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: orientation);
                shown.ScrollTo(offset: offset);

                shown.ContainerOf(index: index).BringIntoView();
                shown.Settle();

                await Assert.That(shown.Offset).IsEqualTo(expected: expected);
            });

    // An app can measure a panel before the panel is in a window. Then, no window limits its length.
    [Test]
    public Task APanelInNoWindowWithNoItemsHasNoSize() =>
        TestApplication.Run(
            test: static async () =>
            {
                VirtualizingRowPanel panel = new();
                panel.Measure(availableSize: Size.Infinity);

                await Assert.That(panel.DesiredSize).IsEqualTo(expected: default);
            });

    // A row that is wider than the screen makes the list scroll across. An offset across the list moves the
    // rows to the side and asks only for an arrange.
    [Test]
    public Task AnOffsetAcrossTheListMovesTheRowsWithNoNewMeasure() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                shown.Widen(index: 0, width: 600);

                shown.SetOffsetWithNoLayout(offset: new Vector(x: 100, y: 0));

                await Assert.That(shown.Panel.IsMeasureValid).IsTrue();
                await Assert.That(shown.Panel.IsArrangeValid).IsFalse();

                shown.Settle();

                await Assert.That(shown.LeftOf(index: 1)).IsEqualTo(expected: -100);
                await Assert.That(shown.StartOf(index: 1)).IsEqualTo(expected: RowLength);
            });

    // A moved row keeps its length at its new index. Each row stays at the sum of the heights before it, and
    // a row that stays on the screen keeps its container.
    [Test]
    public Task AMovedRowKeepsEachRowAtTheSumOfTheHeightsBeforeIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                List<double> heights =
                    [.. Enumerable.Range(start: 0, count: 100).Select(selector: static i => 20.0 + i % 4 * 10)];

                heights[index: 0] = 80;

                using ShownPanel shown = new(lengths: heights, orientation: Orientation.Vertical);
                Control second = shown.ContainerOf(index: 1);
                shown.Move(from: 0, to: 4);

                await Assert.That(shown.ContainerOf(index: 0)).IsSameReferenceAs(expected: second);

                double moved = heights[index: 0];
                heights.RemoveAt(index: 0);
                heights.Insert(index: 4, item: moved);

                foreach (int index in shown.Realized())
                {
                    await Assert.That(shown.Offset + shown.StartOf(index: index))
                        .IsEqualTo(expected: heights.Take(count: index).Sum());
                }
            });

    // Rows added in the screen push the rows after them down by their heights.
    [Test]
    public Task RowsAddedInsideTheScreenPushTheRowsAfterThemDown() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);

                shown.Insert(index: 3, lengths: [35, 45]);

                await Assert.That(shown.Offset).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 2)).IsEqualTo(expected: 2 * RowLength);
                await Assert.That(shown.StartOf(index: 3)).IsEqualTo(expected: 3 * RowLength);
                await Assert.That(shown.StartOf(index: 4)).IsEqualTo(expected: 3 * RowLength + 35);
                await Assert.That(shown.StartOf(index: 5)).IsEqualTo(expected: 3 * RowLength + 35 + 45);
            });

    // An items control that gives no recycle key wants a new container for each row. The panel clears and
    // removes a container whose row leaves the screen or the list, and does not use it again.
    [Test]
    public Task AContainerWithNoRecycleKeyIsClearedAndNotUsedAgain() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown =
                    new(
                        lengths: Rows(count: 100),
                        orientation: Orientation.Vertical,
                        items: new ItemsControlWithNoRecycleKey());

                List<Control> cleared = [];
                shown.Items.ContainerClearing += (_, e) => cleared.Add(item: e.Container);

                Control[] atTheTop = [.. shown.Items.GetRealizedContainers()];
                shown.ScrollTo(offset: 1500);
                Control[] below = [.. shown.Items.GetRealizedContainers()];

                await Assert.That(atTheTop.Intersect(second: below).Any()).IsFalse();
                await Assert.That(atTheTop.All(predicate: cleared.Contains)).IsTrue();

                await Assert.That(atTheTop.All(predicate: static container => container.GetVisualParent() is null))
                    .IsTrue();

                int index = shown.Realized()[2];
                Control removed = shown.ContainerOf(index: index);
                shown.RemoveAt(index: index, count: 1);

                await Assert.That(cleared).Contains(expected: removed);
                await Assert.That(removed.GetVisualParent()).IsNull();
                await Assert.That(shown.StartOf(index: index)).IsEqualTo(expected: index * RowLength - shown.Offset);
            });

    // A row that is its own container stays a child of the panel when it leaves the screen. The panel hides
    // it, and shows it again at the start of its row when the row comes back.
    [Test]
    public Task ARowThatIsItsOwnContainerIsHiddenOffTheScreenAndShownAgainInItsPlace() =>
        TestApplication.Run(
            test: static async () =>
            {
                Border[] rows =
                [
                    .. Enumerable.Range(start: 0, count: 100)
                        .Select(selector: static _ => new Border { Height = RowLength })
                ];

                using ShownPanel shown = new(rows: rows);
                shown.ScrollTo(offset: 1500);

                await Assert.That(rows[0].IsVisible).IsFalse();
                await Assert.That(rows[0].GetVisualParent()).IsSameReferenceAs(expected: shown.Panel);
                await Assert.That(shown.Items.ContainerFromIndex(index: 0)).IsSameReferenceAs(expected: rows[0]);

                shown.ScrollTo(offset: 0);

                await Assert.That(rows[0].IsVisible).IsTrue();
                await Assert.That(shown.StartOf(index: 0)).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 1)).IsEqualTo(expected: RowLength);
            });

    // A move removes the row from the panel and adds it again at its new position.
    [Test]
    [Arguments(1, 3)]
    [Arguments(3, 1)]
    public Task ARowThatIsItsOwnContainerShowsAtItsNewPositionAfterAMove(int from, int to) =>
        TestApplication.Run(
            test: async () =>
            {
                AvaloniaList<Control> rows = BorderRows(count: 100);
                using ShownPanel shown = new(rows: rows);
                Control moved = rows[index: from];

                rows.Move(oldIndex: from, newIndex: to);
                shown.Settle();

                await Assert.That(moved.GetVisualParent()).IsSameReferenceAs(expected: shown.Panel);
                await Assert.That(shown.Items.ContainerFromIndex(index: to)).IsSameReferenceAs(expected: moved);
                await Assert.That(shown.StartOf(index: to)).IsEqualTo(expected: to * RowLength);
            });

    // A new template of the items control has a new panel, and the rows come to it from the old panel. One of the rows
    // is off the screen at that time, and the old panel hides it.
    [Test]
    public Task RowsThatAreTheirOwnContainersShowInANewPanel() =>
        TestApplication.Run(
            test: static async () =>
            {
                AvaloniaList<Control> rows = BorderRows(count: 100);
                using ShownPanel shown = new(rows: rows);
                VirtualizingRowPanel oldPanel = shown.Panel;
                shown.ScrollTo(offset: 1500);

                shown.ApplyANewTemplate();
                shown.ScrollTo(offset: 0);

                await Assert.That(shown.Panel).IsNotSameReferenceAs(expected: oldPanel);
                await Assert.That(rows[index: 0].GetVisualParent()).IsSameReferenceAs(expected: shown.Panel);
                await Assert.That(rows[index: 0].IsVisible).IsTrue();
                await Assert.That(shown.StartOf(index: 0)).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 1)).IsEqualTo(expected: RowLength);
            });

    // An items control that says that an item needs no container must give a control as the item.
    [Test]
    public Task AnItemWithNoContainerThatIsNotAControlIsAnError() =>
        TestApplication.Run(
            test: static async () =>
            {
                ItemsControlWithNoContainers items = new();

                await Assert.That(
                        () => new ShownPanel(lengths: Rows(count: 10), orientation: Orientation.Vertical, items: items))
                    .Throws<InvalidOperationException>()
                    .WithMessage(expectedMessage: "An item with no container must be a control.");
            });

    // The container of the focused row stays when its row leaves the screen, at the start of its row above
    // the screen. It moves with its row when rows come and go before it, and the panel uses it again when
    // the row comes back.
    [Test]
    public Task TheContainerOfTheFocusedRowStaysWithItsRowOffTheScreen() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = ShownPanel.InAListBox(lengths: Rows(count: 100));
                Control focused = shown.ContainerOf(index: 2);
                focused.Focus();
                shown.ScrollTo(offset: 0);

                await Assert.That(KeyboardNavigation.GetTabOnceActiveElement(element: shown.Items))
                    .IsSameReferenceAs(expected: focused);

                double start = shown.StartOf(index: 2);
                shown.ScrollTo(offset: 1500);

                await Assert.That(shown.Items.ContainerFromIndex(index: 2)).IsSameReferenceAs(expected: focused);
                await Assert.That(shown.Items.IndexFromContainer(container: focused)).IsEqualTo(expected: 2);
                await Assert.That(focused.IsVisible).IsTrue();
                await Assert.That(shown.StartOf(index: 2)).IsEqualTo(expected: start - shown.Offset);

                shown.Insert(index: 0, lengths: [RowLength, RowLength, RowLength]);

                await Assert.That(shown.Items.IndexFromContainer(container: focused)).IsEqualTo(expected: 5);

                shown.RemoveAt(index: 0, count: 2);

                await Assert.That(shown.Items.IndexFromContainer(container: focused)).IsEqualTo(expected: 3);

                shown.ScrollTo(offset: 0);

                await Assert.That(shown.Items.ContainerFromIndex(index: 3)).IsSameReferenceAs(expected: focused);
                await Assert.That(shown.Items.GetRealizedContainers()).Contains(expected: focused);
                await Assert.That(shown.Realized()).Contains(expected: 3);
            });

    // The container of the focused row goes when its row leaves the list or gets a new item.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task TheContainerOfTheFocusedRowGoesWithItsRow(bool isReplaced) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownPanel shown = ShownPanel.InAListBox(lengths: Rows(count: 100));
                Control focused = shown.ContainerOf(index: 2);
                focused.Focus();
                shown.ScrollTo(offset: 1500);

                await Assert.That(shown.Items.IndexFromContainer(container: focused)).IsEqualTo(expected: 2);

                if (isReplaced)
                {
                    shown.Replace(index: 2, length: RowLength + 1);
                }
                else
                {
                    shown.RemoveAt(index: 2, count: 1);
                }

                await Assert.That(shown.Items.IndexFromContainer(container: focused)).IsEqualTo(expected: -1);
                await Assert.That(shown.Items.ContainerFromIndex(index: 2)).IsNotSameReferenceAs(expected: focused);
                await Assert.That(focused.GetVisualParent()).IsNull();
            });

    // The screen shows rows 10 to 16. The rows go before the range, across its start, in it, and across its end. Each
    // container after them gets the position that it has now, and says which position it had before.
    [Test]
    [Arguments(2, 3)]
    [Arguments(8, 4)]
    [Arguments(12, 2)]
    [Arguments(10, 1)]
    [Arguments(15, 4)]
    public Task RowsThatGoGiveEachContainerAfterThemItsNewPosition(int index, int count) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 100), orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 10 * RowLength);

                List<(Control Container, int From, int To)> changes = [];

                shown.Items.ContainerIndexChanged +=
                    (_, e) => changes.Add(item: (e.Container, e.OldIndex, e.NewIndex));

                (Control Container, int From, int To)[] expected =
                [
                    .. shown.Containers()
                        .Where(predicate: placed => placed.Position >= index + count)
                        .Select(selector: placed => (placed.Container, placed.Position, placed.Position - count))
                ];

                shown.RemoveRange(index: index, count: count);

                await Assert.That(changes.SequenceEqual(second: expected)).IsTrue();
            });

    // A list box shows the selection in the container of the new position. Row 5 is selected, and row 2 goes.
    [Test]
    public Task TheContainerOfTheSelectedRowStaysSelectedWhenARowBeforeItGoes() =>
        TestApplication.Run(
            test: static async () =>
            {
                ListBox list = new();
                using ShownPanel shown = ShownPanel.In(list: list, lengths: Rows(count: 100));
                list.SelectedIndex = 5;
                shown.Settle();
                Control selected = shown.ContainerOf(index: 5);

                shown.RemoveAt(index: 2, count: 1);

                await Assert.That(list.SelectedIndex).IsEqualTo(expected: 4);

                await Assert.That(
                        list.GetRealizedContainers()
                            .OfType<ListBoxItem>()
                            .Single(predicate: static container => container.IsSelected))
                    .IsSameReferenceAs(expected: selected);
            });

    // The rows are 20 high and 100 wide. Rows that showed from top to bottom count at their widths from left to right.
    [Test]
    public Task AChangeOfTheOrientationForgetsTheHeightsOfTheRowsThatShowed() =>
        TestApplication.Run(
            test: static async () =>
            {
                Border[] rows =
                [
                    .. Enumerable.Range(start: 0, count: 100)
                        .Select(selector: static _ => new Border { Height = 20, Width = 100 })
                ];

                using ShownPanel shown = new(rows: rows);
                shown.ScrollTo(offset: 150);
                shown.ScrollTo(offset: 300);

                await Assert.That(shown.ExtentSize.Height).IsEqualTo(expected: 100 * 20);

                shown.Panel.Orientation = Orientation.Horizontal;
                shown.Settle();

                await Assert.That(shown.ExtentSize.Width).IsEqualTo(expected: 100 * 100);
            });

    // The panel keeps the container of the focused row off the screen. When a different row gets the focus, the panel
    // has no more use for that container. Each container in the panel then has a position, also after the window grows
    // over the place that the container had.
    [Test]
    public Task TheContainerOfARowThatLostTheFocusOffTheScreenGoes() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = ShownPanel.InAListBox(lengths: Rows(count: 500));

                double[] offsets = [1500, 1380, 1260, 3000, 600];

                foreach (double offset in offsets)
                {
                    shown.ScrollTo(offset: offset);
                    shown.ContainerOf(index: shown.Realized()[2]).Focus();
                    shown.Settle();
                }

                shown.ScrollTo(offset: 0);

                // The rows on the screen, and the row with the focus.
                await Assert.That(shown.Panel.Children.Count).IsEqualTo(expected: shown.Realized().Length + 1);

                shown.SetHeight(height: 600);

                await Assert.That(shown.ContainersWithNoPosition()).IsEmpty();
            });

    // The list goes to its end or to its middle. Thus, the rows above the screen did not show. The wheel then moves up,
    // and rows with other lengths than the estimate come above the screen. Each step of the wheel is 50, and it moves
    // the rows on the screen by that distance.
    [Test]
    [Arguments(Orientation.Vertical, 40, 80, 1.0)]
    [Arguments(Orientation.Vertical, 20, 300, 0.5)]
    [Arguments(Orientation.Vertical, 5, 40, 0.5)]
    [Arguments(Orientation.Horizontal, 20, 300, 1.0)]
    public Task AStepOfTheWheelUpMovesTheRowsOnTheScreenByTheStepWhenRowsComeThatDidNotShow(
        Orientation orientation,
        int least,
        int most,
        double from) =>
        TestApplication.Run(
            test: async () =>
            {
                double[] lengths = MixedRows(count: 1000, least: least, most: most);

                using ShownPanel shown = new(lengths: lengths, orientation: orientation);
                shown.ScrollTo(offset: Math.Floor(d: shown.Extent * from));
                shown.ScrollTo(offset: shown.Offset);

                for (int step = 0; step < 40; step++)
                {
                    Dictionary<int, double> before =
                        shown.Realized()
                            .ToDictionary(keySelector: static index => index, elementSelector: shown.StartOf);

                    shown.Wheel(steps: 1);

                    int[] stayed = [.. shown.Realized().Where(predicate: before.ContainsKey)];

                    await Assert.That(stayed).IsNotEmpty();

                    foreach (int index in stayed)
                    {
                        await Assert.That(shown.StartOf(index: index))
                            .IsEqualTo(expected: before[key: index] + 50)
                            .Within(tolerance: 1);
                    }
                }
            });

    // The row nearest to the top of the screen leaves the screen at its bottom. The row above it was in part above the
    // screen, and it now starts on the screen. A row that did not show comes above that row.
    [Test]
    public Task AScrollUpKeepsTheOnlyRowThatStaysOnTheScreenInItsPlace() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 100).Select(selector: static i => i % 2 == 0 ? 150.0 : 250.0)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);
                shown.Items.ScrollIntoView(index: 50);
                shown.ScrollTo(offset: shown.Offset + shown.StartOf(index: 50) + 90);

                // Row 50 ends at 60, and row 51 starts there.
                await Assert.That(shown.StartOf(index: 50)).IsEqualTo(expected: -90);
                await Assert.That(shown.StartOf(index: 51)).IsEqualTo(expected: 60);

                shown.ScrollTo(offset: shown.Offset - 145);

                await Assert.That(shown.StartOf(index: 50)).IsEqualTo(expected: 55);
            });

    // A scroll to the start shows the first row at the top of the screen, also when the rows that come are longer than
    // the estimate.
    [Test]
    public Task AScrollToTheStartPutsTheFirstRowAtTheTopOfTheScreen() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 100).Select(selector: static i => i < 3 ? 60.0 : 20.0)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);
                shown.ScrollTo(offset: 1500);
                shown.ScrollTo(offset: 100);
                shown.ScrollTo(offset: 0);

                await Assert.That(shown.Offset).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 0)).IsEqualTo(expected: 0);
            });

    // The rows near the position are longer or shorter than the rows that showed. Each call shows the row in full, down
    // and up the list, and near each end.
    [Test]
    [Arguments(20, 40)]
    [Arguments(20, 150)]
    [Arguments(150, 20)]
    [Arguments(60, 199)]
    public Task ScrollIntoViewShowsARowInFullWhenTheRowsNearItHaveOtherLengths(int first, int second) =>
        TestApplication.Run(
            test: async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 1000)
                        .Select(selector: i => i < 500 ? first : second - i % 3 * 5.0)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);

                int[] positions = [726, 512, 997, 3, 998, 490, 999, 0, 650, 610];

                foreach (int index in positions)
                {
                    Control? container = shown.ScrollIntoView(index: index);

                    await Assert.That(container).IsNotNull();
                    await Assert.That(shown.StartOf(index: index)).IsGreaterThanOrEqualTo(minimum: 0);

                    await Assert.That(shown.StartOf(index: index) + lengths[index])
                        .IsLessThanOrEqualTo(maximum: 200);
                }
            });

    // A row that is longer than the screen shows from its start. A row that shows in full does not move.
    [Test]
    public Task ScrollIntoViewShowsALongRowFromItsStartAndLeavesARowThatShows() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 100).Select(selector: static i => i == 50 ? 300.0 : RowLength)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);
                shown.ScrollIntoView(index: 50);

                await Assert.That(shown.StartOf(index: 50)).IsEqualTo(expected: 0);

                shown.ScrollIntoView(index: 80);
                double offset = shown.Offset;
                shown.ScrollIntoView(index: 78);

                await Assert.That(shown.Offset).IsEqualTo(expected: offset);
            });

    // Row 50 starts above the screen and ends below it, thus it has no part to bring into view. A click gives it the
    // focus and selects it, and each of the two brings it into view.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task ARowThatCoversTheScreenStaysInItsPlace(bool isClick) =>
        TestApplication.Run(
            test: async () =>
            {
                double[] lengths = [.. Rows(count: 100).Select(selector: static (row, i) => i == 50 ? 600.0 : row)];
                using ShownPanel shown = ShownPanel.InAListBox(lengths: lengths);
                shown.ScrollIntoView(index: 50);
                double offset = shown.Offset + 150;
                shown.ScrollTo(offset: offset);

                if (isClick)
                {
                    shown.Click();
                }
                else
                {
                    shown.ScrollIntoView(index: 50);
                }

                await Assert.That(shown.Offset).IsEqualTo(expected: offset);
            });

    // Each row is wider than the screen. A key selects the row after it, and the list does not go back to its left.
    [Test]
    public Task AKeyKeepsTheOffsetAcrossAListWithRowsThatAreWiderThanTheScreen() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = ShownPanel.InAListBox(lengths: Rows(count: 100));

                shown.Items.SetValue(
                    property: ScrollViewer.HorizontalScrollBarVisibilityProperty,
                    value: ScrollBarVisibility.Auto);

                shown.Settle();

                foreach (int index in shown.Realized())
                {
                    shown.Widen(index: index, width: 900);
                }

                shown.Click();
                shown.SetOffsetWithNoLayout(offset: new Vector(x: 200, y: 0));
                shown.Settle();
                double leftAtTheStart = shown.LeftOf(index: 1);
                shown.PressDown();

                await Assert.That(leftAtTheStart).IsEqualTo(expected: -200);
                await Assert.That(shown.LeftOf(index: 1)).IsEqualTo(expected: -200);
            });

    // Avalonia puts the edge of each row on a pixel. With an edge of one half of a pixel, it takes the even pixel, thus
    // the rows need one rounding for all. A row that shows ends where the row after it starts.
    [Test]
    [Arguments(Orientation.Vertical, 1.0)]
    [Arguments(Orientation.Horizontal, 1.0)]
#if NET10_0_OR_GREATER
    // Avalonia.Headless of Avalonia 11 has no method for the scale.
    [Arguments(Orientation.Vertical, 1.25)]
    [Arguments(Orientation.Vertical, 1.5)]
#endif
    public Task EachRowEndsWhereTheRowAfterItStarts(Orientation orientation, double scale) =>
        TestApplication.Run(
            test: async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 100).Select(selector: static i => 21.0 + i % 4)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: orientation);
#if NET10_0_OR_GREATER
                shown.SetScale(scale: scale);
#endif
                List<string> gaps = [];

                for (int step = 0; step < 200; step++)
                {
                    // Each second offset is on one half of a pixel.
                    shown.ScrollTo(offset: step * 3.5 / scale);

                    gaps.AddRange(
                        collection:
                        from index in shown.Realized().Skip(count: 1)
                        let end = shown.EndOf(index: index - 1)
                        let start = shown.StartOf(index: index)
                        where Math.Abs(value: start - end) > 0.001
                        select $"{shown.Offset}: row {index} starts at {start}, not at {end}");
                }

                await Assert.That(gaps).IsEmpty();
            });

    // The content of each row loads one time, after the layout that makes the row, as a picture. In the first layout,
    // no row has a length, and each row starts at 0. The list still shows its first rows when the rows get their
    // lengths, and a scroll gets to each other row.
    [Test]
    [Arguments(Orientation.Vertical, 200, new[] { 0, 1, 2, 3, 4, 5, 6 })]
    [Arguments(Orientation.Horizontal, 300, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 })]
    public Task RowsThatGetTheirLengthsAfterTheFirstLayoutShowFromTheFirstRow(
        Orientation orientation,
        int screen,
        int[] rows) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownPanel shown =
                    ShownPanel.WithLateRows(
                        lengths: Rows(count: 200),
                        orientation: orientation,
                        loadsAgain: false);

                shown.Settle();

                await Assert.That(shown.Realized()).IsEquivalentTo(expected: rows);
                await Assert.That(shown.Offset).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 0)).IsEqualTo(expected: 0);
                await Assert.That(shown.Extent).IsEqualTo(expected: 200 * RowLength);

                shown.ScrollTo(offset: 100 * RowLength);
                shown.Settle();

                await Assert.That(shown.StartOf(index: 100)).IsEqualTo(expected: 0);
                await Assert.That(shown.Extent).IsEqualTo(expected: 200 * RowLength);

                shown.ScrollIntoView(index: 199);
                shown.Settle();

                await Assert.That(shown.StartOf(index: 199)).IsEqualTo(expected: screen - RowLength);
                await Assert.That(shown.Offset).IsEqualTo(expected: 200 * RowLength - screen);
            });

    // The content of a row loads again each time that the panel makes the row. The rows of a jump then have no length
    // yet, and the offset can go back. The layout ends, and rows with their lengths fill the screen.
    [Test]
    [Arguments(100)]
    [Arguments(1000)]
    [Arguments(5900)]
    public Task AJumpToRowsThatHaveNoLengthYetEndsWithRowsThatFillTheScreen(double offset) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownPanel shown =
                    ShownPanel.WithLateRows(
                        lengths: Rows(count: 200),
                        orientation: Orientation.Vertical,
                        loadsAgain: true);

                shown.Settle();
                shown.ScrollTo(offset: offset);
                shown.Settle();

                int[] rows = shown.Realized();

                await Assert.That(shown.StartOf(index: rows[0])).IsLessThanOrEqualTo(maximum: 0);

                await Assert.That(shown.StartOf(index: rows.Last()) + RowLength)
                    .IsGreaterThanOrEqualTo(minimum: 200);

                await Assert.That(shown.Extent).IsEqualTo(expected: 200 * RowLength);
            });

    // Nine of ten rows have no length for good. Each row on the screen starts at the end of the row before it, and
    // the rows fill the screen. A scroll to each end shows the row at that end.
    [Test]
    public Task RowsThatNeverGetALengthLeaveTheOtherRowsInTheirPlaces() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 500).Select(selector: static i => i % 10 == 0 ? RowLength : 0)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);

                double[] offsets = [0, 100, 250, 700, 400, 1200, 50, 100_000, 300, 0];

                foreach (double offset in offsets)
                {
                    shown.ScrollTo(offset: offset);

                    int[] rows = shown.Realized();

                    foreach (int index in rows.Skip(count: 1))
                    {
                        await Assert.That(shown.StartOf(index: index))
                            .IsEqualTo(expected: shown.StartOf(index: index - 1) + lengths[index - 1])
                            .Within(tolerance: 0.001);
                    }

                    int last = rows.Last();

                    await Assert.That(shown.StartOf(index: rows[0])).IsLessThanOrEqualTo(maximum: 0);

                    await Assert.That(shown.StartOf(index: last) + lengths[last])
                        .IsGreaterThanOrEqualTo(minimum: 200 - 0.001);
                }

                await Assert.That(shown.Offset).IsEqualTo(expected: 0);
                await Assert.That(shown.Realized()).Contains(expected: 0);
            });

    // The panel measured each row before. Then, a row with no length replaces row 1. It gets the estimate when it leaves
    // the screen, which moves the snap points of the rows after it. Nothing else changes a snap point in that scroll.
    [Test]
    public Task ARowWithNoLengthThatLeavesTheScreenRaisesTheSnapPointEvent() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownPanel shown = new(lengths: Rows(count: 30), orientation: Orientation.Vertical);

                for (double offset = 0; offset <= 30 * RowLength; offset += 150)
                {
                    shown.ScrollTo(offset: offset);
                }

                shown.ScrollTo(offset: 0);
                shown.Replace(index: 1, length: 0);

                IScrollSnapPointsInfo info = shown.Panel;
                List<object?> events = [];
                info.VerticalSnapPointsChanged += (sender, _) => events.Add(item: sender);
                shown.Settle();
                events.Clear();

                await Assert.That(PointOfRow2()).IsEqualTo(expected: RowLength);

                shown.ScrollTo(offset: 300);

                await Assert.That(PointOfRow2()).IsEqualTo(expected: 2 * RowLength);
                await Assert.That(events).IsNotEmpty();

                return;

                double PointOfRow2() =>
                    info.GetIrregularSnapPoints(
                        orientation: Orientation.Vertical,
                        snapPointsAlignment: SnapPointsAlignment.Near)[index: 2];
            });

    // Rows 3 to 5 have no length, and they are at the top of the screen. When they get their length, they show there,
    // and the offset stays. The lengths come after the layout of the scroll, or before it.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task RowsAtTheTopOfTheScreenThatGetTheirLengthsMoveTheRowsAfterThem(bool hasLayoutBefore) =>
        TestApplication.Run(
            test: async () =>
            {
                double[] lengths =
                [
                    .. Enumerable.Range(start: 0, count: 100)
                        .Select(selector: static i => i is >= 3 and <= 5 ? 0 : RowLength)
                ];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);
                shown.SetOffsetWithNoLayout(offset: new Vector(x: 0, y: 3 * RowLength));

                if (hasLayoutBefore)
                {
                    shown.Settle();
                }

                Control[] rows = [.. Enumerable.Range(start: 3, count: 3).Select(selector: shown.ContainerOf)];

                foreach (Control row in rows)
                {
                    row.Height = RowLength;
                }

                shown.Settle();

                await Assert.That(shown.Offset).IsEqualTo(expected: 3 * RowLength);
                await Assert.That(shown.StartOf(index: 3)).IsEqualTo(expected: 0);
                await Assert.That(shown.StartOf(index: 6)).IsEqualTo(expected: 3 * RowLength);
            });

    // All rows fit on the screen, and the first rows have no length. They are at the top edge of the screen and did not
    // leave it. Thus, a request for a row that shows does not scroll.
    [Test]
    public Task RowsWithNoLengthAtTheTopOfAListThatFitsOnTheScreenDoNotScrollIt() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] lengths = [.. Enumerable.Repeat(element: 0.0, count: 8), 75, 0, 79, 0, 0, 0, 10];

                using ShownPanel shown = new(lengths: lengths, orientation: Orientation.Vertical);
                shown.ScrollIntoView(index: 14);

                await Assert.That(shown.Offset).IsEqualTo(expected: 0);
                await Assert.That(shown.Extent).IsEqualTo(expected: 164);
                await Assert.That(shown.StartOf(index: 8)).IsEqualTo(expected: 0);
                await Assert.That(shown.Realized().Length).IsEqualTo(expected: lengths.Length);
            });

    // Rows of each length from the least to the most, in an order that mixes them.
    private static double[] MixedRows(int count, int least, int most) =>
    [
        .. Enumerable.Range(start: 0, count: count)
            .Select(selector: i => least + i * 7919.0 % (most - least + 1))
    ];

    private static double[] Rows(int count) => [.. Enumerable.Repeat(element: RowLength, count: count)];

    // An items control that gives no recycle key, so each row gets a new container.
    private sealed class ItemsControlWithNoRecycleKey : ItemsControl
    {
        protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey)
        {
            recycleKey = null;

            return true;
        }
    }

    private static AvaloniaList<Control> BorderRows(int count) =>
    [
        .. Enumerable.Range(start: 0, count: count)
            .Select(selector: static _ => new Border { Height = RowLength })
    ];

    // An items control that says that each item is its own container.
    private sealed class ItemsControlWithNoContainers : ItemsControl
    {
        protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey)
        {
            recycleKey = null;

            return false;
        }
    }

    // An items control of Avalonia in a scroll viewer, with the panel. A row is a border with the length.
    private sealed class ShownPanel : IDisposable
    {
        private readonly Window window;
        private readonly Orientation orientation;
        private bool isLate;

        public ShownPanel(IEnumerable<double> lengths, Orientation orientation)
            : this(lengths: lengths, orientation: orientation, items: new ItemsControl())
        {
        }

        // An items control of the test, with the template of this class.
        public ShownPanel(IEnumerable<double> lengths, Orientation orientation, ItemsControl items)
            : this(lengths: lengths, orientation: orientation, items: items, hasTemplate: true, isLate: false)
        {
        }

        // Rows whose content loads after the layout that makes them. A row has no length until then. The content loads
        // again for each row that the panel makes, or it loads for the first rows only.
        public static ShownPanel WithLateRows(IEnumerable<double> lengths, Orientation orientation, bool loadsAgain)
        {
            ShownPanel shown =
                new(
                    lengths: lengths,
                    orientation: orientation,
                    items: new ItemsControl(),
                    hasTemplate: true,
                    isLate: true);

            shown.isLate = loadsAgain;

            return shown;
        }

        // Rows that are their own containers. The window is the only owner of the rows.
        public ShownPanel(IEnumerable<Control> rows)
        {
            this.orientation = Orientation.Vertical;
            this.Lengths = [];

            this.Items =
                new ItemsControl
                {
                    ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel()),
                    ItemsSource = rows,
                    Template = ScrollTemplate()
                };

            this.window = new Window { Content = this.Items, Width = 300, Height = 200 };
            this.window.Show();
            this.Settle();
        }

        private ShownPanel(
            IEnumerable<double> lengths,
            Orientation orientation,
            ItemsControl items,
            bool hasTemplate,
            bool isLate)
        {
            this.orientation = orientation;
            this.isLate = isLate;
            this.Lengths = [.. lengths];
            this.Items = items;

            this.Items.ItemsPanel =
                new FuncTemplate<Panel?>(func: () => new VirtualizingRowPanel { Orientation = orientation });

            this.Items.ItemTemplate =
                new FuncDataTemplate<double>(
                    build: (length, _) =>
                    {
                        Border row = new();

                        if (this.isLate)
                        {
                            Dispatcher.UIThread.Post(action: SetLength);
                        }
                        else
                        {
                            SetLength();
                        }

                        return row;

                        void SetLength() =>
                            row.SetValue(
                                property: orientation == Orientation.Vertical
                                    ? Layoutable.HeightProperty
                                    : Layoutable.WidthProperty,
                                value: length);
                    });

            this.Items.ItemsSource = this.Lengths;

            if (hasTemplate)
            {
                this.Items.Template = ScrollTemplate();
            }

            this.window = new Window { Content = this.Items, Width = 300, Height = 200 };
            this.window.Show();
            this.Settle();
        }

        public ItemsControl Items { get; }

        public VirtualizingRowPanel Panel =>
            this.Items.ItemsPanelRoot as VirtualizingRowPanel
            ?? throw new InvalidOperationException(message: "The panel is not a VirtualizingRowPanel.");

        private AvaloniaList<double> Lengths { get; }

        public double Offset =>
            this.orientation == Orientation.Vertical ? this.Scroller.Offset.Y : this.Scroller.Offset.X;

        public double Extent =>
            this.orientation == Orientation.Vertical ? this.Scroller.Extent.Height : this.Scroller.Extent.Width;

        public Size ExtentSize => this.Scroller.Extent;

        private ScrollViewer Scroller => this.Items.GetVisualDescendants().OfType<ScrollViewer>().First();

        // A list box with the panel, in the template of the theme. A list box item can get the focus.
        public static ShownPanel InAListBox(IEnumerable<double> lengths) => In(list: new ListBox(), lengths: lengths);

        public static ShownPanel In(ItemsControl list, IEnumerable<double> lengths) =>
            new(
                lengths: lengths,
                orientation: Orientation.Vertical,
                items: list,
                hasTemplate: false,
                isLate: false);

        public Control ContainerOf(int index) =>
            this.Items.ContainerFromIndex(index: index)
            ?? throw new InvalidOperationException(message: "The row has no container.");

        // The containers of the rows that show, each with its position.
        public IEnumerable<(Control Container, int Position)> Containers() =>
            this.Realized().Select(selector: position => (this.ContainerOf(index: position), position));

        // The children of the panel that are the container of no position.
        public IEnumerable<Control> ContainersWithNoPosition() =>
            this.Panel.Children.Where(predicate: child => this.Items.IndexFromContainer(container: child) < 0);

        // The left of the container of a position on the screen.
        public double LeftOf(int index) =>
            this.ContainerOf(index: index).TranslatePoint(point: default, relativeTo: this.Scroller)?.X ?? double.NaN;

        public void SetHeight(double height)
        {
            this.window.Height = height;
            this.Settle();
        }

        // Turns the mouse wheel over the list. A positive number of steps goes to the start of the list.
        public void Wheel(int steps)
        {
            this.window.MouseWheel(
                point: new Point(x: 50, y: 50),
                delta: this.orientation == Orientation.Vertical
                    ? new Vector(x: 0, y: steps)
                    : new Vector(x: steps, y: 0));

            this.Settle();
        }

        public Control? ScrollIntoView(int index)
        {
            this.Items.ScrollIntoView(index: index);
            this.Settle();

            return this.Items.ContainerFromIndex(index: index);
        }

        public void ApplyANewTemplate()
        {
            this.Items.Template = ScrollTemplate();
            this.Settle();
        }

        public void SetOffsetWithNoLayout(Vector offset) => this.Scroller.Offset = offset;

        // Makes the container of a position wider, and keeps the container.
        public void Widen(int index, double width)
        {
            this.ContainerOf(index: index).Width = width;
            this.Settle();
        }

        public void Move(int from, int to)
        {
            this.Lengths.Move(oldIndex: from, newIndex: to);
            this.Settle();
        }

        // Gives a position a new item.
        public void Replace(int index, double length)
        {
            this.Lengths[index: index] = length;
            this.Settle();
        }

        private static FuncControlTemplate<ItemsControl> ScrollTemplate() =>
            new(
                build: static (control, scope) =>
                    new ScrollViewer
                    {
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Content =
                            new ItemsPresenter { Name = "PART_ItemsPresenter", ItemsPanel = control.ItemsPanel }
                                .RegisterInNameScope(scope: scope)
                    });

        public void ScrollTo(double offset)
        {
            this.Scroller.Offset =
                this.orientation == Orientation.Vertical ? new Vector(x: 0, y: offset) : new Vector(x: offset, y: 0);

            this.Settle();
        }

        public int[] Realized() =>
        [
            .. this.Items.GetRealizedContainers()
                .Where(predicate: static container => container.IsVisible)
                .Select(selector: container => this.Items.IndexFromContainer(container: container))
                .OrderBy(keySelector: static index => index)
        ];

        // The start of the container of a position on the screen.
        public double StartOf(int index)
        {
            Point point =
                this.Items.ContainerFromIndex(index: index)?.TranslatePoint(point: default, relativeTo: this.Scroller)
                ?? new Point(x: double.NaN, y: double.NaN);

            return this.orientation == Orientation.Vertical ? point.Y : point.X;
        }

        // The end of the container of a position on the screen.
        public double EndOf(int index)
        {
            Size size = this.ContainerOf(index: index).Bounds.Size;

            return this.StartOf(index: index)
                + (this.orientation == Orientation.Vertical ? size.Height : size.Width);
        }

#if NET10_0_OR_GREATER
        public void SetScale(double scale)
        {
            this.window.SetRenderScaling(scaling: scale);
            this.Settle();
        }
#endif

        public void Click()
        {
            Point point = new(x: 50, y: 50);
            this.window.MouseDown(point: point, button: MouseButton.Left);
            this.window.MouseUp(point: point, button: MouseButton.Left);
            this.Settle();
        }

        public void PressDown()
        {
            this.window.KeyPressQwerty(physicalKey: PhysicalKey.ArrowDown, modifiers: RawInputModifiers.None);
            this.Settle();
        }

        // Changes the length of a row that has a container, and keeps the container.
        public void Resize(int index, double length)
        {
            Control container =
                this.Items.ContainerFromIndex(index: index)
                ?? throw new InvalidOperationException(message: "The row has no container.");

            if (this.orientation == Orientation.Vertical)
            {
                container.Height = length;
            }
            else
            {
                container.Width = length;
            }

            this.Settle();
        }

        public void Insert(int index, IReadOnlyList<double> lengths)
        {
            for (int at = 0; at < lengths.Count; at++)
            {
                this.Lengths.Insert(index: index + at, item: lengths[at]);
            }

            this.Settle();
        }

        public void RemoveAt(int index, int count)
        {
            for (int removed = 0; removed < count; removed++)
            {
                this.Lengths.RemoveAt(index: index);
            }

            this.Settle();
        }

        // Removes the rows in one change of the list.
        public void RemoveRange(int index, int count)
        {
            this.Lengths.RemoveRange(index: index, count: count);
            this.Settle();
        }

        public void Dispose() => this.window.Close();

        public void Settle()
        {
            for (int pass = 0; pass < 4; pass++)
            {
                Dispatcher.UIThread.RunJobs();
                this.window.UpdateLayout();
            }
        }
    }
}
