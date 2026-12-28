---
title: Named argument order (MC0001)
---

# Named argument order (MC0001)

C# accepts named arguments in any order. `MorseCode.Analyzers` reports a call whose arguments aren't
in the order of the method's parameters, when at least one argument has a name. A call written in
the order of the definition can be read against the method from top to bottom, and a parameter
added later lands in the same place at every call.

```csharp
public static Pair Create(int first, int second) => new(first, second);

Create(first: 1, second: 2);   // No report.
Create(1, second: 2);          // No report.
Create(second: 2, first: 1);   // MC0001
```

The message names the method and the order of its parameters:

```text
warning MC0001: The arguments of Pairs.Create(int, int) are not in the order of its parameters: first, second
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

It needs Roslyn 4.4 or later: the .NET 7 SDK or later, or Visual Studio 2022 17.4 or later. An older
compiler doesn't run it.

## What it checks

- Calls of methods, extension methods, local functions, and delegates.
- Calls of constructors: `new Pair(...)`, `new(...)`, `base(...)`, `this(...)`, and the base type of
  a primary constructor, as in `class Named(int value) : Pair(...)`.
- The arguments of an indexer, as in `grid[column: 2, row: 1]`, also through `grid?[...]` and in an
  object initializer, as in `new Grid { [column: 2, row: 1] = 3 }`.
- The constructor arguments of an attribute, as in `[Range(maximum: 9, minimum: 1)]`. A name with an
  equals sign, as in `Extra = 3`, sets a property and not a parameter, so it isn't part of the
  order.

An optional parameter that a call leaves out, and an empty `params` array, never cause a report, and
neither does a call that the compiler makes for an interpolated string. A value that goes into a
`params` array counts as the `params` parameter, which is always the last. MC0001 matches an
argument to its own parameter when the argument has the null-forgiving operator, and also when it is
in parentheses, or in `checked(...)` or `unchecked(...)`. So
`Three(a: (x), b: checked(y + 1), c: z!)` is in order and gets no report.

A call of a method, a constructor, or an indexer whose interpolated string handler takes the value
of a later parameter isn't reported either. The compiler needs that value before the string
(CS8950), so the order of the parameters doesn't compile:

```csharp
public static void Write(
    [InterpolatedStringHandlerArgument("level")] LogText message,
    int level)

Write(level: 3, message: $"{count} rows");   // No report.
```

The warning marks the argument list, such as `(second: 2, first: 1)`, or the brackets of an indexer,
and not the whole call. A call on a long receiver doesn't underline the receiver.

## Fixing it

An editor that offers the code fixes of Roslyn analyzers, such as Visual Studio, offers a fix that
puts the arguments in the order of the parameters. Each position of the list keeps its line, so a
call with one argument on each line stays that way. Each argument takes its comments with it: a
comment on the line above it, a comment after it, and a comment after its comma. A `//` comment ends
up after the comma of its argument's new position, so a list with a comment on each line keeps each
comment beside its argument:

```csharp
Three(
    c: 3, // three
    b: 2, // two
    a: 1 // one
);
```

becomes

```csharp
Three(
    a: 1, // one
    b: 2, // two
    c: 3 // three
);
```

C# runs the arguments of a call in the order they're written, also when they have names, so a new
order can change what runs first. The title of the fix says which case you're in:

- **Put the arguments in the order of the parameters** when the new order can't change anything: no
  argument has an effect, or one has and every other one is a constant. Reading a variable, a
  parameter, or a field has no effect. From version 0.1.4, reading a static field of a type with a
  static constructor counts as an effect, because the first read runs that constructor. A read in
  the code of that class or struct itself doesn't, because the constructor has already started
  there. The fix sees a static constructor only in source code, and not in a compiled package. A
  cast that can throw, such as unboxing with `(int)value`, counts as an effect. So does a delegate
  made from a method of an instance that can be null, such as `holder.Get` or
  `new Func<int>(holder.Get)`: it throws `ArgumentException` when `holder` is null, where reading
  `holder.Value` would throw `NullReferenceException`. A delegate from a static method, from `this`,
  or from a value doesn't.
- **Put the arguments in the order of the parameters, which changes the order in which they run** in
  every other case, such as `Pair(b: Next(), a: x)`, where `Next()` might change `x`.

A fix of all reports, in a document, a project, or a solution, takes the reports of the fix you
chose. The first takes only the reports where nothing can change, and the second takes all of them.
An argument list inside another one is fixed in the same step.

The fix isn't offered when one argument declares a variable, as `out int value` does, and another
argument uses it, because a new order could put the use first. The same holds when one argument
writes a variable that another names: with `count = 5`, `count += 5`, `count++`, `out count`, or
`ref count`, also inside a call in the argument. A new order could read `count` before it's written,
and that doesn't compile when `count` has no value before the call. From version 0.1.4, what a local
function does with a variable from outside it counts as part of each argument that calls it or passes
it on. So `Pair(b: Set(), a: count)` gets no fix when `Set` is a local function that writes `count`,
and it does when `Set` writes nothing outside its body. Writing a field of a local or a
parameter whose type is a struct, such as `point.X = 5`, counts as writing `point`, also through a
field that is itself a struct. Writing a field of an object, such as `grid.Rows = 3`, doesn't.
From version 0.1.4, neither does a member that an object initializer, a `with` expression, or an
anonymous object sets, so `Open(id: list.Count, options: new Options { Count = 1 })` gets the fix.
Neither does a discard: `out _` isn't a variable. A parameter's name before the colon isn't a use of
a variable with the same name, so `Skip(value: count++, count: 1)` gets the fix. The fix isn't
offered either when a directive such as `#if` sits between the arguments, because the directive
would end up guarding a different argument, or when the move would leave something after a
`//` comment on the same line. That happens when the list above ends with `a: 1);`, because the
comment of `c` would land before the parenthesis, when the comment would land before another
argument on its line, and when it would land before a second `//` comment, after a comma that has a
comment of its own.

From version 0.1.4, the fix isn't offered either when it would put an argument with an `await` after
a `Span<T>` or another ref struct, or after a reference that a method, a property, or an indexer
returns. An async method can't keep those while the `await` runs, so the result wouldn't compile:
`Fill(b: await Next(), a: items.AsSpan())` gets no fix. A reference to a variable, to an element of an
array, or to a field of an object is fine, so `Bump(b: await Next(), a: ref count)` gets one.

## Changing its severity

MC0001 is a warning, so a build with `-warnaserror` fails on it. Change its severity in
`.editorconfig`, as for any analyzer:

```ini
[*.cs]
dotnet_diagnostic.MC0001.severity = error
```

`none` turns it off, for a folder of generated code, for example.

From version 0.2.0, the rules of this package are in the category `MorseCode`, so one line sets the
severity of all of them:

```ini
[*.cs]
dotnet_analyzer_diagnostic.category-MorseCode.severity = error
```
