using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Generators;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JetBrains.Annotations;

namespace MorseCode.Controls.UI.Avalonia;

// RowLengths keeps the measured length of each row that showed. Thus, the start of a row does not change with the
// rows that show. A change of a length moves only the rows after it. The panel scrolls itself. When a row above the
// screen changes its length, the panel moves the offset by the same distance. The row whose top is nearest to the
// top of the screen does not move. The same sums give the snap points.
/// <summary>
///     A virtualizing panel that puts each row at the sum of the lengths of the rows before it. It is the
///     default panel of <see cref="VirtualizingItemsControl" />.
/// </summary>
/// <remarks>
///     <para>
///         A row that did not show, and a placeholder of a <see cref="VirtualizingItemsControl" />, get the
///         average length of the rows that showed. A row that had no length when it left the screen gets the
///         average length too.
///     </para>
///     <para>
///         When a row above the screen changes its length, the rows on the screen stay where they are.
///     </para>
///     <para>
///         The panel makes containers only for the rows that show.
///     </para>
///     <para>
///         In a parent that does not limit its length, the panel is as long as its rows. When the scroll viewer
///         of the items control scrolls the panel, the panel is not longer than the window, and it scrolls. When
///         that scroll viewer does not scroll the panel, the panel makes containers for the rows that the window
///         shows. A scroll viewer around the items control then scrolls the rows with the page.
///     </para>
///     <para>
///         The panel gives a scroll viewer one irregular snap point for each row, in the direction of the list.
///         A point after a row that did not show moves when that row shows.
///     </para>
/// </remarks>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of VirtualizingPanel does not say where this panel puts its rows.
public sealed class VirtualizingRowPanel : VirtualizingPanel, ILogicalScrollable, IScrollSnapPointsInfo
{
    /// <summary>
    ///     Defines the <see cref="Orientation" /> property.
    /// </summary>
    public static readonly StyledProperty<Orientation> OrientationProperty =
        StackPanel.OrientationProperty.AddOwner<VirtualizingRowPanel>();

    // The length of a step of the mouse wheel. The scroll viewer uses the same length for content that does
    // not scroll itself.
    private const double LineLength = 50;

    // The estimate before the panel measures a row.
    private const double FirstEstimate = 25;

    // The most layouts of the rows in one measure. A layout can move the offset to the end or to the start of the list.
    // The panel then lays out the rows again from there.
    private const int MostLayouts = 4;

    // The most jumps to another part of the list in one frame while a new row changes the estimate. With fewer, a jump
    // to the end of a list with uneven rows shows the last row less often.
    private const int MostJumps = 8;

    // The most scrolls of the page for one call of ScrollIntoView. Each scroll can show rows with other lengths than
    // the estimate, and they can move the row again.
    private const int MostLayoutsToShow = 16;

    private static readonly AttachedProperty<object?> RecycleKeyProperty =
        AvaloniaProperty.RegisterAttached<VirtualizingRowPanel, Control, object?>(name: "RecycleKey");

    private static readonly object ItemIsItsOwnContainer = new();

    private readonly RowLengths lengths = new(firstEstimate: FirstEstimate);

    // The containers of the rows that show, in order from the first of them. A slot is null from a replace
    // of its item until the next measure.
    private readonly List<Control?> realized = [];

    private readonly Dictionary<object, Stack<Control>> recyclePool = [];

    // The containers of the measure that runs now, by position.
    private readonly Dictionary<int, Control> measuring = [];

    // The positions whose containers left the screen in the measure that runs now.
    private readonly List<int> departed = [];

    private int firstRealized;

    // A container that has the keyboard focus stays when its row leaves the screen.
    private Control? focused;
    private int focusedIndex = -1;

    private Vector offset;
    private Size extent;
    private Size viewport;

    // The largest length of a container across the panel.
    private double crossLength;

    // True after a change of the offset that the panel did not make, until the next measure. That measure lays
    // out the rows from the offset, and not from the anchor.
    private bool isOffsetFromOutside;

    // The row whose top was nearest to the top of the screen at the last call of ArrangeOverride, and that top.
    private int anchorIndex = -1;
    private double anchorTop;

    // True while the panel tells the scroll viewer about its scroll. The scroll viewer then sets the offset
    // back, and the panel ignores that.
    private bool isRaisingScroll;

    private bool isInLayout;

    // The position that ScrollIntoView shows with the next measure, or -1.
    private int indexToShow = -1;

    // True from a change of the count until the next measure.
    private bool isCountChanged;

    // The top level that limits a list with no limit of its own. It is there while the panel is in a visual tree.
    private TopLevel? topLevel;

    // True when the last measure had no limit in the direction of the list.
    private bool isWithoutLimit;

    // True when the last measure had no limit, and the scroll viewer of the items control does not scroll the panel in
    // the direction of the list. The panel is then as long as its rows, and makes containers for the part of it that
    // the visuals above it show. Its offset stays 0.
    private bool followsThePage;

    // The part of the panel that the visuals above it show, as the last event gave it. None before the first event.
    private (double Start, double Length)? shownPart;

    // The part of the page that showed the end of the panel after a jump, with its start from that end. The part can go
    // on after the end, with the content below the list. It is there from the jump until the page follows the layout.
    private (double Start, double Length)? jumpToTheEnd;

    // The start of that part after the last measure. The scroll viewer of the page moves the page to it, because the
    // rows are the anchors of that scroll viewer.
    private double pageStart;

    // The scroll viewer that scrolls the panel with the page.
    private IScrollAnchorProvider? page;

    // The number of times that the rows of the last measure were not those of the part that the page shows, since the
    // estimate changed with each row for the last time. A posted call sets it back.
    private int jumps;
    private bool isReleasePending;

    // The rows with no length that got the estimate again after they left the page. A row gets it one time until it has
    // a length. Without that limit, the panel gets longer, the page shows the row, and it has no length again, without
    // end.
    private readonly HashSet<int> estimatedAgain = [];

    // The containers that are the anchors of the page.
    private readonly HashSet<Control> anchors = [];

    private EventHandler? scrollInvalidated;

    private EventHandler<RoutedEventArgs>? horizontalSnapPointsChanged;
    private EventHandler<RoutedEventArgs>? verticalSnapPointsChanged;

    // True from a change of the snap points of a direction until the next arrange, which tells the subscribers.
    private bool areHorizontalSnapPointsChanged;
    private bool areVerticalSnapPointsChanged;

    static VirtualizingRowPanel() => AffectsMeasure<VirtualizingRowPanel>(OrientationProperty);

    /// <summary>
    ///     Makes a panel.
    /// </summary>
    public VirtualizingRowPanel()
    {
        this.EffectiveViewportChanged += (_, change) => this.OnShownPartChanged(shown: change.EffectiveViewport);

        // The page does not follow the rows at its start, at its end, or after a jump to other rows. No event comes
        // then, because the page did not move.
        this.LayoutUpdated += (_, _) => this.FollowThePage();
    }

    /// <summary>
    ///     Gets or sets the direction of the list. The default is vertical.
    /// </summary>
    public Orientation Orientation
    {
        get => this.GetValue(property: OrientationProperty);
        set => this.SetValue(property: OrientationProperty, value: value);
    }

    /// <inheritdoc />
    event EventHandler? ILogicalScrollable.ScrollInvalidated
    {
        add => this.scrollInvalidated += value;
        remove => this.scrollInvalidated -= value;
    }

    // A scroll presenter of Avalonia that scrolls the panel logically subscribes when it first snaps an offset, before
    // it reads the snap points. It then reads them only when this event comes. Thus, a new subscriber gets the event
    // at the next arrange.
    /// <inheritdoc />
    event EventHandler<RoutedEventArgs>? IScrollSnapPointsInfo.HorizontalSnapPointsChanged
    {
        add
        {
            this.horizontalSnapPointsChanged += value;
            this.areHorizontalSnapPointsChanged = true;
            this.InvalidateArrange();
        }
        remove => this.horizontalSnapPointsChanged -= value;
    }

    /// <inheritdoc />
    event EventHandler<RoutedEventArgs>? IScrollSnapPointsInfo.VerticalSnapPointsChanged
    {
        add
        {
            this.verticalSnapPointsChanged += value;
            this.areVerticalSnapPointsChanged = true;
            this.InvalidateArrange();
        }
        remove => this.verticalSnapPointsChanged -= value;
    }

    /// <inheritdoc />
    bool ILogicalScrollable.CanHorizontallyScroll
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
    bool ILogicalScrollable.CanVerticallyScroll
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

#if NET10_0_OR_GREATER
    // Avalonia 11 has these two members on ILogicalScrollable only.
    /// <inheritdoc />
    bool IScrollable.CanHorizontallyScroll => this.Scrollable.CanHorizontallyScroll;

    /// <inheritdoc />
    bool IScrollable.CanVerticallyScroll => this.Scrollable.CanVerticallyScroll;
#endif

    /// <inheritdoc />
    bool ILogicalScrollable.IsLogicalScrollEnabled => true;

    /// <inheritdoc />
    Size ILogicalScrollable.ScrollSize => new(width: LineLength, height: LineLength);

    /// <inheritdoc />
    Size ILogicalScrollable.PageScrollSize => this.viewport;

    /// <inheritdoc />
    Size IScrollable.Extent => this.extent;

    /// <inheritdoc />
    Size IScrollable.Viewport => this.viewport;

    /// <inheritdoc />
    Vector IScrollable.Offset
    {
        get => this.offset;
        set
        {
            if (this.isRaisingScroll || value == this.offset)
            {
                return;
            }

            bool isAlong = Math.Abs(value: this.Along(vector: value) - this.Along(vector: this.offset)) > 0.0;
            this.offset = value;

            if (isAlong)
            {
                this.isOffsetFromOutside = true;
                this.InvalidateMeasure();
            }
            else
            {
                this.InvalidateArrange();
            }
        }
    }

    // Avalonia reads the two flags and sets neither. XAML and a style cannot set them, because they are members
    // of the interface only. Thus, only code that casts the panel to the interface can. False is the value that
    // each flag has. Thus, a set to false changes nothing, and only a set to true throws.
    /// <inheritdoc />
    bool IScrollSnapPointsInfo.AreHorizontalSnapPointsRegular
    {
        get => false;
        set => RejectRegular(value: value);
    }

    /// <inheritdoc />
    bool IScrollSnapPointsInfo.AreVerticalSnapPointsRegular
    {
        get => false;
        set => RejectRegular(value: value);
    }

    // The first and the last position of the realized range, or -1. A slot whose container waits for the
    // next measure is in the range.
    internal int FirstRealizedIndex => this.realized.Count > 0 ? this.firstRealized : -1;

    internal int LastRealizedIndex => this.realized.Count > 0 ? this.firstRealized + this.realized.Count - 1 : -1;

    private bool IsVertical => this.Orientation == Orientation.Vertical;

    private ItemContainerGenerator Generator =>
        this.ItemContainerGenerator
        ?? throw new InvalidOperationException(message: "The panel makes containers only in an items control.");

    private ILogicalScrollable Scrollable => this;

    /// <inheritdoc />
    bool ILogicalScrollable.BringIntoView(Control target, Rect targetRect)
    {
        if (!this.IsVisualAncestorOf(target: target) || target.TransformToVisual(to: this) is not { } transform)
        {
            return false;
        }

        // The panel puts its containers in the coordinates of the screen.
        Rect rect = targetRect.TransformToAABB(matrix: transform);

        double along =
            this.Along(vector: this.offset)
            + Distance(
                start: this.IsVertical ? rect.Top : rect.Left,
                end: this.IsVertical ? rect.Bottom : rect.Right,
                length: this.Along(size: this.viewport));

        double across =
            this.Across(vector: this.offset)
            + Distance(
                start: this.IsVertical ? rect.Left : rect.Top,
                end: this.IsVertical ? rect.Right : rect.Bottom,
                length: this.Across(size: this.viewport));

        return this.ScrollTo(along: along, across: across);
    }

    /// <inheritdoc />
    Control? ILogicalScrollable.GetControlInDirection(NavigationDirection direction, Control? from) =>
        this.GetControl(direction: direction, from: from, wrap: false) as Control;

    /// <inheritdoc />
    void ILogicalScrollable.RaiseScrollInvalidated(EventArgs e) => this.scrollInvalidated?.Invoke(sender: this, e: e);

    // The list reads each point from the lengths. Thus, a list of millions of rows does not allocate for each row.
    /// <inheritdoc />
    IReadOnlyList<double> IScrollSnapPointsInfo.GetIrregularSnapPoints(
        Orientation orientation,
        SnapPointsAlignment snapPointsAlignment) =>
        orientation == this.Orientation ? new RowSnapPoints(lengths: this.lengths, alignment: snapPointsAlignment) : [];

    /// <inheritdoc />
    double IScrollSnapPointsInfo.GetRegularSnapPoints(
        Orientation orientation,
        SnapPointsAlignment snapPointsAlignment,
        out double offset) =>
        throw IrregularSnapPoints();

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

        this.RaiseSnapPointsChanged();

        return finalSize;
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e: e);

        this.topLevel = TopLevel.GetTopLevel(visual: this);

        // A popup is as large as its content. Thus, it does not limit the list, and the window that opened it does.
        while (this.topLevel is PopupRoot popup)
        {
            this.topLevel = popup.ParentTopLevel;
        }

        if (this.topLevel is not null)
        {
            this.topLevel.PropertyChanged += this.OnTopLevelPropertyChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e: e);

        if (this.topLevel is not null)
        {
            this.topLevel.PropertyChanged -= this.OnTopLevelPropertyChanged;
        }

        this.topLevel = null;
        this.ForgetAnchorsOfThePage();
        this.shownPart = null;

        // The posted call can come after the panel is in another tree. It then finds nothing to do, or it comes early
        // for the jumps there, and that does no harm.
        this.jumps = 0;
        this.jumpToTheEnd = null;
        this.lengths.ReleaseEstimate();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change: change);

        // The snap points go to the other direction. The lengths of the rows were in the direction from before.
        if (change.Property == OrientationProperty)
        {
            this.lengths.Reset(count: this.lengths.Count);
            this.areHorizontalSnapPointsChanged = true;
            this.areVerticalSnapPointsChanged = true;
        }
    }

    /// <inheritdoc />
    protected override void OnItemsControlChanged(ItemsControl? oldValue)
    {
        base.OnItemsControlChanged(oldValue: oldValue);

        // The base removed the children of the items control from before.
        this.realized.Clear();
        this.recyclePool.Clear();
        this.focused = null;
        this.focusedIndex = -1;
        this.anchorIndex = -1;
        this.lengths.Reset(count: 0);

        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= this.OnItemsControlPropertyChanged;
        }

        if (this.ItemsControl is { } itemsControl)
        {
            itemsControl.PropertyChanged += this.OnItemsControlPropertyChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(items: items, e: e);
        this.InvalidateMeasure();

        // A change can move each row to a different position.
        this.estimatedAgain.Clear();

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                this.Insert(index: e.NewStartingIndex, count: e.NewItems?.Count ?? 0);

                break;
            case NotifyCollectionChangedAction.Remove:
                this.Remove(index: e.OldStartingIndex, count: e.OldItems?.Count ?? 0);

                break;
            case NotifyCollectionChangedAction.Replace:
                this.Replace(index: e.OldStartingIndex, count: e.OldItems?.Count ?? 0);

                break;
            case NotifyCollectionChangedAction.Move when e.OldStartingIndex >= 0:
                this.Remove(index: e.OldStartingIndex, count: e.OldItems?.Count ?? 0);
                this.Insert(index: e.NewStartingIndex, count: e.NewItems?.Count ?? 0);

                break;
            case NotifyCollectionChangedAction.Reset:
            default:
                this.Reset(count: items.Count);

                break;
        }
    }

    /// <inheritdoc />
    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        int count = this.Items.Count;
        Control? fromControl = from as Control;

        if (count == 0
            || (fromControl is null && direction is not NavigationDirection.First and not NavigationDirection.Last))
        {
            return null;
        }

        bool isVertical = this.IsVertical;
        int fromIndex = fromControl is not null ? this.IndexFromContainer(container: fromControl) : -1;

        int toIndex =
            direction switch
            {
                NavigationDirection.First => 0,
                NavigationDirection.Last => count - 1,
                NavigationDirection.Next => fromIndex + 1,
                NavigationDirection.Previous => fromIndex - 1,
                NavigationDirection.Left when !isVertical => fromIndex - 1,
                NavigationDirection.Right when !isVertical => fromIndex + 1,
                NavigationDirection.Up when isVertical => fromIndex - 1,
                NavigationDirection.Down when isVertical => fromIndex + 1,
                NavigationDirection.Left
                    or NavigationDirection.Right
                    or NavigationDirection.Up
                    or NavigationDirection.Down => fromIndex,
                _ => -2
            };

        if (toIndex == -2)
        {
            return null;
        }

        if (toIndex == fromIndex)
        {
            return from;
        }

        if (wrap)
        {
            toIndex =
                toIndex < 0
                    ? count - 1
                    : toIndex >= count
                        ? 0
                        : toIndex;
        }

        return this.ScrollIntoView(index: toIndex);
    }

    /// <inheritdoc />
    protected override IEnumerable<Control> GetRealizedContainers() => this.realized.OfType<Control>();

    /// <inheritdoc />
    protected override Control? ContainerFromIndex(int index)
    {
        if (index < 0 || index >= this.Items.Count)
        {
            return null;
        }

        if (index == this.focusedIndex)
        {
            return this.focused;
        }

        if (index >= this.firstRealized && index < this.firstRealized + this.realized.Count)
        {
            return this.realized[index: index - this.firstRealized];
        }

        // A row that is its own container stays a child of the panel off the screen.
        return this.Items[index: index] is Control item && this.IsChild(control: item) ? item : null;
    }

    /// <inheritdoc />
    protected override int IndexFromContainer(Control container)
    {
        if (ReferenceEquals(objA: container, objB: this.focused))
        {
            return this.focusedIndex;
        }

        int slot = this.realized.IndexOf(item: container);

        return slot >= 0 ? this.firstRealized + slot : -1;
    }

    /// <inheritdoc />
    protected override Control? ScrollIntoView(int index)
    {
        if (this.isInLayout
            || index < 0
            || index >= this.Items.Count
            || !this.IsEffectivelyVisible
            || this.ItemsControl is null)
        {
            return null;
        }

        // The rows near the position can have other lengths than the estimate. Thus, an offset that the panel finds now
        // can miss the row. The measure puts the row on the screen, and gets the offset from that place.
        this.MakeTheRowsAround(index: index);

        // The page goes to the row. The rows that come then can have other lengths than the estimate. They can move the
        // row, and a list that gets shorter can leave the page. Thus, the panel asks until the row keeps its place.
        double? place = null;

        for (int layout = 0; layout < MostLayoutsToShow && this.followsThePage; layout++)
        {
            if (this.ContainerFromIndex(index: index) is not { } container)
            {
                place = null;
                this.MakeTheRowsAround(index: index);

                continue;
            }

            container.BringIntoView();
            this.UpdateLayout();
            this.GoToTheShownPart();
            this.UpdateLayout();

            double newPlace = this.lengths.PositionOf(index: index) - this.pageStart;

            if (place is { } lastPlace && Math.Abs(value: newPlace - lastPlace) < 0.5)
            {
                break;
            }

            place = newPlace;
        }

        return this.ContainerFromIndex(index: index);
    }

    // The distance to scroll so that a range shows. The start and the end of the range are from the start of the
    // screen. A range that is longer than the screen shows from its start, but one that covers the screen already shows
    // all that the screen can hold, and stays.
    private static double Distance(double start, double end, double length) =>
        start <= 0 && end >= length
            ? 0.0
            : start < 0 || end - start > length
                ? start
                : end > length
                    ? end - length
                    : 0.0;

    private static NotSupportedException IrregularSnapPoints() =>
        new(message: "The rows of the panel have different lengths. Thus, its snap points are never regular.");

    private static void RejectRegular(bool value)
    {
        if (value)
        {
            throw IrregularSnapPoints();
        }
    }

    private void MakeTheRowsAround(int index)
    {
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
    }

    private Size MeasureRows(Size availableSize)
    {
        IReadOnlyList<object?> items = this.Items;
        int count = items.Count;
        bool isVertical = this.IsVertical;
        ILogicalScrollable scrollable = this;

        if (this.lengths.Count != count)
        {
            this.Reset(count: count);
        }

        double screen = this.Along(size: availableSize);

        this.isWithoutLimit = double.IsInfinity(d: screen);

        bool followedThePage = this.followsThePage;
        this.followsThePage = this.isWithoutLimit && !this.IsScrolledAlong();

        // The containers can get other rows while the panel keeps its size. When only the limit changed, nothing else
        // asks for an arrange.
        if (this.followsThePage || followedThePage)
        {
            this.InvalidateArrange();
        }

        // A panel with no limit is as long as its rows. When a scroll viewer scrolls the panel, the panel is not
        // longer than the top level. When no scroll viewer does, the screen has no end, and each row is on it.
        if (this.isWithoutLimit && !this.followsThePage)
        {
            screen = this.LongestScreen();
        }

        // Before the first event, the panel shows one screen from its start. A panel whose rows have no length yet has
        // no part that shows, and its rows must have containers to get a length.
        if (this.followsThePage)
        {
            screen =
                this.shownPart is not { } shown
                || (shown.Length <= 0.0 && (this.indexToShow >= 0 || this.lengths.Total <= 0.0))
                    ? this.LongestScreen()
                    : shown.Length;
        }

        Size constraint =
            isVertical
                ? new Size(
                    width: scrollable.CanHorizontallyScroll ? double.PositiveInfinity : availableSize.Width,
                    height: double.PositiveInfinity)
                : new Size(
                    width: double.PositiveInfinity,
                    height: scrollable.CanVerticallyScroll ? double.PositiveInfinity : availableSize.Height);

        double along = 0.0;

        bool isOffThePage = this.followsThePage && screen <= 0.0;

        if (isOffThePage)
        {
            this.LeaveThePage();
        }
        else if (count > 0)
        {
            (int anchor, double top) =
                this.indexToShow >= 0 && this.indexToShow < count
                    ? this.AnchorToShow(items: items, constraint: constraint, screen: screen)
                    : this.IsAtTheEnd() || (this.followsThePage && this.jumpToTheEnd is not null)
                        ? this.AnchorAtTheEnd(items: items, constraint: constraint, screen: screen)
                        : this.isOffsetFromOutside || this.anchorIndex < 0 || this.anchorIndex >= count
                            ? this.AnchorAfterScroll(screen: screen)
                            : (this.anchorIndex, this.anchorTop);

            for (int layout = 0; layout < MostLayouts; layout++)
            {
                foreach ((int index, Control container) in this.RealizedByIndex())
                {
                    this.measuring[key: index] = container;
                }

                this.realized.Clear();
                this.RecycleOutside(anchor: anchor, top: top, screen: screen);

                (int first, int last) =
                    this.Realize(items: items, anchor: anchor, top: top, screen: screen, constraint: constraint);

                this.Keep(first: first, last: last);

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

            along += this.ForgetRowsWithNoLength(anchor: anchor);
        }
        else
        {
            this.RecycleAll();
        }

        this.isCountChanged = false;
        this.isOffsetFromOutside = false;
        this.MeasureFocused(constraint: constraint);

        this.crossLength = 0.0;

        foreach (Control container in this.realized.OfType<Control>())
        {
            this.crossLength = Math.Max(val1: this.crossLength, val2: this.Across(size: container.DesiredSize));
        }

        double total = this.lengths.Total;

        if (this.followsThePage)
        {
            this.pageStart = along;
            along = 0.0;
            screen = total;
            this.ArrangeThePage();
        }

        double acrossScreen = this.Across(size: availableSize);

        double across =
            Math.Max(
                val1: 0.0,
                val2: Math.Min(
                    val1: this.Across(vector: this.offset),
                    val2: this.crossLength - (double.IsInfinity(d: acrossScreen) ? this.crossLength : acrossScreen)));

        this.SetScroll(
            newOffset: this.Vector(along: along, across: across),
            newExtent: this.Size(along: total, across: this.crossLength),
            newViewport: this.Size(
                along: this.isWithoutLimit ? Math.Min(val1: total, val2: screen) : screen,
                across: double.IsInfinity(d: acrossScreen) ? this.crossLength : acrossScreen));

        return this.Size(
            along: Math.Min(val1: total, val2: screen),
            across: double.IsInfinity(d: acrossScreen)
                ? this.crossLength
                : Math.Min(val1: this.crossLength, val2: acrossScreen));
    }

    // The length of the screen of a panel with no limit. A window that is as large as its content does not limit the
    // list. The screen of the computer limits that window.
    private double LongestScreen() =>
        this.topLevel switch
        {
            Window window when window.SizeToContent.HasFlag(
                                   flag: this.IsVertical ? SizeToContent.Height : SizeToContent.Width)
                               && window.Screens.ScreenFromWindow(window: window) is { } screen =>
                this.Along(size: screen.WorkingArea.Size.ToSize(scale: screen.Scaling)),
            { } root => this.Along(size: root.ClientSize),
            null => this.Along(size: this.viewport)
        };

    // Avalonia scrolls the panel only when the items presenter of the panel is the child of a scroll presenter. That
    // presenter gives the panel its two permissions only after the first measure of the panel. Thus, the panel reads
    // them from the presenter.
    private bool IsScrolledAlong() =>
        this.GetVisualParent() is ItemsPresenter itemsPresenter
        && itemsPresenter.GetVisualParent() is ScrollContentPresenter scrollPresenter
        && (this.IsVertical ? scrollPresenter.CanVerticallyScroll : scrollPresenter.CanHorizontallyScroll);

    // A parent that gives no limit does not measure the panel again when only the length of the top level changes.
    private void OnTopLevelPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == TopLevel.ClientSizeProperty && this.isWithoutLimit && !this.followsThePage)
        {
            this.InvalidateMeasure();
        }
    }

    // Makes and measures the containers from the anchor until they fill the screen, in the two directions.
    // Each container that this layout does not use stays in the dictionary of the measure.
    private (int First, int Last) Realize(
        IReadOnlyList<object?> items,
        int anchor,
        double top,
        double screen,
        Size constraint)
    {
        int count = items.Count;
        int last = anchor;
        double edge = top;

        for (int index = anchor;
             index < count
             && (index == anchor
                 || edge < screen
                 || this.IsAtTheEndOfTheShownPart(index: index, edge: edge, screen: screen));
             index++)
        {
            edge += this.MeasureRow(items: items, index: index, constraint: constraint);
            last = index;
        }

        int first = anchor;
        edge = top;

        // A row with no length at the top of the screen did not leave the screen.
        for (int index = anchor - 1;
             index >= 0 && (edge > 0 || (edge >= 0 && this.lengths.LengthOf(index: index) <= 0));
             index--)
        {
            edge -= this.MeasureRow(items: items, index: index, constraint: constraint);
            first = index;
        }

        return (first, last);
    }

    // A row with no length at the end of the part that shows. The page can end there, and no scroll can then show more.
    // The two ends are sums of different numbers, thus they can differ by less than a pixel. A row with no length that
    // has a container keeps it. Its content can be loading, and it would start again in another container.
    private bool IsAtTheEndOfTheShownPart(int index, double edge, double screen) =>
        this.followsThePage
        && this.lengths.LengthOf(index: index) <= 0.0
        && (edge <= screen + 0.01 || this.measuring.ContainsKey(key: index));

    // Measures the container of a position, and keeps its length.
    private double MeasureRow(IReadOnlyList<object?> items, int index, Size constraint)
    {
        if (!this.measuring.TryGetValue(key: index, value: out Control? container))
        {
            container = this.ContainerFor(items: items, index: index);
            this.measuring[key: index] = container;
        }

        container.Measure(availableSize: constraint);

        double length = this.Along(size: container.DesiredSize);
        double lengthBefore = this.lengths.LengthOf(index: index);
        double estimateBefore = this.lengths.Estimate;

        // The container shows the item that the control gave it last, which can trail the list.
        if (container.DataContext is RowPlaceholder)
        {
            this.lengths.SetPlaceholder(length: length);
        }
        else
        {
            this.lengths.Set(index: index, length: length);
        }

        double lengthAfter = this.lengths.LengthOf(index: index);

        if (lengthAfter > 0.0)
        {
            this.estimatedAgain.Remove(item: index);
        }

        // A new length moves the rows after it. A new estimate moves each row that the panel did not measure.
        if (!lengthAfter.Equals(obj: lengthBefore) || !this.lengths.Estimate.Equals(obj: estimateBefore))
        {
            this.ChangeSnapPoints();
        }

        return lengthAfter;
    }

    // Recycles each container that the next layout does not show, as far as the lengths now tell, before
    // the layout makes a container. Thus, the new rows can use the containers that left. The control also
    // gets each container that leaves before a container that comes.
    private void RecycleOutside(int anchor, double top, double screen)
    {
        double start = this.lengths.PositionOf(index: anchor) - top;
        int first = this.lengths.FirstIndexAt(distance: start);
        int last = this.lengths.IndexAt(distance: start + screen);

        while (this.followsThePage
               && last + 1 < this.lengths.Count
               && this.lengths.LengthOf(index: last + 1) <= 0.0)
        {
            last++;
        }

        List<int> outside = [.. this.measuring.Keys.Where(predicate: index => index < first || index > last)];

        foreach (int index in outside)
        {
            this.Recycle(container: this.measuring[key: index], index: index);
            this.measuring.Remove(key: index);
        }
    }

    // Moves the containers of the range into the realized list, and recycles each other container of the
    // measure.
    private void Keep(int first, int last)
    {
        this.firstRealized = first;

        for (int index = first; index <= last; index++)
        {
            this.realized.Add(item: this.measuring[key: index]);
            this.measuring.Remove(key: index);
        }

        foreach (KeyValuePair<int, Control> leftover in this.measuring)
        {
            this.Recycle(container: leftover.Value, index: leftover.Key);
        }

        this.measuring.Clear();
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
                         (index < this.firstRealized || index > this.LastRealizedIndex)
                         && this.lengths.IsMeasured(index: index)
                         && this.lengths.LengthOf(index: index) <= 0.0
                         && (!this.followsThePage || this.estimatedAgain.Add(item: index))))
        {
            this.lengths.Forget(index: index);
            this.ChangeSnapPoints();
        }

        this.departed.Clear();

        return this.lengths.PositionOf(index: anchor) - start;
    }

    private void MeasureFocused(Size constraint)
    {
        if (this.focused is not { } container)
        {
            return;
        }

        container.Measure(availableSize: constraint);
    }

    private void ArrangeRows(Size finalSize)
    {
        bool isVertical = this.IsVertical;
        double along = this.Start;

        double screen =
            this.followsThePage
                ? this.shownPart?.Length ?? this.LongestScreen()
                : this.Along(size: finalSize);

        double across = -this.Across(vector: this.offset);
        double width = Math.Max(val1: this.Across(size: finalSize), val2: this.crossLength);
        double edge = this.lengths.PositionOf(index: this.firstRealized) - along;

        // A panel that the page scrolls puts each row at its place in the list, and not at its place on the screen.
        // Avalonia rounds the edge of each row to a pixel, and an edge of one half of a pixel goes up or down. The
        // lengths are whole pixels. Thus, one rounding of the first edge puts each row at the end of the row before it.
        // The anchor keeps the edge with no rounding, because the offset follows it.
        double firstEdge = this.followsThePage ? edge + along : edge;

        double shift =
            (this.UseLayoutRounding
                ? LayoutHelper.RoundLayoutValue(
                    value: firstEdge,
                    dpiScale: LayoutHelper.GetLayoutScale(control: this))
                : firstEdge)
            - edge;

        int anchor = -1;
        double anchorTop = 0.0;

        for (int slot = 0; slot < this.realized.Count; slot++)
        {
            int index = this.firstRealized + slot;
            double length = this.lengths.LengthOf(index: index);

            if (this.realized[index: slot] is { } container)
            {
                container.Arrange(
                    rect: isVertical
                        ? new Rect(x: across, y: edge + shift, width: width, height: length)
                        : new Rect(x: edge + shift, y: across, width: length, height: width));

                // A row with no length at the top of the screen can be the anchor. When it gets its length, it moves
                // the rows after it, and not the offset.
                if ((edge >= 0 || edge + length > 0)
                    && edge < screen
                    && (anchor < 0 || Math.Abs(value: edge) < Math.Abs(value: anchorTop)))
                {
                    anchor = index;
                    anchorTop = edge;
                }
            }

            edge += length;
        }

        this.anchorIndex = anchor;
        this.anchorTop = anchorTop;
        this.SetAnchorsOfThePage();

        if (this.focused is { } focusedContainer)
        {
            double start = this.lengths.PositionOf(index: this.focusedIndex) - along + shift;
            double length = this.Along(size: focusedContainer.DesiredSize);

            focusedContainer.Arrange(
                rect: isVertical
                    ? new Rect(x: across, y: start, width: width, height: length)
                    : new Rect(x: start, y: across, width: length, height: width));
        }
    }

    // The start of the screen in the list.
    private double Start => this.followsThePage ? this.pageStart : this.Along(vector: this.offset);

    private void OnShownPartChanged(Rect shown)
    {
        Rect inside = shown.Intersect(rect: new Rect(size: this.Bounds.Size));
        double start = this.IsVertical ? inside.Y : inside.X;
        double length = this.Along(size: inside.Size);
        double lengthBefore = this.shownPart?.Length ?? -1.0;

        this.shownPart = (Start: start, Length: length);

        if (!this.followsThePage)
        {
            return;
        }

        this.jumpToTheEnd ??= this.JumpToTheEnd();
        this.GoToTheShownPart();

        if (Math.Abs(value: length - lengthBefore) >= 0.5)
        {
            this.InvalidateMeasure();
        }
    }

    // Counts the times that the page and the rows did not agree. A new row changes the estimate, and in a long list
    // that moves each position far. The page then shows other rows, and they change the estimate again. Avalonia throws when
    // one frame has more than about 150 layouts, also when they would end. Thus, the estimate stays as it is after some
    // of them. It changes again after the frame, when the rows on the screen are the anchors of the page and keep their
    // place.
    private void CountJump()
    {
        if (!this.isReleasePending)
        {
            this.isReleasePending = true;
#if !NET10_0_OR_GREATER
            Dispatcher.UIThread.Post(action: this.ReleaseEstimate, priority: DispatcherPriority.Background);
#else
            this.Dispatcher.Post(action: this.ReleaseEstimate, priority: DispatcherPriority.Background);
#endif
        }

        this.jumps++;

        if (this.jumps > MostJumps)
        {
            this.lengths.HoldEstimate();
        }
    }

    private void ReleaseEstimate()
    {
        this.isReleasePending = false;
        this.jumps = 0;

        if (this.lengths.ReleaseEstimate())
        {
            this.ChangeSnapPoints();
            this.InvalidateMeasure();
        }
    }

    // The list is off the page. It keeps its length, and has no rows.
    private void LeaveThePage()
    {
        foreach ((int index, Control container) in this.RealizedByIndex())
        {
            this.measuring[key: index] = container;
        }

        this.realized.Clear();
        this.Keep(first: 0, last: -1);
        this.departed.Clear();
    }

    private void FollowThePage()
    {
        if (this.followsThePage && this.IsMeasureValid && this.jumpToTheEnd is { } shown)
        {
            this.FollowTheEnd(shown: shown);

            return;
        }

        this.GoToTheShownPart();
    }

    // The end of the panel is an estimate when the page jumps there, and the rows at the end change it. The panel then
    // puts its last row at that place, and the page follows the end. After a small scroll, a row from before is still
    // on the page, and that row keeps its place.
    // The part that shows ends at the end of the items control. The scroll viewer also knows the content below it.
    private (double Start, double Length)? JumpToTheEnd()
    {
        if (this.FindPage() is not { } presenter || presenter.TransformToVisual(to: this) is not { } transform)
        {
            return null;
        }

        Rect part = new Rect(size: presenter.Bounds.Size).TransformToAABB(matrix: transform);
        double panel = this.Along(size: this.Bounds.Size);
        double start = this.IsVertical ? part.Y : part.X;
        double length = this.Along(size: part.Size);

        bool showsTheEnd = start < panel && start + length >= panel - 0.5;

        bool keepsARow =
            this.realized.Count > 0
            && start < this.lengths.PositionOf(index: this.LastRealizedIndex + 1)
            && start + length > this.lengths.PositionOf(index: this.firstRealized);

        return showsTheEnd && !keepsARow ? (Start: start - panel, Length: length) : null;
    }

    // Moves the page to the end of the panel, which is at another place after the layout.
    private void FollowTheEnd((double Start, double Length) shown)
    {
        this.jumpToTheEnd = null;

        double start = this.Along(size: this.Bounds.Size) + shown.Start;

        // A request of the panel would go on to the page around this one when this one is at that place already.
        this.FindPage()?.BringDescendantIntoView(
            target: this,
            targetRect: this.IsVertical
                ? new Rect(x: 0, y: start, width: 1, height: shown.Length)
                : new Rect(x: start, y: 0, width: shown.Length, height: 1));

        // The page can have a limit before that place. The layout after this one then finds the part that shows.
        this.InvalidateArrange();
    }

    // Makes the rows of the part that the page shows, when the last measure made the rows of another part.
    private void GoToTheShownPart()
    {
        if (this.followsThePage
            && this.shownPart is { Length: > 0.0 } shown
            && Math.Abs(value: shown.Start - this.pageStart) >= 1.0)
        {
            this.CountJump();
            this.pageStart = shown.Start;
            this.isOffsetFromOutside = true;
            this.InvalidateMeasure();
        }
    }

    // The rows are the anchors of the scroll viewer that scrolls the page. That scroll viewer moves the page when the
    // place of its nearest anchor changes. The scroll viewer of the items control can be nearer, and does not scroll.
    // When the start of the list shows, no row is above the screen, and the rows are no anchors. An element above the
    // list that gets higher then moves the rows, and the user continues to see it.
    private void SetAnchorsOfThePage()
    {
        IScrollAnchorProvider? provider = this.followsThePage && this.pageStart > 0.0 ? this.FindPage() : null;

        if (provider != this.page)
        {
            this.ForgetAnchorsOfThePage();
            this.page = provider;
        }

        if (provider is null)
        {
            return;
        }

        foreach (Control container in this.realized.OfType<Control>().Except(second: this.anchors))
        {
            this.anchors.Add(item: container);
            provider.RegisterAnchorCandidate(element: container);
        }
    }

    // The page finds the place of its anchor before and after it arranges its content. The rows can move while the
    // length of the panel stays, and the page then does not arrange its content by itself.
    private void ArrangeThePage()
    {
        if (this.anchors.Count == 0)
        {
            return;
        }

        foreach (Layoutable ancestor in this.GetVisualAncestors().OfType<Layoutable>())
        {
            ancestor.InvalidateArrange();

            if (ReferenceEquals(objA: ancestor, objB: this.page))
            {
                break;
            }
        }
    }

    private ScrollContentPresenter? FindPage() =>
        this.GetVisualAncestors()
            .OfType<ScrollContentPresenter>()
            .FirstOrDefault(
                predicate: presenter =>
                    this.IsVertical ? presenter.CanVerticallyScroll : presenter.CanHorizontallyScroll);

    // A container that gets another row moves, and the page does not follow it.
    private void ForgetAnchorOfThePage(Control container)
    {
        if (this.anchors.Remove(item: container))
        {
            this.page?.UnregisterAnchorCandidate(element: container);
        }
    }

    private void ForgetAnchorsOfThePage()
    {
        foreach (Control container in this.anchors)
        {
            this.page?.UnregisterAnchorCandidate(element: container);
        }

        this.anchors.Clear();
        this.page = null;
    }

    // True when the screen showed the end of the list at the last layout, and the count did not change
    // since. A list at its end stays at its end while its rows change their lengths.
    private bool IsAtTheEnd()
    {
        double screen = this.Along(size: this.viewport);
        double total = this.Along(size: this.extent);

        return !this.isCountChanged && total > screen && this.Along(vector: this.offset) >= total - screen - 0.5;
    }

    // The last position, with its bottom at the bottom of the screen.
    private (int Index, double Top) AnchorAtTheEnd(IReadOnlyList<object?> items, Size constraint, double screen)
    {
        int last = items.Count - 1;

        return (last, screen - this.MeasureFirst(items: items, index: last, constraint: constraint));
    }

    // The position that ScrollIntoView shows, at the place on the screen that needs the shortest scroll.
    private (int Index, double Top) AnchorToShow(IReadOnlyList<object?> items, Size constraint, double screen)
    {
        double length = this.MeasureFirst(items: items, index: this.indexToShow, constraint: constraint);
        double start = this.lengths.PositionOf(index: this.indexToShow) - this.Start;

        return (this.indexToShow, start - Distance(start: start, end: start + length, length: screen));
    }

    // Measures the row of a position before the layout of the rows, and keeps its length.
    private double MeasureFirst(IReadOnlyList<object?> items, int index, Size constraint)
    {
        foreach ((int position, Control container) in this.RealizedByIndex())
        {
            this.measuring[key: position] = container;
        }

        this.realized.Clear();

        return this.MeasureRow(items: items, index: index, constraint: constraint);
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
    // the first realized row, whose top was above the screen, stays.
    private (int Index, double Top) AnchorAfterScroll(double screen)
    {
        double distance = this.Start;

        // At the start of the list, the first row is at the top. A snap to the start of a row puts that row at the
        // top.
        if (distance <= 0.0 || this.SnapsToTheStartOfARow())
        {
            return this.AnchorAt(distance: distance);
        }

        int index =
            this.StartsOnTheScreen(index: this.anchorIndex, distance: distance, screen: screen)
                ? this.anchorIndex
                : this.FirstRealizedIndex;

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

    // True when the scroll viewer moves each scroll in the direction of the list to the start of a row.
    private bool SnapsToTheStartOfARow() =>
        this.FindAncestorOfType<ScrollContentPresenter>() is { } presenter
        && (this.IsVertical
            ? presenter.VerticalSnapPointsType != SnapPointsType.None
              && presenter.VerticalSnapPointsAlignment == SnapPointsAlignment.Near
            : presenter.HorizontalSnapPointsType != SnapPointsType.None
              && presenter.HorizontalSnapPointsAlignment == SnapPointsAlignment.Near);

    // Sets the offset from the panel, and lays out the rows from there.
    private bool ScrollTo(double along, double across)
    {
        double total = this.Along(size: this.extent);
        double screen = this.Along(size: this.viewport);

        Vector newOffset =
            this.Vector(
                along: Math.Max(val1: 0.0, val2: Math.Min(val1: along, val2: total - screen)),
                across: Math.Max(
                    val1: 0.0,
                    val2: Math.Min(
                        val1: across,
                        val2: this.Across(size: this.extent) - this.Across(size: this.viewport))));

        if (newOffset == this.offset)
        {
            return false;
        }

        this.offset = newOffset;
        this.isOffsetFromOutside = true;
        this.InvalidateMeasure();
        this.RaiseScroll();

        return true;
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
        this.RaiseScroll();
    }

    private void RaiseScroll()
    {
        this.isRaisingScroll = true;

        try
        {
            this.Scrollable.RaiseScrollInvalidated(e: EventArgs.Empty);
        }
        finally
        {
            this.isRaisingScroll = false;
        }
    }

    // The positions changed. The snap points of the direction of the list changed with them.
    private void ChangeSnapPoints()
    {
        if (this.IsVertical)
        {
            this.areVerticalSnapPointsChanged = true;
        }
        else
        {
            this.areHorizontalSnapPointsChanged = true;
        }
    }

    private void RaiseSnapPointsChanged()
    {
        if (this.areHorizontalSnapPointsChanged)
        {
            this.areHorizontalSnapPointsChanged = false;
            this.horizontalSnapPointsChanged?.Invoke(sender: this, e: new RoutedEventArgs());
        }

        if (this.areVerticalSnapPointsChanged)
        {
            this.areVerticalSnapPointsChanged = false;
            this.verticalSnapPointsChanged?.Invoke(sender: this, e: new RoutedEventArgs());
        }
    }

    private IEnumerable<(int Index, Control Container)> RealizedByIndex()
    {
        for (int slot = 0; slot < this.realized.Count; slot++)
        {
            if (this.realized[index: slot] is { } container)
            {
                yield return (this.firstRealized + slot, container);
            }
        }
    }

    private Control ContainerFor(IReadOnlyList<object?> items, int index)
    {
        if (index == this.focusedIndex && this.focused is { } container)
        {
            this.focused = null;
            this.focusedIndex = -1;

            return container;
        }

        object? item = items[index: index];
        ItemContainerGenerator generator = this.Generator;

        if (!generator.NeedsContainer(item: item, index: index, recycleKey: out object? recycleKey))
        {
            return this.ItemAsItsOwnContainer(item: item, index: index);
        }

        if (recycleKey is not null
            && this.recyclePool.TryGetValue(key: recycleKey, value: out Stack<Control>? pool)
            && pool.Count > 0)
        {
            Control recycled = pool.Pop();
            recycled.SetCurrentValue(property: IsVisibleProperty, value: true);
            generator.PrepareItemContainer(container: recycled, item: item, index: index);
            this.AddInternalChild(control: recycled);
            generator.ItemContainerPrepared(container: recycled, item: item, index: index);

            return recycled;
        }

        Control created = generator.CreateContainer(item: item, index: index, recycleKey: recycleKey);
        created.SetValue(property: RecycleKeyProperty, value: recycleKey);
        generator.PrepareItemContainer(container: created, item: item, index: index);
        this.AddInternalChild(control: created);
        generator.ItemContainerPrepared(container: created, item: item, index: index);

        return created;
    }

    private Control ItemAsItsOwnContainer(object? item, int index)
    {
        if (item is not Control control)
        {
            throw new InvalidOperationException(message: "An item with no container must be a control.");
        }

        // The panel removes the control when its position changes, and a different panel can have had it before.
        // RecycleKeyProperty has its value then too, thus that value does not show that the control is here.
        if (!this.IsChild(control: control))
        {
            ItemContainerGenerator generator = this.Generator;

            generator.PrepareItemContainer(container: control, item: control, index: index);
            this.AddInternalChild(control: control);
            control.SetValue(property: RecycleKeyProperty, value: ItemIsItsOwnContainer);
            generator.ItemContainerPrepared(container: control, item: item, index: index);
        }

        control.SetCurrentValue(property: IsVisibleProperty, value: true);

        return control;
    }

    private bool IsChild(Control control) => ReferenceEquals(objA: control.GetVisualParent(), objB: this);

    // A container whose row leaves the screen.
    private void Recycle(Control container, int index)
    {
        this.departed.Add(item: index);
        this.ForgetAnchorOfThePage(container: container);

        object? recycleKey = container.GetValue(property: RecycleKeyProperty);

        if (recycleKey is null)
        {
            this.Generator.ClearItemContainer(container: container);
            this.RemoveInternalChild(child: container);
        }
        else if (recycleKey == ItemIsItsOwnContainer)
        {
            container.SetCurrentValue(property: IsVisibleProperty, value: false);
        }
        else if (this.ItemsControl is { } itemsControl
                 && ReferenceEquals(
                     objA: KeyboardNavigation.GetTabOnceActiveElement(element: itemsControl),
                     objB: container))
        {
            this.focused = container;
            this.focusedIndex = index;
        }
        else
        {
            this.ToPool(container: container, recycleKey: recycleKey);
        }
    }

    // A container whose item left the list.
    private void RecycleRemoved(Control container)
    {
        this.ForgetAnchorOfThePage(container: container);

        object? recycleKey = container.GetValue(property: RecycleKeyProperty);

        if (recycleKey is null)
        {
            this.Generator.ClearItemContainer(container: container);
            this.RemoveInternalChild(child: container);
        }
        else if (recycleKey == ItemIsItsOwnContainer)
        {
            this.RemoveInternalChild(child: container);
        }
        else
        {
            this.ToPool(container: container, recycleKey: recycleKey);
        }
    }

    private void ToPool(Control container, object recycleKey)
    {
        this.Generator.ClearItemContainer(container: container);

        if (!this.recyclePool.TryGetValue(key: recycleKey, value: out Stack<Control>? pool))
        {
            pool = new Stack<Control>();
            this.recyclePool[key: recycleKey] = pool;
        }

        pool.Push(item: container);
        container.SetCurrentValue(property: IsVisibleProperty, value: false);
        this.RemoveInternalChild(child: container);
    }

    private void RecycleAll()
    {
        foreach (Control container in this.realized.OfType<Control>())
        {
            this.RecycleRemoved(container: container);
        }

        this.realized.Clear();
        this.RecycleFocused();
    }

    // The panel keeps the container off the screen only while the container is the active element of the items control.
    private void OnItemsControlPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == KeyboardNavigation.TabOnceActiveElementProperty
            && this.focused is { } container
            && ReferenceEquals(objA: change.OldValue, objB: container))
        {
            this.RecycleFocused();
        }
    }

    private void RecycleFocused()
    {
        if (this.focused is { } container)
        {
            this.RecycleRemoved(container: container);
        }

        this.focused = null;
        this.focusedIndex = -1;
    }

    private void Insert(int index, int count)
    {
        this.isCountChanged = true;
        this.lengths.Insert(index: index, count: count);
        this.ChangeSnapPoints();

        if (this.anchorIndex >= index)
        {
            this.anchorIndex += count;
        }

        if (this.focused is { } container && this.focusedIndex >= index)
        {
            this.MoveIndex(container: container, oldIndex: this.focusedIndex, newIndex: this.focusedIndex + count);
            this.focusedIndex += count;
        }

        if (this.realized.Count == 0 || index > this.LastRealizedIndex)
        {
            return;
        }

        if (index <= this.firstRealized)
        {
            this.MoveRealized(from: 0, by: count, firstBefore: this.firstRealized);
            this.firstRealized += count;

            return;
        }

        // The new positions are in the range. They get empty slots, which the next measure fills.
        int slot = index - this.firstRealized;
        this.MoveRealized(from: slot, by: count, firstBefore: this.firstRealized);
        this.realized.InsertRange(index: slot, collection: Enumerable.Repeat<Control?>(element: null, count: count));
    }

    private void Remove(int index, int count)
    {
        this.isCountChanged = true;
        this.lengths.Remove(index: index, count: count);
        this.ChangeSnapPoints();

        if (this.anchorIndex >= index + count)
        {
            this.anchorIndex -= count;
        }
        else if (this.anchorIndex >= index)
        {
            this.anchorIndex = index;
        }

        if (this.focused is { } container)
        {
            if (this.focusedIndex >= index + count)
            {
                this.MoveIndex(container: container, oldIndex: this.focusedIndex, newIndex: this.focusedIndex - count);
                this.focusedIndex -= count;
            }
            else if (this.focusedIndex >= index)
            {
                this.RecycleFocused();
            }
        }

        if (this.realized.Count == 0 || index > this.LastRealizedIndex)
        {
            return;
        }

        int from = Math.Max(val1: index, val2: this.firstRealized);
        int to = Math.Min(val1: index + count, val2: this.LastRealizedIndex + 1);

        for (int position = from; position < to; position++)
        {
            if (this.realized[index: position - this.firstRealized] is { } removed)
            {
                this.RecycleRemoved(container: removed);
            }
        }

        if (to > from)
        {
            this.realized.RemoveRange(index: from - this.firstRealized, count: to - from);
        }

        // The slots now have no removed container. The first position of the range changes before the containers after
        // the removed positions get their new positions. Thus, a slot gives the new position of its container.
        int firstAfter = Math.Max(val1: 0, val2: from - this.firstRealized);

        this.firstRealized =
            this.firstRealized >= index + count
                ? this.firstRealized - count
                : Math.Min(val1: this.firstRealized, val2: index);

        this.MoveRealized(from: firstAfter, by: -count, firstBefore: this.firstRealized + count);
    }

    private void Replace(int index, int count)
    {
        this.ChangeSnapPoints();

        for (int position = index; position < index + count; position++)
        {
            // A new item has a length that the panel did not measure.
            this.lengths.Forget(index: position);

            if (position >= this.firstRealized && position <= this.LastRealizedIndex)
            {
                int slot = position - this.firstRealized;

                if (this.realized[index: slot] is { } replaced)
                {
                    this.RecycleRemoved(container: replaced);
                    this.realized[index: slot] = null;
                }
            }

            if (position == this.focusedIndex)
            {
                this.RecycleFocused();
            }
        }
    }

    private void Reset(int count)
    {
        this.isCountChanged = true;
        this.RecycleAll();
        this.lengths.Reset(count: count);
        this.ChangeSnapPoints();

        if (this.anchorIndex >= count)
        {
            this.anchorIndex = -1;
        }
    }

    // Gives each realized container from a slot on its new position. The first slot had the given position before.
    private void MoveRealized(int from, int by, int firstBefore)
    {
        for (int slot = from; slot < this.realized.Count; slot++)
        {
            if (this.realized[index: slot] is { } container)
            {
                int oldIndex = firstBefore + slot;
                this.MoveIndex(container: container, oldIndex: oldIndex, newIndex: oldIndex + by);
            }
        }
    }

    private void MoveIndex(Control container, int oldIndex, int newIndex) =>
        this.ItemContainerGenerator?.ItemContainerIndexChanged(
            container: container,
            oldIndex: oldIndex,
            newIndex: newIndex);

    private double Along(Size size) => this.IsVertical ? size.Height : size.Width;

    private double Across(Size size) => this.IsVertical ? size.Width : size.Height;

    private double Along(Vector vector) => this.IsVertical ? vector.Y : vector.X;

    private double Across(Vector vector) => this.IsVertical ? vector.X : vector.Y;

    private Size Size(double along, double across) =>
        this.IsVertical ? new Size(width: across, height: along) : new Size(width: along, height: across);

    private Vector Vector(double along, double across) =>
        this.IsVertical ? new Vector(x: across, y: along) : new Vector(x: along, y: across);
}
