# MorseCode.Controls.UI.Wpf

WPF helpers for views and controls that listen to SodaFlow streams and cells.

```bash
dotnet add package MorseCode.Controls.UI.Wpf
```

Reference it from the project that holds your views. It holds `RunOnDispatcher`, which listens to a
SodaFlow stream or cell and runs the handler on the UI thread:

```csharp
this.listener = statusCell.RunOnDispatcher(this.Dispatcher, text => this.Text = text);
```

Keep the listener for as long as the handler has to run, and dispose it when the control leaves the
screen.

## Documentation

- [RunOnDispatcher](https://morsecode-software.github.io/MorseCode.Toolkit/docs/run-on-dispatcher.html)
- [Which package do I install?](https://morsecode-software.github.io/MorseCode.Toolkit/docs/packages.html)
- [API reference](https://morsecode-software.github.io/MorseCode.Toolkit/api/index.html)

The source is at <https://github.com/MorseCode-Software/MorseCode.Toolkit>, under the BSD 3-Clause
license.
