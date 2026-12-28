using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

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

        return IsFor(branch: branch, condition: condition);
    }

    /// <summary>
    ///     Gives true if the code takes a branch only when a value is null, and the
    ///     value has one of the types.
    /// </summary>
    /// <param name="branch">The branch.</param>
    /// <param name="isType">Gives true for one of the types.</param>
    /// <returns>True for a branch that needs a null.</returns>
    public static bool NeedsNull(ControlFlowBranch branch, Func<ITypeSymbol?, bool> isType) =>
        branch.Source is { ConditionKind: not ControlFlowConditionKind.None, BranchValue: { } value }
        && NullTest(condition: value, isType: isType) is { } isTrueForNull
        && IsFor(branch: branch, condition: isTrueForNull);

    // True if the code takes the branch when the condition of its source has the value.
    private static bool IsFor(ControlFlowBranch branch, bool condition)
    {
        bool isForTrue =
            branch.IsConditionalSuccessor == (branch.Source.ConditionKind == ControlFlowConditionKind.WhenTrue);

        return isForTrue == condition;
    }

    // The result of the condition when the value that it tests is null. Null for a different condition, and for a value
    // of a different type.
    private static bool? NullTest(IOperation condition, Func<ITypeSymbol?, bool> isType) =>
        OperationTree.Unwrap(operation: condition) switch
        {
            IIsNullOperation test when HasType(value: test.Operand, isType: isType) => true,
            IIsPatternOperation test when HasType(value: test.Value, isType: isType) =>
                NullMatch(pattern: test.Pattern),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } test
                when (IsNull(value: test.LeftOperand) && HasType(value: test.RightOperand, isType: isType))
                     || (IsNull(value: test.RightOperand) && HasType(value: test.LeftOperand, isType: isType)) =>
                test.OperatorKind == BinaryOperatorKind.Equals,
            IUnaryOperation { OperatorKind: UnaryOperatorKind.Not } not =>
                !NullTest(condition: not.Operand, isType: isType),
            _ => null
        };

    private static bool HasType(IOperation value, Func<ITypeSymbol?, bool> isType) =>
        isType(arg: OperationTree.Unwrap(operation: value)?.Type);

    // The answer of a pattern for null. An empty property pattern matches each value that is not null.
    private static bool? NullMatch(IOperation pattern) =>
        pattern switch
        {
            IConstantPatternOperation constant when IsNull(value: constant.Value) => true,
            INegatedPatternOperation negated => !NullMatch(pattern: negated.Pattern),
            IRecursivePatternOperation { DeconstructionSubpatterns.Length: 0, PropertySubpatterns.Length: 0 } => false,
            _ => null
        };

    private static bool IsNull(IOperation value) =>
        OperationTree.Unwrap(operation: value)?.ConstantValue is { HasValue: true, Value: null };
}
