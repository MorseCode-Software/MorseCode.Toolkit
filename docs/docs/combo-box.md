---
title: ComboBox
---

# ComboBox

> [!NOTE]
> The combo box for WPF is in version 0.4.0 of `MorseCode.Controls.UI.Wpf`, which is not yet on
> nuget.org.

This `ComboBox` replaces the one of your UI framework in views that bind to view models on SodaFlow.
Use it everywhere you would use the framework's. It is a drop-in replacement: the same properties,
bindings, theme, and template, with changes that make it behave correctly when its values come from a
SodaFlow graph.

Today the change is this: the combo box applies a new list and a new selected item together, so a
view model that changes both in one update keeps the selection it chose.

There is one for each UI framework, in the package for that framework:

| Framework | Package and namespace |
| --- | --- |
| Avalonia | `MorseCode.Controls.UI.Avalonia` |
| WPF | `MorseCode.Controls.UI.Wpf` |

## Using it

Add the namespace to the view, and write `mc:ComboBox` where you would write `ComboBox`. In Avalonia:

```xml
<UserControl xmlns:mc="clr-namespace:MorseCode.Controls.UI.Avalonia;assembly=MorseCode.Controls.UI.Avalonia">

    <mc:ComboBox ItemsSource="{Binding Courses.Value}"
                 SelectedItem="{Binding Course.Value, Mode=TwoWay}" />

</UserControl>
```

In WPF, only the namespace is different:

```xml
xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
```

`SelectedItem` binds two-way by default, as on the framework's combo box. The style that your
application gives to `ComboBox` applies to it too.

A `<ComboBox>` with no prefix in a view is the framework's, so a search for `<ComboBox` finds any
that were missed.

### Styles in WPF

The control always takes the style for WPF's `ComboBox`. An implicit style whose `TargetType` is
`mc:ComboBox` has no effect. To give the control a style of its own, set its `Style` property.

### In C#

The two classes have the same name. A file that imports the namespaces of both, such as
`Avalonia.Controls` and `MorseCode.Controls.UI.Avalonia`, and writes a plain `ComboBox` does not
compile (CS0104). Write `global::Avalonia.Controls.ComboBox` or
`System.Windows.Controls.ComboBox` for the framework's, or use a `using` alias for one of them.

## The problem it solves

A view model often changes a combo box's list and its selection at the same moment. Opening a
form to edit a record is the usual case: the form loads the list of choices and picks the
record's current choice in one SodaFlow transaction.

The framework's `ComboBox` applies each property as it arrives. In between, it can clear its
selection, or in Avalonia go back to the old item, and a two-way binding writes that to the view
model. The view model takes it as the user's choice, and ends up with a value nobody chose.

## What it does

A change of `ItemsSource` and a change of `SelectedItem` that reach the UI thread together are
applied together, before the next frame. The binding writes nothing back for the steps in between.

When the user picks an item, the binding writes it to the view model, as with any combo box.

A selected item that the list doesn't contain works as it does for the framework's combo box:

- **Avalonia**: the combo box selects nothing, and the binding writes `null` back.
- **WPF**: the combo box keeps the old item, and nothing is written. It selects the new item when a
  list that has it arrives.

### In Avalonia, bind `SelectedItem` in XAML, or through this control's property

The Avalonia control has a `SelectedItem` property of its own. Only a change that comes through that property
joins the other one:

- A XAML binding on an `mc:ComboBox` uses the control's own property.
- In code, bind `MorseCode.Controls.UI.Avalonia.ComboBox.SelectedItemProperty`. A binding made with
  Avalonia's `ComboBox.SelectedItemProperty` or `SelectingItemsControl.SelectedItemProperty` goes
  straight to the base.
- Setting `SelectedItem` through a variable typed as Avalonia's `ComboBox` goes straight to the base
  too.

The same choice matters for a style or a listener. When a list and a selected item arrive together,
this control's property changes once, to the result. Avalonia's property also changes for each step in
between, such as `null` when the new list doesn't have the old item.

`SelectionChanged` is Avalonia's event, so it can be raised for those steps too. It is raised before
the binding writes back a selection that the new list lost, so read the selected item from the combo
box in its handler, and not from the view model.

### In WPF, bind both properties

The WPF control applies the two together when `ItemsSource` and `SelectedItem` both have a binding.
Until the end of the dispatcher work that changed them, `ItemsSource` and `Items` still give the old
list. A list that your code sets with no binding applies at once.

## Change both in one transaction

Both changes must reach the UI thread in one piece of dispatcher work.

SodaFlow's `SynchronizationContextBindingScheduler` does this: everything one transaction posts
reaches the UI thread as a single piece of work, in the order it was posted. A view model that
changes the list and the selection in one transaction is enough.

A list and a selection that arrive in separate pieces of work still work when the list arrives
first, because the list already has the item when the selection comes.

## What it does not cover

The control applies the list together with `SelectedItem`. A combo box that binds `SelectedValue`
instead behaves as the framework's does: each change applies as it arrives, and the binding can
write `null` when the list changes. Bind `SelectedItem` when the view model changes the list and the
selection together.

The control covers replacements of `ItemsSource`. A change inside the same collection, such as
removing the selected item from an `ObservableCollection`, is handled as the framework's combo box
handles it.
