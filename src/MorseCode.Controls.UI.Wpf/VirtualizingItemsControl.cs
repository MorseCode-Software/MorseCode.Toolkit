using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using JetBrains.Annotations;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI.Wpf;

/// <summary>
///     An items control for a long list whose rows are heavy to build. It tells the
///     view model which positions WPF shows, and the view model gives back the rows for
///     only those positions.
/// </summary>
/// <remarks>
///     <para>
///         Set <see cref="Source" /> to the one object that the view model gives. The control has a
///         position for each item that the source counts. Thus, the scroll bar and the size of the
///         scroll area work as on any items control. WPF makes containers for the positions that
///         show. The control reports those positions to the source, and with them a larger range that
///         it wants rows for. A position that the rows of the source do not cover shows
///         <see cref="PlaceholderTemplate" />.
///     </para>
///     <para>
///         The larger range has one screen of positions on each side of the positions that show,
///         and not fewer than 10. Thus, a scroll by one screen finds its rows. No property sets
///         that number.
///     </para>
///     <para>
///         In the view model, make the source with <c>CreateVirtualItemsSource</c>.
///     </para>
///     <para>
///         To scroll, the view model makes a request in the source. The control scrolls there when
///         it can. It reports the request back when the row of the position is on the screen. Thus,
///         a request made before the control is bound or laid out is not lost. A scroll of the user,
///         or a call of <see cref="ScrollIntoView" />, ends the wait of a request. The control does
///         not report that request.
///     </para>
///     <para>
///         Do not set <see cref="ItemsControl.ItemsSource" />. The control sets it.
///     </para>
///     <para>
///         The default panel is <see cref="VirtualizingRowPanel" />. With it, rows of different
///         heights stay where they show. A different virtualizing panel also works. With the
///         <see cref="VirtualizingStackPanel" /> of WPF, the rows on the screen can move when rows
///         take the place of placeholders.
///     </para>
///     <para>
///         When the rows change, the control keeps the container of each position and gives it
///         the new row. A row view gets the new row as its data context. Thus, a row template must
///         read each value from its data context, as a binding does.
///     </para>
///     <para>
///         The control keeps the view of a row that leaves the screen. It gives the view to the next
///         row that comes on the screen. <see cref="RecyclesRowViews" /> stops this.
///     </para>
///     <para>
///         In the default style, the scroll viewer of the control is a tab stop. Thus, the Tab key
///         stops on the list, and the keys of the scroll viewer then scroll the list. To remove the
///         list from the tab order, set <see cref="Control.IsTabStop" /> to <see langword="false" />.
///     </para>
/// </remarks>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of ItemsControl does not say what this control reports.
public class VirtualizingItemsControl : ItemsControl, IVirtualListView
{
    /// <summary>
    ///     Defines the <see cref="Source" /> property.
    /// </summary>
    public static readonly DependencyProperty SourceProperty =
        DependencyProperty.Register(
            name: nameof(Source),
            propertyType: typeof(IVirtualItemsSource),
            ownerType: typeof(VirtualizingItemsControl),
            typeMetadata: new FrameworkPropertyMetadata(
                defaultValue: null,
                propertyChangedCallback: static (target, args) =>
                {
                    if (target is VirtualizingItemsControl list)
                    {
                        list.controller.AttachSource(newSource: args.NewValue as IVirtualItemsSource);
                    }
                }));

    /// <summary>
    ///     Defines the <see cref="PlaceholderTemplate" /> property.
    /// </summary>
    public static readonly DependencyProperty PlaceholderTemplateProperty =
        DependencyProperty.Register(
            name: nameof(PlaceholderTemplate),
            propertyType: typeof(DataTemplate),
            ownerType: typeof(VirtualizingItemsControl),
            typeMetadata: new FrameworkPropertyMetadata(defaultValue: null));

    /// <summary>
    ///     Defines the <see cref="RecyclesRowViews" /> property.
    /// </summary>
    public static readonly DependencyProperty RecyclesRowViewsProperty =
        DependencyProperty.Register(
            name: nameof(RecyclesRowViews),
            propertyType: typeof(bool),
            ownerType: typeof(VirtualizingItemsControl),
            typeMetadata: new FrameworkPropertyMetadata(
                defaultValue: true,
                propertyChangedCallback: static (target, _) =>
                {
                    if (target is VirtualizingItemsControl list)
                    {
                        list.SetVirtualizationMode();
                    }
                }));

    // A list that is nearer to the end of its scroll area than this part of its screen is at the end. The offset and
    // the length of the area are sums of heights, thus they have small errors. A panel of WPF can count them in
    // positions.
    private const double EndTolerance = 0.005;

    // WPF puts a container on whole pixels. Thus, a row at an end of the screen can be off it by less than this.
    private const double ScreenTolerance = 1.0;

    // WPF refuses an event for more than one position.
    private readonly VirtualItemList items = new(hasEventForEachPosition: true);

    // Follows the source, decides when to scroll, and reports the positions that show.
    private readonly VirtualListController controller;

    // The panel that the control found last.
    private Panel? panel;

    // True from a change of a container until the layout after it is done. That layout can move the offset.
    private bool areContainersChanging;

    // True while the control scrolls.
    private bool isOwnScroll;

    // The last scroll of the page around the control: for which request and position, and the offset of the page after
    // it. It is null before the first one, and after a call of ScrollIntoView.
    private (Maybe<ScrollRequest> Request, int Position, Vector PageOffset)? pageScroll;

    static VirtualizingItemsControl() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            forType: typeof(VirtualizingItemsControl),
            typeMetadata: new FrameworkPropertyMetadata(defaultValue: typeof(VirtualizingItemsControl)));

    /// <summary>
    ///     Initializes a new instance of the <see cref="VirtualizingItemsControl" /> class.
    /// </summary>
    // ReSharper disable once InheritdocConsiderUsage - The constructor of ItemsControl does not say what this one sets.
    public VirtualizingItemsControl()
        : this(bufferFor: VirtualListController.UsualBuffer)
    {
    }

    // A test gives its own number of positions on each side. An app cannot.
    internal VirtualizingItemsControl(Func<int, int> bufferFor)
    {
        this.controller = new VirtualListController(view: this, items: this.items, bufferFor: bufferFor);
        this.SetCurrentValue(dp: ItemsSourceProperty, value: this.items);
        this.SetVirtualizationMode();

        this.LayoutUpdated += (_, _) => this.FollowLayout();

        this.AddHandler(
            routedEvent: ScrollViewer.ScrollChangedEvent,
            handler: new ScrollChangedEventHandler(this.OnScrollChanged));

        // Loaded and Unloaded come later than the change of the tree. An event of the source comes with the change.
        PresentationSource.AddSourceChangedHandler(element: this, handler: this.OnSourceChanged);
    }

    /// <summary>
    ///     Gets or sets the object that the view model gives to the control: the count, the rows, the
    ///     range that shows, and the scroll request.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The control reads the rows, with their count, and the scroll request from the source, and
    ///         reports the range that shows and the request that it scrolled for. Make the source with
    ///         <c>CreateVirtualItemsSource</c>. A change of this property detaches the control from the
    ///         old source and attaches it to the new one.
    ///     </para>
    ///     <para>
    ///         A source serves one control at a time. Thus, give each control a source of its own,
    ///         also when two controls show the same list.
    ///     </para>
    ///     <para>
    ///         The control follows the source only while it is in a window. Thus, a view model that
    ///         outlives its view does not keep the view alive. The control reads the source again when
    ///         it returns to a window.
    ///     </para>
    /// </remarks>
    public IVirtualItemsSource? Source
    {
        get => this.GetValue(dp: SourceProperty) as IVirtualItemsSource;
        set => this.SetValue(dp: SourceProperty, value: value);
    }

    /// <summary>
    ///     Gets or sets the template for a position that the rows of the source do
    ///     not cover.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The data context of the template is the control's own placeholder, which
    ///         has no data. Give the template the height of a row.
    ///     </para>
    ///     <para>
    ///         With no template, a placeholder is an empty line of text. Its width is
    ///         the size of its font. A change of this property gives the new template
    ///         to each placeholder on the screen.
    ///     </para>
    /// </remarks>
    public DataTemplate? PlaceholderTemplate
    {
        get => this.GetValue(dp: PlaceholderTemplateProperty) as DataTemplate;
        set => this.SetValue(dp: PlaceholderTemplateProperty, value: value);
    }

    /// <summary>
    ///     Gets or sets a value that says if the control keeps the view of a row that leaves the
    ///     screen. The control gives a kept view to the next row that comes on the screen. The default
    ///     is <see langword="true" />.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A view that the control gives to a row is not new. It gets the row as its data
    ///         context. It keeps each state that is not bound: a selection in a text box, a scroll
    ///         position, an animation that continues. Set this property to
    ///         <see langword="false" /> when a row view has such state and a row must not show the
    ///         state of a different row. A scroll then builds a view for each row that comes on the
    ///         screen.
    ///     </para>
    ///     <para>
    ///         This property sets <see cref="VirtualizingPanel.VirtualizationModeProperty" /> of the
    ///         control. Do not set that property.
    ///     </para>
    ///     <para>
    ///         With a panel of WPF, such as <see cref="VirtualizingStackPanel" />, set this property before
    ///         the list shows. The panel throws an <see cref="InvalidOperationException" /> when the value
    ///         changes later.
    ///     </para>
    /// </remarks>
    public bool RecyclesRowViews
    {
        get => this.GetValue(dp: RecyclesRowViewsProperty) is true;
        set => this.SetValue(dp: RecyclesRowViewsProperty, value: value);
    }

    // The positions that show, and the positions that the control wants rows for. A test reads them.
    internal ReportedRange ReportedRange => this.controller.ReportedRange;

    bool IVirtualListView.IsInTree => PresentationSource.FromVisual(visual: this) is not null;

    // The panel does not scroll while it is not visible, and a scroll then does nothing and says nothing.
    bool IVirtualListView.CanScroll => this.IsVisible && this.FindPanel() is not null;

    bool IVirtualListView.IsContainerLayoutPending =>
        this.FindPanel() is { IsMeasureValid: false } or { IsArrangeValid: false };

    // The VirtualizingRowPanel knows the positions that it shows. A different panel knows them after its layout.
    bool IVirtualListView.IsRangePending =>
        this.FindPanel() is { IsMeasureValid: false } or { IsArrangeValid: false }
        && this.panel is not VirtualizingRowPanel;

    bool IVirtualListView.IsAtTheEnd
    {
        get
        {
            // The panel has a new offset before the scroll viewer has it.
            (double offset, double viewport, double extent) =
                this.FindPanel() is IScrollInfo { ScrollOwner: not null } info
                    ? this.IsFromLeftToRight
                        ? (info.HorizontalOffset, info.ViewportWidth, info.ExtentWidth)
                        : (info.VerticalOffset, info.ViewportHeight, info.ExtentHeight)
                    : this.ScrollerOfTheList() is { } scroller
                        ? this.IsFromLeftToRight
                            ? (scroller.HorizontalOffset, scroller.ViewportWidth, scroller.ExtentWidth)
                            : (scroller.VerticalOffset, scroller.ViewportHeight, scroller.ExtentHeight)
                        : default;

            return extent > viewport && offset + viewport > extent - viewport * EndTolerance;
        }
    }

    (int First, int Last) IVirtualListView.RangeOfTheContainers =>
        this.FindPanel() is VirtualizingRowPanel rowPanel ? rowPanel.ShownRange : this.RangeInTheTree();

    Maybe<Interval> IVirtualListView.Viewport =>
        this.FindPanel() is { } found
            ? Maybe<Interval>.Some(value: this.AlongTheList(rect: ViewportOf(visual: found)))
            : Maybe<Interval>.None;

    // The offsets of all scroll viewers around the control together. It changes when the user scrolls one of them.
    private Vector PageOffset
    {
        get
        {
            Vector sum = default;

            for (DependencyObject? element = VisualTreeHelper.GetParent(reference: this);
                 element is not null;
                 element = VisualTreeHelper.GetParent(reference: element))
            {
                if (element is ScrollViewer page)
                {
                    sum += new Vector(x: page.HorizontalOffset, y: page.VerticalOffset);
                }
            }

            return sum;
        }
    }

    // A panel that is not one of these is read as a list from top to bottom.
    private bool IsFromLeftToRight =>
        this.FindPanel() is VirtualizingRowPanel { Orientation: Orientation.Horizontal }
            or VirtualizingStackPanel { Orientation: Orientation.Horizontal }
            or StackPanel { Orientation: Orientation.Horizontal };

    /// <summary>
    ///     Scrolls the list so that the position shows, and scrolls again when the row of
    ///     the position comes. A list that does not show yet scrolls when it shows.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <remarks>
    ///     <para>
    ///         A scroll viewer around the control also scrolls when the position is not on its
    ///         screen.
    ///     </para>
    ///     <para>
    ///         The next call, the next request of the source, and a scroll of the user replace the
    ///         position. A call while a request of the source waits ends the wait of that request.
    ///         The control does not report it.
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     The call is not on the UI thread.
    /// </exception>
    public void ScrollIntoView(int index)
    {
        // WPF checks the thread only when the panel scrolls, which is after the change of the fields of the controller.
        this.VerifyAccess();
        this.pageScroll = null;
        this.controller.ScrollIntoView(index: index);
    }

    Maybe<Interval> IVirtualListView.PlaceOf(int position) =>
        this.ContainerAt(position: position) is { } container
            ? Maybe<Interval>.Some(value: this.PlaceInThePanel(container: container))
            : Maybe<Interval>.None;

    bool IVirtualListView.HasContainer(int position) => this.ContainerAt(position: position) is not null;

    // The children of the panel are its containers. The list is complete before the caller shows an item, because that
    // can change the containers.
    IEnumerable<int> IVirtualListView.PositionsWithAContainer() =>
        [.. this.PositionsOfTheContainers().OrderBy(keySelector: static position => position)];

    bool IVirtualListView.IsOnTheScreen(int position)
    {
        if (this.ContainerAt(position: position) is not { } container)
        {
            return false;
        }

        // With no scroll viewer in the control, there is no screen to compare the container with.
        if (this.ScrollerOfTheList() is null || this.AncestorOfThePanel<ScrollContentPresenter>() is not { } screen)
        {
            return true;
        }

        Interval place =
            this.AlongTheList(
                rect: container.TransformToAncestor(ancestor: screen)
                    .TransformBounds(rect: new Rect(size: container.RenderSize)));

        double longest = this.AlongTheList(rect: new Rect(size: screen.RenderSize)).Length;

        return place.SharedWith(other: new Interval(Start: 0.0, Length: longest))
               >= Math.Min(val1: place.Length, val2: longest) - ScreenTolerance;
    }

    // The panels of WPF and VirtualizingRowPanel put no row before their start.
    bool IVirtualListView.IsBeforeThePanel(int position) => false;

    // WPF gives the container of the position to the new item, and prepares it again.
    bool IVirtualListView.Show(ItemChange itemChange)
    {
        bool hasContainer = this.ContainerAt(position: itemChange.Index) is not null;

        if (hasContainer)
        {
            this.areContainersChanging = true;
            this.items.Replace(change: itemChange);
        }

        return hasContainer;
    }

    void IVirtualListView.ScrollTo(int position)
    {
        if (!this.IsVisible || position < 0 || position >= this.items.Count)
        {
            return;
        }

        this.isOwnScroll = true;

        try
        {
            if (this.FindPanel() is VirtualizingPanel virtualizing)
            {
                virtualizing.BringIndexIntoViewPublic(index: position);
            }
            else
            {
                (this.ContainerAt(position: position) as FrameworkElement)?.BringIntoView();
            }

            // The scroll viewer reports a scroll of a panel of WPF with the layout.
            this.UpdateLayout();

            // The control keeps a list at its end with no wish of the app. The page around the list stays then.
            if (!this.controller.IsKeepingTheEnd)
            {
                this.ShowOnThePage(position: position);
            }
        }
        finally
        {
            this.isOwnScroll = false;
        }
    }

    // The default panel scrolls only the list. A panel of WPF also asks the parents of the list to show the position,
    // and this does the same. The control scrolls again when the row of the position comes. When the user scrolled the
    // page in between, the page stays there, as the list does after a scroll of the user.
    private void ShowOnThePage(int position)
    {
        if (this.pageScroll is { } last
            && last.Position == position
            && last.Request.Equals(other: this.controller.ScrollRequest)
            && last.PageOffset != this.PageOffset)
        {
            return;
        }

        // The control asks, and not the container. The list has the row in its place already, and a request of the
        // container would also scroll the list.
        if (this.ContainerAt(position: position) is UIElement container && this.IsAncestorOf(descendant: container))
        {
            Rect place =
                container.TransformToAncestor(ancestor: this)
                    .TransformBounds(rect: new Rect(size: container.RenderSize));

            place.Intersect(rect: new Rect(size: this.RenderSize));

            if (!place.IsEmpty)
            {
                this.BringIntoView(targetRectangle: place);
            }
        }

        // A scroll viewer has its new offset only after the layout.
        this.UpdateLayout();
        this.pageScroll = (Request: this.controller.ScrollRequest, Position: position, this.PageOffset);
    }

    void IVirtualListView.InvalidatePanel() => this.FindPanel()?.InvalidateMeasure();

    void IVirtualListView.Post(Action action) => this.Post(action: action);

    // The panel calls this when its offset changed in the direction of the list, and the panel or this control did not
    // change it. The scroll viewer reports a scroll only after the layout, and that layout can change the scroll area.
    internal void FollowScroll() => this.controller.FollowScrollOfTheUser();

    /// <inheritdoc />
    protected override void OnItemsSourceChanged(IEnumerable oldValue, IEnumerable newValue)
    {
        base.OnItemsSourceChanged(oldValue: oldValue, newValue: newValue);

        if (!ReferenceEquals(objA: newValue, objB: this.items))
        {
            throw new InvalidOperationException(
                message: "VirtualizingItemsControl sets ItemsSource itself. Set Source instead.");
        }
    }

    // Each position keeps its container when its item changes. Thus, a row that is an element cannot be the container.
    /// <inheritdoc />
    protected override bool IsItemItsOwnContainerOverride(object item) => false;

    /// <inheritdoc />
    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        // The base gives a container the row template, and the container then drops the view from before. The
        // RowPresenter has that template.
        switch (element)
        {
            case ContentPresenter presenter:
                presenter.ContentTemplate = RowPresenter.Template;
                presenter.Content = item;

                break;
            case ContentControl control and not HeaderedContentControl:
                control.ContentTemplate = RowPresenter.Template;
                control.Content = item;

                break;
            default:
                base.PrepareContainerForItemOverride(element: element, item: item);

                break;
        }
    }

    /// <inheritdoc />
    protected override void ClearContainerForItemOverride(DependencyObject element, object item)
    {
        // With this content, WPF keeps the view in the container. A null would build a view for no content.
        switch (element)
        {
            case ContentPresenter presenter:
                presenter.Content = BindingOperations.DisconnectedSource;

                break;
            case ContentControl control and not HeaderedContentControl:
                control.Content = BindingOperations.DisconnectedSource;

                break;
            default:
                base.ClearContainerForItemOverride(element: element, item: item);

                break;
        }
    }

    // The part of a visual that the visuals above it do not clip, in the coordinates of the visual. A render transform
    // of a visual above the list is not used.
    private static Rect ViewportOf(Visual visual)
    {
        Rect shown;

        if (VisualTreeHelper.GetParent(reference: visual) is Visual parent)
        {
            shown = ViewportOf(visual: parent);

            if (!shown.IsEmpty)
            {
                shown.Offset(offsetVector: -VisualTreeHelper.GetOffset(reference: visual));
            }
        }
        else
        {
            shown = visual is UIElement root ? new Rect(size: root.RenderSize) : Rect.Empty;
        }

        if (visual is FrameworkElement element && LayoutInformation.GetLayoutClip(element: element) is { } clip)
        {
            shown.Intersect(rect: clip.Bounds);
        }

        return shown;
    }

    // BeginInvoke gives an exception of the action to the dispatcher. InvokeAsync keeps it in a task that no code
    // reads.
    private void Post(Action action) =>
        _ = this.Dispatcher.BeginInvoke(priority: DispatcherPriority.Normal, method: action);

    private void SetVirtualizationMode() =>
        VirtualizingPanel.SetVirtualizationMode(
            element: this,
            value: this.RecyclesRowViews ? VirtualizationMode.Recycling : VirtualizationMode.Standard);

    private void OnSourceChanged(object sender, SourceChangedEventArgs e)
    {
        if (e.NewSource is null)
        {
            this.controller.LeaveTree();
        }
        else
        {
            this.controller.EnterTree();
        }
    }

    // WPF raises this event for each layout of the thread, also while the control is not in a window. A list that does
    // not show has nothing to report, and it cannot scroll. A layout follows when it shows again.
    private void FollowLayout()
    {
        if (!this.IsVisible)
        {
            return;
        }

        this.controller.FollowLayout();

        // The scroll viewer can report the scroll of this layout after this event.
        if (this.areContainersChanging)
        {
            this.Post(action: () => this.areContainersChanging = false);
        }
    }

    // A panel of WPF moves the offset in a layout when containers change, and when the screen changes. The control
    // moves it when it scrolls. Each other move is a scroll of the user. A VirtualizingRowPanel calls FollowScroll.
    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        bool isScroll =
            this.IsFromLeftToRight
                ? Math.Abs(value: e.HorizontalChange) > 0.0 && Math.Abs(value: e.ViewportWidthChange) <= 0.0
                : Math.Abs(value: e.VerticalChange) > 0.0 && Math.Abs(value: e.ViewportHeightChange) <= 0.0;

        if (isScroll
            && !this.isOwnScroll
            && !this.areContainersChanging
            && this.FindPanel() is not VirtualizingRowPanel
            && ReferenceEquals(objA: e.OriginalSource, objB: this.ScrollerOfTheList()))
        {
            this.controller.FollowScrollOfTheUser();
        }
    }

    private UIElement? ContainerAt(int position) =>
        this.ItemContainerGenerator.ContainerFromIndex(index: position) as UIElement;

    private IEnumerable<int> PositionsOfTheContainers() =>
        (this.FindPanel()?.Children.Cast<UIElement>() ?? [])
        .Select(selector: container => this.ItemContainerGenerator.IndexFromContainer(container: container))
        .Where(predicate: static position => position >= 0);

    // The positions of the containers of a different panel. A virtualizing panel of WPF also keeps the container that
    // has the focus, and that one can be far from the screen. Thus, for such a panel this counts only the containers on
    // the screen. A panel that does not virtualize wants a row for each position.
    private (int First, int Last) RangeInTheTree()
    {
        if (this.FindPanel() is not { } found)
        {
            return (0, -1);
        }

        Interval screen = this.AlongTheList(rect: new Rect(size: found.RenderSize));

        return this.PositionsOfTheContainers()
            .Where(
                predicate: position =>
                    found is not VirtualizingPanel
                    || (this.ContainerAt(position: position) is { } container
                        && this.PlaceInThePanel(container: container).SharedWith(other: screen) > 0))
            .Aggregate(
                seed: (First: int.MaxValue, Last: -1),
                func: static (range, position) =>
                    (Math.Min(val1: range.First, val2: position), Math.Max(val1: range.Last, val2: position)));
    }

    private Interval PlaceInThePanel(UIElement container) =>
        this.AlongTheList(
            rect: new Rect(
                location: default(Point) + VisualTreeHelper.GetOffset(reference: container),
                size: container.RenderSize));

    private Interval AlongTheList(Rect rect) =>
        rect.IsEmpty
            ? default
            : this.IsFromLeftToRight
                ? new Interval(Start: rect.X, Length: rect.Width)
                : new Interval(Start: rect.Y, Length: rect.Height);

    // The scroll viewer inside the control that scrolls the panel. A scroll viewer above the control does not count,
    // because the end of its area is not always the end of the list.
    private ScrollViewer? ScrollerOfTheList() => this.AncestorOfThePanel<ScrollViewer>();

    private T? AncestorOfThePanel<T>()
        where T : class
    {
        DependencyObject? element = this.FindPanel();

        while (element is not null && !ReferenceEquals(objA: element, objB: this))
        {
            if (element is T found)
            {
                return found;
            }

            element = VisualTreeHelper.GetParent(reference: element);
        }

        return null;
    }

    // WPF does not give the panel of an items control. The control looks for it again when the template or ItemsPanel
    // changed.
    private Panel? FindPanel()
    {
        if (this.panel is not null
            && this.IsAncestorOf(descendant: this.panel)
            && this.IsPanelOfTheList(found: this.panel))
        {
            return this.panel;
        }

        Queue<DependencyObject> elements = new(collection: [this]);
        this.panel = null;

        while (this.panel is null && elements.Count > 0)
        {
            DependencyObject element = elements.Dequeue();

            if (element is Panel found && this.IsPanelOfTheList(found: found))
            {
                this.panel = found;
            }
            else
            {
                for (int child = 0; child < VisualTreeHelper.GetChildrenCount(reference: element); child++)
                {
                    elements.Enqueue(item: VisualTreeHelper.GetChild(reference: element, childIndex: child));
                }
            }
        }

        return this.panel;
    }

    private bool IsPanelOfTheList(Panel found) =>
        found.IsItemsHost && ReferenceEquals(objA: GetItemsOwner(element: found), objB: this);
}
