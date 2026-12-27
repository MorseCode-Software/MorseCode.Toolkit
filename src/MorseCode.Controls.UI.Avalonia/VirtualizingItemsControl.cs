using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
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
///     <para>
///         The control can get the keyboard focus, and the Tab key stops on it. With the focus on
///         the control, the arrow keys, Page Up, Page Down, Home, and End scroll the list. The
///         control does not handle a key that cannot scroll the list, or a key with a modifier.
///         To remove the control from the tab order, set <see cref="InputElement.Focusable" /> to
///         <see langword="false" />.
///     </para>
///     <para>
///         With the focus on a control in a row, these keys also scroll the list, unless that
///         control handles the key. When a row with the focus leaves the screen or the list, the
///         control takes the focus, if it can get it.
///     </para>
/// </remarks>
[PublicAPI]
// ReSharper disable once InheritdocConsiderUsage - The summary of ItemsControl does not say what this control reports.
public class VirtualizingItemsControl : ItemsControl, IVirtualListView
{
    /// <summary>
    ///     Defines the <see cref="Source" /> property.
    /// </summary>
    public static readonly StyledProperty<IVirtualItemsSource?> SourceProperty =
        AvaloniaProperty.Register<VirtualizingItemsControl, IVirtualItemsSource?>(name: nameof(Source));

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

    // A list that is nearer to the end of its scroll area than this is at the end. The offset and the
    // length of the area are sums of heights, thus they have small errors.
    private const double EndTolerance = 1;

    // Avalonia puts a container on whole pixels. Thus, a row at an end of the screen can be off it by less than this.
    private const double ScreenTolerance = 1.0;

    private static readonly FuncTemplate<Panel?> DefaultPanel =
        new(func: static () => new VirtualizingRowPanel());

    // The placeholder when the app gives no template. Without this template, Avalonia shows the name of
    // the placeholder type.
    private static readonly FuncDataTemplate<RowPlaceholder> DefaultPlaceholderTemplate =
        new(build: static (_, _) => BuildDefaultPlaceholder(), supportsRecycling: true);

    // Avalonia has one event for all of the positions that a change adds or removes.
    private readonly VirtualItemList items = new(hasEventForEachPosition: false);

    // Follows the source, decides when to scroll, and reports the positions that show.
    private readonly VirtualListController controller;

    // The row views that left a container, for the next row that comes on the screen. A view goes in
    // only when it leaves a container, and one comes out when a container gets a row. Thus, the
    // control keeps no more views than the panel has containers with no row view. It needs no limit.
    private readonly Stack<Control> rowViews = new();

    // The template that makes the template of each presenter in place of the row template, or null
    // when the control does not keep row views.
    private RowViewTemplate? rowViewTemplate;

    // The scroll viewer that the control watches for a scroll of the user.
    private ScrollViewer? scroller;

    // The extent and the viewport of that scroll viewer at the last layout.
    private Size extentAtLayout;
    private Size viewportAtLayout;

    // True from a change of a container until the next layout. That layout can move the offset.
    private bool areContainersChanging;

    // True while the control scrolls.
    private bool isOwnScroll;

    // The template for DisplayMemberBinding, and the binding that it shows. The template is the same object
    // until the binding changes, so that the row views that it built stay usable.
    private IRecyclingDataTemplate? displayMemberTemplate;
#if !NET10_0_OR_GREATER
    private IBinding? displayMemberTemplateBinding;
#else
    private BindingBase? displayMemberTemplateBinding;
#endif

    // True while TakeTheFocus runs.
    private bool isTakingTheFocus;

    // The last scroll of the page around the control: for which request and position, and the offset of the page after
    // it. It is null before the first one, and after a call of ScrollIntoView.
    private (Maybe<ScrollRequest> Request, int Position, Vector PageOffset)? pageScroll;

    // The default panel of an items control does not virtualize. The default panel of this control puts each
    // row at the sum of the heights of the rows before it.
    static VirtualizingItemsControl()
    {
        ItemsPanelProperty.OverrideDefaultValue<VirtualizingItemsControl>(defaultValue: DefaultPanel);

        // An items control cannot get the focus by default. Thus, the Tab key does not stop on a list whose rows
        // cannot get the focus, and no key scrolls it. With the focus on the control, OnKeyDown scrolls.
        FocusableProperty.OverrideDefaultValue<VirtualizingItemsControl>(defaultValue: true);
    }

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
        this.ItemsSource = this.items;
        this.ContainerPrepared += (_, _) => this.OnContainerChange();
        this.ContainerClearing += (_, _) => this.OnContainerChange();

        // A scroll viewer around the control shows each control that gets the focus. The user scrolls this list, and
        // the page around it must not move.
        this.AddHandler(
            routedEvent: RequestBringIntoViewEvent,
            handler: (_, args) => args.Handled |= this.isTakingTheFocus);

        // The amount of a row that shows changes with each scroll and with each change of a size, and no
        // container changes then. A layout is the one event that each of those has.
        this.LayoutUpdated += (_, _) =>
        {
            this.WatchScroller();
            this.controller.FollowLayout();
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

    // The rows and the scroll request that the control has from the source. A test reads them.
    internal VirtualRows Rows => this.controller.Rows;

    internal Maybe<ScrollRequest> ScrollRequest => this.controller.ScrollRequest;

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
    ///         A scroll viewer around the control also scrolls when the position is not on
    ///         its screen.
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

        this.pageScroll = null;
        this.controller.ScrollIntoView(index: index);
    }

    // The positions that show, and the positions that the control wants rows for. The control reports
    // them to the source.
    internal ReportedRange ReportedRange => this.controller.ReportedRange;

    // The element with the focus leaves with its row. With no focus, a key does nothing, and the Tab key starts
    // again at the first control of the window. Thus, the control takes the focus, and the keys continue to scroll
    // the list. The focus visual shows on the control when it showed in the row. The active element is the control in
    // the list that got the focus last.
    internal void TakeTheFocus()
    {
        bool isFocusVisible =
            KeyboardNavigation.GetTabOnceActiveElement(element: this) is StyledElement focused
            && focused.Classes.Contains(item: ":focus-visible");

        this.isTakingTheFocus = true;

        try
        {
            this.Focus(method: isFocusVisible ? NavigationMethod.Directional : NavigationMethod.Unspecified);
        }
        finally
        {
            this.isTakingTheFocus = false;
        }
    }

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

    // The offsets of all scroll viewers around the control together. It changes when the user scrolls one of them.
    private Vector PageOffset =>
        this.GetVisualAncestors()
            .OfType<ScrollViewer>()
            .Aggregate(seed: default(Vector), func: static (sum, page) => sum + page.Offset);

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

        if (change.Property == SourceProperty)
        {
            this.controller.AttachSource(newSource: change.GetNewValue<IVirtualItemsSource?>());
        }
        else if (change.Property == RecyclesRowViewsProperty || change.Property == PlaceholderTemplateProperty)
        {
            // Each container gets its template again, as it does for a new row template.
            this.areContainersChanging = true;
            this.RefreshContainers();
        }
    }

    /// <inheritdoc />
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e: e);

        // A request that came before the Loaded event can scroll now.
        this.controller.RequestScroll();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e: e);
        this.controller.EnterTree();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        this.controller.LeaveTree();

        base.OnDetachedFromVisualTree(e: e);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool scrolls = ReferenceEquals(objA: e.Source, objB: this) || this.IsInARowWithNoFocus(source: e.Source);

        // For an arrow key, the base looks for the next row that can get the focus, and shows each row on the way.
        // When no row can get it, that takes the row with the focus off the screen, and the focus leaves the list.
        if (!scrolls)
        {
            base.OnKeyDown(e: e);
        }

        // The scroll viewer gets a key from a row before the control does. It scrolls for Page Up and Page Down,
        // and handles them. The control scrolls for the other keys. A key with a modifier is for the app.
        if (e.Handled
            || !scrolls
            || e.KeyModifiers != KeyModifiers.None
            || this.ScrollerOfTheList() is not { } listScroller)
        {
            return;
        }

        Vector before = listScroller.Offset;
        this.ScrollFor(key: e.Key, listScroller: listScroller)();

        // A key that cannot move the list stays for the app.
        e.Handled = listScroller.Offset != before;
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
        if (container.IsKeyboardFocusWithin)
        {
            this.TakeTheFocus();
        }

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
    IEnumerable<int> IVirtualListView.PositionsWithAContainer() =>
        new SortedSet<int>(
            collection: this.GetRealizedContainers()
                .Concat(second: this.ItemsPanelRoot?.Children ?? Enumerable.Empty<Control>())
                .Select(selector: this.IndexFromContainer)
                .Where(predicate: static index => index >= 0));

    // Shows the new item of a position in the container that the position has. For a replaced item,
    // the panel builds the container again. A panel with no container left that shows estimates its
    // position from an average height. After a jump, that estimate is a different part of the list
    // when the rows and the placeholders have different heights.
    bool IVirtualListView.Show(ItemChange itemChange)
    {
        if (this.ContainerFromIndex(index: itemChange.Index) is not { } container)
        {
            return false;
        }

        bool hadTheFocus = container.IsKeyboardFocusWithin;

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
        else if (hadTheFocus && !container.IsKeyboardFocusWithin)
        {
            // The container has a different view now, for example a placeholder.
            this.TakeTheFocus();
        }

        this.areContainersChanging = true;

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

    // True when the scroll viewer of the list shows the container of the position in full, or shows nothing else.
    bool IVirtualListView.IsOnTheScreen(int position)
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

        (Interval place, double longest) =
            this.IsFromLeftToRight
                ? (new Interval(Start: start.X, Length: container.Bounds.Width), screen.Bounds.Width)
                : (new Interval(Start: start.Y, Length: container.Bounds.Height), screen.Bounds.Height);

        return place.SharedWith(other: new Interval(Start: 0.0, Length: longest))
               >= Math.Min(val1: place.Length, val2: longest) - ScreenTolerance;
    }

    // True when the panel put the container of the position before the start of the panel. The
    // VirtualizingStackPanel of Avalonia can put the end of the list in its place from the last position
    // back. When the rows are higher than its estimate, the first container then starts before the panel.
    // The panel also puts each position before that container there. The scroll stops at the start of the
    // scroll area, thus the position stays off the screen. Only a measure at that start puts the rows in
    // their places again from the first position. The VirtualizingRowPanel puts each row at the sum of the
    // heights before it, thus it never puts a row before its start. It puts its containers in the
    // coordinates of the screen, thus a top below 0 there is only a row that the screen cuts.
    bool IVirtualListView.IsBeforeThePanel(int position)
    {
        if (this.ItemsPanelRoot is not VirtualizingStackPanel panel
            || this.ContainerFromIndex(index: position) is not { } container
            || LayoutInformation.GetPreviousArrangeBounds(control: container) is not { } slot)
        {
            return false;
        }

        return panel.Orientation == Orientation.Horizontal ? slot.Left < 0 : slot.Top < 0;
    }

    // True from a change of a container, or of the panel, until the layout that follows the change.
    bool IVirtualListView.IsContainerLayoutPending =>
        this.ItemsPanelRoot is { IsMeasureValid: false } or { IsArrangeValid: false }
        || this.GetRealizedContainers()
            .Any(
                predicate: static container =>
                    container is { IsVisible: true } and not { IsMeasureValid: true, IsArrangeValid: true });

    // The panel does not scroll while it is not visible, and ScrollIntoView then does nothing and says
    // nothing. Avalonia has no public event for a change of IsEffectivelyVisible.
    bool IVirtualListView.CanScroll =>
        this.IsLoaded && this.IsEffectivelyVisible && this.ItemsPanelRoot is not null;

    bool IVirtualListView.IsInTree => this.IsAttachedToVisualTree();

    // True when the scroll viewer of the list is at the end of its scroll area.
    bool IVirtualListView.IsAtTheEnd
    {
        get
        {
            if (this.ScrollerOfTheList() is not { } listScroller)
            {
                return false;
            }

            (double offset, double viewport, double extent) =
                this.IsFromLeftToRight
                    ? (listScroller.Offset.X, listScroller.Viewport.Width, listScroller.Extent.Width)
                    : (listScroller.Offset.Y, listScroller.Viewport.Height, listScroller.Extent.Height);

            return extent > viewport && offset + viewport > extent - EndTolerance;
        }
    }

    // The scroll viewer inside the control that scrolls the panel. A scroll viewer above the control does
    // not count, because the end of its area is not always the end of the list.
    private ScrollViewer? ScrollerOfTheList() =>
        this.ItemsPanelRoot?.FindAncestorOfType<ScrollViewer>() is { } scroller
        && this.IsVisualAncestorOf(target: scroller)
            ? scroller
            : null;

    // True for an element in a row whose container cannot get the focus. That is each row that is not a control
    // itself.
    private bool IsInARowWithNoFocus(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors()
        .OfType<Control>()
        .FirstOrDefault(predicate: control => this.IndexFromContainer(container: control) >= 0) is { Focusable: false };

    // The scroll for a key. An arrow scrolls one line in its own direction. The other keys scroll in the
    // direction of the list. In a list from right to left, the offset becomes larger to the left. A
    // different key scrolls nothing.
    private Action ScrollFor(Key key, ScrollViewer listScroller)
    {
        bool isHorizontal = this.IsFromLeftToRight;
        bool isRightToLeft = listScroller.FlowDirection == FlowDirection.RightToLeft;

        return key switch
        {
            Key.Up => listScroller.LineUp,
            Key.Down => listScroller.LineDown,
            Key.Left => isRightToLeft ? listScroller.LineRight : listScroller.LineLeft,
            Key.Right => isRightToLeft ? listScroller.LineLeft : listScroller.LineRight,
            Key.PageUp => isHorizontal ? listScroller.PageLeft : listScroller.PageUp,
            Key.PageDown => isHorizontal ? listScroller.PageRight : listScroller.PageDown,
            Key.Home => () => this.ScrollToAnEnd(listScroller: listScroller, along: double.NegativeInfinity),
            Key.End => () => this.ScrollToAnEnd(listScroller: listScroller, along: double.PositiveInfinity),
            _ => static () => { }
        };
    }

    // The scroll viewer has no method that scrolls to an end in one direction only. It keeps each offset in its
    // scroll area, thus an infinite offset is the end of the area. Its own ScrollToEnd uses the same rule.
    private void ScrollToAnEnd(ScrollViewer listScroller, double along) =>
        listScroller.SetCurrentValue(
            property: ScrollViewer.OffsetProperty,
            value: this.IsFromLeftToRight
                ? listScroller.Offset.WithX(x: along)
                : listScroller.Offset.WithY(y: along));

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

        this.controller.FollowScrollOfTheUser();
    }

    private void OnContainerChange()
    {
        this.areContainersChanging = true;
        this.controller.RequestReport();
    }

    void IVirtualListView.InvalidatePanel() => this.ItemsPanelRoot?.InvalidateMeasure();

    void IVirtualListView.Post(Action action)
    {
#if !NET10_0_OR_GREATER
        Dispatcher.UIThread.Post(action: action, priority: DispatcherPriority.Normal);
#else
        this.Dispatcher.Post(action: action, priority: DispatcherPriority.Normal);
#endif
    }

    bool IVirtualListView.HasContainer(int position) => this.ContainerFromIndex(index: position) is not null;

    void IVirtualListView.ScrollTo(int position)
    {
        this.isOwnScroll = true;

        try
        {
            base.ScrollIntoView(index: position);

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

    // The default panel scrolls only the list. A panel of Avalonia also asks the parents of the list to show the
    // position, and this does the same. The control scrolls again when the row of the position comes. When the user
    // scrolled the page in between, the page stays there, as the list does after a scroll of the user.
    private void ShowOnThePage(int position)
    {
        if (this.pageScroll is { } last
            && last.Position == position
            && last.Request.Equals(other: this.ScrollRequest)
            && last.PageOffset != this.PageOffset)
        {
            return;
        }

        // The list has put the position in its place already. Thus, the control asks for the part of itself that shows
        // the position. A container that asks also asks the scroll viewer of the list. A row can have no length yet,
        // and the page then shows its place. A position that is not in the bounds of the control does not move the page.
        if (this.ContainerFromIndex(index: position) is { } container
            && container.TranslatePoint(point: default, relativeTo: this) is { } start)
        {
            Point topLeft = new(x: Math.Max(val1: start.X, val2: 0), y: Math.Max(val1: start.Y, val2: 0));

            Point bottomRight =
                new(
                    x: Math.Min(val1: start.X + container.Bounds.Width, val2: this.Bounds.Width),
                    y: Math.Min(val1: start.Y + container.Bounds.Height, val2: this.Bounds.Height));

            if (topLeft.X <= bottomRight.X && topLeft.Y <= bottomRight.Y)
            {
                this.BringIntoView(rect: new Rect(topLeft: topLeft, bottomRight: bottomRight));
            }
        }

        this.pageScroll = (Request: this.ScrollRequest, Position: position, this.PageOffset);
    }

    // The controller reads the range of a VirtualizingStackPanel or a VirtualizingRowPanel from the panel, which is
    // correct at all times.
    // A different panel can also recycle a container at a change of the items, and make it again only
    // at the next layout. The control cannot read the range of such a panel, thus its report waits for
    // that layout.
    bool IVirtualListView.IsRangePending =>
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

    // The panel recycles the container of a replaced item at once, and makes it again only at the next
    // layout. Until then, the containers are fewer than the positions that show, and a range from them
    // is too small. The view model then drops rows that show, and the control asks for them again
    // without end. These panels keep the position of a recycled container in their own range.
    (int First, int Last) IVirtualListView.RangeOfTheContainers =>
        this.ItemsPanelRoot switch
        {
            VirtualizingStackPanel { FirstRealizedIndex: >= 0 } stackPanel =>
                (stackPanel.FirstRealizedIndex, stackPanel.LastRealizedIndex),
            VirtualizingRowPanel { FirstRealizedIndex: >= 0 } rowPanel =>
                (rowPanel.FirstRealizedIndex, rowPanel.LastRealizedIndex),
            _ => this.RangeOfTheContainers()
        };

    Maybe<Interval> IVirtualListView.Viewport =>
        this.ItemsPanelRoot is { } panel
            ? Maybe<Interval>.Some(value: this.AlongTheList(rect: ViewportOf(visual: panel)))
            : Maybe<Interval>.None;

    Maybe<Interval> IVirtualListView.PlaceOf(int position) =>
        this.ContainerFromIndex(index: position) is { } container
            ? Maybe<Interval>.Some(value: this.AlongTheList(rect: container.Bounds))
            : Maybe<Interval>.None;

    private Interval AlongTheList(Rect rect) =>
        this.IsFromLeftToRight
            ? new Interval(Start: rect.X, Length: rect.Width)
            : new Interval(Start: rect.Y, Length: rect.Height);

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
