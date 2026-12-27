# MorseCode.Controls.UI.Wpf

WPF controls and helpers for views on SodaFlow.

```bash
dotnet add package MorseCode.Controls.UI.Wpf
```

Reference it from the project that holds your views. It holds:

- `ComboBox`, a drop-in replacement for WPF's, which applies a new list and a new selected item
  together.
- `MaybeConverter` and `MaybeConverter<T, TSelf>`, which bind a control to a view model's
  `Maybe<T>`, one-way and two-way.
- `RunOnDispatcher`, which listens to a SodaFlow stream or cell and runs the handler on the UI
  thread.
- `VirtualizingItemsControl`, which shows a long list and builds the view model of a row only when
  the row is on screen.
- `VirtualizingRowPanel`, the panel of that control. It also works in a `ListBox` whose rows have
  different heights. The rows on screen stay where they are when a row above them changes its
  height.

## ComboBox

```xml
<mc:ComboBox xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
             ItemsSource="{Binding Courses.Value}"
             SelectedItem="{Binding Course.Value}" />
```

Use it in place of WPF's combo box. A view model that changes the list and the selected item in one
transaction then keeps the selection it chose.

## MaybeConverter

```xml
<TextBlock xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
           Text="{Binding Note.Value, Converter={x:Static mc:MaybeConverter.Instance}}" />
```

A value gives the value, and `None` gives `null`. A two-way binding needs a subclass of
`MaybeConverter<T, TSelf>` for the type of the value, which the page below shows.

## VirtualizingItemsControl

```xml
<mc:VirtualizingItemsControl xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
                             Source="{Binding Source}"
                             ItemTemplate="{StaticResource RowTemplate}"
                             PlaceholderTemplate="{StaticResource PlaceholderTemplate}" />
```

The view model makes the source with `CreateVirtualItemsSource`, from the package
`MorseCode.Controls.ViewModels`, which comes with this one.

## VirtualizingRowPanel

```xml
<ListBox xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
         ItemsSource="{Binding Messages.Value}">
    <ListBox.ItemsPanel>
        <ItemsPanelTemplate>
            <mc:VirtualizingRowPanel />
        </ItemsPanelTemplate>
    </ListBox.ItemsPanel>
</ListBox>
```

It scrolls by pixels. It doesn't support groups: in a list that shows groups through a `GroupStyle`,
its layout throws a `NotSupportedException`. In a list whose scroll viewer doesn't scroll it, such
as a `ListBox` with `ScrollViewer.CanContentScroll="False"`, it makes a container for every row.

## RunOnDispatcher

```csharp
this.listener = statusCell.RunOnDispatcher(this.Dispatcher, text => this.Text = text);
```

Keep the listener for as long as the handler has to run, and dispose it when the control leaves the
screen.

## Documentation

- [ComboBox](https://morsecode-software.github.io/MorseCode.Toolkit/docs/combo-box.html)
- [MaybeConverter](https://morsecode-software.github.io/MorseCode.Toolkit/docs/maybe-converter.html)
- [RunOnDispatcher](https://morsecode-software.github.io/MorseCode.Toolkit/docs/run-on-dispatcher.html)
- [VirtualizingItemsControl](https://morsecode-software.github.io/MorseCode.Toolkit/docs/virtualizing-items-control.html)
- [Which package do I install?](https://morsecode-software.github.io/MorseCode.Toolkit/docs/packages.html)
- [API reference](https://morsecode-software.github.io/MorseCode.Toolkit/api/index.html)

The source is at <https://github.com/MorseCode-Software/MorseCode.Toolkit>, under the BSD 3-Clause
license.
