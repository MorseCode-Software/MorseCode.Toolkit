# MorseCode.Toolkit

[![Build status](https://github.com/MorseCode-Software/MorseCode.Toolkit/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/MorseCode-Software/MorseCode.Toolkit/actions/workflows/build.yml)
[![Coverage Status](https://coveralls.io/repos/github/MorseCode-Software/MorseCode.Toolkit/badge.svg)](https://coveralls.io/github/MorseCode-Software/MorseCode.Toolkit)

The MorseCode toolkit for building applications in a functional reactive style on
[SodaFlow](https://github.com/MorseCode-Software/SodaFlow).

SodaFlow is a general-purpose library: it gives you cells, streams, and behaviors and leaves the
shape of your application to you. This toolkit is the opposite. It holds the opinions MorseCode
Software builds its own applications with — how a view model is put together, how its graph is
constructed, and how it releases what it built — packaged so that anyone who wants to write
software the same way can.

The packages are published under the `MorseCode.*` prefix and version independently. They are
pre-1.0, and their APIs will change as the applications built on them teach us what they need.

## Documentation

The documentation site is at <https://morsecode-software.github.io/MorseCode.Toolkit/>.

## Packages

- **MorseCode.Mvvm**: building blocks for view models. `ViewModelBase` is the base a view model
  builds on with MorseCode.StagedConstruction: the view model registers every subscription and
  bindable it makes during construction, and one `Dispose` releases them all, once and in order.
  Registration closes when the view model is constructed, so nothing can be left out or slipped in
  later.<br>
  [![Latest Stable Version](https://img.shields.io/nuget/v/MorseCode.Mvvm.svg)](https://www.nuget.org/packages/MorseCode.Mvvm/)
  [![Total Downloads](https://img.shields.io/nuget/dt/MorseCode.Mvvm.svg)](https://www.nuget.org/packages/MorseCode.Mvvm/)
- **MorseCode.StagedConstruction**: construction of immutable objects in ordered stages. A static
  `Create` method builds every value in local variables and hands the finished values to a
  constructor that only assigns them. A base type's `CreateBase` method trades values with its
  subclass one stage at a time, so nothing can read a partly built object and the order of the
  work is set by the types. It has no dependency on SodaFlow, though it was written for objects
  whose properties are SodaFlow graphs. The package carries its own analyzer, rules MC1001 to
  MC1007, which reports a continuation that doesn't return the result of its handle.<br>
  [![Latest Stable Version](https://img.shields.io/nuget/v/MorseCode.StagedConstruction.svg)](https://www.nuget.org/packages/MorseCode.StagedConstruction/)
  [![Total Downloads](https://img.shields.io/nuget/dt/MorseCode.StagedConstruction.svg)](https://www.nuget.org/packages/MorseCode.StagedConstruction/)

- **MorseCode.Controls.ViewModels**: what a view model gives to a control of this toolkit, with no
  dependency on a UI framework. `CreateVirtualItemsSource` builds the object that
  `VirtualizingItemsControl` binds to, from a SodaFlow `ReactiveCollection`, from a list, or from
  rows the view model makes itself. The project that holds your view models references this
  package and no UI package.<br>
  [![Latest Stable Version](https://img.shields.io/nuget/v/MorseCode.Controls.ViewModels.svg)](https://www.nuget.org/packages/MorseCode.Controls.ViewModels/)
  [![Total Downloads](https://img.shields.io/nuget/dt/MorseCode.Controls.ViewModels.svg)](https://www.nuget.org/packages/MorseCode.Controls.ViewModels/)

- **MorseCode.Controls.UI**: the code that the packages for the UI frameworks share. It has no public
  API, and comes with the package for your framework.<br>
  [![Latest Stable Version](https://img.shields.io/nuget/v/MorseCode.Controls.UI.svg)](https://www.nuget.org/packages/MorseCode.Controls.UI/)
  [![Total Downloads](https://img.shields.io/nuget/dt/MorseCode.Controls.UI.svg)](https://www.nuget.org/packages/MorseCode.Controls.UI/)

- **MorseCode.Controls.UI.Avalonia**: Avalonia controls for views that bind to view models
  on SodaFlow. `ComboBox` is a drop-in replacement for Avalonia's that applies a new list and a new
  selected item together, so a view model that changes both in one update keeps the selection it
  chose. `MaybeConverter` and `MaybeConverter<T, TSelf>` bind a control to a view model's
  `Maybe<T>`, one-way and two-way, turning the control's `null` into `None` and back.
  `VirtualizingItemsControl` shows a long list and builds the view model of a row only when the row
  is on screen. `RunOnDispatcher` listens to a SodaFlow stream or cell and runs the handler on the UI
  thread.<br>
  [![Latest Stable Version](https://img.shields.io/nuget/v/MorseCode.Controls.UI.Avalonia.svg)](https://www.nuget.org/packages/MorseCode.Controls.UI.Avalonia/)
  [![Total Downloads](https://img.shields.io/nuget/dt/MorseCode.Controls.UI.Avalonia.svg)](https://www.nuget.org/packages/MorseCode.Controls.UI.Avalonia/)

- **MorseCode.Controls.UI.Wpf**: WPF controls and helpers for views on SodaFlow. `ComboBox` is a
  drop-in replacement for WPF's that applies a new list and a new selected item together.
  `MaybeConverter` and `MaybeConverter<T, TSelf>` bind a control to a view model's `Maybe<T>`,
  one-way and two-way.
  `VirtualizingItemsControl` shows a long list and builds the view model of a row only when the row
  is on screen, and its panel, `VirtualizingRowPanel`, also works in a `ListBox`.
  `RunOnDispatcher` listens to a SodaFlow stream or cell and runs the handler on the UI thread.<br>
  [![Latest Stable Version](https://img.shields.io/nuget/v/MorseCode.Controls.UI.Wpf.svg)](https://www.nuget.org/packages/MorseCode.Controls.UI.Wpf/)
  [![Total Downloads](https://img.shields.io/nuget/dt/MorseCode.Controls.UI.Wpf.svg)](https://www.nuget.org/packages/MorseCode.Controls.UI.Wpf/)

- **MorseCode.Analyzers**: Roslyn analyzers for the conventions MorseCode Software writes C# with.
  They run in the compiler, so the build reports what they find. MC0001 reports a call whose
  arguments aren't in the order of the method's parameters, when at least one argument has a
  name. MC0002 reports an explicit cast, such as `(int)value`. MC0003 reports a primary
  constructor parameter of a class or a struct that isn't `in`. The package is a development
  dependency, so it doesn't flow to the packages of a project that uses it.<br>
  [![Latest Stable Version](https://img.shields.io/nuget/v/MorseCode.Analyzers.svg)](https://www.nuget.org/packages/MorseCode.Analyzers/)
  [![Total Downloads](https://img.shields.io/nuget/dt/MorseCode.Analyzers.svg)](https://www.nuget.org/packages/MorseCode.Analyzers/)

## Contributing

[`CONTRIBUTING.md`](CONTRIBUTING.md) says how to build and test the repository, what the published
documentation holds, and how the packages work inside.

## License

BSD 3-Clause. See [LICENSE](LICENSE).
