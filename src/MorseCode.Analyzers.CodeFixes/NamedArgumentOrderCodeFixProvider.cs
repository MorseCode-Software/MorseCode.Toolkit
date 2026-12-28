using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace MorseCode.Analyzers.CodeFixes;

/// <summary>Puts the arguments that MC0001 reports in the order of the parameters.</summary>
/// <remarks>
///     <para>
///         C# evaluates the arguments of a call in the order of the source, also
///         when they have names. Thus, a new order can change when each argument
///         runs. The fix keeps the evaluation where no argument has an effect, or
///         where one argument has an effect and each other argument is a constant.
///         There, its title says only that it puts the arguments in order. In each
///         other case, its title says that it changes the order in which the
///         arguments run, and it has a different equivalence key. Thus, a fix of
///         all reports with the first key never moves an effect.
///     </para>
///     <para>
///         The analyzer puts the new order into each report. Thus, the fix maps
///         the arguments to the parameters as the rule does. Each argument takes
///         its comments with it, and each position keeps its whitespace and its
///         line breaks. Thus, the layout of the list stays as it was.
///     </para>
///     <para>
///         The provider offers no fix where a directive is between the arguments,
///         because the directive guards the argument at its position. It offers
///         no fix where the move puts a comment to the end of a line before a
///         token on the same line, or where the result would not compile because
///         of a variable or an await.
///     </para>
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(NamedArgumentOrderCodeFixProvider))]
[Shared]
// ReSharper disable once InheritdocConsiderUsage - The summary of CodeFixProvider does not say which rule this provider fixes.
public sealed class NamedArgumentOrderCodeFixProvider : CodeFixProvider
{
    // The identifier of the rule. The tests run the analyzer and this provider together, thus a difference
    // fails them.
    private const string RuleId = "MC0001";

    // The property of a report that holds the new order, as NamedArgumentOrderAnalyzer writes it.
    private const string OrderProperty = "Order";

    private const string KeepsEvaluationKey = "MC0001";

    private const string ChangesEvaluationKey = "MC0001.ChangesEvaluationOrder";

    // ITypeParameterSymbol.AllowsRefLikeType, or null. It is newer than the Roslyn of this project. A Roslyn without it
    // does not know the constraint either, thus no type parameter can be a ref struct there.
    private static readonly System.Reflection.PropertyInfo? AllowsRefLikeType =
        typeof(ITypeParameterSymbol).GetProperty(name: "AllowsRefLikeType");

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(item: RuleId);

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() => FixAllProvider.Create(fixAllAsync: FixAllAsync);

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode? root =
            await context.Document.GetSyntaxRootAsync(cancellationToken: context.CancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        SemanticModel? model =
            await context.Document.GetSemanticModelAsync(cancellationToken: context.CancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        if (root is null || model is null)
        {
            return;
        }

        foreach (Diagnostic diagnostic in context.Diagnostics)
        {
            if (Find(root: root, diagnostic: diagnostic) is not { } target
                || !KeepsTrivia(target: target)
                || CanMove(model: model, target: target) is not { } keepsEvaluation)
            {
                continue;
            }

            Document document = context.Document;

            context.RegisterCodeFix(
                action: CodeAction.Create(
                    title: keepsEvaluation
                        ? "Put the arguments in the order of the parameters"
                        : "Put the arguments in the order of the parameters, which changes the order in which they run",
                    createChangedDocument: _ =>
                        Task.FromResult(result: document.WithSyntaxRoot(root: Reorder(root: root, targets: [target]))),
                    equivalenceKey: keepsEvaluation ? KeepsEvaluationKey : ChangesEvaluationKey),
                diagnostic: diagnostic);
        }
    }

    // A fix of all reports in a document. The key of the fix that the person chose sets the reports that it
    // takes. The key that keeps the evaluation takes only the reports that keep it. The other key takes all. One
    // argument list can be in a different list, thus one replacement rewrites the lists, from the innermost out.
    private static async Task<Document?> FixAllAsync(
        FixAllContext context,
        Document document,
        ImmutableArray<Diagnostic> diagnostics)
    {
        SyntaxNode? root =
            await document.GetSyntaxRootAsync(cancellationToken: context.CancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        SemanticModel? model =
            await document.GetSemanticModelAsync(cancellationToken: context.CancellationToken)
                .ConfigureAwait(continueOnCapturedContext: false);

        if (root is null || model is null)
        {
            return null;
        }

        bool onlyWhereEvaluationStays = context.CodeActionEquivalenceKey == KeepsEvaluationKey;

        Target[] targets =
        [
            .. diagnostics
                .Select(selector: diagnostic => Find(root: root, diagnostic: diagnostic))
                .OfType<Target>()
                .Where(
                    predicate: target =>
                        KeepsTrivia(target: target)
                        && CanMove(model: model, target: target) is { } keepsEvaluation
                        && (keepsEvaluation || !onlyWhereEvaluationStays))
        ];

        return document.WithSyntaxRoot(root: Reorder(root: root, targets: targets));
    }

    // The argument list of a report, and the order that the report holds. Null when the report does not have a
    // correct order for the list that it marks.
    private static Target? Find(SyntaxNode root, Diagnostic diagnostic)
    {
        SyntaxNode node = root.FindNode(span: diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);

        int count =
            node switch
            {
                BaseArgumentListSyntax list => list.Arguments.Count,
                AttributeArgumentListSyntax list => list.Arguments.Count,
                _ => -1
            };

        if (count < 0
            || !diagnostic.Properties.TryGetValue(key: OrderProperty, value: out string? text)
            || text is null)
        {
            return null;
        }

        int[] order =
        [
            .. text.Split(separator: ',')
                .Select(selector: static index => int.TryParse(s: index, result: out int value) ? value : -1)
        ];

        bool isPermutation =
            order.Length <= count
            && order.OrderBy(keySelector: static index => index)
                .SequenceEqual(second: Enumerable.Range(start: 0, count: order.Length));

        return isPermutation ? new Target(list: node, order: order) : null;
    }

    // Null when the fix cannot move the arguments. That occurs when one argument declares or writes a variable
    // that a different argument names. A new order can then put the use before the declaration or the write. It also
    // occurs when the new order puts an await after an argument that cannot stay while the await runs.
    // Otherwise, true when the new order keeps the evaluation of the arguments.
    private static bool? CanMove(SemanticModel model, Target target)
    {
        // The constructor arguments of an attribute are constants, typeof, and arrays of them, thus their
        // order has no effect.
        if (target.List is not BaseArgumentListSyntax arguments)
        {
            return true;
        }

        if (arguments.Arguments.Any(
                predicate: argument =>
                    SetsANameOfAnother(model: model, argument: argument, arguments: arguments.Arguments))
            || PutsAnAwaitAfterAReference(model: model, arguments: arguments.Arguments, order: target.Order))
        {
            return null;
        }

        Evaluation[] evaluations =
        [
            .. arguments.Arguments.Select(selector: argument => EvaluationOf(model: model, argument: argument))
        ];

        int effects = evaluations.Count(predicate: static evaluation => evaluation == Evaluation.Effect);

        // With no effect, each argument gives the same value in any order. With one effect, a constant cannot
        // see it, but a read of a variable can.
        return effects == 0
               || (effects == 1 && evaluations.All(predicate: static evaluation => evaluation != Evaluation.Read));
    }

    // True when the new order puts an argument with an await after one that was behind it, and the compiler cannot keep
    // the value of that one while the await runs. The result then does not compile (CS4007, CS8178, or CS8325).
    private static bool PutsAnAwaitAfterAReference(
        SemanticModel model,
        SeparatedSyntaxList<ArgumentSyntax> arguments,
        IReadOnlyList<int> order) =>
        Enumerable.Range(start: 0, count: order.Count)
            .Where(predicate: position => HasAnAwait(argument: arguments[index: order[index: position]]))
            .Any(
                predicate: position =>
                    order.Take(count: position)
                        .Where(predicate: before => before > order[index: position])
                        .Any(predicate: before => !StaysInAnAwait(model: model, argument: arguments[index: before])));

    // An await in a lambda does not run when the argument does.
    private static bool HasAnAwait(SyntaxNode argument) =>
        argument.DescendantNodes(descendIntoChildren: static node => node is not AnonymousFunctionExpressionSyntax)
            .Any(predicate: static node => node is AwaitExpressionSyntax);

    // False for an argument that the compiler cannot keep while an await runs: a ref struct, also after a conversion,
    // or a reference to a place that the async method cannot find again.
    private static bool StaysInAnAwait(SemanticModel model, ArgumentSyntax argument)
    {
        TypeInfo type = model.GetTypeInfo(expression: argument.Expression);
        ExpressionSyntax expression = WithoutWrappers(expression: argument.Expression);
        IOperation? operation = model.GetOperation(node: expression);

        return argument.RefKindKeyword.IsKind(kind: SyntaxKind.None)
            ? !CanBeARefStruct(type: type.ConvertedType ?? type.Type)
              && !(operation?.Parent is IArgumentOperation { Parameter.RefKind: not RefKind.None }
                   && IsInARefStruct(model: model, expression: expression))
            : operation is not null && HasAPlace(reference: operation);
    }

    // Parentheses, a null-forgiving operator, checked, and unchecked give the same place as the expression in them.
    // Roslyn has no operation for them.
    private static ExpressionSyntax WithoutWrappers(ExpressionSyntax expression) =>
        expression switch
        {
            ParenthesizedExpressionSyntax parenthesized => WithoutWrappers(expression: parenthesized.Expression),
            CheckedExpressionSyntax check => WithoutWrappers(expression: check.Expression),
            PostfixUnaryExpressionSyntax postfix
                when postfix.IsKind(kind: SyntaxKind.SuppressNullableWarningExpression) =>
                WithoutWrappers(expression: postfix.Operand),
            _ => expression
        };

    // Not known counts as true. A type parameter with "allows ref struct" can be a ref struct, and IsRefLikeType is
    // false for it.
    private static bool CanBeARefStruct(ITypeSymbol? type) =>
        type is not { IsRefLikeType: false }
        || (type is ITypeParameterSymbol && AllowsRefLikeType?.GetValue(obj: type) is true);

    // For an argument with no keyword and a parameter with in. The compiler keeps a copy of the value, but not of a
    // field or an element in a ref struct, also through a struct in it. An object or an array on the way ends the
    // search, because the compiler keeps that one. A call gives a value, and so does a property or an indexer that
    // returns no reference.
    // The compiler removes an operation that changes nothing, such as a cast to the same type or a sum with 0. Then,
    // only a field of a ref struct has the same problem as with no operation. Versions of the compiler can remove
    // different operations, thus each operation counts as removed.
    private static bool IsInARefStruct(
        SemanticModel model,
        ExpressionSyntax expression,
        bool isInAnOperation = false)
    {
        ExpressionSyntax place = WithoutWrappers(expression: expression);
        ExpressionSyntax[] operands = [.. OperandsOf(operation: place)];

        if (operands.Length > 0)
        {
            return operands.Any(
                predicate: operand => IsInARefStruct(model: model, expression: operand, isInAnOperation: true));
        }

        ExpressionSyntax? receiver =
            place switch
            {
                MemberAccessExpressionSyntax access => access.Expression,
                ElementAccessExpressionSyntax access => access.Expression,
                _ => null
            };

        ISymbol? member = model.GetSymbolInfo(expression: place).Symbol;

        if (receiver is null
            || member is { IsStatic: true } or IPropertySymbol { RefKind: RefKind.None }
            || (isInAnOperation && member is not IFieldSymbol))
        {
            return false;
        }

        ITypeSymbol? type = model.GetTypeInfo(expression: receiver).Type;

        return CanBeARefStruct(type: type)
               || (type is { IsReferenceType: false }
                   && (IsAnElementOfAReference(model: model, receiver: receiver)
                       || IsInARefStruct(
                           model: model,
                           expression: receiver,
                           isInAnOperation: isInAnOperation)));
    }

    // The operands that can be the value of an operation, or nothing for an expression that is no operation.
    private static IEnumerable<ExpressionSyntax> OperandsOf(ExpressionSyntax operation) =>
        operation switch
        {
            CastExpressionSyntax cast => [cast.Expression],
            PrefixUnaryExpressionSyntax unary => [unary.Operand],
            BinaryExpressionSyntax binary => [binary.Left, binary.Right],
            ConditionalExpressionSyntax conditional => [conditional.WhenTrue, conditional.WhenFalse],
            _ => []
        };

    // An element of an inline array has no symbol. The compiler takes a reference to it, thus the inline array must
    // have a place too.
    private static bool IsAnElementOfAReference(SemanticModel model, ExpressionSyntax receiver) =>
        receiver.Parent is ElementAccessExpressionSyntax element
        && model.GetSymbolInfo(expression: element).Symbol is null
        && !(model.GetOperation(node: WithoutWrappers(expression: receiver)) is { } operation
             && HasAPlace(reference: operation));

    // True for a reference that the async method can find again after an await: a variable, an element of an array, a
    // field of an object or of a type, and a field of a struct that has such a place itself. A call, a property, or an
    // indexer that returns a reference gives it only one time. A case that is not known has no place.
    private static bool HasAPlace(IOperation reference) =>
        reference switch
        {
            IDeclarationExpressionOperation or IDiscardOperation => true,
            { Type.IsRefLikeType: true } => false,
            ILocalReferenceOperation
                or IParameterReferenceOperation
                or IInstanceReferenceOperation
                or IArrayElementReferenceOperation
                or IFieldReferenceOperation { Instance: null or { Type.IsReferenceType: true } } =>
                true,
            IFieldReferenceOperation { Instance: { } instance } => HasAPlace(reference: instance),
            _ => false
        };

    // True when the argument declares or writes a variable, and a different argument of the list has its name.
    private static bool SetsANameOfAnother(
        SemanticModel model,
        SyntaxNode argument,
        SeparatedSyntaxList<ArgumentSyntax> arguments)
    {
        HashSet<string> set =
        [
            .. NamesOf(model: model, argument: argument, namesIn: node => NamesThatItSets(model: model, node: node))
        ];

        return set.Count > 0
               && arguments
                   .Where(predicate: other => other != argument)
                   .SelectMany(selector: other => NamesOf(model: model, argument: other, namesIn: NamesThatItUses))
                   .Any(predicate: set.Contains);
    }

    // The names that a function finds in an argument, and in the local functions that the argument names. The
    // compiler follows the variables through a local function that the argument calls. A body can have variables of
    // its own with the same names, and so can the body around it. Thus, a variable of such a function does not count.
    // A function around the argument can be one that the argument names too, when a function that it calls goes back
    // to it. Its variables are those of the call, thus they count in each other function.
    private static IEnumerable<string> NamesOf(
        SemanticModel model,
        SyntaxNode argument,
        System.Func<SyntaxNode, IEnumerable<SyntaxToken>> namesIn)
    {
        HashSet<SyntaxNode> functions = LocalFunctionsOf(model: model, argument: argument);

        return argument.DescendantNodesAndSelf()
            .SelectMany(selector: namesIn)
            .Concat(
                second: functions.SelectMany(
                    selector: function =>
                        function.DescendantNodes()
                            .SelectMany(selector: namesIn)
                            .Where(
                                predicate: name =>
                                    IsVariableFromOutside(
                                        model: model,
                                        name: name,
                                        functions: functions.Where(
                                            predicate: other =>
                                                other == function || !other.Span.Contains(span: argument.Span))))))
            .Select(selector: static name => name.ValueText);
    }

    // The local functions that an argument names, and those that their bodies name. The set stops the walk at a
    // function that calls itself. A function that goes to a delegate, and has no call, counts too. The compiler needs
    // a value there for each variable that it reads, and a lambda in the argument counts in the same way.
    private static HashSet<SyntaxNode> LocalFunctionsOf(SemanticModel model, SyntaxNode argument)
    {
        HashSet<SyntaxNode> functions = [];
        Queue<SyntaxNode> toRead = new([argument]);

        while (toRead.Count > 0)
        {
            foreach (SyntaxNode function in toRead.Dequeue()
                         .DescendantNodes()
                         .OfType<SimpleNameSyntax>()
                         .Select(selector: name => model.GetSymbolInfo(expression: name).Symbol)
                         .OfType<IMethodSymbol>()
                         .Where(predicate: static method => method.MethodKind == MethodKind.LocalFunction)
                         .SelectMany(selector: static method => method.DeclaringSyntaxReferences)
                         .Select(selector: static reference => reference.GetSyntax())
                         .Where(predicate: functions.Add))
            {
                toRead.Enqueue(item: function);
            }
        }

        return functions;
    }

    // True for the name of a variable that none of the functions declares.
    private static bool IsVariableFromOutside(
        SemanticModel model,
        SyntaxToken name,
        IEnumerable<SyntaxNode> functions) =>
        name.Parent is IdentifierNameSyntax identifier
        && model.GetSymbolInfo(expression: identifier).Symbol
            is { Kind: SymbolKind.Local or SymbolKind.Parameter } variable
        && !variable.DeclaringSyntaxReferences.Any(
            predicate: declaration =>
                functions.Any(predicate: function => function.Span.Contains(span: declaration.Span)));

    private static IEnumerable<SyntaxToken> NamesThatItUses(SyntaxNode node) =>
        node is IdentifierNameSyntax name && !NamesAMember(name: name) ? [name.Identifier] : [];

    // True for a name that reads no variable. A name before a colon is the name of a parameter or a member. A name
    // before an equals sign in an anonymous object, or in an initializer, is a member of the object that it makes.
    private static bool NamesAMember(SyntaxNode name) =>
        name.Parent is NameColonSyntax or NameEqualsSyntax
        || (name.Parent is AssignmentExpressionSyntax assignment
            && assignment.Left == name
            && SetsAMember(assignment: assignment));

    // True for a member of an object initializer or of a with expression, such as the Count = 1 of
    // new Options { Count = 1 }. It writes the object that the expression makes, and no variable. An element of an
    // array or of a collection can also be an assignment, and that one writes a variable.
    private static bool SetsAMember(SyntaxNode assignment) =>
        assignment.Parent is InitializerExpressionSyntax initializer
        && (initializer.IsKind(kind: SyntaxKind.ObjectInitializerExpression)
            || initializer.IsKind(kind: SyntaxKind.WithInitializerExpression));

    // The names of the variables that a node declares or writes. A write is an assignment, a compound
    // assignment, an increment, a decrement, or an argument with out or ref. The check compares only names.
    // Thus, each name alone counts, also the name of a field. A member of an object does not count.
    private static IEnumerable<SyntaxToken> NamesThatItSets(SemanticModel model, SyntaxNode node) =>
        node switch
        {
            SingleVariableDesignationSyntax designation => [designation.Identifier],
            AssignmentExpressionSyntax assignment when SetsAMember(assignment: assignment) => [],
            AssignmentExpressionSyntax assignment => NamesIn(model: model, target: assignment.Left),
            PrefixUnaryExpressionSyntax prefix
                when prefix.IsKind(kind: SyntaxKind.PreIncrementExpression)
                     || prefix.IsKind(kind: SyntaxKind.PreDecrementExpression) =>
                NamesIn(model: model, target: prefix.Operand),
            PostfixUnaryExpressionSyntax postfix
                when postfix.IsKind(kind: SyntaxKind.PostIncrementExpression)
                     || postfix.IsKind(kind: SyntaxKind.PostDecrementExpression) =>
                NamesIn(model: model, target: postfix.Operand),
            ArgumentSyntax passed
                when passed.RefKindKeyword.IsKind(kind: SyntaxKind.OutKeyword)
                     || passed.RefKindKeyword.IsKind(kind: SyntaxKind.RefKeyword) =>
                NamesIn(model: model, target: passed.Expression),
            _ => []
        };

    // The names in the target of a write: a name alone, also in parentheses, and each such name of a tuple. A
    // field of a struct local or a struct parameter gives the name of that variable. A discard is no variable.
    private static IEnumerable<SyntaxToken> NamesIn(SemanticModel model, ExpressionSyntax target) =>
        target switch
        {
            IdentifierNameSyntax name when model.GetSymbolInfo(expression: name).Symbol is IDiscardSymbol => [],
            IdentifierNameSyntax name => [name.Identifier],
            ParenthesizedExpressionSyntax parenthesized => NamesIn(model: model, target: parenthesized.Expression),
            TupleExpressionSyntax tuple =>
                tuple.Arguments.SelectMany(selector: element => NamesIn(model: model, target: element.Expression)),
            MemberAccessExpressionSyntax access when access.IsKind(kind: SyntaxKind.SimpleMemberAccessExpression) =>
                VariableOfFields(model: model, receiver: access.Expression),
            _ => []
        };

    // The compiler tracks the value of each field of a struct variable, also through a field of a struct in it.
    // Thus, a write to such a field can be the first write to the variable. The new order can then put a read of
    // the variable before it (CS0170). A field of an object is not part of the variable, thus the walk stops at
    // a reference type.
    private static IEnumerable<SyntaxToken> VariableOfFields(SemanticModel model, ExpressionSyntax receiver) =>
        receiver switch
        {
            ParenthesizedExpressionSyntax parenthesized =>
                VariableOfFields(model: model, receiver: parenthesized.Expression),
            IdentifierNameSyntax name
                when model.GetSymbolInfo(expression: name).Symbol
                    is ILocalSymbol { Type.IsValueType: true } or IParameterSymbol { Type.IsValueType: true } =>
                [name.Identifier],
            MemberAccessExpressionSyntax access
                when access.IsKind(kind: SyntaxKind.SimpleMemberAccessExpression)
                     && model.GetSymbolInfo(expression: access).Symbol is IFieldSymbol { Type.IsValueType: true } =>
                VariableOfFields(model: model, receiver: access.Expression),
            _ => []
        };

    private static Evaluation EvaluationOf(SemanticModel model, ArgumentSyntax argument)
    {
        IOperation? operation = model.GetOperation(node: argument.Expression);

        // A conversion that the user defines calls a method during the evaluation of the argument.
        bool convertsByMethod =
            operation?.Parent is IConversionOperation { IsImplicit: true, OperatorMethod: not null }
                or IArgumentOperation { InConversion.MethodSymbol: not null };

        return operation is null || convertsByMethod ? Evaluation.Effect : EvaluationOf(operation: operation);
    }

    // What evaluation of an operation can do. Each case that is not known is an effect.
    private static Evaluation EvaluationOf(IOperation operation)
    {
        if (operation.ConstantValue.HasValue)
        {
            return Evaluation.Constant;
        }

        return operation switch
        {
            ITypeOfOperation
                or IDefaultValueOperation
                or ISizeOfOperation
                or INameOfOperation
                or IAnonymousFunctionOperation
                or IDiscardOperation
                or IDeclarationExpressionOperation =>
                Evaluation.Constant,
            IDelegateCreationOperation { Target: IAnonymousFunctionOperation } => Evaluation.Constant,
            IDelegateCreationOperation { Target: IMethodReferenceOperation reference } =>
                EvaluationOf(operation: reference),
            IMethodReferenceOperation { Instance: null } => Evaluation.Constant,
            // A delegate from a method of a null instance throws ArgumentException, but a field read through it throws
            // NullReferenceException. Thus, the delegate is an effect unless its instance cannot be null.
            IMethodReferenceOperation { Instance: { } instance } when CannotBeNull(instance: instance) =>
                Stronger(first: Evaluation.Read, second: EvaluationOf(operation: instance)),
            ILocalReferenceOperation or IParameterReferenceOperation or IInstanceReferenceOperation =>
                Evaluation.Read,
            IFieldReferenceOperation reference =>
                reference.Instance is { } instance
                    ? Stronger(first: Evaluation.Read, second: EvaluationOf(operation: instance))
                    : EvaluationOfStatic(read: reference),
            // An implicit conversion, and a conversion with as, cannot throw. An explicit conversion can: an unbox, a
            // cast to a derived type, or a numeric conversion of a value that does not fit. Thus, it is an effect.
            IConversionOperation { OperatorMethod: null } conversion
                when conversion.Conversion.IsImplicit || conversion.IsTryCast =>
                EvaluationOf(operation: conversion.Operand),
            _ => Evaluation.Effect
        };
    }

    // The first read of a static field runs the static constructor of its type, which can do anything. A type with only
    // initializers has a static constructor that the compiler declares. C# sets no time for it, thus no order of the
    // arguments keeps that time.
    private static Evaluation EvaluationOfStatic(IFieldReferenceOperation read) =>
        read.Field.ContainingType.StaticConstructors.Any(
            predicate: static constructor => !constructor.IsImplicitlyDeclared)
        && !IsInCodeOfItsType(read: read)
            ? Evaluation.Effect
            : Evaluation.Read;

    // The static constructor of a class or a struct starts before other code of that type runs, thus a read there does
    // not start it. Code of a nested type and of a derived type can run before it, and so can code of the same generic
    // type with a different type argument. C# does not give this order for the code of an interface.
    private static bool IsInCodeOfItsType(IFieldReferenceOperation read)
    {
        ISymbol? code = read.SemanticModel?.GetEnclosingSymbol(position: read.Syntax.SpanStart);
        INamedTypeSymbol type = read.Field.ContainingType;

        return type.TypeKind is TypeKind.Class or TypeKind.Struct
               && SymbolEqualityComparer.Default.Equals(
                   x: code as INamedTypeSymbol ?? code?.ContainingType,
                   y: type);
    }

    private static Evaluation Stronger(Evaluation first, Evaluation second) => first > second ? first : second;

    // This, and a value of a type that is not Nullable<T>. A null Nullable<T> boxes to null.
    private static bool CannotBeNull(IOperation instance) =>
        instance is IInstanceReferenceOperation
        || instance.Type is { IsValueType: true, OriginalDefinition.SpecialType: not SpecialType.System_Nullable_T };

    // The argument lists of the targets, each in its order. The replacement changes an inner list first, and the
    // outer list then moves the changed list. The count and the positions of the arguments of a list do not
    // change, thus its order applies to the changed list too.
    private static SyntaxNode Reorder(SyntaxNode root, IEnumerable<Target> targets)
    {
        Dictionary<SyntaxNode, int[]> orders =
            targets.ToDictionary(
                keySelector: static target => target.List,
                elementSelector: static target => target.Order);

        return root.ReplaceNodes(
            nodes: orders.Keys,
            computeReplacementNode: (original, rewritten) =>
                rewritten switch
                {
                    BaseArgumentListSyntax list => list.WithArguments(
                        arguments: Rearrange(arguments: list.Arguments, order: orders[original]).Arguments),
                    AttributeArgumentListSyntax list => list.WithArguments(
                        arguments: Rearrange(arguments: list.Arguments, order: orders[original]).Arguments),
                    _ => rewritten
                });
    }

    // False when the new order puts a directive or a comment in an incorrect position. A directive between the
    // arguments guards the argument at its position, thus a move gives it to a different argument. A comment to
    // the end of a line must have a line break after it, also at its new position.
    private static bool KeepsTrivia(Target target) =>
        target.List switch
        {
            BaseArgumentListSyntax list => KeepsTrivia(list: list, arguments: list.Arguments, order: target.Order),
            AttributeArgumentListSyntax list => KeepsTrivia(list: list, arguments: list.Arguments, order: target.Order),
            _ => false
        };

    private static bool KeepsTrivia<TArgument>(
        SyntaxNode list,
        SeparatedSyntaxList<TArgument> arguments,
        IReadOnlyList<int> order)
        where TArgument : SyntaxNode =>
        !arguments
            .SelectMany(
                selector: static argument => argument.GetLeadingTrivia().Concat(second: argument.GetTrailingTrivia()))
            .Concat(
                second: arguments.GetSeparators()
                    .SelectMany(selector: static comma => comma.LeadingTrivia.Concat(second: comma.TrailingTrivia)))
            .Concat(second: list.GetFirstToken().TrailingTrivia)
            .Concat(second: list.GetLastToken().LeadingTrivia)
            .Any(predicate: static trivia => trivia.IsDirective || trivia.IsKind(kind: SyntaxKind.DisabledTextTrivia))
        && Rearrange(arguments: arguments, order: order).KeepsComments;

    // The arguments in the new order. Each argument takes its comments with it. Those are the comments on the
    // lines above it, the comments after it, and the comment after its comma. Each position keeps its
    // whitespace and its line breaks. An order shorter than the list covers the constructor arguments of an
    // attribute, which come before the assignments of its properties. Those assignments stay where they are.
    // The new position of an argument can have a comma. There, a comment to the end of a line directly after
    // the argument contains the comma. Thus, that comment goes after the comma.
    // KeepsComments is false when a comment to the end of a line has no line break after it at its new position.
    private static (SeparatedSyntaxList<TArgument> Arguments, bool KeepsComments) Rearrange<TArgument>(
        SeparatedSyntaxList<TArgument> arguments,
        IReadOnlyList<int> order)
        where TArgument : SyntaxNode
    {
        SyntaxToken[] commas = [.. arguments.GetSeparators()];
        List<TArgument> nodes = [];
        List<SyntaxToken> separators = [];
        bool keepsComments = true;

        for (int position = 0; position < arguments.Count; position++)
        {
            TArgument here = arguments[index: position];

            if (position >= order.Count)
            {
                nodes.Add(item: here);

                if (position < commas.Length)
                {
                    separators.Add(item: commas[position]);
                }

                continue;
            }

            int from = order[position];
            TArgument moved = arguments[index: from];

            SyntaxTriviaList leading =
                LayoutBeforeComments(trivia: here.GetLeadingTrivia())
                    .AddRange(trivia: CommentsAndAfter(trivia: moved.GetLeadingTrivia()));

            SyntaxTriviaList movedAfter = BeforeLineBreak(trivia: moved.GetTrailingTrivia());
            SyntaxTriviaList hereLineBreak = FromLineBreak(trivia: here.GetTrailingTrivia());

            SyntaxTriviaList movedCommaComment =
                from < commas.Length
                    ? CommentAfterComma(trivia: commas[from].TrailingTrivia)
                    : SyntaxFactory.TriviaList();

            SyntaxTriviaList trailing;

            if (position < commas.Length)
            {
                // Two comments to the end of a line become one comment on the same line. Thus, the comment
                // stays when the comma of the argument has such a comment after it.
                SyntaxTriviaList lineComment =
                    hereLineBreak.Count == 0 && EndsEachLineComment(trivia: movedCommaComment)
                        ? LineCommentAtEnd(trivia: movedAfter)
                        : SyntaxFactory.TriviaList();

                trailing =
                    SyntaxFactory.TriviaList(trivias: movedAfter.Take(count: movedAfter.Count - lineComment.Count))
                        .AddRange(trivia: hereLineBreak);

                SyntaxTriviaList commaTrailing =
                    movedCommaComment.AddRange(trivia: lineComment)
                        .AddRange(trivia: LayoutAfterComma(trivia: commas[position].TrailingTrivia));

                separators.Add(item: commas[position].WithTrailingTrivia(trivia: commaTrailing));
                keepsComments &= EndsEachLineComment(trivia: commaTrailing);
            }
            else
            {
                trailing = movedAfter.AddRange(trivia: movedCommaComment).AddRange(trivia: hereLineBreak);
            }

            keepsComments &= EndsEachLineComment(trivia: trailing);
            nodes.Add(item: moved.WithLeadingTrivia(trivia: leading).WithTrailingTrivia(trivia: trailing));
        }

        return (SyntaxFactory.SeparatedList(nodes: nodes, separators: separators), keepsComments);
    }

    private static bool IsLayout(SyntaxTrivia trivia) =>
        trivia.IsKind(kind: SyntaxKind.WhitespaceTrivia) || trivia.IsKind(kind: SyntaxKind.EndOfLineTrivia);

    // The whitespace and the line breaks before the first comment, or all of the trivia when it has no comment.
    private static SyntaxTriviaList LayoutBeforeComments(SyntaxTriviaList trivia) =>
        SyntaxFactory.TriviaList(trivias: trivia.TakeWhile(predicate: IsLayout));

    // The trivia from the first comment to the end, or nothing when it has no comment.
    private static SyntaxTriviaList CommentsAndAfter(SyntaxTriviaList trivia) =>
        SyntaxFactory.TriviaList(trivias: trivia.SkipWhile(predicate: IsLayout));

    private static SyntaxTriviaList BeforeLineBreak(SyntaxTriviaList trivia) =>
        SyntaxFactory.TriviaList(
            trivias: trivia.TakeWhile(predicate: static item => !item.IsKind(kind: SyntaxKind.EndOfLineTrivia)));

    private static SyntaxTriviaList FromLineBreak(SyntaxTriviaList trivia) =>
        SyntaxFactory.TriviaList(
            trivias: trivia.SkipWhile(predicate: static item => !item.IsKind(kind: SyntaxKind.EndOfLineTrivia)));

    // The comment to the end of the line that ends the trivia, with the whitespace before it, or nothing.
    private static SyntaxTriviaList LineCommentAtEnd(SyntaxTriviaList trivia) =>
        trivia.Count > 0 && trivia[index: trivia.Count - 1].IsKind(kind: SyntaxKind.SingleLineCommentTrivia)
            ? SyntaxFactory.TriviaList(
                trivias: trivia.Reverse()
                    .Skip(count: 1)
                    .TakeWhile(predicate: static item => item.IsKind(kind: SyntaxKind.WhitespaceTrivia))
                    .Reverse()
                    .Append(element: trivia[index: trivia.Count - 1]))
            : SyntaxFactory.TriviaList();

    // The comment on the line of a comma, after the comma, without the whitespace after it.
    private static SyntaxTriviaList CommentAfterComma(SyntaxTriviaList trivia)
    {
        SyntaxTrivia[] beforeLineBreak = [.. BeforeLineBreak(trivia: trivia)];

        return beforeLineBreak.All(predicate: IsLayout)
            ? SyntaxFactory.TriviaList()
            : SyntaxFactory.TriviaList(
                trivias: beforeLineBreak.Reverse().SkipWhile(predicate: IsLayout).Reverse());
    }

    // The whitespace after a comma when the comma has no comment. With a comment, the line break, or one space
    // when the line does not end there.
    private static SyntaxTriviaList LayoutAfterComma(SyntaxTriviaList trivia)
    {
        if (CommentAfterComma(trivia: trivia).Count == 0)
        {
            return trivia;
        }

        SyntaxTriviaList lineBreak = FromLineBreak(trivia: trivia);

        return lineBreak.Count > 0 ? lineBreak : SyntaxFactory.TriviaList(trivia: SyntaxFactory.Space);
    }

    // True when a line break comes after the last comment to the end of a line.
    private static bool EndsEachLineComment(SyntaxTriviaList trivia)
    {
        int lastComment = -1;
        int lastLineBreak = -1;

        for (int index = 0; index < trivia.Count; index++)
        {
            if (trivia[index: index].IsKind(kind: SyntaxKind.SingleLineCommentTrivia))
            {
                lastComment = index;
            }
            else if (trivia[index: index].IsKind(kind: SyntaxKind.EndOfLineTrivia))
            {
                lastLineBreak = index;
            }
        }

        return lastComment < lastLineBreak || lastComment < 0;
    }

    private enum Evaluation
    {
        // The value is always the same, and the evaluation has no effect.
        Constant,

        // The evaluation has no effect, but the value can change: a variable, a parameter, or a field.
        Read,

        // The evaluation can have an effect, or nothing here knows that it cannot.
        Effect
    }

    // An argument list with its new order, as the index of the argument that goes to each position.
    private sealed class Target(in SyntaxNode list, in int[] order)
    {
        public SyntaxNode List { get; } = list;

        public int[] Order { get; } = order;
    }
}
