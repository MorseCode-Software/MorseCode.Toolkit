using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace MorseCode.StagedConstruction.Analyzers;

/// <summary>
///     One continuation: a function that becomes a <c>StageContinuation</c> and
///     whose second parameter is a handle. The function is a lambda, a local
///     function, or a method.
/// </summary>
internal sealed class Continuation
{
    private readonly Func<ControlFlowGraph> graph;
    private readonly CancellationToken cancellationToken;

    // Most continuations return the result of Construct directly and read no local variable. Thus, the
    // graph and its analysis occur only at the first read.
    private readonly Lazy<LocalValues> values;

    // The reads of each local variable. A write to a variable does not read it.
    private readonly Lazy<ILookup<ILocalSymbol, ILocalReferenceOperation>> reads;

    // The reads of local variables that are the handle. The search for them occurs one time, when a rule
    // first examines a read of a variable of a handle type.
    private readonly Lazy<HashSet<ILocalReferenceOperation>> handleReads;

    // The result of LostWrites for each variable that a rule examined.
    private readonly Dictionary<ILocalSymbol, HashSet<SyntaxNode>?> lostWrites =
        new(comparer: SymbolEqualityComparer.Default);

    private Continuation(
        IOperation function,
        IMethodSymbol symbol,
        IParameterSymbol handle,
        KnownSymbols symbols,
        Func<ControlFlowGraph> graph,
        CancellationToken cancellationToken)
    {
        ImmutableArray<IOperation> operations = function.Descendants().ToImmutableArray();

        this.Function = function;
        this.Handle = handle;
        this.Symbols = symbols;
        this.Operations = operations;
        this.graph = graph;
        this.cancellationToken = cancellationToken;

        this.values = new Lazy<LocalValues>(
            valueFactory: () => new LocalValues(
                continuation: symbol,
                syntax: function.Syntax,
                operations: operations,
                rootGraph: graph));

        this.reads = new Lazy<ILookup<ILocalSymbol, ILocalReferenceOperation>>(
            valueFactory: () =>
                operations.OfType<ILocalReferenceOperation>()
                    .Where(predicate: LocalValues.IsRead)
                    .ToLookup<ILocalReferenceOperation, ILocalSymbol>(
                        keySelector: static read => read.Local,
                        comparer: SymbolEqualityComparer.Default));

        this.handleReads = new Lazy<HashSet<ILocalReferenceOperation>>(valueFactory: this.HandleReads);
    }

    /// <summary>
    ///     Gets the function: the lambda, the local function, or the body of the
    ///     method.
    /// </summary>
    public IOperation Function { get; }

    /// <summary>
    ///     Gets the parameter that receives the handle.
    /// </summary>
    public IParameterSymbol Handle { get; }

    /// <summary>
    ///     Gets the types of the library.
    /// </summary>
    public KnownSymbols Symbols { get; }

    /// <summary>
    ///     Gets each operation in the body of the function, at each depth.
    /// </summary>
    public ImmutableArray<IOperation> Operations { get; }

    /// <summary>
    ///     Makes a continuation from <paramref name="lambda" />, if the lambda is one.
    /// </summary>
    /// <param name="lambda">The lambda.</param>
    /// <param name="symbols">The types of the library.</param>
    /// <param name="graph">
    ///     Gives the control flow graph of the method body or the initializer that
    ///     holds the lambda.
    /// </param>
    /// <param name="cancellationToken">Stops the analysis when the compiler cancels it.</param>
    /// <returns>
    ///     The continuation. Null if the lambda does not become a
    ///     <c>StageContinuation</c>, or if its second parameter is not a handle. A
    ///     stage can give a value of a different type to its continuation, and no
    ///     rule applies to that continuation.
    /// </returns>
    public static Continuation? From(
        IAnonymousFunctionOperation lambda,
        KnownSymbols symbols,
        Func<ControlFlowGraph> graph,
        CancellationToken cancellationToken)
    {
        if (lambda.Parent is not IDelegateCreationOperation creation
            || !symbols.IsContinuation(type: creation.Type)
            || lambda.Symbol.Parameters.Length != 2
            || !symbols.IsHandle(type: lambda.Symbol.Parameters[1].Type))
        {
            return null;
        }

        return new Continuation(
            function: lambda,
            symbol: lambda.Symbol,
            handle: lambda.Symbol.Parameters[1],
            symbols: symbols,
            graph: graph,
            cancellationToken: cancellationToken);
    }

    /// <summary>
    ///     Makes a continuation from a local function or a method that a method
    ///     group names, if its last parameter is a handle.
    /// </summary>
    /// <param name="function">The local function, or the body of the method.</param>
    /// <param name="symbol">The local function or the method, as the code declares it.</param>
    /// <param name="symbols">The types of the library.</param>
    /// <param name="graph">
    ///     Gives the control flow graph of the method body or the initializer that
    ///     holds the local function. For a method, gives the graph of its body.
    /// </param>
    /// <param name="cancellationToken">Stops the analysis when the compiler cancels it.</param>
    /// <returns>
    ///     The continuation, or null if the last parameter is not a handle. An
    ///     extension method has the handle as its third parameter, thus the test is
    ///     on the last one.
    /// </returns>
    public static Continuation? From(
        IOperation function,
        IMethodSymbol symbol,
        KnownSymbols symbols,
        Func<ControlFlowGraph> graph,
        CancellationToken cancellationToken) =>
        symbol.Parameters.LastOrDefault() is { } handle && symbols.IsHandle(type: handle.Type)
            ? new Continuation(
                function: function,
                symbol: symbol,
                handle: handle,
                symbols: symbols,
                graph: graph,
                cancellationToken: cancellationToken)
            : null;

    /// <summary>
    ///     Gives true if <paramref name="operation" /> is the handle of this
    ///     continuation: the parameter, a read of a local variable whose values
    ///     are all the handle, or a <c>Select</c> of one of these.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True for the handle.</returns>
    public bool IsHandle(IOperation? operation) =>
        this.Origin(operation: operation) switch
        {
            IParameterReferenceOperation parameter => this.IsHandleParameter(parameter: parameter),
            ILocalReferenceOperation read =>
                this.Symbols.IsHandle(type: read.Local.Type) && this.handleReads.Value.Contains(item: read),
            _ => false
        };

    /// <summary>
    ///     Gives true if <paramref name="operation" /> reads the parameter of the
    ///     handle or a local variable that holds it. A write to the variable does
    ///     not read it.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True for a read of the handle by its name.</returns>
    public bool IsHandleName(IOperation operation) =>
        operation switch
        {
            IParameterReferenceOperation => this.IsHandle(operation: operation),
            ILocalReferenceOperation local => LocalValues.IsRead(reference: local) && this.IsHandle(operation: local),
            _ => false
        };

    /// <summary>
    ///     Gives true if each read of <paramref name="local" /> that the write at
    ///     <paramref name="write" /> can get to is the handle. Then the rules follow
    ///     the handle that the write stores.
    /// </summary>
    /// <param name="local">A local variable that a write gives the handle.</param>
    /// <param name="write">The syntax of the declarator or of the assignment.</param>
    /// <returns>True if the handle stays the handle at each read.</returns>
    public bool KeepsTheHandle(ILocalSymbol local, SyntaxNode write) =>
        this.LostWrites(local: local) is { } lost && !lost.Contains(item: write);

    /// <summary>
    ///     Gives each value that <paramref name="read" /> can get. See
    ///     <see cref="LocalValues" />.
    /// </summary>
    /// <param name="read">A read of a local variable in the lambda.</param>
    /// <returns>
    ///     The values without conversions. None is a local variable. Empty if the
    ///     analyzer cannot know the value.
    /// </returns>
    public ImmutableArray<IOperation> ValuesOf(ILocalReferenceOperation read) =>
        this.values.Value.Of(read: read, cancellationToken: this.cancellationToken).Values;

    /// <summary>
    ///     Gives true if <paramref name="function" /> is a continuation with a handle
    ///     of its own. The analyzer examines that lambda by itself.
    /// </summary>
    /// <param name="function">A lambda in the body of this continuation.</param>
    /// <returns>True for a continuation.</returns>
    public bool IsContinuation(IAnonymousFunctionOperation function) =>
        From(lambda: function, symbols: this.Symbols, graph: this.graph, cancellationToken: this.cancellationToken)
            is not null;

    // The syntax of each write of the variable that can get to a read that is not the handle. Null if the
    // analyzer does not follow the variable at one of its reads. The analyzer keeps the result, because
    // the rules examine the same variable for each write that stores the handle in it. Without the kept
    // result, each write in a long sequence of writes to one variable finds the writes of each read again.
    private HashSet<SyntaxNode>? LostWrites(ILocalSymbol local)
    {
        if (this.lostWrites.TryGetValue(key: local, value: out HashSet<SyntaxNode>? known))
        {
            return known;
        }

        HashSet<SyntaxNode>? lost = [];

        foreach (ILocalReferenceOperation read in this.reads.Value[key: local])
        {
            if (this.values.Value.WritesTo(read: read, cancellationToken: this.cancellationToken) is not { } writes)
            {
                lost = null;

                break;
            }

            if (!this.IsHandle(operation: read))
            {
                lost.UnionWith(other: writes);
            }
        }

        this.lostWrites.Add(key: local, value: lost);

        return lost;
    }

    private bool IsHandleParameter(IParameterReferenceOperation parameter) =>
        SymbolEqualityComparer.Default.Equals(x: parameter.Parameter, y: this.Handle);

    // The operation that a sequence of Select calls starts at, without conversions. A Select of the handle
    // is the handle. Thus, the start of the sequence gives the answer for each Select in it.
    private IOperation? Origin(IOperation? operation)
    {
        IOperation? current = OperationTree.Unwrap(operation: operation);

        while (current is IInvocationOperation invocation && this.Symbols.IsSelect(method: invocation.TargetMethod))
        {
            current = OperationTree.Unwrap(operation: invocation.Instance);
        }

        return current;
    }

    // A read is the handle when the analyzer knows each value that can get to it, and each value is the
    // handle. Only a variable of a handle type can be the handle, thus no graph is made for other types.
    // A value can be a Select of a different read, or of the same read in a loop. Thus, the answers are a
    // fixed point for all of the reads together. The search starts with each read as the handle. Then it
    // removes each read that has a value that is not the handle, and each read that gets a value from a
    // removed read. A read leaves the set one time at most. Thus, the search ends, and its time increases
    // in proportion to the number of values. It does not call itself, thus a long sequence of writes does
    // not use the stack.
    private HashSet<ILocalReferenceOperation> HandleReads()
    {
        ILocalReferenceOperation[] reads =
        [
            .. this.reads.Value.Where(predicate: variable => this.Symbols.IsHandle(type: variable.Key.Type))
                .SelectMany(selector: static variable => variable)
        ];

        HashSet<ILocalReferenceOperation> handle = [.. reads];
        Dictionary<ILocalReferenceOperation, List<ILocalReferenceOperation>> users = [];
        Stack<ILocalReferenceOperation> notTheHandle = new();

        foreach (ILocalReferenceOperation read in reads)
        {
            LocalRead found = this.values.Value.Of(read: read, cancellationToken: this.cancellationToken);

            if (found is not { IsComplete: true, Values.Length: > 0 })
            {
                notTheHandle.Push(item: read);

                continue;
            }

            foreach (IOperation value in found.Values)
            {
                switch (this.Origin(operation: value))
                {
                    case IParameterReferenceOperation parameter when this.IsHandleParameter(parameter: parameter):
                        break;
                    case ILocalReferenceOperation source when handle.Contains(item: source):
                        if (!users.TryGetValue(key: source, value: out List<ILocalReferenceOperation>? list))
                        {
                            list = [];
                            users.Add(key: source, value: list);
                        }

                        list.Add(item: read);

                        break;
                    default:
                        notTheHandle.Push(item: read);

                        break;
                }
            }
        }

        while (notTheHandle.Count > 0)
        {
            ILocalReferenceOperation read = notTheHandle.Pop();

            if (handle.Remove(item: read)
                && users.TryGetValue(key: read, value: out List<ILocalReferenceOperation>? list))
            {
                foreach (ILocalReferenceOperation user in list)
                {
                    notTheHandle.Push(item: user);
                }
            }
        }

        return handle;
    }
}
