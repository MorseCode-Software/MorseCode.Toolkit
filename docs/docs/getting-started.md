---
title: Getting started
---

# Getting started

## Install

Most people want `MorseCode.Mvvm`. It brings `MorseCode.StagedConstruction` with it, and it
depends on SodaFlow's `SodaFlow.Bindable.ObjectModel` package.

```bash
dotnet add package MorseCode.Mvvm
```

If you want only the construction pattern, without view models or SodaFlow, install
`MorseCode.StagedConstruction` alone. [Which package do I install?](packages.md) has the
details.

Both packages target .NET Framework 4.7.2, .NET 6, .NET 8, and .NET Standard 2.0.

From 0.3.0, their .NET 8 builds are marked as compatible with trimming and native AOT. See [Trimming
and native AOT](packages.md#trimming-and-native-aot).

## Your first view model

A view model built on `MorseCode.Mvvm` has a private constructor that only assigns, and a
static `Create` method that does the work. This one counts button clicks.

```csharp
using MorseCode.Mvvm;
using MorseCode.StagedConstruction;
using SodaFlow;
using SodaFlow.Bindable.ObjectModel;
using SodaFlow.Functional;

public sealed class CounterViewModel : ViewModelBase
{
    private CounterViewModel(
        ViewModelBase viewModelBase,
        IOneWayBindableValue<int> count,
        IBindableAction increment)
        : base(viewModelBase)
    {
        this.Count = count;
        this.Increment = increment;
    }

    public IOneWayBindableValue<int> Count { get; }

    public IBindableAction Increment { get; }

    public static CounterViewModel Create(IBindingScheduler bindingScheduler) =>
        Transaction.Run(() =>
            ViewModelBase.CreateBase(bindingScheduler, (output, construct) =>
            {
                StreamSink<Unit> incrementsStreamSink = Stream.CreateSink<Unit>();
                Cell<int> countCell = incrementsStreamSink.Accum(0, (_, total) => total + 1);

                IOneWayBindableValue<int> countValue = output.BindableFactory.CreateOneWay(countCell);
                IBindableAction increment = output.BindableFactory.CreateBindableAction(incrementsStreamSink);

                return construct.Construct(viewModelBase =>
                    new CounterViewModel(viewModelBase, countValue, increment));
            }));
}
```

What to see in it:

- The graph is built in local variables inside `Create`. Nothing reads a field of a
  `CounterViewModel` that does not exist yet, because none does.
- Every bindable value goes through `output.BindableFactory`, so the base registers it. When the
  view model is disposed, each one is released.
- `construct.Construct` hands the finished base to the constructor. When the constructor returns,
  `output` refuses any further registration.
- The constructor gives that base to the protected constructor of `ViewModelBase`. The view model
  then is an `IViewModel`, and its `Dispose` releases what `Create` registered.

The [view models](view-models.md) page explains each part. To create the view model, capture
the binding scheduler on the UI thread:

```csharp
IBindingScheduler scheduler = SynchronizationContextBindingScheduler.Capture();
CounterViewModel viewModel = CounterViewModel.Create(scheduler);
```

A test passes `BindingScheduler.Immediate` instead.

## Where to go next

- [Staged construction](staged-construction.md) explains the pattern the base is built with, and
  why a constructor chain cannot give the same guarantee.
- [Disposal and lifetimes](disposal.md) explains what `Dispose` does and does not do.
