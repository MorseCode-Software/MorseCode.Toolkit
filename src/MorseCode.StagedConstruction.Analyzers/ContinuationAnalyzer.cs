using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace MorseCode.StagedConstruction.Analyzers;

/// <summary>
///     Reports a continuation that does not return the result of its own handle.
/// </summary>
/// <remarks>
///     <para>
///         A base gives a continuation a handle, and the continuation must return
///         the <c>Constructed</c> that <c>Construct</c> or <c>Advance</c> gives on
///         that handle. The compiler checks only the type of the result. A base can
///         check the value when it runs, as <c>ViewModelBase.CreateBase</c> does.
///         These rules find the usual mistakes before the code runs.
///     </para>
///     <para>
///         The analyzer examines each function that becomes a
///         <c>StageContinuation</c> and whose second parameter is a
///         <c>Constructor</c> or a <c>Stage</c>. The function is a lambda, or a
///         local function or a method that a method group names. The analyzer
///         reads a method only where the compilation has its body. Each rule but
///         MC0107 is a warning, and reports only what it can prove. MC0107 is
///         information: it reports where the handle goes to code that the other
///         rules cannot follow.
///     </para>
///     <para>
///         The analyzer uses nullable types and not Maybe, because it runs in the
///         compiler, which loads only Roslyn and the analyzer.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
// ReSharper disable once InheritdocConsiderUsage - The summary of DiagnosticAnalyzer does not say which rules this analyzer reports.
public sealed class ContinuationAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(
            ContinuationRules.ValueReadFromCall,
            ContinuationRules.ResultNotUsed,
            ContinuationRules.NullReturned,
            ContinuationRules.ForeignHandleReturned,
            ContinuationRules.BaseValuesNotUsed,
            ContinuationRules.HandleNotUsed,
            ContinuationRules.HandleLeaves,
            ContinuationRules.HandleUsedAgain);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(analysisMode: GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(
            action: static start =>
            {
                // A project that does not reference the library has no continuation to examine.
                if (KnownSymbols.Find(compilation: start.Compilation) is not { } symbols)
                {
                    return;
                }

                start.RegisterOperationAction(
                    action: operationContext => Check(context: operationContext, symbols: symbols),
                    operationKinds: ImmutableArray.Create(item: OperationKind.DelegateCreation));

                // A report from the action on a delegate is local to the file only when it is in the delegate.
                // An editor asks for the local reports of one file, thus it does not show a report in a named
                // function. Each report from the action on the semantic model of a file is local to that file.
                // Thus, that action examines a delegate that names a function of its own file.
                start.RegisterSemanticModelAction(
                    action: modelContext => CheckNamed(context: modelContext, symbols: symbols));
            });
    }

    // CheckNamed examines a delegate that names a function of its own file. Thus, this action does not.
    private static void Check(OperationAnalysisContext context, KnownSymbols symbols)
    {
        if (context.Operation is not IDelegateCreationOperation creation
            || NamesAFunctionOfItsFile(creation: creation))
        {
            return;
        }

        IEnumerable<Diagnostic> found =
            Examine(
                creation: creation,
                compilation: context.Compilation,
                symbols: symbols,
                graph: context.GetControlFlowGraph,
                cancellationToken: context.CancellationToken);

        foreach (Diagnostic diagnostic in found)
        {
            context.ReportDiagnostic(diagnostic: diagnostic);
        }
    }

    private static void CheckNamed(SemanticModelAnalysisContext context, KnownSymbols symbols)
    {
        IEnumerable<Diagnostic> found =
            from creation in NamedInTheFile(model: context.SemanticModel, cancellationToken: context.CancellationToken)
            from diagnostic in Examine(
                creation: creation,
                compilation: context.SemanticModel.Compilation,
                symbols: symbols,
                graph: GraphOfTheCode(
                    operation: creation,
                    model: context.SemanticModel,
                    cancellationToken: context.CancellationToken),
                cancellationToken: context.CancellationToken)
            select diagnostic;

        foreach (Diagnostic diagnostic in found)
        {
            context.ReportDiagnostic(diagnostic: diagnostic);
        }
    }

    // The reports for the continuation that the delegate holds, if it holds one.
    private static IEnumerable<Diagnostic> Examine(
        IDelegateCreationOperation creation,
        Compilation compilation,
        KnownSymbols symbols,
        Func<ControlFlowGraph> graph,
        CancellationToken cancellationToken)
    {
        if (!symbols.IsContinuation(type: creation.Type)
            || ContinuationOf(
                creation: creation,
                compilation: compilation,
                symbols: symbols,
                graph: graph,
                cancellationToken: cancellationToken) is not { } continuation)
        {
            return [];
        }

        return HandleNotUsed(continuation: continuation)
            .Concat(second: ReturnedValues(continuation: continuation, cancellationToken: cancellationToken))
            .Concat(second: Calls(continuation: continuation))
            .Concat(second: HandleLeaves(continuation: continuation))
            .Concat(second: NewValues(continuation: continuation))
            .Concat(second: LaterUses(continuation: continuation));
    }

    // A local function is always in the file of the delegate. A method is in that file when the part of it
    // that the analyzer reads is in that file.
    private static bool NamesAFunctionOfItsFile(IDelegateCreationOperation creation) =>
        creation.Target is IMethodReferenceOperation reference
        && (reference.Method.MethodKind == MethodKind.LocalFunction
            || Declared(method: reference.Method).DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree
            == creation.Syntax.SyntaxTree);

    // The delegates of the file that name a function of the file. A method group names its function by
    // the name of the function. Thus, the search asks for an operation only at a name that the file
    // declares for a method or a local function. It does not ask at each node of the file.
    private static IEnumerable<IDelegateCreationOperation> NamedInTheFile(
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = model.SyntaxTree.GetRoot(cancellationToken: cancellationToken);

        HashSet<string> names =
            new(
                collection: root.DescendantNodes()
                    .Select(
                        selector: static node => node switch
                        {
                            MethodDeclarationSyntax method => method.Identifier.ValueText,
                            LocalFunctionStatementSyntax local => local.Identifier.ValueText,
                            _ => null
                        })
                    .OfType<string>(),
                comparer: StringComparer.Ordinal);

        return root.DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Where(predicate: name => names.Contains(item: name.Identifier.ValueText))
            .Select(selector: MethodGroup)
            .Select(selector: group => DelegateOf(group: group, model: model, cancellationToken: cancellationToken))
            .OfType<IDelegateCreationOperation>()
            .Where(predicate: NamesAFunctionOfItsFile);
    }

    // The expression that can be a method group with the name. The name of a method of an instance or of a
    // type comes after a dot. Then the method group is all of the member access.
    private static ExpressionSyntax MethodGroup(SimpleNameSyntax name) =>
        name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;

    // The delegate that the method group makes, or null if the expression is not a method group.
    private static IDelegateCreationOperation? DelegateOf(
        SyntaxNode group,
        SemanticModel model,
        CancellationToken cancellationToken) =>
        model.GetOperation(node: group, cancellationToken: cancellationToken) switch
        {
            IDelegateCreationOperation creation => creation,
            IMethodReferenceOperation { Parent: IDelegateCreationOperation creation } => creation,
            _ => null
        };

    // The graph of the method body or the initializer that holds the operation, as the action on an
    // operation gives it. The analyzer makes it only at the first use.
    private static Func<ControlFlowGraph> GraphOfTheCode(
        IOperation operation,
        SemanticModel model,
        CancellationToken cancellationToken)
    {
        IOperation root = operation;

        while (root.Parent is { } parent)
        {
            root = parent;
        }

        Lazy<ControlFlowGraph> graph =
            new(
                valueFactory: () =>
                    ControlFlowGraph.Create(
                        node: root.Syntax,
                        semanticModel: model,
                        cancellationToken: cancellationToken)
                    ?? throw new InvalidOperationException(message: "The code that holds a delegate has no graph."));

        return () => graph.Value;
    }

    // The function that the delegate holds, as a continuation. A lambda is in the delegate. A method group
    // names a local function, which is in the same body as the delegate, or a method.
    private static Continuation? ContinuationOf(
        IDelegateCreationOperation creation,
        Compilation compilation,
        KnownSymbols symbols,
        Func<ControlFlowGraph> graph,
        CancellationToken cancellationToken) =>
        creation.Target switch
        {
            IAnonymousFunctionOperation lambda => Continuation.From(
                lambda: lambda,
                symbols: symbols,
                graph: graph,
                cancellationToken: cancellationToken),
            IMethodReferenceOperation { Method.MethodKind: MethodKind.LocalFunction } reference =>
                LocalFunction(use: reference, local: reference.Method) is { } function
                    ? Continuation.From(
                        function: function,
                        symbol: function.Symbol,
                        symbols: symbols,
                        graph: graph,
                        cancellationToken: cancellationToken)
                    : null,
            IMethodReferenceOperation reference => FromMethod(
                creation: creation,
                compilation: compilation,
                method: Declared(method: reference.Method),
                symbols: symbols,
                cancellationToken: cancellationToken),
            _ => null
        };

    // The local function in the tree that holds a use of it.
    private static ILocalFunctionOperation? LocalFunction(IOperation use, IMethodSymbol local)
    {
        IOperation root = use;

        while (root.Parent is { } parent)
        {
            root = parent;
        }

        return root.Descendants()
            .OfType<ILocalFunctionOperation>()
            .FirstOrDefault(predicate: function => IsLocal(method: function.Symbol, local: local));
    }

    // The method as the code declares it, with the parameters that its body reads. A method group of an
    // extension method names a method without its first parameter. A partial method has its body in its
    // second part.
    private static IMethodSymbol Declared(IMethodSymbol method)
    {
        IMethodSymbol definition = (method.ReducedFrom ?? method).OriginalDefinition;

        return definition.PartialImplementationPart ?? definition;
    }

    // A method is a continuation only where this compilation has its body. A method of a different
    // assembly, an abstract method, and an extern method have none.
    private static Continuation? FromMethod(
        IOperation creation,
        Compilation compilation,
        IMethodSymbol method,
        KnownSymbols symbols,
        CancellationToken cancellationToken)
    {
        if (!SymbolEqualityComparer.Default.Equals(x: method.ContainingAssembly, y: compilation.Assembly)
            || method.DeclaringSyntaxReferences.FirstOrDefault() is not { } declaration)
        {
            return null;
        }

        SyntaxNode syntax = declaration.GetSyntax(cancellationToken: cancellationToken);

        // The model of the delegate reads only its own file. A method in a different file needs the model of
        // that file.
#pragma warning disable RS1030 // The compiler keeps one model for each file while analyzers run. This call gets it.
        SemanticModel? model =
            syntax.SyntaxTree == creation.Syntax.SyntaxTree
                ? creation.SemanticModel
                : compilation.GetSemanticModel(syntaxTree: syntax.SyntaxTree);
#pragma warning restore RS1030

        if (model?.GetOperation(node: syntax, cancellationToken: cancellationToken) is not IMethodBodyOperation body)
        {
            return null;
        }

        // The graph of the delegate does not hold the method, thus the method gets a graph of its own. Most
        // continuations read no local variable, thus the analyzer makes the graph only at the first read.
        Lazy<ControlFlowGraph> graph =
            new(
                valueFactory: () => ControlFlowGraph.Create(
                    methodBody: body,
                    cancellationToken: cancellationToken));

        return Continuation.From(
            function: body,
            symbol: method,
            symbols: symbols,
            graph: () => graph.Value,
            cancellationToken: cancellationToken);
    }

    // MC0106. A continuation that only throws returns no value, thus it has no result to get wrong.
    private static IEnumerable<Diagnostic> HandleNotUsed(Continuation continuation)
    {
        bool isUsed =
            continuation.Operations.OfType<IParameterReferenceOperation>()
                .Any(
                    predicate: reference =>
                        SymbolEqualityComparer.Default.Equals(x: reference.Parameter, y: continuation.Handle));

        if (isUsed || !OperationTree.ReturnsValue(function: continuation.Function))
        {
            return [];
        }

        return
        [
            Diagnostic.Create(
                descriptor: ContinuationRules.HandleNotUsed,
                location: continuation.Handle.Locations.FirstOrDefault() ?? continuation.Function.Syntax.GetLocation(),
                messageArgs: [continuation.Handle.Name])
        ];
    }

    // MC0103 and MC0104, for each value that the continuation can return.
    private static IEnumerable<Diagnostic> ReturnedValues(
        Continuation continuation,
        CancellationToken cancellationToken)
    {
        HashSet<IOperation> functions =
            ResultFunctions(continuation: continuation, cancellationToken: cancellationToken);

        return
            from result in continuation.Operations.OfType<IReturnOperation>()
            where OperationTree.Owner(operation: result) is { } owner && functions.Contains(item: owner)
            from leaf in OperationTree.Leaves(value: result.ReturnedValue)
            from diagnostic in ReturnedValue(
                continuation: continuation,
                leaf: leaf,
                cancellationToken: cancellationToken)
            select diagnostic;
    }

    // The functions whose returns give the result of the continuation. The search starts at the
    // continuation. A call in a result can give the value of a lambda that it gets, as Transaction.Run
    // does. A call of a local function by its name gives the value of that function. Thus, the search
    // also reads the returns of that lambda or local function. A function whose value does not get to the
    // result is not in the set, also when it returns a Constructed. A continuation in the body is not in
    // the set either, because the analyzer examines it with its own handle.
    private static HashSet<IOperation> ResultFunctions(Continuation continuation, CancellationToken cancellationToken)
    {
        HashSet<IOperation> functions = [continuation.Function];
        Stack<IOperation> toRead = new(collection: [continuation.Function]);

        while (toRead.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            IOperation function = toRead.Pop();

            IEnumerable<IOperation> found =
                from result in continuation.Operations.OfType<IReturnOperation>()
                where ReferenceEquals(objA: OperationTree.Owner(operation: result), objB: function)
                from leaf in OperationTree.Leaves(value: result.ReturnedValue)
                from next in FunctionsOfTheValue(
                    continuation: continuation,
                    value: leaf,
                    cancellationToken: cancellationToken)
                select next;

            // The set takes each function one time. Thus, the search reads each function one time, and it
            // ends.
            foreach (IOperation next in found.Where(predicate: functions.Add))
            {
                toRead.Push(item: next);
            }
        }

        return functions;
    }

    // The functions that give a value: the local function that a call names, and the functions in the
    // delegates that a call gets or runs. A call gets a delegate as an argument, and a call of a delegate runs
    // the function in it. Each of these functions returns a Constructed and is not a continuation. For a local
    // variable that holds the value, the search reads each value that the variable can hold. No such value is
    // a local variable, thus the search ends.
    private static IEnumerable<IOperation> FunctionsOfTheValue(
        Continuation continuation,
        IOperation value,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return OperationTree.Unwrap(operation: value) switch
        {
            ILocalReferenceOperation local =>
            [
                .. continuation.ValuesOf(read: local)
                    .SelectMany(
                        selector: held => FunctionsOfTheValue(
                            continuation: continuation,
                            value: held,
                            cancellationToken: cancellationToken))
            ],
            IInvocationOperation call =>
            [
                .. LocalFunctions(continuation: continuation, method: call.TargetMethod),
                .. call.Arguments.Select(selector: static argument => argument.Value)
                    .Concat(second: CalledDelegate(call: call))
                    .SelectMany(
                        selector: source => FunctionsOfTheDelegate(continuation: continuation, value: source))
            ],
            _ => []
        };
    }

    // The delegate that the call runs: make in make() and in make.Invoke().
    private static IEnumerable<IOperation> CalledDelegate(IInvocationOperation call) =>
        call is { TargetMethod.MethodKind: MethodKind.DelegateInvoke, Instance: { } called } ? [called] : [];

    // The functions in a delegate: a lambda, or the local function that a method group names. For a local
    // variable, the functions in each delegate that the variable can hold. The result has only a function that
    // returns a Constructed and is not a continuation.
    private static IEnumerable<IOperation> FunctionsOfTheDelegate(Continuation continuation, IOperation? value) =>
        OperationTree.Unwrap(operation: value) switch
        {
            IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda } =>
                FunctionsOfTheDelegate(continuation: continuation, value: lambda),
            IAnonymousFunctionOperation lambda
                when continuation.Symbols.IsConstructed(type: lambda.Symbol.ReturnType)
                     && !continuation.IsContinuation(function: lambda) => [lambda],
            IDelegateCreationOperation { Target: IMethodReferenceOperation { Method: var method } } creation
                when continuation.Symbols.IsConstructed(type: method.ReturnType)
                     && !continuation.Symbols.IsContinuation(type: creation.Type) =>
                LocalFunctions(continuation: continuation, method: method),
            ILocalReferenceOperation local =>
                continuation.ValuesOf(read: local)
                    .SelectMany(
                        selector: held => FunctionsOfTheDelegate(continuation: continuation, value: held)),
            _ => []
        };

    // The local function of the continuation with that symbol, if the method is one.
    private static IEnumerable<IOperation> LocalFunctions(Continuation continuation, IMethodSymbol method) =>
        continuation.Operations.OfType<ILocalFunctionOperation>()
            .Where(predicate: function => IsLocal(method: method, local: function.Symbol));

    private static IEnumerable<Diagnostic> ReturnedValue(
        Continuation continuation,
        IOperation leaf,
        CancellationToken cancellationToken)
    {
        if (leaf is IDefaultValueOperation || leaf.ConstantValue is { HasValue: true, Value: null })
        {
            return
            [
                Diagnostic.Create(
                    descriptor: ContinuationRules.NullReturned,
                    location: leaf.Syntax.GetLocation(),
                    messageArgs: [continuation.Handle.Name])
            ];
        }

        // A variable that holds the result stands for each call that can give it its value.
        IEnumerable<IOperation> values =
            leaf is ILocalReferenceOperation local
                ? continuation.ValuesOf(read: local)
                : ImmutableArray.Create(item: leaf);

        bool isForeign =
            values.OfType<IInvocationOperation>()
                .Where(predicate: call => continuation.Symbols.IsConstruct(method: call.TargetMethod))
                .SelectMany(
                    selector: call =>
                        Sources(
                            continuation: continuation,
                            handle: call.Instance,
                            cancellationToken: cancellationToken))
                .OfType<IInvocationOperation>()
                .Any(predicate: source => continuation.Symbols.IsConstructorFrom(method: source.TargetMethod));

        if (isForeign)
        {
            return
            [
                Diagnostic.Create(
                    descriptor: ContinuationRules.ForeignHandleReturned,
                    location: leaf.Syntax.GetLocation(),
                    messageArgs: [continuation.Handle.Name])
            ];
        }

        return [];
    }

    // Each operation that can make a handle. The search goes back through each Select, through each value
    // that a local variable can hold, and through each value of a conditional, a ??, and a switch
    // expression. A Select in a loop can read the value that it gave before, thus the search reads each
    // operation one time. The search also stops when the compiler cancels the analysis.
    private static IEnumerable<IOperation> Sources(
        Continuation continuation,
        IOperation? handle,
        CancellationToken cancellationToken)
    {
        HashSet<IOperation> visited = [];
        Stack<IOperation?> toRead = new(collection: [handle]);

        while (toRead.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (OperationTree.Unwrap(operation: toRead.Pop()) is not { } current || !visited.Add(item: current))
            {
                continue;
            }

            switch (current)
            {
                case IInvocationOperation select when continuation.Symbols.IsSelect(method: select.TargetMethod):
                    toRead.Push(item: select.Instance);
                    break;
                case ILocalReferenceOperation local:
                    foreach (IOperation value in continuation.ValuesOf(read: local))
                    {
                        toRead.Push(item: value);
                    }

                    break;
                case IConditionalOperation or ICoalesceOperation or ISwitchExpressionOperation:
                    foreach (IOperation value in continuation.ChoiceValues(choice: current))
                    {
                        toRead.Push(item: value);
                    }

                    break;
                default:
                    yield return current;
                    break;
            }
        }
    }

    // MC0101 and MC0102, for each call to Construct, Advance, or Select on the handle. MC0105, for each call to
    // Construct or Select on the handle.
    private static IEnumerable<Diagnostic> Calls(Continuation continuation) =>
        from call in continuation.Operations.OfType<IInvocationOperation>()
        let getsBaseValues =
            continuation.Symbols.IsConstruct(method: call.TargetMethod)
            || continuation.Symbols.IsSelect(method: call.TargetMethod)
        where getsBaseValues || continuation.Symbols.IsAdvance(method: call.TargetMethod)
        where continuation.IsHandle(operation: call.Instance)
        from diagnostic in
            Result(continuation: continuation, call: call)
                .Concat(second: getsBaseValues ? BaseValues(call: call) : [])
        select diagnostic;

    // MC0101 and MC0102, for the Constructed that the call gives, or for the handle that a Select gives.
    private static IEnumerable<Diagnostic> Result(Continuation continuation, IInvocationOperation call) =>
        ResultUser(call: call) switch
        {
            IPropertyReferenceOperation property
                when continuation.Symbols.IsConstructedValue(property: property.Property) =>
            [
                Diagnostic.Create(
                    descriptor: ContinuationRules.ValueReadFromCall,
                    location: OperationTree.NameLocation(operation: property),
                    messageArgs: [call.TargetMethod.Name])
            ],

            // Unwrap gives only the value of its argument, as Value does. It is a method for a base, and the handle of
            // a continuation has it too.
            IArgumentOperation { Parent: IInvocationOperation unwrap }
                when continuation.Symbols.IsUnwrap(method: unwrap.TargetMethod) =>
            [
                Diagnostic.Create(
                    descriptor: ContinuationRules.ValueReadFromCall,
                    location: OperationTree.NameLocation(operation: unwrap),
                    messageArgs: [call.TargetMethod.Name])
            ],

            // A statement that is only the call, and an assignment of the call to a discard.
            IExpressionStatementOperation or ISimpleAssignmentOperation { Target: IDiscardOperation } =>
            [
                Diagnostic.Create(
                    descriptor: ContinuationRules.ResultNotUsed,
                    location: OperationTree.NameLocation(operation: call),
                    messageArgs:
                    [
                        call.TargetMethod.Name,
                        continuation.Symbols.IsSelect(method: call.TargetMethod)
                            ? "call Construct on that result, because Select has used the handle"
                            : "return it from the continuation"
                    ])
            ],
            _ => []
        };

    // The operation that uses the result of the call. A conditional access gives the result to the first
    // member after it, thus call?.Value reads Value from the call as call.Value does. That member has the
    // first operand in the second part of the conditional access.
    private static IOperation? ResultUser(IOperation call) =>
        OperationTree.User(operation: call) is IConditionalAccessOperation access
        && OperationTree.Same(first: access.Operation, second: call)
            ? access.WhenNotNull.DescendantsAndSelf()
                .OfType<IConditionalAccessInstanceOperation>()
                .Select(selector: OperationTree.User)
                .FirstOrDefault()
            : OperationTree.User(operation: call);

    // MC0105, for the function that the call gives the values of the base.
    private static IEnumerable<Diagnostic> BaseValues(IInvocationOperation call)
    {
        if (UnusedBaseValues(call: call) is not { } parameter)
        {
            return [];
        }

        return
        [
            Diagnostic.Create(
                descriptor: ContinuationRules.BaseValuesNotUsed,
                location: parameter.Locations.FirstOrDefault() ?? call.Syntax.GetLocation(),
                messageArgs: [call.TargetMethod.Name, parameter.Name])
        ];
    }

    // The parameter of the lambda that Construct or Select gets, if that lambda returns a value and does
    // not read the parameter. A method group, and a lambda that only throws, give null.
    private static IParameterSymbol? UnusedBaseValues(IInvocationOperation call)
    {
        if (call.Arguments.Length != 1
            || OperationTree.Unwrap(operation: call.Arguments[0].Value) is not IDelegateCreationOperation
            {
                Target: IAnonymousFunctionOperation { Symbol.Parameters.Length: 1 } function
            })
        {
            return null;
        }

        IParameterSymbol parameter = function.Symbol.Parameters[0];

        bool isRead =
            function.Body.Descendants()
                .OfType<IParameterReferenceOperation>()
                .Any(
                    predicate: reference =>
                        SymbolEqualityComparer.Default.Equals(x: reference.Parameter, y: parameter));

        return isRead || !OperationTree.ReturnsValue(function: function) ? null : parameter;
    }

    // MC0107, for each place that names the handle.
    private static IEnumerable<Diagnostic> HandleLeaves(Continuation continuation) =>
        from reference in continuation.Operations
        where continuation.IsHandleName(operation: reference)
        let reason =
            Destination(continuation: continuation, reference: reference)
            ?? Captor(continuation: continuation, reference: reference)
        where reason is not null
        select Diagnostic.Create(
            descriptor: ContinuationRules.HandleLeaves,
            location: reference.Syntax.GetLocation(),
            messageArgs: [continuation.Handle.Name, reason]);

    // MC0107, for each place that gives the parameter of the handle a new value. The analyzer does not follow
    // the parameter after that, also when the new value is a Select of the handle.
    private static IEnumerable<Diagnostic> NewValues(Continuation continuation) =>
        from reference in continuation.Operations
        where continuation.IsHandleParameter(operation: reference)
        let reason =
            OperationTree.Write(reference: reference) switch
            {
                null => null,
                IArgumentOperation { Parent: IInvocationOperation call } =>
                    $"can get a new value in the call to {call.TargetMethod.Name}",
                IArgumentOperation { Parent: IObjectCreationOperation creation } =>
                    $"can get a new value in the call to the constructor of {creation.Type?.Name}",
                _ => "gets a new value in an assignment"
            }
        where reason is not null
        select Diagnostic.Create(
            descriptor: ContinuationRules.HandleLeaves,
            location: reference.Syntax.GetLocation(),
            messageArgs: [continuation.Handle.Name, reason]);

    // MC0108, for each call on the handle that is certainly not the first one.
    private static IEnumerable<Diagnostic> LaterUses(Continuation continuation) =>
        continuation.LaterUses()
            .Select(
                selector: static call =>
                    Diagnostic.Create(
                        descriptor: ContinuationRules.HandleUsedAgain,
                        location: OperationTree.NameLocation(operation: call),
                        messageArgs: [call.TargetMethod.Name]));

    // Where the handle goes, as text for the message, or null if the analyzer can follow it there.
    private static string? Destination(Continuation continuation, IOperation reference)
    {
        // A Select of the handle is the handle, and so is a ??, a conditional, or a switch expression that gives
        // only the handle. Thus, the use of the last of these is the use to examine.
        IOperation handle = reference;

        while (HandleUser(continuation: continuation, handle: handle) is { } user)
        {
            handle = user;
        }

        return OperationTree.User(operation: StoredValue(continuation: continuation, handle: handle)) switch
        {
            // A member of the handle. Construct and Advance are the usual ones, and the other rules examine them.
            IInvocationOperation call when OperationTree.Same(first: call.Instance, second: handle) =>
                ExtensionOfTheHandle(member: call.TargetMethod),
            IMemberReferenceOperation member and not IMethodReferenceOperation
                when OperationTree.Same(first: member.Instance, second: handle) =>
                ExtensionOfTheHandle(member: member.Member),

            // A method of the handle that is not called makes a delegate that holds the handle.
            IMethodReferenceOperation group when OperationTree.Same(first: group.Instance, second: handle) =>
                KeptDelegate(continuation: continuation, group: group, source: $"the method group {group.Method.Name}"),

            IArgumentOperation { Parent: IInvocationOperation call } => ArgumentTo(
                continuation: continuation,
                call: call),
            IArgumentOperation { Parent: IObjectCreationOperation creation } =>
                continuation.Symbols.IsHandle(type: creation.Type)
                    ? null
                    : $"is given to the constructor of {creation.Type?.Name}",

            // A local variable. The rules follow the handle in it while each read that the write can get to is
            // the handle.
            IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator } =>
                continuation.KeepsTheHandle(local: declarator.Symbol, write: declarator.Syntax)
                    ? null
                    : $"is stored in {declarator.Symbol.Name}",

            ITupleOperation or IReturnOperation
                when IsInStageBody(continuation: continuation, operation: handle) => null,
            ITupleOperation => "is put in a tuple",
            IReturnOperation => OperationTree.Owner(operation: handle) switch
            {
                IAnonymousFunctionOperation => "is returned from a lambda",
                ILocalFunctionOperation local => $"is returned from the local function {local.Symbol.Name}",
                _ => "is returned"
            },

            // A pattern that declares a variable stores the handle in it, as a declaration does. A pattern that
            // declares no variable only tests the handle.
            (IIsPatternOperation or ISwitchExpressionOperation or ISwitchOperation) and var test =>
                StoredByPattern(continuation: continuation, test: test),

            // A comparison, a type test, and a nameof do not move the handle.
            IBinaryOperation or IIsTypeOperation or INameOfOperation => null,
            ISimpleAssignmentOperation { Target: IDiscardOperation } => null,

            // A Select that is the whole statement drops its handle. MC0102 reports it.
            IExpressionStatementOperation => null,

            // NewValues reports an assignment to the parameter of the handle.
            ISimpleAssignmentOperation assignment
                when continuation.IsHandleParameter(operation: assignment.Target) => null,
            ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation target } assignment
                when continuation.KeepsTheHandle(local: target.Local, write: assignment.Syntax) => null,
            ISimpleAssignmentOperation assignment => $"is stored in {assignment.Target.Syntax}",

            // The target of a ??= is a test for null and then a write. These two do not move the handle. The
            // value of a ??= goes to the variable, as the value of an assignment does.
            ICoalesceAssignmentOperation assignment
                when OperationTree.Same(first: assignment.Target, second: handle) => null,
            ICoalesceAssignmentOperation { Target: ILocalReferenceOperation target } assignment
                when continuation.KeepsTheHandle(local: target.Local, write: assignment.Syntax) => null,
            ICoalesceAssignmentOperation assignment => $"is stored in {assignment.Target.Syntax}",

            _ => "is used in an expression"
        };
    }

    // Null for a member of the handle itself. A member of a C# 14 extension block also has the handle as its
    // instance. But it is code that the analyzer does not read, as each other extension method is. Roslyn 4.4
    // cannot ask for an extension block. The type that stands for one has no name.
    private static string? ExtensionOfTheHandle(ISymbol member) =>
        member.ContainingType is { Name.Length: 0 } ? $"is given to {member.Name}" : null;

    // The operation that uses the handle and is also the handle: a Select of it, a ?? that has it on the left
    // side, or a conditional or a switch expression that gives only the handle. Null if the use is not such
    // an operation. For nested conditionals and switch expressions, the method examines only the outermost
    // one. When that one is not the handle, the use of an inner one is only in an expression.
    private static IOperation? HandleUser(Continuation continuation, IOperation handle)
    {
        if (OperationTree.User(operation: handle) is IInvocationOperation select
            && continuation.Symbols.IsSelect(method: select.TargetMethod)
            && OperationTree.Same(first: select.Instance, second: handle))
        {
            return select;
        }

        IOperation side = handle;

        while (Choice(value: side) is { } choice and not ICoalesceOperation)
        {
            side = choice;
        }

        if (OperationTree.User(operation: side) is ICoalesceOperation coalescing
            && OperationTree.Same(first: coalescing.Value, second: side)
            && continuation.IsHandle(operation: coalescing))
        {
            return coalescing;
        }

        return !ReferenceEquals(objA: side, objB: handle) && continuation.IsHandle(operation: side) ? side : null;
    }

    // A declaration or an assignment can store a conditional, a null coalescing, or a switch expression in
    // a local variable. An assignment can also store one in the parameter of the handle. When the handle is
    // one of the values that the expression can give, the result is the expression. The variable gets one of
    // those values, thus that store is the use of the handle to examine. In each other case, the result is
    // the handle.
    private static IOperation StoredValue(Continuation continuation, IOperation handle)
    {
        IOperation value = handle;

        while (Choice(value: value) is { } choice)
        {
            value = choice;
        }

        bool isStored =
            OperationTree.User(operation: value) switch
            {
                IVariableInitializerOperation => true,
                ISimpleAssignmentOperation { IsRef: false } assignment =>
                    assignment.Target is ILocalReferenceOperation
                    || continuation.IsHandleParameter(operation: assignment.Target),
                _ => false
            };

        return isStored ? value : handle;
    }

    // The expression that can give the value as its result. That is a conditional for a branch, a null
    // coalescing for an operand, or a switch expression for the value of an arm. The condition of a
    // conditional and the value that a switch expression tests are not results.
    private static IOperation? Choice(IOperation value) =>
        OperationTree.User(operation: value) switch
        {
            IConditionalOperation choice when !OperationTree.Same(first: choice.Condition, second: value) => choice,
            ICoalesceOperation choice => choice,
            ISwitchExpressionArmOperation arm when OperationTree.Same(first: arm.Value, second: value) => arm.Parent,
            _ => null
        };

    // The first variable that a pattern of the test declares for the handle and that does not keep the
    // handle, as text for the message. Each arm of a switch tests the same value.
    private static string? StoredByPattern(Continuation continuation, IOperation test)
    {
        IEnumerable<IPatternOperation> patterns =
            test switch
            {
                IIsPatternOperation isPattern => [isPattern.Pattern],
                ISwitchExpressionOperation choice => choice.Arms.Select(selector: static arm => arm.Pattern),
                ISwitchOperation choice =>
                    choice.Cases.SelectMany(selector: static section => section.Clauses)
                        .OfType<IPatternCaseClauseOperation>()
                        .Select(selector: static clause => clause.Pattern),
                _ => []
            };

        return patterns.SelectMany(selector: OperationTree.TestedValueVariables)
            .Where(
                predicate: variable =>
                    !continuation.KeepsTheHandle(local: variable.Local, write: variable.Pattern.Syntax))
            .Select(selector: static variable => $"is stored in {variable.Local.Name}")
            .FirstOrDefault();
    }

    // The next step of a base gets the handle as the argument of a continuation, which is the purpose of
    // the handle. A different method is code that the analyzer does not read.
    private static string? ArgumentTo(Continuation continuation, IInvocationOperation call) =>
        call.TargetMethod.MethodKind == MethodKind.DelegateInvoke
        && continuation.Symbols.IsContinuation(type: call.TargetMethod.ContainingType)
            ? null
            : $"is given to {call.TargetMethod.Name}";

    // Stage.From keeps its function and calls it in Advance, and the function returns the handle for
    // the subsequent step. That is how a base with a base of its own makes a stage.
    private static bool IsInStageBody(Continuation continuation, IOperation operation) =>
        OperationTree.Owner(operation: operation) is IAnonymousFunctionOperation function
        && !ReferenceEquals(objA: function, objB: continuation.Function)
        && Receiver(function: function) is (var method, _)
        && continuation.Symbols.IsStageFrom(method: method);

    // The first function around the reference that can run after the continuation returns, as text for
    // the message. Null if each function around the reference runs before its call returns.
    private static string? Captor(Continuation continuation, IOperation reference) =>
        Captor(continuation: continuation, place: reference, examined: []);

    private static string? Captor(Continuation continuation, IOperation place, HashSet<IMethodSymbol> examined)
    {
        for (IOperation? function = OperationTree.Owner(operation: place);
             function is not null && !ReferenceEquals(objA: function, objB: continuation.Function);
             function = OperationTree.Owner(operation: function))
        {
            // A local function runs where the code uses it, and not where the code declares it. A call in
            // the local function itself gives no new location, thus the search ends.
            if (function is ILocalFunctionOperation local)
            {
                return examined.Add(item: local.Symbol)
                    ? UsesOf(continuation: continuation, local: local.Symbol, examined: examined)
                    : null;
            }

            if (function is not IAnonymousFunctionOperation lambda)
            {
                continue;
            }

            if (Receiver(function: lambda) is not (var method, var parameter))
            {
                return "is in a lambda that is not an argument";
            }

            if (!RunsBeforeReturn(continuation: continuation, method: method, parameter: parameter))
            {
                return
                    $"is in a lambda that is given to {method.Name}, which can call it after the continuation returns";
            }
        }

        return null;
    }

    // The first use of a local function that can run it after the continuation returns, as text for the
    // message. A call by its name runs it at the call. A delegate from it runs where the delegate goes, as
    // a lambda does.
    private static string? UsesOf(Continuation continuation, IMethodSymbol local, HashSet<IMethodSymbol> examined)
    {
        foreach (IOperation use in continuation.Operations)
        {
            string? reason =
                use switch
                {
                    IInvocationOperation call when IsLocal(method: call.TargetMethod, local: local) =>
                        Captor(continuation: continuation, place: call, examined: examined),
                    IMethodReferenceOperation reference when IsLocal(method: reference.Method, local: local) =>
                        DelegateFrom(
                            continuation: continuation,
                            reference: reference,
                            name: local.Name,
                            examined: examined),
                    _ => null
                };

            if (reason is not null)
            {
                return reason;
            }
        }

        return null;
    }

    // The reference is the method group of the local function with that name.
    private static string? DelegateFrom(
        Continuation continuation,
        IOperation reference,
        string name,
        HashSet<IMethodSymbol> examined) =>
        KeptDelegate(continuation: continuation, group: reference, source: $"the local function {name}")
        ?? Captor(continuation: continuation, place: reference, examined: examined);

    // A delegate from a method group runs where the delegate goes, as a lambda does. This gives the text for
    // a delegate that can run after the continuation returns. Null if the receiver of the delegate calls it
    // before the receiver returns.
    private static string? KeptDelegate(Continuation continuation, IOperation group, string source)
    {
        if (Receiver(function: group) is not (var method, var parameter))
        {
            return $"is in {source}, which is used as a value that is not an argument";
        }

        return RunsBeforeReturn(continuation: continuation, method: method, parameter: parameter)
            ? null
            : $"is in {source}, which {method.Name} gets and can call after the continuation returns";
    }

    // A generic local function has a different symbol at each call. Its OriginalDefinition is the symbol that
    // the code declares.
    private static bool IsLocal(IMethodSymbol method, IMethodSymbol local) =>
        SymbolEqualityComparer.Default.Equals(x: method.OriginalDefinition, y: local.OriginalDefinition);

    // The method and the parameter that get a lambda as an argument, or null if the lambda is not an
    // argument.
    private static (IMethodSymbol Method, IParameterSymbol Parameter)? Receiver(IOperation function) =>
        OperationTree.User(operation: function) is IDelegateCreationOperation creation
        && OperationTree.User(operation: creation) is IArgumentOperation { Parameter: { } parameter } argument
            ? argument.Parent switch
            {
                IInvocationOperation call => (call.TargetMethod, parameter),
                IObjectCreationOperation { Constructor: { } constructor } => (constructor, parameter),
                _ => null
            }
            : null;

    // A lambda that holds the handle is safe when its receiver calls it before the receiver returns.
    // Such a receiver is a parameter with InstantHandle, a continuation, the function of Construct, or
    // a member on the list of names. Stage.From keeps its function, but that function is the documented
    // place for a handle, thus this method accepts it.
    private static bool RunsBeforeReturn(Continuation continuation, IMethodSymbol method, IParameterSymbol parameter) =>
        HasInstantHandle(method: method, parameter: parameter)
        || continuation.Symbols.IsContinuation(type: parameter.Type)
        || continuation.Symbols.IsConstruct(method: method)
        || continuation.Symbols.IsStageFrom(method: method)
        || continuation.Symbols.IsInstantMember(method: method);

    // An override does not repeat the attribute of the member that it overrides, thus the search goes
    // up through the overridden members.
    private static bool HasInstantHandle(IMethodSymbol method, IParameterSymbol parameter)
    {
        for (IMethodSymbol? current = method.OriginalDefinition;
             current is not null;
             current = current.OverriddenMethod)
        {
            if (parameter.Ordinal < current.Parameters.Length
                && current.Parameters[parameter.Ordinal].GetAttributes().Any(predicate: IsInstantHandle))
            {
                return true;
            }
        }

        return false;
    }

    // The attribute by its name, because the analyzer has no reference to JetBrains.Annotations, and a
    // project can declare the attribute in its own code.
    private static bool IsInstantHandle(AttributeData attribute) =>
        attribute.AttributeClass is
        {
            Name: "InstantHandleAttribute",
            ContainingNamespace:
            {
                Name: "Annotations",
                ContainingNamespace: { Name: "JetBrains", ContainingNamespace.IsGlobalNamespace: true }
            }
        };
}
