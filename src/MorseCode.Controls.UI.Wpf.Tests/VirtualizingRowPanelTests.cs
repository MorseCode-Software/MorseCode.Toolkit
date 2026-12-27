using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using MorseCode.Controls.ViewModels;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Wpf.Tests;

/// <summary>
///     Checks where a <see cref="VirtualizingRowPanel" /> puts its rows, and what a scroll and a change of
///     the list do to the rows on the screen.
/// </summary>
public sealed class VirtualizingRowPanelTests
{
    // The layout gives lengths in whole pixels of the screen. Thus, a place can differ by a part of a pixel.
    private const double Tolerance = 0.5;

    [Test]
    public async Task EachRowStartsAtTheSumOfTheLengthsBeforeIt()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: Varied);

        (double offset, IReadOnlyList<ShownRow> shown) =
            await ShownList.Run(
                items: rows,
                test: static list =>
                {
                    for (int step = 0; step < 30; step++)
                    {
                        list.ScrollTo(offset: list.Scroller.VerticalOffset + 40);
                    }

                    return (list.Scroller.VerticalOffset, list.Rows);
                });

        await Assert.That(offset).IsEqualTo(expected: 1200).Within(tolerance: Tolerance);

        await Assert.That(shown.All(predicate: row => IsClose(first: row.Start + offset, second: SumBefore(index: row.Index))))
            .IsTrue();

        return;

        double SumBefore(int index) => rows.Take(count: index).Sum(selector: static row => row.Length);
    }

    [Test]
    public async Task ARowAcrossTheTopOfTheScreenThatGrowsDoesNotMoveTheRowNearestToTheTop()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: static _ => 50);

        (IReadOnlyList<ShownRow> before, IReadOnlyList<ShownRow> after) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    // Row 4 is above the screen by 40. Thus, the top of row 5 is nearest to the top of the screen.
                    list.ScrollTo(offset: 240);
                    IReadOnlyList<ShownRow> first = list.Rows;
                    rows[index: 4].Length = 90;
                    list.Settle();

                    return (first, list.Rows);
                });

        await Assert.That(StartOf(rows: before, index: 5)).IsEqualTo(expected: 10).Within(tolerance: Tolerance);
        await Assert.That(StartOf(rows: after, index: 5)).IsEqualTo(expected: 10).Within(tolerance: Tolerance);
        await Assert.That(StartOf(rows: after, index: 4)).IsEqualTo(expected: -80).Within(tolerance: Tolerance);
    }

    [Test]
    public async Task ARowAtTheTopOfTheScreenThatGrowsMovesTheRowsAfterIt()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: static _ => 50);

        IReadOnlyList<ShownRow> shown =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.ScrollTo(offset: 200);
                    rows[index: 4].Length = 80;
                    list.Settle();

                    return list.Rows;
                });

        await Assert.That(StartOf(rows: shown, index: 4)).IsEqualTo(expected: 0).Within(tolerance: Tolerance);
        await Assert.That(StartOf(rows: shown, index: 5)).IsEqualTo(expected: 80).Within(tolerance: Tolerance);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AChangeAboveTheScreenDoesNotMoveTheRowsOnTheScreen(bool isInsert)
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: Varied);

        (IReadOnlyList<ShownRow> before, IReadOnlyList<ShownRow> after) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.ScrollTo(offset: 1000);
                    IReadOnlyList<ShownRow> first = list.Rows;

                    if (isInsert)
                    {
                        rows.Insert(index: 2, item: new PanelRow(id: 1000, length: 33));
                    }
                    else
                    {
                        rows.RemoveAt(index: 2);
                    }

                    list.Settle();

                    return (first, list.Rows);
                });

        await Assert.That(Places(rows: after)).IsEquivalentTo(
            expected: Places(rows: before),
            ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AChangeBelowTheScreenChangesOnlyTheScrollArea()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: static _ => 50);

        (IReadOnlyList<ShownRow> before, IReadOnlyList<ShownRow> after, double extent) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.ScrollTo(offset: 1000);
                    IReadOnlyList<ShownRow> first = list.Rows;
                    rows.RemoveAt(index: 90);
                    list.Settle();

                    return (first, list.Rows, list.Scroller.ExtentHeight);
                });

        await Assert.That(Places(rows: after)).IsEquivalentTo(
            expected: Places(rows: before),
            ordering: CollectionOrdering.Matching);

        await Assert.That(extent).IsEqualTo(expected: 99 * 50).Within(tolerance: Tolerance);
    }

    // A container that the list uses again has the length of its row from before until WPF measures it. With a panel
    // that puts rows from that length, the layout of a million rows does not end.
    [Test]
    [Arguments(VirtualizationMode.Recycling)]
    [Arguments(VirtualizationMode.Standard)]
    public async Task JumpsInALongListEndWithTheRowsInTheirPlaces(VirtualizationMode mode)
    {
        PanelRow[] rows = [.. Rows(count: 1_000_000, length: static index => 20 + index * 7919L % 180)];

        IReadOnlyList<bool> right =
            await ShownList.Run(
                items: rows,
                options: new ListOptions { Mode = mode },
                test: list =>
                {
                    List<bool> results = [];

                    for (int jump = 1; jump < 12; jump++)
                    {
                        list.ScrollTo(offset: list.Scroller.ExtentHeight * jump / 12);
                        results.Add(item: FillsTheScreen(shown: list.Rows, rows: rows));
                    }

                    return results;
                });

        await Assert.That(right.All(predicate: static isRight => isRight)).IsTrue();
    }

    [Test]
    public async Task AScrollUpMovesTheRowsByTheStepWhenRowsComeThatDidNotShow()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 1000, length: Varied);

        IReadOnlyList<double> moves =
            await ShownList.Run(
                items: rows,
                test: static list =>
                {
                    list.ScrollTo(offset: list.Scroller.ExtentHeight / 2);
                    List<double> results = [];

                    for (int step = 0; step < 40; step++)
                    {
                        ShownRow before = list.Rows[index: 0];
                        list.Scroller.ScrollToVerticalOffset(offset: list.Scroller.VerticalOffset - 30);
                        list.Settle();
                        results.Add(item: StartOf(rows: list.Rows, index: before.Index) - before.Start);
                    }

                    return results;
                });

        await Assert.That(moves.All(predicate: static move => IsClose(first: move, second: 30))).IsTrue();
    }

    // A scroll viewer can measure the panel two times before it arranges it, for example when a scroll bar comes.
    [Test]
    public async Task AScrollKeepsItsPlaceWhenAMeasureComesAgainBeforeTheArrange()
    {
        double offset =
            await ShownList.Run(
                items: Rows(count: 1000, length: Varied),
                test: static list =>
                {
                    Size screen = new(width: ShownList.Screen, height: ShownList.Screen);
                    (list.Panel as IScrollInfo)?.SetVerticalOffset(offset: 500);
                    list.Panel.Measure(availableSize: screen);
                    list.Panel.InvalidateMeasure();
                    list.Panel.Measure(availableSize: screen);
                    list.Settle();

                    return list.Scroller.VerticalOffset;
                });

        await Assert.That(offset).IsEqualTo(expected: 500).Within(tolerance: 60);
    }

    // The rows off the screen keep their lengths. Only the scroll area and the offset show that.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AChangeAboveTheScreenMovesTheOffsetByTheLengthOfTheScrollAreaThatChanged(bool isInsert)
    {
        ObservableCollection<PanelRow> rows = Rows(count: 60, length: Varied);

        (double offsetChange, double extentChange) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    // Each row shows one time, and has a measured length then.
                    for (int step = 0; step < 40; step++)
                    {
                        list.ScrollTo(offset: step * 80);
                    }

                    list.ScrollTo(offset: 1000);
                    double offset = list.Scroller.VerticalOffset;
                    double extent = list.Scroller.ExtentHeight;

                    if (isInsert)
                    {
                        rows.Insert(index: 2, item: new PanelRow(id: 1000, length: 33));
                    }
                    else
                    {
                        rows.RemoveAt(index: 2);
                    }

                    list.Settle();

                    return (list.Scroller.VerticalOffset - offset, list.Scroller.ExtentHeight - extent);
                });

        await Assert.That(offsetChange).IsEqualTo(expected: extentChange).Within(tolerance: Tolerance);
        await Assert.That(Math.Abs(value: extentChange)).IsGreaterThan(minimum: 10);
    }

    [Test]
    public async Task ANewItemOffTheScreenDoesNotKeepTheLengthOfTheItemBeforeIt()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: static index => index == 0 ? 500 : 50);

        double extent =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.ScrollTo(offset: 400);
                    list.ScrollTo(offset: 2000);
                    rows[index: 0] = new PanelRow(id: 1000, length: 50);
                    list.Settle();

                    return list.Scroller.ExtentHeight;
                });

        await Assert.That(extent).IsEqualTo(expected: 100 * 50).Within(tolerance: Tolerance);
    }

    [Test]
    public async Task AScrollToTheStartPutsTheFirstRowAtTheTop()
    {
        IReadOnlyList<ShownRow> shown =
            await ShownList.Run(
                items: Rows(count: 1000, length: Varied),
                test: static list =>
                {
                    list.ScrollTo(offset: list.Scroller.ExtentHeight / 2);
                    list.ScrollTo(offset: 0);

                    return list.Rows;
                });

        await Assert.That(shown[index: 0].Index).IsEqualTo(expected: 0);
        await Assert.That(shown[index: 0].Start).IsEqualTo(expected: 0).Within(tolerance: Tolerance);
    }

    [Test]
    public async Task AListAtItsEndStaysThereWhenARowGrows()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: Varied);

        ShownRow last =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.Scroller.ScrollToEnd();
                    list.Settle();
                    rows[index: 99].Length += 60;
                    list.Settle();

                    return list.Rows.Single(predicate: static row => row.Index == 99);
                });

        await Assert.That(last.Index).IsEqualTo(expected: 99);
        await Assert.That(last.End).IsEqualTo(expected: ShownList.Screen).Within(tolerance: Tolerance);
    }

    [Test]
    public async Task RowsThatReplacePlaceholdersDoNotMoveTheRowAtTheTopOfTheScreen()
    {
        VirtualItemList items = new(hasEventForEachPosition: true);
        Load(items: items, first: 0, count: 40);

        (double extentBefore, double extentAfter, ShownRow before, IReadOnlyList<ShownRow> after) =
            await ShownList.Run(
                items: items,
                test: list =>
                {
                    double extent = list.Scroller.ExtentHeight;
                    list.ScrollTo(offset: extent / 2);
                    double extentWithPlaceholders = list.Scroller.ExtentHeight;
                    ShownRow top = list.Rows[index: 0];
                    Load(items: items, first: top.Index - 20, count: 60);
                    list.Settle();

                    return (extent, extentWithPlaceholders, top, list.Rows);
                });

        // A placeholder is lower than the rows, and must not make the list shorter.
        await Assert.That(extentAfter).IsEqualTo(expected: extentBefore).Within(tolerance: Tolerance);
        await Assert.That(before.Id).IsEqualTo(expected: -1);
        await Assert.That(after[index: 0].Id).IsEqualTo(expected: before.Index);
        await Assert.That(after[index: 0].Start).IsEqualTo(expected: before.Start).Within(tolerance: Tolerance);

        return;

        static void Load(VirtualItemList items, int first, int count)
        {
            VirtualRows rows =
                new(
                    TotalCount: 10_000,
                    Offset: first,
                    Items:
                    [
                        .. Enumerable.Range(start: first, count: count)
                            .Select(selector: static index => new PanelRow(id: index, length: Varied(index: index)))
                    ]);

            IEnumerable<ItemChange> changes =
                items.Update(newRows: rows, positions: () => Enumerable.Range(start: first, count: count));

            foreach (ItemChange change in changes.ToArray())
            {
                items.Replace(change: change);
            }
        }
    }

    [Test]
    [Arguments(5)]
    [Arguments(700)]
    [Arguments(999)]
    public async Task ScrollIntoViewShowsARowInFull(int index)
    {
        IReadOnlyList<ShownRow> shown =
            await ShownList.Run(
                items: Rows(count: 1000, length: Varied),
                test: list =>
                {
                    list.ScrollIntoView(index: index);

                    return list.Rows;
                });

        ShownRow row = shown.Single(predicate: row => row.Index == index);

        await Assert.That(row.Start).IsGreaterThanOrEqualTo(minimum: -Tolerance);
        await Assert.That(row.End).IsLessThanOrEqualTo(maximum: ShownList.Screen + Tolerance);
    }

    // The shortest scroll puts a row from below at the end of the screen, and a row from above at the start.
    [Test]
    public async Task ScrollIntoViewPutsARowAtTheNearestEdgeOfTheScreen()
    {
        (IReadOnlyList<ShownRow> fromAbove, IReadOnlyList<ShownRow> fromBelow) =
            await ShownList.Run(
                items: Rows(count: 1000, length: Varied),
                test: static list =>
                {
                    list.ScrollIntoView(index: 700);
                    IReadOnlyList<ShownRow> first = list.Rows;
                    list.ScrollIntoView(index: 999);
                    list.ScrollIntoView(index: 700);

                    return (first, list.Rows);
                });

        await Assert.That(fromAbove.Single(predicate: static row => row.Index == 700).End)
            .IsEqualTo(expected: ShownList.Screen)
            .Within(tolerance: Tolerance);

        await Assert.That(StartOf(rows: fromBelow, index: 700)).IsEqualTo(expected: 0).Within(tolerance: Tolerance);
    }

    [Test]
    public async Task ScrollIntoViewShowsALongRowFromItsStartAndLeavesARowThatShows()
    {
        (IReadOnlyList<ShownRow> longRow, double before, double after) =
            await ShownList.Run(
                items: Rows(count: 100, length: static index => index == 50 ? 500 : 40),
                test: static list =>
                {
                    list.ScrollIntoView(index: 50);
                    IReadOnlyList<ShownRow> first = list.Rows;
                    list.ScrollTo(offset: 400);
                    double offset = list.Scroller.VerticalOffset;
                    list.ScrollIntoView(index: 12);

                    return (first, offset, list.Scroller.VerticalOffset);
                });

        await Assert.That(StartOf(rows: longRow, index: 50)).IsEqualTo(expected: 0).Within(tolerance: Tolerance);
        await Assert.That(after).IsEqualTo(expected: before);
    }

    // The panel of WPF is the reference. The keys must select the same rows with no setting on the list box.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    public async Task TheKeysSelectTheSameRowsAsWithThePanelOfWpf()
    {
        IReadOnlyList<int> expected = await Selected(panelType: typeof(VirtualizingStackPanel));
        IReadOnlyList<int> actual = await Selected(panelType: typeof(VirtualizingRowPanel));

        await Assert.That(actual).IsEquivalentTo(expected: expected, ordering: CollectionOrdering.Matching);
        await Assert.That(actual.Distinct().Count()).IsGreaterThan(minimum: 6);

        return;

        static Task<IReadOnlyList<int>> Selected(Type panelType) =>
            ShownList.Run<IReadOnlyList<int>>(
                items: Rows(count: 300, length: Varied),
                options: new ListOptions { PanelType = panelType },
                test: list =>
                {
                    // The unit of this panel is always the pixel.
                    if (panelType == typeof(VirtualizingStackPanel))
                    {
                        VirtualizingPanel.SetScrollUnit(element: list.List, value: ScrollUnit.Pixel);
                        list.Settle();
                    }

                    list.Focus(index: 0);
                    List<int> selected = [];

                    foreach (Key key in new[]
                             {
                                 Key.Down, Key.Down, Key.Down, Key.Down, Key.Down, Key.Down, Key.Down, Key.Down,
                                 Key.Up, Key.PageDown, Key.PageDown, Key.PageUp, Key.End, Key.Up, Key.PageUp,
                                 Key.Home, Key.Up
                             })
                    {
                        list.Press(key: key);
                        selected.Add(item: list.List.SelectedIndex);
                    }

                    return selected;
                });
    }

    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    public async Task TheContainerWithTheFocusStaysWithItsRowOffTheScreen()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 1000, length: static _ => 50);

        (bool isKept, int index, double start, int containers) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    ListBoxItem container = list.Focus(index: 2);
                    list.ScrollTo(offset: 20_000);
                    rows.Insert(index: 0, item: new PanelRow(id: 1000, length: 50));
                    list.Settle();
                    bool hasFocus = container.IsKeyboardFocused;
                    int position = list.List.ItemContainerGenerator.IndexFromContainer(container: container);
                    int count = list.Panel.Children.Count;
                    list.ScrollTo(offset: 0);

                    return (hasFocus, position, StartOf(rows: list.Rows, index: position), count);
                });

        await Assert.That(isKept).IsTrue();
        await Assert.That(index).IsEqualTo(expected: 3);
        await Assert.That(start).IsEqualTo(expected: 150).Within(tolerance: Tolerance);

        // Four or five rows show, there is one on each side of them, and the row with the focus is one more.
        await Assert.That(containers).IsLessThanOrEqualTo(maximum: 8);
    }

    [Test]
    [Arguments(VirtualizationMode.Recycling)]
    [Arguments(VirtualizationMode.Standard)]
    public async Task ASelectedRowIsSelectedAgainWhenItComesBack(VirtualizationMode mode)
    {
        (bool isSelected, IReadOnlyList<ShownRow> away) =
            await ShownList.Run(
                items: Rows(count: 1000, length: static _ => 50),
                options: new ListOptions { Mode = mode },
                test: static list =>
                {
                    list.List.SelectedIndex = 1;
                    list.ScrollTo(offset: 10_000);
                    IReadOnlyList<ShownRow> far = list.Rows;
                    far = [.. far.Where(predicate: static row => row.Container.IsSelected)];
                    list.ScrollTo(offset: 0);

                    return (list.Rows[index: 1].Container.IsSelected, far);
                });

        await Assert.That(isSelected).IsTrue();
        await Assert.That(away).IsEmpty();
    }

    [Test]
    [Arguments(VirtualizationMode.Recycling, true)]
    [Arguments(VirtualizationMode.Standard, false)]
    public async Task TheListUsesItsContainersAgainWhenItsModeIsRecycling(VirtualizationMode mode, bool isReused)
    {
        int containers =
            await ShownList.Run(
                items: Rows(count: 1000, length: static _ => 50),
                options: new ListOptions { Mode = mode },
                test: static list =>
                {
                    HashSet<ListBoxItem> seen = [];

                    for (int step = 0; step < 50; step++)
                    {
                        list.ScrollTo(offset: step * 200);
                        seen.UnionWith(other: list.Rows.Select(selector: static row => row.Container));
                    }

                    return seen.Count;
                });

        await Assert.That(containers < 20).IsEqualTo(expected: isReused);
    }

    [Test]
    [Arguments(VirtualizationMode.Recycling)]
    [Arguments(VirtualizationMode.Standard)]
    public async Task RandomChangesLeaveEachRowInItsPlace(VirtualizationMode mode)
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: Varied);

        string wrong =
            await ShownList.Run(
                items: rows,
                options: new ListOptions { Mode = mode },
                test: list =>
                {
                    Random random = new(Seed: 38);

                    for (int step = 0; step < 300; step++)
                    {
                        string change = Change(list: list, rows: rows, random: random, id: 1000 + step);
                        list.Settle();

                        if (!FillsTheScreen(shown: list.Rows, rows: rows))
                        {
                            return $"step {step}, {change}";
                        }
                    }

                    return string.Empty;
                });

        await Assert.That(wrong).IsEmpty();

        return;

        static string Change(ShownList list, ObservableCollection<PanelRow> rows, Random random, int id)
        {
            int index = random.Next(maxValue: rows.Count);
            int other = random.Next(maxValue: rows.Count);

            switch (random.Next(maxValue: 7))
            {
                case 0:
                    rows.Insert(index: index, item: new PanelRow(id: id, length: Varied(index: id)));

                    return "insert";
                case 1 when rows.Count > 50:
                    rows.RemoveAt(index: index);

                    return "remove";
                case 2:
                    rows[index: index] = new PanelRow(id: id, length: Varied(index: id));

                    return "replace";
                case 3:
                    rows.Move(oldIndex: index, newIndex: other);

                    return "move";
                case 4:
                    rows[index: index].Length = 20 + random.Next(maxValue: 100);

                    return "length";
                case 5:
                    list.List.ScrollIntoView(item: rows[index: index]);

                    return "scroll into view";
                default:
                    list.Scroller.ScrollToVerticalOffset(
                        offset: random.NextDouble() * list.Scroller.ScrollableHeight);

                    return "scroll";
            }
        }
    }

    [Test]
    public async Task AResetShowsTheNewRows()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: static _ => 50);

        (int empty, double extent, IReadOnlyList<ShownRow> shown) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.ScrollTo(offset: 2000);
                    rows.Clear();
                    list.Settle();
                    int children = list.Panel.Children.Count;
                    double length = list.Scroller.ExtentHeight;
                    rows.Add(item: new PanelRow(id: 7, length: 30));
                    list.Settle();

                    return (children, length, list.Rows);
                });

        await Assert.That(empty).IsEqualTo(expected: 0);
        await Assert.That(extent).IsEqualTo(expected: 0);
        await Assert.That(shown.Single().Id).IsEqualTo(expected: 7);
        await Assert.That(shown.Single().Start).IsEqualTo(expected: 0).Within(tolerance: Tolerance);
    }

    // Rows with no length start at the same place as the row after them. A scroll to that place starts at the first of
    // them. Thus, the rows are on the screen, and not above it, when their lengths come together with the scroll.
    [Test]
    public async Task AScrollToRowsWithNoLengthShowsTheFirstOfThemWhenTheirLengthsCome()
    {
        ObservableCollection<PanelRow> rows =
            Rows(count: 100, length: static index => index is >= 50 and < 53 ? 0 : 40);

        IReadOnlyList<ShownRow> shown =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.ScrollIntoView(index: 53);
                    double offset = list.Scroller.VerticalOffset + StartOf(rows: list.Rows, index: 53);

                    foreach (PanelRow row in rows.Skip(count: 50).Take(count: 3))
                    {
                        row.Length = 40;
                    }

                    // The scroll viewer scrolls after a layout. The panel must get the scroll and the lengths in one
                    // layout.
                    if (list.Panel is IScrollInfo panel)
                    {
                        panel.SetVerticalOffset(offset: offset);
                    }

                    list.Settle();

                    return list.Rows;
                });

        await Assert.That(StartOf(rows: shown, index: 50)).IsEqualTo(expected: 0).Within(tolerance: Tolerance);
        await Assert.That(FillsTheScreen(shown: shown, rows: rows)).IsTrue();
    }

    // The content of a row can come after the first layout.
    [Test]
    public async Task RowsThatGetTheirLengthsLateFillTheScreen()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 1000, length: static _ => 0);

        (IReadOnlyList<ShownRow> first, IReadOnlyList<ShownRow> jumped) =
            await ShownList.Run(
                items: rows,
                test: static list =>
                {
                    GiveLengths(list: list);
                    IReadOnlyList<ShownRow> start = list.Rows;
                    list.ScrollTo(offset: list.Scroller.ExtentHeight / 2);
                    GiveLengths(list: list);

                    return (start, list.Rows);
                });

        await Assert.That(first[index: 0].Index).IsEqualTo(expected: 0);
        await Assert.That(FillsTheScreen(shown: first, rows: rows)).IsTrue();
        await Assert.That(jumped[index: 0].Index).IsGreaterThan(minimum: 100);
        await Assert.That(FillsTheScreen(shown: jumped, rows: rows)).IsTrue();

        return;

        // Each row that has a container gets its length, until no row waits for one.
        static void GiveLengths(ShownList list)
        {
            for (int round = 0; round < 200; round++)
            {
                PanelRow[] waiting =
                [
                    .. list.Panel.Children.OfType<ListBoxItem>()
                        .Select(selector: static container => container.Content)
                        .OfType<PanelRow>()
                        .Where(predicate: static row => row.Length <= 0)
                ];

                if (waiting.Length == 0)
                {
                    return;
                }

                foreach (PanelRow row in waiting)
                {
                    row.Length = 40;
                }

                list.Settle();
            }
        }
    }

    [Test]
    public async Task AListFromLeftToRightPutsEachColumnAtTheSumOfTheLengthsBeforeIt()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 200, length: Varied);

        (double offset, IReadOnlyList<ShownRow> shown, double extent) =
            await ShownList.Run(
                items: rows,
                options: new ListOptions { Orientation = Orientation.Horizontal },
                test: static list =>
                {
                    for (int step = 0; step < 20; step++)
                    {
                        list.Scroller.ScrollToHorizontalOffset(offset: list.Scroller.HorizontalOffset + 50);
                        list.Settle();
                    }

                    return (list.Scroller.HorizontalOffset, list.Rows, list.Scroller.ExtentWidth);
                });

        await Assert.That(offset).IsEqualTo(expected: 1000).Within(tolerance: Tolerance);
        await Assert.That(extent).IsGreaterThan(minimum: 5000);

        await Assert.That(
                shown.All(
                    predicate: row =>
                        IsClose(
                            first: row.Start + offset,
                            second: rows.Take(count: row.Index).Sum(selector: static before => before.Length))))
            .IsTrue();
    }

    [Test]
    public async Task AChangeOfTheOrientationForgetsTheLengths()
    {
        double extent =
            await ShownList.Run(
                items: Rows(count: 100, length: static _ => 50),
                options: new ListOptions { Across = 80 },
                test: static list =>
                {
                    list.ScrollTo(offset: 1000);

                    if (list.Panel is VirtualizingRowPanel panel)
                    {
                        panel.Orientation = Orientation.Horizontal;
                    }

                    list.Settle();

                    return list.Scroller.ExtentWidth;
                });

        // Each row is 80 wide.
        await Assert.That(extent).IsEqualTo(expected: 100 * 80).Within(tolerance: Tolerance);
    }

    [Test]
    public async Task TheListScrollsAcrossARowThatIsWiderThanTheScreen()
    {
        (double most, double left, int measured) =
            await ShownList.Run(
                items: Rows(count: 100, length: static _ => 50),
                options: new ListOptions { Across = 300 },
                test: static list =>
                {
                    list.Scroller.ScrollToRightEnd();
                    list.Settle();
                    ListBoxItem container = list.Rows[index: 0].Container;

                    return (list.Scroller.HorizontalOffset,
                        container.TranslatePoint(point: new Point(x: 0, y: 0), relativeTo: list.Scroller).X,
                        list.Rows.Count);
                });

        await Assert.That(most).IsEqualTo(expected: 100).Within(tolerance: Tolerance);
        await Assert.That(left).IsEqualTo(expected: -100).Within(tolerance: Tolerance);
        await Assert.That(measured).IsEqualTo(expected: 4);
    }

    [Test]
    public async Task EachScrollCommandMovesByItsLength()
    {
        double wheel = SystemParameters.WheelScrollLines is >= 0 and var lines ? lines * 16 : ShownList.Screen;

        IReadOnlyList<double> offsets =
            await ShownList.Run<IReadOnlyList<double>>(
                items: Rows(count: 100, length: static _ => 50),
                options: new ListOptions { Across = 5000 },
                test: static list =>
                {
                    IScrollInfo scroll = list.Panel as IScrollInfo ?? throw new InvalidOperationException();
                    List<double> results = [];

                    foreach (Action command in new[]
                             {
                                 scroll.LineDown, scroll.LineDown, scroll.LineUp, scroll.PageDown, scroll.PageDown,
                                 scroll.PageUp, scroll.MouseWheelDown, scroll.MouseWheelDown, scroll.MouseWheelUp
                             })
                    {
                        command();
                        results.Add(item: scroll.VerticalOffset);
                    }

                    foreach (Action command in new[]
                             {
                                 scroll.LineRight, scroll.LineRight, scroll.LineLeft, scroll.PageRight,
                                 scroll.PageRight, scroll.PageLeft, scroll.MouseWheelRight, scroll.MouseWheelRight,
                                 scroll.MouseWheelLeft
                             })
                    {
                        command();
                        results.Add(item: scroll.HorizontalOffset);
                    }

                    return results;
                });

        double[] expected =
        [
            16, 32, 16, 216, 416, 216, 216 + wheel, 216 + 2 * wheel, 216 + wheel
        ];

        await Assert.That(offsets)
            .IsEquivalentTo(expected: [.. expected, .. expected], ordering: CollectionOrdering.Matching);
    }

    [Test]
    public async Task AnOffsetOutsideTheListStopsAtItsEndsAndOneThatIsNoNumberIsAnError()
    {
        (double after, double before, bool isError) =
            await ShownList.Run(
                items: Rows(count: 100, length: static _ => 50),
                test: static list =>
                {
                    IScrollInfo scroll = list.Panel as IScrollInfo ?? throw new InvalidOperationException();
                    scroll.SetVerticalOffset(offset: 1_000_000);
                    double most = scroll.VerticalOffset;
                    scroll.SetVerticalOffset(offset: -5);
                    double least = scroll.VerticalOffset;

                    try
                    {
                        scroll.SetVerticalOffset(offset: double.NaN);

                        return (most, least, false);
                    }
                    catch (ArgumentException)
                    {
                        return (most, least, true);
                    }
                });

        await Assert.That(after).IsEqualTo(expected: 100 * 50 - ShownList.Screen).Within(tolerance: Tolerance);
        await Assert.That(before).IsEqualTo(expected: 0);
        await Assert.That(isError).IsTrue();
    }

    [Test]
    public async Task ARowThatShowsInPartComesIntoViewInFull()
    {
        IReadOnlyList<ShownRow> shown =
            await ShownList.Run(
                items: Rows(count: 100, length: static _ => 60),
                test: static list =>
                {
                    list.Rows[index: 3].Container.BringIntoView();
                    list.Settle();

                    return list.Rows;
                });

        await Assert.That(shown.Single(predicate: static row => row.Index == 3).End)
            .IsEqualTo(expected: ShownList.Screen)
            .Within(tolerance: Tolerance);
    }

    // A click on a row brings it into view. A row that covers the whole screen shows as much as it can.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ARowThatCoversTheScreenStaysInItsPlaceWhenItComesIntoView(bool isWithPosition)
    {
        (double before, double after) =
            await ShownList.Run(
                items: Rows(count: 100, length: static index => index == 50 ? 500 : 40),
                test: list =>
                {
                    list.ScrollIntoView(index: 50);
                    list.ScrollTo(offset: list.Scroller.VerticalOffset + 150);
                    double offset = list.Scroller.VerticalOffset;

                    if (isWithPosition)
                    {
                        list.ScrollIntoView(index: 50);
                    }
                    else
                    {
                        list.Rows.Single().Container.BringIntoView();
                        list.Settle();
                    }

                    return (offset, list.Scroller.VerticalOffset);
                });

        await Assert.That(after).IsEqualTo(expected: before);
    }

    // The Tab key goes from row to row, also past the last row on the screen, and the list scrolls with it. The rows
    // before the first position have a different length from the estimate.
    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheTabKeyGoesToTheRowsThatAreNotOnTheScreen(bool isBackward)
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: Varied);

        (IReadOnlyList<int> stops, bool isInPlace) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    KeyboardNavigation.SetTabNavigation(element: list.List, mode: KeyboardNavigationMode.Continue);
                    list.ScrollIntoView(index: 50);
                    list.Focus(index: 50);
                    List<int> positions = [];
                    bool fills = true;

                    for (int step = 0; step < 12; step++)
                    {
                        (Keyboard.FocusedElement as UIElement)?.MoveFocus(
                            request: new TraversalRequest(
                                focusNavigationDirection: isBackward
                                    ? FocusNavigationDirection.Previous
                                    : FocusNavigationDirection.Next));

                        list.Settle();

                        int position =
                            Keyboard.FocusedElement is ListBoxItem row
                                ? list.List.ItemContainerGenerator.IndexFromContainer(container: row)
                                : -1;

                        positions.Add(item: position);

                        fills &= FillsTheScreen(shown: list.Rows, rows: rows)
                                 && list.Rows.Any(predicate: shown => shown.Index == position);
                    }

                    return (positions, fills);
                });

        await Assert.That(stops)
            .IsEquivalentTo(
                expected: Enumerable.Range(start: 1, count: 12)
                    .Select(selector: step => isBackward ? 50 - step : 50 + step),
                ordering: CollectionOrdering.Matching);

        await Assert.That(isInPlace).IsTrue();
    }

    [Test]
    [NotInParallel(constraintKey: ShownList.FocusKey)]
    [Retry(times: ShownList.FocusRetries)]
    public async Task AKeyThatSelectsTheNextRowDoesNotScrollAcrossRowsWiderThanTheScreen()
    {
        (double before, double after, int selected) =
            await ShownList.Run(
                items: Rows(count: 100, length: static _ => 40),
                options: new ListOptions { Across = 600 },
                test: static list =>
                {
                    list.List.SelectedIndex = 1;
                    list.Focus(index: 1);
                    list.Scroller.ScrollToHorizontalOffset(offset: 100);
                    list.Settle();
                    double offset = list.Scroller.HorizontalOffset;
                    list.Press(key: Key.Down);

                    return (offset, list.Scroller.HorizontalOffset, list.List.SelectedIndex);
                });

        await Assert.That(before).IsEqualTo(expected: 100);
        await Assert.That(selected).IsEqualTo(expected: 2);
        await Assert.That(after).IsEqualTo(expected: before);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(100)]
    public async Task APositionThatIsNotInTheListDoesNotScroll(int index)
    {
        double offset =
            await ShownList.Run(
                items: Rows(count: 100, length: static _ => 50),
                test: list =>
                {
                    list.ScrollTo(offset: 1000);

                    if (list.Panel is VirtualizingPanel panel)
                    {
                        panel.BringIndexIntoViewPublic(index: index);
                    }

                    list.Settle();

                    return list.Scroller.VerticalOffset;
                });

        await Assert.That(offset).IsEqualTo(expected: 1000).Within(tolerance: Tolerance);
    }

    [Test]
    public async Task AnElementOutsideThePanelAndAnEmptyPartDoNotScroll()
    {
        (Rect outside, Rect empty, double offset) =
            await ShownList.Run(
                items: Rows(count: 100, length: static _ => 60),
                test: static list =>
                {
                    // The part of the last row is below the screen. Thus, its full rectangle would scroll.
                    ListBoxItem last = list.Rows[index: 3].Container;
                    Rect part = new(size: last.RenderSize);

                    (Rect Outside, Rect Empty) result =
                        list.Panel is IScrollInfo scroll
                            ? (scroll.MakeVisible(visual: list.List, rectangle: part),
                                scroll.MakeVisible(visual: last, rectangle: Rect.Empty))
                            : throw new InvalidOperationException();

                    list.Settle();

                    return (result.Outside, result.Empty, list.Scroller.VerticalOffset);
                });

        await Assert.That(outside).IsEqualTo(expected: Rect.Empty);
        await Assert.That(empty).IsEqualTo(expected: Rect.Empty);
        await Assert.That(offset).IsEqualTo(expected: 0);
    }

    [Test]
    public async Task APanelThatLeavesItsListDoesNotFollowTheListAgain()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: static _ => 50);

        (Size size, bool isMeasureValid) =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    Panel panel = list.Panel;
                    panel.IsItemsHost = false;
                    list.Settle();
                    rows.RemoveAt(index: 0);

                    return (panel.DesiredSize, panel.IsMeasureValid);
                });

        await Assert.That(size).IsEqualTo(expected: new Size(width: 0, height: 0));
        await Assert.That(isMeasureValid).IsTrue();
    }

    [Test]
    public async Task ANewPanelShowsTheRowsAndFollowsTheList()
    {
        ObservableCollection<PanelRow> rows = Rows(count: 100, length: static _ => 50);

        IReadOnlyList<ShownRow> shown =
            await ShownList.Run(
                items: rows,
                test: list =>
                {
                    list.ReplacePanel();
                    rows.RemoveAt(index: 0);
                    list.Settle();

                    return list.Rows;
                });

        await Assert.That(FillsTheScreen(shown: shown, rows: rows)).IsTrue();
    }

    [Test]
    public async Task AListInAParentWithNoLimitIsAsLongAsTheWindowAndFollowsIt()
    {
        using DispatcherThread thread = new();

        (double first, double second, int containers) =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    ListBox list =
                        new()
                        {
                            ItemsSource = Enumerable.Range(start: 0, count: 5000),
                            ItemsPanel = new ItemsPanelTemplate(
                                root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)))
                        };

                    StackPanel parent = new();
                    parent.Children.Add(element: list);

                    Window window =
                        new()
                        {
                            Content = parent,
                            Left = -5000,
                            Width = 300,
                            Height = 400,
                            ShowActivated = false,
                            ShowInTaskbar = false
                        };

                    window.Show();
                    Settle();
                    double before = list.ActualHeight;

                    int count =
                        Enumerable.Range(start: 0, count: 5000)
                            .Count(
                                predicate: index =>
                                    list.ItemContainerGenerator.ContainerFromIndex(index: index) is not null);

                    window.Height = 600;
                    Settle();
                    double after = list.ActualHeight;
                    window.Close();

                    return (before, after, count);

                    static void Settle() =>
                        Dispatcher.CurrentDispatcher.Invoke(
                            callback: static () => { },
                            priority: DispatcherPriority.ApplicationIdle);
                });

        await Assert.That(first).IsGreaterThan(minimum: 300);
        await Assert.That(first).IsLessThanOrEqualTo(maximum: 410);
        await Assert.That(second - first).IsEqualTo(expected: 200).Within(tolerance: 2);
        await Assert.That(containers).IsLessThan(maximum: 40);
    }

    [Test]
    public async Task AListThatMovesToAnotherWindowFollowsOnlyThatWindow()
    {
        using DispatcherThread thread = new();

        (double first, double second, bool isMeasureValid) =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    ListBox list =
                        new()
                        {
                            ItemsSource = Enumerable.Range(start: 0, count: 5000),
                            ItemsPanel = new ItemsPanelTemplate(
                                root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)))
                        };

                    StackPanel parent = new();
                    parent.Children.Add(element: list);
                    Window from = Show(content: parent, height: 400);
                    double before = list.ActualHeight;

                    from.Content = new Border();
                    Window to = Show(content: parent, height: 600);
                    double after = list.ActualHeight;

                    VirtualizingRowPanel panel = ShownVirtual.Descendants<VirtualizingRowPanel>(element: list).First();

                    // This handler comes after the one of the panel. Thus, it sees what that one did.
                    bool isValid = false;
                    from.SizeChanged += (_, _) => isValid = panel.IsMeasureValid;
                    from.Height = 500;
                    Settle();
                    from.Close();
                    to.Close();

                    return (before, after, isValid);
                });

        await Assert.That(second - first).IsEqualTo(expected: 200).Within(tolerance: 2);
        await Assert.That(isMeasureValid).IsTrue();

        return;

        static Window Show(UIElement content, double height)
        {
            Window window =
                new()
                {
                    Content = content,
                    Left = -5000,
                    Width = 300,
                    Height = height,
                    ShowActivated = false,
                    ShowInTaskbar = false
                };

            window.Show();
            Settle();

            return window;
        }

        static void Settle() =>
            Dispatcher.CurrentDispatcher.Invoke(
                callback: static () => { },
                priority: DispatcherPriority.ApplicationIdle);
    }

    [Test]
    public async Task AContainerThatIsNoElementIsAnError()
    {
        using DispatcherThread thread = new();

        string? message =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    ListWithNoElements list =
                        new()
                        {
                            ItemsSource = Rows(count: 1, length: static _ => 50),
                            ItemsPanel = new ItemsPanelTemplate(
                                root: new FrameworkElementFactory(type: typeof(VirtualizingRowPanel)))
                        };

                    // Without this, an element that is not in a window has no style, and thus no template.
                    list.BeginInit();
                    list.EndInit();

                    try
                    {
                        list.Measure(availableSize: new Size(width: 100, height: 100));

                        return null;
                    }
                    catch (InvalidOperationException exception)
                    {
                        return exception.Message;
                    }
                });

        await Assert.That(message).IsEqualTo(expected: "The container of a row must be a UIElement.");
    }

    [Test]
    public async Task APanelWithNoItemsControlHasNoSize()
    {
        using DispatcherThread thread = new();

        Size size =
            await thread.Dispatcher.InvokeAsync(
                callback: static () =>
                {
                    VirtualizingRowPanel panel = new();
                    panel.Measure(availableSize: new Size(width: 100, height: 100));

                    return panel.DesiredSize;
                });

        await Assert.That(size).IsEqualTo(expected: new Size(width: 0, height: 0));
    }

    private static double Varied(int index) => 20 + index * 37 % 60;

    private static ObservableCollection<PanelRow> Rows(int count, Func<int, double> length) =>
    [
        .. Enumerable.Range(start: 0, count: count)
            .Select(selector: index => new PanelRow(id: index, length: length(arg: index)))
    ];

    private static bool IsClose(double first, double second) => Math.Abs(value: first - second) <= Tolerance;

    private static double StartOf(IEnumerable<ShownRow> rows, int index) =>
        rows.Single(predicate: row => row.Index == index).Start;

    // The rows and their places, with no positions, because a change above the rows changes those.
    private static IReadOnlyList<(int Id, double Start)> Places(IEnumerable<ShownRow> rows) =>
        [.. rows.Select(selector: static row => (row.Id, Math.Round(a: row.Start)))];

    // True when each position shows its own row with the length of the row, each row starts where the one before it
    // ends, and the rows leave no space that a row could fill.
    private static bool FillsTheScreen(IReadOnlyCollection<ShownRow> shown, IReadOnlyList<PanelRow> rows) =>
        shown.Count > 0
        && shown.All(
            predicate: row =>
                row.Id == rows[index: row.Index].Id
                && IsClose(first: row.Length, second: rows[index: row.Index].Length))
        && shown.Zip(second: shown.Skip(count: 1), resultSelector: static (row, next) => (Row: row, Next: next))
            .All(
                predicate: static pair =>
                    pair.Next.Index == pair.Row.Index + 1 && IsClose(first: pair.Next.Start, second: pair.Row.End))
        && shown.Min(selector: static row => row.Start) <= Tolerance
        && (shown.Max(selector: static row => row.End) >= ShownList.Screen - Tolerance || shown.Count == rows.Count);

    private sealed class ListWithNoElements : ItemsControl
    {
        protected override DependencyObject GetContainerForItemOverride() => new();

        protected override bool IsItemItsOwnContainerOverride(object item) => false;
    }
}
