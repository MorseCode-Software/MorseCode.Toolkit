# Contributing to MorseCode.Toolkit

This file is for people who work on the toolkit itself: how to build and test it, what the published
documentation holds, and how parts of the packages work inside. To use the toolkit, start with the
[documentation](https://morsecode-software.github.io/MorseCode.Toolkit/) instead. To release a
package, follow [RELEASING.md](RELEASING.md).

## Building and testing

```bash
dotnet build src/MorseCode.Toolkit.slnx --configuration Release -warnaserror
```

```bash
dotnet test --solution src/MorseCode.Toolkit.slnx
```

A test project runs its tests on each framework it targets. To run them on one, name the project and
the framework:

```bash
dotnet test --project src/MorseCode.Mvvm.Tests/MorseCode.Mvvm.Tests.csproj -f net8.0
```

The build needs Windows, because `MorseCode.Controls.UI.Wpf` and its tests do.

The full CI build is in `build.cake`: restore, build, test with coverage, pack, check the published
packages against the new ones, run the analyzers on the oldest Roslyn they support, and inspect. It
runs locally with:

```bash
dotnet tool restore
```

```bash
dotnet cake
```

One target runs alone with `--target`. `Inspect-Code` is the one to run before a push, because CI
fails on a finding of any severity:

```bash
dotnet cake --target=Inspect-Code
```

The rule set is `src/MorseCode.Toolkit.sln.DotSettings`. The copy beside each sample must be
byte-identical to it, and the build checks that. SodaFlow holds the same rules, so a change to one
goes to the other by hand.

Each project restores through a committed `packages.lock.json`. A change to a `PackageReference` is
not done until the lock file that the restore rewrites is committed with it.

The samples have solutions of their own and use the published packages. See
[samples/README.md](samples/README.md). To build the documentation site, follow
[docs/README.md](docs/README.md).

### Test conventions

- The tests of the Avalonia controls run in one headless application, `TestApplication`, which
  starts before the first test. A test that touches a control runs through `TestApplication.Run`.
- `MorseCode.Controls.UI.Avalonia.Tests` runs on net10.0 against Avalonia 12, and on net472,
  net6.0, and net8.0 against Avalonia 11. The tests that count allocated memory do not run on net472,
  which has no method for that count.
- `MorseCode.Controls.ViewModels.NetStandardClient` is a small netstandard2.0 library, and not a test
  project. `MorseCode.Controls.ViewModels.Tests` runs it with the net6.0, net8.0, and net472 builds
  of the package, as NuGet does for an app that uses a netstandard2.0 library of view models. When
  you add a property with an `init` accessor to a public type of the package, set it there too.
- Each WPF test makes a `DispatcherThread`, which runs a real dispatcher on a thread of its own.
- The analyzer tests load a recent Roslyn. The programs `MorseCode.Analyzers.RoslynFloor` and
  `MorseCode.Analyzers.RoslynFloor.CSharp12` run the analyzers on the oldest ones they support, and
  are not test projects. `dotnet cake --target=Verify-Roslyn-Floor` runs both.

## The bar for published documentation

The published documentation is for people who use the toolkit. It is:

- the pages under `docs/`, which the documentation site publishes;
- the XMLDoc of every public member, which builds the API reference and is what IntelliSense shows;
- the root `README.md`;
- the README of each package, which is its page on NuGet.

A user wants the public API and how to use it in practice, and trusts that the library is correct
and optimized. Hold every change to those files, as its author and as its reviewer, to these rules:

1. **The current state only.** Say what the library does now. No history ("used to", "no longer",
   "as before"). The release notes record what changed.
2. **No performance characteristics of any kind.** No figures (bytes, milliseconds, percentages,
   tables), and no qualitative claims either: "cheap", "free", "without a copy", "the most expensive
   part". They describe an implementation that can change.
3. **Advice that cost motivates stays, briefly.** Give the advice and a short mention that it is for
   performance, with no figure and no mechanism: "For performance, keep the row view small."
4. **No design decisions.** No reason a design was chosen, no alternative that was considered or
   left out, and no comparison with another idiom that exists to justify the design. To say that
   something does not exist is fine where a user would look for it ("There is no setting for it."),
   without the reason.
5. **At most one sentence of reason**, and only where it matters to the user: a rule that would
   otherwise look arbitrary.
6. **No internals that a user cannot act on**: internal types and members, how a type is built
   inside, internal limits, and repository, test, CI, and build details. Behavior that a user
   observes stays, within rule 7.
7. **No failure behavior that works as a user would expect.** A failure is not the normal workflow,
   so do not say what the library does after one, such as what it still releases when a constructor
   throws. Keep only what a user must act on: an exception that a wrong call gives and how to avoid
   it, a handler that the user supplies, and behavior after a failure that a user would not expect.

Keep everything a user acts on: what a call does and guarantees, the threading rules for their own
code, what can go wrong and what to do about it, as rule 7 says, and examples.

The page of an analyzer rule keeps the one reason for the rule, because a user decides by it whether
to turn the rule on.

A page can describe a version before nuget.org lists it. Such a page says so in a note under its
title, or marks the behavior with a phrase such as "From version x.y.z". That is not history: it
tells a user what the version they can install does. [RELEASING.md](RELEASING.md#after-a-release)
says when each mark comes out.

What comes out of a published page goes to a file that is not published:

- A design reason, an internal mechanism, a cost, a measured figure, or failure behavior that rule 7
  takes out goes to this file, in the section on that part of the toolkit, or to the README beside
  something that is not a package, such as the docs site or the samples.
- A reason in the XMLDoc of a member becomes an ordinary `//` comment beside the code it explains.

SodaFlow holds its documentation to the same rules, in its own `CONTRIBUTING.md`.

## View models inside the library

The [View models](docs/docs/view-models.md) and [Disposal](docs/docs/disposal.md) pages give what a
user relies on.

### INotifyPropertyChanged

`IViewModel` includes `INotifyPropertyChanged`, and the `PropertyChanged` of `ViewModelBase` never
occurs and keeps no handler. The interface is there only because of WPF. For a binding source that
does not implement it, WPF watches the source through a `PropertyDescriptor`, and that watcher keeps
the source alive after the view closes. Implementing the interface prevents the leak. **Do not
remove the interface or the event.**

### Registrations

- `Dispose` releases the last registration first. A registration can only use something that already
  exists, so what it uses was normally registered before it, and stops after it. A loop is the
  exception, and no fixed order suits every loop.
- A null registration is refused at the call to `AddListener` or `AddDisposable`. `Dispose` makes a
  `Disposable.Composite` of the registrations, which refuses a null entry, so one that reached
  `Dispose` would stop the release of every entry, far from the mistake.
- The methods of `BindableFactory` check that the registrations are open before they make the
  object, so a refused call attaches nothing to the graph. When the registrations close on another
  thread while the object is being made, the method disposes the object and fails.
- A refused registration does not disturb the others: `Dispose` still releases the entries that were
  accepted.
- **When a registration throws, `Dispose` still releases the others.** The rules for the exceptions
  are those of `Disposable.Composite`, below, in the order of the release.
- **When the construction fails, the base releases the registrations.** That is when the constructor
  throws, and when the continuation throws or returns something that is not the result of its
  `Construct` call. The caller gets no view model that owns the registrations then, so nothing else
  can release them. The exception goes to the caller unchanged. When the release throws too, the
  caller gets an `AggregateException` with the first failure first.
- `CreateBase` compares the value it returns with the value the constructor returned, because the
  compiler checks only the type. The analyzer reports the usual mistakes in the build, and this
  check finds the rest at run time.

### The Disposable helpers

`ViewModelBase` uses the helpers. They are public because other code needs the same behavior.

An exception from one entry of `Disposable.Composite` does not stop the entries after it. When all
of them have finished, one exception goes to the caller unchanged, with its original stack trace. Two
or more go to the caller in one `AggregateException`, in the order of the list.

`Disposable.Composite` has an overload with a `params` array as well as one that takes an
`IEnumerable<IDisposable>`. A compiler before C# 13, and F#, accept separate arguments only for an
array.

## Staged construction inside the library

The [Staged construction](docs/docs/staged-construction.md) page gives the pattern and its
guarantees.

`Constructor<T>` and `Stage<,,>` are abstract classes, and there is no interface to implement
instead, because an interface can't force an implementer to check for a second use. `Select` also
needs a default, and .NET Framework and .NET Standard 2.0 have no default interface members.
`Construct`, `Select`, and `Advance` claim the handle first, and then call `ConstructCore`,
`SelectCore`, or `AdvanceCore`. The claim comes first so that a call that fails also uses the
handle, and a failed construction can't be run a second time. A null argument fails before the
claim, so that call does not use the handle. The handles of `Constructor.From`, `Select`, and
`Stage.From` get the check in the same way.

Only `Construct` makes a `Constructed<TResult>`, so a continuation that forgets the call does not
compile. The compiler still accepts `null!`, the result of another handle, and a continuation that
throws. The analyzer reports the first two, and `ViewModelBase.CreateBase` checks the value at run
time.

## VirtualizingItemsControl inside the library

The [VirtualizingItemsControl](docs/docs/virtualizing-items-control.md) page is for a view model and
a view. [Write a control for the source](docs/docs/write-a-control.md) is the contract that the
control and every other control of a source keeps.

The parts with no UI framework in them are in `MorseCode.Controls.UI`, and the controls for Avalonia
and WPF both use them:

- `VirtualListController` follows the source, decides when to scroll, and measures and reports the
  ranges. The control implements `IVirtualListView`, which tells it about the containers and the
  scroll viewer. So the rules about requests, waits, and reports are in one place, and a fix there
  is a fix in both controls.
- `VirtualItemList` is the list that the control gives to its framework, with its `RowPlaceholder`
  and `ItemChange`. WPF refuses an event for more than one position, so for WPF the list raises one
  event for each position, and its count goes with each event.
- `RowLengths` knows where each row starts.

The types are internal, and the package names the UI packages as its friend assemblies. So a change
to one of their members can break a published UI package, and [the rule for
that](#a-change-that-breaks-a-published-package) holds for them.

### The source

- **The control reports through actions, and writes no value.** An action does nothing once its view
  model is disposed, so a view that outlives its view model can go on reporting. A write to a
  two-way value would throw then.
- **The count is inside `Rows`.** A change of the count and of the rows reaches the control as one
  value, so the control can't show a count with the rows of a different instant. The count, the
  offset, and the rows come from one cell for the same reason.
- **The row type is a class** so that the list of rows is also an `IReadOnlyList<object?>`, and goes
  to the control without a copy.
- **The sink for the reports is required on the overload that takes the rows cell.** A report that
  goes nowhere is a list whose rows never load. The overload for a list that has every row makes the
  sink itself, which is why it is an overload of its own.
- `Map` keeps the row of a key that left the slice, so scrolling back over rows that were just on
  screen builds nothing.
- A report that leaves `Constructed` as it was sends no rows, because the source of a collection
  calms that range. The visibility amounts change with every pixel, so many reports change nothing
  else.

### Scroll requests

- **A request is a value and not an event**, so one that the view model makes before the view is
  bound or laid out is not lost.
- **A request is a position and not an item**, because the control has a row only for the positions
  on screen.
- **A request has a number.** With the position alone, a second request for one position would equal
  the first, and the control would scroll for it only if it saw the request go to `None` in between.
  It does not see that when the second request arrives before the binding thread delivered the clear
  of the first. The number also keeps a report that is on its way from clearing a newer request for
  the same position.
- The state of a request is an `Accum` over the positions, the clears, and the reports. The view
  model doesn't supply the sink for the reports, because it is always the same.
- **A request by key keeps the key.** Its position follows the key, and its number stays while the
  position changes. A report that names a position the key has left means that the control scrolled
  to where the item was, so the source keeps the request, with its number, and raises its `Attempt`.
  The value then differs from the one the control reported, and the control can still tell that it is
  not a new request.
- **The control remembers the number of the request that the user left.** The source doesn't know
  that the user scrolled away, so it goes on moving the request with its key. Without the number,
  the next edit above the key would take the list from the user, however much later it came.
- **A request is reported when its row shows, and not when the rows above it are there too.** A source
  may never give one of those rows, and a report that waited for it would never come. So the control
  reports at once, remembers the position, and scrolls back when a row pushes it away. It uses a limit
  of its own for that. Each scroll back loads some of the higher rows and lands nearer, so it needs
  more tries than a scroll that a panel misses.
- **`CreateVirtualItemsSourceByKey` has its own name.** With a collection keyed by `int`, an
  overload by key and an overload by position would be the same method.
- `ScrollIntoView(int)` hides the method of `ItemsControl`, because Avalonia does not make that one
  virtual.

### Containers and row views

When the rows change, the control keeps the container at each position and hands it the new row, so
the panel keeps every container where it is. Avalonia's `VirtualizingStackPanel` estimates its
position from an average row height when it loses every container on screen, and after a jump that
estimate can be a different part of the list.

To find the rows that changed, the control compares only the positions that have a container, and
not the whole list, because a source can have a row for every position and the comparison runs on
the UI thread at each edit. It asks the panel for the containers of the range on screen, and reads
the children of the panel for the rest: the panel keeps the container of the row with the focus when
that row leaves the screen, and that container needs the new row too.

Avalonia reuses the container of a row that scrolls out, but it takes the view out of that
container. Left to itself, every row that scrolls in would get a new view from the row template, and
the view that scrolled out would be garbage. The control keeps that view and hands it to the next
row, so a scroll builds no views. It keeps a view only for a container that is a `ContentPresenter`,
which is the container it makes, and only a view that the row template built. When the control
returns to a visual tree, each row on screen still has its view, so the return builds none either.

The view that is handed over still has to be attached, styled, and measured before the frame can
draw, so the cost grows with what is in a row, and with how many rows arrive in a frame. A row that
changes while it stays on screen costs less than one that scrolls in, because its view never leaves
the tree.

A row that is itself a control is its own container. `VirtualizingRowPanel` keeps it as a hidden child
when it leaves the screen, and removes it when its position changes. To know whether to add it, the
panel looks at the control's visual parent and not at the recycle key it once set on it, because that
key stays on the control after a removal, and when the row moves to another panel. Avalonia's
`VirtualizingStackPanel` relies on the key, so such a row disappears there when its position changes.

`VirtualItemList` raises one reset, and not one event for every position, when the count changes by
more than 512 positions. The UI framework then clears its containers and makes them again.

### What a scroll costs

These figures come from probes that were not committed, so no benchmark in this repository takes
them, and they are for one machine at the time of 0.3.0. They are the work before a frame is drawn,
and leave out the drawing. The times vary from run to run, and the allocations do not.

The probe ran with no screen on .NET 10. The list shows 20 rows of 40 px, and each case scrolls 600
frames down and 600 back. A frame is late when its work on the UI thread took more than 8.3 ms,
which is the time of a frame at 120 Hz. The speeds assume 120 frames each second.

| Row view | Allocated for each row that scrolls in | Late frames of 600 at 3,000 px/s | Late frames of 600 at 12,000 px/s |
| --- | --- | --- | --- |
| One `TextBlock`, built in code | about 30 KB | 0 to 2 | 0 to 3 |
| A picture, two lines of text, a value, and a button, in XAML (12 visuals) | about 125 KB | 0 to 4 | 8 to 31 |
| The same with four more columns of text, a check box, a progress bar, and two more buttons (43 visuals) | about 310 KB | 25 to 56 | 96 to 206 |

- With a row view that is a single `TextBlock`, one step of a scroll takes a millisecond or less on
  the UI thread. So what a scroll costs is the row view, and not the control.
- For the middle row, the typical frame takes under 2 ms, even at 12,000 px/s. Most of its late
  frames are garbage collections.
- With `RecyclesRowViews` set to `False`, the same runs allocated about 40 KB, 200 KB, and 650 KB
  for each row. The middle row had 12 to 33 late frames at 3,000 px/s and 53 to 107 at 12,000 px/s.
- A middle row that changes while it stays on screen allocates about 50 KB, against 125 KB for one
  that scrolls in.

### The panel and the placeholders

`VirtualizingRowPanel` keeps the measured height of every row that showed, and puts each row at the
sum of the heights of the rows before it. A row that did not show counts at the average of the
measured rows. So does a placeholder, because it is not the row, and the screen then holds as many
positions as it would hold rows. Until the first row arrives, the panel has only the placeholders to
go by. When a row above the screen changes its height, the panel moves the offset by the same
distance.

A scroll up can bring rows that did not show yet, whose heights differ from the average. The panel
lays out from a row that was on screen before the scroll and still is, so the rows on screen move by
the distance of the scroll, and the offset takes the difference. When the scroll viewer snaps to the
start of a row, the panel lays out from the row at the new offset instead, because the scroll must
end at the start of that row.

A row whose content loads later, such as a picture, can measure a height of 0 at first. The panel
does not keep that height once the row has left the screen: the row counts at the average again. It
does this once, after the last layout of a measure. A layout can bring back a row that the layout
before it dropped, and forgetting in between can keep the layouts from settling. When several rows
start at the offset because they have no height, the panel takes the first of them, both for the row
it lays out from and for the containers it keeps. Two limits remain. A list that hides rows by giving
them no height gets a scroll area that is too long. And where every new row starts with no height, a
scroll goes back to rows that have one, because there is nothing yet to fill the screen with.

A parent such as a `StackPanel` measures the list with no limit. The panel then takes the height of
the window as its screen, because the screen has to be known before the rows are measured. A popup, and
a window that sizes to its content, take their size from the list, so they cannot limit it. For a
popup the panel uses the window that opened it, and for such a window the working area of the screen.
The parent does not measure the panel again when only the height of the window changes, so the panel
listens for that change itself.

That screen is only for a panel that a scroll viewer scrolls in the direction of the list. With no
limit and nothing to scroll the panel, a row that has no container could never show, so the panel
makes a container for every row. In WPF, the panel knows this from its scroll owner and from the
scroll permission that the owner sets. In Avalonia, the scroll presenter passes its permissions to
the panel only after the first measure of the panel, so the panel reads them from the scroll
presenter above its items presenter. A panel that went by its own copy would make a container for
every row of a long list in that first measure.

Avalonia's `VirtualizingStackPanel` finds the first row to show from an average height. That
estimate changes as rows of different heights arrive, which moves the rows on screen. It also goes
by the height of the placeholders themselves. A placeholder with no height looks like many short
rows, so Avalonia asks for far more positions than fit on the screen. That panel can also move the
offset to the end while it lays out placeholders that are lower than the rows, and the control keeps
the list where a user stopped short of the end.

When rows take the place of placeholders on screen, that panel estimates again, and with the offset
unchanged it can show a part of the list that is hundreds of rows away. If the control reported that
part, the source would drop the rows it just gave, the rows of the new part would change the
estimate again, and the two parts would trade places at every layout. So the controller remembers
the rows on screen when rows arrive with no change of the count. After the next layout, if the
containers are outside the range it last asked for and the first of those rows has no container, it
scrolls back to them and holds the report. It scrolls to the last of them and then to the first, so
the first ends at the start of the screen from either side. It then asks the panel to measure again
and checks once more, because Avalonia 11 can leave the rows at a wrong offset after that scroll,
and it stops after `MostMissedScrolls` tries. A scroll of the user, a scroll of the control, and a
change of the count all drop the remembered rows. A move that stays inside the range the control
asked for is left alone: the scroll viewer makes such moves at the end of a scroll area that got
shorter, and the rows are already there. One range that covers both parts was rejected. In a list of
1,000 rows with six on screen, the two parts were 281 and 487 rows apart in the jumps that were
measured, and the distance grows with the offset.

The snap points come from the same sums as the rows, so the point of a row after one that did not
show includes the estimate, and it moves when that row shows. The panel does not snap a second time.

### The panel for WPF

`VirtualizingRowPanel` in `MorseCode.Controls.UI.Wpf` lays out its rows in the same way, on the same
`RowLengths`. WPF's own `VirtualizingStackPanel` was measured on 2026-12-25. It keeps rows in place
while every row has been measured. When rows take the place of placeholders it moves the rows on
screen, and with rows of different heights a scroll takes longer the longer the list is: 690 ms for a
step at 1,000,000 positions, against under 1 ms here.

These things are different in WPF:

- **The containers.** WPF's generator knows which positions have a container, and the panel's children
  are those containers in order. So the panel keeps no list of them. It asks the generator for the
  position of a child, and removes a child when it gives a container back.
- **A container that is used again** still has the height of its old row. WPF marks only the parts
  that changed, and a measure of the container doesn't reach them. The panel therefore marks the
  elements above those parts itself. Without that, each measure brings rows with wrong heights, and
  with a million rows the layout did not end.
- **The scroll viewer** can measure the panel twice before it arranges it, for example when a scroll
  bar appears. So a measure keeps the row it laid out from, and doesn't leave that to the arrange.
- **The positions of a change** come from the list and not from the generator, whose arguments don't
  give the position of a row that has no container.
- **The keyboard.** The `ListBox` moves by a page and to the end through its `ScrollUnit`, which is
  `Item` by default. With that value the keys select no row in a panel that scrolls by pixels, so the
  panel sets the property. A test compares the keys with WPF's own panel.
- **There are no snap points**, because WPF's scroll viewer has none.

### The control for WPF

`VirtualizingItemsControl` in `MorseCode.Controls.UI.Wpf` follows the same source with the same
controller. These things are different in WPF:

- **A change of a row is a `Replace` event.** WPF's generator gives the new item to the container
  that the position has, so the control doesn't change the container itself, as the one for Avalonia
  does.
- **Each container holds a `RowPresenter`**, which has one presenter for the row and one for the
  placeholder, and hides one of them. With a single presenter, each change between a row and a
  placeholder is a change of the template, WPF drops the row view, and each jump in a long list
  builds every row view again. WPF's own recycling then keeps the views, so there is no stack of
  views.
- **A row is never its own container**, also when it is an element. Such a row would replace the
  container of its position.
- **`VirtualizingRowPanel` tells the control about a scroll of the user**, because a `ScrollViewer`
  reports a scroll only after the layout, and that layout can change the scroll area. For another
  panel the control reads the report of the `ScrollViewer`, and leaves out a scroll that comes with
  a change of the containers.
- **The control follows its source while it has a `PresentationSource`.** `Loaded` and `Unloaded`
  come later than the change.
- **A panel of WPF keeps the container with the keyboard focus**, wherever it is. The range from
  such a panel is the containers on its screen, and not all of them.

### How far ahead the control asks

The control asks for one screen of positions on each side, and never fewer than 10, so that a step
of one screen shows no placeholder. The slice of a source made from a collection reaches past the
end of the list by `Ahead` positions, so a row added at the end arrives together with the new count.

A view model that builds rows only for `Constructed` gets there in two steps: the control reports
again as soon as it sees the new count, and the view model answers with the row. With
`VirtualizingRowPanel` or `VirtualizingStackPanel` that happens before the next layout. With another
panel the second report can wait for a layout, and that layout shows a placeholder.

### The style

The control for Avalonia takes the style key of `ListBox`, which gives it a template with a scroll
viewer. That template passes the type of the snap points to the scroll viewer, and not the
alignment.

The control for WPF has its default style in `Themes/Generic.xaml`. It can't take the style of
`ListBox`: WPF refuses a template on a control of a different type than its `TargetType`.

### The keyboard

A list whose rows only show text has nothing in it that takes the focus, so the list itself is a tab
stop. Each framework gets there its own way:

- **In WPF, the scroll viewer of the default style is the tab stop.** A `ScrollViewer` scrolls for
  the keys itself, but it isn't a tab stop unless `IsTabStop` says so. The control itself can't take
  the focus. The style binds `IsTabStop` to the control, where the default is `True`, so that an app
  can turn the stop off without a template of its own.
- **In Avalonia, the control takes the focus and scrolls in `OnKeyDown`.** Avalonia's `ScrollViewer`
  scrolls only for Page Up and Page Down, and it sees a key only when the focus is inside it. The
  control acts only on a key whose source is the control itself, so a key from a row is handled one
  time, by the row or by the scroll viewer. A key counts as handled only when the offset changed.

## The other view helpers inside the library

### ComboBox for Avalonia

Avalonia's `ComboBox` applies each property as it arrives:

- When the list arrives first, it clears its selection, because the old selected item belongs to the
  old list. Then it selects the item it showed before, if the new list has it. A two-way binding
  writes both values back: first `null`, then the old item.
- When the selection arrives first, it looks for the item in the old list, doesn't find it, and
  writes `null` back.

Avalonia's selecting controls can hold a new list and a new selection and apply them as a pair: that
is what happens between `BeginInit()` and `EndInit()`. The `ComboBox` here calls `BeginInit()` at
the first change of `ItemsSource` or `SelectedItem`, and posts `EndInit()` to the dispatcher at
normal priority. That call runs after the work the dispatcher is already doing, so any other change
in the same piece of work joins the batch. Normal priority comes before rendering, so no frame shows
half a batch.

A batch can also start inside a layout, when a template that the layout builds gets its values, or
just before one, when a window opens and runs its first layout at once. Nothing on the dispatcher runs
before that layout. Avalonia also gives no style to a control between `BeginInit()` and `EndInit()`,
so the combo box would have no size in it. So the control ends the batch when it is measured, if the
dispatcher hasn't yet.

`EndInit()` still applies the list first and the selection second. When the new list doesn't have the
old item, the base's `SelectedItem` changes to `null` between the two, and a two-way binding on it
writes that. So the control registers a `SelectedItem` property of its own, which changes once, after
`EndInit()` has returned. It is a separate property and not an owner added to the base's, because a
property that shares the base's identity also shares its notifications. Avalonia 11 shows the errors
of a binding only for the base's property, so the control passes on those of its own as the base's.

The batch also always gives the base a selected item, the one it has if no other arrived. Without one,
the base selects from its own record of selected items, which can hold an item from an earlier list.

A combo box that selects by `SelectedValue` starts no batch. `EndInit()` clears `SelectedValue` when it
applies the list, and it loses a value that arrived during the batch.

A combo box that selects by `SelectedItem` can still have a view that reads `SelectedValue`. The base
finds that value again only when the selected item changes, so a new list that still has the item
would leave it `null`. After `EndInit()`, the control hands the base a change of
`SelectedValueBinding` to the binding it already has, which makes the base find the value and leaves
the selection alone. Setting `SelectedValue` would not do: the base then selects the first item with
that value.

The setter of the control's property starts the batch before the value reaches the base. A binding
sets the value through whichever of the two properties it was created with. The property hides the
base's rather than overriding it, so a variable of the base type skips the batch too.

### ComboBox for WPF

WPF's `ComboBox` handles one of the two orders by itself. When the selected item arrives first, WPF
keeps it as the wanted value, goes on showing the old item, and selects the new one when a list that
has it arrives. When the list arrives first, WPF clears an item that the new list doesn't have, and
the binding writes that `null`. So this control only has to make the list wait for the item.

It does that with a coercion of `ItemsSource`. The coercion returns the old list, and WPF remembers
the value of the binding. At the end of the dispatcher work, or in a measure that comes before it,
the control asks WPF to coerce again and returns the new list. The control can't call `BeginInit()`
as the one for Avalonia does: XAML has called it already while it loads the control, and WPF throws
when the calls are nested. There is no second `SelectedItem` property either, because WPF's changes
only once.

A combo box that binds `SelectedValue` doesn't hold its list. Unlike `SelectedItem`, a value that the
list doesn't have is lost, so the value would have to come after the list. WPF finds `SelectedValue`
again by itself when a new list still has the selected item, so the Avalonia control's fix for that
has no counterpart here.

WPF looks for an implicit style by the exact type of a control, so the style of an application for
`ComboBox` would not reach a subclass. The constructor sets a resource reference to that style.

### MaybeConverter

`MaybeConverter<T, TSelf>` knows `T` when it is compiled, so it uses no reflection, and trimming and
ahead-of-time compilation keep everything it needs. Neither Avalonia nor WPF calls a converter while
the `DataContext` is null or the binding path does not resolve. So a null that reaches a converter
comes from a property that is not a `Maybe<T>`, and the converter returns an error.

Each UI framework has its own pair, because `IValueConverter` is a type of the framework, and so is
the way to report an error. WPF has no `BindingNotification`, so its converters return `UnsetValue`:

- `Binding.DoNothing` also writes nothing, but the binding then shows no error.
- An exception is not caught by WPF. It goes to the code that set the property of the control, also
  with `ValidatesOnExceptions`.

The validation error for `UnsetValue` has a text of WPF, and a converter cannot change it. So the
message of ours goes to the data binding trace. That trace is off in a process with no debugger.

### RunOnDispatcher

Each `RunOnDispatcher` is one call of SodaFlow's `ListenOn`, with a post to the dispatcher. The
dispatcher is a type of its UI framework, so each framework has its own method in its own package,
and there is no package for common code. The WPF one posts with `BeginInvoke`, because `InvokeAsync`
keeps an exception of the handler in a task that no code reads. A value of a transaction that fails
never reaches the handler.

## The analyzers inside the packages

The analyzers compile against Roslyn 4.4.0, the oldest version that loads them.

- **MC0001** reads the argument list as the source has it, and asks the compiler which parameter
  each argument goes to. Its fix counts a write to a field of a struct as a write to the variable,
  because C# tracks each field of a struct variable that has no value yet.
- **MC0003** asks for `in` for immutability, and not for performance. Its fix compiles each part of
  the type with the change, including a part in another file, and is not offered when that adds an
  error. It does not look at the callers, which are often in another type or project. That is why a
  parameter of a ref struct gets `scoped in`.
- **MC1007** knows by name the SodaFlow members that run their function before they return. The
  other way to know is `[InstantHandle]`, and that attribute is conditional: a library that does not
  define `JETBRAINS_ANNOTATIONS` does not carry it in its assembly.

`MorseCode.StagedConstruction.Analyzers.Benchmarks` times the continuation analyzer.

## Packages

The [Which package do I install?](docs/docs/packages.md) page tells a user which packages to take.
This is how the repository produces them.

- **Versions.** Each package takes its version from its own git tags, through MinVer.
  [RELEASING.md](RELEASING.md) has the tags, the order, and the checks.
- **Ranges.** A dependency on a package of this repository, or on a SodaFlow package, ends before
  the next breaking version, so that NuGet warns about a pairing that could fail at run time. The
  bound ends in `-0.0`, because NuGet sorts 0.4.0-rc.1 before 0.4.0, and a range that ends at 0.4.0
  would take that prerelease with no warning. `src/Directory.Build.props` writes the ranges and
  gives the rest of the reasoning. A SodaFlow major therefore needs a release of each package here
  that depends on it, even when nothing here changes.
- **The packages before 0.3.0** end their ranges at the next breaking version itself, so they do
  take one of its prereleases without a warning: `MorseCode.Mvvm` 0.2.4 depends on
  `MorseCode.StagedConstruction` `[0.2.1, 0.3.0)`. The one exception is `MorseCode.Mvvm` 0.1.0,
  which depends on `MorseCode.StagedConstruction` `[0.1.0, 1.0.0)`.
- **A change that breaks a published package.** See the section below.
- **Trimming and native AOT.** The .NET 8 build of each library except the WPF one, and the .NET 10
  build of the Avalonia package, run the .NET trim, AOT, and single-file analyzers and fail on any
  warning, so code that needs reflection can't reach a release unnoticed. The older targets have no
  such analyzers, and WPF doesn't support trimming.

### A change that breaks a published package

The packages release apart, and each one accepts its dependency up to the next breaking version. So
NuGet can put a published package on a later patch of a package under it. If that patch removed or
changed a member that the published package calls, the call throws `MissingMethodException`, and
neither the restore nor the build of the user says anything.

So a member that a published package calls keeps its signature until the next breaking version,
which is the next minor below 1.0.0 and the next major from then on. This holds for an internal
member too, when the caller reaches it through `InternalsVisibleTo`. To change one sooner, add the
new member and keep the old one as a forwarder to it, with a comment that names the published
packages that call it.

The build enforces the rule. After the pack, `Verify-Binary-Compatibility` downloads from nuget.org
each stable version of each package that shares its breaking version with the next release. It looks
up every reference from their assemblies into an assembly of this repository in the assemblies that
the build just packed. The check fails when a type or member is gone, changed between static and
instance, or can't be seen by the caller. The failure names the published package, its version, the
framework, and the member. CI runs it on every build. To run it on the packages that are already in
`artifacts`, use:

```bash
dotnet cake --target=Verify-Binary-Compatibility --exclusive
```

- It checks each stable version and not only the newest, because each can be paired with the next
  release. It doesn't check a prerelease. It also reads the release tags, because nuget.org can take
  hours to list a new version everywhere. So fetch the tags before you run it.
- The next release is the higher of the packed version and the version on the first line of the
  package's `PackageReleaseNotes.md`. So to make a breaking change, start the section of the next
  breaking version in the notes of the package that changes. NuGet doesn't pair a published package
  with a dependency outside its range, and the check then doesn't either.
- It compares a published assembly with the one that NuGet gives a user on the same framework. That
  can be a build for another framework: the .NET 10 build of the Avalonia package uses the .NET 8
  build of `MorseCode.Controls.ViewModels`.
- It sees signatures only, and not a change of behavior.
