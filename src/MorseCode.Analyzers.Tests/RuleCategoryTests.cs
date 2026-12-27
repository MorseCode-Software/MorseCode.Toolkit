using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.Diagnostics;
using TUnit.Assertions;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace MorseCode.Analyzers.Tests;

/// <summary>
///     Reads the category of each rule of the package.
/// </summary>
internal sealed class RuleCategoryTests
{
    // The rules for style of the .NET SDK have the category Style. Many repositories have one line in .editorconfig for
    // that category, and that line also changed the severity of each rule here. Thus, the rules have a category of their
    // own.
    [Test]
    public async Task EachRuleIsInTheCategoryOfThePackage()
    {
        IReadOnlyList<DiagnosticAnalyzer> analyzers =
        [
            new NamedArgumentOrderAnalyzer(),
            new ExplicitCastAnalyzer(),
            new PrimaryConstructorParameterAnalyzer()
        ];

        await Assert.That(
                analyzers.SelectMany(selector: static analyzer => analyzer.SupportedDiagnostics)
                    .Select(selector: static rule => (rule.Id, rule.Category)))
            .IsEquivalentTo(
                expected: [("MC0001", "MorseCode"), ("MC0002", "MorseCode"), ("MC0003", "MorseCode")],
                ordering: CollectionOrdering.Matching);
    }
}
