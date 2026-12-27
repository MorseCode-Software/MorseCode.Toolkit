# Samples

Each sample is a folder with its own solution. A sample is not part of the build under `src/`: it
references the published packages of this repository, at a pinned version, and not the projects. It
shows what a user gets when they install the packages.

| Sample | Packages it uses | What it shows |
| --- | --- | --- |
| [Workbench](Workbench) | `MorseCode.Mvvm`, `MorseCode.StagedConstruction`, `MorseCode.Controls.ViewModels`, `MorseCode.Controls.UI.Avalonia`, `MorseCode.Controls.UI.Wpf`, `MorseCode.Analyzers` | `ViewModelBase`, staged construction, and `VirtualizingItemsControl` over a list of 500,000 items, in an Avalonia app and a WPF app that share their view models |

Open the solution beside the sample, `Workbench/MorseCode.Toolkit.Samples.Workbench.slnx`, and run
an app, or run it from the root of the repository. This runs the Avalonia app:

```bash
dotnet run --project samples/Workbench/MorseCode.Toolkit.Samples.Workbench
```

On Windows, this runs the WPF app:

```bash
dotnet run --project samples/Workbench/MorseCode.Toolkit.Samples.Workbench.Wpf
```

The [sample application page](../docs/docs/sample-app.md) explains what to read and why.

## How a sample is built

- Each sample has its own `.slnx`, and a `.sln.DotSettings` beside it that is a byte-identical copy
  of `src/MorseCode.Toolkit.sln.DotSettings`. `dotnet cake` checks that the copy matches.
- `samples/Directory.Build.props` holds the rules that every sample project keeps. MSBuild reads the
  nearest `Directory.Build.props` and stops, so a sample does not read the one under `src/`.
- Each project restores through a committed `packages.lock.json`. Changing a pinned version means
  restoring and committing the lock file.
- The [samples workflow](../.github/workflows/samples.yml) builds, tests, and inspects a sample on every
  pull request and every push to `main`. It has no path filter, so a check of it can be required.
  Run the inspection yourself with `dotnet cake --target=Inspect-Sample --sample=Workbench`.

## The projects of Workbench

- `MorseCode.Toolkit.Samples.Workbench.ViewModels` holds the view models and depends on no UI
  framework. An app sees only its interfaces and `CompositionRoot`.
- `MorseCode.Toolkit.Samples.Workbench` is the Avalonia app.
- `MorseCode.Toolkit.Samples.Workbench.Wpf` is the WPF app. It runs only on Windows, and builds on
  the other systems too.

## The tests of Workbench

`samples/Workbench/MorseCode.Toolkit.Samples.Workbench.Tests` checks the behavior, not the layout:

- With no UI, a range builds exactly the rows in it, starting at the offset.
- A row that leaves the range is disposed only after more rows than the bound have left.
- Disposing the view model disposes every row. The tests do not start the application, so they do
  not check that `App` calls `Dispose` when it exits.
- The `Jump` action sets the request, and the report of the list clears it.
- With the real Avalonia window and no screen, the window builds a handful of rows. A click on the
  button, with the pointer events of Avalonia, scrolls the list hundreds of thousands of positions
  to the row that the view model asked for, and builds only the rows it lands on.

`samples/Workbench/MorseCode.Toolkit.Samples.Workbench.Wpf.Tests` runs the WPF app with its real
window, which shows for a moment. It runs only on Windows, as in the samples workflow. It checks the
rows and the header at the start, clicks the button, checks the row that the jump reaches, and checks
that the app disposes the view model when it exits. On another system, name the first test project:

```bash
dotnet test --project samples/Workbench/MorseCode.Toolkit.Samples.Workbench.Tests
```

A change under `src/` does not affect a sample until someone changes the version that it pins.
