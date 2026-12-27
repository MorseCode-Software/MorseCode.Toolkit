---
title: Sample application
---

# Sample application

`samples/Workbench` is a small app that uses several parts of this toolkit together. It comes as an
Avalonia app and as a WPF app, and both use the same view models. The app shows a list of 500,000
items. Each row has a view model that is costly to build, and the app builds one only for a row that
you can see.

The window has two counters above the list:

- **Built** is how many row view models the app has made since it started.
- **Alive** is how many exist now.

Scroll the list and watch both. Click **Scroll far down the list** to jump over hundreds of
thousands of rows. Built grows by the rows of one screen, not by the distance of the jump. Alive
stays small. The list keeps the last 64 rows that left the screen, and it disposes an older row
when a newer one leaves.

Run the Avalonia app from the root of the repository:

```bash
dotnet run --project samples/Workbench/MorseCode.Toolkit.Samples.Workbench
```

On Windows, you can run the WPF app too:

```bash
dotnet run --project samples/Workbench/MorseCode.Toolkit.Samples.Workbench.Wpf
```

> [!NOTE]
> The sample uses the published packages of this repository (`MorseCode.Mvvm`,
> `MorseCode.StagedConstruction`, `MorseCode.Controls.ViewModels`, `MorseCode.Controls.UI.Avalonia`,
> `MorseCode.Controls.UI.Wpf`, and `MorseCode.Analyzers`) at a pinned version. Its solution is
> `samples/Workbench/MorseCode.Toolkit.Samples.Workbench.slnx`.

## What to read, and in what order

The view models are in `MorseCode.Toolkit.Samples.Workbench.ViewModels`, a project with no UI
framework. An app sees only its interfaces and `CompositionRoot`, so a view can't use the class
behind an interface. Each app holds the rest: `Program.cs`, the application, and the window.

| File | What it shows |
| --- | --- |
| `Program.cs`, `CompositionRoot.cs`, and `App.axaml.cs` or, in WPF, `App.cs` | Pure dependency injection. There is no container. One place builds the view model and gives it what it needs, and the scheduler is captured on the UI thread. `App` gives the view model to the window as its data context, and disposes it when the application exits. The window builds nothing. |
| `WorkbenchViewModel.cs` | The view model of the window: `ViewModelBase`, and the source of `VirtualizingItemsControl`. |
| `TrackedViewModelBase.cs` | A base with two stages. |
| `RowViewModel.cs` | A row, built on that base. |
| `RowTracker.cs` | The two counters, as folds over what the rows report. |
| `MainWindow.axaml` or, in WPF, `MainWindow.xaml` | The view. It holds only markup, and it binds the control and the button to the view model that it receives. |

## ViewModelBase and the lifecycle

`WorkbenchViewModel.Create` calls `ViewModelBase.CreateBase`, which gives it an `IOutput`. Every
subscription and bindable value the view model makes goes through that output:

- `output.CreateVirtualItemsSource` makes the source of the list. Disposing the
  view model releases the rows too.
- `output.BindableFactory` makes the action of the button and the bindable values for the two
  counters.

Nothing is released by hand. When the application exits, `App` calls `Dispose` on the view model,
and that releases all of it, the rows included. It releases the last registration first. A row
relies on that: `TrackedViewModelBase` registers the "this row is gone" notice first, so it runs
after every bindable value of the row has stopped.

The registrations close when the constructor returns.

## Staged construction

A row must register a bindable value for its title, but only the row knows which cell holds the
title, and only the base can register the value. One exchange cannot do both, so
`TrackedViewModelBase` has two stages:

1. `CreateBase` calls `ViewModelBase.CreateBase`, registers the counting, and gives the row an
   `IOutput` and a `Stage<Cell<string>, IOneWayBindableValue<string>, Constructor<Values>>`.
2. The row calls `Advance` on the stage with the cell of its title. The stage makes the bindable
   value, registers it, and gives it back with a `Constructor` for the last step.
3. The row makes its other bindable values, and calls `Construct`, which runs the private
   constructor of the row.

Every value is a local variable until `Construct` runs, so nothing can read a row that is only
partly built. `construct.Select` adds the values of the second stage to the `ViewModelBase` of the
first. [Staged construction](staged-construction.md) and
[Bases with several stages](multi-stage.md) explain the pattern.

## VirtualizingItemsControl

Avalonia and WPF each have a `VirtualizingItemsControl`, and both bind to the same source. The
control binds to one property, `Source`, which is an `IVirtualItemsSource`. The view model makes it
with `output.CreateVirtualItemsSource`, a method of `MorseCode.Controls.ViewModels`:

- `collection` is the `ReactiveCollection` of 500,000 items.
- `project` builds a `RowViewModel` for a key. The source calls it only for the positions that the
  list wants rows for: the ones on screen, and a few more on each side.
- `onEvicted` disposes a row that left the list, after more rows than `retainedBeyondTheView` have
  left.
- `scrollRequestsStream` is the stream of positions to scroll to. The next section shows where it
  comes from.

The placeholder is as high as a row. If it were lower, the control could ask for more rows than fit
on the screen before the first row arrives.

[VirtualizingItemsControl](virtualizing-items-control.md) explains the control and its source.

## Scrolling from the view model

The button **Scroll far down the list** has no code in the window. It binds its `Command` to the
`Jump` action of the view model, which is an `IBindableAction`. The view model decides where to go:

- `Jump` fires a stream. A `Map` turns each firing into a position, 90 percent of the way down the
  list, and that stream is the `scrollRequestsStream` of the source.
- Each position becomes the `ScrollRequest` of the source. The list scrolls until the row of that
  position is on screen, and then reports the request as handled. That report clears the request.

The request is a value and not an event, so a jump that the view model asks for before the window
has laid out is not lost. The list keeps it until it can scroll. See
[Scroll from the view model](virtualizing-items-control.md#scroll-from-the-view-model) for the
rules.
