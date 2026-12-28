0.1.4

Fixed: MC0001 offered no fix for a call where one argument sets a member of a new object and another
argument uses the same name, such as Open(id: list.Count, options: new Options { Count = 1 }). It
took the member for a variable. Such a call now gets the fix, for an object initializer, a with
expression, and an anonymous object.

Fixed: the fix of MC0001 could move the read of a variable before the call of a local function that
gives the variable its value, as in int x; Two(b: Set(), a: x), and the result did not compile
(CS0165). The fix is now not offered when one argument writes a variable that another one uses, also
when the write or the use is in a local function that the argument calls or passes to a delegate.

Fixed: the fix of MC0001 could move an await behind an argument that an async method cannot keep
while the await runs: a Span<T> or another ref struct, or a reference that a method, a property, or
an indexer returns, as in Fill(b: await Next(), a: items.AsSpan()). The result did not compile
(CS4007, CS8178, or CS8325). The fix is now not offered there.

Changed: the fix of MC0001 counts the read of a static field as an effect when the type of the field
has a static constructor, because the first read runs that constructor. A read in the code of that
type itself is still no effect, because the constructor has started there. The title of the fix then
says that it changes the order in which the arguments run, and a fix of all reports with the other
title leaves the call alone. Before, the fix could change which of two static constructors ran first
under the title that says nothing changes. The fix sees a static constructor only in source code,
and not in a compiled package.

Fixed: for a foreach over a dynamic sequence, such as foreach (string text in d), the message of
MC0002 said to filter the sequence with OfType. That call throws RuntimeBinderException, because
OfType is an extension method. The message now says to change the code so that the conversion is not
necessary, also for a sequence with dynamic elements.

Changed: the message of MC0003 now says to write in, and to copy the value to a field if a member
reads it. It said to write in or to copy the value, and a parameter without in is still reported
after the copy.

No rule reports more or less than it did with 0.1.3.

0.1.3

Fixed: MC0003 reported the primary constructor parameter of an attribute, such as
class MarkAttribute(int level) : Attribute. C# refuses to apply an attribute whose constructor has an
in parameter (CS8358), so the change the rule asked for broke every use of the attribute, and in a
library those uses are in other projects, where the library's own build does not see them. The rule
now leaves out a type that derives from System.Attribute, directly or through another attribute,
abstract or not, as it already left out a params parameter.

Fixed: MC0003 reported a by-value scoped parameter, such as
ref struct Window(scoped ReadOnlySpan<int> values). No spelling with in keeps such a value scoped:
scoped in limits the reference, and the value is then not scoped, so a caller in another type that
returns what the constructor made no longer compiles (CS8347). The other advice of the message, to
copy the value to a field, is what the compiler refuses for a scoped value (CS8352). The compiler
also refuses a member that uses a ref-like parameter (CS9110), so such a parameter cannot become the
hidden state that the rule is about. The rule no longer reports it.

Changed: on a parameter of a ref struct, MC0003 now asks for scoped in, and its message says so. An
in parameter of the constructor of a ref struct lets what the constructor makes hold the reference,
so a caller can no longer return the value when its argument does not outlive the call: a parameter
of the caller, a constant, or an element of an array. Such a caller fails with CS8347, in whatever
project it is. Scoped in keeps the reference in the constructor and leaves every such caller as it
was. The rule's id and severity are unchanged.

Fixed: MC0003 reported a ref, out, or ref readonly parameter, such as class Doubled(ref int value).
The compiler already refuses a member that captures such a parameter (CS9109), so it cannot become
the hidden state the rule is about, and a write through ref or out changes the caller's variable,
which is what the modifier is for. Changing it to in would change that contract, so the code fix
never offered it, and only a suppression removed the warning. The rule now reports only a parameter
with no modifier.

Changed: MC0001 now also checks the arguments of an indexer, such as grid[column: 2, row: 1], and
the constructor arguments of an attribute, such as [Range(maximum: 9, minimum: 1)]. Before, it
checked calls of methods, local functions, delegates, and constructors only, so named arguments out
of order in these two places gave no report. An indexer in an object initializer, such as
new Grid { [column: 2, row: 1] = 3 }, is checked too. A name with an equals sign in an attribute
sets a property and is not part of the order. The rule, its message, and its id are as before.
Because it now reports more, a build with -warnaserror can fail where it passed with 0.1.2.

Fixed: MC0001 got the position of an argument wrong when the argument was in parentheses, in
checked(...) or unchecked(...), or in parentheses with the null-forgiving operator, such as
Three(a: (x), b: 2, c: 3). Such an argument has no operation of its own, so the compiler gives its
operation the syntax of the expression inside, and the rule found the argument only for a plain
null-forgiving operator. Each other one counted as the last parameter. A call in order gave a report,
such as Three(a: (x), b: 2, c: 3) and Three(a: checked(x * 2), b: 2, c: 3), and a call out of order
could give none, such as Three(a: 1, c: unchecked(3), b: ((2))). The rule now goes up from the syntax
of each argument's operation to the argument of the list that holds it, so any such wrapper finds its
argument. The new code fix reads the order from the rule, so it no longer puts a call that is in order
out of order, or puts a positional argument after a named one, which does not compile.

Fixed: MC0001 reported a call that the compiler puts out of order. An interpolated string handler can
take the value of a different parameter, by InterpolatedStringHandlerArgument, and the compiler wants
that argument first (CS8950). When its parameter comes after the handler, no call in the order of the
parameters compiles, so only a suppression removed the warning. A method, a constructor, or an indexer
with such a handler now gets no report. The compiler gives CS8947 on such a definition.

Fixed: MC0002 said that a cast is not needed wherever an implicit conversion exists, but a cast can
choose something even then. (double)sum / count divides doubles and not integers, (object)a ==
(object)b compares references and not text, and ((IShape)square).Sides reaches a member that the
class implements explicitly; without the cast, each does something else or does not compile. The
message now says the cast is not needed only where the value goes straight to a destination of the
cast's type: a variable or property with that declared type, a simple assignment, or the return of a
method of that type. Elsewhere it says to put the value in a variable of that type in place of the
cast. A cast from dynamic no longer says it is not needed at all: the cast runs an explicit
conversion when the code runs and the code without it an implicit one, so a long in a dynamic
converts to int with the cast and throws without it. The rule still reports every cast.

Fixed: MC0002 gave the advice for a reference cast to a conversion that the user wrote between two
classes, such as (string)element for an XElement, or a cast to a class with an explicit operator. It
said to match the type with a pattern, and in a foreach or a query to filter with OfType. A pattern
never matches there, and OfType gives no element, so the advice changed what the code does. Such a
conversion now gets the advice to call a method that converts the value, as a conversion to or from
a struct already did. A cast from a nullable value to its value, such as (int)maybe for an int?, got
the advice to keep the value in a type of the right size. It now says to match the value with a
pattern, or to give it a default with ??, and a foreach over nullable values says the same for each
element. The message also said that a cast into a discard is not needed when the value has no type,
as in _ = (string?)null, where _ = null does not compile. It now says to put the value in a variable
of that type. The rule reports the same casts, and only these message texts changed.

Changed: MC0002 now also reports a foreach, and a range variable of a query, with a type that each
element converts to explicitly: foreach (string text in objects) over an IEnumerable<object>,
foreach (int number in longs) over an IEnumerable<long>, and from string text in objects, which
calls Cast<string>(). The compiler makes those conversions with no cast in the source, and they fail
or lose data as a cast does. The report marks the type of the variable. A loop with var, or with a
type that the elements convert to implicitly, gives no report. A query over a type with more than
one IEnumerable<T> converts each element from object, because Cast reads such a sequence through
the IEnumerable that is not generic, so from byte number in both is reported and
from object value in both is not. Because the rule now reports more, a build with -warnaserror can
fail where it passed with 0.1.2.

Changed: MC0002 now also reports a compound assignment that converts its result explicitly, with no
cast in the source. On a byte, an sbyte, a short, a ushort, or a char, and on the nullable form of
each, an operator such as + calculates an int, so count += 100 on a byte runs as
count = (byte)(count + 100), and a byte of 200 becomes 44 with no error. That holds for each
compound operator, also |= and <<=. The report marks the operator, and the message says to keep the
value in a type of the right size, or to write the assignment in full and convert the result in one
place with a name. A compound assignment on an int or a larger number, a string, an enum, a
delegate, or an event gives no report, and neither does one with an operator that the user wrote,
nor ++ and --. A compound assignment with a dynamic value gives no report, because the conversion
that it makes is chosen when the code runs. A build with -warnaserror can now fail on such an
assignment where it passed with 0.1.2: bit operations on bytes and shorts are where to look first.

New: code fixes for MC0001 and MC0003, in a second assembly, MorseCode.Analyzers.CodeFixes, beside
the analyzer under analyzers/dotnet/cs. An editor loads it, and the compiler does not, because a
code fix needs the Roslyn workspaces. For MC0001, the fix puts the arguments in the order of the
parameters, and each position of the list keeps its line. C# evaluates arguments in the order of the
source, thus a new order can change what runs first. Where it cannot, because no argument has an
effect, or one has and each other argument is a constant, the title of the fix says only that it
puts the arguments in order. In each other case, the title says that it changes the order in which
they run, and the fix has a different equivalence key, so a fix of all reports with the first key
never moves an effect. The fix is not offered when one argument declares a variable that a different
argument names, or writes one, as count = 5, count++, and out count do, because the new order can
put the read first, and the code then does not compile when the variable has no value before the
call. A write to a field of a struct local or a struct parameter, such as point.X = 5, counts as a
write to point, also through a field that is itself a struct, because the compiler tracks each field
of such a variable. For MC0003, the fix writes in before the type, or scoped in on a parameter of a
ref struct. It first compiles each part of the type with the change, and is offered only when that
adds no error, so it is not offered for a parameter that a member captures, that a lambda uses, or
that code writes. It does not change a ref, out, or ref readonly parameter. Where code in a
different assembly can call the constructor, because it and each type around it are public or
protected, the title says that the fix changes the public signature of the constructor, and the fix
has a different equivalence key. A fix of all reports with the first key never changes such a
constructor, and one with the second key changes only those. Each fix has a fix of all reports for a
document, a project, and a solution.

The MC0003 page now says what in changes for callers, which neither the rule nor its fix can check.
In changes the signature of the constructor, so a caller in a different assembly that is not built
again fails with MissingMethodException, a dynamic argument fails with RuntimeBinderException, and
System.Text.Json refuses to deserialize through the constructor. For a public constructor of a
published package, the change that the rule asks for is thus a binary breaking change.

In the MC0001 fix, each argument takes its comments with it while each position keeps its line. A
// comment ends up after the comma of the new position of its argument, so a list with one argument
and one // comment on each line keeps each comment beside its argument. The fix is not offered where
a directive such as #if is between the arguments, or where a // comment would have something after
it on its line: a closing parenthesis, a different argument, or a second // comment. For its title,
an explicit cast that can throw, such as an unbox, counts as an effect. So does a delegate from a
method of an instance that can be null, also when it is written with new or a cast, because it
throws ArgumentException where a field read would throw NullReferenceException. A delegate from a
static method, from this, or from a value does not count, also as a method group.

New: each assembly in the package carries its PDB, with Source Link to the commit on GitHub. The
package has a readme, and its metadata gives the URL of the repository.

Changed: the release notes in the package are the notes of this version only, and they end with a
link to the file that has the notes of each earlier version. Before, the package carried the notes
of every version.

0.1.2

New rule: MC0003 reports a primary constructor parameter of a class or a struct that is not
written as in, such as class Holder(int value). A parameter without a modifier is a variable
that every member of the type can read and write, and a member that captures it turns it into
hidden mutable state. The in modifier makes it readonly, and the compiler refuses a member that
captures it, so the value can go only into an initializer or a base call. A member that needs
the value reads it from a field. The warning marks the name of the parameter. The rule does not
report a record, whose positional parameters make properties and cannot be in, or a params
parameter, which cannot be in either.

MC0003 is a warning, so a build with -warnaserror fails on it. The documentation is at
https://morsecode-software.github.io/MorseCode.Toolkit/docs/primary-constructor-parameter.html

Changed: MC0002 now marks only the type in parentheses, such as (int), and not the whole cast
expression. A cast on a long expression, such as (int)Math.Abs(value: (long)obj), used to
underline all of it, and a cast inside the value had a mark inside the first one. The rule
reports the same casts, the same message, and the same id. Only the span of the mark changed.
A suppression with a pragma or an attribute works as before.

The tests of MC0002 now cover a cast to a tuple type, a pointer cast, and a cast from dynamic.
The rule reports each of them. A conversion from dynamic is implicit for the compiler, so its
message says the cast is not needed. That is true of the code, because a variable of the type
takes the value, and the value is still checked only when the code runs.

Changed: MC0001 now marks only the argument list of a call, such as (second: 2, first: 1), and
not the whole call. A call on a long receiver, or a new with an initializer, used to underline
all of it. The rule reports the same calls, the same message, and the same id, as MC0002 does
in this version. A suppression with a pragma or an attribute works as before.

Fix: MC0001 no longer reports a call whose named arguments are in order when an argument is
written with the null-forgiving operator, such as
Create(collection: collection, project: null!, scrollRequests: requests). The compiler gives
such an argument a different syntax node, and the rule did not find its parameter. It took the
last parameter instead, so a suppressed argument before the last one looked out of order. The
rule now finds the parameter of an argument with the operator, in any position. A call that is
really out of order is still reported, with or without the operator. A project that put a
suppression of MC0001 on such a call can remove it.

This is a patch version because no API changed, no rule changed its id, and the package adds a
rule, as 0.1.1 did. A project that builds with -warnaserror and updates from 0.1.1 fails on each
primary constructor parameter without in. Set dotnet_diagnostic.MC0003.severity in .editorconfig
to change that.

0.1.1

New rule: MC0002 reports an explicit cast, such as (int)value or (Square)shape.
An explicit cast tells the compiler to trust the writer. The compiler does not
check it, so a wrong reference cast fails at run time and a wrong numeric cast
loses data without a sign. The rule reports each cast expression, whatever the
conversion is: a reference or unboxing cast, a numeric or enum conversion, a
nullable to its value, a conversion that the type declares, and a cast that an
implicit conversion makes unnecessary. The message names the target type and
gives a way out that suits the conversion. The rule does not report as, is, a
pattern, a parenthesized expression, or generated code.

MC0002 is a warning, so a build with -warnaserror fails on it. A cast that is
really needed carries a suppression with a reason, by #pragma warning disable or
by SuppressMessage. The documentation is at
https://morsecode-software.github.io/MorseCode.Toolkit/docs/explicit-cast.html

MC0001 did not change. This is a patch version because no API changed and the
package adds a rule. A project that builds with -warnaserror and updates from
0.1.0 fails on each explicit cast that it has. Set
dotnet_diagnostic.MC0002.severity in .editorconfig to change that.

0.1.0

The first release. It contains one rule, MC0001, which reports a call whose
arguments are not in the order of the parameters of its method, when one or
more arguments have a name. C# accepts named arguments in any order, and
neither the compiler nor the usual analyzers report one. A call that follows
the definition can be compared with the method from top to bottom.

The rule examines calls of methods, local functions, and delegates, and the
calls of constructors by new, by base, and by the base type of a primary
constructor. It reads the arguments as the source has them, so an optional
parameter that a call leaves out, an empty params array, and a call that the
compiler makes for an interpolated string give no report. A value in a params
array counts as the params parameter. MC0001 is a warning, so a build with
-warnaserror fails on it. Its documentation is at
https://morsecode-software.github.io/MorseCode.Toolkit/docs/named-argument-order.html

---

About this package

Roslyn analyzers for the conventions that MorseCode Software writes C# with. It
is part of the MorseCode toolkit, which holds the conventions that MorseCode
Software builds its own applications with. The package is a development
dependency: NuGet adds it with PrivateAssets="all", and it does not flow to the
packages of a project that uses it.

Needs Roslyn 4.4 or later: the .NET 7 SDK or later, or Visual Studio 2022 17.4
or later. No dependencies.

Source: https://github.com/MorseCode-Software/MorseCode.Toolkit
