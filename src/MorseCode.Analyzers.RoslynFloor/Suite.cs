using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;
using MorseCode.Analyzers.CodeFixes;

namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     A sample with the analyzers and the code fixes that the program runs on
///     it.
/// </summary>
/// <remarks>
///     Each suite compiles as a project of its own. Thus, the analyzers of one
///     package do not examine the sample of a different package.
/// </remarks>
/// <param name="name">The name of the package that the suite examines.</param>
/// <param name="text">The source of the sample.</param>
/// <param name="analyzers">The analyzers that run on the sample.</param>
/// <param name="providers">The code fixes that run on the reports.</param>
internal sealed class Suite(
    in string name,
    in string text,
    in ImmutableArray<DiagnosticAnalyzer> analyzers,
    in ImmutableArray<CodeFixProvider> providers)
{
    /// <summary>Gets the name of the package that the suite examines.</summary>
    public string Name { get; } = name;

    /// <summary>Gets the source of the sample.</summary>
    public string Text { get; } = text;

    /// <summary>Gets the analyzers that run on the sample.</summary>
    public ImmutableArray<DiagnosticAnalyzer> Analyzers { get; } = analyzers;

    /// <summary>Gets the code fixes that run on the reports.</summary>
    public ImmutableArray<CodeFixProvider> Providers { get; } = providers;

    /// <summary>
    ///     Gives the suite of the analyzers and the code fixes of
    ///     MorseCode.Analyzers.
    /// </summary>
    /// <param name="text">The source of the sample.</param>
    /// <returns>The suite.</returns>
    public static Suite OfMorseCodeAnalyzers(string text) =>
        new(
            name: "MorseCode.Analyzers",
            text: text,
            analyzers:
            [
                new NamedArgumentOrderAnalyzer(),
                new ExplicitCastAnalyzer(),
                new PrimaryConstructorParameterAnalyzer()
            ],
            providers: [new NamedArgumentOrderCodeFixProvider(), new PrimaryConstructorParameterCodeFixProvider()]);
}
