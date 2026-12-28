---
title: Upgrade from 0.2 to 0.3
---

# Upgrade from 0.2 to 0.3

This page lists what you change to move from the 0.2 versions of the packages to the 0.3 versions.
Move all of them together: the 0.3 packages depend on each other, and none of them works with a 0.2
version of another.

The release notes on the nuget.org page of each version list everything else that is new. The WPF
package has no 0.2 version, so nothing on this page is about it.

## The packages

| In 0.2 | In 0.3 |
| --- | --- |
| `MorseCode.StagedConstruction` | `MorseCode.StagedConstruction` |
| `MorseCode.Mvvm` | `MorseCode.Mvvm` |
| `MorseCode.Avalonia.Controls` | `MorseCode.Controls.UI.Avalonia` in the project with your views |
| | `MorseCode.Controls.ViewModels` in the project with your view models |

- **The Avalonia package has a new name.** Replace the package reference, and change the namespace
  `MorseCode.Avalonia.Controls` to `MorseCode.Controls.UI.Avalonia` in code and in XAML:

  ```xml
  xmlns:mc="clr-namespace:MorseCode.Controls.UI.Avalonia;assembly=MorseCode.Controls.UI.Avalonia"
  ```

- **What a view model uses is in its own package.** `VirtualRows` and `ItemRange` are in the
  namespace `MorseCode.Controls.ViewModels`, in the package of that name. A project of view models
  references only that one, and needs no reference to Avalonia.
- **Avalonia 12 needs `net10.0`.** On an earlier framework, the package uses Avalonia 11.3.24 or
  later. A project on `net8.0` or `net9.0` with Avalonia 12 moves to `net10.0`, or goes back to
  Avalonia 11. [Which package do I install?](packages.md#morsecodecontrolsuiavalonia) has the table,
  and says what a library of views needs.
- **SodaFlow 6.1 is required.** SodaFlow has an
  [upgrade page](https://morsecode-software.github.io/SodaFlow/docs/upgrading.html) of its own.
- **NuGet 4.3.0 or later is required.**

## Staged construction

`Construct` and `Advance` return a `Constructed<TResult>`, where they returned a `TResult`. A
continuation returns that value.

A `Create` method that ends with `construct.Construct(...)` or `next.Advance(...)` stays as it is.
Change these:

- **A `CreateBase` of your own** reads `Value` from what the continuation returns:

  ```csharp
  // 0.2
  return continuation(output, Constructor.From(values));

  // 0.3
  return continuation(output, Constructor.From(values)).Value;
  ```

- **A continuation with a written return type** returns `Constructed<TResult>`. This is a named
  method, a local function, or a lambda with an explicit type.
- **A subclass of `Stage<,,>`** returns `Constructed<TResult>` from `AdvanceCore`. `ConstructCore`
  of `Constructor<T>` stays as it is.
- **A `StageContinuation` for a base class** no longer accepts one for a derived class. Write the
  lambda again with the type that you need.

The package also brings the rules MC1001 to MC1007, which report a continuation that doesn't return
the result of its handle. A build that treats warnings as errors can fail on one. See
[Continuation rules](continuation-rules.md).

## View models

- **Put a forward reference outside `CreateBase`.** `Construct` no longer returns the view model, so
  a forward reference inside the continuation doesn't compile:

  ```csharp
  // 0.2
  ViewModelBase.CreateBase(bindingScheduler, (output, construct) =>
      ForwardReference<CounterViewModel>.WithoutCaptures(viewModelLoop =>
      {
          // ...
          return construct.Construct(viewModelBase => new CounterViewModel(viewModelBase, count));
      }));

  // 0.3
  ForwardReference<CounterViewModel>.WithoutCaptures(viewModelLoop =>
      ViewModelBase.CreateBase(bindingScheduler, (output, construct) =>
      {
          // ...
          return construct.Construct(viewModelBase => new CounterViewModel(viewModelBase, count));
      }));
  ```

  The forward reference makes the transaction, so take out a `Transaction.Run` around the graph. See
  [A view model with a loop](view-models.md#a-view-model-with-a-loop).

- **`IOutput.AddListener` takes an `IListener`,** where it took an `IWeakListener`. Pass what
  `Listen` returns.
- **`BindableFactory` has no `CreateOneWayToSource`.** Use `CreateTwoWay`, or `CreateBindableAction`
  for a value that the view only sends.
- **An optional comparer or enablement cell is an overload.** Leave the argument out where you
  passed `null`.
- **`CreateScrollRequest` is gone.** The source of the list makes the request: see the next section.
- **`CreateBase` checks its result.** It throws an `InvalidOperationException` when the continuation
  returns something other than what `Construct` gave. To add values to the base, use
  `construct.Select`, as [Bases with several stages](multi-stage.md) shows.

## VirtualizingItemsControl

The control binds one property, `Source`, where it bound four. The view model makes the source, and
the source does what the slice, the map, the range, and the scroll request did.

In the view model:

```csharp
// 0.2
CellSink<int> offsetCellSink = Cell.CreateSink(0);
CellSink<int> limitCellSink = Cell.CreateSink(0);

MappedItems<RowViewModel> rows = collection
    .Slice(offsetCell: offsetCellSink, limitCell: limitCellSink)
    .Map(project: key => new RowViewModel(key), onEvicted: static row => row.Dispose());

Cell<VirtualRows> rowsCell = offsetCellSink.Lift(
    rows.Items,
    static (first, items) => new VirtualRows(first, items.Cast<object?>().ToList()));

ITwoWayBindableValue<Maybe<int>> scrollRequest =
    output.BindableFactory.CreateScrollRequest(scrollToStreamSink);
```

```csharp
// 0.3
IVirtualItemsSource source = output.CreateVirtualItemsSource(
    collection: collection,
    project: key => new RowViewModel(key),
    onEvicted: static row => row.Dispose(),
    scrollRequestsStream: scrollToStreamSink);
```

In the view:

```xml
<!-- 0.2 -->
<mc:VirtualizingItemsControl TotalCount="{Binding Count.Value}"
                             Rows="{Binding RowsAtOffset.Value}"
                             VisibleRange="{Binding VisibleRange, Mode=OneWayToSource}"
                             ScrollRequest="{Binding ScrollRequest.Value}"
                             Buffer="10">

<!-- 0.3 -->
<mc:VirtualizingItemsControl Source="{Binding Source}">
```

Take out the property of the view model that received `VisibleRange`, and the bindables for the
count and the rows.

| In 0.2 | In 0.3 |
| --- | --- |
| `TotalCount` of the control | `TotalCount` of `VirtualRows`. `CreateVirtualItemsSource` sets it. |
| `Rows` of the control | `Rows` of the source. |
| `VisibleRange` of the control, an `ItemRange` with the buffer in it | A `ReportedRange`. `Visible` is what is on screen, and `Constructed` is what the control wants rows for. |
| `ScrollRequest` of the control, a `Maybe<int>` | `ScrollRequest` of the source. Pass a stream of positions as `scrollRequestsStream`. |
| `Buffer` of the control | Nothing. The control decides how far ahead it asks. |

A view model that builds its own rows, with no `ReactiveCollection`, uses another overload. See
[When the rows do not come from a
collection](virtualizing-items-control.md#when-the-rows-do-not-come-from-a-collection).

Then check these in your views:

- **A row view reads its values from bindings.** The control gives a view that it already has to
  another row, so a value that code sets while it builds the view stays from the row before. See
  [Bind the row view to its row](virtualizing-items-control.md#bind-the-row-view-to-its-row).
- **State that isn't bound can show on another row,** such as a selection in a text box. Bind it, or
  set `RecyclesRowViews` to `False`.
- **Give the list a limited height.** In a `StackPanel`, or in a `ScrollViewer` of your own, the
  list is as high as its rows only up to the height of the window, and then scrolls by itself.
- **The default panel is `VirtualizingRowPanel`.** The `Bounds` of a container are relative to the
  screen, and not to the start of the list.
- **`ContainerPrepared` isn't raised when the row of a position changes,** only when Avalonia makes
  the container.

## ComboBox

- **`SelectedItem` is a property of this control.** Code that names the property of Avalonia, in a
  listener or a style, names `MorseCode.Controls.UI.Avalonia.ComboBox.SelectedItemProperty`.
- **`SelectionChanged` is raised before the binding writes back** a selection that a new list
  doesn't have. A handler that reads the view model then still sees the old value.
