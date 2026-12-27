using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using JetBrains.Annotations;

namespace MorseCode.Controls.UI.Wpf;

// RowLengths keeps the measured length of each row that showed. Thus, the start of a row does not change with the
// rows that show. A change of a length moves only the rows after it. The panel scrolls itself. When a row above the
// screen changes its length, the panel moves the offset by the same distance. The row whose top is nearest to the
// top of the screen does not move.
//
// The generator of WPF knows which positions have a container. The children of the panel are those containers, in the
// order of their positions. Thus, the child at an index is the container at the generator position with that index,
// and the panel keeps no list of its own.
/// <summary>
///     A virtualizing panel that puts each row at the sum of the lengths of the rows before it.
/// </summary>
/// <remarks>
///     <para>
///         A row that did not show gets the average length of the rows that showed. A row that had no
///         length when it left the screen gets the average length too.
///     </para>
///     <para>
///         When a row above the screen changes its length, the rows on the screen stay where they are.
///     </para>
///     <para>
///         The panel makes containers only for the rows that show and for one row on each side of them.
///         Thus, the Tab key can go to a row that is not on the screen, and the panel then scrolls to it.
///         The panel also keeps the container that has the keyboard focus. It uses a container again when
///         <see cref="VirtualizingPanel.VirtualizationModeProperty" /> of the items control is
///         <see cref="VirtualizationMode.Recycling" />.
///     </para>
///     <para>
///         The panel scrolls itself, by pixels. For that, the scroll viewer of the items control needs
///         <see cref="ScrollViewer.CanContentScroll" />, which a <see cref="ListBox" /> sets.
///     </para>
///     <para>
///         In a parent that does not limit its length, the panel is as long as its rows. When the scroll
///         viewer of the items control scrolls the panel, the panel is not longer than the window, and it
///         scrolls. When no scroll viewer scrolls the panel, it makes a container for each row.
///     </para>
///     <para>
///         The panel does not support groups. In an items control that shows groups, the layout of the
///         panel throws a <see cref="NotSupportedException" />.
///     </para>
/// </remarks>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of VirtualizingPanel does not say where this panel puts its rows.
public sealed class VirtualizingRowPanel : VirtualizingPanel, IScrollInfo
{
    /// <summary>
    ///     Defines the <see cref="Orientation" /> property.
    /// </summary>
    public static readonly DependencyProperty OrientationProperty =
        StackPanel.OrientationProperty.AddOwner(
            ownerType: typeof(VirtualizingRowPanel),
            typeMetadata: new FrameworkPropertyMetadata(
                defaultValue: Orientation.Vertical,
                flags: FrameworkPropertyMetadataOptions.AffectsMeasure,
                propertyChangedCallback: static (target, _) =>
                {
                    if (target is VirtualizingRowPanel panel)
                    {
                        // The lengths of the rows were in the direction from before.
                        panel.lengths.Reset(count: panel.lengths.Count);
                    }
                }));

    // The length of a line. The scroll viewer of WPF uses the same length for content that does not scroll itself.
    private const double LineLength = 16;

    // The estimate before the panel measures a row.
    private const double FirstEstimate = 25;

    // The most layouts of the rows in one measure. A layout can move the offset to the end or to the start of the list.
    // The panel then lays out the rows again from there.
    private const int MostLayouts = 4;

    private readonly RowLengths lengths = new(firstEstimate: FirstEstimate);

    // The positions whose containers left the screen in the measure that runs now.
    private readonly List<int> departed = [];

    private ItemsControl? owner;
    private Window? limitingWindow;

    private Vector offset;
    private Size extent;
    private Size viewport;

    // The largest length of a container across the panel.
    private double crossLength;

    // The rows that the last measure put on the screen. No row shows when the last is before the first.
    private int firstShown;
    private int lastShown = -1;

    // True after a change of the offset that the panel did not make, until the next measure. That measure lays
    // out the rows from the offset, and not from the anchor.
    private bool isOffsetFromOutside;

    // The row whose top was nearest to the top of the screen at the last call of ArrangeOverride, and that top.
    private int anchorIndex = -1;
    private double anchorTop;

    private bool isInLayout;

    // The position that BringIndexIntoView shows with the next measure, or -1.
    private int indexToShow = -1;

    // True from a change of the count until the next measure.
    private bool isCountChanged;

    // True when the last measure had no limit in the direction of the list.
    private bool isWithoutLimit;

    // True when the last measure had no limit, and no scroll viewer scrolls the panel in the direction of the list.
    // A row with no container cannot come then. Thus, each row has a container.
    private bool showsEachRow;

    /// <summary>
    ///     Initializes a new instance of the <see cref="VirtualizingRowPanel" /> class.
    /// </summary>
    // ReSharper disable once InheritdocConsiderUsage - The constructor of VirtualizingPanel does not say what this one makes.
    public VirtualizingRowPanel() =>
        PresentationSource.AddSourceChangedHandler(element: this, handler: this.OnSourceChanged);

    /// <summary>
    ///     Gets or sets the direction of the list. The default is vertical.
    /// </summary>
    public Orientation Orientation
    {
        get => this.GetValue(dp: OrientationProperty) is Orientation orientation ? orientation : Orientation.Vertical;
        set => this.SetValue(dp: OrientationProperty, value: value);
    }

    /// <inheritdoc />
    bool IScrollInfo.CanHorizontallyScroll
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            this.InvalidateMeasure();
        }
    }

    /// <inheritdoc />
    bool IScrollInfo.CanVerticallyScroll
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            this.InvalidateMeasure();
        }
    }

    /// <inheritdoc />
    double IScrollInfo.ExtentWidth => this.extent.Width;

    /// <inheritdoc />
    double IScrollInfo.ExtentHeight => this.extent.Height;

    /// <inheritdoc />
    double IScrollInfo.ViewportWidth => this.viewport.Width;

    /// <inheritdoc />
    double IScrollInfo.ViewportHeight => this.viewport.Height;

    /// <inheritdoc />
    double IScrollInfo.HorizontalOffset => this.offset.X;

    /// <inheritdoc />
    double IScrollInfo.VerticalOffset => this.offset.Y;

    /// <inheritdoc />
    ScrollViewer? IScrollInfo.ScrollOwner
    {
        get;
        set
        {
            if (ReferenceEquals(objA: field, objB: value))
            {
                return;
            }

            // A panel with no limit makes a container for each row only when no scroll viewer scrolls it.
            field = value;
            this.InvalidateMeasure();
        }
    }

    /// <summary>
    ///     Gets the first and the last position that the last measure put on the screen. The last is
    ///     before the first when no row shows.
    /// </summary>
    internal (int First, int Last) ShownRange => (this.firstShown, this.lastShown);

    /// <inheritdoc />
    protected override bool HasLogicalOrientation => true;

    /// <inheritdoc />
    protected override Orientation LogicalOrientation => this.Orientation;

    private bool IsVertical => this.Orientation == Orientation.Vertical;

    // True when a scroll viewer scrolls the panel in the direction of the list.
    private bool IsScrolledAlong =>
        this.Scroll.ScrollOwner is not null
        && (this.IsVertical ? this.Scroll.CanVerticallyScroll : this.Scroll.CanHorizontallyScroll);

    private IScrollInfo Scroll => this;

    /// <inheritdoc />
    void IScrollInfo.LineUp() => this.ScrollBy(x: 0, y: -LineLength);

    /// <inheritdoc />
    void IScrollInfo.LineDown() => this.ScrollBy(x: 0, y: LineLength);

    /// <inheritdoc />
    void IScrollInfo.LineLeft() => this.ScrollBy(x: -LineLength, y: 0);

    /// <inheritdoc />
    void IScrollInfo.LineRight() => this.ScrollBy(x: LineLength, y: 0);

    /// <inheritdoc />
    void IScrollInfo.PageUp() => this.ScrollBy(x: 0, y: -this.viewport.Height);

    /// <inheritdoc />
    void IScrollInfo.PageDown() => this.ScrollBy(x: 0, y: this.viewport.Height);

    /// <inheritdoc />
    void IScrollInfo.PageLeft() => this.ScrollBy(x: -this.viewport.Width, y: 0);

    /// <inheritdoc />
    void IScrollInfo.PageRight() => this.ScrollBy(x: this.viewport.Width, y: 0);

    /// <inheritdoc />
    void IScrollInfo.MouseWheelUp() => this.ScrollBy(x: 0, y: -WheelLength(page: this.viewport.Height));

    /// <inheritdoc />
    void IScrollInfo.MouseWheelDown() => this.ScrollBy(x: 0, y: WheelLength(page: this.viewport.Height));

    /// <inheritdoc />
    void IScrollInfo.MouseWheelLeft() => this.ScrollBy(x: -WheelLength(page: this.viewport.Width), y: 0);

    /// <inheritdoc />
    void IScrollInfo.MouseWheelRight() => this.ScrollBy(x: WheelLength(page: this.viewport.Width), y: 0);

    /// <inheritdoc />
    void IScrollInfo.SetHorizontalOffset(double offset) => this.ScrollTo(x: offset, y: this.offset.Y);

    /// <inheritdoc />
    void IScrollInfo.SetVerticalOffset(double offset) => this.ScrollTo(x: this.offset.X, y: offset);

    /// <inheritdoc />
    Rect IScrollInfo.MakeVisible(Visual visual, Rect rectangle)
    {
        if (rectangle.IsEmpty || !this.IsAncestorOf(descendant: visual))
        {
            return Rect.Empty;
        }

        // The panel puts its containers in the coordinates of the screen.
        Rect rect = visual.TransformToAncestor(ancestor: this).TransformBounds(rect: rectangle);

        double x = Distance(start: rect.Left, end: rect.Right, length: this.viewport.Width);
        double y = Distance(start: rect.Top, end: rect.Bottom, length: this.viewport.Height);
        Vector before = this.offset;

        this.ScrollBy(x: x, y: y);
        rect.Offset(offsetVector: before - this.offset);

        return rect;
    }

    /// <inheritdoc />
    protected override void BringIndexIntoView(int index)
    {
        if (this.isInLayout || index < 0 || index >= (this.owner?.Items.Count ?? 0))
        {
            return;
        }

        // The rows near the position can have other lengths than the estimate. Thus, an offset that the panel finds now
        // can miss the row. The measure puts the row on the screen, and gets the offset from that place.
        this.indexToShow = index;

        try
        {
            this.InvalidateMeasure();
            this.UpdateLayout();
        }
        finally
        {
            this.indexToShow = -1;
        }

        // No scroll viewer scrolls the panel itself here. The one that shows the panel as one element shows the row.
        if (this.showsEachRow)
        {
            (this.owner?.ItemContainerGenerator.ContainerFromIndex(index: index) as FrameworkElement)?.BringIntoView();
        }
    }

    /// <inheritdoc />
    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        base.OnItemsChanged(sender: sender, args: args);
        this.InvalidateMeasure();

        if (args.Action == NotifyCollectionChangedAction.Reset)
        {
            this.firstShown = 0;
            this.lastShown = -1;
        }

        // The generator dropped these containers already. For a reset, the base removed all the children.
        GeneratorPosition position =
            args.Action switch
            {
                NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace => args.Position,
                NotifyCollectionChangedAction.Move => args.OldPosition,
                _ => new GeneratorPosition(index: -1, offset: 0)
            };

        // The position of a row with no container is after a child. The first child of the range then comes next.
        int first = position.Offset > 0 ? position.Index + 1 : position.Index;

        if (first < 0 || args.ItemUICount == 0)
        {
            return;
        }

        if (args.Action == NotifyCollectionChangedAction.Replace)
        {
            this.ReplaceContainers(first: args.Position, count: args.ItemUICount);
        }
        else
        {
            this.RemoveInternalChildRange(index: first, range: args.ItemUICount);
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        this.isInLayout = true;

        try
        {
            return this.MeasureRows(availableSize: availableSize);
        }
        finally
        {
            this.isInLayout = false;
        }
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        this.isInLayout = true;

        try
        {
            this.ArrangeRows(finalSize: finalSize);
        }
        finally
        {
            this.isInLayout = false;
        }

        return finalSize;
    }

    // The distance to scroll so that a range shows. The start and the end of the range are from the start of the
    // screen. A range that covers the screen already shows as much as it can, and stays. A different range that is
    // longer than the screen shows from its start.
    private static double Distance(double start, double end, double length) =>
        start <= 0 && end >= length
            ? 0.0
            : start < 0 || end - start > length
                ? start
                : end > length
                    ? end - length
                    : 0.0;

    // A user can set the wheel to scroll by a page. The number of lines is then -1.
    private static double WheelLength(double page) =>
        SystemParameters.WheelScrollLines is >= 0 and var lines ? lines * LineLength : page;

    // A container that shows a new row has the length of the row before it until WPF measures its changed parts. WPF
    // marks only those parts, and a measure of the container does not reach them. The rows then get places from the
    // length before, and the new length comes with the next measure. When each measure uses more containers again, that
    // does not end. Thus, this marks each element above a changed part too. The result is true when the element or a
    // part of it changed.
    private static bool InvalidateAboveChanges(DependencyObject element)
    {
        bool isChanged = false;

        for (int child = 0; child < VisualTreeHelper.GetChildrenCount(reference: element); child++)
        {
            isChanged |= InvalidateAboveChanges(element: VisualTreeHelper.GetChild(reference: element, childIndex: child));
        }

        if (element is not UIElement { IsMeasureValid: true } measured)
        {
            return isChanged || element is UIElement;
        }

        if (isChanged)
        {
            measured.InvalidateMeasure();
        }

        return isChanged;
    }

    private Size MeasureRows(Size availableSize)
    {
        // The panel has no generator before the first read of its children.
        _ = this.InternalChildren;
        this.Attach();

        // The panel of a group gets the items of its group only, and this panel reads the items of the list. Without
        // this check, a list with groups shows a part of its items, or WPF throws an exception that does not name the
        // cause.
        if (this.owner is { IsGrouping: true })
        {
            throw new NotSupportedException(
                message: "VirtualizingRowPanel does not support groups. Remove the GroupStyle of the items control, "
                         + "or use a different ItemsPanel.");
        }

        int count = this.owner?.Items.Count ?? 0;
        bool isVertical = this.IsVertical;

        if (this.lengths.Count != count)
        {
            this.Reset(count: count);
        }

        double screen = this.Along(size: availableSize);

        this.isWithoutLimit = double.IsInfinity(d: screen);
        this.showsEachRow = this.isWithoutLimit && !this.IsScrolledAlong;

        // A panel with no limit is as long as its rows. When a scroll viewer scrolls the panel, the panel is not
        // longer than the window. When no scroll viewer does, the screen has no end, and each row is on it.
        if (this.isWithoutLimit && !this.showsEachRow)
        {
            screen = this.LongestScreen();
        }

        Size constraint =
            isVertical
                ? new Size(
                    width: this.Scroll.CanHorizontallyScroll ? double.PositiveInfinity : availableSize.Width,
                    height: double.PositiveInfinity)
                : new Size(
                    width: double.PositiveInfinity,
                    height: this.Scroll.CanVerticallyScroll ? double.PositiveInfinity : availableSize.Height);

        double along = 0.0;

        if (count > 0)
        {
            (int anchor, double top) =
                this.showsEachRow
                    ? (0, 0.0)
                    : this.indexToShow >= 0 && this.indexToShow < count
                        ? this.AnchorToShow(constraint: constraint, screen: screen)
                        : this.IsAtTheEnd()
                            ? this.AnchorAtTheEnd(count: count, constraint: constraint, screen: screen)
                            : this.isOffsetFromOutside || this.anchorIndex < 0 || this.anchorIndex >= count
                                ? this.AnchorAfterScroll(screen: screen)
                                : (this.anchorIndex, this.anchorTop);

            for (int layout = 0; layout < MostLayouts; layout++)
            {
                // The new rows can then use the containers that left.
                double start = this.lengths.PositionOf(index: anchor) - top;

                this.ReleaseOutside(
                    first: this.lengths.FirstIndexAt(distance: start) - 1,
                    last: this.showsEachRow ? count - 1 : this.lengths.IndexAt(distance: start + screen) + 1);

                this.Realize(count: count, anchor: anchor, top: top, screen: screen, constraint: constraint);
                this.ReleaseOutside(first: this.firstShown - 1, last: this.lastShown + 1);

                // The new lengths can move the anchor. The offset follows it, in the scroll area.
                along = this.lengths.PositionOf(index: anchor) - top;

                double inside =
                    Math.Max(val1: 0.0, val2: Math.Min(val1: along, val2: this.lengths.Total - screen));

                if (Math.Abs(value: inside - along) < 0.5)
                {
                    along = inside;

                    break;
                }

                along = inside;

                // The anchor keeps its place in the next layout. Thus, a row that comes above it does not move it.
                (anchor, top) = this.AnchorInPlace(index: anchor, distance: along, screen: screen);
            }

            this.MakeNeighbors(count: count);
            along += this.ForgetRowsWithNoLength(anchor: anchor);

            // The scroll viewer can measure the panel again before it arranges it. That measure starts from here.
            this.anchorIndex = anchor;
            this.anchorTop = this.lengths.PositionOf(index: anchor) - along;
        }
        else
        {
            this.firstShown = 0;
            this.lastShown = -1;
        }

        this.isCountChanged = false;
        this.isOffsetFromOutside = false;
        this.crossLength = 0.0;

        foreach ((int index, UIElement container) in this.Containers())
        {
            // The container with the focus can be off the screen.
            if (this.IsShown(index: index))
            {
                this.crossLength = Math.Max(val1: this.crossLength, val2: this.Across(size: container.DesiredSize));
            }
            else
            {
                container.Measure(availableSize: constraint);
            }
        }

        double total = this.lengths.Total;
        double acrossScreen = this.Across(size: availableSize);

        double across =
            Math.Max(
                val1: 0.0,
                val2: Math.Min(
                    val1: this.Across(vector: this.offset),
                    val2: this.crossLength - (double.IsInfinity(d: acrossScreen) ? this.crossLength : acrossScreen)));

        this.SetScroll(
            newOffset: this.VectorOf(along: along, across: across),
            newExtent: this.SizeOf(along: total, across: this.crossLength),
            newViewport: this.SizeOf(
                along: this.isWithoutLimit ? Math.Min(val1: total, val2: screen) : screen,
                across: double.IsInfinity(d: acrossScreen) ? this.crossLength : acrossScreen));

        return this.SizeOf(
            along: Math.Min(val1: total, val2: screen),
            across: double.IsInfinity(d: acrossScreen)
                ? this.crossLength
                : Math.Min(val1: this.crossLength, val2: acrossScreen));
    }

    // The items control gives its items to a panel only after the panel is in its template.
    private void Attach()
    {
        ItemsControl? current = ItemsControl.GetItemsOwner(element: this);

        if (ReferenceEquals(objA: current, objB: this.owner))
        {
            return;
        }

        // The events are weak, so that the list does not keep a panel that is gone.
        if (this.owner is not null)
        {
            CollectionChangedEventManager.RemoveHandler(source: this.owner.Items, handler: this.OnListChanged);
        }

        this.owner = current;
        this.anchorIndex = -1;
        this.Reset(count: 0);

        if (current is not null)
        {
            CollectionChangedEventManager.AddHandler(source: current.Items, handler: this.OnListChanged);

            // The keyboard code of the items control reads this. With the default, which is by items, a page and the
            // end of the list do not select a row. SetCurrentValue keeps a binding.
            current.SetCurrentValue(dp: ScrollUnitProperty, value: ScrollUnit.Pixel);
        }
    }

    // The arguments of the generator do not give the position of a change among the rows with no container. The
    // arguments of the list do.
    private void OnListChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        this.InvalidateMeasure();

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewStartingIndex >= 0:
                this.Insert(index: e.NewStartingIndex, count: e.NewItems?.Count ?? 0);

                break;
            case NotifyCollectionChangedAction.Remove when e.OldStartingIndex >= 0:
                this.Remove(index: e.OldStartingIndex, count: e.OldItems?.Count ?? 0);

                break;
            case NotifyCollectionChangedAction.Replace when e.NewStartingIndex >= 0:
                // A new item has a length that the panel did not measure. The next measure gets the length of a row
                // that shows. Until then, the length from before is the better estimate: with no measured row, the
                // panel drops containers that it needs again.
                for (int index = 0; index < (e.NewItems?.Count ?? 0); index++)
                {
                    if (!this.IsShown(index: e.NewStartingIndex + index))
                    {
                        this.lengths.Forget(index: e.NewStartingIndex + index);
                    }
                }

                break;
            case NotifyCollectionChangedAction.Move when e is { OldStartingIndex: >= 0, NewStartingIndex: >= 0 }:
                this.Remove(index: e.OldStartingIndex, count: e.OldItems?.Count ?? 0);
                this.Insert(index: e.NewStartingIndex, count: e.NewItems?.Count ?? 0);

                break;
            case NotifyCollectionChangedAction.Reset:
            default:
                this.Reset(count: this.owner?.Items.Count ?? 0);

                break;
        }
    }

    private void Insert(int index, int count)
    {
        this.isCountChanged = true;
        this.lengths.Insert(index: index, count: count);

        if (this.anchorIndex >= index)
        {
            this.anchorIndex += count;
        }
    }

    private void Remove(int index, int count)
    {
        this.isCountChanged = true;
        this.lengths.Remove(index: index, count: count);

        if (this.anchorIndex >= index + count)
        {
            this.anchorIndex -= count;
        }
        else if (this.anchorIndex >= index)
        {
            this.anchorIndex = index;
        }
    }

    private void Reset(int count)
    {
        this.isCountChanged = true;
        this.lengths.Reset(count: count);

        if (this.anchorIndex >= count)
        {
            this.anchorIndex = -1;
        }
    }

    // A parent that gives no limit does not measure the panel again in a different window. The limit of the panel is
    // then that of the window from before.
    private void OnSourceChanged(object sender, SourceChangedEventArgs e)
    {
        if (this.isWithoutLimit && !this.showsEachRow && e.NewSource is not null)
        {
            this.InvalidateMeasure();
        }
    }

    // The length of the screen of a panel with no limit. A window that is as large as its content does not limit the
    // list. The screen of the computer limits that window.
    private double LongestScreen()
    {
        Window? window = Window.GetWindow(dependencyObject: this);

        if (!ReferenceEquals(objA: window, objB: this.limitingWindow))
        {
            if (this.limitingWindow is not null)
            {
                WeakEventManager<FrameworkElement, SizeChangedEventArgs>.RemoveHandler(
                    source: this.limitingWindow,
                    eventName: nameof(this.SizeChanged),
                    handler: this.OnWindowSizeChanged);
            }

            this.limitingWindow = window;

            if (window is not null)
            {
                WeakEventManager<FrameworkElement, SizeChangedEventArgs>.AddHandler(
                    source: window,
                    eventName: nameof(this.SizeChanged),
                    handler: this.OnWindowSizeChanged);
            }
        }

        double computer = this.Along(size: SystemParameters.WorkArea.Size);

        // The content of a window has no size before the first layout.
        return window is not null
               && !window.SizeToContent.HasFlag(flag: this.IsVertical ? SizeToContent.Height : SizeToContent.Width)
               && VisualTreeHelper.GetChildrenCount(reference: window) > 0
               && VisualTreeHelper.GetChild(reference: window, childIndex: 0) is UIElement content
               && this.Along(size: content.RenderSize) is > 0.0 and var length
            ? length
            : computer;
    }

    // A parent that gives no limit does not measure the panel again when only the length of the window changes.
    private void OnWindowSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (this.isWithoutLimit && !this.showsEachRow)
        {
            this.InvalidateMeasure();
        }
    }

    // Makes and measures the containers from the anchor until they fill the screen, in the two directions.
    private void Realize(int count, int anchor, double top, double screen, Size constraint)
    {
        this.lastShown = anchor;
        double edge = top;

        for (int index = anchor; index < count && (index == anchor || edge < screen); index++)
        {
            edge += this.MeasureRow(index: index, constraint: constraint);
            this.lastShown = index;
        }

        this.firstShown = anchor;
        edge = top;

        // A row with no length at the top of the screen did not leave the screen.
        for (int index = anchor - 1;
             index >= 0 && (edge > 0 || (edge >= 0 && this.lengths.LengthOf(index: index) <= 0));
             index--)
        {
            edge -= this.MeasureRow(index: index, constraint: constraint);
            this.firstShown = index;
        }
    }

    // Makes a container for the row before the screen and for the row after it. The Tab key goes from one container to
    // the next. Without these, it leaves the list at the last row on the screen. With them, the focus moves to such a
    // row, and the list scrolls to it. The panel does not count them as rows that show.
    private void MakeNeighbors(int count)
    {
        if (this.firstShown > 0)
        {
            this.ContainerFor(index: this.firstShown - 1);
        }

        if (this.lastShown < count - 1)
        {
            this.ContainerFor(index: this.lastShown + 1);
        }
    }

    // Measures the container of a position, and keeps its length.
    private double MeasureRow(int index, Size constraint)
    {
        UIElement container = this.ContainerFor(index: index);

        container.Measure(availableSize: constraint);

        double length = this.Along(size: container.DesiredSize);

        if (this.owner?.Items[index: index] is RowPlaceholder)
        {
            this.lengths.SetPlaceholder(length: length);
        }
        else
        {
            this.lengths.Set(index: index, length: length);
        }

        return this.lengths.LengthOf(index: index);
    }

    // Puts the containers of new items in the place of the containers of the old items. The generator tells the panel
    // about a replace only when the old item or the new item is its own container. It has the new container at the
    // position already.
    private void ReplaceContainers(GeneratorPosition first, int count)
    {
        IItemContainerGenerator generator = this.ItemContainerGenerator;

        using (generator.StartAt(
                   position: first,
                   direction: GeneratorDirection.Forward,
                   allowStartAtRealizedItem: true))
        {
            for (int child = first.Index; child < first.Index + count; child++)
            {
                UIElement container = NextContainer(generator: generator, isNew: out _);

                this.RemoveInternalChildRange(index: child, range: 1);
                this.InsertInternalChild(index: child, child: container);
                generator.PrepareItemContainer(container: container);
            }
        }
    }

    private static UIElement NextContainer(IItemContainerGenerator generator, out bool isNew) =>
        generator.GenerateNext(isNewlyRealized: out isNew) as UIElement
        ?? throw new InvalidOperationException(message: "The container of a row must be a UIElement.");

    // The container of a position. A new one becomes a child at its place in the order of the positions.
    private UIElement ContainerFor(int index)
    {
        IItemContainerGenerator generator = this.ItemContainerGenerator;
        GeneratorPosition position = generator.GeneratorPositionFromIndex(itemIndex: index);

        if (position is { Index: >= 0, Offset: 0 })
        {
            return this.InternalChildren[index: position.Index];
        }

        using (generator.StartAt(
                   position: position,
                   direction: GeneratorDirection.Forward,
                   allowStartAtRealizedItem: true))
        {
            UIElement container = NextContainer(generator: generator, isNew: out bool isNew);

            this.InsertInternalChild(index: position.Index + 1, child: container);
            generator.PrepareItemContainer(container: container);

            if (!isNew)
            {
                InvalidateAboveChanges(element: container);
            }

            return container;
        }
    }

    // Gives back each container outside the range, except the one that has the keyboard focus.
    private void ReleaseOutside(int first, int last)
    {
        IItemContainerGenerator generator = this.ItemContainerGenerator;

        IRecyclingItemContainerGenerator? recycling =
            this.owner is not null
            && GetVirtualizationMode(element: this.owner) == VirtualizationMode.Recycling
                ? generator as IRecyclingItemContainerGenerator
                : null;

        for (int child = this.InternalChildren.Count - 1; child >= 0; child--)
        {
            GeneratorPosition position = new(index: child, offset: 0);
            int index = generator.IndexFromGeneratorPosition(position: position);

            if ((index >= first && index <= last) || this.InternalChildren[index: child].IsKeyboardFocusWithin)
            {
                continue;
            }

            this.departed.Add(item: index);

            // The generator gives a recycled container to a different item. An item that is its own container must not
            // go there.
            if (recycling is null
                || ReferenceEquals(objA: this.InternalChildren[index: child], objB: this.owner?.Items[index: index]))
            {
                generator.Remove(position: position, count: 1);
            }
            else
            {
                recycling.Recycle(position: position, count: 1);
            }

            this.RemoveInternalChildRange(index: child, range: 1);
        }
    }

    // A row with no length can wait for its content. The panel does not measure a row off the screen, and a list with
    // no length cannot scroll. Thus, a row with no length that left the screen gets the estimate until it shows again.
    // The scroll area is then too long for a row that never gets a length. A layout can show again a row that left in
    // the layout before it. Thus, the panel does this after the last layout of the measure. The result is the distance
    // that the anchor moves.
    private double ForgetRowsWithNoLength(int anchor)
    {
        double start = this.lengths.PositionOf(index: anchor);

        foreach (int index in this.departed.Where(
                     predicate: index =>
                         !this.IsShown(index: index)
                         && this.lengths.IsMeasured(index: index)
                         && this.lengths.LengthOf(index: index) <= 0.0))
        {
            this.lengths.Forget(index: index);
        }

        this.departed.Clear();

        return this.lengths.PositionOf(index: anchor) - start;
    }

    private void ArrangeRows(Size finalSize)
    {
        bool isVertical = this.IsVertical;
        double screen = this.Along(size: finalSize);
        double along = this.Along(vector: this.offset);
        double across = -this.Across(vector: this.offset);
        double width = Math.Max(val1: this.Across(size: finalSize), val2: this.crossLength);

        int anchor = -1;
        double top = 0.0;

        foreach ((int index, UIElement container) in this.Containers())
        {
            bool isShown = this.IsShown(index: index);
            double length = isShown ? this.lengths.LengthOf(index: index) : this.Along(size: container.DesiredSize);

            // The length of a row before the screen can be longer than its estimate. The row must not cover the row
            // after it.
            double edge =
                (index < this.firstShown
                    ? this.lengths.PositionOf(index: index + 1) - length
                    : this.lengths.PositionOf(index: index))
                - along;

            container.Arrange(
                finalRect: isVertical
                    ? new Rect(x: across, y: edge, width: width, height: length)
                    : new Rect(x: edge, y: across, width: length, height: width));

            // A row with no length at the top of the screen can be the anchor. When it gets its length, it moves
            // the rows after it, and not the offset.
            if (isShown
                && (edge >= 0 || edge + length > 0)
                && edge < screen
                && (anchor < 0 || Math.Abs(value: edge) < Math.Abs(value: top)))
            {
                anchor = index;
                top = edge;
            }
        }

        this.anchorIndex = anchor;
        this.anchorTop = top;
    }

    // Each container with its position, in the order of the positions.
    private IEnumerable<(int Index, UIElement Container)> Containers()
    {
        for (int child = 0; child < this.InternalChildren.Count; child++)
        {
            yield return (
                this.ItemContainerGenerator.IndexFromGeneratorPosition(
                    position: new GeneratorPosition(index: child, offset: 0)),
                this.InternalChildren[index: child]);
        }
    }

    private bool IsShown(int index) => index >= this.firstShown && index <= this.lastShown;

    // True when the screen showed the end of the list at the last layout, and the count did not change
    // since. A list at its end stays at its end while its rows change their lengths.
    private bool IsAtTheEnd()
    {
        double screen = this.Along(size: this.viewport);
        double total = this.Along(size: this.extent);

        return !this.isCountChanged && total > screen && this.Along(vector: this.offset) >= total - screen - 0.5;
    }

    // The last position, with its bottom at the bottom of the screen.
    private (int Index, double Top) AnchorAtTheEnd(int count, Size constraint, double screen) =>
        (count - 1, screen - this.MeasureRow(index: count - 1, constraint: constraint));

    // The position that BringIndexIntoView shows, at the place on the screen that needs the shortest scroll.
    private (int Index, double Top) AnchorToShow(Size constraint, double screen)
    {
        double length = this.MeasureRow(index: this.indexToShow, constraint: constraint);
        double start = this.lengths.PositionOf(index: this.indexToShow) - this.Along(vector: this.offset);

        return (this.indexToShow, start - Distance(start: start, end: start + length, length: screen));
    }

    // The first position on a screen that starts at a distance from the start of the list. Also, the top of that
    // position. The content of a row can come late, and the row then has no length at first. When no row has a length,
    // each row starts at 0, and the list must show its first rows.
    private (int Index, double Top) AnchorAt(double distance)
    {
        int index = this.lengths.FirstIndexAt(distance: distance);

        return (index, this.lengths.PositionOf(index: index) - distance);
    }

    // The anchor after a change of the offset that the panel did not make. A row that stays on the screen is the
    // anchor. Thus, the rows on the screen move by the distance of the scroll. A row that comes above them can have a
    // different length from the estimate, and does not move them. The row nearest to the top can leave the screen while
    // the first row, whose top was above the screen, stays.
    private (int Index, double Top) AnchorAfterScroll(double screen)
    {
        double distance = this.Along(vector: this.offset);

        // At the start of the list, the first row is at the top.
        if (distance <= 0.0)
        {
            return this.AnchorAt(distance: distance);
        }

        int index =
            this.StartsOnTheScreen(index: this.anchorIndex, distance: distance, screen: screen)
                ? this.anchorIndex
                : this.firstShown;

        return this.AnchorInPlace(index: index, distance: distance, screen: screen);
    }

    // The position at its place on a screen that starts at the distance. When the position does not start on that
    // screen, the position that covers the distance.
    private (int Index, double Top) AnchorInPlace(int index, double distance, double screen) =>
        this.StartsOnTheScreen(index: index, distance: distance, screen: screen)
            ? (index, this.lengths.PositionOf(index: index) - distance)
            : this.AnchorAt(distance: distance);

    private bool StartsOnTheScreen(int index, double distance, double screen) =>
        index >= 0
        && index < this.lengths.Count
        && this.lengths.PositionOf(index: index) - distance is > 0.0 and var top
        && top < screen;

    private void ScrollBy(double x, double y) => this.ScrollTo(x: this.offset.X + x, y: this.offset.Y + y);

    // Sets the offset, and lays out the rows from there.
    private void ScrollTo(double x, double y)
    {
        Vector newOffset =
            new(
                x: Inside(value: x, most: this.extent.Width - this.viewport.Width),
                y: Inside(value: y, most: this.extent.Height - this.viewport.Height));

        if (newOffset == this.offset)
        {
            return;
        }

        bool isAlong = Math.Abs(value: this.Along(vector: newOffset) - this.Along(vector: this.offset)) > 0.0;
        this.offset = newOffset;

        if (isAlong)
        {
            this.isOffsetFromOutside = true;
            this.InvalidateMeasure();

            if (this.owner is VirtualizingItemsControl list)
            {
                list.FollowScroll();
            }
        }
        else
        {
            this.InvalidateArrange();
        }

        this.Scroll.ScrollOwner?.InvalidateScrollInfo();

        return;

        static double Inside(double value, double most) =>
            double.IsNaN(d: value)
                ? throw new ArgumentException(message: "An offset must be a number.", paramName: nameof(value))
                : Math.Max(val1: 0.0, val2: Math.Min(val1: value, val2: most));
    }

    private void SetScroll(Vector newOffset, Size newExtent, Size newViewport)
    {
        if (newOffset == this.offset && newExtent == this.extent && newViewport == this.viewport)
        {
            return;
        }

        this.offset = newOffset;
        this.extent = newExtent;
        this.viewport = newViewport;
        this.Scroll.ScrollOwner?.InvalidateScrollInfo();
    }

    private double Along(Size size) => this.IsVertical ? size.Height : size.Width;

    private double Across(Size size) => this.IsVertical ? size.Width : size.Height;

    private double Along(Vector vector) => this.IsVertical ? vector.Y : vector.X;

    private double Across(Vector vector) => this.IsVertical ? vector.X : vector.Y;

    private Size SizeOf(double along, double across) =>
        this.IsVertical ? new Size(width: across, height: along) : new Size(width: along, height: across);

    private Vector VectorOf(double along, double across) =>
        this.IsVertical ? new Vector(x: across, y: along) : new Vector(x: along, y: across);
}
