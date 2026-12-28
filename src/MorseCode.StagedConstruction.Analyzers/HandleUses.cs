using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace MorseCode.StagedConstruction.Analyzers;

/// <summary>
///     Finds each call on one handle that is certainly not the first use of it.
/// </summary>
/// <remarks>
///     <para>
///         A call is certain to be a later use when each path to it has an earlier
///         use. The search is an analysis over the control flow graph of the
///         compiler. At the start of a block, the handle is used when it is used at
///         the end of each block that comes before. A handler of an exception can
///         run after each operation of its try region, and also before the first
///         one. Thus, a use in that region is not certain there.
///     </para>
///     <para>
///         The analyzer reports only what it can prove. Thus, a use in a lambda, a
///         local function, or a finally block does not count for the code after it.
///         A lambda can run only after the code makes it. Thus, the parameter is
///         used in the lambda when it is used where the code makes the lambda.
///     </para>
///     <para>
///         A handle and a <c>Constructed</c> are never null. Thus, the analysis
///         does not follow a branch that the code takes only when one is null.
///     </para>
///     <para>
///         The handle is the parameter of the continuation or the result of one
///         <c>Select</c>. When that <c>Select</c> runs again, its result is a new
///         handle, and no code used it.
///     </para>
/// </remarks>
internal sealed class HandleUses
{
    private readonly IOperation continuation;
    private readonly IInvocationOperation? origin;
    private readonly ILookup<IOperation?, IInvocationOperation> uses;
    private readonly Func<IOperation, PlacedGraph?> graphOf;
    private readonly Func<ITypeSymbol?, bool> isNeverNull;
    private readonly CancellationToken cancellationToken;

    // The analysis of each function that the search came to.
    private readonly Dictionary<IOperation, FunctionUses?> functions = [];

    /// <summary>
    ///     Initializes a new instance of the <see cref="HandleUses" /> class.
    /// </summary>
    /// <param name="continuation">The function of the continuation.</param>
    /// <param name="origin">The <c>Select</c> that gives the handle, or null for the parameter.</param>
    /// <param name="uses">The calls on the handle.</param>
    /// <param name="graphOf">Gives the control flow graph of a function, or null if there is none.</param>
    /// <param name="isNeverNull">Gives true for a type whose values are never null.</param>
    /// <param name="cancellationToken">Stops the search when the compiler cancels the analysis.</param>
    public HandleUses(
        IOperation continuation,
        IInvocationOperation? origin,
        IEnumerable<IInvocationOperation> uses,
        Func<IOperation, PlacedGraph?> graphOf,
        Func<ITypeSymbol?, bool> isNeverNull,
        CancellationToken cancellationToken)
    {
        this.continuation = continuation;
        this.origin = origin;
        this.uses = uses.ToLookup(keySelector: OperationTree.Owner);
        this.graphOf = graphOf;
        this.isNeverNull = isNeverNull;
        this.cancellationToken = cancellationToken;
    }

    /// <summary>
    ///     Gives each call that is certainly not the first use of the handle.
    /// </summary>
    /// <returns>The calls.</returns>
    public IEnumerable<IInvocationOperation> Later() =>
        from inFunction in this.uses
        where inFunction.Key is not null
        let function = this.Function(function: inFunction.Key)
        where function is not null
        from use in inFunction
        where function.IsUsedAt(syntax: use.Syntax)
        select use;

    // The result of a Select can be a different one each time that a function runs. Thus, the analysis reads only
    // the function that has the Select.
    private FunctionUses? Function(IOperation function)
    {
        if (this.functions.TryGetValue(key: function, value: out FunctionUses? known))
        {
            return known;
        }

        FunctionUses? found =
            (this.origin is null || ReferenceEquals(objA: OperationTree.Owner(operation: this.origin), objB: function))
            && this.graphOf(arg: function) is { } graph
                ? FunctionUses.From(
                    graph: graph,
                    isUsedAtStart: this.IsUsedAtStart(function: function),
                    uses: [.. this.uses[key: function].Select(selector: static use => use.Syntax)],
                    origin: this.origin?.Syntax,
                    isNeverNull: this.isNeverNull,
                    cancellationToken: this.cancellationToken)
                : null;

        this.functions.Add(key: function, value: found);

        return found;
    }

    private bool IsUsedAtStart(IOperation function) =>
        this.origin is null
        && function is IAnonymousFunctionOperation
        && !ReferenceEquals(objA: function, objB: this.continuation)
        && OperationTree.Owner(operation: function) is { } owner
        && this.Function(function: owner)?.IsUsedAt(syntax: function.Syntax) == true;

    // The uses of the handle in one function.
    private sealed class FunctionUses
    {
        private readonly PlacedGraph graph;
        private readonly (int Position, bool IsUsed)[]?[] changes;
        private readonly bool?[] atEntry;

        private FunctionUses(
            PlacedGraph graph,
            (int Position, bool IsUsed)[]?[] changes,
            bool?[] atEntry)
        {
            this.graph = graph;
            this.changes = changes;
            this.atEntry = atEntry;
        }

        // Null if the graph does not have one of the calls at exactly one place.
        public static FunctionUses? From(
            PlacedGraph graph,
            bool isUsedAtStart,
            IReadOnlyCollection<SyntaxNode> uses,
            SyntaxNode? origin,
            Func<ITypeSymbol?, bool> isNeverNull,
            CancellationToken cancellationToken)
        {
            // A new result of the Select is not used. The Select comes before each call on its result.
            (int Block, int Position, bool IsUsed)[] needed =
            [
                .. from syntax in origin is null ? uses : uses.Append(element: origin)
                let place = graph.PlaceOf(syntax: syntax)
                where place is not null
                select (place.Value.Block, place.Value.Position, !ReferenceEquals(objA: syntax, objB: origin))
            ];

            if (needed.Length != uses.Count + (origin is null ? 0 : 1))
            {
                return null;
            }

            (int Position, bool IsUsed)[]?[] changes = new (int Position, bool IsUsed)[]?[graph.Graph.Blocks.Length];

            foreach (IGrouping<int, (int Block, int Position, bool IsUsed)> inBlock in
                     needed.GroupBy(keySelector: static change => change.Block))
            {
                changes[inBlock.Key] =
                [
                    .. inBlock.OrderBy(keySelector: static change => change.Position)
                        .Select(selector: static change => (change.Position, change.IsUsed))
                ];
            }

            return new FunctionUses(
                graph: graph,
                changes: changes,
                atEntry: AtEntry(
                    graph: graph.Graph,
                    isUsedAtStart: isUsedAtStart,
                    changes: changes,
                    isNeverNull: isNeverNull,
                    cancellationToken: cancellationToken));
        }

        // False also for code that cannot run.
        public bool IsUsedAt(SyntaxNode syntax)
        {
            if (this.graph.PlaceOf(syntax: syntax) is not (var block, var position)
                || this.atEntry[block] is not { } isUsed)
            {
                return false;
            }

            return this.changes[block] is { } inBlock
                ? inBlock.TakeWhile(predicate: change => change.Position < position)
                    .Aggregate(seed: isUsed, func: static (_, change) => change.IsUsed)
                : isUsed;
        }

        // Gives, for each block, if the handle is used at its start on each path that comes to it. Null is a block that
        // no path came to. The analysis repeats until no value changes. A value goes only from null to true and to
        // false, thus the analysis ends. The paths to a block do not change, thus the analysis finds them one time.
        private static bool?[] AtEntry(
            ControlFlowGraph graph,
            bool isUsedAtStart,
            IReadOnlyList<(int Position, bool IsUsed)[]?> changes,
            Func<ITypeSymbol?, bool> isNeverNull,
            CancellationToken cancellationToken)
        {
            (int Block, int[] Before, ControlFlowRegion[] Regions)[] paths =
            [
                .. graph.Blocks.Skip(count: 1)
                    .Select(
                        selector: block =>
                        (
                            block.Ordinal,
                            block.Predecessors.Where(
                                    predicate: branch =>
                                        FlowGraph.IsTaken(branch: branch)
                                        && !FlowGraph.NeedsNull(branch: branch, isType: isNeverNull))
                                .Select(selector: static branch => branch.Source.Ordinal)
                                .ToArray(),
                            FlowGraph.Protected(block: block).ToArray()))
            ];

            bool?[] entry = new bool?[graph.Blocks.Length];
            entry[0] = isUsedAtStart;
            bool changed = true;

            while (changed)
            {
                cancellationToken.ThrowIfCancellationRequested();
                changed = false;

                foreach ((int block, int[] before, ControlFlowRegion[] regions) in paths)
                {
                    bool? found =
                        regions.SelectMany(
                                selector: static region =>
                                    Enumerable.Range(
                                        start: region.FirstBlockOrdinal,
                                        count: region.LastBlockOrdinal - region.FirstBlockOrdinal + 1))
                            .Select(selector: InAllOf)
                            .Concat(second: before.Select(selector: AtExit))
                            .Aggregate<bool?, bool?>(seed: null, func: Join);

                    if (found != entry[block])
                    {
                        entry[block] = found;
                        changed = true;
                    }
                }
            }

            return entry;

            // The handle is used where two paths join when it is used on each of them. Null is no path.
            static bool? Join(bool? first, bool? second) =>
                first is not { } one ? second : second is not { } other ? first : one && other;

            bool? AtExit(int block) =>
                entry[block] is not null && changes[index: block] is { } inBlock
                    ? inBlock[inBlock.Length - 1].IsUsed
                    : entry[block];

            // True if the handle is used at the start of the block and after each operation in it. A new handle is not
            // used.
            bool? InAllOf(int block) =>
                entry[block] is true && changes[index: block] is { } inBlock
                    ? inBlock.All(predicate: static change => change.IsUsed)
                    : entry[block];
        }
    }
}
