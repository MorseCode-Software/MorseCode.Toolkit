using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;

namespace MorseCode.StagedConstruction.Analyzers;

/// <summary>
///     Reads the control flow graph that the compiler makes for a function.
/// </summary>
internal static class FlowGraph
{
    /// <summary>
    ///     Gives the operations of a block that have no parent: its statements and
    ///     the value of its branch.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <returns>The operations, in the order that they run.</returns>
    public static IEnumerable<IOperation> Roots(BasicBlock block) =>
        block.BranchValue is { } value ? block.Operations.Append(element: value) : block.Operations;

    /// <summary>
    ///     Gives each operation of a tree before the operation that uses it. A
    ///     lambda has no operations in the graph that holds it, because it has a
    ///     graph of its own.
    /// </summary>
    /// <param name="root">The operation at the top of the tree.</param>
    /// <returns>The operations, in the order that they run.</returns>
    public static IEnumerable<IOperation> InOrder(IOperation root) =>
        root.ChildOperations.SelectMany(selector: InOrder).Append(element: root);

    /// <summary>
    ///     Gives the try region that a catch, a filter, or a finally region
    ///     follows, if the block starts one. An exception can occur at each
    ///     operation in the try region, thus the handler can run after each of
    ///     them. A catch after a filter runs only when the filter gives true. Thus,
    ///     it follows the filter, and the filter follows the try region.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <returns>The try regions.</returns>
    public static IEnumerable<ControlFlowRegion> Protected(BasicBlock block)
    {
        for (ControlFlowRegion? region = block.EnclosingRegion;
             region is not null && region.FirstBlockOrdinal == block.Ordinal;
             region = region.EnclosingRegion)
        {
            if (region.Kind is not (ControlFlowRegionKind.Catch
                or ControlFlowRegionKind.Filter
                or ControlFlowRegionKind.Finally))
            {
                continue;
            }

            ControlFlowRegion? owner = region.EnclosingRegion;

            if (owner is { Kind: ControlFlowRegionKind.FilterAndHandler })
            {
                if (region.Kind == ControlFlowRegionKind.Catch)
                {
                    continue;
                }

                owner = owner.EnclosingRegion;
            }

            if (owner is { Kind: ControlFlowRegionKind.TryAndCatch or ControlFlowRegionKind.TryAndFinally })
            {
                yield return owner.NestedRegions[0];
            }
        }
    }

    /// <summary>
    ///     Gives true if a branch can occur. Its source must run, and a constant
    ///     condition must not prevent it. The graph keeps the exit of <c>while
    ///     (true)</c> as a branch, but the code leaves that loop only at a break.
    /// </summary>
    /// <param name="branch">The branch.</param>
    /// <returns>True for a branch that can occur.</returns>
    public static bool IsTaken(ControlFlowBranch branch)
    {
        BasicBlock source = branch.Source;

        if (!source.IsReachable)
        {
            return false;
        }

        if (source.ConditionKind == ControlFlowConditionKind.None
            || source.BranchValue?.ConstantValue is not { HasValue: true, Value: bool condition })
        {
            return true;
        }

        bool isConditionalTaken = condition == (source.ConditionKind == ControlFlowConditionKind.WhenTrue);

        return branch.IsConditionalSuccessor == isConditionalTaken;
    }
}
