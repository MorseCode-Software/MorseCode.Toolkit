0.5.1

Changed: the layout of a VirtualizingRowPanel throws a NotSupportedException that names groups when
its items control shows groups through a GroupStyle. The panel never supported groups, and a list
with more than one group showed only a part of its items. A list with one group worked, and it now
throws too. To keep the groups, set a panel of WPF as the ItemsPanel of the list. To keep this
panel, take the GroupStyle out. Group descriptions with no GroupStyle show one list, and still work.

Fixed: the Tab key stops on a VirtualizingItemsControl. The scroll viewer of the default style is
now a tab stop, and with the focus on it, the keys of a WPF ScrollViewer scroll the list: the arrow
keys, Page Up and Page Down, Ctrl+Home and Ctrl+End, and Home and End in a list from left to right.
Before, the keyboard did not reach a list whose rows cannot get the focus.

This changes the tab order of a window that has the control. The list is one more tab stop, before
its rows: a list of text was not a stop and is now one stop, and a list whose rows can get the focus
has the stop on the list and then the stops on its rows. WPF draws its focus rectangle on the list
when the focus comes from the keyboard. Set IsTabStop to False on the control to get the tab order
of 0.5.0. A template of your own does not change. Bind IsTabStop of its ScrollViewer to the control
to get the stop.

Fixed: a VirtualizingRowPanel that has no limit of its length, and that no scroll viewer scrolls,
shows each row. It made containers for one length of the window only, and the other rows could not
come. That was a ListBox with ScrollViewer.CanContentScroll set to False, a list with the scroll bar
of its direction off inside a parent that gives no limit, and an items control whose template has no
scroll viewer. Such a list now makes a container for each row, as the panel of WPF does there.
ScrollIntoView on such a list scrolls the scroll viewer around it. A list that its own scroll viewer
scrolls does not change. A long list in such a place can take much longer to show than before. Give
it a limited height, so that it scrolls and makes containers only for the rows on the screen.

Fixed: a VirtualizingRowPanel leaves a row that covers the whole screen where it is when the row
comes into view. A click on a row taller than the screen scrolled back to the top of that row, and
Page Down could not get past it. In a list with rows wider than the screen, each arrow key scrolled
back to the left.

Fixed: a VirtualizingRowPanel shows a list whose items are their own containers, such as a ListBox
of ListBoxItem or an ItemsControl of elements. After a shown item was replaced, each later layout
threw an ArgumentOutOfRangeException. With the VirtualizationMode Recycling, a row could also show a
different item, and items of different types gave an InvalidOperationException.

Fixed: with a VirtualizingStackPanel in pixel mode and rows of different heights, a
VirtualizingItemsControl no longer loses a scroll request that came while the list was hidden.

Fixed: a VirtualizingItemsControl still shows the rows of its Source after it refuses an
ItemsSource. An app that caught the exception had a control that showed the list that the app set,
or no rows after a null.

0.5.0

New: VirtualizingItemsControl, the control that MorseCode.Controls.UI.Avalonia has for Avalonia. It
shows a long list whose rows are heavy to build. Bind its Source to the IVirtualItemsSource that the
view model makes with CreateVirtualItemsSource. The control reports the positions on the screen, and
the view model builds rows for only those positions. Each other position shows the
PlaceholderTemplate. The view model scrolls the list through the source, and code of the view calls
ScrollIntoView(int). The control has a default style of its own, and the style of ListBox does not
apply to it.

New: VirtualizingRowPanel, the panel of that control, which also works in a ListBox whose rows have
different heights. Set it as the ItemsPanel. It keeps the height of each row that showed, so the
rows on screen stay where they are when a row above them changes its height, when rows are added or
removed above them, and when a scroll up brings rows that did not show yet. It scrolls by pixels in
the two orientations, keeps the container that has the keyboard focus, and uses its containers again
when the VirtualizationMode of the list is Recycling. It sets the ScrollUnit of the list to Pixel,
and it does not support groups.

The package now also depends on MorseCode.Controls.ViewModels [0.3.0, 0.4.0-0.0), which has the
types of the source, and on MorseCode.Controls.UI [0.1.0, 0.2.0-0.0), which holds the code that the
UI packages share and has no public API.

0.4.0

New: ComboBox, a drop-in replacement for the combo box of WPF, as MorseCode.Controls.UI.Avalonia has
for Avalonia. It applies a new list and a new selected item together when both have a binding and a
view model changes them in one transaction. The combo box of WPF writes null to the view model when
the new list does not have the old item. Until the end of the turn of the dispatcher, ItemsSource and
Items give the old list. The control has the style that the application gives to the combo box of
WPF, and an implicit style for the type of this control has no effect.

New: MaybeConverter and MaybeConverter<T, TSelf>, the converters that
MorseCode.Controls.UI.Avalonia has for Avalonia. They bind a control to a property of type Maybe<T>
of a view model.

MaybeConverter is for a one-way binding. Some(value) gives the value, and None gives null:

  Text="{Binding Note.Value, Converter={x:Static mc:MaybeConverter.Instance}}"

MaybeConverter<T, TSelf> is for a two-way binding. Close it with a sealed subclass that has no
members, and use the Instance of the subclass:

  public sealed class CourseOptionConverter : MaybeConverter<CourseOption, CourseOptionConverter>;

A value of the wrong type gives DependencyProperty.UnsetValue, so the binding writes nothing to the
view model. The message goes to PresentationTraceSources.DataBindingSource, with the binding errors
of WPF.

The package now also depends on SodaFlow.Functional [4.1.1, 5.0.0-0.0), which SodaFlow already
brought in.

0.3.0

The first release. This package holds the helpers of the MorseCode toolkit for WPF. Its first
version is 0.3.0 so that it has the same version as MorseCode.Controls.UI.Avalonia, the package for
Avalonia.

New: RunOnDispatcher, an extension method of the Stream and the Cell of SodaFlow. It listens to the
stream or the cell, and runs the handler on the Dispatcher that the caller gives. The handler runs
after the transaction, in the sequence of the transactions, so it can use a control and it can send
to a sink. An exception in the handler raises Dispatcher.UnhandledException.

The package targets net472, net8.0-windows, and net10.0-windows, and depends on SodaFlow
[6.1.1, 7.0.0-0.0).
