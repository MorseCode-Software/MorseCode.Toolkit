namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     The code that the program compiles for the continuation analyzer of
///     MorseCode.StagedConstruction, MC0101 to MC0108.
/// </summary>
/// <remarks>
///     <para>
///         The sample is C# 11, which is the language of Roslyn 4.4. Each
///         continuation is a lambda, a local function, or a method that a method
///         group names. The sample has correct code, which must give no report,
///         and code that each rule reports. It has the conditionals, the switch
///         expressions, the local functions, and the method groups that the
///         analyzer follows. It also has the operators <c>??</c> and <c>??=</c>,
///         with the handle on each side. A left side that gives only the handle
///         makes the <c>??</c> the handle. A conditional and a switch expression
///         are the handle when each of their values is.
///     </para>
///     <para>
///         Each mark gives a position, as <see cref="Sample" /> tells. The text of
///         a mark on MC0107 tells where the handle goes. Thus, the program
///         also examines the result of the analysis, and not only the rule. The
///         sample declares <c>Transaction</c>, <c>Maybe</c>, and
///         <c>InstantHandle</c> itself, with the names that the analyzer knows. A
///         reference to SodaFlow or to JetBrains.Annotations is not necessary.
///     </para>
/// </remarks>
internal static class ContinuationSample
{
    /// <summary>The source of the sample.</summary>
    public const string Text =
        """
        using System;
        using JetBrains.Annotations;
        using MorseCode.StagedConstruction;
        using SodaFlow;
        using SodaFlow.Functional;

        namespace JetBrains.Annotations
        {
            [AttributeUsage(AttributeTargets.Parameter)]
            public sealed class InstantHandleAttribute : Attribute
            {
            }
        }

        namespace SodaFlow
        {
            public static class Transaction
            {
                public static T Run<T>(Func<T> f) => f();
            }
        }

        namespace SodaFlow.Functional
        {
            public readonly struct Maybe<T>
            {
                public TResult Match<TResult>(Func<T, TResult> onSome, Func<TResult> onNone) => onNone();
            }
        }

        public sealed class Values
        {
        }

        public sealed class Thing
        {
            public Thing(Values values) => this.Values = values;

            public Values Values { get; }
        }

        public static class Base
        {
            public static TResult Create<TResult>(StageContinuation<string, Constructor<Values>, TResult> continuation) =>
                continuation(output: "output", next: Constructor.From(values: new Values())).Value;
        }

        public static class Staged
        {
            public static TResult Create<TResult>(
                StageContinuation<string, Stage<int, string, Constructor<Values>>, TResult> continuation) =>
                continuation(
                        output: "output",
                        next: Stage.From<int, string, Constructor<Values>>(
                            body: static input => (Output: input.ToString(), Next: Constructor.From(values: new Values()))))
                    .Value;
        }

        public static class Done
        {
            public static Constructed<T> Of<T>(T value) =>
                Constructor.From(values: value).Construct(constructor: static made => made);
        }

        public static class Helpers
        {
            public static Constructor<Values>? Kept;

            public static bool Flag;

            public static T Now<T>([InstantHandle] Func<T> f) => f();

            public static T Later<T>(Func<T> f) => f();

            public static Constructed<Thing> MakeNow([InstantHandle] Func<Func<Values, Thing>, Constructed<Thing>> make) =>
                make(static values => new Thing(values: values));

            public static Constructed<Thing> MakeLater(Func<Func<Values, Thing>, Constructed<Thing>> make) =>
                make(static values => new Thing(values: values));

            public static Constructed<Thing> Finish(Constructor<Values> handle) =>
                handle.Construct(constructor: static values => new Thing(values: values));

            public static Constructed<Thing> Foreign() =>
                Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);
        }

        public sealed class Holder
        {
            public Holder(Constructor<Values> handle) => this.Handle = handle;

            public Constructor<Values> Handle { get; }
        }

        public sealed class OwnStage : Stage<int, string, Constructor<Values>>
        {
            private readonly Constructor<Values> handle;

            public OwnStage(Constructor<Values> handle) => this.handle = handle;

            protected override Constructed<TResult> AdvanceCore<TResult>(
                int input,
                StageContinuation<string, Constructor<Values>, TResult> continuation) =>
                continuation(output: input.ToString(), next: this.handle);
        }

        // Correct code. No rule reports a continuation here.
        public static class Correct
        {
            public static Thing Direct() =>
                Base.Create(continuation: static (output, construct) => construct.Construct(constructor: static values => new Thing(values: values)));

            public static Thing SelectAndVariables() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> selected = construct.Select(selector: static values => values);
                        Constructed<Thing> made = selected.Construct(constructor: static values => new Thing(values: values));
                        Thing thing = made.Value;

                        return made;
                    });

            public static Thing Advance() =>
                Staged.Create(
                    continuation: static (output, stage) =>
                        stage.Advance(
                            input: 1,
                            continuation: static (second, construct) => construct.Construct(constructor: static values => new Thing(values: values))));

            public static TResult GivenToTheNextStep<TResult>(StageContinuation<string, Constructor<Values>, TResult> continuation) =>
                Base.Create(
                    continuation: (output, construct) =>
                        continuation(output: output, next: construct.Select(selector: static values => values)));

            public static TResult InAStage<TResult>(
                StageContinuation<string, Stage<int, string, Constructor<Values>>, TResult> continuation) =>
                Base.Create(
                    continuation: (output, construct) =>
                        continuation(
                            output: output,
                            next: Stage.From<int, string, Constructor<Values>>(
                                body: input => (Output: input.ToString(), Next: construct.Select(selector: static values => values)))));

            public static TResult InItsOwnStage<TResult>(
                StageContinuation<string, Stage<int, string, Constructor<Values>>, TResult> continuation) =>
                Base.Create(continuation: (output, construct) => continuation(output: output, next: new OwnStage(handle: construct)));

            public static Thing KnownMembers() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        if (Helpers.Flag)
                        {
                            return Transaction.Run(f: () => construct.Construct(constructor: static values => new Thing(values: values)));
                        }

                        if (output.Length > 1)
                        {
                            return Helpers.Now(f: () => construct.Construct(constructor: static values => new Thing(values: values)));
                        }

                        return default(Maybe<int>).Match(
                            onSome: value => construct.Construct(constructor: static values => new Thing(values: values)),
                            onNone: () => construct.Construct(constructor: static values => new Thing(values: values)));
                    });

            public static Thing Conditionals() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> declared = Helpers.Flag ? construct : construct.Select(selector: static values => values);
                        Constructor<Values> assigned = Constructor.From(values: new Values());
                        assigned = output.Length > 0 ? declared : construct;
                        Constructor<Values> constant = true ? assigned : Constructor.From(values: new Values());

                        return constant.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing Coalescing() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values>? first = construct.Select(selector: static values => values);
                        Constructor<Values> next = first ?? construct;
                        Constructor<Values>? again = next.Select(selector: static values => values);
                        again ??= next;

                        return again.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing HandleOnTheLeftOfACoalescing() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> next = construct ?? Constructor.From(values: new Values());
                        next = next ?? Constructor.From(values: new Values());
                        Constructor<Values>? again = next;
                        again ??= Constructor.From(values: new Values());

                        return again.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing CoalescingAsTheInstance() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        (construct ?? Constructor.From(values: new Values())).Construct(constructor: static values => new Thing(values: values)));

            public static Thing ConditionalAsTheInstance() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        (Helpers.Flag ? construct : construct.Select(selector: static values => values)).Construct(constructor: static values => new Thing(values: values)));

            public static Thing SwitchAsTheInstance() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        (output.Length switch { 0 => construct, 1 => construct.Select(selector: static values => values), _ => throw new InvalidOperationException() })
                            .Select(selector: static values => values)
                            .Construct(constructor: static values => new Thing(values: values)));

            public static Thing ConstantConditionalAsTheInstance() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        (true ? construct : Constructor.From(values: new Values())).Construct(constructor: static values => new Thing(values: values)));

            public static Thing LeftSideThatGivesOnlyTheHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> chosen = (Helpers.Flag ? construct : construct.Select(selector: static values => values)) ?? Constructor.From(values: new Values());
                        Constructor<Values> armed = (output.Length switch { 0 => chosen, _ => throw new InvalidOperationException() }) ?? Constructor.From(values: new Values());

                        return ((armed ?? Constructor.From(values: new Values())) ?? Constructor.From(values: new Values())).Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing Switches() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values>? first = construct.Select(selector: static values => values);
                        Constructor<Values> next = output.Length switch
                        {
                            0 => construct,
                            1 => first.Select(selector: static values => values),
                            _ => first ?? construct
                        };
                        Constructor<Values> thrown;
                        thrown = output.Length switch
                        {
                            0 => next,
                            _ => throw new InvalidOperationException()
                        };

                        return thrown.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing Results() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructed<Thing>? cached = null;
                        Constructed<Thing> made = Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);
                        made = cached ?? construct.Construct(constructor: static values => new Thing(values: values));

                        return made;
                    });

            public static Thing ResultOfASwitch() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructed<Thing> made = Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);
                        made = output.Length switch
                        {
                            0 => construct.Construct(constructor: static values => new Thing(values: values)),
                            _ => throw new InvalidOperationException()
                        };

                        return made;
                    });

            public static Thing LocalFunctions() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        if (Helpers.Flag)
                        {
                            return Make();
                        }

                        return Helpers.Now(f: Make);

                        Constructed<Thing> Make() => construct.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing MethodGroupOfTheHandle() =>
                Base.Create(continuation: static (output, construct) => Helpers.MakeNow(make: construct.Construct<Thing>));

            public static Thing Patterns() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        if (construct is var tested)
                        {
                            return tested.Construct(constructor: static values => new Thing(values: values));
                        }

                        throw new InvalidOperationException();
                    });

            public static Thing NegatedPattern() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        if (construct is not { } tested)
                        {
                            throw new InvalidOperationException();
                        }

                        return tested.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing PatternOfASwitch() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        construct switch { var h => h.Construct(constructor: static values => new Thing(values: values)) });

            public static Thing NamedLocalFunction()
            {
                return Base.Create<Thing>(continuation: Build);

                static Constructed<Thing> Build(string output, Constructor<Values> construct) =>
                    construct.Construct(constructor: static values => new Thing(values: values));
            }

            public static Thing NamedMethod() => Base.Create<Thing>(continuation: Build);

            private static Constructed<Thing> Build(string output, Constructor<Values> construct) =>
                construct.Construct(constructor: static values => new Thing(values: values));
        }

        // MC0101 to MC0106, and MC0108. Each mark is on the token where the report starts.
        public static class Warnings
        {
            public static Thing ValueRead() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Done.Of(value: construct.Construct(constructor: static values => new Thing(values: values))./* at: MC0101 "the call to Construct" */ Value));

            public static Thing ValueReadFromAdvance() =>
                Staged.Create(
                    continuation: static (output, stage) =>
                        Done.Of(
                            value: stage.Advance(
                                    input: 1,
                                    continuation: static (second, construct) => construct.Construct(constructor: static values => new Thing(values: values)))
                                ./* at: MC0101 "the call to Advance" */ Value));

            public static Thing ValueReadByAConditionalAccess() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Thing? thing = construct.Construct(constructor: static values => new Thing(values: values))?./* at: MC0101 */ Value;

                        return Done.Of(value: thing!);
                    });

            public static Thing ValueReadFromAnAssignedVariable() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> next;
                        next = construct;
                        _ = next.Construct(constructor: static values => new Thing(values: values))./* at: MC0101 */ Value;

                        return Done.Of(value: new Thing(values: new Values()));
                    });

            public static Thing ResultNotUsed() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        if (Helpers.Flag)
                        {
                            construct./* at: MC0102 */ Construct(constructor: static values => new Thing(values: values));
                        }
                        else
                        {
                            _ = construct./* at: MC0102 */ Construct(constructor: static values => new Thing(values: values));
                        }

                        return Done.Of(value: new Thing(values: new Values()));
                    });

            public static Thing SelectNotUsed() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        construct./* at: MC0102 "the call to Select" */ Select(selector: static values => values);

                        return construct./* at: MC0108 "The call to Construct" */ Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing HandleUsedAgainAfterBranches() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructed<Thing> made;

                        if (Helpers.Flag)
                        {
                            made = construct.Construct(constructor: static values => new Thing(values: values));
                        }
                        else
                        {
                            made = construct.Construct(constructor: static values => new Thing(values: values));
                        }

                        Constructed<Thing> again = construct./* at: MC0108 */ Construct(constructor: static values => new Thing(values: values));

                        return Helpers.Flag ? made : again;
                    });

            public static Thing HandleUsedAgainInACatch() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        try
                        {
                            return construct.Construct(constructor: static values => new Thing(values: values));
                        }
                        catch (InvalidOperationException)
                        {
                            return construct.Construct(constructor: static values => new Thing(values: values));
                        }
                    });

            public static Thing ValueReadFromACoalescingOnTheHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Done.Of(value: (construct ?? Constructor.From(values: new Values())).Construct(constructor: static values => new Thing(values: values))./* at: MC0101 "the call to Construct" */ Value));

            public static Thing ResultOfACoalescingOnTheHandleNotUsed() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        (construct ?? Constructor.From(values: new Values()))./* at: MC0102 */ Construct(constructor: static values => new Thing(values: values));

                        return Done.Of(value: new Thing(values: new Values()));
                    });

            public static Thing CoalescingOnTheHandleDropsTheValues() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        ((Helpers.Flag ? construct : construct.Select(selector: static values => values)) ?? Constructor.From(values: new Values()))
                            .Construct(constructor: static /* at: MC0105 "given to Construct" */ _ => new Thing(values: new Values())));

            public static Thing NullOnOnePath() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Helpers.Flag
                            ? construct.Construct(constructor: static values => new Thing(values: values))
                            : /* at: MC0103 "its handle construct" */ null!);

            public static Thing OnlyDefault() =>
                Base.Create<Thing>(continuation: static (output, /* at: MC0106 */ _) => /* at: MC0103 */ default!);

            public static Thing NullInATransaction() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructed<Thing> made =
                            Transaction.Run(f: () => Helpers.Flag ? construct.Construct(constructor: static values => new Thing(values: values)) : /* at: MC0103 */ null!);

                        return made;
                    });

            public static Thing NullInAnInnerContinuation() =>
                Staged.Create(
                    continuation: static (output, stage) =>
                        stage.Advance(
                            input: 1,
                            continuation: static (second, construct) =>
                                Helpers.Flag
                                    ? construct.Construct(constructor: static values => new Thing(values: values))
                                    : /* at: MC0103 "its handle construct" */ null!));

            public static Thing ForeignOnOnePath() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Helpers.Flag
                            ? construct.Construct(constructor: static values => new Thing(values: values))
                            : /* at: MC0104 "its handle construct" */ Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing));

            public static Thing ForeignInACatch() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        try
                        {
                            return construct.Construct(constructor: static values => new Thing(values: values));
                        }
                        catch (InvalidOperationException)
                        {
                            return /* at: MC0104 */ Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);
                        }
                    });

            public static Thing ForeignThroughVariables() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Thing> other = Constructor.From(values: new Thing(values: new Values()));
                        Constructed<Thing> made = other.Select(selector: static thing => thing).Construct(constructor: static thing => thing);

                        return Helpers.Flag ? construct.Construct(constructor: static values => new Thing(values: values)) : /* at: MC0104 */ made;
                    });

            public static Thing ForeignInATransaction() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Transaction.Run(
                            f: () => Helpers.Flag
                                ? construct.Construct(constructor: static values => new Thing(values: values))
                                : /* at: MC0104 */ Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing)));

            public static Thing ForeignByAConditionalAssignment() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructed<Thing> made;
                        made = Helpers.Flag
                            ? Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing)
                            : construct.Construct(constructor: static values => new Thing(values: values));

                        return /* at: MC0104 */ made;
                    });

            public static Thing ForeignByACoalescingAssignment() =>
                Base.Create(
                    continuation: static (output, /* at: MC0106 */ construct) =>
                    {
                        Constructor<Thing>? other = null;
                        other ??= Constructor.From(values: new Thing(values: new Values()));

                        return /* at: MC0104 */ other.Construct(constructor: static thing => thing);
                    });

            public static Thing ForeignFromALambdaInAVariable() =>
                Base.Create(
                    continuation: static (output, /* at: MC0106 */ construct) =>
                    {
                        Func<Constructed<Thing>> make = () => /* at: MC0104 */ Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);

                        return make();
                    });

            public static Thing ForeignFromALocalFunction() =>
                Base.Create(
                    continuation: static (output, /* at: MC0106 */ construct) =>
                    {
                        return Inner();

                        Constructed<Thing> Inner() => /* at: MC0104 */ Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);
                    });

            public static Thing MethodGroupOfALocalFunction() =>
                Base.Create(
                    continuation: static (output, /* at: MC0106 */ construct) =>
                    {
                        return Helpers.Now(f: Inner);

                        Constructed<Thing> Inner() => /* at: MC0104 */ Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);
                    });

            public static Thing NullFromALocalFunction() =>
                Base.Create(
                    continuation: static (output, /* at: MC0106 */ construct) =>
                    {
                        return Inner();

                        Constructed<Thing> Inner() => /* at: MC0103 */ null!;
                    });

            public static Thing ConstructDropsTheValues() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        construct.Construct(constructor: static /* at: MC0105 "given to Construct does not read its parameter _" */ _ => new Thing(values: new Values())));

            public static Thing SelectDropsTheValues() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        construct.Select(selector: static /* at: MC0105 "given to Select" */ first => new Values())
                            .Construct(constructor: static /* at: MC0105 "given to Construct" */ second => new Thing(values: new Values())));

            public static Thing HandleNotUsed() =>
                Base.Create(continuation: static (output, /* at: MC0106 "does not use its handle _" */ _) => Done.Of(value: new Thing(values: new Values())));

            public static Thing NamedLocalFunction()
            {
                return Base.Create<Thing>(continuation: Build);

                static Constructed<Thing> Build(string output, Constructor<Values> /* at: MC0106 */ next) =>
                    /* at: MC0104 */ Constructor.From(values: new Thing(values: new Values())).Construct(constructor: static thing => thing);
            }

            public static Thing NamedMethod() => Base.Create<Thing>(continuation: Build);

            private static Constructed<Thing> Build(string output, Constructor<Values> /* at: MC0106 */ next) => /* at: MC0103 */ null!;
        }

        // MC0107. The text of each mark tells where the handle goes.
        public static class Leaves
        {
            public static Thing GivenToAMethod() =>
                Base.Create(continuation: static (output, construct) => Helpers.Finish(handle: /* at: MC0107 "is given to Finish" */ construct));

            public static Thing GivenToAConstructor() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Holder holder = new(handle: /* at: MC0107 "is given to the constructor of Holder" */ construct);

                        return holder.Handle.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing StoredInAField() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Helpers.Kept = /* at: MC0107 "is stored in Helpers.Kept" */ construct;

                        return Helpers.Kept.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing ReplacedOnOnePath() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> next = /* at: MC0107 "is stored in next" */ construct;

                        if (Helpers.Flag)
                        {
                            next = Constructor.From(values: new Values());
                        }

                        return /* at: MC0104 */ next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing ConditionalWithADifferentHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> next;
                        next = Helpers.Flag ? /* at: MC0107 "is stored in next" */ construct : Constructor.From(values: new Values());

                        return /* at: MC0104 */ next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing SwitchWithADifferentHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> next = output.Length switch
                        {
                            0 => /* at: MC0107 "is stored in next" */ construct,
                            _ => Constructor.From(values: new Values())
                        };

                        return /* at: MC0104 */ next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing CoalescingWithAField() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values>? cached = Helpers.Kept;
                        Constructor<Values> next = cached ?? /* at: MC0107 "is stored in next" */ construct;

                        return next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing CoalescingAssignmentWithADifferentHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values>? next = Constructor.From(values: new Values());
                        next ??= /* at: MC0107 "is stored in next" */ construct;

                        return /* at: MC0104 */ next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing CoalescingOnTheHandleGivenToAMethod() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Helpers.Finish(handle: /* at: MC0107 "is given to Finish" */ construct ?? Constructor.From(values: new Values())));

            public static Thing CoalescingOnTheHandleStoredInAField() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Helpers.Kept =
                            (Helpers.Flag
                                ? /* at: MC0107 "is stored in Helpers.Kept" */ construct
                                : /* at: MC0107 "is stored in Helpers.Kept" */ construct.Select(selector: static values => values))
                            ?? Constructor.From(values: new Values());

                        return construct.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing LeftSideThatCanBeADifferentHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> next = (Helpers.Kept ?? /* at: MC0107 "is stored in next" */ construct) ?? Constructor.From(values: new Values());

                        return /* at: MC0104 */ next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing LeftSideThatCanBeNull() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructor<Values> next = (Helpers.Flag ? /* at: MC0107 "is stored in next" */ construct : null) ?? Constructor.From(values: new Values());

                        return /* at: MC0104 */ next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing CoalescingAsTheInstanceWithAFieldOnTheLeft() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        (Helpers.Kept ?? /* at: MC0107 "is used in an expression" */ construct).Construct(constructor: static values => new Thing(values: values)));

            public static Thing ConditionalAsTheInstanceWithADifferentHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        /* at: MC0104 */ (Helpers.Flag ? /* at: MC0107 "is used in an expression" */ construct : Constructor.From(values: new Values())).Construct(constructor: static values => new Thing(values: values)));

            public static Thing SwitchAsTheInstanceWithADifferentHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        /* at: MC0104 */ (output.Length switch { 0 => /* at: MC0107 "is used in an expression" */ construct, _ => Constructor.From(values: new Values()) }).Construct(constructor: static values => new Thing(values: values)));

            public static Thing CoalescingAsTheInstanceWithADifferentHandle() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        /* at: MC0104 */ (Constructor.From(values: new Values()) ?? /* at: MC0107 "is used in an expression" */ construct).Construct(constructor: static values => new Thing(values: values)));

            public static Thing ConditionalArgument() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Helpers.Finish(
                            handle: Helpers.Flag
                                ? /* at: MC0107 "is given to Finish" */ construct
                                : /* at: MC0107 "is given to Finish" */ construct));

            public static Thing InATuple() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        (Constructor<Values> next, int count) = (/* at: MC0107 "is put in a tuple" */ construct, 1);

                        return next.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing ReturnedFromALambda() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Func<Constructor<Values>> get = () => /* at: MC0107 "is returned from a lambda" */ construct;

                        return get().Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing ReturnedFromALocalFunction() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        return Get().Construct(constructor: static values => new Thing(values: values));

                        Constructor<Values> Get() => /* at: MC0107 "is returned from the local function Get" */ construct;
                    });

            public static Thing InALambdaThatCanRunLater() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Helpers.Later(f: () => /* at: MC0107 "is in a lambda that is given to Later, which can call it after the continuation returns" */ construct.Construct(constructor: static values => new Thing(values: values))));

            public static Thing InALambdaInAVariable() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Func<Constructed<Thing>> later = () => /* at: MC0107 "is in a lambda that is not an argument" */ construct.Construct(constructor: static values => new Thing(values: values));

                        return later();
                    });

            public static Thing InALocalFunctionThatCanRunLater() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructed<Thing> Make() => /* at: MC0107 "is in the local function Make, which Later gets" */ construct.Construct(constructor: static values => new Thing(values: values));

                        return Helpers.Later(f: Make);
                    });

            public static Thing InALocalFunctionInAVariable() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Constructed<Thing> Make() => /* at: MC0107 "is in the local function Make, which is used as a value that is not an argument" */ construct.Construct(constructor: static values => new Thing(values: values));

                        Func<Constructed<Thing>> kept = Make;

                        return kept();
                    });

            public static Thing MethodGroupThatCanRunLater() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        Helpers.MakeLater(make: /* at: MC0107 "is in the method group Construct, which MakeLater gets" */ construct.Construct<Thing>));

            public static Thing MethodGroupInAVariable() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        Func<Func<Values, Thing>, Constructed<Thing>> make = /* at: MC0107 "is in the method group Construct, which is used as a value that is not an argument" */ construct.Construct<Thing>;

                        return make(static values => new Thing(values: values));
                    });

            public static Thing Pattern() =>
                Base.Create(
                    continuation: static (output, construct) =>
                        construct switch { var h => Helpers.Finish(handle: /* at: MC0107 "is given to Finish" */ h) });

            public static Thing NegatedPattern() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        if (construct is not { } h)
                        {
                            throw new InvalidOperationException();
                        }

                        return Helpers.Finish(handle: /* at: MC0107 "is given to Finish" */ h);
                    });

            public static Thing NewValueOfTheParameter() =>
                Base.Create(
                    continuation: static (output, construct) =>
                    {
                        /* at: MC0107 "gets a new value in an assignment" */ construct = construct.Select(selector: static values => values);

                        return construct.Construct(constructor: static values => new Thing(values: values));
                    });

            public static Thing NamedMethod() => Base.Create<Thing>(continuation: Build);

            private static Constructed<Thing> Build(string output, Constructor<Values> construct)
            {
                return Get().Construct(constructor: static values => new Thing(values: values));

                Constructor<Values> Get()
                {
                    return /* at: MC0107 "is returned from the local function Get" */ construct;
                }
            }
        }
        """;
}
