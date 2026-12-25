# Samples

Each sample is a folder with its own solution. A sample is not part of the build under `src/`: it
references the published packages of this repository, at a pinned version, and not the projects. It
shows what a user gets when they install the packages.

| Sample | Packages it uses | What it shows |
| --- | --- | --- |
| [Workbench](Workbench) | `MorseCode.Mvvm`, `MorseCode.StagedConstruction`, `MorseCode.Controls.ViewModels`, `MorseCode.Controls.UI.Avalonia`, `MorseCode.Analyzers` | `ViewModelBase`, staged construction, and `VirtualizingItemsControl` over a list of 500,000 items |

Open the solution beside the sample, `Workbench/MorseCode.Toolkit.Samples.Workbench.slnx`, and run
the app, or run it from the root of the repository:

```bash
dotnet run --project samples/Workbench/MorseCode.Toolkit.Samples.Workbench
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

## The tests of Workbench

`samples/Workbench/MorseCode.Toolkit.Samples.Workbench.Tests` checks the behavior, not the layout:

- With no UI, a range builds exactly the rows in it, starting at the offset.
- A row that leaves the range is disposed only after more rows than the bound have left.
- Disposing the view model disposes every row. The tests do not start the application, so they do
  not check that `App` calls `Dispose` when it exits.
- The `Jump` action sets the request, and the report of the list clears it.
- With the real window and a headless Avalonia, the window builds a handful of rows. A click on the
  button, with the pointer events of Avalonia, scrolls the list hundreds of thousands of positions
  to the row that the view model asked for, and builds only the rows it lands on.

A change under `src/` does not affect a sample until someone changes the version that it pins.
