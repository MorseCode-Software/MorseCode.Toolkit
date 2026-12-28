using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;

namespace MorseCode.StagedConstruction.Analyzers;

/// <summary>
///     The control flow graph of one function, with the places of the calls and
///     the lambdas in it.
/// </summary>
/// <param name="graph">The graph.</param>
/// <param name="places">Each place of a call or a lambda, by its syntax.</param>
internal sealed class PlacedGraph(
    in ControlFlowGraph graph,
    in IReadOnlyDictionary<SyntaxNode, List<(int Block, int Position)>> places)
{
    private readonly IReadOnlyDictionary<SyntaxNode, List<(int Block, int Position)>> places = places;

    /// <summary>
    ///     Gets the graph.
    /// </summary>
    public ControlFlowGraph Graph { get; } = graph;

    /// <summary>
    ///     Gives the place of a call or a lambda: its block, and its position in
    ///     the order that the operations of the block run.
    /// </summary>
    /// <param name="syntax">The syntax of the call or the lambda.</param>
    /// <returns>The place, or null if the graph does not have exactly one.</returns>
    public (int Block, int Position)? PlaceOf(SyntaxNode syntax) =>
        this.places.TryGetValue(key: syntax, value: out List<(int Block, int Position)>? found) && found.Count == 1
            ? found[index: 0]
            : null;
}
