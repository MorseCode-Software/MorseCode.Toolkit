---
title: MaybeConverter
---

# MaybeConverter

> [!NOTE]
> The converters for WPF are in version 0.4.0 of `MorseCode.Controls.UI.Wpf`, which is not yet on
> nuget.org.

View models on SodaFlow use `Maybe<T>` rather than `null` for a value that can be missing. Controls
use `null`: a combo box with no selected item reports `null`, for example. Two converters bridge the
gap. Which one to use depends on the direction of the binding.

| Binding | Converter |
| --- | --- |
| One-way, view model to control | `MaybeConverter.Instance` |
| Two-way | A subclass of `MaybeConverter<T, TSelf>` for the type of the value |

Each UI framework has its own pair, with the same names, in the package for that framework:

| Framework | Package and namespace |
| --- | --- |
| Avalonia | `MorseCode.Controls.UI.Avalonia` |
| WPF | `MorseCode.Controls.UI.Wpf` |

The examples on this page are for Avalonia. For WPF, map `mc` to the WPF package. The rest of the
binding is the same:

```xml
xmlns:mc="clr-namespace:MorseCode.Controls.UI.Wpf;assembly=MorseCode.Controls.UI.Wpf"
```

## One-way bindings: MaybeConverter

```xml
<UserControl xmlns:mc="clr-namespace:MorseCode.Controls.UI.Avalonia;assembly=MorseCode.Controls.UI.Avalonia">

    <TextBlock Text="{Binding Note.Value, Converter={x:Static mc:MaybeConverter.Instance}}" />

</UserControl>
```

`Some(value)` gives `value`, and `None` gives `null`. One instance serves every `Maybe<T>`.

It can't convert back, because nothing tells it which `Maybe<T>` to build. On a two-way binding, a
write from the control is an error whose message names `MaybeConverter<T, TSelf>`, and nothing
reaches the view model.

## Two-way bindings: MaybeConverter&lt;T, TSelf&gt;

XAML can't name a generic type with `x:Static`, so close the converter for the value's type with a
sealed subclass that has no members, next to the views that use it:

```csharp
public sealed class CourseOptionConverter : MaybeConverter<CourseOption, CourseOptionConverter>;
```

Then use the subclass's `Instance`, which the base class provides:

```xml
<UserControl xmlns:mc="clr-namespace:MorseCode.Controls.UI.Avalonia;assembly=MorseCode.Controls.UI.Avalonia"
             xmlns:app="clr-namespace:MyApp.Views">

    <mc:ComboBox ItemsSource="{Binding Courses.Value}"
                 SelectedItem="{Binding Course.Value, Mode=TwoWay,
                                Converter={x:Static app:CourseOptionConverter.Instance}}" />

</UserControl>
```

In WPF, use WPF's own `ComboBox` in place of `mc:ComboBox`.

Toward the control, `Some(value)` gives `value` and `None` gives `null`. Toward the view model,
`null` gives `None` and a value gives `Some(value)`. For example, a combo box writes `null` when its
selected item isn't in its list, and the view model gets `None`.

The Avalonia converter works with trimming and ahead-of-time compilation.

## Errors

A value of the wrong type is a mistake in the view, not a missing value, so the converters don't
hide it. It's an error when:

- the view model's value isn't a `Maybe<T>`, or for `MaybeConverter<T, TSelf>`, isn't a
  `Maybe<T>` of its `T`;
- the property being written isn't a `Maybe<T>` of the converter's `T`;
- the control gives a value that isn't a `T`;
- `MaybeConverter` is asked to convert back.

A `null` from the view model is an error too. It means that the bound property isn't a `Maybe<T>`.

An error writes nothing to the view model. How it shows depends on the framework:

- **Avalonia**: the converter returns a binding error with a message, and the binding shows it.
- **WPF**: the converter returns `DependencyProperty.UnsetValue`. Toward the control, the binding
  uses its `FallbackValue`, or the default value of the property. Toward the view model, the binding
  shows a validation error with WPF's own text. The message that says what is wrong goes to
  `PresentationTraceSources.DataBindingSource`, the trace that WPF writes its own binding errors to,
  so look for it in the output window of your debugger.

## What they don't do

The converters only add and remove the `Maybe`. A control that needs a different type, such as a
date picker that wants a `DateTime` for a view model's `Maybe<LocalDate>`, still needs a converter
of its own.
