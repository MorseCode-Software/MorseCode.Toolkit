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

    // The position in the code where the parameter can hold a different value. See EndOfTheHandle.
    private readonly Lazy<int> endOfTheHandle;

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
        this.endOfTheHandle = new Lazy<int>(valueFactory: this.EndOfTheHandle);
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
    ///     are all the handle, a <c>??</c> whose left side gives only the handle,
    ///     a conditional or a switch expression that gives only the handle, or a
    ///     <c>Select</c> of one of these.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True for the handle.</returns>
    public bool IsHandle(IOperation? operation) => this.IsHandle(operation: operation, isHandleRead: this.IsHandleRead);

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
            IParameterReferenceOperation =>
                OperationTree.Write(reference: operation) is null && this.IsHandle(operation: operation),
            ILocalReferenceOperation local => LocalValues.IsRead(reference: local) && this.IsHandle(operation: local),
            _ => false
        };

    /// <summary>
    ///     Gives true if <paramref name="operation" /> names the parameter that
    ///     receives the handle, also where the parameter has a different value.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True for the parameter.</returns>
    public bool IsHandleParameter(IOperation operation) =>
        operation is IParameterReferenceOperation reference
        && SymbolEqualityComparer.Default.Equals(x: reference.Parameter, y: this.Handle);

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
    ///     <see cref="LocalValues" />. A <c>??</c> or a <c>??=</c> gives some
    ///     values only when the handle is null. The handle is never null, thus
    ///     these values are not in the result.
    /// </summary>
    /// <param name="read">A read of a local variable in the lambda.</param>
    /// <returns>
    ///     The values without conversions. None is a local variable. Empty if the
    ///     analyzer cannot know the value.
    /// </returns>
    public ImmutableArray<IOperation> ValuesOf(ILocalReferenceOperation read) =>
        this.values.Value.Of(read: read, cancellationToken: this.cancellationToken)
            .Values.RemoveAll(match: value => this.IsOnlyForNull(value: value, isHandleRead: this.IsHandleRead));

    /// <summary>
    ///     Gives each value that a conditional, a <c>??</c>, or a switch expression
    ///     can give. The right side of a <c>??</c> is not in the result when the
    ///     left side gives only the handle, because the handle is never null.
    /// </summary>
    /// <param name="choice">The operation.</param>
    /// <returns>The values. Empty for a different operation.</returns>
    public IEnumerable<IOperation> ChoiceValues(IOperation choice) =>
        choice is ICoalesceOperation coalescing
            ? this.IsHandle(operation: coalescing) ? [coalescing.Value] : [coalescing.Value, coalescing.WhenNull]
            : OperationTree.ChoiceValues(choice: choice);

    /// <summary>
    ///     Gives each call to <c>Construct</c>, <c>Select</c>, or <c>Advance</c> on
    ///     the handle that is certainly not the first use of it. See
    ///     <see cref="HandleUses" />. A <c>Select</c> gives a new handle, and a call
    ///     on that handle is not a use of the first one.
    /// </summary>
    /// <returns>The calls, in the order of the code.</returns>
    public IEnumerable<IInvocationOperation> LaterUses()
    {
        IInvocationOperation[] calls =
        [
            .. this.Operations.OfType<IInvocationOperation>()
                .Where(
                    predicate: call =>
                        (this.Symbols.IsConstruct(method: call.TargetMethod)
                         || this.Symbols.IsSelect(method: call.TargetMethod)
                         || this.Symbols.IsAdvance(method: call.TargetMethod))
                        && this.IsHandle(operation: call.Instance))
        ];

        // Most continuations have one call. Then the analyzer makes no graph.
        if (calls.Length < 2)
        {
            return [];
        }

        // The key is the operation that gives the handle, with the function itself for the parameter.
        return calls.Select(selector: call => (Call: call, Source: this.SourceOf(handle: call.Instance)))
            .Where(predicate: static use => use.Source is not null)
            .GroupBy(keySelector: static use => use.Source, elementSelector: static use => use.Call)
            .Where(predicate: static uses => uses.Skip(count: 1).Any())
            .SelectMany(
                selector: uses =>
                    new HandleUses(
                            continuation: this.Function,
                            origin: uses.Key as IInvocationOperation,
                            uses: uses,
                            graphOf: function =>
                                this.values.Value.GraphOf(
                                    function: function,
                                    cancellationToken: this.cancellationToken),
                            isNeverNull: type =>
                                this.Symbols.IsHandle(type: type) || this.Symbols.IsConstructed(type: type),
                            cancellationToken: this.cancellationToken)
                        .Later())
            .OrderBy(keySelector: static call => call.Syntax.Span.End);
    }

    /// <summary>
    ///     Gives true if <paramref name="function" /> is a continuation with a handle
    ///     of its own. The analyzer examines that lambda by itself.
    /// </summary>
    /// <param name="function">A lambda in the body of this continuation.</param>
    /// <returns>True for a continuation.</returns>
    public bool IsContinuation(IAnonymousFunctionOperation function) =>
        From(lambda: function, symbols: this.Symbols, graph: this.graph, cancellationToken: this.cancellationToken)
            is not null;

    // The operation that gives the handle: the Select, or the function of the continuation for the parameter. Null if
    // the operation can give more than one handle. No value of a local variable is a local variable, thus the search
    // ends.
    private IOperation? SourceOf(IOperation? handle) =>
        OperationTree.Unwrap(operation: handle) switch
        {
            IParameterReferenceOperation => this.Function,
            IInvocationOperation select => select,
            ILocalReferenceOperation read => this.SourceOfEach(handles: this.ValuesOf(read: read)),
            (ICoalesceOperation or IConditionalOperation or ISwitchExpressionOperation) and var choice =>
                this.SourceOfEach(handles: this.ChoiceValues(choice: choice)),
            _ => null
        };

    private IOperation? SourceOfEach(IEnumerable<IOperation> handles)
    {
        IOperation?[] sources =
        [
            .. handles.Where(predicate: static value => OperationTree.Unwrap(operation: value) is not IThrowOperation)
                .Select(selector: this.SourceOf)
                .Distinct()
        ];

        return sources.Length == 1 ? sources[0] : null;
    }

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

    // True if a ?? or a ??= gives the value only when an operand that is the handle is null. The handle is
    // never null, thus that value never gets to the result. The search goes up from the value through each
    // conditional, null coalescing, and switch expression that can give the value as its result.
    private bool IsOnlyForNull(IOperation value, Func<ILocalReferenceOperation, bool> isHandleRead) =>
        OperationTree.User(operation: value) switch
        {
            ICoalesceOperation choice
                when OperationTree.Same(first: choice.WhenNull, second: value)
                     && this.GivesOnlyTheHandle(operation: choice.Value, isHandleRead: isHandleRead) => true,
            ICoalesceOperation choice => this.IsOnlyForNull(value: choice, isHandleRead: isHandleRead),
            ICoalesceAssignmentOperation assignment =>
                OperationTree.Same(first: assignment.Value, second: value)
                && this.IsHandle(operation: assignment.Target, isHandleRead: isHandleRead),
            IConditionalOperation choice when !OperationTree.Same(first: choice.Condition, second: value) =>
                this.IsOnlyForNull(value: choice, isHandleRead: isHandleRead),
            ISwitchExpressionArmOperation { Parent: { } choice } arm
                when OperationTree.Same(first: arm.Value, second: value) => this.IsOnlyForNull(
                    value: choice,
                    isHandleRead: isHandleRead),
            _ => false
        };

    // The handle, with isHandleRead as the answer for a read of a local variable. A ?? whose left side gives
    // only the handle never gives its right side. Thus, that ?? is the handle, as a Select of the handle is.
    // A conditional and a switch expression are the handle when each of their values is. The search goes
    // down through the operation only, and not through the values of a local variable. Thus, it ends.
    private bool IsHandle(IOperation? operation, Func<ILocalReferenceOperation, bool> isHandleRead) =>
        this.Origin(operation: operation) switch
        {
            IParameterReferenceOperation parameter => this.HoldsTheHandle(parameter: parameter),
            ILocalReferenceOperation read => isHandleRead(arg: read),
            ICoalesceOperation choice => this.GivesOnlyTheHandle(operation: choice.Value, isHandleRead: isHandleRead),
            (IConditionalOperation or ISwitchExpressionOperation) and var choice =>
                OperationTree.ChoiceValues(choice: choice)
                    .All(predicate: value => this.GivesOnlyTheHandle(operation: value, isHandleRead: isHandleRead)),
            _ => false
        };

    // True if the operation is the handle, or if it is a throw, which gives no value.
    private bool GivesOnlyTheHandle(IOperation? operation, Func<ILocalReferenceOperation, bool> isHandleRead) =>
        OperationTree.Unwrap(operation: operation) is IThrowOperation
        || this.IsHandle(operation: operation, isHandleRead: isHandleRead);

    private bool IsHandleRead(ILocalReferenceOperation read) =>
        this.Symbols.IsHandle(type: read.Local.Type) && this.handleReads.Value.Contains(item: read);

    // The parameter is the handle until the code gives it a new value. After that, the analyzer does not know
    // its value. A lambda or a local function can run after any new value. Thus, the parameter in one is the
    // handle only when no code gives the parameter a new value.
    private bool HoldsTheHandle(IOperation parameter) =>
        this.IsHandleParameter(operation: parameter)
        && (this.endOfTheHandle.Value == int.MaxValue
            || (parameter.Syntax.SpanStart < this.endOfTheHandle.Value
                && ReferenceEquals(objA: OperationTree.Owner(operation: parameter), objB: this.Function)));

    // The end of the first operation that gives the parameter a new value, thus the right side of an
    // assignment comes before it. A loop can run such an operation before each read in the loop. Then the
    // start of the loop counts. With a goto, or with a write in a lambda or a local function, the order of the
    // code tells nothing. Then the result is the start of the code. It is int.MaxValue if no operation gives a
    // new value.
    private int EndOfTheHandle()
    {
        IOperation[] writes =
        [
            .. this.Operations.Where(predicate: this.IsHandleParameter)
                .Select(selector: OperationTree.Write)
                .OfType<IOperation>()
        ];

        if (writes.Length == 0)
        {
            return int.MaxValue;
        }

        bool isInOrder =
            writes.All(
                predicate: write => ReferenceEquals(
                    objA: OperationTree.Owner(operation: write),
                    objB: this.Function))
            && !this.Operations.OfType<IBranchOperation>()
                .Any(predicate: static branch => branch.BranchKind == BranchKind.GoTo);

        return isInOrder ? writes.Min(selector: this.StartOfTheNewValue) : 0;
    }

    private int StartOfTheNewValue(IOperation write)
    {
        // The call of a method gives the new value after the code gets the value of each argument.
        IOperation place = write is IArgumentOperation { Parent: { } call } ? call : write;
        int position = place.Syntax.Span.End;

        for (IOperation? parent = place.Parent;
             parent is not null && !ReferenceEquals(objA: parent, objB: this.Function);
             parent = parent.Parent)
        {
            if (parent is ILoopOperation)
            {
                position = parent.Syntax.SpanStart;
            }
        }

        return position;
    }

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
    // handle. A value that a ?? or a ??= gives only when the handle is null does not count. Only a variable
    // of a handle type can be the handle, thus no graph is made for other types. A value can be a Select of
    // a different read, or of the same read in a loop. The left side of a ?? can also be such a read, or a
    // conditional, a ??, or a switch expression whose results are such reads. Thus, the answers are a fixed
    // point for all of the reads together. The search starts with each read as the handle. Then it removes
    // each read that has a value that is not the handle. When it removes a read, it examines again each read
    // whose answer used the removed read. A read leaves the set one time at most. Thus, the search ends. The
    // answer for one read goes down into its values only, and not into the values of other reads. Thus, a
    // long sequence of writes does not use the stack.
    private HashSet<ILocalReferenceOperation> HandleReads()
    {
        ILocalReferenceOperation[] reads =
        [
            .. this.reads.Value.Where(predicate: variable => this.Symbols.IsHandle(type: variable.Key.Type))
                .SelectMany(selector: static variable => variable)
        ];

        HashSet<ILocalReferenceOperation> handle = [.. reads];
        Dictionary<ILocalReferenceOperation, ImmutableArray<IOperation>> known = [];
        Dictionary<ILocalReferenceOperation, List<ILocalReferenceOperation>> users = [];
        Stack<ILocalReferenceOperation> toExamine = new(collection: reads);

        // The search for values occurs in the order of the code, thus a search can use the kept result of an
        // earlier read. A read without values that the analyzer knows is not the handle.
        foreach (ILocalReferenceOperation read in reads)
        {
            LocalRead found = this.values.Value.Of(read: read, cancellationToken: this.cancellationToken);

            if (found is { IsComplete: true, Values.Length: > 0 })
            {
                known.Add(key: read, value: found.Values);
            }
        }

        while (toExamine.Count > 0)
        {
            ILocalReferenceOperation read = toExamine.Pop();

            if (!handle.Contains(item: read))
            {
                continue;
            }

            bool isHandle =
                known.TryGetValue(key: read, value: out ImmutableArray<IOperation> values)
                && values.All(
                    predicate: value => this.CountsAsHandle(value: value, read: read, handle: handle, users: users));

            if (isHandle)
            {
                continue;
            }

            handle.Remove(item: read);

            if (users.TryGetValue(key: read, value: out List<ILocalReferenceOperation>? list))
            {
                foreach (ILocalReferenceOperation user in list)
                {
                    toExamine.Push(item: user);
                }
            }
        }

        return handle;
    }

    // True if the value never gets to the read, or if it is the handle with the reads that are now in the
    // set. Each read in the set that the answer uses gets the read as a user.
    private bool CountsAsHandle(
        IOperation value,
        ILocalReferenceOperation read,
        ICollection<ILocalReferenceOperation> handle,
        IDictionary<ILocalReferenceOperation, List<ILocalReferenceOperation>> users)
    {
        return this.IsHandle(operation: value, isHandleRead: IsHandleNow)
               || this.IsOnlyForNull(value: value, isHandleRead: IsHandleNow);

        bool IsHandleNow(ILocalReferenceOperation source)
        {
            if (!handle.Contains(item: source))
            {
                return false;
            }

            if (!users.TryGetValue(key: source, value: out List<ILocalReferenceOperation>? list))
            {
                list = [];
                users.Add(key: source, value: list);
            }

            list.Add(item: read);

            return true;
        }
    }
}
