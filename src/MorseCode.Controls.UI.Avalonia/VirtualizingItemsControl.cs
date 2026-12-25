using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using JetBrains.Annotations;
using MorseCode.Controls.ViewModels;
using SodaFlow.Functional;

namespace MorseCode.Controls.UI.Avalonia;

/// <summary>
///     An items control for a long list whose rows are heavy to build. It tells the
///     view model which positions Avalonia shows, and the view model gives back the
///     rows for only those positions.
/// </summary>
/// <remarks>
///     <para>
///         Set <see cref="Source" /> to the one object that the view model gives. The control has a
///         position for each item that the source counts. Thus, the scroll bar, the size of the
///         scroll area, and <see cref="ScrollIntoView(int)" /> work as on any items
///         control. Avalonia makes containers for the positions that show. The control reports
///         those positions to the source, and with them a larger range that it wants rows for. A
///         position that the rows of the source do not cover shows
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
///         or a call of <see cref="ScrollIntoView(int)" />, ends the wait of a request. The control
///         does not report that request.
///     </para>
///     <para>
///         Do not set <see cref="ItemsControl.ItemsSource" />. The control sets it.
///     </para>
///     <para>
///         The default panel is <see cref="VirtualizingRowPanel" />. With it, rows of different
///         heights stay where they show. A different virtualizing panel also works. With the
///         <see cref="VirtualizingStackPanel" /> of Avalonia, the rows on the screen can move when
///         rows of different heights come. With such a panel, a placeholder must be about as high
///         as a row. Otherwise, the view model builds rows that the user cannot see.
///     </para>
///     <para>
///         When the rows change, the control keeps the container of each position and gives it
///         the new row. A row template that uses its view again, as each XAML template does, gets
///         the new row only as the data context of that view. Thus, such a view must read each
///         value from its data context, as a binding does. The control raises
///         <see cref="ItemsControl.ContainerPrepared" /> when Avalonia makes a container for a
///         position, and not when the row of the position changes.
///     </para>
///     <para>
///         For a row template that uses its view again, the control keeps the view of a row that
///         leaves the screen. It gives the view to the next row that comes on the screen.
///         <see cref="RecyclesRowViews" /> stops this.
///     </para>
///     <para>
///         The control uses the style of <see cref="ListBox" />. Thus, a style in the application
///         that selects <c>ListBox</c> also applies to this control.
///     </para>
/// </remarks>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of ItemsControl does not say what this control reports.
public class VirtualizingItemsControl : ItemsControl
{
    /// <summary>
    ///     Defines the <see cref="Source" /> property.
    /// </summary>
    public static readonly StyledProperty<IVirtualItemsSource?> SourceProperty =
        AvaloniaProperty.Register<VirtualizingItemsControl, IVirtualItemsSource?>(name: nameof(Source));

    // The source feeds these two properties, and the tests of the control read them.
    internal static readonly StyledProperty<VirtualRows> RowsProperty =
        AvaloniaProperty.Register<VirtualizingItemsControl, VirtualRows>(
            name: nameof(Rows),
            defaultValue: VirtualRows.Empty);

    internal static readonly StyledProperty<Maybe<ScrollRequest>> ScrollRequestProperty =
        AvaloniaProperty.Register<VirtualizingItemsControl, Maybe<ScrollRequest>>(
            name: nameof(ScrollRequest),
            defaultValue: Maybe<ScrollRequest>.None);

    /// <summary>
    ///     Defines the <see cref="PlaceholderTemplate" /> property.
    /// </summary>
    public static readonly StyledProperty<IDataTemplate?> PlaceholderTemplateProperty =
        AvaloniaProperty.Register<VirtualizingItemsControl, IDataTemplate?>(name: nameof(PlaceholderTemplate));

    /// <summary>
    ///     Defines the <see cref="RecyclesRowViews" /> property.
    /// </summary>
    public static readonly StyledProperty<bool> RecyclesRowViewsProperty =
        AvaloniaProperty.Register<VirtualizingItemsControl, bool>(name: nameof(RecyclesRowViews), defaultValue: true);

    // The fewest positions on each side of the positions that show, for which the control wants rows.
    private const int SmallestBuffer = 10;

    // A list that is nearer to the end of its scroll area than this is at the end. The offset and the
    // length of the area are sums of heights, thus they have small errors.
    private const double EndTolerance = 1;

    // The most scrolls for a position that no scroll puts on the screen.
    private const int MostMissedScrolls = 3;

    // Avalonia puts a container on whole pixels. Thus, a row at an end of the screen can be off it by less than this.
    private const double ScreenTolerance = 1.0;

    private static readonly FuncTemplate<Panel?> DefaultPanel =
        new(func: static () => new VirtualizingRowPanel());

    // The placeholder when the app gives no template. Without this template, Avalonia shows the name of
    // the placeholder type.
    private static readonly FuncDataTemplate<RowPlaceholder> DefaultPlaceholderTemplate =
        new(build: static (_, _) => BuildDefaultPlaceholder(), supportsRecycling: true);

    private readonly VirtualItemList items = new();

    // Gives the number of positions on each side, from the number of positions that show.
    private readonly Func<int, int> bufferFor;

    // The row views that left a container, for the next row that comes on the screen. A view goes in
    // only when it leaves a container, and one comes out when a container gets a row. Thus, the
    // control keeps no more views than the panel has containers with no row view. It needs no limit.
    private readonly Stack<Control> rowViews = new();

    // The template that makes the template of each presenter in place of the row template, or null
    // when the control does not keep row views.
    private RowViewTemplate? rowViewTemplate;

    // True from a request to report until the dispatcher runs the report.
    private bool isReportPending;

    // True from a request to scroll until the dispatcher runs it.
    private bool isScrollPending;

    // True from the moment that the control is done with the request that it holds until the request or
    // the source changes. The control is done when it handled the request, and when a newer scroll ended
    // the wait of the request. In the second case, it stays done when the request gets only a new
    // position. The view model clears the request after it receives the report, and that can take a moment.
    private bool isRequestDone;

    // The number of the last request of the source. It stays when the request goes to none, because a
    // source by key gives the same request again when its key returns.
    private Maybe<long> lastRequestNumber = Maybe<long>.None;

    // The number of the last request at the last scroll of the user, or call of ScrollIntoView. A source
    // by key gives that request a new position with the same number when an edit moves its key, and a new
    // attempt when it refuses the report. Such a value is not a new request, and the control does not scroll
    // for it.
    private Maybe<long> leftRequestNumber = Maybe<long>.None;

    // The position of the last call of ScrollIntoView, if it must wait. It waits when it has a placeholder,
    // when its row is before the start of the panel, and when the list cannot scroll yet. The control
    // scrolls to it again as for a request, but it has nothing to report.
    private Maybe<int> positionToShow = Maybe<int>.None;

    // The position that the last scrolls did not put on the screen, and the number of those scrolls.
    private (int Position, int Count) missedScrolls;

    // True from rows that came to the screen while the list was at its end until the next scroll.
    private bool isEndPinned;

    // True when the last scroll of the user put the list at its end. Avalonia also moves the offset, for
    // example to the end of a scroll area that becomes shorter. Such a move does not count.
    private bool isLeftAtTheEnd;

    // The scroll viewer that the control watches for a scroll of the user.
    private ScrollViewer? scroller;

    // The extent and the viewport of that scroll viewer at the last layout.
    private Size extentAtLayout;
    private Size viewportAtLayout;

    // True from a change of a container until the next layout. That layout can move the offset.
    private bool areContainersChanging;

    // True while the control scrolls.
    private bool isOwnScroll;

    // The source that the control reads and reports to.
    private IVirtualItemsSource? source;

    // The template for DisplayMemberBinding, and the binding that it shows. The template is the same object
    // until the binding changes, so that the row views that it built stay usable.
    private IRecyclingDataTemplate? displayMemberTemplate;
#if !NET10_0_OR_GREATER
    private IBinding? displayMemberTemplateBinding;
#else
    private BindingBase? displayMemberTemplateBinding;
#endif

    // The handlers on the values of the source. They are set only while the control follows the source,
    // which is while it is in a visual tree. A handler is a reference from the source to the control, and
    // a view model can outlive its view. Thus, a control that left the tree holds none.
    private PropertyChangedEventHandler? onRowsChanged;
    private PropertyChangedEventHandler? onScrollRequestChanged;

    // The default panel of an items control does not virtualize. The default panel of this control puts each
    // row at the sum of the heights of the rows before it.
    static VirtualizingItemsControl() =>
        ItemsPanelProperty.OverrideDefaultValue<VirtualizingItemsControl>(defaultValue: DefaultPanel);

    /// <summary>
    ///     Initializes a new instance of the <see cref="VirtualizingItemsControl" /> class.
    /// </summary>
    // ReSharper disable once InheritdocConsiderUsage - The constructor of ItemsControl does not say what this one sets.
    public VirtualizingItemsControl()

        // A scroll shows no placeholder when its step is not longer than the positions on one side.
        // Thus, the control wants rows for one screen of positions on each side. A screen with few
        // rows, and an empty list, get the smallest number.
        : this(bufferFor: static shown => Math.Max(val1: SmallestBuffer, val2: shown))
    {
    }

    // A test gives its own number of positions on each side. An app cannot.
    internal VirtualizingItemsControl(Func<int, int> bufferFor)
    {
        this.bufferFor = bufferFor;
        this.ItemsSource = this.items;
        this.ContainerPrepared += (_, _) => this.OnContainerChange();
        this.ContainerClearing += (_, _) => this.OnContainerChange();

        // The amount of a row that shows changes with each scroll and with each change of a size, and no
        // container changes then. A layout is the one event that each of those has.
        this.LayoutUpdated += (_, _) =>
        {
            this.WatchScroller();
            this.RequestReport();
            this.RequestWaitingScroll();
        };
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
    ///         The control follows the source only while it is in a visual tree. Thus, a view model that
    ///         outlives its view does not keep the view alive. The control reads the source again when
    ///         it returns to a tree.
    ///     </para>
    /// </remarks>
    public IVirtualItemsSource? Source
    {
        get => this.GetValue(property: SourceProperty);
        set => this.SetValue(property: SourceProperty, value: value);
    }

    internal VirtualRows Rows
    {
        get => this.GetValue(property: RowsProperty);
        set => this.SetValue(property: RowsProperty, value: value);
    }

    /// <summary>
    ///     Gets or sets a value that says if the control keeps the view of a row that leaves the
    ///     screen. The control gives a kept view to the next row that comes on the screen. The default
    ///     is <see langword="true" />.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The control keeps a row view only for a row template that uses its view again. Each
    ///         XAML <c>DataTemplate</c> is such a template, and a <c>FuncDataTemplate</c> is one when
    ///         its <c>supportsRecycling</c> is <see langword="true" />. A different template builds a
    ///         view for each row.
    ///     </para>
    ///     <para>
    ///         A view that the control gives to a row is not new. It gets the row as its data
    ///         context. It keeps each state that is not bound: a selection in a text box, a scroll
    ///         position, an animation that continues. Set this property to
    ///         <see langword="false" /> when a row view has such state and a row must not show the
    ///         state of a different row. A scroll then builds a view for each row that comes on the
    ///         screen.
    ///     </para>
    /// </remarks>
    public bool RecyclesRowViews
    {
        get => this.GetValue(property: RecyclesRowViewsProperty);
        set => this.SetValue(property: RecyclesRowViewsProperty, value: value);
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
    public IDataTemplate? PlaceholderTemplate
    {
        get => this.GetValue(property: PlaceholderTemplateProperty);
        set => this.SetValue(property: PlaceholderTemplateProperty, value: value);
    }

    // Avalonia does not let a control override the method of ItemsControl. Thus, this method hides it.
    /// <summary>
    ///     Scrolls the list so that the position shows, and scrolls again when the row of
    ///     the position comes. A list that does not show yet scrolls when it shows.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <remarks>
    ///     <para>
    ///         This method hides <see cref="ItemsControl.ScrollIntoView(int)" />, which
    ///         scrolls one time. If the position has a placeholder then, the rows that
    ///         come can push the position off the screen. Thus, call this method on a
    ///         variable of the type <see cref="VirtualizingItemsControl" />.
    ///     </para>
    ///     <para>
    ///         The next call, the next request of the source, and a scroll of the user
    ///         replace the position. A call while a request of the source waits ends the
    ///         wait of that request. The control does not report it.
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     The call is not on the UI thread.
    /// </exception>
    public new void ScrollIntoView(int index)
    {
        // Avalonia checks the thread only when the panel scrolls, which is after the change of the fields.
        // For a list that cannot scroll yet, it does not check at all.
        this.VerifyAccess();

        // The call is a newer wish of the app than the scrolls that wait.
        this.EndWaits();
        this.ScrollTo(position: index);

        // A list that does not show, or that had no layout yet, does not scroll. The position then waits,
        // also when its row is there.
        bool mustWait =
            index >= 0
            && index < this.items.Count
            && (this.items[index: index] is RowPlaceholder || !this.CanScrollTo(position: index));

        // The control tries again after a new measure, as TryShowRow does for a request.
        bool isBeforeThePanel = this.IsBeforeThePanel(position: index);

        if (isBeforeThePanel)
        {
            this.ItemsPanelRoot?.InvalidateMeasure();
        }

        this.positionToShow =
            mustWait || isBeforeThePanel ? Maybe<int>.Some(value: index) : Maybe<int>.None;
    }

    // The request of the view model to show a position. The control scrolls until the row of the
    // position is on the screen, and then reports the request to the source one time. A scroll of the
    // user ends the wait, and the control does not report the request then. A request
    // has a number, thus a second request for a position is a new value. If the view model has not
    // cleared the request yet, a change of the count does not scroll again. A request beyond the count
    // stays until the count grows. A negative position can never apply, so the control reports it at once
    // and does not scroll.
    internal Maybe<ScrollRequest> ScrollRequest
    {
        get => this.GetValue(property: ScrollRequestProperty);
        set => this.SetValue(property: ScrollRequestProperty, value: value);
    }

    // The positions that show, and the positions that the control wants rows for. The control reports
    // them to the source.
    internal ReportedRange ReportedRange { get; private set; } = ReportedRange.Empty;

    // The row views that the control keeps now. A test reads them.
    internal IReadOnlyCollection<Control> KeptRowViews => this.rowViews;

    private IDataTemplate EffectivePlaceholderTemplate => this.PlaceholderTemplate ?? DefaultPlaceholderTemplate;

    // An empty line of text. The panel makes containers until they fill its length. Thus, a placeholder
    // with no size in the direction of the panel gets a container for each position. A line of text has
    // the height of the font of the theme, and no width. The font size gives it a width.
    private static TextBlock BuildDefaultPlaceholder()
    {
        TextBlock line = new();
        line.Bind(property: MinWidthProperty, source: line.GetObservable(property: TextBlock.FontSizeProperty));

        return line;
    }

    // The template for a row in the presenter. It is the row template, or the template of the control
    // for the presenter, which gives the row template a view to use again. Only a row template that
    // uses its view again can use such a view. A template that does not says that each row needs a
    // view of its own.
    private IDataTemplate? RowTemplateFor(ContentPresenter presenter)
    {
        IDataTemplate? itemTemplate = this.EffectiveItemTemplate;

        if (!this.RecyclesRowViews || itemTemplate is not IRecyclingDataTemplate rowTemplate)
        {
            this.rowViews.Clear();
            this.rowViewTemplate = null;

            return itemTemplate;
        }

        // A kept view came from the row template of that time. A different row template cannot use it.
        if (this.rowViewTemplate is null
            || !ReferenceEquals(objA: this.rowViewTemplate.RowTemplate, objB: rowTemplate))
        {
            this.rowViews.Clear();
            this.rowViewTemplate = new RowViewTemplate(owner: this, rowTemplate: rowTemplate);
        }

        return this.rowViewTemplate.For(presenter: presenter);
    }

    // The template that shows a row: ItemTemplate, or a template for DisplayMemberBinding. The base makes
    // its own template for the binding, but it sets that template only when it prepares a container. The
    // control changes the template of a container when a placeholder and a row change places, and the
    // template of the base is private. Thus, the control makes a template that does the same: a TextBlock
    // whose text the binding gives. The binding is the only state of the view. Thus, the template can use
    // a view again, and the control can keep its views.
    private IDataTemplate? EffectiveItemTemplate
    {
        get
        {
            if (this.ItemTemplate is { } itemTemplate)
            {
                return itemTemplate;
            }

            if (this.DisplayMemberBinding is not { } binding)
            {
                return null;
            }

            if (this.displayMemberTemplate is null
                || !ReferenceEquals(objA: this.displayMemberTemplateBinding, objB: binding))
            {
                this.displayMemberTemplateBinding = binding;

                this.displayMemberTemplate =
                    new FuncDataTemplate<object?>(
                        build: (_, _) => new TextBlock { [!TextBlock.TextProperty] = binding },
                        supportsRecycling: true);
            }

            return this.displayMemberTemplate;
        }
    }

    // A panel that is not one of these two is read as a list from top to bottom.
    private bool IsFromLeftToRight =>
        this.ItemsPanelRoot is VirtualizingStackPanel { Orientation: Orientation.Horizontal }
            or VirtualizingRowPanel { Orientation: Orientation.Horizontal };

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(ListBox);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change: change);

        if (change.Property == ItemsSourceProperty && !ReferenceEquals(objA: change.NewValue, objB: this.items))
        {
            throw new InvalidOperationException(
                message: "VirtualizingItemsControl sets ItemsSource itself. Set Source instead.");
        }

        if (change.Property == RowsProperty)
        {
            bool isSameCount =
                change.GetOldValue<VirtualRows>().TotalCount == change.GetNewValue<VirtualRows>().TotalCount;

            bool gotRowOnTheScreen = false;

            IEnumerable<ItemChange> itemChanges =
                this.items.Update(newRows: this.Rows, positions: this.PositionsWithAContainer);

            foreach (ItemChange itemChange in itemChanges)
            {
                bool hasContainer = this.Show(itemChange: itemChange);

                this.areContainersChanging |= hasContainer;

                gotRowOnTheScreen |=
                    hasContainer && itemChange is { Before: RowPlaceholder, After: not RowPlaceholder };
            }

            if (!isSameCount)
            {
                // The count is the limit of each range that the control reports. Thus, a new count can
                // change the ranges before a container changes. The row of a new position can then come
                // before the layout that shows the position.
                this.RequestReport();
            }
            else if (gotRowOnTheScreen && this.isLeftAtTheEnd && this.IsAtTheEnd())
            {
                // A row is not always as high as its placeholder. The scroll viewer keeps the first
                // container in its place, thus higher rows push the end of the list off the screen.
                // Until the next layout, the scroll viewer has the scroll area from before the rows
                // came. The changed container brings that layout, and the scroll after it shows the
                // end again.
                this.isEndPinned = true;
            }
        }
        else if (change.Property == SourceProperty)
        {
            this.AttachSource(newSource: change.GetNewValue<IVirtualItemsSource?>());
        }
        else if (change.Property == RecyclesRowViewsProperty || change.Property == PlaceholderTemplateProperty)
        {
            // Each container gets its template again, as it does for a new row template.
            this.areContainersChanging = true;
            this.RefreshContainers();
        }

        // A new request value is a request that the control has not handled, unless its number is that of
        // a request that the user left. A request comes after the last call of ScrollIntoView, thus it
        // replaces the position of that call.
        if (change.Property == ScrollRequestProperty)
        {
            this.KeepRequestNumber();

            this.isRequestDone =
                this.ScrollRequest.HasValue() && this.lastRequestNumber.Equals(other: this.leftRequestNumber);

            if (this.WaitingRequest().HasValue())
            {
                this.positionToShow = Maybe<int>.None;
            }
        }

        // A request can wait for the count or for its row, and each of them can arrive after the request.
        if (change.Property == ScrollRequestProperty || change.Property == RowsProperty)
        {
            this.RequestWaitingScroll();
        }
    }

    /// <inheritdoc />
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e: e);

        // A request that came before the Loaded event can scroll now.
        this.RequestScroll();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e: e);

        // The source can change while the control is out of the tree. The range that the control
        // reported last stays, thus the view model keeps the rows for it and the return shows no
        // placeholders.
        if (this.source is not null)
        {
            this.Follow(source: this.source);
            this.ReadSource(source: this.source);
            this.RequestReport();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        this.StopFollowing();
        this.StopOwnScrolls();

        base.OnDetachedFromVisualTree(e: e);
    }

    /// <inheritdoc />
    protected override void PrepareContainerForItemOverride(Control container, object? item, int index)
    {
        base.PrepareContainerForItemOverride(container: container, item: item, index: index);

        // A control is its own container, and its template and content belong to it. The base does not
        // change them either.
        if (ReferenceEquals(objA: container, objB: item))
        {
            return;
        }

        // Avalonia can reuse a container for a position that gets a different kind of item. Thus, the
        // template is set in both directions.
        bool isPlaceholder = item is RowPlaceholder;

        switch (container)
        {
            case ContentPresenter presenter:
                presenter.ContentTemplate =
                    isPlaceholder ? this.EffectivePlaceholderTemplate : this.RowTemplateFor(presenter: presenter);

                break;
            case ContentControl control:
                control.ContentTemplate = isPlaceholder ? this.EffectivePlaceholderTemplate : this.EffectiveItemTemplate;

                break;
        }
    }

    /// <inheritdoc />
    protected override void ClearContainerForItemOverride(Control container)
    {
        // The template of the control builds nothing for no content. Thus, the row view leaves the
        // presenter when the base clears the content, and no template builds a view for null.
        if (container is ContentPresenter keeper && this.HasRowViewTemplate(presenter: keeper))
        {
            Control? rowView = keeper.Child;

            base.ClearContainerForItemOverride(container: container);
            this.Keep(rowView: rowView);

            return;
        }

        // The base clears the content before the template. A presenter in a tree builds its child again
        // at each of the two changes. The ContentPresenter of Avalonia 12 builds an explicit template
        // also for no content. Thus, the row template builds a row view for null, and the second change
        // removes it. The template goes first here, so that the build for no content does not occur.
        switch (container)
        {
            case ContentPresenter presenter:
                presenter.ClearValue(property: ContentPresenter.ContentTemplateProperty);

                break;
            case ContentControl control:
                control.ClearValue(property: ContentControl.ContentTemplateProperty);

                break;
        }

        base.ClearContainerForItemOverride(container: container);
    }

    // The positions that have a container, in order. The panel gives the containers of the range that it
    // shows. A container outside that range, such as that of the row with the focus, is a child of the panel.
    // A panel can keep a child for later use, which has no position. The set is complete before the caller
    // shows an item, because that can change the containers.
    private IEnumerable<int> PositionsWithAContainer() =>
        new SortedSet<int>(
            collection: this.GetRealizedContainers()
                .Concat(second: this.ItemsPanelRoot?.Children ?? Enumerable.Empty<Control>())
                .Select(selector: this.IndexFromContainer)
                .Where(predicate: static index => index >= 0));

    // Shows the new item of a position in the container that the position has. For a replaced item,
    // the panel builds the container again. A panel with no container left that shows estimates its
    // position from an average height. After a jump, that estimate is a different part of the list
    // when the rows and the placeholders have different heights.
    private bool Show(ItemChange itemChange)
    {
        if (this.ContainerFromIndex(index: itemChange.Index) is not { } container)
        {
            return false;
        }

        bool isShown =
            container switch
            {
                ContentPresenter =>
                    this.TryShow(
                        container: container,
                        content: ContentPresenter.ContentProperty,
                        contentTemplate: ContentPresenter.ContentTemplateProperty,
                        itemChange: itemChange),
                ContentControl and not HeaderedContentControl =>
                    this.TryShow(
                        container: container,
                        content: ContentControl.ContentProperty,
                        contentTemplate: ContentControl.ContentTemplateProperty,
                        itemChange: itemChange),
                _ => false
            };

        if (!isShown)
        {
            this.items.Replace(change: itemChange);
        }

        return true;
    }

    // The control can change only a container that it made for the item from before. A control is its
    // own container, and a container of a different type can show the item in a different property.
    private bool TryShow(
        Control container,
        StyledProperty<object?> content,
        StyledProperty<IDataTemplate?> contentTemplate,
        ItemChange itemChange)
    {
        if (itemChange.After is Control
            || !ReferenceEquals(objA: container.GetValue(property: content), objB: itemChange.Before))
        {
            return false;
        }

        // A row view that a placeholder replaces leaves its presenter here, with no clear of the
        // container.
        Control? leaving =
            itemChange.After is RowPlaceholder
            && container is ContentPresenter keeper
            && this.HasRowViewTemplate(presenter: keeper)
                ? keeper.Child
                : null;

        // The presenter builds its view at each of the two changes. The placeholder template accepts
        // each item, and a row template with bindings accepts only a row. Thus, the order is the one in
        // which the row template never gets a placeholder.
        if (itemChange.After is RowPlaceholder)
        {
            container.SetValue(property: contentTemplate, value: this.EffectivePlaceholderTemplate);
            container.SetCurrentValue(property: content, value: itemChange.After);
        }
        else
        {
            IDataTemplate? rowTemplate =
                container is ContentPresenter presenter
                    ? this.RowTemplateFor(presenter: presenter)
                    : this.EffectiveItemTemplate;

            container.SetCurrentValue(property: content, value: itemChange.After);
            container.SetValue(property: contentTemplate, value: rowTemplate);
        }

        container.DataContext = itemChange.After;
        this.Keep(rowView: leaving);

        return true;
    }

    // True when the presenter shows its row through the template of the control, from which the
    // control can keep the row view.
    private bool HasRowViewTemplate(ContentPresenter presenter) =>
        presenter.ContentTemplate is PresenterTemplate template
        && ReferenceEquals(objA: template.RowViewTemplate, objB: this.rowViewTemplate);

    // Keeps a row view that left its presenter. A view that has a parent is in use: the row template
    // gave the same view to the next content of the presenter. A presenter of the control can also show
    // a view of a different template, for an item that the row template does not match. Only a view
    // that the row template built can go to a row.
    private void Keep(Control? rowView)
    {
        if (rowView is null
            || rowView.Parent is not null
            || rowView.GetVisualParent() is not null
            || this.rowViewTemplate?.Built(view: rowView) != true)
        {
            return;
        }

        this.rowViews.Push(item: rowView);
    }

    private Control? TakeKeptRowView() => this.rowViews.Count > 0 ? this.rowViews.Pop() : null;

    private void RequestScroll()
    {
        if (this.isScrollPending)
        {
            return;
        }

        this.isScrollPending = true;
#if !NET10_0_OR_GREATER
        Dispatcher.UIThread.Post(action: this.ApplyScroll, priority: DispatcherPriority.Normal);
#else
        this.Dispatcher.Post(action: this.ApplyScroll, priority: DispatcherPriority.Normal);
#endif
    }

    // The request is a value of the view model, thus it stays until the control can use it. The control
    // runs ScrollHandled to say that the row of the position is on the screen.
    private void ApplyScroll()
    {
        this.isScrollPending = false;

        // The control scrolls for one thing at a time: a request of the source, then the position of
        // ScrollIntoView, then the end of the list. With two that wait, each scroll takes the position
        // of the other off the screen, and the scrolls do not stop.
        this.WaitingRequest()
            .MatchVoid(
                state: this,
                onSome: static (control, request) => control.Apply(request: request),
                onNone: static control =>
                    control.positionToShow.MatchVoid(
                        state: control,
                        onSome: static (control, position) => control.ApplyOwnScroll(position: position),
                        onNone: static control => control.ApplyEndPin()));
    }

    private void Apply(ScrollRequest request)
    {
        // The request moves the list. A scroll to the end before that is of no use.
        this.isEndPinned = false;
        this.isLeftAtTheEnd = false;

        if (request.Position < 0
            || (this.CanScrollTo(position: request.Position) && this.TryShowRow(position: request.Position)))
        {
            this.Handle(request: request);
        }
    }

    private void ApplyOwnScroll(int position)
    {
        this.isEndPinned = false;
        this.isLeftAtTheEnd = false;

        // A list that got shorter does not have the position.
        if (position >= this.items.Count
            || (this.CanScrollTo(position: position) && this.TryShowRow(position: position)))
        {
            this.positionToShow = Maybe<int>.None;
        }
    }

    // The rule for the end acts one time for the rows that came. Thus, the user can scroll away after it.
    private void ApplyEndPin()
    {
        if (!this.isEndPinned
            || !this.CanScrollTo(position: this.items.Count - 1)
            || this.IsContainerLayoutPending())
        {
            return;
        }

        this.isEndPinned = false;
        this.ScrollTo(position: this.items.Count - 1);
    }

    // The request that the control is not done with, or none.
    private Maybe<ScrollRequest> WaitingRequest() =>
        this.isRequestDone ? Maybe<ScrollRequest>.None : this.ScrollRequest;

    // Scrolls to the position if a scroll can help now. Returns true when the control can do no more
    // for the position, which is when its row is on the screen.
    //
    // A scroll to a position with no row shows the placeholder of the position. The rows that come can
    // be higher than the placeholders, and the scroll viewer keeps the first container in its place.
    // Thus, the rows push the position off the screen, and only a scroll after the row came shows it.
    private bool TryShowRow(int position)
    {
        if (this.items[index: position] is not RowPlaceholder)
        {
            // A container that waits for its layout does not have its new size and its new place. The
            // layout brings the next try.
            if (this.IsContainerLayoutPending())
            {
                return false;
            }

            this.ScrollTo(position: position);

            // A scroll cannot show a row that the panel put before its start. A new measure puts the rows
            // in their places again, and its layout brings the next try.
            if (this.IsBeforeThePanel(position: position))
            {
                this.ItemsPanelRoot?.InvalidateMeasure();

                return false;
            }

            if (!this.IsOnTheScreen(position: position))
            {
                return this.StopsAfterAMiss(position: position);
            }

            this.missedScrolls = default;

            return true;
        }

        // The placeholder of the position is on the screen. Thus, the control reported the position,
        // and it waits for the row. It does not scroll while it waits.
        if (this.ContainerFromIndex(index: position) is not null)
        {
            return false;
        }

        this.ScrollTo(position: position);

        return this.ContainerFromIndex(index: position) is null && this.StopsAfterAMiss(position: position);
    }

    // Counts a scroll that did not put the position on the screen. The layout after a new measure of the panel brings
    // the next try. Some panels cannot show the position, for example a panel that makes no container for it. Without a
    // limit, the control scrolls for the position again at each layout.
    private bool StopsAfterAMiss(int position)
    {
        int count = this.missedScrolls.Position == position ? this.missedScrolls.Count + 1 : 1;
        bool stops = count >= MostMissedScrolls;

        this.missedScrolls = stops ? default : (Position: position, Count: count);

        if (!stops)
        {
            this.ItemsPanelRoot?.InvalidateMeasure();
        }

        return stops;
    }

    // True when the scroll viewer of the list shows the container of the position in full, or shows nothing else.
    private bool IsOnTheScreen(int position)
    {
        if (this.ContainerFromIndex(index: position) is not { } container)
        {
            return false;
        }

        // With no scroll viewer in the control, there is no screen to compare the container with.
        if (this.ScrollerOfTheList() is null
            || this.ItemsPanelRoot?.FindAncestorOfType<ScrollContentPresenter>() is not { } screen
            || container.TranslatePoint(point: default, relativeTo: screen) is not { } start)
        {
            return true;
        }

        (double from, double length, double longest) =
            this.IsFromLeftToRight
                ? (start.X, container.Bounds.Width, screen.Bounds.Width)
                : (start.Y, container.Bounds.Height, screen.Bounds.Height);

        double shown = Math.Min(val1: from + length, val2: longest) - Math.Max(val1: from, val2: 0.0);

        return shown >= Math.Min(val1: length, val2: longest) - ScreenTolerance;
    }

    // True when the panel put the container of the position before the start of the panel. The
    // VirtualizingStackPanel of Avalonia can put the end of the list in its place from the last position
    // back. When the rows are higher than its estimate, the first container then starts before the panel.
    // The panel also puts each position before that container there. The scroll stops at the start of the
    // scroll area, thus the position stays off the screen. Only a measure at that start puts the rows in
    // their places again from the first position. The VirtualizingRowPanel puts each row at the sum of the
    // heights before it, thus it never puts a row before its start. It puts its containers in the
    // coordinates of the screen, thus a top below 0 there is only a row that the screen cuts.
    private bool IsBeforeThePanel(int position)
    {
        if (this.ItemsPanelRoot is not VirtualizingStackPanel panel
            || this.ContainerFromIndex(index: position) is not { } container
            || LayoutInformation.GetPreviousArrangeBounds(control: container) is not { } slot)
        {
            return false;
        }

        return panel.Orientation == Orientation.Horizontal ? slot.Left < 0 : slot.Top < 0;
    }

    // True when a scroll for the position can help now: its row is there, or its placeholder is not on
    // the screen.
    private bool CanShowRow(int position) =>
        this.items[index: position] is not RowPlaceholder || this.ContainerFromIndex(index: position) is null;

    // True from a change of a container, or of the panel, until the layout that follows the change.
    private bool IsContainerLayoutPending() =>
        this.ItemsPanelRoot is { IsMeasureValid: false } or { IsArrangeValid: false }
        || this.GetRealizedContainers()
            .Any(
                predicate: static container =>
                    container is { IsVisible: true } and not { IsMeasureValid: true, IsArrangeValid: true });

    // The panel does not scroll while it is not visible, and ScrollIntoView then does nothing and says
    // nothing. Thus, the control keeps the request until the list and each parent are visible.
    private bool CanScrollTo(int position) =>
        this.IsLoaded
        && this.IsEffectivelyVisible
        && this.ItemsPanelRoot is not null
        && position >= 0
        && position < this.items.Count;

    // Avalonia has no public event for a change of IsEffectivelyVisible. Also, a list that the view hides
    // from the start gets its panel only in its first visible layout. A layout follows each of those changes.
    // A layout also follows the rows that a scroll waits for. Thus, a layout asks again for a scroll that
    // waits and can apply now. A scroll that waits for its row asks for nothing, and no layout follows it.
    private void RequestWaitingScroll()
    {
        bool canApply =
            this.WaitingRequest()
                .Match(
                    state: this,
                    onSome: static (control, request) =>
                        request.Position < 0 || control.CanApplyScrollTo(position: request.Position),
                    onNone: static control =>
                        control.positionToShow.Match(
                            state: control,
                            onSome: static (control, position) =>
                                position >= control.items.Count || control.CanApplyScrollTo(position: position),
                            onNone: static control => control.isEndPinned));

        if (canApply)
        {
            this.RequestScroll();
        }
    }

    private bool CanApplyScrollTo(int position) =>
        this.CanScrollTo(position: position) && this.CanShowRow(position: position);

    // True when the scroll viewer of the list is at the end of its scroll area.
    private bool IsAtTheEnd()
    {
        if (this.ScrollerOfTheList() is not { } scroller)
        {
            return false;
        }

        (double offset, double viewport, double extent) =
            this.IsFromLeftToRight
                ? (scroller.Offset.X, scroller.Viewport.Width, scroller.Extent.Width)
                : (scroller.Offset.Y, scroller.Viewport.Height, scroller.Extent.Height);

        return extent > viewport && offset + viewport > extent - EndTolerance;
    }

    // The scroll viewer inside the control that scrolls the panel. A scroll viewer above the control does
    // not count, because the end of its area is not always the end of the list.
    private ScrollViewer? ScrollerOfTheList() =>
        this.ItemsPanelRoot?.FindAncestorOfType<ScrollViewer>() is { } scroller
        && this.IsVisualAncestorOf(target: scroller)
            ? scroller
            : null;

    // Keeps the extent and the viewport of the layout. A change of the offset with the same extent and
    // viewport, and with no container that changed, is a scroll of the user.
    private void WatchScroller()
    {
        this.areContainersChanging = false;

        ScrollViewer? current = this.ScrollerOfTheList();

        if (!ReferenceEquals(objA: current, objB: this.scroller))
        {
            if (this.scroller is not null)
            {
                this.scroller.PropertyChanged -= this.OnScrollerChange;
            }

            this.scroller = current;

            if (current is not null)
            {
                current.PropertyChanged += this.OnScrollerChange;
            }
        }

        if (current is not null)
        {
            this.extentAtLayout = current.Extent;
            this.viewportAtLayout = current.Viewport;
        }
    }

    // Avalonia moves the offset in a layout when the extent or the viewport changes, and when a container
    // changes its size. The control moves it when it scrolls. Each other move is a scroll of the user.
    private void OnScrollerChange(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property != ScrollViewer.OffsetProperty
            || sender is not ScrollViewer changed
            || this.isOwnScroll
            || this.areContainersChanging
            || changed.Extent != this.extentAtLayout
            || changed.Viewport != this.viewportAtLayout)
        {
            return;
        }

        // The scroll of the user is newer than the scrolls that wait. A scroll back undoes it.
        this.EndWaits();
        this.isLeftAtTheEnd = this.IsAtTheEnd();
    }

    // Stops the wait of the request and the scrolls that the control does for itself. The row of the
    // request did not show, thus the control does not report the request. The source keeps it, and only
    // a request with a different number scrolls again.
    private void EndWaits()
    {
        this.isRequestDone = true;
        this.leftRequestNumber = this.lastRequestNumber;
        this.StopOwnScrolls();
    }

    private void KeepRequestNumber() =>
        this.lastRequestNumber =
            this.ScrollRequest.Map(f: static request => request.Number).OrElse(b: this.lastRequestNumber);

    private void OnContainerChange()
    {
        this.areContainersChanging = true;
        this.RequestReport();
    }

    private void ScrollTo(int position)
    {
        this.isOwnScroll = true;

        try
        {
            base.ScrollIntoView(index: position);
        }
        finally
        {
            this.isOwnScroll = false;
        }
    }

    // The scrolls that the control does for itself, and not for a request of the source.
    private void StopOwnScrolls()
    {
        this.positionToShow = Maybe<int>.None;
        this.isEndPinned = false;
        this.isLeftAtTheEnd = false;
    }

    private void Handle(ScrollRequest request)
    {
        // The flag comes first. The report can make the view model clear or replace the request at once,
        // and that change of the request resets the flag.
        this.isRequestDone = true;

        this.source?.ScrollHandled.Execute(parameter: request);
    }

    private void AttachSource(IVirtualItemsSource? newSource)
    {
        this.StopFollowing();

        this.source = newSource;

        // The control handled no request of the new source. The clear of the previous source can come after
        // this change, and the control does not follow that source now. Thus, the mark must not wait for it.
        // The numbers of each source start at 0, thus the control also forgets the number that the user left.
        this.isRequestDone = false;
        this.leftRequestNumber = Maybe<long>.None;
        this.StopOwnScrolls();

        if (newSource is null)
        {
            // A control with no source shows nothing and has no request.
            this.ScrollRequest = Maybe<ScrollRequest>.None;
            this.Rows = VirtualRows.Empty;

            return;
        }

        if (this.IsAttachedToVisualTree())
        {
            this.Follow(source: newSource);
        }

        this.ReadSource(source: newSource);

        // The control forgets the last number of the previous source. Without that, a scroll of the user before
        // the first request of the new source marks that number as left. The control then ignores the request of
        // the new source with the same number.
        //
        // The new source can already have a request, and that request can equal the last value. Then, the value
        // does not change, and no change keeps the number or asks for a scroll. Thus, this method does both.
        this.lastRequestNumber = Maybe<long>.None;
        this.KeepRequestNumber();
        this.RequestScroll();

        // The new source has no report yet.
        this.ReportedRange = ReportedRange.Empty;
        this.RequestReport();
    }

    private void Follow(IVirtualItemsSource source)
    {
        this.onRowsChanged = (_, _) => this.Rows = source.Rows.Value;
        this.onScrollRequestChanged = (_, _) => this.ScrollRequest = source.ScrollRequest.Value;

        source.Rows.PropertyChanged += this.onRowsChanged;
        source.ScrollRequest.PropertyChanged += this.onScrollRequestChanged;
    }

    private void StopFollowing()
    {
        if (this.source is null)
        {
            return;
        }

        if (this.onRowsChanged is not null)
        {
            this.source.Rows.PropertyChanged -= this.onRowsChanged;
        }

        if (this.onScrollRequestChanged is not null)
        {
            this.source.ScrollRequest.PropertyChanged -= this.onScrollRequestChanged;
        }

        this.onRowsChanged = null;
        this.onScrollRequestChanged = null;
    }

    // The source can hold values already.
    private void ReadSource(IVirtualItemsSource source)
    {
        this.Rows = source.Rows.Value;
        this.ScrollRequest = source.ScrollRequest.Value;
    }

    private void RequestReport()
    {
        if (this.isReportPending)
        {
            return;
        }

        this.isReportPending = true;
#if !NET10_0_OR_GREATER
        Dispatcher.UIThread.Post(action: this.Report, priority: DispatcherPriority.Normal);
#else
        this.Dispatcher.Post(action: this.Report, priority: DispatcherPriority.Normal);
#endif
    }

    private void Report()
    {
        this.isReportPending = false;

        // The layout that is pending brings the next report.
        if (this.IsLayoutPending())
        {
            return;
        }

        ReportedRange range = this.Measure();

        // An action does not drop a report that equals the last one, thus the control does.
        if (range == this.ReportedRange)
        {
            return;
        }

        this.ReportedRange = range;
        this.source?.RangeReported.Execute(parameter: range);
    }

    // Measure reads the range of a VirtualizingStackPanel or a VirtualizingRowPanel from the panel, which is
    // correct at all times.
    // A different panel can also recycle a container at a change of the items, and make it again only
    // at the next layout. The control cannot read the range of such a panel, thus its report waits for
    // that layout.
    private bool IsLayoutPending() =>
        this.ItemsPanelRoot is { IsMeasureValid: false } and not (VirtualizingStackPanel or VirtualizingRowPanel);

    // The first and the last position that has a container. One pass over the containers, and no list. The
    // control measures after each change of the containers, which is at each scroll.
    private (int First, int Last) RangeOfTheContainers()
    {
        int first = int.MaxValue;
        int last = -1;

        // ReSharper disable once LoopCanBePartlyConvertedToQuery - The query allocates its iterators at each report, and this method exists to allocate nothing.
        foreach (Control container in this.GetRealizedContainers())
        {
            int index = this.IndexFromContainer(container: container);

            if (index < 0)
            {
                continue;
            }

            first = Math.Min(val1: first, val2: index);
            last = Math.Max(val1: last, val2: index);
        }

        return (first, last);
    }

    // Finds the positions that Avalonia shows now, and the positions that the control wants rows for.
    private ReportedRange Measure()
    {
        // The panel recycles the container of a replaced item at once, and makes it again only at the next
        // layout. Until then, the containers are fewer than the positions that show, and a range from them
        // is too small. The view model then drops rows that show, and the control asks for them again
        // without end. These panels keep the position of a recycled container in their own range.
        (int first, int last) =
            this.ItemsPanelRoot switch
            {
                VirtualizingStackPanel { FirstRealizedIndex: >= 0 } stackPanel =>
                    (stackPanel.FirstRealizedIndex, stackPanel.LastRealizedIndex),
                VirtualizingRowPanel { FirstRealizedIndex: >= 0 } rowPanel =>
                    (rowPanel.FirstRealizedIndex, rowPanel.LastRealizedIndex),
                _ => this.RangeOfTheContainers()
            };

        int count = this.items.Count;

        if (last < 0)
        {
            return this.MeasureWithNoContainer(count: count);
        }

        // A container can be older than the count. Each range stays inside the list.
        int containersEnd = Math.Min(val1: count, val2: last + 1);
        int containersStart = Math.Min(val1: first, val2: containersEnd);
        int buffer = Math.Max(val1: 0, val2: this.bufferFor(arg: containersEnd - containersStart));

        // The sum stops at the largest number.
        int wantedEnd = buffer > int.MaxValue - containersEnd ? int.MaxValue : containersEnd + buffer;
        int start = Math.Max(val1: 0, val2: containersStart - buffer);
        int end = Math.Min(val1: count, val2: wantedEnd);

        (ItemRange visible, double firstAmount, double lastAmount) =
            this.PositionsThatShow(first: containersStart, end: containersEnd);

        return new ReportedRange(
            Visible: visible,
            Constructed: new ItemRange(First: start, Count: end - start),
            FirstVisibilityAmount: firstAmount,
            LastVisibilityAmount: lastAmount)
        {
            Ahead = wantedEnd - end
        };
    }

    // Finds the positions with a container that are in the viewport. It also finds how much of the
    // first and of the last of them is in it. The panel can keep a container for a row that a control
    // above the list hides. Thus, a container is not always a row that shows. The rows are in one line
    // in the direction of the scroll, thus each row between the first and the last shows in full.
    private (ItemRange Visible, double First, double Last) PositionsThatShow(int first, int end)
    {
        if (this.ItemsPanelRoot is not { } panel)
        {
            return (Visible: ItemRange.Empty, First: 0.0, Last: 0.0);
        }

        Rect viewport = ViewportOf(visual: panel);

        bool isHorizontal = this.IsFromLeftToRight;

        double firstAmount = 0.0;

        while (first < end && (firstAmount = Amount(position: first)) <= 0.0)
        {
            first++;
        }

        if (first == end)
        {
            return (Visible: ItemRange.Empty, First: 0.0, Last: 0.0);
        }

        double lastAmount = firstAmount;

        while (end - 1 > first && (lastAmount = Amount(position: end - 1)) <= 0.0)
        {
            end--;
        }

        // One position is the first and the last.
        return (
            Visible: new ItemRange(First: first, Count: end - first),
            First: firstAmount,
            Last: end - 1 == first ? firstAmount : lastAmount);

        double Amount(int position) =>
            this.AmountAt(position: position, viewport: viewport, isHorizontal: isHorizontal);
    }

    // A position with no container at this instant gets its container at the next layout, and that
    // layout brings the next report.
    private double AmountAt(int position, Rect viewport, bool isHorizontal) =>
        this.ContainerFromIndex(index: position) is { } container
            ? AmountOf(bounds: container.Bounds, viewport: viewport, isHorizontal: isHorizontal)
            : 1.0;

    // The part of a container, in the direction of the scroll, that is in the viewport.
    private static double AmountOf(Rect bounds, Rect viewport, bool isHorizontal)
    {
        (double start, double length, double from, double to) =
            isHorizontal
                ? (bounds.X, bounds.Width, viewport.X, viewport.Right)
                : (bounds.Y, bounds.Height, viewport.Y, viewport.Bottom);

        if (length <= 0)
        {
            return 0.0;
        }

        double shown = Math.Min(val1: start + length, val2: to) - Math.Max(val1: start, val2: from);

        return Math.Max(val1: 0.0, val2: Math.Min(val1: shown / length, val2: 1.0));
    }

    // The part of a visual that the visuals above it do not clip, in the coordinates of the visual. This
    // is the effective viewport of Avalonia, which the layout manager gives only in an event. The
    // control needs it at each report, thus the control finds it then and keeps no copy. A render
    // transform of a visual above the list is not used.
    private static Rect ViewportOf(Visual visual)
    {
        if (visual.GetVisualParent() is not { } parent)
        {
            return new Rect(size: visual.Bounds.Size);
        }

        Rect inParent = ViewportOf(visual: parent);

        if (parent.ClipToBounds)
        {
            inParent = inParent.Intersect(rect: new Rect(size: parent.Bounds.Size));
        }

        return inParent.Translate(offset: -visual.Bounds.Position);
    }

    // No container, with positions to show, means that the control is not laid out. This is also the
    // case after a change of the items. The panel clears its containers then, and makes them again at
    // the next layout. Thus, the last report stays. If it did not, the view model would drop its rows,
    // the items would change again, and the cycle would repeat without end.
    private ReportedRange MeasureWithNoContainer(int count)
    {
        int buffer = Math.Max(val1: 0, val2: this.bufferFor(arg: 0));

        // An empty list shows no position. The control wants rows for the positions that come.
        if (count == 0)
        {
            return ReportedRange.Empty with { Ahead = buffer };
        }

        // A list that was empty has no container until its next layout. The control wants rows for
        // its first positions now, so that they come before that layout.
        if (this.IsLoaded && this.ReportedRange.Constructed.Count == 0)
        {
            int wanted = Math.Min(val1: count, val2: buffer);

            return ReportedRange.Empty with
            {
                Constructed = new ItemRange(First: 0, Count: wanted),
                Ahead = buffer - wanted
            };
        }

        return this.ReportedRange;
    }

    // Gives the row template a kept view when the presenter gives it no view. The row template decides
    // what it does with the view, as it does for a presenter. Each presenter gets a template of its own
    // from this template.
    private sealed class RowViewTemplate(in VirtualizingItemsControl owner, in IRecyclingDataTemplate rowTemplate)
        : IRecyclingDataTemplate
    {
        private readonly VirtualizingItemsControl owner = owner;

        // The table keeps no presenter alive, and the template of a presenter refers to its presenter.
        // No code removes an entry. The entry goes when the garbage collector frees its presenter.
        private readonly ConditionalWeakTable<ContentPresenter, PresenterTemplate> presenterTemplates = new();

        // The views that the row template gave this template. The table keeps no view alive, and a view
        // of an earlier row template is not in it. No code removes an entry. The entry goes when the
        // garbage collector frees its view. The value of an entry stays alive while its view is alive.
        // Thus, the value is the view itself. A value that refers to this template keeps the table, and
        // through it the control, alive while an app keeps one of the views.
        private readonly ConditionalWeakTable<Control, Control> builtViews = new();

        public IRecyclingDataTemplate RowTemplate { get; } = rowTemplate;

        // No content matches, so that the presenter asks this template and finds no other template
        // for null.
        public bool Match(object? data) => data is null || this.RowTemplate.Match(data: data);

        public Control? Build(object? param) => this.Build(data: param, existing: null);

        // For no content this builds nothing. The row template of an app can fail on null, and a view
        // for null is garbage immediately.
        public Control? Build(object? data, Control? existing)
        {
            if (data is null)
            {
                return null;
            }

            Control? view = this.RowTemplate.Build(data: data, existing: existing ?? this.owner.TakeKeptRowView());

            if (view is not null)
            {
                _ = this.builtViews.GetValue(key: view, createValueCallback: static built => built);
            }

            return view;
        }

        public bool Built(Control view) => this.builtViews.TryGetValue(key: view, value: out _);

        public PresenterTemplate For(ContentPresenter presenter)
        {
            if (!this.presenterTemplates.TryGetValue(key: presenter, value: out PresenterTemplate? template))
            {
                template = new PresenterTemplate(rowViewTemplate: this, presenter: presenter);
                this.presenterTemplates.Add(key: presenter, value: template);
            }

            return template;
        }
    }

    // The template of one presenter. A presenter of Avalonia 12 that joins the tree again gives its
    // template no view, and the control keeps no view at that time. Thus, this template gives the view
    // that the presenter shows, if the row template built it. The presenter keeps its view, and a
    // return to the tree builds no view. After a placeholder, the presenter shows no row view, and
    // the row template gets a kept view.
    private sealed class PresenterTemplate(in RowViewTemplate rowViewTemplate, in ContentPresenter presenter)
        : IRecyclingDataTemplate
    {
        private readonly ContentPresenter presenter = presenter;

        public RowViewTemplate RowViewTemplate { get; } = rowViewTemplate;

        public bool Match(object? data) => this.RowViewTemplate.Match(data: data);

        public Control? Build(object? param) => this.RowViewTemplate.Build(param: param);

        public Control? Build(object? data, Control? existing) =>
            this.RowViewTemplate.Build(data: data, existing: existing ?? this.ShownRowView());

        private Control? ShownRowView() =>
            this.presenter.Child is { } view && this.RowViewTemplate.Built(view: view) ? view : null;
    }
}
