---
title: Which package do I install?
---

# Which package do I install?

The packages version independently, and all of them are pre-1.0.

| Package | Install it when | Depends on |
| --- | --- | --- |
| `MorseCode.Mvvm` | You write view models on SodaFlow. | `SodaFlow.Bindable.ObjectModel`, `MorseCode.StagedConstruction` |
| `MorseCode.StagedConstruction` | You want to build immutable objects in ordered stages. | Nothing |
| `MorseCode.Controls.ViewModels` | Your view models give their data to a control of this toolkit. | `SodaFlow`, `SodaFlow.Bindable.ObjectModel`, `SodaFlow.Collections`, `SodaFlow.Functional`, `MorseCode.Mvvm` |
| `MorseCode.Controls.UI.Avalonia` | Your views are Avalonia, and bind to view models on SodaFlow. | `Avalonia`, `SodaFlow`, `SodaFlow.Bindable.ObjectModel`, `SodaFlow.Functional`, `MorseCode.Controls.UI`, `MorseCode.Controls.ViewModels` |
| `MorseCode.Controls.UI.Wpf` | Your views are WPF, and bind to view models on SodaFlow. | `SodaFlow`, `SodaFlow.Functional`, `MorseCode.Controls.UI`, `MorseCode.Controls.ViewModels` |
| `MorseCode.Controls.UI` | Never by itself. The package for your UI framework brings it in. | `MorseCode.Controls.ViewModels` |
| `MorseCode.Analyzers` | You want the build to report code that breaks the conventions MorseCode writes C# with. | Nothing |

## MorseCode.Mvvm

```bash
dotnet add package MorseCode.Mvvm
```

Building blocks for view models. It holds:

- `ViewModelBase`, which a view model builds on. It registers every subscription and bindable the
  view model makes during construction, and one `Dispose` releases them. See
  [View models](view-models.md).
- `IViewModel`, the interface a view model shows to its view.
- The `Disposable` helpers that `ViewModelBase` uses: `Composite`, `FromAction`, and `Empty`. See
  [The Disposable helpers](disposable.md).

## MorseCode.StagedConstruction

```bash
dotnet add package MorseCode.StagedConstruction
```

Construction of immutable objects in ordered stages. It has no dependency on SodaFlow, though it
was written for objects whose properties are SodaFlow graphs. See
[Staged construction](staged-construction.md).

The package carries its own analyzer, which reports a continuation that doesn't return the result of
its handle. It runs in every project that has the package anywhere in its dependencies, so a project
that references `MorseCode.Mvvm` or a package of controls gets it too, with nothing to
install. The analyzer needs the .NET 7 SDK or later, or Visual Studio 2022 17.4 or later, and an
older compiler doesn't run it. See [Continuation rules](continuation-rules.md).

## MorseCode.Controls.ViewModels

```bash
dotnet add package MorseCode.Controls.ViewModels
```

What a view model gives to a control of this toolkit, with no dependency on a UI framework.
Reference it from the project that holds your view models. It holds:

- `CreateVirtualItemsSource` and `CreateVirtualItemsSourceByKey`, extension methods of the `IOutput`
  of a `ViewModelBase`. They make the object a view model gives to `VirtualizingItemsControl`.
- `IVirtualItemsSource` and `IVirtualItemsSource<TRow>`, the types of that object.
- `VirtualRows`, `ReportedRange`, `ItemRange`, and `ScrollRequest`, the values that travel between
  the control and the view model.

See [VirtualizingItemsControl](virtualizing-items-control.md).

It has the same targets as `MorseCode.Mvvm`, so a project of view models keeps the targets it has.
`MorseCode.Controls.UI.Avalonia` and `MorseCode.Controls.UI.Wpf` depend on it, so a project of views
gets it without asking.

## MorseCode.Controls.UI.Avalonia

```bash
dotnet add package MorseCode.Controls.UI.Avalonia
```

Avalonia controls for views that bind to view models on SodaFlow. Reference it from the project
that holds your views. The versions before 0.3.0 have the package id, the assembly name, and the
namespace `MorseCode.Avalonia.Controls`. It holds:

- `ComboBox`, a drop-in replacement for Avalonia's, which applies a new list and a new selected
  item together. Use it in its place. See [ComboBox](combo-box.md).
- `MaybeConverter` and `MaybeConverter<T, TSelf>`, which bind a control to a view model property of
  type `Maybe<T>`, one-way and two-way, turning the control's `null` into `None` and back. See
  [MaybeConverter](maybe-converter.md).
- `VirtualizingItemsControl`, which shows a long list over a SodaFlow `ReactiveCollection` and
  builds the heavy view model of a row only when the row is on screen. The view model builds what
  the control binds to with `MorseCode.Controls.ViewModels`. See
  [VirtualizingItemsControl](virtualizing-items-control.md).
- `VirtualizingRowPanel`, the panel of that control. It also works in an `ItemsControl` or a
  `ListBox` whose rows have different heights. The rows on screen stay where they are when a row
  above them changes its height. Set it as the `ItemsPanel`.
- `RunOnDispatcher`, which listens to a SodaFlow stream or cell and runs the handler on the UI
  thread. See [RunOnDispatcher](run-on-dispatcher.md).

It targets `net472`, `net6.0`, `net8.0`, `net10.0`, and `netstandard2.0`. NuGet picks the build by
the target framework of your project, so the framework also decides the version of Avalonia:

| Your project targets | Avalonia |
| --- | --- |
| `net10.0` or later | 12.1.3 or later |
| Anything earlier, such as `net9.0`, `net8.0`, or `net472` | 11.3.24 or later, below 12 |

A project on `net10.0` can't stay on Avalonia 11: the restore fails with NU1605. Target `net9.0` or
earlier, or move the project to Avalonia 12.

Below .NET 10, Avalonia 12 has no support for iOS or Android, so the builds for those frameworks use
Avalonia 11. A project can target an earlier framework for some apps and `net10.0` for others, with
the matching version of Avalonia on each. The controls and converters are the same in every build.

To use Avalonia 12, target `net10.0`. With Avalonia 12 on an earlier framework, the controls throw at
run time, for example a `TypeLoadException`. The restore reports it first:

- The warning NU1608, when your project references `Avalonia` 12 itself.
- The error NU1107, when Avalonia 12 comes with another package, such as `Avalonia.Desktop` 12. Its
  text advises a reference to `Avalonia` 12. Don't add one: the project then builds, and the controls
  throw. Use version 11 of the other package.

### A library of views

A library of views that an app on `net10.0` uses needs a `net10.0` build of its own. The app gets
Avalonia 12, and a build for an earlier framework is compiled for Avalonia 11. Its views can then
throw, for example a `TypeLoadException` or a `MissingMethodException`, and neither the restore nor the
build warns about it. Give the library both targets:

```xml
<TargetFrameworks>net8.0;net10.0</TargetFrameworks>
```

## MorseCode.Controls.UI.Wpf

```bash
dotnet add package MorseCode.Controls.UI.Wpf
```

WPF controls and helpers for views that bind to view models on SodaFlow. Reference it from the
project that holds your views. It holds:

- `ComboBox`, a drop-in replacement for WPF's, which applies a new list and a new selected item
  together. Use it in its place. See [ComboBox](combo-box.md).
- `MaybeConverter` and `MaybeConverter<T, TSelf>`, which bind a control to a view model property of
  type `Maybe<T>`, one-way and two-way, turning the control's `null` into `None` and back. See
  [MaybeConverter](maybe-converter.md).
- `RunOnDispatcher`, which listens to a SodaFlow stream or cell and runs the handler on the UI
  thread. See [RunOnDispatcher](run-on-dispatcher.md).
- `VirtualizingItemsControl`, which shows a long list over a SodaFlow `ReactiveCollection` and
  builds the heavy view model of a row only when the row is on screen. See
  [VirtualizingItemsControl](virtualizing-items-control.md).
- `VirtualizingRowPanel`, the panel of that control. It also works in a `ListBox` whose rows have
  different heights. The rows on screen stay where they are when a row above them changes its
  height. It scrolls by pixels. It doesn't support groups: in a list that shows groups through a
  `GroupStyle`, its layout throws a `NotSupportedException`. In a list whose scroll viewer doesn't
  scroll it, such as a `ListBox` with `ScrollViewer.CanContentScroll="False"`, it makes a container
  for every row. Set it as the `ItemsPanel`:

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

It targets `net472`, `net8.0-windows`, and `net10.0-windows`.

## MorseCode.Controls.UI

The code that the packages for the UI frameworks share. It has no public API, so don't reference it
yourself. NuGet installs it with `MorseCode.Controls.UI.Avalonia` and `MorseCode.Controls.UI.Wpf`.

## MorseCode.Analyzers

```bash
dotnet add package MorseCode.Analyzers
```

Roslyn analyzers that run in the compiler, so the build reports what they find. It holds these
rules:

- MC0001, which reports a call whose arguments aren't in the order of the method's parameters,
  when at least one argument has a name. See [Named argument order](named-argument-order.md).
- MC0002, which reports an explicit cast, such as `(int)value`, so the few that are needed stand
  out. See [Explicit cast](explicit-cast.md).
- MC0003, which reports a primary constructor parameter of a class or a struct that isn't `in`.
  See [Primary constructor parameter](primary-constructor-parameter.md).

It also holds code fixes for MC0001 and MC0003, which an editor offers next to the warning. Each
rule's page says what its fix does.

It's a development dependency: NuGet adds it with `PrivateAssets="all"`, and it doesn't flow to
the packages of a project that uses it. It needs the .NET 7 SDK or later, or Visual Studio 2022
17.4 or later.

## Trimming and native AOT

The .NET 8 builds of `MorseCode.StagedConstruction`, `MorseCode.Mvvm`,
`MorseCode.Controls.ViewModels`, `MorseCode.Controls.UI`, and `MorseCode.Controls.UI.Avalonia`, and
the .NET 10 build of `MorseCode.Controls.UI.Avalonia`, are marked as compatible with trimming and
native AOT. The other builds aren't marked. `MorseCode.Controls.UI.Wpf` isn't marked either, because
WPF doesn't support trimming or native AOT.

The mark covers the code of these packages. `SodaFlow.Core` 6, which they depend on, carries the
same mark on its .NET 8 build.

## Version ranges

A package of this repository states its dependency on another package of this repository, and its
dependency on a SodaFlow package, as a range that ends before the next breaking version.
`MorseCode.Mvvm` depends on `MorseCode.StagedConstruction` this way, `MorseCode.Controls.ViewModels`
on `MorseCode.Mvvm`, `MorseCode.Controls.UI.Avalonia` on `MorseCode.Controls.ViewModels` and
`MorseCode.Controls.UI`, and `MorseCode.Controls.UI.Wpf` on the same two.

On its own, NuGet never picks a version past the end of a range. If your project asks for one
directly, NuGet uses it and warns with NU1608. Don't ignore that warning: the pairing can fail at
run time.

From 1.0.0 the next breaking version is the next major, so 1.4.2 gets `[1.4.2, 2.0.0-0.0)`. Below
1.0.0 it is the next minor, because a 0.x package takes its breaking changes in the minor version.
`MorseCode.Mvvm` 0.3.0, for example, depends on `MorseCode.StagedConstruction`
`[0.3.0, 0.4.0-0.0)`.

The `-0.0` keeps out the prereleases of the next breaking version too. These packages need NuGet
4.3.0 or later.

The dependency on Avalonia is a floor only, apart from the builds for Avalonia 11, whose range ends
before Avalonia 12. To move to a new major version of SodaFlow, wait for a release of the packages
here that accepts it. A new major version of SodaFlow means a new major version of the packages
here.

Until 1.0.0, the API of each package can change in a minor version. Read the release notes of a
package before you update it. A package carries the notes of its own version, and a link to the
notes of any earlier version.
