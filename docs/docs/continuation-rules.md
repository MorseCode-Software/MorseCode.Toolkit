---
title: Continuation rules (MC0101 to MC0108)
---

# Continuation rules (MC0101 to MC0108)

A base gives its continuation a handle, and the continuation has to return the
`Constructed<TResult>` that `Construct` or `Advance` gives on that handle. The compiler checks only
the type of what comes back. `ViewModelBase.CreateBase` also checks the value when it runs. These
rules report the usual ways to get it wrong in the build, before anything runs.

The analyzer ships inside the `MorseCode.StagedConstruction` package, so there is nothing to
install. A project that references that package gets the rules. So does a project that references
`MorseCode.Mvvm` or `MorseCode.Controls.UI.Avalonia`, because both depend on it.

The analyzer needs Roslyn 4.4 or later: the .NET 7 SDK or later, or Visual Studio 2022 17.4 or
later. An older compiler doesn't run it, so the rules report nothing there. The library itself
doesn't need that compiler.

It examines each function that becomes a `StageContinuation` and whose second parameter is a
`Constructor<T>` or a `Stage<,,>`. That parameter is the handle. The function can be a lambda, or a
local function or a method that you pass by name, as in `CreateBase(continuation: Build)`. A named
method is examined where the project that is being compiled has its body. When that method is in a
different file from the code that passes it, your editor shows its reports after a build, or with
analysis of the whole solution turned on. A stage can hand its continuation something that isn't a
handle, and no rule applies to that continuation.

| Rule | Severity | Reports |
| --- | --- | --- |
| [MC0101](#mc0101) | Warning | `Value` read directly from the call on the handle |
| [MC0102](#mc0102) | Warning | The result of the call on the handle isn't used |
| [MC0103](#mc0103) | Warning | The continuation returns null |
| [MC0104](#mc0104) | Warning | The continuation returns the result of a handle it made with `Constructor.From` |
| [MC0105](#mc0105) | Warning | The function given to `Construct` or `Select` doesn't read the values of the base |
| [MC0106](#mc0106) | Warning | The continuation doesn't use its handle |
| [MC0107](#mc0107) | Info | The handle goes to code the analyzer can't follow |
| [MC0108](#mc0108) | Warning | The continuation uses a handle a second time |

These are the ids from version 1.0.0 of `MorseCode.StagedConstruction`. Some ids of earlier versions
are also ids of the WPF compiler. If you use an old id in `.editorconfig`, `NoWarn`, a `#pragma`, or a
`[SuppressMessage]`, change it when you update the package:

| Before 1.0.0 | From 1.0.0 |
| --- | --- |
| MC1001 | MC0101 |
| MC1002 | MC0102 |
| MC1003 | MC0103 |
| MC1004 | MC0104 |
| MC1005 | MC0105 |
| MC1006 | MC0106 |
| MC1007 | MC0107 |

Each warning reports only what the analyzer can prove from the code in front of it. MC0107 is
different: it marks the place where the other rules stop.

<a id="mc1001"></a>

## MC0101

**`Value` is read directly from the call on the handle.** The read throws away the `Constructed`,
so the continuation has nothing left to return.

```csharp
(output, construct) =>
{
    ViewModelBase taken = construct.Construct(viewModelBase => viewModelBase).Value;   // MC0101

    return Constructor.From(taken).Construct(values => new ClockViewModel(values));    // MC0104
}
```

This is the shape `CreateBase` refuses at run time: it takes the base out with one handle and gives
it to the view model through another. Return the result of the call instead. A base of your own
adds its values with `Select`, as [Bases with several stages](multi-stage.md) shows.

A conditional access is the same read, so `construct.Construct(...)?.Value` is reported too. So is
`construct.Unwrap(construct.Construct(...))`: [`Unwrap`](staged-construction.md) is for the base,
and it gives only the value.

Reading `Value` from a `Constructed` that you keep is fine, and the rule doesn't report it:

```csharp
Constructed<ClockViewModel> made =
    construct.Construct(viewModelBase => new ClockViewModel(viewModelBase));

return (made.Value, made);   // No report: made is still there to return.
```

That is what `Construct` inside a `ForwardReference<T>.WithCaptures` looks like. It works, but a
view model with a loop is simpler with the forward reference outside `CreateBase`: see [View
models](view-models.md#a-view-model-with-a-loop).

<a id="mc1002"></a>

## MC0102

**The result of the call on the handle isn't used.** A handle can be used one time only, so a
result that isn't kept can't be made again.

```csharp
(output, construct) =>
{
    _ = construct.Construct(viewModelBase => new ClockViewModel(viewModelBase));   // MC0102

    return somethingElse;
}
```

It reports a statement that is only the call, and an assignment of the call to a discard.

`Select` uses the handle too, and gives a new one that has to make the result. From version 0.3.1 of
`MorseCode.StagedConstruction`, a `Select` on the handle whose result isn't used is reported in the
same two places, because the next call on the first handle throws:

```csharp
(output, construct) =>
{
    _ = construct.Select(viewModelBase => new Values(viewModelBase));   // MC0102

    return construct.Construct(viewModelBase => new ClockViewModel(viewModelBase));
}
```

Call `Construct` on what `Select` returns:
`construct.Select(...).Construct(values => new ClockViewModel(values))`.

<a id="mc1003"></a>

## MC0103

**The continuation returns null.** `null!` and `default!` both get past the compiler, and neither
is a value the base can give to its caller.

```csharp
(output, construct) => ready ? construct.Construct(...) : null!   // MC0103 on null
```

<a id="mc1004"></a>

## MC0104

**The continuation returns the result of a handle it made with `Constructor.From`.** That value
doesn't hold the values of the base.

```csharp
(output, construct) =>
{
    try
    {
        return construct.Construct(viewModelBase => new ClockViewModel(viewModelBase));
    }
    catch (InvalidOperationException)
    {
        return Constructor.From(fallback).Construct(clock => clock);   // MC0104
    }
}
```

The rule follows the returned value back through local variables, `Select`, and each value that a
conditional, a `??`, or a switch expression can produce, to the call that made its handle. It
reports only when that call is `Constructor.From` inside the continuation, as in
`(flag ? construct : Constructor.From(...)).Construct(...)`. A value that comes out of a helper
method or a field is not reported, because the analyzer can't see where it came from.

For a local variable, the rule reads every value that can reach the point where the variable is
read, along any path through the code. A later assignment replaces an earlier one, and a branch, a
loop, or a `try` statement adds the values from each path through it. An assignment whose value is a
conditional, a `??`, or a switch expression gives the variable every value that expression can
produce, and `??=` adds its value to the ones the variable already has. The handle is never null,
so a `??` whose left side is the handle produces only that side, as in
`next = construct ?? Constructor.From(...)`. The left side can also be a conditional, a `??`, or a
switch expression, as long as every value it can produce is the handle. A `??=` on a variable that
holds only the handle adds nothing. The exception is a right side that is a local variable, as in
`next = construct ?? fallback` or `next ??= fallback`: the analyzer still counts the values of
`fallback`, so MC0104 and MC0107 can report such code when it is correct. A branch or an arm that
throws produces no value, and neither does one the compiler knows can't run, such as a branch behind
a constant condition. A chain of variables is followed to its end. Where the analyzer can't know the
value, it reports nothing: after an `out` or `ref` argument, or for a variable that a lambda or a
`finally` block assigns, or that a `ref` local refers to. A lambda can run at any time, so when a
lambda reads a variable of the continuation, the rule follows that variable only if it is assigned
once.

MC0103 and MC0104 read the values that the continuation can return. A call that returns the value of
a lambda it gets, such as `Transaction.Run(() => ...)`, makes that lambda's returns part of the
result, also when a local variable holds the lambda or the value of the call. A call of a lambda
that a local variable holds, as in `return make();`, and a call of a local function by its name,
such as `return Make();`, make that function's returns part of the result in the same way. A local
function that is passed by its name, as in `Transaction.Run(Make)`, is read as a lambda in its place
is. A function whose value never becomes the result, such as a lambda kept in a variable and not run,
or a local function whose value is discarded, is not read. A continuation inside another, such as the
one that `Advance` gets, is read on its own, against its own handle, so each value is reported once
and names the right handle.

<a id="mc1005"></a>

## MC0105

**The function given to `Construct` or `Select` doesn't read the values of the base.** The handle
is the only source of those values, so a function that ignores them returns something the base
didn't help to make.

```csharp
construct.Construct(_ => new ClockViewModel())               // MC0105 on _
construct.Construct(viewModelBase => new ClockViewModel())   // MC0105 on viewModelBase
```

`Select` hands the same values to its function, so a `Select` on the handle that drops them is the
same mistake one call earlier. Whatever `Construct` builds after it holds nothing of the base:

```csharp
construct.Select(_ => new Values()).Construct(values => new ClockViewModel(values))   // MC0105 on _
```

A function that only throws returns nothing, and isn't reported. Neither is a method group, because
the rule reads only a lambda.

<a id="mc1006"></a>

## MC0106

**The continuation doesn't use its handle.** The handle is the only way to make the `Constructed`
the continuation has to return, so a continuation that returns a value without touching it returns
the wrong one.

```csharp
(output, _) => Constructor.From("other").Construct(text => text)   // MC0106 on _, and MC0104
```

A continuation that only throws returns nothing, and isn't reported.

<a id="mc1007"></a>

## MC0107

**The handle goes to code the analyzer can't follow.** This one is information, not a warning. The
code may be correct. The rule says only that the other rules can't check it past this point.

The analyzer follows the handle through these uses, and reports none of them:

- A call to `Construct`, `Select`, or `Advance` on it.
- A `??` with the handle on its left. The handle is never null, so the `??` produces only the
  handle, and the analyzer follows the `??` as the handle: `(construct ?? other).Construct(...)` is
  a call on the handle.
- A conditional or a switch expression whose every value is the handle. The analyzer follows it as
  the handle too: `(flag ? construct : construct.Select(...)).Construct(...)` is a call on the
  handle. A branch or an arm that throws produces no value, so it doesn't count.
- A local variable that holds it, wherever the variable is read. That includes a variable that a
  pattern declares for the whole value it tests, as in `construct is var next`,
  `construct is not { } next`, or a switch arm `var next => ...`. A pattern that declares nothing
  only tests the handle.
- Passing it to a continuation, which is how a base hands it to its subclass.
- Passing it to the constructor of a type that derives from `Stage<,,>` or `Constructor<T>`, which
  is how you write a stage or a handle of your own.
- Returning it from the function of `Stage.From`.

It reports the handle anywhere else: passed to another method, passed to the constructor of
another type, put in a tuple, returned from a lambda or a local function, or stored in a field or
a property. The message says which.

A local variable counts as the handle at a read only when every value that can reach that read is
the handle, followed the same way MC0104 follows a returned variable. The other rules check a call
on the variable only there. Assigning a different handle to the variable ends that, so `Construct`
on a handle from `Constructor.From` isn't reported as if it were the continuation's own. An
assignment that isn't a declaration can start it, and `next ??= construct` is such an assignment
for the value on its right. A declaration or an assignment can choose its
value with a conditional, a `??`, or a switch expression, as in
`next = flag ? construct : construct.Select(...);`, and `next` is
the handle when each value the expression can give is. Storing the handle in a variable is reported
only when some read of the variable that the store reaches isn't the handle, for example when the
variable gets a different handle on another path. Writing to the variable, naming it on the left
of `??=`, or passing it as an `out` argument, isn't a use of the handle.

```csharp
Constructor<Values> next = construct;
if (flag)
{
    next = Constructor.From(new Values());
}

_ = next.Construct(...).Value;   // MC0107 on construct above: next isn't the handle here
```

```csharp
(output, construct) => Finish(construct)   // MC0107: is given to Finish
```

It also reports each place that gives the parameter of the handle a new value: an assignment to it, or
passing it as an `out` or `ref` argument. The other rules don't check the parameter after that, even
when the new value is a `Select` of the handle. Keep the new value in a local variable instead, which
the analyzer follows.

```csharp
Constructor<Values> next = construct.Select(...);   // No report.

construct = construct.Select(...);                  // MC0107: gets a new value in an assignment
```

It also reports a lambda that holds the handle, unless the lambda is passed to something that runs
it before returning. A lambda that can run later may still hold the handle after the continuation
has returned. These run it before returning, and aren't reported:

- `Transaction.Run` and `Transaction.RunVoid`.
- `ForwardReference<T>.WithCaptures` and `WithoutCaptures`.
- The `WithCaptures` and `WithoutCaptures` blocks of `Cell.Loop`, `Stream.Loop`, and
  `Behavior.Loop`.
- `Match`, `MatchVoid`, `MatchSome`, `MatchNone`, and `Map` of `Maybe<T>`, and `Match` and
  `MatchVoid` of each `Either`, from `SodaFlow.Functional`. The same members called through
  `IMaybe` or through the interface of an `Either`, such as `IEitherOfTwo`, count too.
- The function given to `Construct`, and any continuation.
- A parameter marked `[InstantHandle]`, from `JetBrains.Annotations`.

```csharp
static T Later<T>(Func<T> f) => f();

(output, construct) => Transaction.Run(() => construct.Construct(...))   // No report.

(output, construct) => Later(() => construct.Construct(...))             // MC0107
```

Nothing says that `Later` runs the lambda before it returns, so it may keep it. Marking the
parameter, as in `Later<T>([InstantHandle] Func<T> f)`, removes that report.

A local function runs where it's used, not where it's declared, so the analyzer follows each use. A
call by its name runs it at the call. Passing it as a delegate is checked exactly like passing a
lambda, and storing it in a variable is reported.

```csharp
Constructed<Thing> Make() => construct.Construct(...);

return Make();         // No report.
return Later(Make);    // MC0107: Later gets Make and can call it after the continuation returns
```

A method of the handle that is named and not called, such as `construct.Construct<Thing>`, makes a
delegate that holds the handle. That delegate is checked exactly like a lambda too: passing it to
something that runs it before returning isn't reported, and passing it anywhere else, or storing it
in a variable, is.

```csharp
static Constructed<Thing> Build(Func<Func<Values, Thing>, Constructed<Thing>> make) => ...

return Build(construct.Construct<Thing>);   // MC0107: Build gets the method group Construct
```

`[InstantHandle]` works on a method in the same project as the continuation. It usually doesn't
work on a method from a compiled library, because most libraries don't carry the attribute in their
assembly. An asynchronous member such as `MatchAsync` isn't in the list above: the function it gets
can go on after the member has returned.

## MC0108

**The continuation uses a handle a second time.** `Construct`, `Select`, and `Advance` each use the
handle, and a handle can be used one time only. The next call on it throws
`InvalidOperationException`. `Unwrap` only reads a result, so it isn't a use, before a call or after
it. The rule comes with version 1.0.0 of `MorseCode.StagedConstruction`.

```csharp
(output, construct) =>
{
    Constructed<ClockViewModel> made =
        construct.Construct(viewModelBase => new ClockViewModel(viewModelBase));

    return construct.Construct(viewModelBase => new ClockViewModel(viewModelBase));   // MC0108
}
```

Use the result of the first call instead. For `Construct` and `Advance`, that's the value to return,
such as `made` here. `Select` gives a new handle, so make the next call on that one:

```csharp
Constructor<Values> next = construct.Select(viewModelBase => new Values(viewModelBase));

return next.Construct(values => new ClockViewModel(values));   // No report: next is a new handle.
```

The rule reports a call only when every path to it has already used the same handle. So it doesn't
report code where only one of the calls runs, such as two branches of an `if` or a `switch`, or a call
after an early `return`. A call after the branches is reported when each of them used the handle:

```csharp
if (ready)
{
    return construct.Construct(...);
}

return construct.Construct(...);       // No report.
```

A `catch` can run before the call in its `try` has used the handle, so a retry there isn't reported.
It still throws when the exception came from inside the first call, because that call had already used
the handle:

```csharp
try
{
    return construct.Construct(...);
}
catch (InvalidOperationException)
{
    return construct.Construct(...);   // No report.
}
```

These uses can happen, but not on every path, so the rule leaves them out:

- **A loop.** A single call in the body isn't reported, because the loop might not run a second time.
  Two calls in the body are.
- **A lambda or a local function.** The analyzer doesn't know whether it runs, so a call in it doesn't
  count as a use for the code after it. A call in a lambda is reported when the handle was already
  used where the lambda is written.
- **A `finally` block.** A call in it doesn't count as a use for the code after the `try` statement.
- **A variable that can hold more than one handle**, such as `next` after
  `next = ready ? construct : construct.Select(...)`.

## Turning a rule off or up

Set the severity of a rule in `.editorconfig`:

```ini
dotnet_diagnostic.MC0107.severity = none      # or: warning
```

For one place, use a `#pragma` with the reason beside it:

```csharp
#pragma warning disable MC0107 // Finish calls Construct on the handle and returns the result.
return Finish(construct);
#pragma warning restore MC0107
```

## What it doesn't see

- A continuation that is a method from another assembly, or a method with no body, such as an
  abstract one. The analyzer has no code to read there, so it reports nothing.
- What a helper method, a field, or a type of your own does with the handle once it has it. MC0107
  marks where that happens.
- A handle of your own type whose `ConstructCore` changes the value on its way back.
- A second use of a handle that isn't certain, such as one call in a loop. The second call throws
  `InvalidOperationException`. [MC0108](#mc0108) lists these, and reports a second use that is
  certain.

`ViewModelBase.CreateBase` still checks the value at run time, so a mistake the rules miss there
fails the first time the view model is constructed. See [View models](view-models.md).
