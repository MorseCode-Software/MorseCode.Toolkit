using System;

namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     The Roslyn that this program must run, and the code that it compiles.
/// </summary>
/// <remarks>
///     Each program of the floor has a different copy of this class. This program
///     runs Roslyn 4.4, which is the Roslyn that the analyzers and the code fixes
///     reference. It compiles the sample in C# 11.
/// </remarks>
internal static class Floor
{
    /// <summary>
    ///     The version of the Roslyn assemblies that must run. A change of the
    ///     Roslyn of the project is a change here.
    /// </summary>
    public static readonly Version Roslyn = new(major: 4, minor: 4, build: 0, revision: 0);

    /// <summary>The source that the program compiles.</summary>
    public const string Text = Sample.Text;
}
