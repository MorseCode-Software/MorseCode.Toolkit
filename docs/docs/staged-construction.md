---
title: Staged construction
---

# Staged construction

Staged construction builds an immutable object in ordered stages, and gives no code a way to
read the object before it is complete. `MorseCode.StagedConstruction` holds the types for it.

## The problem

A C# constructor that calls a base constructor has three problems:

1. The order of the two constructors is fixed. The base constructor runs first, and it cannot get
   anything from the subclass.
2. Each constructor can read `this` before the object is complete.
3. A virtual member that the base constructor calls can read a field of the subclass before the
   subclass sets it.

The third problem is the worst one, because nothing in the code shows it. The base compiles, the
subclass compiles, and the field is `null`.

## The pattern

Move the work out of the constructors:

- A static `Create` method builds each value in a local variable.
- A private constructor only assigns the finished values.
- A base does its part in a static `CreateBase` method. It gives its output to the subclass
  through a callback, together with a handle for the next step.

```csharp
public record AnimalValues(string Name);

public class Animal(in AnimalValues values)
{
    public AnimalValues Values { get; } = values;

    public static TResult CreateBase<TResult>(
        string name,
        StageContinuation<string, Constructor<AnimalValues>, TResult> continuation)
    {
        Constructor<AnimalValues> construct = Constructor.From(new AnimalValues(name));

        return construct.Unwrap(continuation(name.ToUpperInvariant(), construct));
    }
}

public sealed class Dog : Animal
{
    private Dog(AnimalValues values, string bark) : base(values) => this.Bark = bark;

    public string Bark { get; }

    public static Dog Create(string name) =>
        Animal.CreateBase(name, (output, construct) =>
            construct.Construct(values => new Dog(values, bark: output + "!")));
}
```

`Animal.CreateBase` gives `Dog.Create` two things: an output (the upper-case name), and a handle,
a `Constructor<AnimalValues>`. `Dog.Create` uses the output to make its own values, and then calls
`construct.Construct` with a function that calls the constructor. The handle passes the values of
the base to that function.

The compiler infers `TResult` from the lambdas, so a `Create` method writes no type arguments.

`construct.Construct` returns a `Constructed<TResult>`, and the continuation must return one. Only
`Construct` makes that type, so a continuation that never calls `Construct` does not compile unless
it returns `null!`. `Animal.CreateBase` calls `construct.Unwrap` on what the continuation returns,
and gives the finished `Dog` to its caller.

The compiler checks only that the continuation returns a `Constructed<TResult>`, and not that it
came from this handle. `Unwrap` makes that check at run time: it throws an
`InvalidOperationException` for null and for the result of a different handle. A result of a handle
that `Select` made from this one is accepted. The analyzer inside the package reports the usual
mistakes when you compile: see [Continuation rules](continuation-rules.md).

If a handle of your own wraps the handle that it got, `Unwrap` on the inner handle accepts the
result when it holds the same instance. A struct has no instance, so for a struct it refuses the
result of the wrapper.

`Unwrap` is there from version 1.0.0 of the package, on `Constructor<T>` and on `Stage<,,>`.
`Constructed<TResult>` also has a `Value` property, which gives the value of any handle's result
with no check.

## What it guarantees

- **Nothing reads a partly built object.** Every value is a local variable until the last step.
  There is no `this` to read.
- **The order of the work is set by the types.** A subclass cannot reach the constructor before the
  base finishes, when the base keeps the constructor of its values private. The handle is then the
  only source of the values.
- **A continuation cannot skip the constructor by mistake.** It must return a
  `Constructed<TResult>`, and only `Construct` makes one, so a `Create` method that forgets the call
  does not compile. The compiler does accept `null!`, and the result of a handle made with
  `Constructor.From`. The analyzer reports both, as MC0103 and MC0104 in
  [Continuation rules](continuation-rules.md), and `Unwrap` refuses both.
- **A base can wrap the work of its subclass.** The base calls the continuation. It can do work
  before the call, and after it, for example inside a transaction:

  ```csharp
  public static TResult CreateBase<TResult>(
      StageContinuation<Output, Constructor<Values>, TResult> continuation)
  {
      Constructor<Values> construct = Constructor.From(values);

      // open a scope
      try
      {
          return construct.Unwrap(continuation(output, construct));
      }
      finally
      {
          // close the scope
      }
  }
  ```

## Each handle is used once

A subclass uses each handle one time: it calls `Stage<,,>.Advance` one time, and it calls either
`Constructor<T>.Construct` or `Constructor<T>.Select` one time. Every handle enforces this: a second
call throws an `InvalidOperationException` that names the method that used the handle, even when
two threads call at the same moment.

A handle stays used when your constructor or stage throws, so start again with a new handle, for
example by calling `Create` again.

For a handle or a stage of your own, derive from `Constructor<T>` or `Stage<,,>`, and write
`ConstructCore` or `AdvanceCore`. `Construct` and `Advance` make the check before they call it, so
your method runs at most once and needs no check of its own.

`Select` follows the same pattern. It refuses a null selector, uses the handle, and then calls
`SelectCore`, which is virtual. The default `SelectCore` makes a handle that runs the selector when
the subclass constructs. An override can make a different handle, for example one that selects at
once. The handle is already used when `SelectCore` runs, so an override gets the values from
`ConstructCore` or from its own fields, and not from `Construct`. Whatever the override does, the
values reach only one constructor.

## Handles do not convert between value types

A `Constructor<Dog>` is not a `Constructor<Animal>`, even when `Dog` derives from `Animal`. If a
helper must accept a handle for any kind of animal, make the helper generic in the values type:

```csharp
public static Constructed<Pet> MakePet<T>(string output, Constructor<T> animal)
    where T : AnimalValues =>
    animal.Construct(values => new Pet(values.Name, output));
```

You can pass this method, as a method group, wherever a callback for an animal base is expected. A
lambda cannot be generic, so a callback that you write as a lambda must name the values type. To
change the values type of a handle, call `Select`.

## The types

| Type | What it is |
| --- | --- |
| @MorseCode.StagedConstruction.StageContinuation`3 | The callback a subclass gives to a stage of its base. It gets the output of the stage and the handle for the next step. |
| @MorseCode.StagedConstruction.Constructed`1 | The value a continuation returns. Only `Construct` makes one, so a continuation has to reach `Construct` to compile. A `CreateBase` method reads its `Value`. |
| @MorseCode.StagedConstruction.Constructor`1 | The handle for the step after the last stage. It gives the values of the base to the constructor of the subclass. Derive from it for a handle of your own. |
| @MorseCode.StagedConstruction.Stage`3 | The handle for a stage after the first. The subclass gives input to it. Derive from it for a stage of your own. |
| @MorseCode.StagedConstruction.Constructor | `Constructor.From(values)` makes the usual final handle. |
| @MorseCode.StagedConstruction.Stage | `Stage.From(body)` makes a stage from a function. |

A base with more than one stage, or a base that has a base of its own, uses more of these. See
[Bases with several stages](multi-stage.md).
