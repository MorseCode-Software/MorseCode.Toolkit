using System;
using System.Collections.Immutable;

namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     The Roslyn that this program must run, and the suites that it runs.
/// </summary>
/// <remarks>
///     Each program of the floor has a different copy of this class. This program
///     runs Roslyn 4.8, which is the first Roslyn with C# 12. It compiles the
///     sample and a part in C# 12 that MC0003 reports.
/// </remarks>
internal static class Floor
{
    /// <summary>
    ///     The version of the Roslyn assemblies that must run. A change of the
    ///     Roslyn of the project is a change here.
    /// </summary>
    public static readonly Version Roslyn = new(major: 4, minor: 8, build: 0, revision: 0);

    /// <summary>The suites that the program runs.</summary>
    public static readonly ImmutableArray<Suite> Suites =
        [Suite.OfMorseCodeAnalyzers(text: Sample.Text + "\n" + SampleCSharp12.Text)];
}
