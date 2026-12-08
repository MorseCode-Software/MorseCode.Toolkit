using System;
using System.Collections.Immutable;
using MorseCode.StagedConstruction.Analyzers;

namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     The Roslyn that this program must run, and the suites that it runs.
/// </summary>
/// <remarks>
///     Each program of the floor has a different copy of this class. This program
///     runs Roslyn 4.4, which is the Roslyn that the analyzers and the code fixes
///     reference. It compiles the samples in C# 11. The suites are those of
///     MorseCode.Analyzers and of the continuation analyzer of
///     MorseCode.StagedConstruction.
/// </remarks>
internal static class Floor
{
    /// <summary>
    ///     The version of the Roslyn assemblies that must run. A change of the
    ///     Roslyn of the project is a change here.
    /// </summary>
    public static readonly Version Roslyn = new(major: 4, minor: 4, build: 0, revision: 0);

    /// <summary>The suites that the program runs.</summary>
    public static readonly ImmutableArray<Suite> Suites =
    [
        Suite.OfMorseCodeAnalyzers(text: Sample.Text),
        new(
            name: "MorseCode.StagedConstruction.Analyzers",
            text: ContinuationSample.Text,
            analyzers: [new ContinuationAnalyzer()],
            providers: [])
    ];
}
