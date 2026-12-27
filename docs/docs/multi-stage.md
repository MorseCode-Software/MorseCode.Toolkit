---
title: Bases with several stages
---

# Bases with several stages

The [basic pattern](staged-construction.md) has one exchange: the base gives output, and the
subclass builds. Two things need more: a base whose subclass must give it input, and a base that
has a base of its own.

## Stages

Sometimes the base needs a value that only the subclass can make, and the subclass needs a value
that only the base can make. Each exchange is a **stage**. The first stage is the static
`CreateBase` method. Each stage after it is a `Stage<TInput, TOutput, TNext>`:

- `TInput` is what the subclass gives to the stage.
- `TOutput` is what the stage gives back.
- `TNext` is the handle for the step after: another `Stage`, or a `Constructor` after the last
  stage.

The type of the first continuation lists every stage in order:

```csharp
public static TResult CreateBase<TResult>(
    int seed,
    StageContinuation<
        int,                                          // the output of stage 1
        Stage<int, int,                               // stage 2: input int, output int
            Stage<string, string,                     // stage 3: input string, output string
                Constructor<MachineValues>>>,         // then construct
        TResult> continuation)
{
    var second = Stage.From(
        body: (int adjusted) =>
        (
            Output: adjusted * 2,
            Next: Stage.From(
                body: (string label) =>
                (
                    Output: label.ToUpperInvariant(),
                    Next: Constructor.From(new MachineValues(seed, adjusted, label))))));

    return second.Unwrap(continuation(output: seed * 2, next: second));
}
```

The subclass runs the stages in turn. It calls `Advance` on each stage handle with its input, and
the stage calls back with the output and the next handle:

```csharp
public static Robot Create(int seed) =>
    Machine.CreateBase(seed, (first, second) =>
        second.Advance(first + 1, (secondOutput, third) =>
            third.Advance($"label {secondOutput}", (thirdOutput, construct) =>
                construct.Construct(machine => new Robot(machine, summary: thirdOutput)))));
```

Each `Advance` returns the `Constructed<Robot>` that the innermost `Construct` made, so the whole
chain has that type. `CreateBase` calls `Unwrap` once at the top, on the first handle that it gave
to the continuation. It throws an `InvalidOperationException` when the result is null, or when a
step returned the result of a different handle. If a stage gives something other than a handle as
its next step, such as a tuple of two handles, `Unwrap` cannot check the steps after it.

`Stage.From(body)` makes a stage from a function. The function gets the input of the subclass and
returns the output and the next handle in a tuple. It gets the values of the previous stages from
the closure around it.

`Stage.From` runs `body` when the subclass calls `Advance`, and not when the stage is made. It does
no work after the subclass continues. A stage that must do work around the later steps, for example
in a transaction, derives from `Stage<,,>` and does that work in `AdvanceCore`. The class
refuses a second `Advance` the way the stage from `Stage.From` does. See
[Each handle is used once](staged-construction.md#each-handle-is-used-once).

`Stage.From` refuses a null `body` when you call it, and not later in `Advance`.

## A base with a base of its own

A base that has its own base adds its values to the values of that base. The `Select` method
of `Constructor<T>` does it:

```csharp
public static TResult CreateBase<TResult>(
    string name,
    StageContinuation<string, Constructor<MammalValues>, TResult> continuation) =>
    Animal.CreateBase(name, (output, construct) =>
        continuation(
            output,
            construct.Select(animal => new MammalValues(animal, Furry: true))));
```

`Select` gives a new handle. When the subclass calls `Construct` on it, the handle calls the
selector with the values of the animal, and gives the result to the constructor. The selector runs
at that time, and not when `Select` is called. A null selector fails at the call to `Select`. Like
the other handles, the new one refuses a second `Construct`.

`Select` uses the handle it is called on, as `Construct` does. After it, a `Construct` or a second
`Select` on the animal handle fails, so the values of the animal can reach only one constructor.

The order of the work is then: the animal base, the mammal base, the subclass, the selector, and the
constructor.
