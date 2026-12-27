using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace MorseCode.Analyzers;

/// <summary>
///     Reports a call whose arguments are not in the order of the parameters of
///     the method, when one or more arguments have a name.
/// </summary>
/// <remarks>
///     <para>
///         C# accepts named arguments in any order. MorseCode Software writes them in
///         the order of the definition, thus a reader can compare a call with the
///         method from top to bottom.
///     </para>
///     <para>
///         The analyzer examines calls of methods, local functions, and delegates. It
///         also examines the calls of constructors by new, by base, and by the base
///         type of a primary constructor. It also examines the arguments of an
///         indexer and the constructor arguments of an attribute. It reads the
///         argument list of the source.
///         Thus, an optional parameter that a call leaves out, and a call that the
///         compiler makes, such as for an interpolated string, give no report.
///     </para>
///     <para>
///         A handler of an interpolated string can take the value of a later
///         parameter. The compiler does not accept a call in the order of such
///         parameters. Thus, the analyzer gives no report for it.
///     </para>
///     <para>
///         The analyzer uses nullable types and not Maybe, because it runs in the
///         compiler, which loads only Roslyn and the analyzer.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
// ReSharper disable once InheritdocConsiderUsage - The summary of DiagnosticAnalyzer does not say which rule this analyzer reports.
public sealed class NamedArgumentOrderAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    ///     The rule that this analyzer reports. The release tracking of the Roslyn
    ///     rules (RS2002) finds a rule only in a field, made by a new that names its
    ///     type.
    /// </summary>
    private static readonly DiagnosticDescriptor Rule =
        // ReSharper disable once ArrangeObjectCreationWhenTypeEvident - The release tracking of the Roslyn 4.4 rules (RS2002) finds a rule only where the new names its type.
        new DiagnosticDescriptor(
            id: "MC0001",
            title: "Named arguments are not in the order of the parameters",
            messageFormat: "The arguments of {0} are not in the order of its parameters: {1}",
            category: "MorseCode",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Write the arguments of a call in the order of the parameters of its method, also when "
                         + "the arguments have names.",
            helpLinkUri: "https://morsecode-software.github.io/MorseCode.Toolkit/docs/named-argument-order.html");

    /// <summary>
    ///     The name of the property of a report that holds the order of the
    ///     parameters. MorseCode.Analyzers.CodeFixes reads it by this name.
    /// </summary>
    private const string OrderProperty = "Order";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(item: Rule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(analysisMode: GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterOperationAction(
            action: static operationContext =>
            {
                IInvocationOperation invocation = (IInvocationOperation)operationContext.Operation;
                Check(context: operationContext, method: invocation.TargetMethod, arguments: invocation.Arguments);
            },
            operationKinds: ImmutableArray.Create(item: OperationKind.Invocation));

        context.RegisterOperationAction(
            action: static operationContext =>
            {
                IObjectCreationOperation creation = (IObjectCreationOperation)operationContext.Operation;

                if (creation.Constructor is { } constructor)
                {
                    Check(context: operationContext, method: constructor, arguments: creation.Arguments);
                }
            },
            operationKinds: ImmutableArray.Create(item: OperationKind.ObjectCreation));

        // An indexer is a property reference with arguments. A property without parameters has no argument
        // list, and Check returns at once for it.
        context.RegisterOperationAction(
            action: static operationContext =>
            {
                IPropertyReferenceOperation reference = (IPropertyReferenceOperation)operationContext.Operation;

                Check(
                    context: operationContext,
                    target: reference.Property,
                    parameters: reference.Property.Parameters,
                    arguments: reference.Arguments);
            },
            operationKinds: ImmutableArray.Create(item: OperationKind.PropertyReference));

        // Roslyn 4.4, the oldest compiler that runs the package, has no operation for the constructor call of
        // an attribute. Thus, the analyzer reads the syntax and asks the semantic model for the constructor.
        context.RegisterSyntaxNodeAction(
            action: CheckAttribute,
            syntaxKinds: ImmutableArray.Create(item: SyntaxKind.Attribute));
    }

    private static void Check(
        OperationAnalysisContext context,
        IMethodSymbol method,
        ImmutableArray<IArgumentOperation> arguments) =>
        Check(context: context, target: method, parameters: method.Parameters, arguments: arguments);

    private static void Check(
        OperationAnalysisContext context,
        ISymbol target,
        ImmutableArray<IParameterSymbol> parameters,
        ImmutableArray<IArgumentOperation> arguments)
    {
        // The arguments as the source has them. A call that the compiler makes, such as for an interpolated
        // string, has the syntax of a different node, which has no argument list.
        BaseArgumentListSyntax? list =
            context.Operation.Syntax switch
            {
                InvocationExpressionSyntax invocation => invocation.ArgumentList,
                BaseObjectCreationExpressionSyntax creation => creation.ArgumentList,
                ConstructorInitializerSyntax initializer => initializer.ArgumentList,
                PrimaryConstructorBaseTypeSyntax baseType => baseType.ArgumentList,
                ElementAccessExpressionSyntax access => access.ArgumentList,
                ElementBindingExpressionSyntax binding => binding.ArgumentList,

                // An indexer in an object initializer, as in new Grid { [row: 1, column: 2] = 3 }.
                ImplicitElementAccessSyntax implicitAccess => implicitAccess.ArgumentList,
                _ => null
            };

        if (list is null || !list.Arguments.Any(predicate: static argument => argument.NameColon is not null))
        {
            return;
        }

        // The position of the parameter that the compiler binds each argument of the source to. The syntax of
        // the operation of an argument is the argument, or an expression in it. Parentheses, checked, unchecked,
        // and the null-forgiving operator have no operation of their own. Thus, the analyzer goes up from that
        // syntax to the argument around it, and keeps the argument only when it is in this list. The compiler
        // adds a value for an optional parameter that a call leaves out. That value has the syntax of the call
        // or of an outer argument, and the source does not have it.
        Dictionary<ArgumentSyntax, int> positions = [];

        foreach (IArgumentOperation operation in arguments)
        {
            if (operation.ArgumentKind != ArgumentKind.DefaultValue
                && operation.Parameter is { } parameter
                && operation.Syntax.FirstAncestorOrSelf<ArgumentSyntax>() is { } argument
                && argument.Parent == list
                && !positions.ContainsKey(key: argument))
            {
                positions.Add(key: argument, value: parameter.Ordinal);
            }
        }

        // A value that goes into a params array has no operation of its own. Thus, it takes the last parameter,
        // which is the params parameter.
        Report(
            report: context.ReportDiagnostic,
            target: target,
            parameters: parameters,
            list: list,
            ordinals:
            [
                .. list.Arguments.Select(
                    selector: argument =>
                        positions.TryGetValue(key: argument, value: out int ordinal) ? ordinal : parameters.Length - 1)
            ]);
    }

    private static void CheckAttribute(SyntaxNodeAnalysisContext context)
    {
        AttributeSyntax attribute = (AttributeSyntax)context.Node;

        if (attribute.ArgumentList is not { } list
            || context.SemanticModel.GetSymbolInfo(
                    attributeSyntax: attribute,
                    cancellationToken: context.CancellationToken)
                .Symbol is not IMethodSymbol constructor)
        {
            return;
        }

        // A name with an equals sign sets a property or a field, and not a parameter. The compiler puts those
        // after the arguments of the constructor, thus they are left out of the order.
        AttributeArgumentSyntax[] arguments =
        [
            .. list.Arguments.Where(predicate: static argument => argument.NameEquals is null)
        ];

        if (!arguments.Any(predicate: static argument => argument.NameColon is not null))
        {
            return;
        }

        ImmutableArray<IParameterSymbol> parameters = constructor.Parameters;

        Report(
            report: context.ReportDiagnostic,
            target: constructor,
            parameters: parameters,
            list: list,
            ordinals: [.. arguments.Select(selector: Ordinal)]);

        return;

        // An attribute binds a named argument by its name, and a positional argument by its position. A
        // positional value past the last parameter goes into a params array, which is the last parameter. A
        // constructor binds only when each name is the name of a parameter. Thus, the fallback for a name is a
        // guard, and no test can make it run.
        int Ordinal(AttributeArgumentSyntax argument, int position) =>
            argument.NameColon is { } name
                ? parameters.FirstOrDefault(predicate: parameter => parameter.Name == name.Name.Identifier.ValueText)
                      ?.Ordinal
                  ?? parameters.Length - 1
                : Math.Min(val1: position, val2: parameters.Length - 1);
    }

    private static void Report(
        Action<Diagnostic> report,
        ISymbol target,
        ImmutableArray<IParameterSymbol> parameters,
        SyntaxNode list,
        IReadOnlyList<int> ordinals)
    {
        bool inOrder =
            ordinals.Zip(second: ordinals.Skip(count: 1), resultSelector: static (first, next) => first <= next)
                .All(predicate: static ordered => ordered);

        if (inOrder || HasAHandlerBeforeItsArgument(parameters: parameters))
        {
            return;
        }

        // The position of each argument in the order of the parameters, as the index of the argument that goes
        // there. The sort is stable, thus the values of a params array keep their order. The code fix reads the
        // order from the report, thus it maps the arguments to the parameters as the rule does.
        string order = string.Join(
            separator: ",",
            values: Enumerable.Range(start: 0, count: ordinals.Count).OrderBy(keySelector: index => ordinals[index]));

        // The argument list, and not the whole call. A call on a long receiver, or a new with an initializer,
        // would mark text that the rule is not about.
        report(
            obj: Diagnostic.Create(
                descriptor: Rule,
                location: list.GetLocation(),
                properties: ImmutableDictionary.CreateRange(
                    items: [new KeyValuePair<string, string?>(key: OrderProperty, value: order)]),
                messageArgs:
                [
                    target.ToDisplayString(format: SymbolDisplayFormat.CSharpShortErrorMessageFormat),
                    string.Join(
                        separator: ", ",
                        values: parameters.Select(selector: static parameter => parameter.Name))
                ]));
    }

    // True when a handler of an interpolated string takes the value of a later parameter. The compiler refuses a
    // call that gives the string before that value (CS8950), thus a call cannot have the order of the parameters.
    // The compiler gives CS8947 on such a definition.
    private static bool HasAHandlerBeforeItsArgument(ImmutableArray<IParameterSymbol> parameters) =>
        parameters.Any(
            predicate: handler =>
                handler.GetAttributes()
                    .Where(predicate: static attribute => IsHandlerArgument(attribute: attribute.AttributeClass))
                    .SelectMany(selector: static attribute => attribute.ConstructorArguments)
                    .SelectMany(selector: NamesIn)
                    .Any(
                        predicate: name =>
                            parameters.Any(
                                predicate: parameter =>
                                    parameter.Ordinal > handler.Ordinal && parameter.Name == name)));

    // A library for an older framework declares the attribute itself, and more than one assembly can have it. The
    // compiler takes each one with this full name. Thus, the rule compares the name and not one symbol.
    private static bool IsHandlerArgument(ISymbol? attribute) =>
        attribute?.ToDisplayString()
        == "System.Runtime.CompilerServices.InterpolatedStringHandlerArgumentAttribute";

    // The names in an argument of the attribute, which is one string or an array of strings. The array can be null.
    private static IEnumerable<string?> NamesIn(TypedConstant argument) =>
        argument.Kind != TypedConstantKind.Array
            ? [argument.Value as string]
            : argument.IsNull
                ? []
                : argument.Values.Select(selector: static value => value.Value as string);
}
