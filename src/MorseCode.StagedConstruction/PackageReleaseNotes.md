0.3.1

Changed: MC1002 of the analyzer now also reports a Select on the handle of a continuation whose
result is not used, as a statement of its own or in a discard. Select uses the handle, so a later
call to Construct on that handle throws InvalidOperationException. The message says to call Construct
on the result of the Select. Before, such a statement got only the information of MC1007, and a
discard got no report. MC1002 is a warning, so a build with -warnaserror can fail where it passed
with 0.3.0.

The library itself did not change.

0.3.0

Breaking: Constructor<T>.Construct and Stage<,,>.Advance return a Constructed<TResult>, and a
StageContinuation returns one, so the continuation of a subclass must return what Construct gives
it. Only Construct makes a Constructed<TResult>. A continuation that never calls Construct
therefore no longer compiles, unless it returns null! or the result of a different handle, which
MC1003 and MC1004 of the analyzer report. Before, a base found the mistake at run time, or not at
all. A CreateBase method reads Value on what the continuation returns and gives that to its
caller. A continuation that ends with return construct.Construct(...), or with return
next.Advance(...), compiles as it is; code that wrote the return type of such a lambda, or a
CreateBase that returned the continuation's result directly, changes to the new type. ConstructCore
is unchanged and still returns TResult; AdvanceCore returns the Constructed<TResult> that its
continuation returns. StageContinuation loses out on TResult, because a sealed class cannot be
covariant; no caller in this repository used that variance.

New: the package carries a Roslyn analyzer, under analyzers/dotnet/cs, for the continuation that a
subclass gives to a base. The compiler checks only that a continuation returns a
Constructed<TResult>. The analyzer reports the usual ways to return one that did not come from the
handle of the continuation. The continuation can be a lambda, a local function, or a method that the
code passes by its name. A method is read where the compilation has its body, so a method of another
assembly and an abstract method are not. MC1001 reports Value read directly from Construct or
Advance on the handle, with .Value or with ?.Value. MC1002 reports a result of that call that is not
used. MC1003 reports a null return. MC1004 reports the result of a handle that the continuation made
with Constructor.From. Both read what the continuation returns, also through a call that returns the
value of a lambda, such as the function of Transaction.Run, through a call of a local variable that
holds a lambda, and through a call of a local function by its name. A function whose value does not
get to the result is not read, and a continuation inside another is read only for its own handle.
MC1004 follows a local variable to each value that can reach the read, across assignments, branches,
loops, and try statements. A declaration or an assignment whose value is a conditional, a null
coalescing, or a switch expression gives the variable each value that the expression can give, and
??= adds its value to the values that the variable already has. The handle is never null, so a null
coalescing whose left side is the handle gives only that side, and ??= on a variable that holds
only the handle adds no value. Such a null coalescing is the handle itself, so
(construct ?? other).Construct(...) is a call on the handle. The exception is a right side that is a
local variable, as in next = construct ?? fallback: the values of fallback still count for next. A
conditional or a switch expression whose every value is the handle is the handle too, also on the
left side of a null coalescing.
MC1004 also reads each value of such an expression where Construct is called on it, so it reports
(flag ? construct : Constructor.From(...)).Construct(...). A variable that a pattern declares for
the value it tests, such as is var next, gets that value. A local variable is the handle at a read
only when each value that can reach the read is the handle. The analyzer decides that for all
the reads of a continuation in one pass, so a variable that many branches of a loop write, a long
sequence of Select calls on one variable, or a long sequence of copies of the handle from one
variable to the next, with no branch or loop among them, does not slow the compile or stop the
compiler. MC1005 reports a function for Construct, or for Select on the handle, that does not read
the values of the base. MC1006 reports a continuation that does not use its handle. These six are
warnings, and each reports only what it can prove. MC1007 is information: it reports where the
handle goes to code that the analyzer cannot follow, such as a helper method, a field, a tuple, or a
lambda that can run after the continuation returns. It follows a local function to each place that
uses it: a call runs it there, and a delegate made from it is read as a lambda is. A method of the
handle that is named and not called, such as construct.Construct<Thing>, also makes a delegate, and
it is read in the same way. A lambda that its receiver runs before the receiver returns is not
reported. The analyzer reads [InstantHandle] on a parameter of the same project, and it knows by
name the members of SodaFlow that run their function at once: Transaction.Run and RunVoid, the
WithCaptures and WithoutCaptures blocks of ForwardReference and of the loops, and, in
SodaFlow.Functional, Match, MatchVoid, MatchSome, MatchNone, and Map of Maybe<T> and Match and
MatchVoid of each Either, also through IMaybe and the interface of each Either. A C# project that
has this package anywhere in its packages runs the analyzer with no step of its own, and a rule is
turned off by its severity in .editorconfig. The documentation page on the continuation rules
describes each one. The analyzer needs Roslyn 4.4 or later: the .NET 7 SDK or later, or Visual
Studio 2022 17.4 or later. An older compiler does not run it, and the library itself does not need
that compiler.

New: the package has a net8.0 build, next to net472, net6.0, and netstandard2.0. It is the same
code, compiled for net8.0. A project that targets net8.0 or later now takes the net8.0 build and
not the net6.0 build. No signature or behavior changed. The reason is that
MorseCode.Controls.UI.Avalonia targets net8.0 and depends on MorseCode.Controls.ViewModels, which
depends on MorseCode.Mvvm, which references this package, and the documentation build needs one
target that all of them have.

New: the net8.0 build is marked as compatible with trimming and native AOT. The build of the
package runs the trim, AOT, and single-file analyzers on it and fails on a report, so code that
needs reflection cannot be released by mistake. The assembly carries the metadata IsTrimmable and
IsAotCompatible, so an app that trims only the assemblies so marked, with TrimMode partial, now
trims this one too. The net472, net6.0, and netstandard2.0 builds are not marked, because the SDK
has no such analyzers for them. A native AOT publish that roots the assembly reports nothing in its
code.

New: each assembly in the package carries its PDB, with Source Link to the commit on GitHub. A
debugger can step into the source with no symbol server, and a stack trace on .NET shows line
numbers. The package has a readme, and its metadata gives the URL of the repository.

Changed: the release notes in the package are the notes of this version only, and they end with a
link to the file that has the notes of each earlier version. Before, the package carried the notes
of every version.

0.2.1

No signature or behavior changed. This release reformats the code and the
XMLDoc comments of the package to the wrap limits of the repository, 120
characters for code and 80 for XMLDoc, and it makes the private members of two
internal types read-only fields. The text of the XMLDoc comments is the same, so
the API reference reads the same. You do not need to change or compile again
any code that uses 0.2.0.

0.2.0

This package now targets net472, net6.0, and netstandard2.0, and not net10.0
only. The behavior is the same on every target.

Breaking change: the IConstruct and IStage interfaces are gone. The abstract
classes Constructor<TBaseValues> and Stage<TInput, TOutput, TNext> replace them.
.NET Framework and .NET Standard 2.0 do not support a default interface member,
so Select could not stay on the interface, and an interface cannot force an
implementer to check for a second call. Each class has a public Construct or
Advance method that checks for a second call, also when two threads call at the
same time, and also when the first call fails. Then it calls a method that a
derived class implements: ConstructCore or AdvanceCore. The static class that
made the usual handles, Construct, is now Constructor.

Select works the same way. It is not virtual: it refuses a null selector, uses
the handle, and then calls the virtual method SelectCore, which a derived class
can override.

Behavior change: Select now uses the handle that it is called on. In 0.1.0, a
Construct on the source after a Select succeeded, and the selected handle then
failed. Now the Construct on the source fails, with a message that says Select
used the handle. A second Select on the same handle also fails. Thus, the
values of a base reach one constructor only, also when a derived class
overrides SelectCore.

Construct and Advance now refuse a null constructor or continuation with an
ArgumentNullException, before they use the handle. In 0.1.0, the call used the
handle and then failed with a NullReferenceException.

MorseCode.Mvvm 0.1.0 does not work with this version, although the dependency
range that it was released with admits this version. Use MorseCode.Mvvm 0.2.0
or later.

You must change every signature that names the old types. For example,
StageContinuation<string, IConstruct<AnimalValues>, TResult> becomes
StageContinuation<string, Constructor<AnimalValues>, TResult>, and
Construct.From(values) becomes Constructor.From(values). Compile again any
assembly that you built against 0.1.0.

The classes are not variant, as the interfaces were. A Constructor<Dog> does not
convert to a Constructor<Animal>. A helper that must accept both is generic in
the values type, for example
Describe<T>(Constructor<T> handle) where T : AnimalValues. To change the values
type of a handle, call Select.

0.1.0

The first release. It contains the types for staged construction: the
StageContinuation callback, the IStage and IConstruct handles, and the Stage
and Construct helpers that make the usual handles.

A C# constructor that calls a base constructor has three problems. The order of
the two constructors is fixed. Each constructor can read this before the object
is complete. And a virtual member that the base constructor calls can read a
field of the subclass before the subclass sets it.

Staged construction removes all three. A static Create method builds each value
in a local variable and gives the finished values to a private constructor that
only assigns them. A base does its part in a static CreateBase method. It gives
its output to the subclass through a callback, together with a handle. The
handle is either the next stage, which takes more input from the subclass, or
an IConstruct, which gives the values of the base to the constructor of the
subclass:

  public static TResult CreateBase<TResult>(
      string name,
      StageContinuation<string, IConstruct<AnimalValues>, TResult> continuation) =>
      continuation(name.ToUpperInvariant(), Construct.From(new AnimalValues(name)));

  public static Dog Create(string name) =>
      Animal.CreateBase(name, (output, construct) =>
          construct.Construct(animal => new Dog(animal, bark: output + "!")));

The compiler infers TResult from the lambdas, thus a Create method writes no
type arguments. A base with more than one stage names every stage in the type
of its callback, in order, for example
StageContinuation<TOutput1, IStage<TInput2, TOutput2, IConstruct<TValues>>, TResult>.
The subclass cannot reach the constructor before the base finishes, when the
base keeps the constructor of its values private.

Construct.From(values) makes the usual final handle. Select on an IConstruct
lets a base that has a base of its own extend the values of that base. The
selector runs when the subclass constructs, and not before. Stage.From(body)
makes a stage from a function that takes the input of the subclass and returns
the output and the next handle. A null selector or body fails when Select or
Stage.From is called, and not later.

A subclass must use each handle one time only, and the handles that
Construct.From, Select, and Stage.From make check this: a second Construct or
Advance throws an InvalidOperationException, also when two threads call at the
same time. The first call uses the handle even if the constructor or stage
throws, so a failed construction cannot be run again. A base that implements
IConstruct or IStage by hand should make the same check.

This package is pre-1.0. Its API can change in a minor version until 1.0.0.

---

About this package

Construction of immutable objects in ordered stages, with no access to a partly
built object. It is part of the MorseCode toolkit, which holds the conventions
that MorseCode Software builds its own applications with.

Targets net472, net6.0, net8.0, and netstandard2.0. No dependencies.

Source: https://github.com/MorseCode-Software/MorseCode.Toolkit
