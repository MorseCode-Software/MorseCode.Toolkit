---
title: VirtualizingItemsControl
---

# VirtualizingItemsControl

> [!NOTE]
> This page describes version 0.3.0, which is not yet on nuget.org.

`MorseCode.Controls.UI.Avalonia.VirtualizingItemsControl` shows a long list whose rows are heavy to
build. Avalonia works out which rows are on screen. The control tells your view model, and the view
model builds a row only for those positions. A row that nobody has scrolled to is never built.

It is not a replacement for an Avalonia control. Use it where you would use an `ItemsControl` or a
`ListBox` over a SodaFlow `ReactiveCollection`, and the rows are view models that cost something to
make: they hold bindables, subscriptions, or a query of their own.

The control is made for SodaFlow. It has one property to bind, `Source`, and helper methods that
make the object to bind it to: `CreateVirtualItemsSource`, and `CreateVirtualItemsSourceByKey` for
scroll requests by key. The sections below show them.

They come in two packages. The control is in `MorseCode.Controls.UI.Avalonia`. The helpers, and
every type your view model touches, are in `MorseCode.Controls.ViewModels`, which has no
dependency on Avalonia. So the project that holds your view models does not need one either.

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

The control reports through bindable actions rather than by writing a value. An action does nothing
once its view model has been disposed, so a view that is still on screen after its view model is
gone can go on reporting without an error.

The count of the whole list travels inside `Rows` rather than as a value of its own, so a change of
both reaches the control as one update and the control never shows a count with the rows of a
different instant.

The control follows the source only while it is in a visual tree. When the view leaves the tree, as
it does when a tab closes or a page navigates away, the control removes its handlers from the
source. A view model that outlives its view therefore does not keep the view alive. When the view
returns to a tree, the control reads the source again and catches up with whatever changed. If the
control is reusing row views, which it does by default for a XAML `DataTemplate`, each row on screen
also keeps its view, so the return builds no new ones.

## The view model

`CreateVirtualItemsSource` makes the source from a `ReactiveCollection`. It slices the collection
with the range that the control wants rows for, builds the rows with `Map`, and counts the keys. It
is an extension method of the `IOutput` that `ViewModelBase.CreateBase` gives your `Create` method,
in `MorseCode.Controls.ViewModels`:

```csharp
StreamSink<int> scrollTo = Stream.CreateSink<int>();

IVirtualItemsSource source = output.CreateVirtualItemsSource(
    collection: collection,
    project: key => new RowViewModel(key, /* bindables built from collection.StateCell(key) */),
    onEvicted: static row => row.Dispose(),
    scrollRequests: scrollTo);

IBindableAction<int> scrollToAction = output.BindableFactory.CreateBindableAction(scrollTo);
```

Expose `source` on your view model interface.

`Map` builds a row for a key the first time the key is inside the slice. It keeps the row for a
key that has left until more than `retainedBeyondTheView` keys have left (512 by default), and
then it calls `onEvicted` for the oldest. Scrolling back over rows you have just seen is free, and
the number of live view models stays bounded however long the list is. The helper registers
the `MappedItems` with the output, so disposing of the view model releases the rows that are still
in use. You cannot forget it.

If your rows hold nothing to release, leave `onEvicted` out. The overload without it drops a row
without telling you, as SodaFlow's `Map` without `onEvicted` does. The overload with it doesn't
accept `null`.

The count, the offset, and the rows come from one cell, so they always agree. The rows are the list
that `Map` gives, passed on without a copy. The control reads that list when it needs a row, and not when it
receives the value, so a list that you build yourself must never change after you hand it over.
Make a new list for each change.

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
    project: key => new RowViewModel(key),
    scrollRequests: scrollTo);

Cell<IReadOnlyList<RowViewModel>> onScreen = source.VisibleRows;
Cell<double> firstRowShare = source.FirstVisibilityAmount;
Cell<double> lastRowShare = source.LastVisibilityAmount;
Cell<IReadOnlyList<RowViewModel>> built = source.ConstructedRows;
Cell<ReportedRange> reported = source.Reported;
```

| Member | What it is |
| --- | --- |
| `VisibleRows` | The rows on screen, in order. It changes only when a different row shows. |
| `FirstVisibilityAmount` | How much of the first of `VisibleRows` is on screen, from 0.0 to 1.0. |
| `LastVisibilityAmount` | How much of the last of `VisibleRows` is on screen, from 0.0 to 1.0. |
| `ConstructedRows` | The rows that the control was given. It is the list in `Rows`, with the type of your rows. |
| `Reported` | The last `ReportedRange`. It changes at every step of a scroll. |

Expose the source to the view as an `IVirtualItemsSource`. The typed members are for the view model.
The source can hold more rows than `ConstructedRows`, because `Map` keeps the row of a key that has
scrolled out. If you need every row that exists, collect them in `project` and drop them in
`onEvicted`.

`Visible` holds only rows that are really on screen. If a parent clips part of the list, the rows
it hides are left out, even though the panel can still keep containers for them. A panel other than
`VirtualizingRowPanel` or `VirtualizingStackPanel` is read as a list from top to bottom.

The rows sit in one line along the scroll direction, so every visible row is fully on screen
except possibly the first and the last. The report carries those two as `FirstVisibilityAmount` and
`LastVisibilityAmount`, each from 0.0 for none of the row to 1.0 for all of it. A row that is half
scrolled out gives 0.5. When a single row is visible, the two amounts are the same number. The
typed source has a cell for each of them, as shown above.

An amount is measured along the scroll direction, against the part of the list that nothing above
it clips. Because the amounts change with every pixel, the control reports at every step of a
scroll. The two ranges change far less often. `CreateVirtualItemsSource` on a collection sends no
rows for a report that leaves `Constructed` as it was.

### When the rows do not come from a collection

Another overload leaves the rows to you. You supply one `Cell<VirtualRows>` that
holds the count, the offset, and the rows, and a `StreamSink<ReportedRange>` that receives each
report of the control. Hold that stream to get the last report, starting from
`ReportedRange.Empty`, and make the rows cell from one lift, so the three always agree:

```csharp
StreamSink<ReportedRange> reports = Stream.CreateSink<ReportedRange>();
Cell<ReportedRange> reported = reports.Hold(ReportedRange.Empty);

IVirtualItemsSource source = output.CreateVirtualItemsSource(
    rows: rows,
    reportedRanges: reports,
    scrollRequests: scrollTo);
```

Build rows for `Constructed`, and stop at your own count. The range is inside the list as the
control knew it, and your list can have changed since. Calm it first, or you will build the rows
again at every step of a scroll:

```csharp
Cell<ItemRange> constructed = reported.Map(static range => range.Constructed).Calm();
```

To get a row that is added at the end of the list onto the screen together with the new count, also
build rows for the `Ahead` positions that your count covers. Widen the range before you calm it:

```csharp
Cell<ItemRange> wanted =
    reported
        .Map(static range => range.Constructed with { Count = range.Constructed.Count + range.Ahead })
        .Calm();
```

Without that, the row arrives a step later. See
[The control decides how far ahead to ask](#the-control-decides-how-far-ahead-to-ask).

### When every row already exists

If your view model already holds every row, and you want only the virtualization of the row views,
pass the list itself:

```csharp
IVirtualItemsSource<CourseRow> source = output.CreateVirtualItemsSource(rows: courses);
```

`courses` is a `Cell<IReadOnlyList<CourseRow>>`. The row type must be a class, so the list goes to
the control without a copy. The count is the count of the list, and the rows start at position 0.
`scrollRequests` is optional on this overload: pass a `Stream<int>` of positions if the view model
scrolls. As with the others, don't change a list after you hand it over. Send a new one.

No row waits for the report here, because the control has them all. The source still keeps the
report, and it carries the type of your rows just as the source of a collection does. Your view
model reads `VisibleRows`, the two amounts, and `Reported` from it in the same way.

`ConstructedRows` differs. The control was given the whole list, so here that cell holds the part
of the list at the positions of `Constructed`, not the list in `Rows`. `VisibleRows` and
`ConstructedRows` change only when a different row object sits at one of their positions. An edit
elsewhere in the list sends a new list and leaves both cells as they were.

If you build the rows for `Constructed` instead, use the overload above, where the sink for the
report is required.

Each overload takes an optional `Stream<Unit>` of clears. See
[Scroll from the view model](#scroll-from-the-view-model).

## The view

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

| Property | What it does |
| --- | --- |
| `Source` | The one object that the control reads from and reports to. |
| `PlaceholderTemplate` | What a position shows until its row arrives. |
| `ItemTemplate` | What a row shows, as on any items control. |
| `DisplayMemberBinding` | With no `ItemTemplate`, the member of each row to show as text, as on any items control. Its rows reuse their views as rows of a XAML `DataTemplate` do. |
| `RecyclesRowViews` | Whether the control keeps the view of a row that leaves the screen and gives it to the next row, for a row template that reuses its view. `True` by default. See [The row view decides what a scroll costs](#the-row-view-decides-what-a-scroll-costs). |

### Scroll from the view model

A view model asks for a scroll through the `ScrollRequest` of its source, and the view doesn't call
`ScrollIntoView` itself. The request is a value and not an event, so it isn't lost when the view
model asks before the view is bound, before the list has laid out, or while the list is hidden. The
control keeps the request until it can use it, scrolls until the row of the position is on screen,
and then runs `ScrollHandled` once with the request it handled. The view model clears the request
when it receives the report, and only if the request is still that one.

A position that has no row yet shows its placeholder after the first scroll. When the rows arrive,
they can be higher than the placeholders and push the position off the screen, so the control
scrolls again once the row is there, and reports the request only then. While the request waits for
its row, the control does not scroll, unless the position leaves the screen on its own, for example
because rows above it got higher: then it scrolls back to it.

A scroll by the user ends that wait, and so does a call of `ScrollIntoView`. Either one is newer
than the request, so the control does not scroll back to the position, and it does not report the
request, because the row never showed. The request stays in the source until the view model clears
it or makes a new one, and a new request scrolls again. A source that answers late, or never, thus
does not hold the list on the position.

`CreateVirtualItemsSource` takes a `Stream<int>` of positions. The request starts as `None`, and
each position makes it `Some` of a `ScrollRequest`: the position, and a number that goes up with
every request. A report of that same request clears it. The graph behind it is an `Accum` over the
positions, the clears, and the reports. You don't make the sink for the reports, because it is
always the same.

The number is what makes a repeat work. Two requests for one position are different values, so the
control scrolls for the second one even if it never saw the request go back to `None` in between.
That happens when the second request arrives before the binding thread has delivered the clear of
the first. The number also means that a report still on its way can't clear a newer request for
the same position.

Every overload takes an optional `Stream<Unit>` of clears. Each firing of it sets the request to
`None`, so the view model can withdraw a request that the control didn't use yet. When a request
comes in one transaction with a clear or a report, the request wins.

Code runs the action with `scrollToAction.Execute(position)`, and a view binds a `Command` to it as it
does to any `ICommand`.

The request is a position and not an item, because the control has a row only for the positions
that are on screen. The scroll brings the position into view, as `ScrollIntoView` does.

These rules hold for every request:

- A request for a position beyond the `TotalCount` of `Rows` waits until the count grows, and it
  stays until then.
  If the list is reloaded later and is long enough by then, the control scrolls to the old position
  at that point, which can surprise the user. Withdraw a request that has gone stale with the
  `clears` stream. A negative position can never apply, so the control reports it at once and does
  not scroll.
- A request made while the list or one of its parents is hidden, such as in a collapsed `Expander`
  or under a panel bound to `IsVisible`, waits until the list shows, then scrolls. As with a
  request beyond the count, withdraw it with `clears` if it should not apply by then.
- A new request replaces one that is waiting. The last request wins.
- A request that the view model makes while a report is on its way is kept. The report names the
  request it handled, position and number, and the view model clears the request only if it is
  still that one. A new request for the same position has a new number, so the report does not
  clear it.
- The control reports each request once, and does not scroll for it after that. A change of the
  `TotalCount` of `Rows` before the view model has cleared the request does not scroll again.

Code in the view can call `ScrollIntoView(int)` of the control instead. It scrolls at once, and
scrolls again when the row arrives, as the control does for a request. The method hides the one
of `ItemsControl`, which Avalonia does not make virtual, so call it on a variable of the type
`VirtualizingItemsControl`. Through a variable of the type `ItemsControl` the call scrolls once,
and rows that are higher than their placeholders can leave the position off the screen. A call while
a request is waiting ends the wait of the request, as a scroll by the user does: the list stays at
the position of `ScrollIntoView` and scrolls again for its row, and the control does not report the
request.

### Scroll to a key

A view model usually knows the key of the item it wants to show, not its position, and positions
move when the collection changes. `CreateVirtualItemsSourceByKey` takes a `Stream<TKey>` instead of
a `Stream<int>`, and looks the key up in the collection inside the transaction of the request, after
that transaction's edits. A view model can therefore add an item and scroll to it in one step:

```csharp
StreamSink<OrderId> scrollTo = Stream.CreateSink<OrderId>();

IVirtualItemsSource source = output.CreateVirtualItemsSourceByKey(
    collection: collection,
    project: key => new RowViewModel(key, /* ... */),
    onEvicted: static row => row.Dispose(),
    scrollRequests: scrollTo);
```

The source keeps the key of the request, not a position. While the request waits for the control,
its position follows the key: an edit that moves the item changes the `ScrollRequest` to the new
position and keeps its number, so the control scrolls to where the item is by the time it can
scroll. While the collection doesn't have the key, the request is `None`, and it comes back if the
key does.

The report of the control clears the request only if it names the request's number and the position
the key has when the report arrives. A report that names the position from before an edit means the
control scrolled to where the item was, so the source keeps the request and gives it the next
number. That is a new value, so the control scrolls to where the item is and reports again. The
same goes for a report that arrives while the collection doesn't have the key: the request stays
`None`, and it comes back with a new number if the key does.

A key that the collection doesn't have once the edits of the request's transaction are applied
makes no request, even if the collection gets the key later. Everything else is the same as with
positions: the request waits for the control, the control reports it, and `clears` withdraw it. The
method has its own name rather than being an overload, because a collection keyed by `int` would
make the two overloads indistinguishable.

### Bind the row view to its row

When the rows change, the control keeps the container at each position and hands it the new row.
It does not ask Avalonia for a new container. A XAML `DataTemplate` keeps the view it already
built and gives it the new row as its `DataContext`, so everything the view shows has to come from
a binding. That is how a XAML view normally works, so most views need no change.

The control does this so that the panel keeps each container where it is. Avalonia's
`VirtualizingStackPanel`, for one, estimates its position from an average row height when it loses
every container on screen, and after a jump that estimate can be a different part of the list.

It has these consequences:

- A `FuncDataTemplate` created with `supportsRecycling: true` reuses its view in the same way, so
  it must also read from the data context. One that sets values while it builds the view goes on
  showing the old row. With the default, `supportsRecycling: false`, the template builds a new view
  for every row, and values set while building are correct.
- State that lives in the view and is not bound stays with the position, not with the row. Focus is
  the common case: after a row is removed above it, the focused container shows the next row.
- The same holds for a scroll. A row that scrolls in gets a view that another row used, as
  [The row view decides what a scroll costs](#the-row-view-decides-what-a-scroll-costs) describes.
  A selection in a text box, the scroll position of an inner list, or a running animation comes
  with it. If a row view has state like that and you can't bind it, set `RecyclesRowViews` to
  `False`.
- `ContainerPrepared` fires when Avalonia makes a container for a position. It does not fire when
  the row at a position changes.

An item that is itself a `Control` is its own container, so the control cannot hand it a different
item. Avalonia replaces the container of such a position, as it does in any `ItemsControl`. The
control leaves such an item as it is: a `Button` or a `UserControl` shows its own content with its
own template, and `ItemTemplate` does not apply to it.

### The row view decides what a scroll costs

The control itself is cheap. With a row view that is a single `TextBlock`, one step of a scroll
takes a millisecond or less on the UI thread, where a frame at 120 Hz has 8.3 ms. What a scroll
costs is the row view.

Avalonia reuses the container of a row that scrolls out, but it takes the view out of that
container. Left to itself, every row that scrolls in would get a new view from the row template,
and the view that scrolled out would be garbage. The control keeps that view instead and hands it
to the next row that scrolls in, so a scroll builds no views. It does this for a row template that
reuses its view: every XAML `DataTemplate`, and a `FuncDataTemplate` created with
`supportsRecycling: true`. It keeps only views that the row template built. If the row template
doesn't match an item, for example a typed template and an item of another type, Avalonia shows
that item with a template it finds itself, and the control doesn't hand that view to another row.

The view that is handed over still has to be attached, styled, and measured before the frame can
draw. So the cost still grows with what is in a row, and with how many rows arrive in a frame.

These numbers come from a test with no screen on .NET 10. The list shows 20 rows of 40 px, and each
case scrolls 600 frames down and 600 back. A frame is late when its work on the UI thread took more
than 8.3 ms. The speeds assume 120 frames each second.

| Row view | Allocated for each row that scrolls in | Late frames of 600 at 3,000 px/s | Late frames of 600 at 12,000 px/s |
| --- | --- | --- | --- |
| One `TextBlock`, built in code | about 30 KB | 0 to 2 | 0 to 3 |
| A picture, two lines of text, a value, and a button, in XAML | about 125 KB | 0 to 4 | 8 to 31 |
| The same with four more columns of text, a check box, a progress bar, and two more buttons | about 310 KB | 25 to 56 | 96 to 206 |

The middle row is 12 visuals once Avalonia has applied the control templates, and the last one is
43. For the middle row the typical frame stays far inside the budget, at under 2 ms even at 12,000
px/s. Most of its late frames are garbage collections.

With `RecyclesRowViews` set to `False`, every row that scrolls in gets a new view. The same runs
then allocated about 40 KB, 200 KB, and 650 KB for each row. The middle row had 12 to 33 late
frames at 3,000 px/s and 53 to 107 at 12,000 px/s.

What follows from that:

- Keep the row view small. The number of visuals in a row moves every number in the table, and
  nothing else in your hands does.
- A row that changes while it stays on screen is cheaper again than one that scrolls in, because
  its view never leaves the tree, as [Bind the row view to its row](#bind-the-row-view-to-its-row)
  describes. For the middle row that is about 50 KB against 125 KB.
- Treat the numbers as a guide. They are the work before a frame is drawn, on one machine, and they
  leave out the drawing itself. The times vary from run to run. The allocations do not.

### Give the placeholder the height of a row

The default panel gives each placeholder the average height of the rows it has shown, not the
placeholder's own height. The screen then holds as many positions as it would hold rows, and the
list does not grow or shrink when rows replace placeholders. Until the first row arrives, the panel
has only the placeholders to go by, so make the placeholder about as high as a row. A list that runs
from left to right goes by width, so there, make the placeholder about as wide as a row.

If rows differ in height, use a typical height. Each row sits at the sum of the heights of the rows
before it, and a row that has not been on screen yet counts at the average. When rows arrive in
place of the placeholders on screen, the list stays at those positions, however much the heights of
the rows differ from each other and from the placeholder.

With another panel in `ItemsPanel`, the placeholder's own height counts. A placeholder with no
height then looks like many short rows, so Avalonia asks for far more positions than fit on the
screen, and the view model builds rows nobody can see. See [Choose the panel](#choose-the-panel).

A placeholder that is lower or higher than a row does not make a scroll miss. A scroll request
and `ScrollIntoView` scroll again once the row is there. A placeholder as high as a row avoids that
second scroll.

When the user scrolls the list to its end, the list stays at its end as the placeholders there
become rows. This holds only for an end that the user scrolled to, in the list's own scroll viewer.
When the user stops short of the end, the list stays there, even with a panel that moves the offset
to the end while it lays out placeholders that are lower than the rows. A list that a `ScrollViewer` around the control scrolls is not kept at
its end. Neither is a list that Avalonia moves away from the end before the rows arrive.

With no `PlaceholderTemplate`, a placeholder is an empty line of text: it shows nothing, it is as
high as a line of text in your theme, and it is as wide as the font size. That keeps Avalonia from
the problem above in a list that runs either way, but a template the size of a row keeps the scroll
bar steadier. Changing `PlaceholderTemplate` while the list is on screen, for example for a new
theme, gives the new template to the placeholders already showing.

### The control decides how far ahead to ask

The control asks for rows beyond the screen, so that a scroll finds them ready. It asks for one
screen of positions on each side, and never fewer than 10. A scroll shows no placeholder when its
step is no longer than that, so a step of one screen, such as Page Down, shows none at any window
size. There is no setting for it.

A row that is added at an end of the list that is on screen does not show as a placeholder first.
A source made from a collection delivers the row together with the new count, because its slice
reaches past the end of the list by `Ahead` positions. A list that is read at its end while rows
arrive, such as a log, is the usual case. A view model that builds its own rows does the same if it
builds rows for `Ahead` too, as shown in
[When the rows do not come from a collection](#when-the-rows-do-not-come-from-a-collection).

If it builds rows only for `Constructed`, it gets there in two steps: the control reports again as
soon as it sees the new count, and the view model answers with the row. With `VirtualizingRowPanel`
or `VirtualizingStackPanel` that happens before the next layout, so no placeholder shows. With any
other panel, the second report can wait for a layout, and that layout shows a placeholder at the new
position.

### Choose the panel

The default `ItemsPanel` is `VirtualizingRowPanel`, which comes with this package. It keeps the
height of every row it has shown and puts each row at the sum of the heights of the rows before it.
A row it has not shown counts at the average height. So the list does not jump when rows of
different heights arrive, and when a row above the screen changes height, the rows on screen stay
where they are.

For a list that runs from left to right, set the panel's `Orientation`:

```xml
<mc:VirtualizingItemsControl.ItemsPanel>
    <ItemsPanelTemplate>
        <mc:VirtualizingRowPanel Orientation="Horizontal" />
    </ItemsPanelTemplate>
</mc:VirtualizingItemsControl.ItemsPanel>
```

The panel gives the scroll viewer a snap point for every row, in the direction of the list, so a
scroll can stop at the edge of a row as it does with Avalonia's `VirtualizingStackPanel`. Set the
snap points type on the control, which passes it to its scroll viewer:

```xml
<mc:VirtualizingItemsControl ScrollViewer.VerticalSnapPointsType="Mandatory" />
```

Use `ScrollViewer.HorizontalSnapPointsType` for a list from left to right. The template the control
borrows from `ListBox` passes the type and not the alignment, so a scroll snaps to the start of a
row. To snap to the center or the end of a row, set the alignment on the scroll viewer in the
template:

```xml
<Style Selector="mc|VirtualizingItemsControl /template/ ScrollViewer#PART_ScrollViewer">
    <Setter Property="VerticalSnapPointsAlignment" Value="Center" />
</Style>
```

A row the panel has not shown yet counts at the average height, so a scroll that snaps to one of
those rows can stop a little short of its edge or past it. The scroll stays where it stopped when
that row then shows, because the panel does not snap a second time. The snap points are always
irregular: setting `AreVerticalSnapPointsRegular` or `AreHorizontalSnapPointsRegular` to `false`
does nothing, and setting either to `true` throws a `NotSupportedException`.

Another virtualizing panel works too. Avalonia's `VirtualizingStackPanel` finds the first row to
show from an average height, so with rows of different heights, the rows on screen can move when
new rows arrive, and the placeholder must be about as high as a row.

### The control uses the style of `ListBox`

The control borrows the template of `ListBox`, which gives it a scroll viewer. As a result, a style
in your application with the selector `ListBox` also applies to the control. Give the control a
class or a name if you need to style it apart from your list boxes.

### Do not set `ItemsSource`

The control gives Avalonia its own list, one position per item. Setting `ItemsSource` throws an
`InvalidOperationException`. Set `Source` instead.

## What to expect

- **A fast scroll can show placeholders for a moment.** The range goes to the view model, the
  graph runs, and the rows come back through the binding scheduler. That takes a little time. The
  control asks one screen ahead, so only a step longer than a screen shows them.
- **A heavy row view makes a fast scroll drop frames.** The control reuses the views, but each one
  is attached and styled again as it scrolls in.
  [The row view decides what a scroll costs](#the-row-view-decides-what-a-scroll-costs) has the
  measurements.
- **Rows are built on the thread that sends the range.** The view sends it from the UI thread.
  `Map` runs inside the transaction, so a row that is heavy to build holds up that one transaction.
- **Selection is not part of the control.** It is an `ItemsControl` with no selected item. If you
  need selection, keep it in the view model, by key, and show it from the row.
- **An insert above the visible rows moves rows.** The control shows each row at its new position,
  in the container that is already there. The scroll position stays, and the rows on screen shift
  by one. Avalonia does not keep the scroll position on the row that was on screen.
- **A change of the count by more than 512 positions resets the list.** Avalonia clears its
  containers and makes them again, which is cheaper than an event for every position.

## Write a control for the source

`IVirtualItemsSource` and everything in it are public, and nothing in them depends on Avalonia, so
another control can drive the same view models: a control for a different UI framework, or a
different layout of the rows. `VirtualizingItemsControl` uses only the public surface. A control of
your own has to keep the same rules for the view models to work with it.

Reading the rows:

- Read `Rows` when you attach, and again on each `PropertyChanged`. Take the count, the offset, and
  the rows from one value, and apply them in one update.
- Show the row at index `p - Offset` of `Items` at position `p`, and a placeholder at any position
  the items do not cover. The rows can answer an earlier report, so do not expect them to cover the
  range you reported last.
- Read a row from `Items` when you need it. The view model never changes a list after it hands it
  over.

Reporting:

- Run `RangeReported` whenever the report changes, and not with a report equal to the last one. The
  action does not drop duplicates, so compare before you run it. Compare a new source with
  `ReportedRange.Empty`, which is where every source starts.
- Keep `Visible` and `Constructed` inside the list as you know it, with `Constructed` covering
  `Visible`, and put the positions you want past the end in `Ahead`.
- Report again when the count in `Rows` changes, even if no container changed. The ranges stop at
  the count, so a new count can change them. Without this, the row of a new position comes only
  with the next scroll.
- Do not report a smaller range just because you have no containers for a moment, as after the
  items change and before the next layout. The view model would drop rows that are on screen, the
  rows would change again, and the cycle would not stop. Keep the last report until the containers
  are back. Only a list that is empty, or that has just stopped being empty, needs a new report
  then.
- Expect the view model to build rows inside the action. It builds them in the transaction of the
  report, on the thread that runs the action, so a row that is heavy to build holds up that thread.
  `VirtualizingItemsControl` runs it on the UI thread.

Scrolling:

- Scroll to the position of each `ScrollRequest` value until its row is in view, then run
  `ScrollHandled` once with that value. Each request has a number of its own, so two requests for
  the same position are different values. A source that scrolls by key can move a waiting request
  to a new position and keep its number. That is a new value too, so scroll to the position of the
  value you have each time you scroll, and report that value. If your report names a position the
  key has left, that source keeps the request and gives it a new number. Treat it as any new value:
  scroll for it and report it.
- Do not report a request while its position shows a placeholder. The rows that arrive can have
  another size and move the position off the screen, so scroll again after the row is there and
  laid out, and report then. While you wait for the row, scroll again only if the position has
  left the screen, and not at every layout.
- Stop waiting for a request when the user scrolls, and do not report it then. Tell a scroll by the
  user from the moves of the layout: a change of the offset that comes with a change of the extent
  or the viewport, or after a change of a container, is not the user's. The request stays in the
  source, so only a new value scrolls again.
- Mark the request as handled before you run `ScrollHandled`. The view model can clear or replace
  it while the action runs, and that new value must not be marked as handled.
- Let a position past the end of the list wait until the count reaches it. A negative position can
  never apply, so report it without scrolling.
- Let a request wait while your control or one of its parents is hidden, and scroll when the control
  shows. Do not run `ScrollHandled` before that scroll. A view model can ask while the list is in a
  collapsed `Expander` or under a panel bound to `IsVisible`, and it expects the request to apply
  once the list is on screen, as it does with `VirtualizingItemsControl`.

Lifetime:

- Remove your handlers from `Rows` and `ScrollRequest` when the control leaves the visual tree, and
  read both values again when it returns. A view model that outlives its view then does not keep the
  view alive.

## Targets and dependencies

The control is in `MorseCode.Controls.UI.Avalonia`, which targets `net8.0` and `net10.0`, as
Avalonia 12 does, and `net9.0`, for Avalonia 11, as [Packages](packages.md) describes. Reference
it from the project that holds your views.

`CreateVirtualItemsSource`, `CreateVirtualItemsSourceByKey`, `IVirtualItemsSource`,
`IVirtualItemsSource<TRow>`, `VirtualRows`, `ReportedRange`, `ItemRange`, and `ScrollRequest` are
in `MorseCode.Controls.ViewModels`. Reference it from the project that holds your view models. It
has the same targets as `MorseCode.Mvvm`. It depends on SodaFlow, `SodaFlow.Bindable.ObjectModel`,
`SodaFlow.Collections`, `SodaFlow.Functional`, and `MorseCode.Mvvm`, each up to its next breaking
version: `MorseCode.Mvvm` from 0.3.0 and below 0.4.0 and its prereleases. See
[Version ranges](packages.md#version-ranges). The source is made of SodaFlow bindable values, and
`CreateVirtualItemsSource` works with the `IOutput` of a `ViewModelBase`.

The control package depends on the view model package. An app that keeps its views and its view
models in one project needs only the first.
