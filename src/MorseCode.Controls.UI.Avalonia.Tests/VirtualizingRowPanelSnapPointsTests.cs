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
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Controls.UI.Avalonia.Tests;

/// <summary>
///     Checks the snap points of a <see cref="VirtualizingRowPanel" /> in a scroll viewer of Avalonia, in an
///     items control of Avalonia. Each group of four rows has the lengths 35, 55, 75, and 95. Thus, the rows start
///     at 0, 35, 90, 165, 260, 295, 350, 425, 520, 555, 610, 685, and 780. The window is 300 wide and 200 high. A
///     step of the mouse wheel is 50.
/// </summary>
/// <remarks>
///     The scroll viewer adds the step to the offset. Then it moves the offset to the next snap point in the
///     direction of the step. The snap point of a row is its start, its center, or its end, as the alignment
///     tells. The scroll viewer puts that point at the start, the center, or the end of the screen.
/// </remarks>
public sealed class VirtualizingRowPanelSnapPointsTests
{
    private const int RowCount = 40;

    // Down from 110, the step goes to 160. Near: the next start is 165. Center: the screen center goes to 260 or
    // 310, and the next row center is 277.5 or 322.5. Far: the screen end goes to 360 or 460, and the next row end
    // is 425 or 520.
    [Test]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Near, 165)]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Center, 177.5)]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Far, 225)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Near, 165)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Center, 172.5)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Far, 220)]
    public Task AStepOfTheWheelDownEndsAtTheNextSnapPoint(
        Orientation orientation,
        SnapPointsAlignment alignment,
        double expected) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownSnap shown = new(orientation: orientation, alignment: alignment);
                shown.ScrollTo(offset: 110);

                shown.Wheel(steps: -1);

                await Assert.That(shown.Offset).IsEqualTo(expected: expected);
            });

    // Up from 410, the step goes to 360. Near: the previous start is 350. Center: the screen center goes to 460 or
    // 510, and the previous row center is 387.5 or 472.5. Far: the screen end goes to 560 or 660, and the
    // previous row end is 555 or 610.
    [Test]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Near, 350)]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Center, 287.5)]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Far, 355)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Near, 350)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Center, 322.5)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Far, 310)]
    public Task AStepOfTheWheelUpEndsAtThePreviousSnapPoint(
        Orientation orientation,
        SnapPointsAlignment alignment,
        double expected) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownSnap shown = new(orientation: orientation, alignment: alignment);
                shown.ScrollTo(offset: 410);

                shown.Wheel(steps: 1);

                await Assert.That(shown.Offset).IsEqualTo(expected: expected);
            });

    // Each snap point comes from the sum of the lengths of the rows before it. The other direction has no snap
    // point.
    [Test]
    [Arguments(Orientation.Vertical)]
    [Arguments(Orientation.Horizontal)]
    public Task TheSnapPointsAreThePositionsOfTheRows(Orientation orientation) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownSnap shown = new(orientation: orientation, alignment: SnapPointsAlignment.Near);

                IReadOnlyList<double> near = shown.SnapPoints(alignment: SnapPointsAlignment.Near);
                IReadOnlyList<double> center = shown.SnapPoints(alignment: SnapPointsAlignment.Center);
                IReadOnlyList<double> far = shown.SnapPoints(alignment: SnapPointsAlignment.Far);

                await Assert.That(near.Count).IsEqualTo(expected: RowCount);
                await Assert.That(center.Count).IsEqualTo(expected: RowCount);
                await Assert.That(far.Count).IsEqualTo(expected: RowCount);

                // The setup measured these rows.
                for (int index = 0; index < 20; index++)
                {
                    double start = ShownSnap.Lengths.Take(count: index).Sum();
                    double length = ShownSnap.Lengths[index];

                    await Assert.That(near[index]).IsEqualTo(expected: start);
                    await Assert.That(center[index]).IsEqualTo(expected: start + length / 2);
                    await Assert.That(far[index]).IsEqualTo(expected: start + length);
                }

                await Assert.That(shown.SnapPointsAcross().Count).IsEqualTo(expected: 0);
            });

    // The setup did not measure most of the last rows. The wheel goes up from the end. Rows come that have other
    // lengths than the estimate. Each step ends with the start or the end of a row at the edge of the screen.
    [Test]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Near)]
    [Arguments(Orientation.Vertical, SnapPointsAlignment.Far)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Near)]
    [Arguments(Orientation.Horizontal, SnapPointsAlignment.Far)]
    public Task AStepOfTheWheelUpIntoRowsThatDidNotShowEndsAtASnapPoint(
        Orientation orientation,
        SnapPointsAlignment alignment) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownSnap shown = new(orientation: orientation, alignment: alignment);
                shown.ScrollTo(offset: ShownSnap.Lengths.Sum());

                for (int step = 0; step < 6; step++)
                {
                    shown.Wheel(steps: 1);

                    await Assert.That(shown.DistanceFromTheEdge(alignment: alignment))
                        .IsLessThanOrEqualTo(maximum: 1);
                }
            });

    // A scroll presenter of Avalonia can subscribe before it reads the snap points. Thus, the panel tells a new
    // subscriber at its next arrange.
    [Test]
    public Task ANewSubscriberGetsTheEventOfItsDirectionAtTheNextArrange() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownSnap shown = new(orientation: Orientation.Vertical, alignment: SnapPointsAlignment.Near);

                shown.Subscribe();

                await Assert.That(shown.HorizontalEvents).IsEqualTo(expected: 1);
                await Assert.That(shown.VerticalEvents).IsEqualTo(expected: 1);
            });

    // A handler that the scroll viewer removed gets no event for a change of the rows.
    [Test]
    [Arguments(Orientation.Vertical)]
    [Arguments(Orientation.Horizontal)]
    public Task AHandlerThatWasRemovedGetsNoSnapPointEvent(Orientation orientation) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownSnap shown = new(orientation: orientation, alignment: SnapPointsAlignment.Near);
                shown.ScrollTo(offset: 0);

                await Assert.That(shown.CallsAfterUnsubscribe()).IsEqualTo(expected: 0);
            });

    // The setup measured the rows between these offsets. Thus, their positions do not change, and the panel does not
    // tell the scroll viewer to read the snap points again.
    [Test]
    public Task AScrollOverMeasuredRowsRaisesNoEvent() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownSnap shown = new(orientation: Orientation.Vertical, alignment: SnapPointsAlignment.Near);
                shown.Subscribe();
                shown.ClearEvents();

                shown.ScrollTo(offset: 300);
                shown.ScrollTo(offset: 110);

                await Assert.That(shown.HorizontalEvents).IsEqualTo(expected: 0);
                await Assert.That(shown.VerticalEvents).IsEqualTo(expected: 0);
            });

    // A row that grows moves the rows after it, and a new row moves the rows after it. Each changes the snap points
    // of the direction of the list only.
    [Test]
    [Arguments(Orientation.Vertical)]
    [Arguments(Orientation.Horizontal)]
    public Task ANewLengthAndANewRowRaiseTheEventOfTheDirectionOfTheList(Orientation orientation) =>
        TestApplication.Run(
            test: async () =>
            {
                using ShownSnap shown = new(orientation: orientation, alignment: SnapPointsAlignment.Near);
                shown.ScrollTo(offset: 0);
                shown.Subscribe();
                shown.ClearEvents();

                shown.Resize(index: 2, length: 120);

                await Assert.That(shown.AlongEvents).IsEqualTo(expected: 1);
                await Assert.That(shown.AcrossEvents).IsEqualTo(expected: 0);
                await Assert.That(shown.SnapPoints(alignment: SnapPointsAlignment.Near)[3]).IsEqualTo(expected: 210);

                shown.Insert(index: 1, length: 40);

                await Assert.That(shown.AlongEvents).IsEqualTo(expected: 2);
                await Assert.That(shown.AcrossEvents).IsEqualTo(expected: 0);
                await Assert.That(shown.SnapPoints(alignment: SnapPointsAlignment.Near)[4]).IsEqualTo(expected: 250);
            });

    // The snap points go to the other direction with the list.
    [Test]
    public Task AChangeOfTheOrientationRaisesTheEventOfEachDirection() =>
        TestApplication.Run(
            test: static async () =>
            {
                using ShownSnap shown = new(orientation: Orientation.Vertical, alignment: SnapPointsAlignment.Near);
                shown.Subscribe();
                shown.ClearEvents();

                shown.Turn();

                await Assert.That(shown.HorizontalEvents).IsEqualTo(expected: 1);
                await Assert.That(shown.VerticalEvents).IsEqualTo(expected: 1);
            });

    // The rows have their own lengths. Thus, the snap points of each direction are never regular. A flag accepts
    // false, which changes nothing, and it throws for true.
    [Test]
    [Arguments(Orientation.Horizontal)]
    [Arguments(Orientation.Vertical)]
    public Task AFlagOfRegularSnapPointsAcceptsFalseAndThrowsForTrue(Orientation orientation) =>
        TestApplication.Run(
            test: async () =>
            {
                IScrollSnapPointsInfo info = new VirtualizingRowPanel();

                SetRegular(info: info, orientation: orientation, value: false);

                await Assert.That(IsRegular(info: info, orientation: orientation)).IsFalse();

                await Assert.That(() => SetRegular(info: info, orientation: orientation, value: true))
                    .Throws<NotSupportedException>();

                await Assert.That(IsRegular(info: info, orientation: orientation)).IsFalse();
            });

    // The template of ListBox in the Fluent theme gives the scroll viewer the snap points type of the control, and
    // not the alignment. The test sets the alignment on the scroll viewer, as a style of the template can. The rows
    // are 30 high. Down from 0, the step goes to 50. Near: the next start is 60. Center: the screen center goes to
    // 150, the next row center is 165, and the offset is 65.
    [Test]
    [Arguments(SnapPointsAlignment.Near, 60)]
    [Arguments(SnapPointsAlignment.Center, 65)]
    public Task TheControlGivesItsSnapPointsTypeToItsScrollViewer(SnapPointsAlignment alignment, double expected) =>
        TestApplication.Run(
            test: async () =>
            {
                using RecipeModel model = new(total: 1000, retainedBeyondTheView: 512);
                using ShownVirtual shown = ShownVirtual.AsAnAppMakesIt(model: model, rowHeight: 30);
                ScrollViewer.SetVerticalSnapPointsType(control: shown.List, value: SnapPointsType.Mandatory);
                shown.Scroller.VerticalSnapPointsAlignment = alignment;
                shown.Settle();

                TopLevel window =
                    TopLevel.GetTopLevel(visual: shown.List)
                    ?? throw new InvalidOperationException(message: "The control is not in a window.");

                window.MouseWheel(point: new Point(x: 150, y: 100), delta: new Vector(x: 0, y: -1));
                shown.Settle();

                await Assert.That(shown.Scroller.Offset.Y).IsEqualTo(expected: expected);
            });

    private static bool IsRegular(IScrollSnapPointsInfo info, Orientation orientation) =>
        orientation == Orientation.Horizontal ? info.AreHorizontalSnapPointsRegular : info.AreVerticalSnapPointsRegular;

    private static void SetRegular(IScrollSnapPointsInfo info, Orientation orientation, bool value)
    {
        if (orientation == Orientation.Horizontal)
        {
            info.AreHorizontalSnapPointsRegular = value;
        }
        else
        {
            info.AreVerticalSnapPointsRegular = value;
        }
    }

    // An items control of Avalonia whose scroll viewer has mandatory snap points in the direction of the list.
    // The setup scrolls through the first rows in steps that are shorter than the screen. Thus, the panel measures
    // each of them, and the snap points are not estimates.
    private sealed class ShownSnap : IDisposable
    {
        private readonly Window window;
        private readonly Orientation orientation;
        private readonly ItemsControl items;
        private readonly ObservableCollection<double> source = [.. Lengths];

        public ShownSnap(Orientation orientation, SnapPointsAlignment alignment)
        {
            this.orientation = orientation;
            bool isVertical = orientation == Orientation.Vertical;

            this.items =
                new ItemsControl
                {
                    ItemsPanel =
                        new FuncTemplate<Panel?>(func: () => new VirtualizingRowPanel { Orientation = orientation }),
                    ItemTemplate =
                        new FuncDataTemplate<double>(
                            build: (length, _) =>
                                isVertical ? new Border { Height = length } : new Border { Width = length }),
                    ItemsSource = this.source,
                    Template =
                        new FuncControlTemplate<ItemsControl>(
                            build: (control, scope) =>
                                new ScrollViewer
                                {
                                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                    HorizontalSnapPointsType =
                                        isVertical ? SnapPointsType.None : SnapPointsType.Mandatory,
                                    VerticalSnapPointsType =
                                        isVertical ? SnapPointsType.Mandatory : SnapPointsType.None,
                                    HorizontalSnapPointsAlignment = alignment,
                                    VerticalSnapPointsAlignment = alignment,
                                    Content =
                                        new ItemsPresenter
                                            {
                                                Name = "PART_ItemsPresenter", ItemsPanel = control.ItemsPanel
                                            }
                                            .RegisterInNameScope(scope: scope)
                                })
                };

            this.window = new Window { Content = this.items, Width = 300, Height = 200 };
            this.window.Show();
            this.Settle();

            for (double offset = 0; offset < 1500; offset += 150)
            {
                this.ScrollTo(offset: offset);
            }
        }

        public static double[] Lengths { get; } =
        [
            .. Enumerable.Range(start: 0, count: RowCount).Select(selector: static index => 35.0 + index % 4 * 20)
        ];

        public double Offset =>
            this.orientation == Orientation.Vertical ? this.Scroller.Offset.Y : this.Scroller.Offset.X;

        // The number of the snap point events of the panel in each direction, from the last clear.
        public int HorizontalEvents { get; private set; }

        public int VerticalEvents { get; private set; }

        public int AlongEvents =>
            this.orientation == Orientation.Vertical ? this.VerticalEvents : this.HorizontalEvents;

        public int AcrossEvents =>
            this.orientation == Orientation.Vertical ? this.HorizontalEvents : this.VerticalEvents;

        private ScrollViewer Scroller => this.items.GetVisualDescendants().OfType<ScrollViewer>().First();

        private Panel Panel =>
            this.items.ItemsPanelRoot ?? throw new InvalidOperationException(message: "The control has no panel.");

        // Sets the offset with no snap.
        public void ScrollTo(double offset)
        {
            this.Scroller.Offset =
                this.orientation == Orientation.Vertical ? new Vector(x: 0, y: offset) : new Vector(x: offset, y: 0);

            this.Settle();
        }

        // A step of the wheel. A negative step goes down the list.
        public void Wheel(double steps)
        {
            this.window.MouseWheel(
                point: new Point(x: 150, y: 100),
                delta: this.orientation == Orientation.Vertical
                    ? new Vector(x: 0, y: steps)
                    : new Vector(x: steps, y: 0));

            this.Settle();
        }

        // The distance between an edge of the screen and the nearest row edge of the same kind.
        public double DistanceFromTheEdge(SnapPointsAlignment alignment)
        {
            Rect screen = new(size: this.Scroller.Viewport);

            return this.items.GetRealizedContainers()
                .Min(
                    selector: container =>
                        Math.Abs(
                            value: (this.orientation, alignment) switch
                            {
                                (Orientation.Vertical, SnapPointsAlignment.Near) => container.Bounds.Top,
                                (Orientation.Vertical, _) => container.Bounds.Bottom - screen.Bottom,
                                (_, SnapPointsAlignment.Near) => container.Bounds.Left,
                                _ => container.Bounds.Right - screen.Right
                            }));
        }

        // The snap points of the panel in the direction of the list.
        public IReadOnlyList<double> SnapPoints(SnapPointsAlignment alignment) =>
            this.SnapPointsOf(orientation: this.orientation, alignment: alignment);

        // The snap points of the panel across the list.
        public IReadOnlyList<double> SnapPointsAcross() =>
            this.SnapPointsOf(
                orientation: this.orientation == Orientation.Vertical ? Orientation.Horizontal : Orientation.Vertical,
                alignment: SnapPointsAlignment.Near);

        // Counts the snap point events of the panel, when it has snap points.
        public void Subscribe()
        {
            if (this.Panel is IScrollSnapPointsInfo info)
            {
                info.HorizontalSnapPointsChanged += (_, _) => this.HorizontalEvents++;
                info.VerticalSnapPointsChanged += (_, _) => this.VerticalEvents++;
            }

            this.Settle();
        }

        // Adds a handler to each snap point event and removes it. The result is the number of its calls in a layout
        // that comes after a change of a row.
        public int CallsAfterUnsubscribe()
        {
            int calls = 0;

            if (this.Panel is IScrollSnapPointsInfo info)
            {
                info.HorizontalSnapPointsChanged += Handle;
                info.VerticalSnapPointsChanged += Handle;
                info.HorizontalSnapPointsChanged -= Handle;
                info.VerticalSnapPointsChanged -= Handle;
            }

            this.Resize(index: 0, length: 60);

            return calls;

            void Handle(object? sender, RoutedEventArgs e) => calls++;
        }

        public void ClearEvents()
        {
            this.HorizontalEvents = 0;
            this.VerticalEvents = 0;
        }

        // Changes the length of a row that has a container, and keeps the container.
        public void Resize(int index, double length)
        {
            Control container =
                this.items.ContainerFromIndex(index: index)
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

        public void Insert(int index, double length)
        {
            this.source.Insert(index: index, item: length);
            this.Settle();
        }

        // Turns the list to the other direction.
        public void Turn()
        {
            if (this.Panel is not VirtualizingRowPanel panel)
            {
                throw new InvalidOperationException(message: "The panel is not a row panel.");
            }

            panel.Orientation =
                panel.Orientation == Orientation.Vertical ? Orientation.Horizontal : Orientation.Vertical;

            this.Settle();
        }

        public void Dispose() => this.window.Close();

        // The snap points of the panel in a direction, or no point when the panel has none.
        private IReadOnlyList<double> SnapPointsOf(Orientation orientation, SnapPointsAlignment alignment) =>
            this.Panel is IScrollSnapPointsInfo info
                ? info.GetIrregularSnapPoints(orientation: orientation, snapPointsAlignment: alignment)
                : [];

        private void Settle()
        {
            for (int pass = 0; pass < 4; pass++)
            {
                Dispatcher.UIThread.RunJobs();
                this.window.UpdateLayout();
            }
        }
    }
}
