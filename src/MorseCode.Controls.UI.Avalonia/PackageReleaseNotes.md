0.3.3

Changed: a handler of RunOnDispatcher runs before the layout, right after the bound values of its
transaction, as in the package for WPF. It ran after the layout, so the view could show the bound
values without the work of the handler. A handler that reads the size or the position of a control
gets those from before the change. To get the new ones, call UpdateLayout on the control first.

Fixed: the Tab key stops on a VirtualizingItemsControl, and the keys scroll it. The control can now
get the keyboard focus. With the focus on the control, the arrow keys scroll one line, Page Up and
Page Down scroll one page, and Home and End scroll to the start and to the end of the list. The
control does not handle a key that cannot scroll the list, or a key with a modifier. Before, the
keyboard did not reach a list whose rows cannot get the focus.

This changes the tab order of a window that has the control. The list is one more tab stop, before
its rows. A click on a row that cannot get the focus now moves the focus to the list. The theme
shows its focus adorner on the list when the focus comes from the keyboard, and a style of the app
that selects :focus or :focus-within can now match the list. Set Focusable to False on the control
to get the behavior of 0.3.2, in which the keys do not scroll the list either.

Fixed: a VirtualizingRowPanel that has no limit of its length, and that no scroll viewer scrolls,
shows each row. It made containers for one length of the window only, and the other rows could not
come. That was an ItemsControl with the panel inside a ScrollViewer, and a list with the scroll bar
of its direction off inside a parent that gives no limit. Such a list now makes a container for each
row, as a StackPanel does. ScrollIntoView on such a list scrolls the scroll viewer around it. A list
that its own scroll viewer scrolls does not change. A long list in such a place can take much longer
to show than before. Give it a limited height, so that it scrolls and makes containers only for the
rows on the screen.

Fixed: a VirtualizingRowPanel leaves a row that covers the whole screen where it is when you click
it or move to it with a key. It scrolled back to the start of the row.

Fixed: the rows of a VirtualizingRowPanel no longer show one pixel apart, or one pixel over each
other, after a scroll to a part of a pixel.

Fixed: a VirtualizingItemsControl still shows the rows of its Source after it refuses an
ItemsSource. An app that caught the exception had a control that showed the list that the app set.

Fixed: when a new list has an item that is equal to the selected one, the closed ComboBox shows the
new object. It showed the old one, also when its text was different.

Fixed: a ComboBox with SelectedItem and SelectedValue both bound selects the right item when a view
model changes the list and the two together, in each order. The selection was lost in many cases, on
Avalonia 11 also when the new list still had the item.

Fixed: an index that is set on a ComboBox before its list, for example in XAML, selects its item
when the list comes. It selected nothing.

Fixed: a ComboBox with only SelectedIndex bound selects the item of an index that the view model
sets again after a new list. It selected nothing, and wrote -1 to the view model.

Fixed: a VirtualizingItemsControl with the VirtualizingStackPanel of Avalonia as its ItemsPanel, and
rows of different heights, stays where the user or a request scrolled it. After rows came in place
of placeholders, that panel could show a different part of the list, the control asked for the rows
of that part, and the two parts changed places at each layout without end. The control now scrolls
back to the first part. The default panel of the control does not change.

The last fix is in MorseCode.Controls.UI, and this package now depends on it at [0.1.1, 0.2.0-0.0).

0.3.2

Fixed: a VirtualizingItemsControl scrolls to a request for the row that has the keyboard focus when
that row is off the screen. The panel keeps the container of that row, and the control waited for a
row that the view model never built.

The code of VirtualizingItemsControl that does not depend on Avalonia is now in a package of its
own, MorseCode.Controls.UI, which the package for WPF uses too. This package depends on it, at
[0.1.0, 0.2.0-0.0). The types were internal, and still are. The controls do not change.

0.3.1

Fixed: SelectedValue of ComboBox keeps the value of the selected item when a new list still has that
item. It became null, and the selected item stayed.

Faster: an edit of a source that has a row for each position no longer takes longer with a longer
list. VirtualizingItemsControl compared the whole list at each edit, on the UI thread, and it now
compares only the positions that have a container.

Fixed: a row that is itself a control no longer disappears from a VirtualizingRowPanel when its
position in the list changes, or when the items control gets a new template.

0.3.0

Breaking: this package was MorseCode.Avalonia.Controls up to 0.2.1. Its package id, its assembly,
and its namespace are now MorseCode.Controls.UI.Avalonia. Controls is what the package is for, UI
is the layer, and Avalonia is one UI framework of that layer, so a package for another framework
can sit beside this one. To move from 0.2.x: reference this package in place of the old one,
change each using of MorseCode.Avalonia.Controls in a view to MorseCode.Controls.UI.Avalonia, and
change the XAML namespace to
clr-namespace:MorseCode.Controls.UI.Avalonia;assembly=MorseCode.Controls.UI.Avalonia. The old
package id stays on nuget.org at 0.2.1. The notes of the versions before 0.3.0 are those of the
old package, and they name it as it was.

Breaking: what a view model uses is now in a second package, MorseCode.Controls.ViewModels, which
has no dependency on a UI framework. That is IVirtualItemsSource, VirtualRows, ReportedRange,
ItemRange, ScrollRequest, CreateVirtualItemsSource, and CreateVirtualItemsSourceByKey, in the
namespace MorseCode.Controls.ViewModels. This package depends on that one, so a project of views
gets both. A project of view models references that one alone, and gets no Avalonia. Before, a view
model that named VirtualRows or ItemRange had to reference this package. The notes of
MorseCode.Controls.ViewModels 0.3.0 say what is new in the methods that build a source. The
paragraphs below say what changed in the control, and in the values that it reads and writes.

Breaking: VirtualizingItemsControl is now bound through one property, Source, and the
public properties TotalCount, Rows, VisibleRange, and ScrollRequest are gone. The type of
Source is the new interface IVirtualItemsSource. It holds two SodaFlow bindable values, Rows and
ScrollRequest, and two bindable actions, RangeReported and ScrollHandled. The control attaches to
all of them when Source is set, so none of them can be left unbound. The two pairs, range with rows
and request with report, are made together.

The control reports through the two actions and writes no value. No member of
IVirtualItemsSource is an IOneWayToSourceBindableValue, a type that SodaFlow.Bindable.ObjectModel
5.0.0 no longer has. An action also does nothing once its view model is
disposed, so a view that outlives its view model can go on reporting. A two-way value would throw
ObjectDisposedException there.

Breaking: VirtualRows now carries the count of the whole list in TotalCount, next to Offset and
Items, and there is no separate count. A change of the count and the rows reaches the control as
one value, so the control applies both in one update and never shows a count with the rows of a
different instant. Before, the two arrived one after the other, and the list was updated twice.

The scroll protocol is also new. The control no longer writes none to ScrollRequest. A request is
now a ScrollRequest: the position, a number that goes up at each request, and an attempt that goes
up when the source refuses the report of a request. The control runs
ScrollHandled with the request that it handled, and the view model clears a request only if it is
still that one. A request that the view model made while the report was on its way was cleared
with the old one before. The control also reports each request once and does not scroll for it
after that, so a change of the count before the view model clears the request does not scroll
again. Because of the number, a second request for a position is a different value. The control
scrolls for it also when it never saw the request go to none between the two, which happens when
the second request comes before the binding thread delivered the clear of the first.

The control follows its source only while it is in a visual tree. When it leaves the tree, it
removes its handlers from the values of the source, so a view model that outlives its view does
not keep the view alive. When it returns, it reads the source again. A control that is not in a
tree reads the source once when Source is set and does not follow it after that.

A container that Avalonia recycles after a reset or a removal no longer builds its row template
for no content. The base clears the content of a container before its template, and the
ContentPresenter of Avalonia 12 builds an explicit template also when the content is null. The
control now clears the template first.

Fixed: a scroll request down the list could leave its row below the screen and still be reported
as handled. A position with no row shows a placeholder, and the control scrolled once, to that
placeholder, and ran ScrollHandled. Rows that are higher than the placeholder then pushed the
position off the screen, and nothing scrolled again. This happened with no PlaceholderTemplate and
any row higher than a line of text. The control now runs ScrollHandled when the row of the position
is on screen: it scrolls again after the row has arrived and been laid out, and reports the request
once, then. While a request waits for its row, the control does not scroll, unless the position
leaves the screen. A scroll by the user, or a call of ScrollIntoView, ends that wait: the control
does not scroll back and does not report the request, which stays in the source until the view
model clears it or makes a new one. A request for a position that already has its row is also
reported only when that row is on screen after the scroll. If it is not, the control scrolls again
after the next layout. A panel that cannot show the position gets three scrolls, and the control then
reports the request. A control of your own that reads an IVirtualItemsSource must wait for the row
too, and the remarks of IVirtualItemsSource.ScrollRequest now say so.

Fixed: a scroll request for a position that already had its row could be reported as handled while
that row was partly above the screen. When the count dropped while the list was far down, so that
the list went to its end, Avalonia's VirtualizingStackPanel laid out the end from the last position
back. Rows higher than its estimate then put the first row it showed, and every position before
that row, before the start of the list, where no scroll reaches. With no PlaceholderTemplate, a
request for position 6 of 14 was reported with that row 7 pixels above the screen for rows of 40,
and 52 pixels for rows of 90. The control now checks, after it scrolls, whether the panel put the
row before its start. If it did, the control has the panel lay out again from the first position,
scrolls again after that layout, and reports the request only then. ScrollIntoView of the control
left the row in the same place, and it now scrolls again after that layout in the same way.
VirtualizingRowPanel, the default panel, puts each row at the sum of the heights before it and never
puts a row before its start.

New: ScrollIntoView(int) on VirtualizingItemsControl, which scrolls again when the row of the
position arrives, as the control does for a request. A call before the first layout, or while the
list is hidden, scrolls when the list shows. It hides the method of ItemsControl, which is not
virtual, so a call through a variable of the type ItemsControl still scrolls once only, and does
nothing while the list cannot scroll. A call on a thread other than the UI thread throws an
InvalidOperationException.

Fixed: a list that was scrolled to its end did not stay there when the placeholders at the end
became rows of another height. With no PlaceholderTemplate and rows of 40, moving the thumb to the
bottom of a list of 1,000 stopped 120 short of the end, and the last rows had no container. The
control now scrolls to the last position once, after those rows are laid out. It does so only when
the last scroll of the user put the list at its end, and the list is still at its end as the rows
arrive. A list that the user stopped short of the end is not moved, even with a panel that moves
the offset to the end while it lays out placeholders lower than the rows. Neither is a list that a
ScrollViewer around the control scrolls. A scroll away after that stays.

Fixed: a scroll request made while the list was hidden was reported as handled, and the list
never scrolled. The control checked only that it was loaded and had a panel. The panel of Avalonia
does nothing in ScrollIntoView while it is not effectively visible, so the control reported a
scroll that never happened and the view model cleared the request. A list in a collapsed Expander,
or under a panel bound to IsVisible, lost its request this way. A list hidden from the start had a
second gap: it had no panel at its Loaded event, and nothing asked for the scroll again once it
showed, so its request waited for good and the list stayed at the top. The control now scrolls only
while the list and every parent are visible. After each layout, it asks again for a request that
waits and can now apply, which is how it finds that the list has shown or that its panel exists.
Avalonia 12.1.3 has no public event for a change of IsEffectivelyVisible.

Fixed: a change of a row on screen could make the control and the view model exchange ranges and
rows without end. The panel of Avalonia recycles the container of a replaced item at once and makes
it again at the next layout. The control measured between the two, found fewer containers, and
reported a smaller range. The view model dropped the rows outside it, the layout showed
placeholders for them, and the control asked for the rows again. With Buffer at 0, a scroll by
three rows, a removal on screen, or an addition at an end on screen never settled, because the
dispatcher always had a report to run. With the default Buffer of 10, a removal on screen brought
the rows three times. The control now reads the first and the last position from its panel,
VirtualizingRowPanel or VirtualizingStackPanel, each of which keeps the place of a recycled
container. With another panel in ItemsPanel, the control waits for the layout of the panel before
it reads the containers.

The control now finds the range that shows without a list. With the default panel, it reads two
numbers from the panel. With another panel, it makes one pass over the realized containers. With
ten containers, one report took between about 0.15 and 0.45 microseconds and 24 bytes with the
default panel, and about 1.5 microseconds and 96 bytes with the pass. It took about 4.1
microseconds and 392 bytes before. All were measured through reflection in a headless test.

An update of the rows after a jump no longer takes time in proportion to the distance of the jump.
The control compared the old and the new item at every position from the first of the old and new
rows to the last. After a jump, that is every position between the two, and each of those holds
the placeholder before and after. The control now compares only the positions of the old rows and
of the new rows. With 30 old rows and 30 new rows, one update took about 1.2 to 1.6 milliseconds
when they were 450,000 positions apart, and about 17 to 19 milliseconds at 9,000,000 apart. It now
takes about 4 microseconds at any distance, and it finds the same changed positions.

Fixed: DisplayMemberBinding was ignored, and each row showed the ToString of its object. The base
sets its template for the binding on a container only where no template is set, and the control
then set the template of the container to ItemTemplate, which is null with DisplayMemberBinding.
The base keeps its template private, and the control sets the template of a container again when a
placeholder and a row change places, so keeping the base's template would have fixed only the first
screen. The control now makes its own template for the binding, a TextBlock whose text the binding
gives, as the base's template is, and uses it wherever it uses ItemTemplate. The binding is the only
state of that view, so the template reuses its view, and display-member rows take part in the
keeping of row views. A new DisplayMemberBinding gives a new template.

Fixed: after a jump, an edit could send the list to a different part and back, and a view model
that makes new row objects never settled. The list raised a Replace for each position whose item
changed, and the panel of Avalonia then built each of those containers again. A panel with no
container left on screen estimates its position from an average height. When the rows and the
placeholders differ in height, that estimate is a different part of the list. With rows of 40 and
placeholders of 20, a removal above the rows on screen took four layouts and four values of the
rows, and two of the layouts showed only placeholders. A view model on the overload for its own
rows that made a new row object for each position got a different range after each answer, without
end. The control now keeps the container of each position and gives it the new row. The same
removal takes one layout and one value, and the view model with new row objects settles. A jump
also stays at the position that agrees with the scroll bar, where before it went on to a
different position.

Changed: because the container stays, a row template that reuses its view gets the new row only
as the data context of that view. Each XAML DataTemplate reuses its view, and a FuncDataTemplate
does so with supportsRecycling: true. Such a view must read its values through bindings. A view
that sets its values when the template builds it shows the row from before, with no error. A
FuncDataTemplate with the default supportsRecycling: false builds a view for each row and is not
affected. The focus stays in its container, at the position, where before it left the list.
ContainerPrepared is raised when Avalonia makes a container for a position, and no longer when
the row of a position changes. An item that is a Control, and a container that is not a
ContentPresenter or a ContentControl, are replaced through the panel as before. A change of more
than 512 rows is no longer a reset, as it was in 0.2.1. Only a change of the count by more than 512
positions is one, as the next paragraph says.

Changed: a change of the count by more than 512 positions now raises one reset of the list, where
0.2.1 raised an add or remove event that held one item for each position. In 0.2.1, a change of 0
to 500,000 positions took about 9 ms and allocated about 8 MB. A change of 512 positions or fewer
raises the same add or remove event as in 0.2.1.

Changed: the control no longer forces a layout pass each time it reports, as 0.2.1 did each time it
reported VisibleRange. The reported ranges do not change because of that. Neither this change nor
the reset changes a type or a member.

Changed: the documentation of VirtualRows now says that Items must not change after it is handed
over. The documentation page now says that the control uses the style of ListBox, and what happens
to a scroll request that is beyond the count when the count grows later.

Fixed: rows of different heights could make the control and the view model exchange ranges and
rows without end. When rows arrived on screen in place of placeholders of another height, Avalonia
measured the changed containers before their panel. The VirtualizingStackPanel then dropped the
place of its first container and estimated the first position from an average height, which, with
rows of different heights, was a different part of the list each time. The control reported that
part, the rows went there, and the cycle repeated. With rows 20 to 92 high and no
PlaceholderTemplate, a scroll request for position 300 of 1,000 and a move of the thumb to the
middle never settled, and a move of the thumb to 30 percent ended at position 91 where the
placeholders had shown 137 to 149. A row template that builds a view for each row and one that
reuses its view were both affected. The default ItemsPanel is now VirtualizingRowPanel, described
below, which puts each row at the sum of the heights of the rows before it. A row that arrives in
place of a placeholder keeps its place, and the list does not move. A list that sets
VirtualizingStackPanel in ItemsPanel keeps the behavior of that panel.

New: VirtualizingRowPanel, the default ItemsPanel of VirtualizingItemsControl. It keeps the height
of each row that it has measured, and counts a row that it has not measured at the average height.
Each row sits at the sum of the heights of the rows before it. When a row above the screen changes
height, the offset moves by the same amount, so the rows on screen stay where they are. A
placeholder counts at the average height of the rows, not at its own height, so placeholders no
longer make the scroll area shorter or longer. Until the first row arrives, the placeholders give
the average, so a placeholder should still be about as high as a row. Set Orientation to
Horizontal for a list from left to right. The panel implements IScrollSnapPointsInfo, as
VirtualizingStackPanel does: it gives the scroll viewer an irregular snap point for every row, at
its start, center, or end as the alignment says, from the same sums that place the rows. Set
ScrollViewer.VerticalSnapPointsType, or HorizontalSnapPointsType for a list from left to right, on
the control. A row the panel has not shown yet counts at the average height, so a snap to such a
row can stop a little off its edge, and it stays there when the row shows.
In a parent that does not limit the height of the list, such as a StackPanel or a ScrollViewer around
the control, the list is as high as its rows only up to the height of the window, and then scrolls by
itself. Before, it was as high as all of its rows, and only a ScrollViewer around it could scroll
them. Give a list of many rows a limited height. Give a row whose content loads later, such as a
picture, a height from the start too: a scroll to rows that have no height yet can go back.
Another virtualizing panel in ItemsPanel still works.
With VirtualizingStackPanel, rows of different heights can move the rows on screen when they
arrive, and a placeholder must be about as high as a row. The Bounds of a container in
VirtualizingRowPanel is relative to the screen, not to the start of the list as in
VirtualizingStackPanel: to find where a row sits in the list, add the scroll offset.

Fixed: a row that is itself a ContentControl, such as a Button or a UserControl, lost its own
content. Such an item is its own container, and the control set the row template as the
ContentTemplate of that container, as it does for a container it makes. The presenter of the row
then built a row view in place of what the row held: a Button with the content OK showed a row
view, and a UserControl showed a row view in place of its XAML. A ContentTemplate that the row set
for itself was replaced the same way. The control now leaves an item that is its own container as
it is, as the base ItemsControl does.

Breaking: the Buffer property is gone. The control now decides how far ahead of the screen it asks
for rows: one screen of positions on each side, and never fewer than 10. A scroll shows no
placeholder when its step is no longer than the positions on one side, so a fixed number was right
for one window size only. With 20 rows on screen and Buffer at 10, every step of one screen showed
placeholders. Remove Buffer from your XAML.

Breaking: the control reports a ReportedRange through the action RangeReported of its Source,
where 0.2.1 wrote an ItemRange to its own property VisibleRange. A ReportedRange holds two ranges
from the same instant. Visible is the positions on screen, where a row that is only partly on
screen counts, so a view model can now tell what the user sees. Constructed is the positions that
the control wants rows for. Both stay inside the list. A view model with its own rows builds them
for Constructed. The Ahead of a ReportedRange is the number of positions past the end of the list
that the control also wants rows for, and a view model with its own rows can also build rows for
those of them that its count covers, as the source of a collection does, so that a row added at the
end arrives together with the new count. Such a view model gets the reports from a StreamSink of
ReportedRange that it passes to CreateVirtualItemsSource, which the notes of
MorseCode.Controls.ViewModels describe.

A row that is added at an end of the list that is on screen no longer shows as a placeholder first.
A source made from a collection slices past the end of the list by the positions that the control
wants there, so the row arrives together with the new count. That includes the first row of an
empty list, and a list that is read at its end while rows arrive, such as a log. For a view model
with its own rows, the control now reports as soon as it sees a new count, where it waited for a
container before. With the default panel the row then arrives before the next layout.

New: ReportedRange has FirstVisibilityAmount and LastVisibilityAmount, which say how much of the
first and of the last visible row is on screen, from 0.0 for none of it to 1.0 for all of it. Every
row between those two is fully on screen, because the rows sit in one line along the scroll
direction. An amount is measured along that direction, against the part of the list that nothing
above it clips. The control reports at every step of a scroll for that, where it reported once for
each row before. A source made from a collection sends no rows for a report that leaves Constructed
as it was. A view model with its own rows should calm Constructed before it builds rows from it.
Measured with no screen, a scroll step that brings no new row takes about 0.07 milliseconds and
4 KB more than before, and a step that brings a row takes the same time as before.

The package now depends on MorseCode.Controls.ViewModels 0.3.0 and on
SodaFlow.Bindable.ObjectModel, next to Avalonia and SodaFlow.Functional. To move from 0.2.x: build
the source in the view model with CreateVirtualItemsSource, expose it as an IVirtualItemsSource,
and replace the bindings in the view with Source="{Binding Source}".

Fixed: with no PlaceholderTemplate, a placeholder showed the name of an internal type,
MorseCode.Controls.UI.Avalonia.RowPlaceholder. It is now an empty line of text, as high as before
and as wide as its font size. The width is for a list from left to right, where a placeholder with
no width would never fill the panel, and Avalonia would make a container for every position.
A PlaceholderTemplate that is set or changed while placeholders are on screen now reaches them.
Before, they kept the old look until Avalonia used their containers for other positions.

Fixed: ComboBox wrote null to the view model before the new selected item when a list and a selected
item arrived together and the new list did not have the old item, as when a form loads another record.
The view model took the null as a choice of the user. The control now has a SelectedItem property of
its own, which changes one time, after the two are applied, so the binding writes nothing back for the
steps between them. It is no longer the same property as SelectedItem of Avalonia's ComboBox: a
listener or a style that needs the one change names
MorseCode.Controls.UI.Avalonia.ComboBox.SelectedItemProperty, and the property of Avalonia still
changes for each step. SelectionChanged is now raised before the binding writes back a selection that
the new list lost, where it was raised after.

Fixed: ComboBox could select an item that it had shown with an earlier list, and write it to the view
model, when a new list had that item again and the view model had no selected item.

Fixed: ComboBox had no style and no size in a layout that ran before the dispatcher did its next work,
which is so for the first layout of a window and for a template that a layout builds. A dialog with
SizeToContent and CenterOwner whose content came from a data template opened with no size, and then
stayed off the center of its owner. A list made containers for more rows than fit on the screen, one
for each item when the combo box was all of the row. The combo box now has its style, its values, and
its size in that layout.

Fixed: ComboBox lost the value of a view model that was bound to SelectedValue. When the view opened,
nothing was selected and the binding wrote null. A later list that still had the item wrote null too.
A combo box that binds SelectedValue now behaves as the one of Avalonia, and applies each change when
it arrives. The control applies the list together with SelectedItem only.

New: RunOnDispatcher, an extension method of the Stream and the Cell of SodaFlow. It listens to the
stream or the cell, and runs the handler on the IDispatcher that the caller gives, such as
Dispatcher.UIThread. The handler runs after the transaction, in the sequence of the transactions, so
it can use a control and it can send to a sink. An exception in the handler raises
Dispatcher.UnhandledException. For this method, the package now depends on SodaFlow
[6.1.1, 7.0.0-0.0) directly.

Changed: the dependencies on SodaFlow packages now have a ceiling at their next major version, as
the dependencies between the packages of this repository already did: SodaFlow.Bindable.ObjectModel
[5.1.1, 6.0.0-0.0) and SodaFlow.Functional [4.1.1, 5.0.0-0.0). Before, the one on
SodaFlow.Functional was a floor only. The dependency on Avalonia is still a floor on net10.0. On each
earlier target, its range ends before Avalonia 12. A project that asks for a SodaFlow major past the
ceiling now gets NuGet warning NU1608 at restore, where before it got nothing and could fail at run
time. A SodaFlow major therefore needs a release of this package, even when nothing here changes.

Breaking: the package uses Avalonia 12 on net10.0 and later only. Each earlier target uses Avalonia
11.3.24 or later, below 12. Avalonia 12 has no support for iOS or Android below net10.0. Thus, an app
for a phone on net8.0-ios or net9.0-ios needs Avalonia 11. A project that uses Avalonia 12 on net8.0 or
net9.0, which 0.2.1 supported, must move to net10.0. If it does not, the controls throw at run time, for
example a TypeLoadException. The restore gives the warning NU1608 for a reference to Avalonia 12. It
gives the error NU1107 when Avalonia 12 comes with another package, such as Avalonia.Desktop 12. The text
of that error advises a reference to Avalonia 12. Do not add one, because the controls then throw. Use
version 11 of the other package.

A library of views that an app on net10.0 uses needs a net10.0 build of its own. Without one, its views
are compiled for Avalonia 11, and the app has Avalonia 12. The views can then throw, for example a
TypeLoadException or a MissingMethodException, with no warning from the restore or the build.

New: the package has builds for net472, net6.0, and netstandard2.0, next to net8.0 and net10.0. The
controls and the converters are the same in each build.

Changed: the range of each dependency, apart from Avalonia on net10.0, ends before the prereleases of the
next breaking version, as in MorseCode.Controls.ViewModels [0.3.0, 0.4.0-0.0). NuGet sorts a prerelease
such as 0.4.0-rc.1 before 0.4.0, so a range that ends at 0.4.0 lets a restore take that prerelease
with no warning. Such a restore gives NU1608, as a restore of 0.4.0 itself does. The bound is a
SemVer 2.0.0 version, thus the package needs NuGet 4.3.0 or later.

New: the net8.0 and net10.0 builds are marked as compatible with trimming and native AOT. The build
of the package runs the trim, AOT, and single-file analyzers on them and fails on a report, so code
that needs reflection cannot be released by mistake. The assembly carries the metadata IsTrimmable
and IsAotCompatible, so an app that trims only the assemblies so marked, with TrimMode partial, now
trims this one too. A native AOT publish that roots the assembly reports nothing in its code or in
Avalonia. That publish ran when the control and the methods that build a source were one
assembly. SodaFlow.Core 6, which this package depends on, has the same mark on its net8.0 build.
With it, a trimmed publish that roots this assembly, MorseCode.Controls.ViewModels, and
MorseCode.Mvvm reports no warning, where SodaFlow.Core 5 reported IL2091.

New: the control keeps the view of a row that leaves the screen, and gives it to the next row that
comes on the screen. Thus, a scroll builds no row view. Avalonia uses the container of such a row
again, but it removes the view, and the presenter asks the row template for a new one when it
joins the tree again. When the control itself leaves the visual tree and joins it again, each
presenter keeps the view that it shows. Thus, the return builds no row view, where it built each
row view again before. The control keeps a view only for a row template that uses its view again:
each XAML DataTemplate, and a FuncDataTemplate with supportsRecycling true. It keeps only a view that
the row template built. An item that the row template does not match, such as an item of another
type with a typed template, is shown by a template that Avalonia finds, and that view goes to no
other row. A kept view gets its
next row as its data context, and it keeps each state that is not bound, as a view does when its
row changes in place. The new property RecyclesRowViews, true by default, stops this for a row view
with such state. Measured with no screen on .NET 10, with XAML row templates: one row that comes on
the screen allocates 124 KB where it allocated 199 KB, for a row view of 12 visuals, and 311 KB
where it allocated 643 KB, for one of 43. A scroll of 100 px for each step with the row of 12
visuals had 8 to 31 steps of 600 that took more than 8.33 ms, where it had 53 to 107. The view
still leaves the tree and joins it again, and that is the larger part of what remains.

New: each assembly in the package carries its PDB, with Source Link to the commit on GitHub. A
debugger can step into the source with no symbol server, and a stack trace on .NET shows line
numbers. The package has a readme, and its metadata gives the URL of the repository.

Changed: the release notes in the package are the notes of this version only, and they end with a
link to the file that has the notes of each earlier version. Before, the package carried the notes
of every version.

0.2.1

New: VirtualizingItemsControl.ScrollRequest, a Maybe<int> that lets a view model
scroll the list. The view model sets the position that it wants to show. The
control scrolls there as soon as it is loaded and has that many positions, and
then sets the property back to none. The property binds two-way by default. It is
a value and not an event, so a request that the view model makes before the view
is bound, or before the list has laid out, is not lost. A request beyond
TotalCount waits for the count. A negative position is cleared at once. A new
request replaces one that waits.

No existing type changed, and the package has no new dependency. The
documentation page for VirtualizingItemsControl shows the view model, with a
bindable action and a two-way bindable value, and says what the property does
not do: a second request that arrives in the instant between a scroll and the
write of none can be cleared with the first.

0.2.0

New: VirtualizingItemsControl, an items control for a long list whose rows are
heavy view models. Avalonia makes containers only for the positions on screen.
The control reports those positions in VisibleRange, and the view model answers
in Rows with the rows for them. A position that Rows does not cover shows
PlaceholderTemplate. In the view model, a Slice of a ReactiveCollection whose
offset and limit come from VisibleRange, followed by a Map, builds a row only
when the row is on screen. The control has no reference to SodaFlow's
collections, and the package has no new dependency.

The documentation page for VirtualizingItemsControl shows the view model and
the view. No existing type changed.

0.1.0

The first release. It contains ComboBox, MaybeConverter, and
MaybeConverter<T, TSelf>.

The controls of this package are drop-in replacements for the Avalonia controls
of the same names, for views that bind to view models on SodaFlow. Use each one
in all places that need that control. In XAML, add the namespace with a prefix,
such as mc, and write <mc:ComboBox> in place of <ComboBox>.

The ComboBox of Avalonia applies each change to ItemsSource and to SelectedItem
when it arrives. When its list changes, it clears its selection, and then it
selects the item that it showed before, if the new list has that item. A
two-way binding writes each of those values back to the view model. Thus, when
a view model changes the list and the selected item in one update, the combo
box can write back a value that the view model never chose. When the selected
item arrives before the list, the combo box cannot find it and loses it.

The ComboBox of this package applies the two together. Bind ItemsSource and
SelectedItem as usual:

  <mc:ComboBox ItemsSource="{Binding Courses.Value}"
               SelectedItem="{Binding Course.Value, Mode=TwoWay}" />

The first change to either property starts a batch with BeginInit, and the
control ends it with EndInit after the current work of the dispatcher. The
combo box applies both values at that point and writes nothing back. A
selection that the user makes goes back through the binding, as on the combo
box of Avalonia. A selected item that the list does not have selects no item,
and the binding writes null back, also as on the combo box of Avalonia.

Both changes must arrive in one turn of the dispatcher. From
SodaFlow.Bindable.ObjectModel.Core 4.2.0, SynchronizationContextBindingScheduler
sends everything that one transaction posts as one item of the dispatcher.
SodaFlow.Bindable.ObjectModel 4.0.3 and later depend on that version. With an
earlier version, a list and a selected item that one transaction changes can
arrive in two items. Then a selected item that arrives before its list is lost,
as on the combo box of Avalonia.

The control declares its own SelectedItem property, and that property starts
the batch. A binding in XAML uses it. A binding in code must name
MorseCode.Avalonia.Controls.ComboBox.SelectedItemProperty. A binding that names
the property of the Avalonia ComboBox or of SelectingItemsControl, and a set
through a reference of the Avalonia type, go to the base and start no batch.

In C#, a file that imports both Avalonia.Controls and
MorseCode.Avalonia.Controls cannot write a plain ComboBox, because the name has
two meanings. Write global::Avalonia.Controls.ComboBox for the one of Avalonia,
or use a using alias.

MaybeConverter and MaybeConverter<T, TSelf> bind a control to a property of
the type Maybe<T>, which view models on SodaFlow use in place of null.

MaybeConverter is for a one-way binding. Some(value) gives the value, and None
gives null. One instance serves each Maybe<T>:

  Text="{Binding Note.Value, Converter={x:Static mc:MaybeConverter.Instance}}"

It cannot convert back, because it does not know which Maybe<T> to make. A
conversion back gives a binding error that names MaybeConverter<T, TSelf>, and
the binding does not write.

MaybeConverter<T, TSelf> is for a two-way binding. Close it with a sealed
subclass that has no members, and use the Instance that the base gives:

  public sealed class CourseOptionConverter
      : MaybeConverter<CourseOption, CourseOptionConverter>;

  SelectedItem="{Binding Course.Value, Mode=TwoWay,
                 Converter={x:Static app:CourseOptionConverter.Instance}}"

Toward the control, Some(value) gives the value and None gives null. Toward the
view model, null gives None and a value gives Some(value). It knows T when it
compiles, thus it uses no reflection, and trimming and compilation ahead of
time keep each part that it uses.

For each converter, a value of a different type gives a binding error, and the
binding does not write.

This package is pre-1.0. Its API can change in a minor version until 1.0.0.

---

About this package

Avalonia controls and converters for views that bind to view models written in
a functional reactive style on SodaFlow. It is part of the MorseCode toolkit,
which holds the conventions that MorseCode Software builds its own applications
with.

Targets net10.0 for Avalonia 12, and net472, net6.0, net8.0, and netstandard2.0 for Avalonia 11.
Depends on Avalonia, MorseCode.Controls.ViewModels, SodaFlow, SodaFlow.Bindable.ObjectModel, and
SodaFlow.Functional.

Source: https://github.com/MorseCode-Software/MorseCode.Toolkit
