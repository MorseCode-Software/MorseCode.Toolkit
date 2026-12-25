# MorseCode.Controls.UI.Wpf

WPF helpers for views and controls on SodaFlow.

```bash
dotnet add package MorseCode.Controls.UI.Wpf
```

Reference it from the project that holds your views. It holds:

- `MaybeConverter` and `MaybeConverter<T, TSelf>`, which bind a control to a view model's
  `Maybe<T>`, one-way and two-way.
- `RunOnDispatcher`, which listens to a SodaFlow stream or cell and runs the handler on the UI
  thread.

## MaybeConverter

```xml
<TextBlock xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
           Text="{Binding Note.Value, Converter={x:Static mc:MaybeConverter.Instance}}" />
```

A value gives the value, and `None` gives `null`. A two-way binding needs a subclass of
`MaybeConverter<T, TSelf>` for the type of the value, which the page below shows.

## RunOnDispatcher

```csharp
this.listener = statusCell.RunOnDispatcher(this.Dispatcher, text => this.Text = text);
```

Keep the listener for as long as the handler has to run, and dispose it when the control leaves the
screen.

## Documentation

- [MaybeConverter](https://morsecode-software.github.io/MorseCode.Toolkit/docs/maybe-converter.html)
- [RunOnDispatcher](https://morsecode-software.github.io/MorseCode.Toolkit/docs/run-on-dispatcher.html)
- [Which package do I install?](https://morsecode-software.github.io/MorseCode.Toolkit/docs/packages.html)
- [API reference](https://morsecode-software.github.io/MorseCode.Toolkit/api/index.html)

The source is at <https://github.com/MorseCode-Software/MorseCode.Toolkit>, under the BSD 3-Clause
license.
