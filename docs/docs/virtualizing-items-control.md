---
title: VirtualizingItemsControl
---

# VirtualizingItemsControl

`VirtualizingItemsControl` shows a long list whose rows are heavy to build. The control works out
which rows are on screen and tells your view model, and the view model builds a row only for those
positions. A row that nobody has scrolled to is never built.

It is not a replacement for a control of your UI framework. Use it where you would use an
`ItemsControl` or a `ListBox` over a SodaFlow `ReactiveCollection`, and the rows are view models
that cost something to make: they hold bindables, subscriptions, or a query of their own.

The control is made for SodaFlow. It has one property to bind, `Source`, and helper methods that
make the object to bind it to: `CreateVirtualItemsSource`, and `CreateVirtualItemsSourceByKey` for
scroll requests by key. The sections below show them.

There is a control for each UI framework, in the package for that framework:

| Framework | Package and namespace |
| --- | --- |
| Avalonia | `MorseCode.Controls.UI.Avalonia` |
| WPF | `MorseCode.Controls.UI.Wpf` |

The helpers, and every type your view model touches, are in `MorseCode.Controls.ViewModels`, which
has no dependency on a UI framework. So the project that holds your view models does not need one
either, and one view model works with both controls. Where the two controls differ, this page says
so.

## How it works

The control has a position for every item in the whole list. That gives you a scroll bar of the
right length, a scroll area of the right size, and a working `ScrollIntoView`, as with any list.

The control's panel, `VirtualizingRowPanel`, makes containers only for the positions that are on
screen. The control watches those containers and reports two ranges in one value: the positions on
screen, and a wider range that it wants rows for. Your view model turns the wider range into rows
and hands them back: the rows, and the position of the first one. The control shows each row at its
position. A position that has no row yet shows the `PlaceholderTemplate` instead, until the rows
arrive.

```text
 panel realizes containers ──► range ──► view model: Slice, then Map
          ▲                                              │
          └─────────────── rows (offset + rows)  ◄───────┘
```

## The source

The control reads two values and runs two actions. They go in two pairs, and each pair only works
when both halves are there:

| Member | Direction | What it is |
| --- | --- | --- |
| `Rows` | view model to control | The rows for some of the positions, the position of the first, and the number of positions in the whole list. |
| `RangeReported` | control to view model | An action. The control runs it with the positions on screen, and the wider range that it wants rows for. |
| `ScrollRequest` | view model to control | The request to show a position, or none. |
| `ScrollHandled` | control to view model | An action. The control runs it with the request that it handled. |

They live together in one object, an `IVirtualItemsSource`. The view model gives that object to the
view, and the view binds one property. The control attaches to all of them when you set `Source`,
and detaches when you set it again or clear it.

A source serves one control at a time, because it holds one reported range and one scroll request.
When two views show the same list together, such as a split view or a detached window, have the
view model make one source for each view. The sources can share one collection, and each one builds
its own rows.

A view that is still on screen after its view model has been disposed can go on reporting without an
error.

The control applies a change of the count and of the rows in one update, so it never shows a count
with the rows of a different instant.

The control follows the source only while it is in a visual tree. When the view leaves the tree, as
it does when a tab closes or a page navigates away, the control removes its handlers from the
source. A view model that outlives its view therefore does not keep the view alive. When the view
returns to a tree, the control reads the source again and catches up with whatever changed.

## The view model

`CreateVirtualItemsSource` makes the source from a `ReactiveCollection`. It slices the collection
with the range that the control wants rows for, builds the rows with `Map`, and counts the keys. It
is an extension method of the `IOutput` that `ViewModelBase.CreateBase` gives your `Create` method,
in `MorseCode.Controls.ViewModels`:

```csharp
StreamSink<int> scrollToStreamSink = Stream.CreateSink<int>();

IVirtualItemsSource source = output.CreateVirtualItemsSource(
    collection: collection,
    project: key => RowViewModel.Create(bindingScheduler, collection.StateCell(key)),
    onEvicted: static row => row.Dispose(),
    scrollRequestsStream: scrollToStreamSink);

IBindableAction<int> scrollToAction = output.BindableFactory.CreateBindableAction(scrollToStreamSink);
```

Expose `source` on your view model interface.

A row is a view model of its own, with an `output` of its own. Give it a `Create` method that calls
`ViewModelBase.CreateBase`, and make its bindable values there:

```csharp
public sealed class RowViewModel : ViewModelBase, IRowViewModel
{
    private RowViewModel(ViewModelBase viewModelBase, IOneWayBindableValue<string> title)
        : base(viewModelBase) =>
        this.Title = title;

    public IOneWayBindableValue<string> Title { get; }

    public static RowViewModel Create(IBindingScheduler bindingScheduler, Cell<Maybe<Order>> orderCell) =>
        ViewModelBase.CreateBase(bindingScheduler, (output, construct) =>
        {
            Cell<string> titleCell = orderCell.Map(static maybeOrder =>
                maybeOrder.Match(onSome: static order => order.Title, onNone: static () => ""));
            IOneWayBindableValue<string> title = output.BindableFactory.CreateOneWay(titleCell);

            return construct.Construct(viewModelBase => new RowViewModel(viewModelBase, title));
        });
}
```

Don't use the `output` of the list inside `project`. The list asks for its rows after its view model
is complete, and that `output` then throws an `InvalidOperationException`. The
[sample application](sample-app.md) has a complete list with such rows.

`Map` builds a row for a key the first time the key is inside the slice. It keeps the row for a
key that has left until more than `retainedBeyondTheView` keys have left (512 by default), and
then it calls `onEvicted` for the oldest. The number of live view models therefore stays bounded
however long the list is. The helper registers the `MappedItems` with the output, so disposing of
the view model releases the rows that are still in use.

If your rows hold nothing to release, leave `onEvicted` out. The overload without it drops a row
without telling you, as SodaFlow's `Map` without `onEvicted` does. The overload with it doesn't
accept `null`.

The count, the offset, and the rows always agree. A list that you build yourself must never change
after you hand it over, because the control reads it whenever it needs a row. Make a new list for
each change.

### What the control reports

The control reports a `ReportedRange` to the source. Everything in it comes from the same instant.
It holds two ranges:

| Range | What it is |
| --- | --- |
| `Visible` | The positions on screen. A row that is only partly on screen counts. |
| `Constructed` | The positions that the control wants rows for: the visible ones, and more on each side, so that a scroll finds its rows ready. |

Both ranges stay inside the list. When `Constructed` is cut short by the end of the list, the
report also carries `Ahead`: the number of positions past the end that the control would want rows
for if the list had them. It is 0 anywhere else. `CreateVirtualItemsSource` builds the rows of
`Constructed`, and of `Ahead` once the list grows into it, for you. The source that it returns
carries the type of your rows, and your view model can read the report and the rows from it:

```csharp
IVirtualItemsSource<RowViewModel> source = output.CreateVirtualItemsSource(
    collection: collection,
    project: key => RowViewModel.Create(bindingScheduler, collection.StateCell(key)),
    scrollRequestsStream: scrollToStreamSink);

Cell<IReadOnlyList<RowViewModel>> onScreenCell = source.VisibleRowsCell;
Cell<double> firstRowShareCell = source.FirstVisibilityAmountCell;
Cell<double> lastRowShareCell = source.LastVisibilityAmountCell;
Cell<IReadOnlyList<RowViewModel>> builtCell = source.ConstructedRowsCell;
Cell<ReportedRange> reportedCell = source.ReportedCell;
```

| Member | What it is |
| --- | --- |
| `VisibleRowsCell` | The rows on screen, in order. It changes only when a different row shows. |
| `FirstVisibilityAmountCell` | How much of the first of `VisibleRowsCell` is on screen, from 0.0 to 1.0. |
| `LastVisibilityAmountCell` | How much of the last of `VisibleRowsCell` is on screen, from 0.0 to 1.0. |
| `ConstructedRowsCell` | The rows that the control was given. It is the list in `Rows`, with the type of your rows. |
| `ReportedCell` | The last `ReportedRange`. It changes at every step of a scroll. |

Expose the source to the view as an `IVirtualItemsSource`. The typed members are for the view model.
The source can hold more rows than `ConstructedRowsCell`, because `Map` keeps the row of a key that
has scrolled out. If you need every row that exists, collect them in `project` and drop them in
`onEvicted`.

`Visible` holds only rows that are really on screen. If a parent clips part of the list, the rows
it hides are left out. A panel other than `VirtualizingRowPanel` or `VirtualizingStackPanel` is read
as a list from top to bottom. In WPF, a `StackPanel` is read in its own direction too.

The rows sit in one line along the scroll direction, so every visible row is fully on screen
except possibly the first and the last. The report carries those two as `FirstVisibilityAmount` and
`LastVisibilityAmount`, each from 0.0 for none of the row to 1.0 for all of it. A row that is half
scrolled out gives 0.5. When a single row is visible, the two amounts are the same number. The
typed source has a cell for each of them, as shown above.

An amount is measured along the scroll direction, against the part of the list that nothing above it
clips. The amounts change with every pixel, so the control reports at every step of a scroll, also
when the two ranges stay the same.

### When the rows do not come from a collection

Another overload leaves the rows to you. You supply one `Cell<VirtualRows>` that
holds the count, the offset, and the rows, and a `StreamSink<ReportedRange>` that receives each
report of the control. Hold that stream to get the last report, starting from
`ReportedRange.Empty`, and make the rows cell from one lift, so the three always agree:

```csharp
StreamSink<ReportedRange> reportsStreamSink = Stream.CreateSink<ReportedRange>();
Cell<ReportedRange> reportedCell = reportsStreamSink.Hold(ReportedRange.Empty);

IVirtualItemsSource source = output.CreateVirtualItemsSource(
    rowsCell: rowsCell,
    reportedRangesStreamSink: reportsStreamSink,
    scrollRequestsStream: scrollToStreamSink);
```

Build rows for `Constructed`, and stop at your own count. The range is inside the list as the
control knew it, and your list can have changed since. Calm it first, or you will build the rows
again at every step of a scroll:

```csharp
Cell<ItemRange> constructedCell = reportedCell.Map(static range => range.Constructed).Calm();
```

To get a row that is added at the end of the list onto the screen together with the new count, also
build rows for the `Ahead` positions that your count covers. Widen the range before you calm it:

```csharp
Cell<ItemRange> wantedCell =
    reportedCell
        .Map(static range => range.Constructed with { Count = range.Constructed.Count + range.Ahead })
        .Calm();
```

Without that, the row arrives a step later. See
[The control decides how far ahead to ask](#the-control-decides-how-far-ahead-to-ask).

### When every row already exists

If your view model already holds every row, and you want only the virtualization of the row views,
pass the list itself:

```csharp
IVirtualItemsSource<CourseRow> source = output.CreateVirtualItemsSource(rowsCell: coursesCell);
```

`coursesCell` is a `Cell<IReadOnlyList<CourseRow>>`. The row type must be a class. The count is the
count of the list, and the rows start at position 0. `scrollRequestsStream` is optional on this
overload: pass a `Stream<int>` of positions if the view model scrolls. As with the others, don't
change a list after you hand it over. Send a new one.

No row waits for the report here, because the control has them all. The source still keeps the
report, and it carries the type of your rows just as the source of a collection does. Your view
model reads `VisibleRowsCell`, the two amounts, and `ReportedCell` from it in the same way.

`ConstructedRowsCell` differs. The control was given the whole list, so here that cell holds the part
of the list at the positions of `Constructed`, not the list in `Rows`. `VisibleRowsCell` and
`ConstructedRowsCell` change only when a different row object sits at one of their positions. An
edit elsewhere in the list sends a new list and leaves both cells as they were.

If you build the rows for `Constructed` instead, use the overload above, where the sink for the
report is required.

Each overload takes an optional `Stream<Unit>` of clears. See
[Scroll from the view model](#scroll-from-the-view-model).

## The view

In Avalonia:

```xml
<UserControl xmlns:mc="clr-namespace:MorseCode.Controls.UI.Avalonia;assembly=MorseCode.Controls.UI.Avalonia">

    <mc:VirtualizingItemsControl Source="{Binding Source}">
        <mc:VirtualizingItemsControl.ItemTemplate>
            <DataTemplate x:DataType="vm:IRowViewModel">
                <local:RowView />
            </DataTemplate>
        </mc:VirtualizingItemsControl.ItemTemplate>

        <mc:VirtualizingItemsControl.PlaceholderTemplate>
            <DataTemplate>
                <Border Height="48" />
            </DataTemplate>
        </mc:VirtualizingItemsControl.PlaceholderTemplate>
    </mc:VirtualizingItemsControl>

</UserControl>
```

In WPF, the namespace is different, and a `DataTemplate` has no `x:DataType`:

```xml
xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
```

| Property | What it does |
| --- | --- |
| `Source` | The one object that the control reads from and reports to. |
| `PlaceholderTemplate` | What a position shows until its row arrives. |
| `ItemTemplate` | What a row shows, as on any items control. |
| `DisplayMemberBinding` in Avalonia, `DisplayMemberPath` in WPF | With no `ItemTemplate`, the member of each row to show as text, as on any items control. Its rows reuse their views as rows of a XAML `DataTemplate` do. |
| `RecyclesRowViews` | Whether the control keeps the view of a row that leaves the screen and gives it to the next row. `True` by default. See [Row views are reused](#row-views-are-reused). |

In WPF, `ItemTemplateSelector` and `ItemStringFormat` work too, as on any items control.

### Scroll from the view model

A view model asks for a scroll through the `ScrollRequest` of its source, and the view doesn't call
`ScrollIntoView` itself. A request isn't lost when the view model asks before the view is bound,
before the list has laid out, or while the list is hidden. The control keeps the request until it
can use it, scrolls until the row of the position is on screen, and then runs `ScrollHandled` once
with the request it handled. The view model clears the request when it receives the report, and only
if the request is still that one.

A position that has no row yet shows its placeholder after the first scroll. When the rows arrive,
they can be higher than the placeholders and push the position off the screen, so the control
scrolls again once the row is there, and reports the request only then. While the request waits for
its row, the control does not scroll, unless the position leaves the screen on its own, for example
because rows above it got higher: then it scrolls back to it.

A scroll by the user ends that wait, and so does a call of `ScrollIntoView`. Either one is newer
than the request, so the control does not scroll back to the position, and it does not report the
request, because the row never showed. The request stays in the source until the view model clears
it or makes a new one, and only a new request scrolls again. A source that answers late, or never,
thus does not hold the list on the position.

`CreateVirtualItemsSource` takes a `Stream<int>` of positions. The request starts as `None`, and
each position makes it `Some` of a `ScrollRequest`: the position, a number that goes up with every
request, and an attempt, which is 0 here. Only a request [by key](#scroll-to-a-key) can have a later
attempt. A report of that same request clears it. Two requests for one position have different
numbers, so the control scrolls for the second one too.

Every overload takes an optional `Stream<Unit>` of clears. Each firing of it sets the request to
`None`, so the view model can withdraw a request that the control didn't use yet. When a request
comes in one transaction with a clear or a report, the request wins.

Code runs the action with `scrollToAction.Execute(position)`, and a view binds a `Command` to it as it
does to any `ICommand`.

The scroll brings the position into view, as `ScrollIntoView` does. In Avalonia, a `ScrollViewer`
around the control scrolls too when the row is not on its screen, as with a `ListBox`. When the list has
only a placeholder for the position, that happens again when the row arrives, unless the user scrolled
that `ScrollViewer` in between. In WPF, with the default panel, it scrolls only the list itself, and not
a `ScrollViewer` around the control.

These rules hold for every request:

- A request for a position beyond the `TotalCount` of `Rows` waits until the count grows, and it
  stays until then.
  If the list is reloaded later and is long enough by then, the control scrolls to the old position
  at that point, which can surprise the user. Withdraw a request that has gone stale with the
  `clearsStream` argument. A negative position can never apply, so the control reports it at once and
  does not scroll.
- A request made while the list or one of its parents is hidden, such as in a collapsed `Expander`
  or under a panel that a binding hides, waits until the list shows, then scrolls. As with a
  request beyond the count, withdraw it with `clearsStream` if it should not apply by then.
- A new request replaces one that is waiting. The last request wins.
- A request that the view model makes while a report is on its way is kept, also when it is for the
  same position.
- The control reports each request once, and does not scroll for it after that. A change of the
  `TotalCount` of `Rows` before the view model has cleared the request does not scroll again.

Code in the view can call `ScrollIntoView(int)` of the control instead. It scrolls at once, and
scrolls again when the row arrives, as the control does for a request. If the list is hidden, or has
not been laid out yet, the control scrolls when the list shows. Call it on the UI thread, because a
call on another thread throws an `InvalidOperationException`. In Avalonia, call it on a variable of
the type `VirtualizingItemsControl`. Through a variable of the type `ItemsControl` the call scrolls
once, and does nothing while the list can't scroll. Rows that are higher than their placeholders can
then leave the position off the screen. Pass the position, and not the item: the overload that takes
an item comes from `ItemsControl`, and has the same limits. A call while a request is waiting ends
the wait of the request, as a scroll by the user does: the list stays at the position of
`ScrollIntoView` and scrolls again for its row, and the control does not report the request.

### Scroll to a key

A view model usually knows the key of the item it wants to show, not its position, and positions
move when the collection changes. `CreateVirtualItemsSourceByKey` takes a `Stream<TKey>` instead of
a `Stream<int>`, and looks the key up in the collection inside the transaction of the request, after
that transaction's edits. A view model can therefore add an item and scroll to it in one step:

```csharp
StreamSink<OrderId> scrollToStreamSink = Stream.CreateSink<OrderId>();

IVirtualItemsSource source = output.CreateVirtualItemsSourceByKey(
    collection: collection,
    project: key => RowViewModel.Create(bindingScheduler, collection.StateCell(key)),
    onEvicted: static row => row.Dispose(),
    scrollRequestsStream: scrollToStreamSink);
```

The source keeps the key of the request, not a position. While the request waits for the control,
its position follows the key: an edit that moves the item changes the `ScrollRequest` to the new
position and keeps its number, so the control scrolls to where the item is by the time it can
scroll. While the collection doesn't have the key, the request is `None`, and it comes back if the
key does.

Once the user has scrolled away from the request, the list stays where the user put it. An edit that
moves the item, or that removes it and adds it again, does not scroll the list. Request the key
again to scroll to it.

If the item moves or leaves the collection after the control has scrolled, and before the view model
gets the report, the request stays. The control then scrolls again, to where the item is, as soon as
the collection has its key, unless the user has scrolled away by then.

A key that the collection doesn't have once the edits of the request's transaction are applied
makes no request, even if the collection gets the key later. Everything else is the same as with
positions: the request waits for the control, the control reports it, and `clearsStream` withdraws it.

### Bind the row view to its row

When the rows change, the control keeps the container at each position and hands it the new row.
It does not ask the framework for a new container. A XAML `DataTemplate` keeps the view it already
built and gives it the new row as its `DataContext`, so everything the view shows has to come from
a binding. That is how a XAML view normally works, so most views need no change.

It has these consequences:

- In Avalonia, a `FuncDataTemplate` created with `supportsRecycling: true` reuses its view in the
  same way, so it must also read from the data context. One that sets values while it builds the
  view goes on showing the old row. With the default, `supportsRecycling: false`, the template
  builds a new view for every row, and values set while building are correct.
- State that lives in the view and is not bound stays with the position, not with the row. Focus is
  the common case: after a row is removed above it, the focused container shows the next row.
- The same holds for a scroll, because a row that scrolls in gets a view that another row used. See
  [Row views are reused](#row-views-are-reused).
- In Avalonia, `ContainerPrepared` fires when Avalonia makes a container for a position. It does not
  fire when the row at a position changes.

An item that is itself a control, such as a `Button` or a `UserControl`, shows as it is, with its
own content and its own template. `ItemTemplate` does not apply to it. In Avalonia it is its own
container, as in any `ItemsControl`, and Avalonia replaces the container of such a position. In WPF
it shows inside the container of its position.

### Row views are reused

When a row leaves the screen, the control keeps its view and gives it to the next row that scrolls
in. In Avalonia, it does this for a row template that reuses its view: every XAML `DataTemplate`,
and a `FuncDataTemplate` created with `supportsRecycling: true`. If the row template doesn't match
an item, for example a typed template and an item of another type, Avalonia shows that item with a
template it finds itself, and the control doesn't give that view to another row. The same holds for
a list with no `ItemTemplate` and no `DisplayMemberBinding`, whose rows get a template that Avalonia
finds by their type, for example in `DataTemplates`.

A view that another row used keeps any state that isn't bound: a selection in a text box, the scroll
position of an inner list, or a running animation. If a row view has state like that and you can't
bind it, set `RecyclesRowViews` to `False`. Every row that scrolls in then gets a new view. In WPF,
this property sets the `VirtualizingPanel.VirtualizationMode` of the control, so don't set that one.
With a panel of WPF in `ItemsPanel`, such as `VirtualizingStackPanel`, set `RecyclesRowViews` before
the list shows. That panel throws an `InvalidOperationException` when the property changes later.

For performance, keep the row view small: put few controls in it.

### Give the placeholder the height of a row

The default panel gives each placeholder the average height of the rows it has shown, not the
placeholder's own height. The screen then holds as many positions as it would hold rows, and the
list does not grow or shrink when rows replace placeholders. Until the first row arrives, the panel
has only the placeholders to go by, so make the placeholder about as high as a row. A list that runs
from left to right goes by width, so there, make the placeholder about as wide as a row.

If rows differ in height, use a typical height. When rows arrive in place of the placeholders on
screen, the list stays at those positions, however much the heights of the rows differ from each
other and from the placeholder.

With another panel in `ItemsPanel`, the placeholder's own height counts. A placeholder with no
height then looks like many short rows, so the panel asks for far more positions than fit on the
screen, and the view model builds rows nobody can see. See [Choose the panel](#choose-the-panel).

A placeholder that is lower or higher than a row does not make a scroll miss. A scroll request
and `ScrollIntoView` scroll again once the row is there. A placeholder as high as a row avoids that
second scroll.

When the user scrolls the list to its end, the list stays at its end as the placeholders there
become rows. This holds only for an end that the user scrolled to, in the list's own scroll viewer.
When the user stops short of the end, the list stays there. A list that a `ScrollViewer` around the
control scrolls is not kept at its end. Neither is a list that the framework moves away from the end
before the rows arrive.

With no `PlaceholderTemplate`, a placeholder is an empty line of text: it shows nothing, it is as
high as a line of text in your theme, and it is as wide as the font size. A template the size of a
row keeps the scroll bar steadier. Changing `PlaceholderTemplate` while the list is on screen, for
example for a new theme, gives the new template to the placeholders already showing.

### The control decides how far ahead to ask

The control asks for rows beyond the screen, so that a scroll finds them ready. It asks for one
screen of positions on each side, and never fewer than 10. A scroll shows no placeholder when its
step is no longer than that, so a step of one screen, such as Page Down, shows none at any window
size. There is no setting for it.

A row that is added at an end of the list that is on screen does not show as a placeholder first,
when the source is made from a collection. A list that is read at its end while rows arrive, such as
a log, is the usual case. A view model that builds its own rows does the same if it builds rows for
`Ahead` too, as shown in
[When the rows do not come from a collection](#when-the-rows-do-not-come-from-a-collection).

If it builds rows only for `Constructed`, the row comes one step later. With `VirtualizingRowPanel`
or `VirtualizingStackPanel`, no placeholder shows in between. With any other panel, one can.

### Choose the panel

The default `ItemsPanel` is `VirtualizingRowPanel`, which comes with this package. With it, the list
does not jump when rows of different heights arrive, and when a row above the screen changes height,
the rows on screen stay where they are.

Give a list of many rows a limited height, for example with a `Grid` row of `*` or with `MaxHeight`.
A parent such as a `StackPanel`, a `Grid` row of `Auto`, or a `ScrollViewer` around the control gives
the list no limit. The list is then as high as its rows, up to the height of the window, and scrolls
by itself. Where other controls share the window, the end of such a list can be outside it.

That needs the scroll viewer of the list to scroll in the direction of the list. If you set that
scroll bar to `Disabled`, a list with no limit is as high as all its rows. It then makes a container
for every row, and asks your view model for every row. Use that only for a short list.

In a template of your own, the `ItemsPresenter` must be the direct content of the `ScrollViewer`.
With something between them, such as a `Border`, the scroll viewer scrolls the rows as one element,
and the list makes a container for every row, also when its height is limited. Put a border around
the `ScrollViewer`, and a `Margin` on the `ItemsPresenter`.

Give a row whose content loads later, such as a picture, a height from the start, for example with
`MinHeight`. A scroll to rows that have no height yet can go back. To hide rows, leave them out of the
list in the view model. A row that is hidden by giving it no height makes the scroll bar too long.

For a list that runs from left to right, set the panel's `Orientation`:

```xml
<mc:VirtualizingItemsControl.ItemsPanel>
    <ItemsPanelTemplate>
        <mc:VirtualizingRowPanel Orientation="Horizontal" />
    </ItemsPanelTemplate>
</mc:VirtualizingItemsControl.ItemsPanel>
```

In WPF, also set `ScrollViewer.HorizontalScrollBarVisibility="Auto"` on the control. By default, it
shows no horizontal scroll bar, so that the text of a row wraps.

In Avalonia, the panel gives the scroll viewer a snap point for every row, in the direction of the
list, so a scroll can stop at the edge of a row as it does with Avalonia's `VirtualizingStackPanel`.
WPF has no snap points. Set the snap points type on the control, which passes it to its scroll
viewer:

```xml
<mc:VirtualizingItemsControl ScrollViewer.VerticalSnapPointsType="Mandatory" />
```

Use `ScrollViewer.HorizontalSnapPointsType` for a list from left to right. A scroll then snaps to
the start of a row. To snap to the center or the end of a row, set the alignment on the scroll
viewer in the template:

```xml
<Style Selector="mc|VirtualizingItemsControl /template/ ScrollViewer#PART_ScrollViewer">
    <Setter Property="VerticalSnapPointsAlignment" Value="Center" />
</Style>
```

A scroll that snaps to a row the panel has not shown yet can stop a little short of its edge or past
it, and it stays there when that row then shows.

Another virtualizing panel works too. With the `VirtualizingStackPanel` of the framework, the rows
on screen can move when new rows of different heights arrive, and the placeholder must be about as
high as a row.

### Style the control

In Avalonia, the control uses the style of `ListBox`. A style in your application with the selector
`ListBox` also applies to the control. Give the control a class or a name if you need to style it
apart from your list boxes.

In WPF, the control has a default style of its own, with no border and no background. A style for it
has the control as its `TargetType`, and an implicit style for `ListBox` does not apply to it. In a
template of your own, set `CanContentScroll="True"` on the `ScrollViewer`. Without it, the scroll
viewer scrolls the panel as one element, and the panel makes a container for every row.

### Scroll with the keyboard

The Tab key stops on the list, and the keyboard then scrolls it. The list shows the focus visual of
the framework when the focus comes from the keyboard. A row view that can take the focus, such as a
text box, is a tab stop of its own, after the stop on the list.

In Avalonia, the control itself takes the focus, also when the user clicks in it. The arrow keys
scroll by a line, Page Up and Page Down scroll by a page, and Home and End go to the start and the
end of the list. The control does not handle a key that cannot scroll the list any further, or a key
pressed with a modifier, so the key goes on to the parents of the list. Set `Focusable="False"` on
the control to take it out of the tab order.

The same keys scroll the list in Avalonia when the focus is on a control in a row, such as a button,
unless that control uses the key itself. When the row with the focus leaves the screen or the list, the
list takes the focus, so the keyboard goes on scrolling it. The focus doesn't go back when the row
returns. A list with `Focusable="False"` can't take the focus, so no control has it after that. When the
rows are controls that can take the focus themselves, an arrow key moves the focus to the next row
instead.

In WPF, the `ScrollViewer` in the default style takes the focus, and it scrolls as every WPF
`ScrollViewer` does. The arrow keys scroll by a line, and Page Up and Page Down scroll a vertical
list by a page. Ctrl+Home and Ctrl+End go to the top and the bottom, and Home and End alone go to
the left and the right end of a horizontal list. Set `IsTabStop="False"` on the control to take the
list out of the tab order. A row view that can take the focus is still a tab stop. In a template of
your own, set `IsTabStop="{TemplateBinding IsTabStop}"` on the `ScrollViewer` to keep the tab stop.

### Do not set `ItemsSource`

Setting `ItemsSource` throws an `InvalidOperationException`. Set `Source` instead.

## What to expect

- **A fast scroll can show placeholders for a moment.** Only a step longer than one screen shows
  them.
- **The size of the row view matters.** For performance, keep it small. See
  [Row views are reused](#row-views-are-reused).
- **Rows are built on the thread that sends the range.** The view sends it from the UI thread.
  `Map` runs inside the transaction, so a row that is heavy to build holds up that one transaction.
- **Selection is not part of the control.** It is an `ItemsControl` with no selected item. If you
  need selection, keep it in the view model, by key, and show it from the row.
- **An insert above the visible rows moves rows.** The control shows each row at its new position,
  in the container that is already there. The scroll position stays, and the rows on screen shift
  by one. The control does not keep the scroll position on the row that was on screen.
- **A large change of the count resets the list.** The framework then clears its containers and
  makes them again.

## Write a control for the source

Another control can use the same source: a control for a different UI framework, or a different
layout of the rows. [Write a control for the source](write-a-control.md) has the rules that it must
keep.

## Targets and dependencies

The control for Avalonia is in `MorseCode.Controls.UI.Avalonia`, which uses Avalonia 12 on `net10.0`
and later, and Avalonia 11 on earlier targets, as [Packages](packages.md) describes. The control for
WPF is in `MorseCode.Controls.UI.Wpf`, for `net472`, `net8.0-windows`, and `net10.0-windows`.
Reference the one for your framework from the project that holds your views.

`CreateVirtualItemsSource`, `CreateVirtualItemsSourceByKey`, `IVirtualItemsSource`,
`IVirtualItemsSource<TRow>`, `VirtualRows`, `ReportedRange`, `ItemRange`, and `ScrollRequest` are
in `MorseCode.Controls.ViewModels`. Reference it from the project that holds your view models. It
has the same targets as `MorseCode.Mvvm`.

Each control package depends on the view model package. An app that keeps its views and its view
models in one project needs only the first.
