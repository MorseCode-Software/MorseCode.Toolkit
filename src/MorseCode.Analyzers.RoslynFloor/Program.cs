using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     Runs the analyzers and the code fixes of the toolkit on the oldest Roslyn
///     that they support.
/// </summary>
/// <remarks>
///     <para>
///         The analyzer tests run on a later Roslyn, as the compiler of a user is.
///         This project references the Roslyn that the analyzers compile against.
///         For each <see cref="Suite" /> of <see cref="Floor.Suites" />, the program
///         compiles the sample with that compiler. It then runs each analyzer, each
///         fix that a provider offers, and each fix of all reports. The suites are
///         MorseCode.Analyzers and the continuation analyzer of
///         MorseCode.StagedConstruction. A second project runs the same program on
///         Roslyn 4.8, with a part of the sample of MorseCode.Analyzers in C# 12.
///         MC0003 has nothing to report in C# 11. Each project gives its Roslyn
///         and its suites in <see cref="Floor" />.
///     </para>
///     <para>
///         The program fails when an analyzer or a provider throws, and when the
///         reports are not those that the sample marks. It fails when the result of
///         a fix does not compile. It also fails when the Roslyn that runs is not
///         <see cref="Floor.Roslyn" />. Run it with
///         <c>dotnet cake --target=Verify-Roslyn-Floor</c>.
///     </para>
/// </remarks>
// ReSharper disable once MemberCanBeFileLocal - The entry point, which the runtime finds, and not a caller in this file.
internal static partial class Program
{
    // A fix of all reports with one of these keys also takes each report whose fix has a different key. The
    // second key of MC0001 moves each argument list that the fix can move, also where the evaluation stays.
    private static readonly ImmutableArray<string> KeysThatTakeEachFix = ["MC0001.ChangesEvaluationOrder"];

    private static async Task<int> Main()
    {
        List<string> failures = [.. RoslynFailures()];

        foreach (Suite suite in Floor.Suites)
        {
            Console.WriteLine(value: $"{suite.Name}:");

            failures.AddRange(
                collection: (await SampleFailures(suite: suite).ConfigureAwait(continueOnCapturedContext: false))
                .Select(selector: failure => $"{suite.Name}: {failure}"));
        }

        foreach (string failure in failures)
        {
            Console.WriteLine(value: $"FAILED: {failure}");
        }

        Console.WriteLine(
            value: failures.Count == 0
                ? "Passed: the analyzers and the code fixes run on this Roslyn."
                : $"Failed: {failures.Count} failure(s).");

        return failures.Count == 0 ? 0 : 1;
    }

    // The Roslyn that runs must be the Roslyn of this program. On the floor, that is the Roslyn that the analyzers
    // and the code fixes reference. A later Roslyn in the project makes the run pass and shows nothing.
    private static IEnumerable<string> RoslynFailures()
    {
        IEnumerable<Assembly> shipped =
            Floor.Suites.SelectMany(
                    selector: static suite =>
                        suite.Analyzers.Select(selector: static analyzer => analyzer.GetType().Assembly)
                            .Concat(
                                second: suite.Providers.Select(
                                    selector: static provider => provider.GetType().Assembly)))
                .Distinct();

        IEnumerable<AssemblyName> references =
            shipped
                .SelectMany(selector: static assembly => assembly.GetReferencedAssemblies())
                .Where(
                    predicate: static name =>
                        (name.Name ?? string.Empty).StartsWith(
                            value: "Microsoft.CodeAnalysis",
                            comparisonType: StringComparison.Ordinal))
                .GroupBy(keySelector: static name => name.FullName)
                .Select(selector: static group => group.First());

        foreach (AssemblyName reference in references)
        {
            Version? running = Assembly.Load(assemblyRef: reference).GetName().Version;

            Console.WriteLine(
                value: $"{reference.Name} {running} runs, and the package references {reference.Version}.");

            if (running != Floor.Roslyn)
            {
                yield return $"{reference.Name} {running} runs, and not the {Floor.Roslyn} of this program.";
            }
        }
    }

    private static async Task<IReadOnlyList<string>> SampleFailures(Suite suite)
    {
        LanguageVersion language = LanguageVersion.Default.MapSpecifiedToEffectiveVersion();

        Console.WriteLine(value: $"The sample compiles as {language}.");

        using AdhocWorkspace workspace = new();

        Document document =
            workspace.AddProject(
                    projectInfo: ProjectInfo.Create(
                        id: ProjectId.CreateNewId(),
                        version: VersionStamp.Default,
                        name: "Sample",
                        assemblyName: "Sample",
                        language: LanguageNames.CSharp,
                        compilationOptions: new CSharpCompilationOptions(
                            outputKind: OutputKind.DynamicallyLinkedLibrary,
                            nullableContextOptions: NullableContextOptions.Enable),
                        parseOptions: new CSharpParseOptions(languageVersion: language),
                        metadataReferences: PlatformReferences()))
                .AddDocument(name: "Sample.cs", text: SourceText.From(text: suite.Text));

        Compilation? compilation =
            await document.Project.GetCompilationAsync().ConfigureAwait(continueOnCapturedContext: false);

        if (compilation is null)
        {
            return ["The sample has no compilation."];
        }

        if (FirstError(compilation: compilation) is { } error)
        {
            return [$"The sample does not compile: {error}"];
        }

        ImmutableArray<Diagnostic> found =
            await compilation.WithAnalyzers(analyzers: suite.Analyzers)
                .GetAnalyzerDiagnosticsAsync()
                .ConfigureAwait(continueOnCapturedContext: false);

        Diagnostic[] reports = [.. found.OrderBy(keySelector: static report => report.Location.SourceSpan.Start)];
        Expected[] expected = [.. Expectations(text: suite.Text)];
        ExpectedAt[] expectedAt = [.. ExpectationsAt(text: suite.Text)];

        foreach (Diagnostic report in reports)
        {
            Console.WriteLine(value: $"{report.Id} {PositionOf(report: report)}: {report.GetMessage()}");
        }

        Console.WriteLine(value: $"Reports: {Counts(ids: reports.Select(selector: static report => report.Id))}.");

        List<string> failures =
        [
            .. ReportFailures(suite: suite, reports: reports, expected: expected, expectedAt: expectedAt)
        ];

        // For each provider, the keys of the fixes that it offers for each of its reports.
        Dictionary<CodeFixProvider, List<IReadOnlyList<string?>>> keys =
            suite.Providers.ToDictionary(
                keySelector: static provider => provider,
                elementSelector: static _ => new List<IReadOnlyList<string?>>());

        foreach (Diagnostic report in reports)
        {
            foreach (CodeFixProvider provider in suite.Providers.Where(
                         predicate: provider => provider.FixableDiagnosticIds.Contains(item: report.Id)))
            {
                (IReadOnlyList<string?> offered, IReadOnlyList<string> fixFailures) =
                    await FixFailures(
                            document: document,
                            provider: provider,
                            report: report,
                            expectsFix: expected.Any(
                                            predicate: mark =>
                                                mark.Line == LineOf(report: report)
                                                && mark.Id == report.Id
                                                && mark.Fix)
                                        || expectedAt.Any(predicate: mark => mark.Fix && mark.Marks(report: report)))
                        .ConfigureAwait(continueOnCapturedContext: false);

                keys[key: provider].Add(item: offered);
                failures.AddRange(collection: fixFailures);
            }
        }

        int fixes =
            keys.Values.SelectMany(selector: static offered => offered).Sum(selector: static report => report.Count);

        Console.WriteLine(value: $"Fixes offered: {fixes}.");

        foreach (CodeFixProvider provider in suite.Providers)
        {
            string?[] offered = [.. keys[key: provider].SelectMany(selector: static report => report).Distinct()];

            // A provider that offered no fix runs with the identifier of its rule as the key. Then the fix of
            // all reports has nothing to change.
            foreach (string? key in offered.Length > 0 ? offered : [provider.FixableDiagnosticIds[index: 0]])
            {
                int taken =
                    keys[key: provider]
                        .Count(predicate: report => report.Any(predicate: fix => Takes(key: key, offered: fix)));

                failures.AddRange(
                    collection: await FixAllFailures(
                            document: document,
                            analyzers: suite.Analyzers,
                            provider: provider,
                            reports:
                            [
                                .. reports.Where(
                                    predicate: report => provider.FixableDiagnosticIds.Contains(item: report.Id))
                            ],
                            key: key,
                            taken: taken)
                        .ConfigureAwait(continueOnCapturedContext: false));
            }
        }

        return failures;
    }

    // The reports must be those that the sample marks, and each must have the identifier of a rule of the
    // package. A report with a different identifier is AD0001, which the compiler gives when an analyzer throws.
    // A mark with a position takes the report at that position, and its message must hold the text of the mark.
    // The marks of a line are for the other reports. The compiler gives one report for two equal reports. Thus,
    // two equal marks with a position find one report.
    private static IEnumerable<string> ReportFailures(
        Suite suite,
        IReadOnlyList<Diagnostic> reports,
        IEnumerable<Expected> expected,
        IReadOnlyList<ExpectedAt> expectedAt)
    {
        string[] rules =
        [
            .. suite.Analyzers.SelectMany(
                selector: static analyzer => analyzer.SupportedDiagnostics.Select(selector: static rule => rule.Id))
        ];

        string[] actual =
        [
            .. reports.Where(predicate: report => !expectedAt.Any(predicate: mark => mark.Marks(report: report)))
                .Select(selector: static report => $"{report.Id} on line {LineOf(report: report)}")
        ];

        string[] marked = [.. expected.Select(selector: static mark => $"{mark.Id} on line {mark.Line}")];

        return reports
            .Where(predicate: report => !rules.Contains(value: report.Id))
            .Select(
                selector: static report =>
                    $"{report.Id} {PositionOf(report: report)} is not a rule of the package: "
                    + report.GetMessage())
            .Concat(
                second: expectedAt.SelectMany(
                    selector: mark => reports.FirstOrDefault(predicate: mark.Marks) is { } report
                        ? MessageFailures(mark: mark, report: report)
                        : [$"The sample marks {mark}, and the analyzers do not report it."]))
            .Concat(
                second: Without(items: marked, taken: actual)
                    .Select(
                        selector: static mark => $"The sample marks {mark}, and the analyzers do not report it."))
            .Concat(
                second: Without(items: actual, taken: marked)
                    .Select(
                        selector: static report =>
                            $"The analyzers report {report}, and the sample does not mark it."));
    }

    private static IEnumerable<string> MessageFailures(ExpectedAt mark, Diagnostic report) =>
        report.GetMessage().Contains(value: mark.Message, comparisonType: StringComparison.Ordinal)
            ? []
            : [$"The analyzers report {mark} with the message '{report.GetMessage()}', and not '{mark.Message}'."];

    // The fixes that a provider offers for one report. Each result must compile. The equivalence keys of the
    // fixes come back too, because a fix of all reports needs the key of a fix that the provider offered.
    private static async Task<(IReadOnlyList<string?> Offered, IReadOnlyList<string> Failures)> FixFailures(
        Document document,
        CodeFixProvider provider,
        Diagnostic report,
        bool expectsFix)
    {
        string where = $"{report.Id} on line {LineOf(report: report)}";
        List<CodeAction> actions = [];
        List<string> failures = [];

        try
        {
            await provider.RegisterCodeFixesAsync(
                    context: new CodeFixContext(
                        document: document,
                        diagnostic: report,
                        registerCodeFix: (action, _) => actions.Add(item: action),
                        cancellationToken: CancellationToken.None))
                .ConfigureAwait(continueOnCapturedContext: false);

            foreach (CodeAction action in actions)
            {
                if (await ErrorAfter(document: document.Id, action: action)
                        .ConfigureAwait(continueOnCapturedContext: false) is { } error)
                {
                    failures.Add(item: $"The result of '{action.Title}' for {where} does not compile: {error}");
                }
            }
        }
        catch (Exception exception)
        {
            failures.Add(item: $"The provider of {where} throws {exception.GetType().Name}: {exception.Message}");
        }

        if (expectsFix != actions.Count > 0)
        {
            failures.Add(
                item: expectsFix
                    ? $"The sample marks a fix for {where}, and the provider offers none."
                    : $"The provider offers a fix for {where}, and the sample does not mark one.");
        }

        return ([.. actions.Select(selector: static action => action.EquivalenceKey)], failures);
    }

    // True when a fix of all reports with the key takes a report that has a fix with the offered key.
    private static bool Takes(string? key, string? offered) =>
        offered == key || (key is not null && KeysThatTakeEachFix.Contains(item: key));

    // The fix of all reports of a provider, with one equivalence key. The result must compile. The reports that
    // it takes must be gone, and each other report must stay.
    private static async Task<IReadOnlyList<string>> FixAllFailures(
        Document document,
        ImmutableArray<DiagnosticAnalyzer> analyzers,
        CodeFixProvider provider,
        ImmutableArray<Diagnostic> reports,
        string? key,
        int taken)
    {
        string what = $"The fix of all {provider.FixableDiagnosticIds[index: 0]} with the key {key}";

        if (provider.GetFixAllProvider() is not { } fixAll)
        {
            return [$"{what} does not exist."];
        }

        try
        {
            CodeAction? action =
                await fixAll.GetFixAsync(
                        fixAllContext: new FixAllContext(
                            document: document,
                            codeFixProvider: provider,
                            scope: FixAllScope.Document,
                            codeActionEquivalenceKey: key,
                            diagnosticIds: provider.FixableDiagnosticIds,
                            fixAllDiagnosticProvider: new Reports(found: reports),
                            cancellationToken: CancellationToken.None))
                    .ConfigureAwait(continueOnCapturedContext: false);

            if (action is null)
            {
                return [$"{what} gives no action."];
            }

            Solution changed = await Changed(action: action).ConfigureAwait(continueOnCapturedContext: false);

            Compilation? compilation =
                changed.GetDocument(documentId: document.Id) is { } result
                    ? await result.Project.GetCompilationAsync().ConfigureAwait(continueOnCapturedContext: false)
                    : null;

            if (compilation is null)
            {
                return [$"{what} has no compilation."];
            }

            if (FirstError(compilation: compilation) is { } error)
            {
                return [$"{what} does not compile: {error}"];
            }

            ImmutableArray<Diagnostic> after =
                await compilation.WithAnalyzers(analyzers: analyzers)
                    .GetAnalyzerDiagnosticsAsync()
                    .ConfigureAwait(continueOnCapturedContext: false);

            int left = after.Count(predicate: report => provider.FixableDiagnosticIds.Contains(item: report.Id));

            Console.WriteLine(
                value: $"{what}: {reports.Length} report(s), {taken} that it takes, {left} report(s) left.");

            return left != reports.Length - taken
                ? [$"{what} leaves {left} of {reports.Length} reports, and must leave {reports.Length - taken}."]
                : [];
        }
        catch (Exception exception)
        {
            return [$"{what} throws {exception.GetType().Name}: {exception.Message}"];
        }
    }

    // The first compiler error of the project after a fix, or null when the result compiles.
    private static async Task<Diagnostic?> ErrorAfter(DocumentId document, CodeAction action)
    {
        Solution changed = await Changed(action: action).ConfigureAwait(continueOnCapturedContext: false);

        Compilation? compilation =
            changed.GetDocument(documentId: document) is { } result
                ? await result.Project.GetCompilationAsync().ConfigureAwait(continueOnCapturedContext: false)
                : null;

        return compilation is null ? null : FirstError(compilation: compilation);
    }

    private static async Task<Solution> Changed(CodeAction action)
    {
        ImmutableArray<CodeActionOperation> operations =
            await action.GetOperationsAsync(cancellationToken: CancellationToken.None)
                .ConfigureAwait(continueOnCapturedContext: false);

        return operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
    }

    private static Diagnostic? FirstError(Compilation compilation) =>
        compilation.GetDiagnostics()
            .FirstOrDefault(predicate: static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    // The marks of the sample. A mark is for the line after it.
    private static IEnumerable<Expected> Expectations(string text) =>
        text.Split(separator: '\n')
            .Select(selector: static (line, index) => (Text: line.Trim(), Line: index + 2))
            .Where(
                predicate: static line =>
                    line.Text.StartsWith(value: Sample.Mark, comparisonType: StringComparison.Ordinal))
            .SelectMany(
                selector: static line =>
                    line.Text[Sample.Mark.Length..]
                        .Replace(oldValue: "*/", newValue: string.Empty)
                        .Split(separator: ' ', options: StringSplitOptions.RemoveEmptyEntries)
                        .Select(
                            selector: mark => new Expected(
                                line: line.Line,
                                id: mark.Replace(oldValue: "+fix", newValue: string.Empty),
                                fix: mark.EndsWith(value: "+fix", comparisonType: StringComparison.Ordinal))));

    // The marks of the sample that give a position. A mark is for the first token after it. Other marks with a
    // position can come between the mark and that token.
    private static IEnumerable<ExpectedAt> ExpectationsAt(string text)
    {
        TextLineCollection lines = SourceText.From(text: text).Lines;

        return MarkAt()
            .Matches(input: text)
            .Select(
                selector: match => (
                    Match: match,
                    Position: lines.GetLinePosition(
                        position: match.Index + match.Length + match.Groups[groupname: "gap"].Length)))
            .Select(
                selector: static found => new ExpectedAt(
                    line: found.Position.Line + 1,
                    column: found.Position.Character + 1,
                    id: found.Match.Groups[groupname: "id"].Value,
                    fix: found.Match.Groups[groupname: "fix"].Success,
                    message: found.Match.Groups[groupname: "message"].Value));
    }

    // A mark with a position, such as `/* at: MC1007 "is stored in next" */`. The `gap` group is a lookahead.
    // Thus, the expression also finds the mark after it.
    [GeneratedRegex(
        pattern: """
                 /\*[ ]at:[ ]
                 (?<id>[A-Z]+[0-9]+)
                 (?<fix>\+fix)?
                 (?:[ ]"(?<message>[^"]*)")?
                 [ ]\*/
                 (?=(?<gap>(?:\s|/\*[ ]at:[ ][^*]*\*/)*))
                 """,
        options: RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex MarkAt();

    // The items without one item for each item of taken. Thus, two equal reports need two equal marks.
    private static IEnumerable<string> Without(IEnumerable<string> items, IEnumerable<string> taken)
    {
        List<string> rest = [.. taken];

        return [.. items.Where(predicate: item => !rest.Remove(item: item))];
    }

    private static int LineOf(Diagnostic report) => report.Location.GetLineSpan().StartLinePosition.Line + 1;

    private static int ColumnOf(Diagnostic report) => report.Location.GetLineSpan().StartLinePosition.Character + 1;

    private static string PositionOf(Diagnostic report) =>
        $"on line {LineOf(report: report)}, column {ColumnOf(report: report)}";

    private static string Counts(IEnumerable<string> ids) =>
        string.Join(
            separator: ", ",
            values: ids.GroupBy(keySelector: static id => id)
                .OrderBy(keySelector: static group => group.Key, comparer: StringComparer.Ordinal)
                .Select(selector: static group => $"{group.Count()} {group.Key}"));

    // The assemblies of the runtime that runs the program, which the sample compiles against.
    private static IEnumerable<MetadataReference> PlatformReferences() =>
        (AppContext.GetData(name: "TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
        .Split(separator: Path.PathSeparator, options: StringSplitOptions.RemoveEmptyEntries)
        .Select(selector: static path => MetadataReference.CreateFromFile(path: path));

    // A report that the sample marks: the line, the identifier of the rule, and if the provider must offer a fix.
    private sealed class Expected(in int line, in string id, in bool fix)
    {
        public int Line { get; } = line;

        public string Id { get; } = id;

        public bool Fix { get; } = fix;
    }

    // A report that the sample marks at a position. The mark has the line and the column where the report starts,
    // and the identifier of the rule. It also has a text that the message must hold, and if the provider must
    // offer a fix.
    private sealed class ExpectedAt(in int line, in int column, in string id, in bool fix, in string message)
    {
        private readonly int line = line;
        private readonly int column = column;
        private readonly string id = id;

        public bool Fix { get; } = fix;

        public string Message { get; } = message;

        public bool Marks(Diagnostic report) =>
            report.Id == this.id && LineOf(report: report) == this.line && ColumnOf(report: report) == this.column;

        public override string ToString() => $"{this.id} on line {this.line}, column {this.column}";
    }

    // The reports that a fix of all reports takes, which are those of the analyzers on the sample.
    private sealed class Reports(in ImmutableArray<Diagnostic> found) : FixAllContext.DiagnosticProvider
    {
        private readonly ImmutableArray<Diagnostic> found = found;

        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(
            Document document,
            CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(result: this.found);

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(
            Project project,
            CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(result: []);

        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(
            Project project,
            CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(result: this.found);
    }
}
