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

    private static double[] Rows(int count) => [.. Enumerable.Repeat(element: RowLength, count: count)];

    // An items control of Avalonia in a scroll viewer, with the panel. A row is a border with the length.
    private sealed class ShownPanel : IDisposable
    {
        private readonly Window window;
        private readonly Orientation orientation;

        public ShownPanel(IEnumerable<double> lengths, Orientation orientation)
        {
            this.orientation = orientation;
            this.Lengths = [.. lengths];

            this.Items =
                new ItemsControl
                {
                    ItemsPanel =
                        new FuncTemplate<Panel?>(func: () => new VirtualizingRowPanel { Orientation = orientation }),
                    ItemTemplate =
                        new FuncDataTemplate<double>(
                            build: (length, _) =>
                                orientation == Orientation.Vertical
                                    ? new Border { Height = length }
                                    : new Border { Width = length }),
                    ItemsSource = this.Lengths,
                    Template =
                        new FuncControlTemplate<ItemsControl>(
                            build: static (control, scope) =>
                                new ScrollViewer
                                {
                                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                    Content =
                                        new ItemsPresenter
                                            {
                                                Name = "PART_ItemsPresenter", ItemsPanel = control.ItemsPanel
                                            }
                                            .RegisterInNameScope(scope: scope)
                                })
                };

            this.window = new Window { Content = this.Items, Width = 300, Height = 200 };
            this.window.Show();
            this.Settle();
        }

        public ItemsControl Items { get; }

        private ObservableCollection<double> Lengths { get; }

        public double Offset =>
            this.orientation == Orientation.Vertical ? this.Scroller.Offset.Y : this.Scroller.Offset.X;

        public double Extent =>
            this.orientation == Orientation.Vertical ? this.Scroller.Extent.Height : this.Scroller.Extent.Width;

        private ScrollViewer Scroller => this.Items.GetVisualDescendants().OfType<ScrollViewer>().First();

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
                .Order()
        ];

        // The start of the container of a position on the screen.
        public double StartOf(int index)
        {
            Point point =
                this.Items.ContainerFromIndex(index: index)?.TranslatePoint(point: default, relativeTo: this.Scroller)
                ?? new Point(x: double.NaN, y: double.NaN);

            return this.orientation == Orientation.Vertical ? point.Y : point.X;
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

        public void Dispose() => this.window.Close();

        private void Settle()
        {
            for (int pass = 0; pass < 4; pass++)
            {
                this.window.Dispatcher.RunJobs();
                this.window.UpdateLayout();
            }
        }
    }
}
