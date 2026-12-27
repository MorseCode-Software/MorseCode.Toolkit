using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;
#if NET10_0_OR_GREATER
using Avalonia.Headless;
#endif

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks the rows of a <see cref="VirtualizingRowPanel" /> that has no limit of its length, and that no scroll
///     viewer scrolls. A row with no container cannot come there.
/// </summary>
public sealed class VirtualizingRowPanelNoScrollTests
{
    private const int Count = 300;
    private const int ScreenHeight = 400;

    private static readonly int[] RowsToShow = [10, 800, 400, 999, 0];

    private const string ScrollBarIsOff = "the scroll bar of the list is off";
    private const string NoScrollViewer = "the list has no scroll viewer";

    [Test]
    [Arguments(ScrollBarIsOff)]
    [Arguments(NoScrollViewer)]
    public Task AListThatThePageScrollsMakesOnlyTheRowsThatShow(string cause) =>
        TestApplication.Run(
            test: async () =>
            {
                ItemsControl list = cause == NoScrollViewer ? new ItemsControl() : new ListBox();

                list.ItemsSource = Enumerable.Range(start: 0, count: Count).ToList();
                list.ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel());

                if (cause == ScrollBarIsOff)
                {
                    ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);
                }

                // The scroll viewer around the list scrolls the list as one element.
                ScrollViewer around = new() { Content = list };
                Window window = Show(content: around);

                around.Offset = new Vector(x: 0, y: around.Extent.Height - around.Viewport.Height);
                Settle(window: window);

                int containers = list.GetRealizedContainers().Count();

                bool isLastRowOnTheScreen =
                    list.ContainerFromIndex(index: Count - 1) is { } last
                    && last.TranslatePoint(point: new Point(x: 0, y: last.Bounds.Height), relativeTo: around)
                        is { Y: > 0 and var bottom }
                    && bottom <= around.Bounds.Height + 0.5;

                window.Close();

                await Assert.That(containers).IsGreaterThan(minimum: 0);
                await Assert.That(containers).IsLessThan(maximum: 60);
                await Assert.That(isLastRowOnTheScreen).IsTrue();
            });

    // The scroll viewer around the list shows the row, because the list does not scroll.
    [Test]
    [Arguments(ScrollBarIsOff)]
    [Arguments(NoScrollViewer)]
    public Task AScrollToARowOfAListThatShowsEachRowScrollsTheScrollViewerAroundIt(string cause) =>
        TestApplication.Run(
            test: async () =>
            {
                ItemsControl list = cause == NoScrollViewer ? new ItemsControl() : new ListBox();

                list.ItemsSource = Enumerable.Range(start: 0, count: Count).ToList();
                list.ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel());

                if (cause == ScrollBarIsOff)
                {
                    ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);
                }

                ScrollViewer around = new() { Content = list };
                Window window = Show(content: around);

                list.ScrollIntoView(index: 200);
                Settle(window: window);

                bool isOnTheScreen =
                    list.ContainerFromIndex(index: 200) is { } row
                    && row.TranslatePoint(point: default, relativeTo: around) is { Y: >= -0.5 and var top }
                    && top + row.Bounds.Height <= around.Bounds.Height + 0.5;

                window.Close();

                await Assert.That(isOnTheScreen).IsTrue();
            });

    [Test]
    public Task AListFromLeftToRightThatThePageScrollsMakesOnlyTheRowsThatShow() =>
        TestApplication.Run(
            test: static async () =>
            {
                ItemsControl list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: Count).ToList(),
                        ItemsPanel =
                            new FuncTemplate<Panel?>(
                                func: static () => new VirtualizingRowPanel { Orientation = Orientation.Horizontal })
                    };

                Window window =
                    Show(
                        content: new ScrollViewer
                        {
                            Content = list,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
                        });

                int containers = list.GetRealizedContainers().Count();
                window.Close();

                await Assert.That(containers).IsGreaterThan(minimum: 0);
                await Assert.That(containers).IsLessThan(maximum: 60);
            });

    // The first measure must not make a container for each row before the panel knows that its scroll viewer scrolls
    // it.
    [Test]
    public Task AListWithNoLimitThatItsScrollViewerScrollsNeverMakesAContainerForEachRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                ListBox list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: 5000).ToList(),
                        ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel())
                    };

                int prepared = 0;
                list.ContainerPrepared += (_, _) => prepared++;

                StackPanel parent = new();
                parent.Children.Add(item: list);
                Window window = Show(content: parent);
                window.Close();

                await Assert.That(prepared).IsGreaterThan(minimum: 0);
                await Assert.That(prepared).IsLessThan(maximum: 60);
            });

    // A list that is not in a window has no window that limits its length. Its scroll viewer still scrolls it,
    // thus the screen of the panel is the viewport. A control that is not in a window finds no theme, and a row
    // with no theme has no height. The theme of the test gives each row a height.
    [Test]
    public Task AListThatLeftItsWindowNeverMakesAContainerForEachRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                ListBox list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: 5000).ToList(),
                        ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel()),
                        ItemContainerTheme =
                            new ControlTheme(targetType: typeof(ListBoxItem))
                            {
                                Setters = { new Setter(property: Layoutable.HeightProperty, value: 20.0) }
                            }
                    };

                int prepared = 0;
                list.ContainerPrepared += (_, _) => prepared++;

                StackPanel parent = new();
                parent.Children.Add(item: list);
                Window window = Show(content: parent);
                int inTheWindow = prepared;

                parent.Children.Remove(item: list);
                list.GetVisualDescendants().OfType<VirtualizingRowPanel>().Single().InvalidateMeasure();
                list.Measure(availableSize: Size.Infinity);
                int outOfTheWindow = list.GetRealizedContainers().Count();

                window.Close();

                await Assert.That(inTheWindow).IsGreaterThan(minimum: 0);
                await Assert.That(prepared).IsLessThan(maximum: 60);
                await Assert.That(outOfTheWindow).IsGreaterThan(minimum: 0);
                await Assert.That(outOfTheWindow).IsLessThan(maximum: 60);
            });

    [Test]
    public Task AChangeOfWhatScrollsTheListKeepsTheNumberOfContainersSmall() =>
        TestApplication.Run(
            test: static async () =>
            {
                ListBox list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: Count).ToList(),
                        ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel())
                    };

                StackPanel parent = new();
                parent.Children.Add(item: list);
                Window window = Show(content: new ScrollViewer { Content = parent });
                int scrolled = list.GetRealizedContainers().Count();

                ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Disabled);
                Settle(window: window);
                int notScrolled = list.GetRealizedContainers().Count();

                ScrollViewer.SetVerticalScrollBarVisibility(control: list, value: ScrollBarVisibility.Auto);
                Settle(window: window);
                int scrolledAgain = list.GetRealizedContainers().Count();

                window.Close();

                await Assert.That(scrolled).IsLessThan(maximum: 60);
                await Assert.That(notScrolled).IsGreaterThan(minimum: 0);
                await Assert.That(notScrolled).IsLessThan(maximum: 60);
                await Assert.That(scrolledAgain).IsLessThan(maximum: 60);
            });

    // The page has content above and below the list. The rows have different heights, and the estimate is wrong for
    // most of them.
    [Test]
    public Task AScrollOfThePageNeverMovesTheRowsAgainstEachOther() =>
        TestApplication.Run(
            test: static async () =>
            {
                Page page = Page.Show(above: 900);
                List<string> wrong = [];

                page.ScrollTo(offset: Math.Floor(d: page.Viewer.Extent.Height / 2));
                wrong.AddRange(collection: page.Faults(step: "after the jump"));

                for (int step = 0; step < 60; step++)
                {
                    Dictionary<int, double> before = page.Rows();

                    page.ScrollTo(offset: page.Viewer.Offset.Y - 60);
                    wrong.AddRange(collection: page.Faults(step: $"step {step}"));

                    Dictionary<int, double> after = page.Rows();

                    wrong.AddRange(
                        collection: before.Where(
                                predicate: row =>
                                    after.TryGetValue(key: row.Key, value: out double top)
                                    && Math.Abs(value: top - row.Value - 60) > 0.6)
                            .Select(
                                selector: row =>
                                    $"step {step}: row {row.Key} went from {row.Value} to {after[key: row.Key]}"));
                }

                page.Close();

                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    [Test]
    [Arguments("insert")]
    [Arguments("remove")]
    [Arguments("height")]
    [Arguments("move")]
    public Task AChangeAboveTheScreenLeavesTheRowsWhereTheyAre(string change) =>
        TestApplication.Run(
            test: async () =>
            {
                Page page = Page.Show(above: 100);

                page.ScrollTo(offset: 9000);

                Dictionary<int, double> before = page.Rows();

                switch (change)
                {
                    case "insert":
                        page.Items.Insert(index: 0, item: 5000);
                        break;
                    case "remove":
                        page.Items.RemoveAt(index: 0);
                        break;
                    case "move":
                        // The list keeps its length, and the rows on the screen get another place in it.
                        page.Items.Move(oldIndex: 900, newIndex: 0);
                        break;
                    default:
                        page.Above.Height += 70;
                        break;
                }

                page.Settle();

                Dictionary<int, double> after = page.Rows();
                List<string> wrong = [.. page.Faults(step: change)];
                page.Close();

                await Assert.That(before.Count).IsGreaterThan(minimum: 3);
                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);

                await Assert.That(
                        before.All(
                            predicate: row =>
                                after.TryGetValue(key: row.Key, value: out double top)
                                && Math.Abs(value: top - row.Value) <= 0.6))
                    .IsTrue();
            });

    // A row with no length that leaves the screen gets the estimate again in a list that scrolls itself. Here, it then
    // showed again, and got no length again, without end.
    [Test]
    [Arguments(5)]
    [Arguments(60)]
    public Task ALastRowThatLosesItsHeightMakesTheListShorter(int count) =>
        TestApplication.Run(
            test: async () =>
            {
                Page page = Page.Show(above: 0, heights: [.. Enumerable.Repeat(element: 30.0, count: count)]);

                // The list knows the length of each row after this, and the length of the list is exact.
                for (int offset = 0; offset <= count * 30; offset += 300)
                {
                    page.ScrollTo(
                        offset: Math.Max(val1: 0, val2: Math.Min(val1: offset, val2: count * 30 - ScreenHeight)));
                }

                page.SetHeight(row: count - 1, height: 0);
                page.Settle();

                double length = page.List.Bounds.Height;

                page.Close();

                await Assert.That(length).IsEqualTo(expected: (count - 1) * 30);
            });

    // The content of each row comes later, for example a picture.
    [Test]
    [Arguments(0)]
    [Arguments(900)]
    public Task RowsThatGetTheirHeightLaterShow(double above) =>
        TestApplication.Run(
            test: async () =>
            {
                Page page = Page.Show(above: above, heights: [0, 0, 0, 0, 0]);

                page.ScrollTo(offset: above);

                for (int row = 0; row < 5; row++)
                {
                    page.SetHeight(row: row, height: 40);
                }

                page.Settle();

                Dictionary<int, double> rows = page.Rows();
                double length = page.List.Bounds.Height;

                page.Close();

                await Assert.That(length).IsEqualTo(expected: 200);
                await Assert.That(rows.Count).IsEqualTo(expected: 5);
                await Assert.That(rows.Values.Max() - rows.Values.Min()).IsEqualTo(expected: 160);
            });

    // Each picture loads when its row has a container. A row with no height that left the screen must not count as 0 in
    // the length of the list, because the end of the page is then never the end of the list.
    [Test]
    [Arguments(0)]
    [Arguments(200)]
    public Task AListOfPicturesThatLoadIsAsLongAsItsRows(double above) =>
        TestApplication.Run(
            test: async () =>
            {
                Page page = Page.Show(above: above, heights: [.. Enumerable.Repeat(element: 0.0, count: 300)]);

                page.LoadPictures(height: 30);

                double length = page.List.Bounds.Height;
                int scrollsToTheEnd = 0;

                while (scrollsToTheEnd < 20 && !page.Rows().ContainsKey(key: 299))
                {
                    page.ScrollTo(offset: page.Above.Height + page.List.Bounds.Height - ScreenHeight);
                    page.LoadPictures(height: 30);
                    scrollsToTheEnd++;
                }

                page.Close();

                await Assert.That(length).IsGreaterThan(minimum: 300 * 30 * 0.8);
                await Assert.That(scrollsToTheEnd).IsLessThanOrEqualTo(maximum: 4);
            });

    // Each new row changes the average height, and that moves the positions of a long list far. Avalonia throws when
    // one frame has more than about 150 layouts.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public Task AJumpInALongListWithUnevenRowsNeedsFewLayouts(bool leavesTheTree) =>
        TestApplication.Run(
            test: async () =>
            {
                Random random = new(Seed: 1);

                Page page =
                    Page.Show(
                        above: 100,
                        heights:
                        [
                            .. Enumerable.Range(start: 0, count: 50000)
                                .Select(
                                    selector: row => row % 2 == 0
                                        ? 0.0
                                        : random.Next(minValue: 200, maxValue: 600))
                        ]);

                int layouts = 0;
                int most = 0;
                List<string> wrong = [];

                page.Viewer.LayoutUpdated += (_, _) => layouts++;

                for (int jump = 0; jump < 10; jump++)
                {
                    int layoutsBefore = layouts;

                    page.Viewer.Offset =
                        new Vector(
                            x: 0,
                            y: jump % 2 == 0
                                ? page.Above.Height + page.List.Bounds.Height - ScreenHeight
                                : Math.Floor(d: random.NextDouble() * page.List.Bounds.Height));

                    if (leavesTheTree && jump % 3 == 0)
                    {
                        page.LeaveTheTreeAndReturn();
                    }

                    Dispatcher.UIThread.RunJobs();
                    most = Math.Max(val1: most, val2: layouts - layoutsBefore);
                    page.Settle();

                    // A list that gets shorter can leave the page, which then shows the content below it.
                    if (page.Rows().Count == 0 && page.List.Bounds.Bottom > page.Viewer.Offset.Y + 1)
                    {
                        wrong.Add(item: $"jump {jump} shows no row");
                    }
                }

                page.Close();

                await Assert.That(most).IsLessThanOrEqualTo(maximum: 20);
                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    // The rows that did not show have an estimate. The jump goes to the end of the page, and the page must be at its
    // end after it, with the last row above the content below the list.
    [Test]
    [MatrixDataSource]
    public Task AJumpToTheEndOfThePageShowsTheEndOfTheList(
        [Matrix("20 to 60", "chat", "filter", "cards")] string rows,
        [Matrix(300, 20000)] int count,
        [Matrix(0, 150, 900)] double below) =>
        TestApplication.Run(
            test: async () =>
            {
                List<string> wrong = [];

                for (int seed = 0; seed < 8; seed++)
                {
                    Random random = new(Seed: seed);

                    double[] heights =
                    [
                        .. Enumerable.Range(start: 0, count: count)
                            .Select(
                                selector: row => rows switch
                                {
                                    "20 to 60" => random.Next(minValue: 20, maxValue: 60),
                                    "chat" => random.Next(maxValue: 10) == 0
                                        ? random.Next(minValue: 100, maxValue: 600)
                                        : 30.0,
                                    "filter" => random.Next(maxValue: 10) == 0
                                        ? random.Next(minValue: 30, maxValue: 70)
                                        : 0.0,
                                    _ => row % 2 == 0 ? 0.0 : random.Next(minValue: 200, maxValue: 600)
                                })
                    ];

                    Page page = Page.Show(above: seed * 90, heights: heights, below: below);

                    page.ScrollTo(offset: page.Viewer.Extent.Height);

                    double end = page.List.Bounds.Bottom - page.Viewer.Offset.Y;
                    int last = Array.FindLastIndex(array: heights, match: static height => height > 0);

                    double endOfTheLast =
                        page.Rows().TryGetValue(key: last, value: out double top)
                            ? top + heights[last]
                            : double.NaN;

                    page.Close();

                    if (Math.Abs(value: end - (ScreenHeight - below)) > 1.1
                        || (below < ScreenHeight && !(Math.Abs(value: endOfTheLast - end) <= 1.1)))
                    {
                        wrong.Add(
                            item: $"seed {seed}: the list ends at {end}, and row {last} at {endOfTheLast}");
                    }
                }

                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    // The page with the list is in another page, and only a part of it shows. A jump in the inner page is not for the
    // outer one.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task AJumpToTheEndOfAPageDoesNotMoveThePageAroundIt(bool hasEvenRows) =>
        TestApplication.Run(
            test: async () =>
            {
                List<string> wrong = [];

                for (int seed = 0; seed < 8; seed++)
                {
                    Random random = new(Seed: seed);

                    double[] heights =
                    [
                        .. Enumerable.Range(start: 0, count: 300)
                            .Select(selector: _ => hasEvenRows ? 30.0 : random.Next(minValue: 20, maxValue: 60))
                    ];

                    ItemsControl list =
                        new()
                        {
                            ItemsSource = Enumerable.Range(start: 0, count: heights.Length).ToList(),
                            ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel()),
                            ItemTemplate =
                                new FuncDataTemplate<int>(
                                    build: (row, _) => new Border { Height = heights[row] })
                        };

                    ScrollViewer inner = new() { Height = 300, Content = new StackPanel { Children = { list } } };

                    ScrollViewer outer =
                        new()
                        {
                            Content = new StackPanel
                            {
                                Children = { new Border { Height = 250 }, inner, new Border { Height = 900 } }
                            }
                        };

                    Window window = Show(content: outer);

                    inner.Offset = new Vector(x: 0, y: inner.Extent.Height);
                    Settle(window: window);

                    double toTheEnd = inner.Extent.Height - inner.Viewport.Height - inner.Offset.Y;

                    if (outer.Offset.Y > 0 || toTheEnd > 1.1)
                    {
                        wrong.Add(
                            item: $"seed {seed}: outer page at {outer.Offset.Y}, inner {toTheEnd} before its end");
                    }

                    window.Close();
                }

                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    [Test]
    [Arguments(0)]
    [Arguments(100)]
    public Task AJumpToTheEndOfThePageShowsTheEndOfAListFromLeftToRight(double after) =>
        TestApplication.Run(
            test: async () =>
            {
                List<double> ends = [];

                for (int seed = 0; seed < 8; seed++)
                {
                    Random random = new(Seed: seed);

                    double[] widths =
                    [
                        .. Enumerable.Range(start: 0, count: 500)
                            .Select(
                                selector: _ => random.Next(maxValue: 10) == 0
                                    ? random.Next(minValue: 100, maxValue: 280)
                                    : 30.0)
                    ];

                    ItemsControl list =
                        new()
                        {
                            ItemsSource = Enumerable.Range(start: 0, count: widths.Length).ToList(),
                            ItemsPanel =
                                new FuncTemplate<Panel?>(
                                    func: static () =>
                                        new VirtualizingRowPanel { Orientation = Orientation.Horizontal }),
                            ItemTemplate =
                                new FuncDataTemplate<int>(
                                    build: (row, _) => new Border { Width = widths[row], Height = 20 })
                        };

                    ScrollViewer page =
                        new()
                        {
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                            Content = new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Children = { list, new Border { Width = after } }
                            }
                        };

                    Window window = Show(content: page);

                    page.Offset = new Vector(x: page.Extent.Width, y: 0);
                    Settle(window: window);

                    Point? start =
                        list.ContainerFromIndex(index: 499)?.TranslatePoint(point: default, relativeTo: page);

                    ends.Add(item: start is { } point ? point.X + widths[499] : double.NaN);
                    window.Close();
                }

                await Assert.That(ends.All(predicate: end => Math.Abs(value: end - (300 - after)) <= 1.1)).IsTrue();
            });

    // A filter gives each row no height, and then its height again.
    [Test]
    public Task AListWhoseRowsAreHiddenAndShownAgainIsAsLongAsBefore() =>
        TestApplication.Run(
            test: static async () =>
            {
                Page page = Page.Show(above: 100, heights: [.. Enumerable.Repeat(element: 30.0, count: 300)]);

                page.ScrollTo(offset: 3000);
                page.SetHeights(height: 0);

                double hidden = page.List.Bounds.Height;

                page.SetHeights(height: 30);

                double length = page.List.Bounds.Height;

                page.Close();

                await Assert.That(hidden).IsLessThan(maximum: 300 * 30);
                await Assert.That(length).IsGreaterThan(minimum: 300 * 30 * 0.8);
            });

    // The end of the row before the last one and the end of the part that shows are the same place, but they are sums of
    // different numbers. At some scales and with content above the list, the two sums are not equal.
    [Test]
    [Arguments(1.0)]
#if NET10_0_OR_GREATER
    // Avalonia.Headless of Avalonia 11 has no method for the scale.
    [Arguments(1.25)]
    [Arguments(1.5)]
#endif
    public Task ALastRowThatGetsItsHeightLaterShows(double scale) =>
        TestApplication.Run(
            test: async () =>
            {
                List<string> wrong = [];

                for (int step = 0; step < 60; step++)
                {
                    int count = 2 + step % 7;

                    Page page =
                        Page.Show(
                            above: step * 3.7,
                            heights:
                            [
                                .. Enumerable.Range(start: 0, count: count - 1)
                                    .Select(selector: static row => 11.3 + row * 2.9),
                                0
                            ]);

#if NET10_0_OR_GREATER
                    page.SetScale(scale: scale);
#endif
                    page.SetHeight(row: count - 1, height: 40);
                    page.Settle();

                    if (!page.Rows().ContainsKey(key: count - 1))
                    {
                        wrong.Add(item: $"scale {scale}, step {step}: row {count - 1} did not come");
                    }

                    page.Close();
                }

                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    // A picture that loads starts again when its row gets another container.
    [Test]
    public Task RowsWithNoHeightKeepTheirContainersWhenARowBeforeThemGetsHigher() =>
        TestApplication.Run(
            test: static async () =>
            {
                Page page = Page.Show(above: 0, heights: [20, 0, 0, 0, 0, 0, 0, 0]);
                int prepared = 0;

                page.List.ContainerPrepared += (_, _) => prepared++;

                for (int height = 30; height <= 90; height += 10)
                {
                    page.SetHeight(row: 0, height: height);
                    page.Settle();
                }

                int containers = page.List.GetRealizedContainers().Count();

                page.Close();

                await Assert.That(prepared).IsEqualTo(expected: 0);
                await Assert.That(containers).IsEqualTo(expected: 8);
            });

    // The list is off the page and has no rows. With a limit of its height, it scrolls itself, and it is as long as
    // before. The rows then use the containers again in another order.
    [Test]
    public Task AListThatGetsALimitOffThePageShowsItsRowsInOrder() =>
        TestApplication.Run(
            test: static async () =>
            {
                double[] heights = [34, 12, 20, 45, 28];
                Page page = Page.Show(above: 0, heights: heights);

                page.Above.Height = 500;
                page.Settle();
                page.List.MaxHeight = 400;
                page.Settle();
                page.ScrollTo(offset: 400);

                Dictionary<int, double> rows = page.Rows();

                page.Close();

                await Assert.That(
                        rows.OrderBy(keySelector: static row => row.Value).Select(selector: static row => row.Key))
                    .IsEquivalentTo(expected: [0, 1, 2, 3, 4], ordering: CollectionOrdering.Matching);
            });

    // Some rows are much higher than the others, and the estimate changes a lot when they come.
    [Test]
    public Task ScrollIntoViewFindsEachRowInAListWithSomeVeryHighRows() =>
        TestApplication.Run(
            test: static async () =>
            {
                List<string> wrong = [];

                for (int seed = 0; seed < 12; seed++)
                {
                    Random random = new(Seed: seed);

                    Page page =
                        Page.Show(
                            above: random.Next(maxValue: 900),
                            heights:
                            [
                                .. Enumerable.Range(start: 0, count: 400)
                                    .Select(
                                        selector: _ => random.Next(maxValue: 8) == 0
                                            ? random.Next(minValue: 250, maxValue: 390)
                                            : random.Next(minValue: 12, maxValue: 52))
                            ]);

                    for (int step = 0; step < 6; step++)
                    {
                        int position = random.Next(maxValue: 400);

                        page.List.ScrollIntoView(index: position);
                        page.Settle();

                        if (!page.Rows().TryGetValue(key: position, value: out double top)
                            || top < -0.6
                            || top + page.HeightOf(row: position) > ScreenHeight + 0.6)
                        {
                            wrong.Add(item: $"seed {seed}, step {step}: row {position} is not on the screen");
                        }
                    }

                    page.Close();
                }

                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    // The user opens an expander above the list. The page must not move it off the screen.
    [Test]
    public Task AnElementAboveTheListThatGetsHigherStaysWhenTheStartOfTheListShows() =>
        TestApplication.Run(
            test: static async () =>
            {
                Page page = Page.Show(above: 200);

                page.ScrollTo(offset: 100);
                page.Above.Height += 150;
                page.Settle();

                double offset = page.Viewer.Offset.Y;
                double top = page.Rows().Values.Min();

                page.Close();

                await Assert.That(offset).IsEqualTo(expected: 100);
                await Assert.That(top).IsEqualTo(expected: 250);
            });

    // The new rows use the containers of the old ones, in another order. The page does not follow those containers.
    // It moves by a part of a screen, because the lengths of the new rows are not known at first.
    [Test]
    public Task AnotherListOfItemsDoesNotMoveThePageToOtherRows() =>
        TestApplication.Run(
            test: static async () =>
            {
                Page page = Page.Show(above: 100);

                page.ScrollTo(offset: 9000);

                double offset = page.Viewer.Offset.Y;
                List<string> wrong = [];

                page.List.ItemsSource = Enumerable.Range(start: 0, count: 1000).ToList();
                page.Settle();
                wrong.AddRange(collection: page.Faults(step: "after the change"));

                double moved = Math.Abs(value: page.Viewer.Offset.Y - offset);

                page.Close();

                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
                await Assert.That(moved).IsLessThan(maximum: ScreenHeight);
            });

    [Test]
    public Task AListOffThePageKeepsItsLengthAndHasNoContainers() =>
        TestApplication.Run(
            test: static async () =>
            {
                Page page = Page.Show(above: 100);

                page.ScrollTo(offset: 9000);

                double length = page.List.Bounds.Height;

                page.Above.Height = 20000;
                page.Settle();
                page.ScrollTo(offset: 0);

                int containers = page.List.GetRealizedContainers().Count();
                double lengthOff = page.List.Bounds.Height;
                List<string> wrong = [];

                page.ScrollTo(offset: 25000);
                wrong.AddRange(collection: page.Faults(step: "back"));
                page.Close();

                await Assert.That(containers).IsEqualTo(expected: 0);
                await Assert.That(Math.Abs(value: lengthOff - length)).IsLessThan(maximum: 1.0);
                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    [Test]
    public Task ScrollIntoViewMovesThePageToTheRow() =>
        TestApplication.Run(
            test: static async () =>
            {
                Page page = Page.Show(above: 900);
                List<string> wrong = [];

                foreach (int position in RowsToShow)
                {
                    page.List.ScrollIntoView(index: position);
                    page.Settle();

                    if (!page.Rows().TryGetValue(key: position, value: out double top)
                        || top < -0.6
                        || top + page.HeightOf(row: position) > ScreenHeight + 0.6)
                    {
                        wrong.Add(item: $"row {position} is not on the screen, page at {page.Viewer.Offset.Y}");
                    }
                }

                page.Close();

                await Assert.That(string.Join(separator: "\n", values: wrong)).IsEqualTo(expected: string.Empty);
            });

    // A template can put an element between the scroll viewer of the list and the panel. That scroll viewer is then the
    // page of the panel.
    [Test]
    public Task ATemplateWithAnElementAroundTheItemsPresenterMakesOnlyTheRowsThatShow() =>
        TestApplication.Run(
            test: static async () =>
            {
                ListBox list =
                    new()
                    {
                        ItemsSource = Enumerable.Range(start: 0, count: Count).ToList(),
                        ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel()),
                        Template = new FuncControlTemplate<ListBox>(
                            build: static (parent, scope) => new ScrollViewer
                            {
                                Content = new Border
                                {
                                    Child = new ItemsPresenter
                                    {
                                        Name = "PART_ItemsPresenter",
                                        ItemsPanel = parent.ItemsPanel
                                    }.RegisterInNameScope(scope: scope)
                                }
                            })
                    };

                Window window = Show(content: list);
                int containers = list.GetRealizedContainers().Count();

                list.ScrollIntoView(index: 200);
                Settle(window: window);

                bool isShown =
                    list.ContainerFromIndex(index: 200)?.TranslatePoint(point: default, relativeTo: window)
                        is { Y: >= -0.5 and < ScreenHeight };

                window.Close();

                await Assert.That(containers).IsGreaterThan(minimum: 0);
                await Assert.That(containers).IsLessThan(maximum: 60);
                await Assert.That(isShown).IsTrue();
            });

    // A list of rows with different heights in a scroll viewer, with content above it and below it.
    private sealed class Page
    {
        private readonly Dictionary<int, double> changedHeights = [];
        private readonly IReadOnlyList<double> heights;
        private readonly Window window;

        private Page(double above, IReadOnlyList<double> heights, double below)
        {
            this.heights = heights;
            this.Items = [.. Enumerable.Range(start: 0, count: heights.Count)];
            this.Above = new Border { Height = above };

            this.List =
                new ItemsControl
                {
                    ItemsSource = this.Items,
                    ItemsPanel = new FuncTemplate<Panel?>(func: static () => new VirtualizingRowPanel()),
                    ItemTemplate =
                        new FuncDataTemplate<int>(
                            build: (row, _) => new Border { Height = this.HeightOf(row: row), Tag = row })
                };

            this.Viewer =
                new ScrollViewer
                {
                    Content = new StackPanel { Children = { this.Above, this.List, new Border { Height = below } } }
                };

            this.window = VirtualizingRowPanelNoScrollTests.Show(content: this.Viewer);
        }

        internal ObservableCollection<int> Items { get; }

        internal Border Above { get; }

        internal ItemsControl List { get; }

        internal ScrollViewer Viewer { get; }

        internal static Page Show(double above) =>
            Show(
                above: above,
                heights: [.. Enumerable.Range(start: 0, count: 1000).Select(selector: UsualHeightOf)]);

        internal static Page Show(double above, IReadOnlyList<double> heights, double below = 900) =>
            new(above: above, heights: heights, below: below);

        internal double HeightOf(int row) =>
            this.changedHeights.TryGetValue(key: row, value: out double height)
                ? height
                : row < this.heights.Count
                    ? this.heights[index: row]
                    : UsualHeightOf(row: row);

        // Gives a row another height, as a view does when its content comes or goes.
        internal void SetHeight(int row, double height)
        {
            this.changedHeights[key: row] = height;

            foreach (Border border in this.List.GetVisualDescendants()
                         .OfType<Border>()
                         .Where(predicate: border => border.Tag is int shown && shown == row))
            {
                border.Height = height;
            }
        }

        internal void LeaveTheTreeAndReturn()
        {
            this.window.Content = null;
            this.window.UpdateLayout();
            this.window.Content = this.Viewer;
        }

        // Gives each row another height, also the rows with no container.
        internal void SetHeights(double height)
        {
            for (int row = 0; row < this.heights.Count; row++)
            {
                this.changedHeights[key: row] = height;
            }

            for (int pass = 0; pass < 20; pass++)
            {
                foreach (Border border in this.RowViews())
                {
                    border.Height = height;
                }

                this.Settle();
            }
        }

        // Gives a height to each row that has a container and no height, until no such row is left.
        internal void LoadPictures(double height)
        {
            for (int pass = 0; pass < 40; pass++)
            {
                List<int> loading =
                [
                    .. this.RowViews()
                        .SelectMany(
                            selector: static border => border is { Height: <= 0, Tag: int row } ? new[] { row } : [])
                ];

                if (loading.Count == 0)
                {
                    return;
                }

                foreach (int row in loading)
                {
                    this.SetHeight(row: row, height: height);
                }

                this.Settle();
            }
        }

        private List<Border> RowViews() =>
            [.. this.List.GetVisualDescendants().OfType<Border>().Where(predicate: static border => border.Tag is int)];

        private static double UsualHeightOf(int row) => 15 + row * 7919 % 60;

#if NET10_0_OR_GREATER
        internal void SetScale(double scale)
        {
            this.window.SetRenderScaling(scaling: scale);
            this.Settle();
        }
#endif

        internal void Settle() => VirtualizingRowPanelNoScrollTests.Settle(window: this.window);

        internal void Close() => this.window.Close();

        internal void ScrollTo(double offset)
        {
            this.Viewer.Offset = new Vector(x: 0, y: offset);
            this.Settle();
        }

        // The top of each row on the screen.
        internal Dictionary<int, double> Rows() =>
            this.List.GetVisualDescendants()
                .OfType<Border>()
                .SelectMany(
                    selector: border =>
                        border is { Tag: int row, IsEffectivelyVisible: true }
                        && border.TranslatePoint(point: default, relativeTo: this.Viewer) is { } top
                            ? new[] { (Row: row, Top: top.Y, border.Bounds.Height) }
                            : [])
                .Where(predicate: static row => row.Top + row.Height > 0 && row.Top < ScreenHeight)
                .ToDictionary(keySelector: static row => row.Row, elementSelector: static row => row.Top);

        // The rows fill the screen, in order, with nothing between them.
        internal List<string> Faults(string step)
        {
            List<string> faults = [];
            List<KeyValuePair<int, double>> rows = [.. this.Rows().OrderBy(keySelector: static row => row.Value)];

            bool isAtTheTop = rows.Any(predicate: static row => row.Value <= 0.6);

            bool isAtTheBottom =
                rows.Any(predicate: row => row.Value + this.HeightOf(row: row.Key) >= ScreenHeight - 0.6);

            if (!isAtTheTop || !isAtTheBottom)
            {
                faults.Add(item: $"{step}: the rows do not fill the screen");
            }

            for (int slot = 1; slot < rows.Count; slot++)
            {
                double end = rows[index: slot - 1].Value + this.HeightOf(row: rows[index: slot - 1].Key);

                if (Math.Abs(value: end - rows[index: slot].Value) > 1.1)
                {
                    faults.Add(item: $"{step}: row {rows[index: slot].Key} is not after the row before it");
                }
            }

            return faults;
        }
    }

    private static Window Show(Control content)
    {
        Window window = new() { Content = content, Width = 300, Height = ScreenHeight };

        window.Show();
        Settle(window: window);

        return window;
    }

    private static void Settle(Layoutable window)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
