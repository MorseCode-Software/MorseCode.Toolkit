using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace MorseCode.StagedConstruction.Analyzers;

/// <summary>
///     Reads the tree of operations that the compiler makes for a method body.
/// </summary>
internal static class OperationTree
{
    /// <summary>
    ///     Gives <paramref name="operation" /> without the conversions around it.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation that the conversions hold, or null for null.</returns>
    public static IOperation? Unwrap(IOperation? operation)
    {
        IOperation? current = operation;

        while (current is IConversionOperation or IParenthesizedOperation)
        {
            current =
                current switch
                {
                    IConversionOperation conversion => conversion.Operand,
                    IParenthesizedOperation parenthesized => parenthesized.Operand,
                    _ => current
                };
        }

        return current;
    }

    /// <summary>
    ///     Gives the operation that uses <paramref name="operation" />, without the
    ///     conversions between the two.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The first parent that is not a conversion.</returns>
    public static IOperation? User(IOperation operation)
    {
        IOperation? parent = operation.Parent;

        while (parent is IConversionOperation or IParenthesizedOperation)
        {
            parent = parent.Parent;
        }

        return parent;
    }

    /// <summary>
    ///     Gives true if the two operations are the same without their conversions.
    /// </summary>
    /// <param name="first">The first operation.</param>
    /// <param name="second">The second operation.</param>
    /// <returns>True for one operation.</returns>
    public static bool Same(IOperation? first, IOperation? second) =>
        Unwrap(operation: first) is { } operation && ReferenceEquals(objA: operation, objB: Unwrap(operation: second));

    /// <summary>
    ///     Gives the operation that gives the variable or the parameter at
    ///     <paramref name="reference" /> a new value: an assignment, a
    ///     deconstruction, or an <c>out</c> or <c>ref</c> argument. A
    ///     <c>??=</c> is not one of these, because it reads its target first.
    /// </summary>
    /// <param name="reference">A reference to a local variable or a parameter.</param>
    /// <returns>The operation, or null if the reference only reads.</returns>
    public static IOperation? Write(IOperation reference)
    {
        IOperation child = reference;
        IOperation? parent = reference.Parent;

        // A deconstruction writes each variable in its tuple, and out var declares the variable it writes.
        while (parent is IParenthesizedOperation or IDeclarationExpressionOperation or ITupleOperation)
        {
            child = parent;
            parent = parent.Parent;
        }

        bool isWrite =
            parent switch
            {
                ISimpleAssignmentOperation assignment => ReferenceEquals(objA: assignment.Target, objB: child),
                IDeconstructionAssignmentOperation assignment => ReferenceEquals(objA: assignment.Target, objB: child),
                IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } => true,
                _ => false
            };

        return isWrite ? parent : null;
    }

    /// <summary>
    ///     Gives the lambda, the local function, or the body of a method that holds
    ///     <paramref name="operation" />.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The nearest function around the operation, or null.</returns>
    public static IOperation? Owner(IOperation operation)
    {
        IOperation? parent = operation.Parent;

        while (parent is not null
               and not IAnonymousFunctionOperation
               and not ILocalFunctionOperation
               and not IMethodBodyOperation)
        {
            parent = parent.Parent;
        }

        return parent;
    }

    /// <summary>
    ///     Gives each value that <paramref name="value" /> can be. A conditional has
    ///     two results, a null coalescing has two sides, and a switch expression has
    ///     its arms.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The values, without conversions.</returns>
    public static IEnumerable<IOperation> Leaves(IOperation? value) =>
        Unwrap(operation: value) switch
        {
            null => [],
            IConditionalOperation conditional =>
                Leaves(value: conditional.WhenTrue).Concat(second: Leaves(value: conditional.WhenFalse)),
            ICoalesceOperation coalesce =>
                Leaves(value: coalesce.Value).Concat(second: Leaves(value: coalesce.WhenNull)),
            ISwitchExpressionOperation choice =>
                choice.Arms.SelectMany(selector: static arm => Leaves(value: arm.Value)),
            var leaf => [leaf]
        };

    /// <summary>
    ///     Gives each value that a conditional or a switch expression can give. A
    ///     branch that a constant condition stops is not in the result.
    /// </summary>
    /// <param name="choice">The operation.</param>
    /// <returns>
    ///     The values, with their conversions. Empty if the operation is not a
    ///     conditional or a switch expression.
    /// </returns>
    public static IEnumerable<IOperation> ChoiceValues(IOperation? choice) =>
        choice switch
        {
            IConditionalOperation { WhenFalse: { } whenFalse } conditional =>
                conditional.Condition.ConstantValue.Value switch
                {
                    true => [conditional.WhenTrue],
                    false => [whenFalse],
                    _ => [conditional.WhenTrue, whenFalse]
                },
            ISwitchExpressionOperation expression => expression.Arms.Select(selector: static arm => arm.Value),
            _ => []
        };

    /// <summary>
    ///     Gives each variable that <paramref name="pattern" /> declares for all of
    ///     the value that it tests, with the pattern that declares the variable.
    /// </summary>
    /// <remarks>
    ///     Each side of an <c>and</c> tests the same value, and so does the pattern
    ///     in a <c>not</c>. The compiler permits a read of a variable in a
    ///     <c>not</c> only where the variable has the value. A variable of a nested
    ///     pattern gets a part of the value, thus it is not in the result.
    /// </remarks>
    /// <param name="pattern">The pattern at the top of a test.</param>
    /// <returns>The variables, with their patterns.</returns>
    public static IEnumerable<(ILocalSymbol Local, IPatternOperation Pattern)> TestedValueVariables(
        IPatternOperation pattern) =>
        pattern switch
        {
            IBinaryPatternOperation { OperatorKind: BinaryOperatorKind.And } both =>
                TestedValueVariables(pattern: both.LeftPattern)
                    .Concat(second: TestedValueVariables(pattern: both.RightPattern)),
            INegatedPatternOperation negated => TestedValueVariables(pattern: negated.Pattern),
            IDeclarationPatternOperation { DeclaredSymbol: ILocalSymbol local } => [(local, pattern)],
            IRecursivePatternOperation { DeclaredSymbol: ILocalSymbol local } => [(local, pattern)],
            IListPatternOperation { DeclaredSymbol: ILocalSymbol local } => [(local, pattern)],
            _ => []
        };

    /// <summary>
    ///     Gives true if the function returns a value on at least one path. A
    ///     function that only throws returns none.
    /// </summary>
    /// <param name="function">The lambda, the local function, or the body of a method.</param>
    /// <returns>True if a return has a value that is not a throw.</returns>
    public static bool ReturnsValue(IOperation function) =>
        function.Descendants()
            .OfType<IReturnOperation>()
            .Where(predicate: result => ReferenceEquals(objA: Owner(operation: result), objB: function))
            .SelectMany(selector: static result => Leaves(value: result.ReturnedValue))
            .Any(predicate: static leaf => leaf is not IThrowOperation);

    /// <summary>
    ///     Gives the location of the member name in a call or a member access. For a
    ///     different node, gives the location of all of the syntax.
    /// </summary>
    /// <param name="operation">The operation of a call or a member access.</param>
    /// <returns>The location of the name.</returns>
    public static Location NameLocation(IOperation operation) =>
        operation.Syntax switch
        {
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } => access.Name.GetLocation(),
            MemberAccessExpressionSyntax access => access.Name.GetLocation(),
            MemberBindingExpressionSyntax binding => binding.Name.GetLocation(),
            var syntax => syntax.GetLocation()
        };
}
