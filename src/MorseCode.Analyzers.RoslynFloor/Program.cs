using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using MorseCode.Analyzers.CodeFixes;

namespace MorseCode.Analyzers.RoslynFloor;

/// <summary>
///     Runs the analyzers and the code fixes of MorseCode.Analyzers on the oldest
///     Roslyn that the package supports.
/// </summary>
/// <remarks>
///     <para>
///         The analyzer tests run on a later Roslyn, as the compiler of a user is.
///         This project references the Roslyn that the analyzers compile against.
///         The program compiles <see cref="Floor.Text" /> with that compiler. It
///         then runs each analyzer, each fix that a provider offers, and each fix
///         of all reports. A second project runs the same program on Roslyn 4.8,
///         with a part of the sample in C# 12. MC0003 has nothing to report in
///         C# 11. Each project gives its Roslyn and its code in
///         <see cref="Floor" />.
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
internal static class Program
{
    private static readonly ImmutableArray<DiagnosticAnalyzer> Analyzers =
    [
        new NamedArgumentOrderAnalyzer(),
        new ExplicitCastAnalyzer(),
        new PrimaryConstructorParameterAnalyzer()
    ];

    private static readonly ImmutableArray<CodeFixProvider> Providers =
    [
        new NamedArgumentOrderCodeFixProvider(),
        new PrimaryConstructorParameterCodeFixProvider()
    ];

    // A fix of all reports with one of these keys also takes each report whose fix has a different key. The
    // second key of MC0001 moves each argument list that the fix can move, also where the evaluation stays.
    private static readonly ImmutableArray<string> KeysThatTakeEachFix = ["MC0001.ChangesEvaluationOrder"];

    private static async Task<int> Main()
    {
        string[] failures =
        [
            .. RoslynFailures(),
            .. await SampleFailures().ConfigureAwait(continueOnCapturedContext: false)
        ];

        foreach (string failure in failures)
        {
            Console.WriteLine(value: $"FAILED: {failure}");
        }

        Console.WriteLine(
            value: failures.Length == 0
                ? "Passed: the analyzers and the code fixes run on this Roslyn."
                : $"Failed: {failures.Length} failure(s).");

        return failures.Length == 0 ? 0 : 1;
    }

    // The Roslyn that runs must be the Roslyn of this program. On the floor, that is the Roslyn that the analyzers
    // and the code fixes reference. A later Roslyn in the project makes the run pass and shows nothing.
    private static IEnumerable<string> RoslynFailures()
    {
        Assembly[] shipped =
        [
            typeof(NamedArgumentOrderAnalyzer).Assembly, typeof(NamedArgumentOrderCodeFixProvider).Assembly
        ];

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

    private static async Task<IReadOnlyList<string>> SampleFailures()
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
                .AddDocument(name: "Sample.cs", text: SourceText.From(text: Floor.Text));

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
            await compilation.WithAnalyzers(analyzers: Analyzers)
                .GetAnalyzerDiagnosticsAsync()
                .ConfigureAwait(continueOnCapturedContext: false);

        Diagnostic[] reports = [.. found.OrderBy(keySelector: static report => report.Location.SourceSpan.Start)];
        Expected[] expected = [.. Expectations(text: Floor.Text)];

        foreach (Diagnostic report in reports)
        {
            Console.WriteLine(value: $"{report.Id} line {LineOf(report: report)}: {report.GetMessage()}");
        }

        Console.WriteLine(value: $"Reports: {Counts(ids: reports.Select(selector: static report => report.Id))}.");

        List<string> failures = [.. ReportFailures(reports: reports, expected: expected)];

        // For each provider, the keys of the fixes that it offers for each of its reports.
        Dictionary<CodeFixProvider, List<IReadOnlyList<string?>>> keys =
            Providers.ToDictionary(
                keySelector: static provider => provider,
                elementSelector: static _ => new List<IReadOnlyList<string?>>());

        foreach (Diagnostic report in reports)
        {
            foreach (CodeFixProvider provider in Providers.Where(
                         predicate: provider => provider.FixableDiagnosticIds.Contains(item: report.Id)))
            {
                (IReadOnlyList<string?> offered, IReadOnlyList<string> fixFailures) =
                    await FixFailures(
                            document: document,
                            provider: provider,
                            report: report,
                            expectsFix: expected.Any(
                                predicate: mark =>
                                    mark.Line == LineOf(report: report) && mark.Id == report.Id && mark.Fix))
                        .ConfigureAwait(continueOnCapturedContext: false);

                keys[key: provider].Add(item: offered);
                failures.AddRange(collection: fixFailures);
            }
        }

        int fixes =
            keys.Values.SelectMany(selector: static offered => offered).Sum(selector: static report => report.Count);

        Console.WriteLine(value: $"Fixes offered: {fixes}.");

        foreach (CodeFixProvider provider in Providers)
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
    private static IEnumerable<string> ReportFailures(
        IReadOnlyList<Diagnostic> reports,
        IEnumerable<Expected> expected)
    {
        string[] rules =
        [
            .. Analyzers.SelectMany(
                selector: static analyzer => analyzer.SupportedDiagnostics.Select(selector: static rule => rule.Id))
        ];

        string[] actual =
            [.. reports.Select(selector: static report => $"{report.Id} on line {LineOf(report: report)}")];

        string[] marked = [.. expected.Select(selector: static mark => $"{mark.Id} on line {mark.Line}")];

        return reports
            .Where(predicate: report => !rules.Contains(value: report.Id))
            .Select(
                selector: static report =>
                    $"{report.Id} on line {LineOf(report: report)} is not a rule of the package: "
                    + report.GetMessage())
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
                await compilation.WithAnalyzers(analyzers: Analyzers)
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

    // The items without one item for each item of taken. Thus, two equal reports need two equal marks.
    private static IEnumerable<string> Without(IEnumerable<string> items, IEnumerable<string> taken)
    {
        List<string> rest = [.. taken];

        return [.. items.Where(predicate: item => !rest.Remove(item: item))];
    }

    private static int LineOf(Diagnostic report) => report.Location.GetLineSpan().StartLinePosition.Line + 1;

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
