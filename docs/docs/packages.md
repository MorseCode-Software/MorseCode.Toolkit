---
title: Which package do I install?
---

# Which package do I install?

> [!NOTE]
> This page describes version 0.3.0 of the libraries, which is not yet on nuget.org.

The packages version independently, and all of them are pre-1.0.

| Package | Install it when | Depends on |
| --- | --- | --- |
| `MorseCode.Mvvm` | You write view models on SodaFlow. | `SodaFlow.Bindable.ObjectModel`, `MorseCode.StagedConstruction` |
| `MorseCode.StagedConstruction` | You want to build immutable objects in ordered stages. | Nothing |
| `MorseCode.Controls.ViewModels` | Your view models give their data to a control of this toolkit. | `SodaFlow`, `SodaFlow.Bindable.ObjectModel`, `SodaFlow.Collections`, `SodaFlow.Functional`, `MorseCode.Mvvm` |
| `MorseCode.Controls.UI.Avalonia` | Your views are Avalonia, and bind to view models on SodaFlow. | `Avalonia`, `SodaFlow`, `SodaFlow.Bindable.ObjectModel`, `SodaFlow.Functional`, `MorseCode.Controls.ViewModels` |
| `MorseCode.Controls.UI.Wpf` | Your WPF views or controls listen to SodaFlow streams and cells. | `SodaFlow` |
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
that references `MorseCode.Mvvm` or `MorseCode.Controls.UI.Avalonia` gets it too, with nothing to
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
- `VirtualRows`, `ReportedRange`, and `ItemRange`, the values that travel between the control and
  the view model.

See [VirtualizingItemsControl](virtualizing-items-control.md).

It has the same targets as `MorseCode.Mvvm`, so a project of view models keeps the targets it has.
`MorseCode.Controls.UI.Avalonia` depends on it, so a project of views gets it without asking.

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
- `RunOnDispatcher`, which listens to a SodaFlow stream or cell and runs the handler on the UI
  thread. See [RunOnDispatcher](run-on-dispatcher.md).

It targets `net8.0` and `net10.0`, as Avalonia 12 does, rather than the older targets of the other
packages. From 0.3.0, it also has a `net9.0` build, for Avalonia 11.

NuGet picks the build by the target framework of your project, so the framework also decides the
version of Avalonia:

| Your project targets | Avalonia |
| --- | --- |
| `net8.0`, `net10.0`, or later | 12.1.3 or later |
| `net9.0` | 11.3.24 or later, below 12 |

The `net9.0` build is for an iOS app that an older Xcode has to build. Avalonia 12 supports iOS only
on .NET 10 with the iOS 26 SDK, and an app on `net9.0-ios` has to use Avalonia 11. A project can
target `net9.0` for that app and a later framework for the others, with the matching version of
Avalonia on each. The controls and converters are the same in both builds.

A `net9.0` project can't use this package with Avalonia 12. The restore warns with NU1608, and the
controls throw a `MissingMethodException` at run time. Target `net10.0` or `net8.0` instead.

## MorseCode.Controls.UI.Wpf

```bash
dotnet add package MorseCode.Controls.UI.Wpf
```

Helpers for WPF views and controls on SodaFlow. Reference it from the project that holds your views.
It holds `RunOnDispatcher`, which listens to a SodaFlow stream or cell and runs the handler on the UI
thread. See [RunOnDispatcher](run-on-dispatcher.md).

It targets `net8.0-windows` and `net10.0-windows`.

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

From 0.1.3, it also holds code fixes for MC0001 and MC0003, which an editor offers next to the
warning. Each rule's page says what its fix does.

It's a development dependency: NuGet adds it with `PrivateAssets="all"`, and it doesn't flow to
the packages of a project that uses it. It needs the .NET 7 SDK or later, or Visual Studio 2022
17.4 or later.

## Trimming and native AOT

From 0.3.0, the .NET 8 builds of `MorseCode.StagedConstruction`, `MorseCode.Mvvm`, and
`MorseCode.Controls.ViewModels`, and every build of `MorseCode.Controls.UI.Avalonia`, are marked as
compatible with trimming and native AOT. The build of each package runs the .NET trim, AOT, and
single-file analyzers and fails on any warning, so code that needs reflection can't reach a release
unnoticed. The .NET Framework, .NET 6, and .NET Standard builds aren't marked, because those
analyzers don't exist for them. `MorseCode.Controls.UI.Wpf` isn't marked either, because WPF doesn't
support trimming or native AOT.

The mark covers the code of these packages. `SodaFlow.Core` 6, which they depend on, carries the
same mark on its .NET 8 build.

## Version ranges

A package of this repository states its dependency on another package of this repository, and from
0.3.0 on its dependency on a SodaFlow package, as a range that ends before the next breaking
version. `MorseCode.Mvvm` depends on `MorseCode.StagedConstruction` this way,
`MorseCode.Controls.ViewModels` on `MorseCode.Mvvm`, and `MorseCode.Controls.UI.Avalonia` on
`MorseCode.Controls.ViewModels`.

On its own, NuGet never picks a version past the end of a range. If your project asks for one
directly, NuGet uses it and warns with NU1608, which a build that treats warnings as errors fails
on. Without the ceiling, that pairing would restore without a word and could fail at run time.

From 1.0.0 the next breaking version is the next major, so 1.4.2 gets `[1.4.2, 2.0.0-0.0)`. Below
1.0.0 it is the next minor, because a 0.x package takes its breaking changes in the minor version.
`MorseCode.Mvvm` 0.3.0, for example, depends on `MorseCode.StagedConstruction`
`[0.3.0, 0.4.0-0.0)`.

The `-0.0` keeps out the prereleases of the next breaking version too. NuGet sorts 0.4.0-rc.1
before 0.4.0, so a range that ends at 0.4.0 would take that prerelease without a warning. With the
`-0.0`, a project that asks for it gets NU1608, the same as for 0.4.0 itself. That bound is a
SemVer 2.0.0 version, so these packages need NuGet 4.3.0 or later.

The packages before 0.3.0 end their ranges at the next breaking version itself, so they do take one
of its prereleases without a warning: `MorseCode.Mvvm` 0.2.4 depends on
`MorseCode.StagedConstruction` `[0.2.1, 0.3.0)`. The one exception is `MorseCode.Mvvm` 0.1.0,
which depends on `MorseCode.StagedConstruction` `[0.1.0, 1.0.0)`.

The dependency on Avalonia is a floor only, the version the package was built against, apart from
the `net9.0` build, whose range ends before Avalonia 12. Because a
dependency on a SodaFlow package has a ceiling, a SodaFlow major needs a new release of each package
here that depends on it, even when nothing here changes.

Until 1.0.0, the API of each package can change in a minor version. Read the release notes of a
package before you update it. A package carries the notes of its own version, and a link to the
notes of any earlier version.
