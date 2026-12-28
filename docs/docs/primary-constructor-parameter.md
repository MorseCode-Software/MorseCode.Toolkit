---
title: Primary constructor parameter (MC0003)
---

# Primary constructor parameter (MC0003)

A primary constructor parameter without a modifier is a variable that every member of the type can
read and write, for the life of the object. A member that uses it turns it into a hidden field, and
nothing stops a later edit from assigning to it. `MorseCode.Analyzers` reports a primary constructor
parameter of a class or a struct that isn't written as `in`.

```csharp
public sealed class Holder(int value)       // MC0003 on value
{
    public int Value { get; } = value;
}

public sealed class Holder(in int value)    // No report.
{
    public int Value { get; } = value;
}
```

The message names the parameter and the type. From version 0.1.4, it reads:

```text
warning MC0003: The primary constructor parameter value of Holder is not in: write in, and copy the value to a field if a member reads it
```

## Why `in`

`in` makes the parameter readonly, and the compiler refuses a member that captures it (CS9109), so
the value can only go into a field or property initializer, or a call to the base constructor. It
can never become mutable state that a reader has to hunt for.

A member that needs the value reads it from a field:

```csharp
public sealed class Greeter(in string name)
{
    private readonly string name = name;

    public string Greet() => $"Hello, {this.name}";
}
```

A lambda can't read an `in` parameter either (CS1628). A lambda inside a member reads the field
instead. A lambda in a field or property initializer, or in a call to the base constructor, can't read
the field either, so pass the value to a static method that makes the lambda:

```csharp
public sealed class Greeter(in string name)
{
    private readonly Func<string> greet = MakeGreet(name);

    public string Greet() => this.greet();

    private static Func<string> MakeGreet(string name) => () => $"Hello, {name}";
}
```

The same method works in a call to the base constructor, as in
`class Welcome(in string name) : Button(MakeClick(name))`. An ordinary constructor, which can read its
own parameters in a lambda, works too.

On a struct parameter, call only `readonly` members, or the compiler makes a defensive copy.

## What `in` changes for callers

Source that calls the constructor keeps compiling: `new Holder(1)` and `new Holder(count)` pass
their argument to an `in` parameter as they are. But `in` changes the signature of the constructor
from `Holder(int)` to `Holder(in int)`, which takes a reference, and some callers only find that out
when the code runs:

- **A caller that isn't rebuilt.** An assembly that was built against `Holder(int)` looks for that
  constructor, and throws `MissingMethodException` until it's built again. For a public constructor
  in a published package, `in` is a binary breaking change, and it belongs in a version that is
  allowed to break its callers.
- **A `dynamic` argument.** `new Holder(value)` with a `dynamic` value is bound when the code runs,
  and that binding doesn't pass a value to an `in` parameter. It throws `RuntimeBinderException`,
  rebuilt or not.
- **A serializer that matches the parameter types of a constructor.** `System.Text.Json` throws
  `InvalidOperationException` when it deserializes a type through a constructor with an `in`
  parameter, because the type of that parameter is now a reference. `Newtonsoft.Json` deserializes
  such a type.
- **A dependency injection container.** `Microsoft.Extensions.DependencyInjection` can't create a
  type through a constructor with an `in` parameter. It throws `InvalidOperationException`, and so
  does `ActivatorUtilities.CreateInstance`:

  ```text
  Unable to resolve service for type 'IClock&' while attempting to activate 'Greeter'.
  ```

  Where you give `CreateInstance` a value for that parameter, the message is
  `A suitable constructor for type 'Greeter' could not be located`. The same goes for
  `ActivatorUtilities.CreateFactory` when one of its argument types is for that parameter. Without
  one, `CreateFactory` throws `ArgumentException`, with the message `Type must not be ByRef`. A
  registration that calls the constructor itself works, such as
  `services.AddTransient(provider => new Greeter(provider.GetRequiredService<IClock>()))`. Another
  container can refuse the type too, so try yours before you change a type that it creates.

An expression tree, such as `value => new Holder(value)`, and
`Activator.CreateInstance(typeof(Holder), 4)` keep working.

Where a type can't take that change, keep its parameter as it is and suppress the rule there, with
the reason next to it.

## What it checks

- The primary constructor of a class and of a struct, including a class whose parameter goes to its
  base, as in `class Derived(int value) : Base(value)`.

It doesn't report:

- A record or a record struct. A positional parameter makes a property, and can't be `in`.
- A `params` parameter, which can't be `in`.
- A parameter of an attribute. C# won't apply an attribute whose constructor has an `in` parameter
  (CS8358), so `in` would break every use of it.
- A by-value `scoped` parameter, as in `ref struct Window(scoped ReadOnlySpan<int> values)`.
  `scoped in` scopes the reference and not the value, so no spelling with `in` keeps the value
  scoped, and the compiler already refuses to let a member use the parameter (CS9110).
- A `ref`, `out`, or `ref readonly` parameter. The compiler already refuses to let a member capture
  it (CS9109), a write through `ref` or `out` is meant to reach the caller's variable, and `in`
  would change what the parameter means to the caller.
- A type with an ordinary constructor.

The warning marks the name of the parameter.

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

MC0003 arrives in version 0.1.2. It needs Roslyn 4.4 or later: the .NET 7 SDK or later, or Visual
Studio 2022 17.4 or later.

## Fixing it

An editor that offers the code fixes of Roslyn analyzers, such as Visual Studio, offers **Make the
parameter in**. It writes `in` before the type. On a parameter of a ref struct it offers **Make the
parameter scoped in** instead, and writes `scoped in`.

Where code in another assembly can call the constructor, the title goes on: **Make the parameter in,
which changes the public signature of the constructor**. That's the case when the constructor and
every type around it are public or protected; the constructor of an abstract class is protected. The
longer title is a reminder of [what `in` changes for callers](#what-in-changes-for-callers), which
the fix can't check.

It's offered only where `in` compiles in every part of the type. It isn't offered where a member
captures the parameter (CS9109), where a lambda or a local function uses it (CS1628), or where code
writes it. Those need the value copied to a field, or passed to a static method, as
[above](#why-in), and the fix leaves that to you.

A ref struct needs `scoped in` because plain `in` lets the value the constructor makes hold the
reference. A caller that returns that value from one of its own parameters, from a constant, or from
an array then stops compiling (CS8347). The warning on such a parameter says `write scoped in` for
the same reason.

It doesn't change a `ref`, `out`, or `ref readonly` parameter, which means something else. A fix of
all reports, in a document, a project, or a solution, takes the reports of the title you chose, and
writes `in` wherever it compiles. With the short title it never changes a constructor that another
assembly can call, and with the longer title it changes only those.

## Changing its severity

MC0003 is a warning, so a build with `-warnaserror` fails on it. Change its severity in
`.editorconfig`, as for any analyzer:

```ini
[*.cs]
dotnet_diagnostic.MC0003.severity = error
```

`none` turns it off, for a folder of generated code, for example.

From version 0.2.0, the rules of this package are in the category `MorseCode`, so one line sets the
severity of all of them:

```ini
[*.cs]
dotnet_analyzer_diagnostic.category-MorseCode.severity = error
```
