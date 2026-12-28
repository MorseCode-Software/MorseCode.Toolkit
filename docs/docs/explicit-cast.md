---
title: Explicit cast (MC0002)
---

# Explicit cast (MC0002)

An explicit cast, such as `(int)value`, tells the compiler to trust you. The compiler doesn't check
it. A wrong reference cast fails at run time with an `InvalidCastException`, and a wrong numeric
cast loses data without a sign. `MorseCode.Analyzers` reports every explicit cast as a warning, so
the few that are really needed stand out, and the rest are written another way.

```csharp
object boxed = 3;
long big = 3;

int a = (int)boxed;           // MC0002
byte b = (byte)big;           // MC0002
string? s = boxed as string;  // No report.
int c = boxed is int number ? number : 0;   // No report.
```

The message names the type the cast converts to, and a way out that suits the kind of conversion:

```text
warning MC0002: Avoid the explicit cast to byte: keep the value in a type of the right size, or convert it in one place with a name
```

## What it reports

Every cast expression, whatever the conversion is:

- A cast down to a derived type, or out of a box: `(Square)shape`, `(int)boxed`.
- A numeric conversion: `(byte)big`.
- An enum to or from its number: `(int)color`, `(Color)1`.
- A nullable to its value: `(int)maybe`.
- A conversion that you wrote: `(Money)1.5m`.
- A cast that an implicit conversion would also do: `(object)big`. Where the value goes straight to
  a destination of that type, as in `object boxed = (object)big;`, the message says the cast isn't
  needed. Elsewhere the cast can still choose something: `(double)sum / count` divides doubles, and
  `(object)a == (object)b` compares references. There, the message says to put the value in a
  variable of that type in place of the cast. A discard takes any type, so `_ = (object)big;` counts
  as a destination of that type. It doesn't count when the cast runs a conversion that you wrote, or
  when the value has no type of its own, as in `_ = (string?)null;`, because `_ = null;` doesn't
  compile.
- A cast to a tuple type, `((int, int))boxed`, a pointer, `(byte*)pointer`, or from `dynamic`. The
  compiler treats a conversion from `dynamic` as implicit, but the cast still matters: it runs an
  explicit conversion when the code runs, and the code without it runs an implicit one, so a `long`
  inside a `dynamic` converts to `int` with the cast and throws without it. The message doesn't say
  the cast isn't needed there.
- A `foreach` or a query that converts each element explicitly, with no cast in the source:
  `foreach (string text in objects)` over an `IEnumerable<object>`, `foreach (int number in longs)`
  over an `IEnumerable<long>`, and `from string text in objects`, which calls `Cast<string>()`. The
  message says to use a sequence of that type or filter it with `OfType`, or, for a number, to keep
  the elements in a type of the right size. For nullable values that convert to their values, it
  says to match each element or give it a default, and for a conversion that you wrote, to call a
  method that converts each element. For a `DictionaryEntry`, it says to use a generic dictionary or
  suppress the rule, because `OfType<DictionaryEntry>()` finds no entries in an `IDictionary` that
  is a `Dictionary<TKey, TValue>`. From version 0.1.4, for a `dynamic` sequence, or one with
  `dynamic` elements, it says to change the code so that the conversion isn't necessary. `OfType`
  can't be called on a `dynamic` value. It can be called on a `List<dynamic>`, but it leaves out each
  element of another type, also one that the `foreach` would convert, such as an `int` in
  `foreach (long number in values)`. A loop with `var`, or with a type that the elements convert to
  implicitly, isn't reported. A query over a type that implements more than one `IEnumerable<T>` has
  no single element type. `Cast` reads it through the non-generic `IEnumerable`, so each element
  converts from `object`: `from byte number in both` is reported, and `from object value in both`
  isn't.
- A compound assignment that converts its result explicitly, with no cast in the source. On a
  `byte`, an `sbyte`, a `short`, a `ushort`, or a `char`, an operator such as `+` calculates an
  `int`, so `count += 100` on a `byte` runs as `count = (byte)(count + 100)`, and a `byte` of 200
  ends up as 44 with no error. That holds for every compound operator on those types, `|=` and `<<=`
  included, and for the nullable form of each type. The message names the operator:

  ```text
  warning MC0002: Avoid the explicit cast to byte: the += casts its result; keep the value in a type of the right size, or write the assignment in full and convert the result in one place with a name
  ```

  A compound assignment on an `int` or a larger number, a `string`, an enum, a delegate, or an
  event isn't reported, and neither is one that uses an operator that you wrote: the result already
  has the type of the variable, or converts to it implicitly. `++` and `--` aren't reported either.
  A compound assignment with a `dynamic` value, such as `count += amount` where `amount` is
  `dynamic`, isn't reported: the conversion it makes is chosen when the code runs, so the analyzer
  can't see it.

The warning marks the type in parentheses, such as `(int)`, and not the value after it. A cast on a
long expression doesn't underline the expression. For a `foreach` or a query, it marks the type of
the variable, and for a compound assignment, the operator, such as `+=`.

It doesn't report `as`, `is`, a pattern, an implicit conversion the compiler makes without a cast,
a parenthesized expression such as `(big) + 1`, or code in a generated file.

It also doesn't report a query whose range variable has a type that the elements convert to
implicitly, such as `from long number in ints`, even though that query throws. `Cast<long>()` gets
each element as an `object` and unboxes it, and a boxed `int` doesn't unbox as a `long`. The .NET
SDK already reports this case with
[CA2021](https://learn.microsoft.com/dotnet/fundamentals/code-analysis/quality-rules/ca2021), which
is on by default, so MC0002 leaves it to that rule.

## How to avoid a cast

- **A reference or an unboxing cast.** Match the type: `value is Square square`, or a `switch` with
  type patterns. Better, keep the value in a variable of the type you need, so the question never
  comes up. `as` with `?.` is fine in a test, where a wrong type should make the assertion fail.
- **A numeric or enum cast.** Keep the value in a type of the right size from the start. If a
  conversion is really needed, do it in one place, in a method with a name that says what it does,
  and suppress the rule there.
- **A compound assignment on a small type.** Keep the variable in a type that holds the result, such
  as `int`. If the small type is really needed, write the assignment in full and convert in one
  place: `count = ToByte(count + 100)`, where `ToByte` is a method of yours that checks the range.
- **A nullable to its value.** `(int)maybe` throws when `maybe` is null, and the size of the type
  isn't the question. Match the value, as in `maybe is { } number`, or give it a default, as in
  `maybe ?? 0`. The message says so. A cast that also changes the number, such as `(int)maybeLong`,
  keeps the advice for a numeric cast.
- **A conversion you wrote.** Call a method with a name, such as `Money.FromDecimal(1.5m)`, so a
  reader sees the conversion without hunting for the operator. The message gives this advice for a
  conversion between two classes too, such as `(string)element` for an `XElement`, in a cast, a
  `foreach`, and a query. A pattern never matches there, and `OfType` yields nothing, so the advice
  for a reference cast would change what the code does.

## When a cast is needed

A few casts can't be avoided. When one is needed, suppress the rule at that line, and write the
reason next to it. A suppression with a reason tells the next reader that the cast was thought
about.

```csharp
#pragma warning disable MC0002 // The wire format stores the level in one byte, and Level is checked above.
byte level = (byte)checkedLevel;
#pragma warning restore MC0002
```

An attribute works for a whole method:

```csharp
[SuppressMessage("MorseCode", "MC0002", Justification = "The generic caller proved the type.")]
```

## Installing it

```bash
dotnet add package MorseCode.Analyzers
```

The package is a development dependency, so NuGet adds it with `PrivateAssets="all"`, and it
doesn't flow to the packages of a project that uses it. To use it in every project of a repository,
add it once in `Directory.Build.props`:

```xml
<ItemGroup>
    <PackageReference Include="MorseCode.Analyzers" Version="0.1.3" PrivateAssets="all"/>
</ItemGroup>
```

MC0002 arrives in version 0.1.1. It needs Roslyn 4.4 or later: the .NET 7 SDK or later, or Visual
Studio 2022 17.4 or later.

## Changing its severity

MC0002 is a warning, so a build with `-warnaserror` fails on it. Change its severity in
`.editorconfig`, as for any analyzer:

```ini
[*.cs]
dotnet_diagnostic.MC0002.severity = error
```

`none` turns it off, for a folder where casts are normal, for example.

From version 0.2.0, the rules of this package are in the category `MorseCode`, so one line sets the
severity of all of them:

```ini
[*.cs]
dotnet_analyzer_diagnostic.category-MorseCode.severity = error
```
