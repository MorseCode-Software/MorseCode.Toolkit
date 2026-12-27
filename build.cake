// Build script for the solution under src, and for the inspection of the samples under samples.
//
// The samples are not built here. Each has its own solution, and the samples workflow builds it. This
// file only inspects a sample (Inspect-Sample) and checks that the settings beside it match.
//
// This follows SodaFlow's build.cake target for target, and that file keeps the history and the
// measurements behind each step. What is repeated here is what a reader needs in order to act.
//
// Run it locally with:
//
//     dotnet tool restore
//     dotnet cake
//
// which restores, builds, tests with coverage, packs, checks the published packages against the new
// ones, runs the analyzers on their oldest Roslyn, and runs the inspection. Publishing is not part of the default target; see the Publish task.
//
// CI drives the tasks one phase at a time with --exclusive, so a failure is attributed to its
// phase. The dependencies below are what a local run follows; keep them accurate anyway.
//
// Package versions are not set here. Each packable project derives its own version from git tags
// via MinVer; see src/Directory.Build.props.

// Reading the SARIF only. The workflow hands the same file to code scanning.
#addin nuget:?package=Cake.Issues&version=6.0.0
#addin nuget:?package=Cake.Issues.Sarif&version=6.0.0

// Verify-Binary-Compatibility reads assemblies with Mono.Cecil, as data, and never loads them. The two
// NuGet libraries give the rules of NuGet for frameworks and version ranges. Cake has its own copy of
// the two and loads that one, thus their version here is the version that Cake 6.2.0 has.
#addin nuget:?package=Mono.Cecil&version=0.11.6
#addin nuget:?package=NuGet.Frameworks&version=7.6.0
#addin nuget:?package=NuGet.Versioning&version=7.6.0

using Mono.Cecil;
using NuGet.Frameworks;
using NuGet.Versioning;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

var target = Argument("target", "Default");
var configuration = Argument("configuration", "Release");

// Which sample Inspect-Sample looks at. Empty for every other target.
var sampleName = Argument("sample", string.Empty);

var solution = File("./src/MorseCode.Toolkit.slnx");
// The programs that Verify-Roslyn-Floor runs. They are in the solution, so Build compiles them.
var roslynFloorProjects = new[]
{
    File("./src/MorseCode.Analyzers.RoslynFloor/MorseCode.Analyzers.RoslynFloor.csproj"),
    File("./src/MorseCode.Analyzers.RoslynFloor.CSharp12/MorseCode.Analyzers.RoslynFloor.CSharp12.csproj"),
};
var artifactsDirectory = Directory("./artifacts");
var coverageDirectory = Directory("./coverage");
var coverageSettings = File("./coverage.runsettings");
var inspectionDirectory = Directory("./inspection");
// Kept between runs, and keyed by the settings in force; see InspectionCacheFor. Not
// inspectionDirectory, which is cleaned at the start of every inspection.
var inspectionCacheDirectory = Directory("./.inspectcode-cache");
// This file follows SodaFlow's src/SodaFlow.sln.DotSettings. The two repositories are held to one
// rule set, so a person copies a rule change there to here. No check here can read the other
// repository, thus nothing reports a difference between the two files.
var inspectionSettings = File("./src/MorseCode.Toolkit.sln.DotSettings");
// The editor-only copies beside the sample solutions, which must match it byte for byte. Rider pairs
// a .DotSettings file with the solution beside it, so each solution needs a copy of its own. CI reads
// only the canonical file. Thus, the copies exist for the editor alone, and a difference between
// them is a difference between what CI enforces and what Rider shows.
var mirroredInspectionSettings = new[]
{
    File("./samples/Workbench/MorseCode.Toolkit.Samples.Workbench.sln.DotSettings"),
};
// Overridable so a release can be rehearsed against a local folder feed: --tag names the package, and
// this names the folder. RELEASING.md gives the command. nuget.org does not allow a version to be
// deleted or reused.
var nugetSource = Argument("nuget-source", "https://api.nuget.org/v3/index.json");

//////////////////////////////////////////////////////////////////////
// SETUP
//////////////////////////////////////////////////////////////////////

Setup(context =>
{
    Information("Building MorseCode.Toolkit in {0}.", configuration);
});

//////////////////////////////////////////////////////////////////////
// TASKS
//////////////////////////////////////////////////////////////////////

Task("Info")
    .Description("Prints the SDK the build is running against.")
    .Does(() =>
{
    // The first thing to compare when a build reproduces locally but not on CI.
    var exitCode = StartProcess("dotnet", new ProcessSettings { Arguments = "--info" });
    if (exitCode != 0)
    {
        throw new Exception($"dotnet --info failed with exit code {exitCode}.");
    }
});

Task("Restore")
    .Description("Restores every project in the solution.")
    .IsDependentOn("Info")
    .Does(() =>
{
    DotNetRestore(solution);
});

// Each build of this script makes each warning an error, as -warnaserror does on the command line.
// Inspect-Code reports each warning of the compiler and of the analyzers, on each target. It does
// not report a warning of an MSBuild task, such as MSB3277, a NETSDK warning, or a warning of the
// XAML compiler of Avalonia. Only the build sees those. A build in an editor does not use this
// script, thus a warning there does not stop an edit.
DotNetMSBuildSettings WarningsAsErrors() =>
    new DotNetMSBuildSettings { TreatAllWarningsAs = MSBuildTreatAllWarningsAs.Error };

Task("Build")
    .Description("Builds the solution, with each warning as an error.")
    .IsDependentOn("Verify-Inspection-Settings")
    .IsDependentOn("Verify-Coverage-Settings")
    .IsDependentOn("Restore")
    .Does(() =>
{
    DotNetBuild(
        solution,
        new DotNetBuildSettings
        {
            Configuration = configuration,
            NoRestore = true,
            MSBuildSettings = WarningsAsErrors(),
        });
});

Task("Test")
    .Description("Runs every test project, collecting coverage as it goes.")
    .IsDependentOn("Build")
    .Does(() =>
{
    CleanDirectory(coverageDirectory);

    // The test projects run on Microsoft.Testing.Platform, which global.json selects, so everything
    // after the -- belongs to them rather than to the SDK. Coverage is the Microsoft Code Coverage
    // collector, which arrives with TUnit and writes Cobertura; coverage.runsettings scopes it.
    var resultsDirectory = MakeAbsolute(coverageDirectory).FullPath;
    var coverageSettingsPath = MakeAbsolute(coverageSettings).FullPath;

    DotNetTest(
        solution,
        new DotNetTestSettings
        {
            Configuration = configuration,
            NoBuild = true,
            ArgumentCustomization = args => args
                .Append("--")
                .Append("--results-directory").AppendQuoted(resultsDirectory)
                .Append("--coverage")
                .Append("--coverage-output-format").Append("cobertura")
                .Append("--coverage-settings").AppendQuoted(coverageSettingsPath)
                .Append("--report-trx"),
        });

    // Checked here, where the reports are made. A run that submitted no coverage because none was
    // written would otherwise look like a build that got faster.
    //
    // Not a recursive glob: the collector writes every report twice, the second copy under a
    // machine-and-timestamp directory, and build.yml globs the same way for the same reason.
    var reports = GetFiles($"{coverageDirectory.Path}/*.cobertura.xml")
        .OrderBy(r => r.FullPath, StringComparer.Ordinal)
        .ToList();

    if (reports.Count == 0)
    {
        throw new Exception("No Cobertura report was produced.");
    }

    Information("Coverage reports ({0}):", reports.Count);
    foreach (var report in reports)
    {
        Information("  {0}", report.FullPath);
    }
});

Task("Pack")
    .Description("Packs every publishable project.")
    .IsDependentOn("Test")
    .Does(() =>
{
    CleanDirectory(artifactsDirectory);

    // Test projects set IsPackable false, so one pack over the solution produces only the packages.
    //
    // A pack builds again, and it can give warnings of its own, thus it also makes them errors. It
    // does not restore, as Build does not, because the Restore task restores. Thus, a NuGet warning
    // of a restore, such as an audit advisory, stays a warning.
    DotNetPack(
        solution,
        new DotNetPackSettings
        {
            Configuration = configuration,
            OutputDirectory = artifactsDirectory,
            NoRestore = true,
            MSBuildSettings = WarningsAsErrors(),
        });

    var refused = new List<string>();
    foreach (var package in GetFiles($"{artifactsDirectory.Path}/*.nupkg").OrderBy(p => p.FullPath))
    {
        Information(package.GetFilename().FullPath);
        refused.AddRange(
            VersionsThatNuGetOrgRefuses(package).Select(version => $"  {package.GetFilename()}: {version}"));
    }

    // A push to a folder, as in a rehearsal, does not check the versions. nuget.org does, and refuses
    // the push. Thus, this check finds it before a tag.
    if (refused.Count > 0)
    {
        throw new Exception(
            "nuget.org refuses a package whose nuspec has one of these versions:" + Environment.NewLine +
            string.Join(Environment.NewLine, refused) + Environment.NewLine +
            "It takes a prerelease part only when that part starts with a letter or has a dot.");
    }

    // The part of NU5104 that src/Directory.Build.props still needs, for the package of the tag only.
    // See PrereleaseFloorsOf.
    var tag = ReleaseTag();
    if (string.IsNullOrEmpty(tag))
    {
        Information("Not a tag build, and no --tag was given - no dependency is compared with a prerelease.");
        return;
    }

    var released = PackageFileOf(PackageOfTag(tag, PackagesByPrefix()).Id);
    var prereleaseFloors = PrereleaseFloorsOf(released);
    if (prereleaseFloors.Count > 0)
    {
        throw new Exception(
            $"Tag '{tag}' releases {released.GetFilename()}, a stable package, and it must not depend on a " +
            "prerelease. These dependencies start at one:" + Environment.NewLine +
            string.Join(Environment.NewLine, prereleaseFloors.Select(floor => "  " + floor)) + Environment.NewLine +
            "Release the stable version of each dependency first, or give the package a prerelease version.");
    }
});

// MorseCode.Analyzers compiles against Roslyn 4.4, the oldest compiler that loads the package, and its
// tests run on a later Roslyn, as the compiler of a user is. A compile against 4.4 shows that the API
// exists there, and not that the analyzers and the code fixes behave the same on it. This runs the
// program that references Roslyn 4.4 itself. It fails on an analyzer or a code fix that throws, on a
// report that its sample does not expect or does not get, and on a fix whose result does not compile.
// C# 11, the language of Roslyn 4.4, has no primary constructor on a class or a struct, so MC0003 has
// nothing to report there. The same program then runs on Roslyn 4.8, the first with C# 12, with a part
// of the sample that MC0003 reports. The program on Roslyn 4.4 also runs the continuation analyzer of
// MorseCode.StagedConstruction, MC1001 to MC1007, which compiles against the same Roslyn. Its sample
// marks the position of each report, and the text of each MC1007 message.
//
// Not part of Test. The analyzer tests load a later Roslyn, and one process loads one Roslyn, so the
// floor is a program of its own and not a test project: dotnet test does not run it, and it adds
// nothing to the coverage.
Task("Verify-Roslyn-Floor")
    .Description("Runs the analyzers and the code fixes of the toolkit on the oldest Roslyn they support.")
    .IsDependentOn("Build")
    .Does(() =>
{
    foreach (var project in roslynFloorProjects)
    {
        DotNetRun(
            project.Path.FullPath,
            new DotNetRunSettings
            {
                Configuration = configuration,
                NoBuild = true,
            });
    }
});

// The dependencies of a stable package whose range starts at a prerelease. NuGet reports them with
// NU5104, and the pack made that warning an error. NU5104 also reports a range that ends at a
// prerelease, as each ceiling of src/Directory.Build.props does. Thus, that file turns NU5104 off, and
// this keeps the half of it that finds a mistake.
//
// Pack applies this to the package that a tag releases, and to no other package. Each build packs all
// packages. A package with no new tag keeps the stable version of its last tag. Thus, after a tag of a
// release candidate, a package that depends on it is stable and starts at that prerelease. That
// package is not released, and a check of it stops each build until it gets a tag. A build with no tag
// releases no package.
List<string> PrereleaseFloorsOf(FilePath package) =>
    IsPrerelease(VersionOf(package))
        ? new List<string>()
        : DependenciesOf(package)
            .Where(dependency => IsPrerelease(dependency.Version))
            .Select(dependency => $"{dependency.Id} {dependency.Version}")
            .ToList();

// True for a version with a prerelease part. Build metadata can hold a hyphen, and it is not one.
bool IsPrerelease(string version) => version.Split('+')[0].Contains('-');

// The versions in the nuspec of a package that nuget.org refuses: the version of the package, and each
// bound of each dependency range. See IsVersionThatNuGetOrgAccepts.
List<string> VersionsThatNuGetOrgRefuses(FilePath package)
{
    var nuspec = NuspecOf(package);
    var dependencyBounds = nuspec
        .Descendants()
        .Where(element => element.Name.LocalName == "dependency")
        .SelectMany(element => (element.Attribute("version")?.Value ?? string.Empty)
            .Trim()
            .Trim('[', ']', '(', ')')
            .Split(',')
            .Select(bound => bound.Trim())
            .Where(bound => bound.Length > 0));

    return new[] { VersionOf(package) }
        .Concat(dependencyBounds)
        .Where(version => !IsVersionThatNuGetOrgAccepts(version))
        .Distinct()
        .ToList();
}

// True for a version that nuget.org takes in a nuspec. The rule is in ManifestValidator.cs of
// NuGet/NuGetGallery. A version must be SemVer 2.0.0, or a version that NuGet 2.x clients can read. For
// NuGet, a SemVer 2.0.0 version has build metadata, or a prerelease part with a dot. A NuGet 2.x
// version matches the expression below, with its case ignored: its prerelease part starts with a
// letter. Thus, nuget.org refuses 0.3.0-0, and it takes 0.3.0-0.0 and 0.3.0-rc1.
bool IsVersionThatNuGetOrgAccepts(string version)
{
    if (version.Contains('+'))
    {
        return true;
    }

    var dash = version.IndexOf('-');
    if (dash >= 0 && version.Substring(dash + 1).Contains('.'))
    {
        return true;
    }

    return Regex.IsMatch(
        version,
        @"^\d+(\s*\.\s*\d+){0,3}(-[a-z][0-9a-z-]*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}

// compiler(line): RuleId: text - the shape an editor, a log reader and a person already scan.
string Describe(IIssue issue) =>
    $"{issue.AffectedFileRelativePath?.FullPath ?? "<solution>"}"
    + $"({issue.Line?.ToString() ?? "-"}): {issue.RuleId}: {issue.MessageText}";

// One report at every severity, hints included, and any finding at all fails the build. The way to
// stop a rule failing it, other than fixing the code, is to change the rule in the .DotSettings
// file, where Rider then agrees with CI - and here that means changing it in SodaFlow first.
void RunInspection(FilePath solutionPath, FilePath reportPath, string description)
{
    var cacheDirectory = InspectionCacheFor();

    InvokeInspectCode(solutionPath, reportPath, cacheDirectory);

    var issues = ReadIssues(
            SarifIssuesFromFilePath(reportPath),
            Context.Environment.WorkingDirectory)
        .OrderBy(i => i.AffectedFileRelativePath?.FullPath ?? string.Empty, StringComparer.Ordinal)
        .ThenBy(i => i.Line ?? 0)
        .ToList();

    // Listed before the throw, because the build that fails on the inspection is the one that needs
    // to say what it found.
    Information("InspectCode found {0} issue(s) in {1}.", issues.Count, description);
    foreach (var issue in issues)
    {
        Information("  {0}", Describe(issue));
    }

    if (issues.Count > 0)
    {
        throw new Exception(
            $"InspectCode found {issues.Count} issue(s) in {description}, listed above. Fix them, or "
            + $"change the rule in {inspectionSettings.Path} and in SodaFlow's copy.");
    }
}

// A dependency of Build rather than a step of its own in the workflow. As a dependency it runs
// everywhere without being listed anywhere: a local `dotnet cake` and CI both reach it through Build.
// It needs nothing compiled, so it costs milliseconds.
Task("Verify-Inspection-Settings")
    .Description("Checks that the inspection settings beside each sample match the canonical ones.")
    .Does(() =>
{
    var expected = System.IO.File.ReadAllBytes(MakeAbsolute(inspectionSettings.Path).FullPath);
    var problems = new List<string>();

    foreach (var mirrored in mirroredInspectionSettings)
    {
        var path = MakeAbsolute(mirrored.Path).FullPath;

        if (!System.IO.File.Exists(path))
        {
            problems.Add($"{mirrored.Path} is missing.");
        }
        else if (!System.IO.File.ReadAllBytes(path).SequenceEqual(expected))
        {
            problems.Add($"{mirrored.Path} differs from {inspectionSettings.Path}.");
        }
    }

    foreach (var problem in problems)
    {
        Error("  {0}", problem);
    }

    if (problems.Count > 0)
    {
        throw new Exception(
            $"{problems.Count} inspection settings file(s) out of step with {inspectionSettings.Path}, "
            + "listed above. Copy that file over them. They are meant to be byte-identical.");
    }

    Information(
        "All {0} mirrored inspection settings match {1}.",
        mirroredInspectionSettings.Length,
        inspectionSettings.Path);
});

// A dependency of Build, as Verify-Inspection-Settings is. The collector does not put an assembly in
// the report if coverage.runsettings does not name it. Coveralls then shows no code to cover, and not
// code with no tests. A person keeps the list by hand. This check reads from the projects what the
// packages ship, as PackagesByPrefix reads the prefixes, and compares the two.
Task("Verify-Coverage-Settings")
    .Description("Checks that coverage.runsettings names each assembly that a package ships, and no other.")
    .Does(() =>
{
    var expected = ShippedAssemblies().Select(CoverageModulePath).ToList();
    var listed = XDocument.Load(MakeAbsolute(coverageSettings).FullPath)
        .Descendants("Include")
        .Descendants("ModulePath")
        .Select(modulePath => modulePath.Value)
        .ToList();

    var problems = expected
        .Except(listed, StringComparer.Ordinal)
        .Select(modulePath => $"Missing: <ModulePath>{modulePath}</ModulePath>")
        .Concat(listed
            .Except(expected, StringComparer.Ordinal)
            .Select(modulePath => $"Names no assembly that a package ships: <ModulePath>{modulePath}</ModulePath>"))
        .ToList();

    foreach (var problem in problems)
    {
        Error("  {0}", problem);
    }

    if (problems.Count > 0)
    {
        throw new Exception(
            $"{problems.Count} line(s) of {coverageSettings.Path} out of step with the packages under src, listed "
            + "above. Add each missing line to its Include list, and remove each line that names no shipped assembly.");
    }

    Information("{0} names all {1} assemblies that the packages ship.", coverageSettings.Path, expected.Count);
});

// The assemblies that the packages in src ship. Each package ships its build output, unless it sets
// IncludeBuildOutput to false, and each dll that it packs in analyzers/dotnet/cs. Read from the
// projects, where each package says what it holds.
List<string> ShippedAssemblies()
{
    var assemblies = new SortedSet<string>(StringComparer.Ordinal);
    foreach (var project in GetFiles("./src/**/*.csproj"))
    {
        var document = XDocument.Load(project.FullPath);
        if (!document.Descendants("PackageId").Any())
        {
            continue;
        }

        var assemblyName = document.Descendants("AssemblyName").SingleOrDefault()?.Value
            ?? throw new Exception($"{project} declares a PackageId and no AssemblyName.");

        if (document.Descendants("IncludeBuildOutput").SingleOrDefault()?.Value != "false")
        {
            assemblies.Add(assemblyName);
        }

        var analyzers = document.Descendants().Where(item =>
            item.Attribute("Pack")?.Value == "true" && item.Attribute("PackagePath")?.Value == "analyzers/dotnet/cs");
        foreach (var analyzer in analyzers)
        {
            var include = analyzer.Attribute("Include")?.Value ?? string.Empty;
            var fileName = include
                .Replace("$(OutputPath)", string.Empty)
                .Replace("$(AssemblyName)", assemblyName)
                .Replace('\\', '/')
                .Split('/')
                .Last();
            if (!fileName.EndsWith(".dll", StringComparison.Ordinal) || fileName.Contains("$("))
            {
                throw new Exception($"{project} packs '{include}' as an analyzer; its assembly name cannot be read.");
            }

            assemblies.Add(fileName.Substring(0, fileName.Length - ".dll".Length));
        }
    }

    return assemblies.ToList();
}

// The ModulePath that coverage.runsettings gives an assembly. Each line has the same pattern with a
// different name. Thus, the check compares the text and does not run the pattern.
string CoverageModulePath(string assemblyName) => @".*\" + assemblyName.Replace(".", @"\.") + @"\.dll$";

// A subdirectory of inspectionCacheDirectory named by a hash of every file that decides what an
// inspection reports. inspectcode revalidates a cache against source edits but not against the
// settings, so a settings change has to start cold. Caches left by other settings are removed.
//
// build.yml hashes the same files into its cache key.
DirectoryPath InspectionCacheFor()
{
    var inputs = new List<FilePath> { inspectionSettings.Path };
    inputs.AddRange(GetFiles("./.editorconfig"));
    inputs.AddRange(GetFiles("./src/**/.editorconfig"));
    inputs.AddRange(GetFiles("./samples/**/.editorconfig"));

    var root = MakeAbsolute(Directory("."));
    var ordered = inputs
        .Select(input => MakeAbsolute(input))
        .GroupBy(input => input.FullPath, StringComparer.Ordinal)
        .Select(group => group.First())
        .OrderBy(input => input.FullPath, StringComparer.Ordinal)
        .ToList();

    string key;
    using (var sha = System.Security.Cryptography.SHA256.Create())
    {
        foreach (var input in ordered)
        {
            // The path goes in as well as the content, so moving a file is a change too.
            var name = System.Text.Encoding.UTF8.GetBytes(root.GetRelativePath(input).FullPath + "\n");
            sha.TransformBlock(name, 0, name.Length, null, 0);

            var content = System.IO.File.ReadAllBytes(input.FullPath);
            sha.TransformBlock(content, 0, content.Length, null, 0);
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        key = BitConverter.ToString(sha.Hash, 0, 8).Replace("-", string.Empty).ToLowerInvariant();
    }

    EnsureDirectoryExists(inspectionCacheDirectory);

    foreach (var other in GetDirectories("./.inspectcode-cache/*"))
    {
        if (!string.Equals(other.GetDirectoryName(), key, StringComparison.Ordinal))
        {
            DeleteDirectory(other, new DeleteDirectorySettings { Recursive = true, Force = true });
        }
    }

    foreach (var loose in GetFiles("./.inspectcode-cache/*"))
    {
        DeleteFile(loose);
    }

    var current = inspectionCacheDirectory + Directory(key);
    EnsureDirectoryExists(current);

    Information(
        "Inspection cache {0}, keyed by {1}.",
        key,
        string.Join(", ", ordered.Select(input => root.GetRelativePath(input).FullPath)));

    return current;
}

// One inspectcode run over one solution, writing SARIF at every severity.
void InvokeInspectCode(FilePath solutionPath, FilePath outputPath, DirectoryPath cacheDirectory)
{
    var arguments = new ProcessArgumentBuilder()
        .Append("jb")
        .Append("inspectcode")
        .AppendQuoted(MakeAbsolute(solutionPath).FullPath)
        .AppendSwitchQuoted("--output", "=", MakeAbsolute(outputPath).FullPath)
        .Append("--format=Sarif")
        // Named explicitly because inspectcode pairs settings with a solution by name, and the
        // solution is .slnx while the settings are .sln.DotSettings. Absolute, because inspectcode
        // ignores a relative --settings path without saying so.
        .AppendSwitchQuoted("--settings", "=", MakeAbsolute(inspectionSettings.Path).FullPath)
        .AppendSwitchQuoted("--caches-home", "=", MakeAbsolute(cacheDirectory).FullPath)
        // So the issues are reported against paths from the repository root rather than from src.
        .Append("--absolute-paths")
        // Already built by whatever depends on this.
        .Append("--no-build")
        .Append($"--properties:Configuration={configuration}")
        // Every severity. inspectcode's default is SUGGESTION, which leaves out the hints Rider shows.
        .Append("--severity=INFO")
        .Append("--verbosity=WARN");

    var exitCode = StartProcess("dotnet", new ProcessSettings { Arguments = arguments });
    if (exitCode != 0)
    {
        throw new Exception($"inspectcode failed (exit {exitCode}).");
    }
}

Task("Inspect-Code")
    .Description("Runs JetBrains InspectCode over the solution and reports what it finds.")
    .IsDependentOn("Build")
    .Does(() =>
{
    CleanDirectory(inspectionDirectory);

    RunInspection(
        solution.Path,
        (inspectionDirectory + File("inspectcode.sarif")).Path,
        solution.Path.FullPath);
});

// One sample per run, named by --sample, because the samples workflow runs a job for each sample, so a
// failure says which sample it is.
//
// Not dependent on Build, which compiles the solution under src. A sample does not use it: the samples
// reference the published packages, and the workflow has already built the sample itself by the time
// this runs.
Task("Inspect-Sample")
    .Description("Runs JetBrains InspectCode over one sample solution. Pass --sample=Workbench.")
    .Does(() =>
{
    if (string.IsNullOrWhiteSpace(sampleName))
    {
        throw new Exception("Pass which sample to inspect, for example --sample=Workbench.");
    }

    var sampleSolution = File($"./samples/{sampleName}/MorseCode.Toolkit.Samples.{sampleName}.slnx");

    if (!FileExists(sampleSolution))
    {
        throw new Exception($"No sample solution at {sampleSolution.Path}.");
    }

    // Not cleaned, unlike the inspection of the libraries: each sample writes its own report, and
    // running all of them locally should end with all of them.
    EnsureDirectoryExists(inspectionDirectory);

    RunInspection(
        sampleSolution.Path,
        (inspectionDirectory + File($"inspectcode-{sampleName}.sarif")).Path,
        $"the {sampleName} sample");
});

// The package of each MinVerTagPrefix under src, with its project. Read from the projects, where
// MinVerTagPrefix and PackageId already live, rather than kept as a second copy here that could
// drift from them.
Dictionary<string, (string Id, FilePath Project)> PackagesByPrefix()
{
    var packages = new Dictionary<string, (string Id, FilePath Project)>(StringComparer.Ordinal);
    foreach (var project in GetFiles("./src/**/*.csproj"))
    {
        var document = XDocument.Load(project.FullPath);
        var prefix = document.Descendants("MinVerTagPrefix").FirstOrDefault();
        var id = document.Descendants("PackageId").FirstOrDefault();
        if (prefix != null && id != null)
        {
            packages[prefix.Value] = (id.Value, project);
        }
    }

    if (packages.Count == 0)
    {
        throw new Exception("Found no project under src declaring both MinVerTagPrefix and PackageId.");
    }

    return packages;
}

// The prefixes that a tag starts with. The rest of the tag is the version, so it has to start with
// a digit; otherwise morsecode-mvvm- would claim morsecode-mvvm-wpf-1.0.0.
List<string> PrefixesOf(string tag, IEnumerable<string> prefixes) =>
    prefixes
        .Where(p => IsTagOf(tag, p))
        .OrderBy(p => p, StringComparer.Ordinal)
        .ToList();

bool IsTagOf(string tag, string prefix) =>
    tag.StartsWith(prefix, StringComparison.Ordinal) && tag.Length > prefix.Length && char.IsDigit(tag[prefix.Length]);

// True for a version that a release tag can name. MinVer reads it from the tag, and nuget.org takes a
// package that has it. It has no build metadata, and its prerelease part has no capital letter. MinVer
// reads 0.3.0-0 and nuget.org refuses it, thus a tag with that version builds a package that the push
// cannot publish.
bool IsReleaseVersion(string text) =>
    IsVersionThatMinVerReads(text) &&
    !HasBuildMetadata(text) &&
    IsVersionThatNuGetOrgAccepts(text) &&
    !HasCapitalInPrerelease(text);

// True for a version with build metadata, as in 0.3.0+build. MinVer reads such a version, and nuget.org
// compares versions without it. Thus, two such tags can name one version.
bool HasBuildMetadata(string version) => version.Contains('+');

// True for a version with a capital letter in its prerelease part. MinVer and nuget.org ignore the
// case of a prerelease part. Thus, for them, 0.3.0-RC.1 and 0.3.0-rc.1 are one version, and two such
// tags can name it.
bool HasCapitalInPrerelease(string version) =>
    version.Contains('-') &&
    version.Substring(version.IndexOf('-')).Any(character => character >= 'A' && character <= 'Z');

// True for three numbers, an optional prerelease part, and optional build metadata, as SemVer 2.0.0
// writes them. MinVer reads only such a tag. It ignores each other tag, and the package then keeps the
// version of an earlier tag, or gets 0.0.0-alpha.0 when it has none. Measured with MinVer 8.0.0 on
// 2026-12-08: it reads 0.3.0, 0.3.0-rc.1, 0.3.0-0, and 0.3.0+build, and it ignores 0.3, 0.3.0.0, 0.03.0,
// 0.3.0-01, and 0.3.0-rc_1.
//
// MinVer keeps each of the three numbers in an int, thus it ignores 2147483648.0.0. A label of the
// prerelease part is text, thus it reads 0.3.0-rc.2147483648.
bool IsVersionThatMinVerReads(string text)
{
    var match = Regex.Match(
        text,
        @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)" +
        @"(-(0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(\.(0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*)?" +
        @"(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?\z",
        RegexOptions.CultureInvariant);

    return match.Success &&
           Enumerable.Range(1, 3).All(number => int.TryParse(
               match.Groups[number].Value,
               NumberStyles.None,
               CultureInfo.InvariantCulture,
               out _));
}

// The one package that a tag releases, with the version that the tag names. Thrown rather than skipped,
// for a tag that names no package as for one that names more than one: a tag build that quietly
// released nothing is the failure hardest to notice, and publishing the wrong package cannot be undone.
// The likely way to name none is a tag with the prefix that a package had before a rename, such as
// morsecode-avalonia-controls- for what is now MorseCode.Controls.UI.Avalonia. The message lists the
// prefixes that the projects declare now.
//
// It also throws for a tag whose version IsReleaseVersion refuses. Such a tag publishes the package at
// a version that the tag does not name, or builds a package that nuget.org refuses.
(string Id, FilePath Project, string Version) PackageOfTag(
    string tag,
    Dictionary<string, (string Id, FilePath Project)> packages)
{
    var prefixes = PrefixesOf(tag, packages.Keys);

    if (prefixes.Count == 0)
    {
        throw new Exception(
            $"Tag '{tag}' does not name a package in this repository, so this build would release " +
            "nothing. A release tag is the MinVerTagPrefix of a project under src followed by its version. " +
            "The prefixes are: " +
            string.Join(", ", packages.Keys.OrderBy(p => p, StringComparer.Ordinal)) + ". " +
            "Delete the tag, and push one with the prefix of the package.");
    }

    if (prefixes.Count > 1)
    {
        throw new Exception(
            $"Tag '{tag}' matches more than one package prefix: {string.Join(", ", prefixes)}. " +
            "Rename one of them so that neither extends the other.");
    }

    var prefix = prefixes[0];
    var (id, project) = packages[prefix];
    var version = tag.Substring(prefix.Length);

    if (!IsVersionThatMinVerReads(version) || HasBuildMetadata(version))
    {
        throw new Exception(
            $"Tag '{tag}' names {id}, but '{version}' is not a version that a release tag can have. After " +
            $"the prefix {prefix}, a release tag has three numbers, such as {prefix}1.2.3, and can have a " +
            $"prerelease part, such as {prefix}1.2.3-rc.1. It has no fourth number, no zero before a number, " +
            $"no number above {int.MaxValue}, and no build metadata. A tag of a different form publishes {id} " +
            "at a version that the tag does not name, such as the version of an earlier tag. Delete the tag, " +
            "and push one with such a version.");
    }

    if (!IsVersionThatNuGetOrgAccepts(version))
    {
        throw new Exception(
            $"Tag '{tag}' names {id}, but nuget.org refuses a package with the version '{version}', so the " +
            "tag can release nothing. nuget.org takes a prerelease part only when that part starts with a " +
            $"letter, such as {prefix}1.2.3-rc1, or has a dot, such as {prefix}1.2.3-rc.1. Delete the tag, " +
            "and push one with such a version.");
    }

    if (HasCapitalInPrerelease(version))
    {
        throw new Exception(
            $"Tag '{tag}' names {id}, but the prerelease part of '{version}' has a capital letter. MinVer and " +
            "nuget.org ignore the case of a prerelease part, so for them 0.3.0-RC.1 and 0.3.0-rc.1 are one " +
            "version, and two tags could name it. Delete the tag, and push one in lowercase, such as " +
            $"{prefix}1.2.3-rc.1.");
    }

    return (id, project, version);
}

// The projects that a project file names in a ProjectReference. The references that
// src/Directory.Build.props adds are analyzers, which a package does not depend on, and they are not
// in the project file.
List<FilePath> ProjectReferencesOf(FilePath project) =>
    XDocument.Load(project.FullPath)
        .Descendants("ProjectReference")
        .Select(reference => reference.Attribute("Include")?.Value)
        .Where(include => !string.IsNullOrEmpty(include))
        .Select(include => new FilePath(System.IO.Path.GetFullPath(
            System.IO.Path.Combine(project.GetDirectory().FullPath, include.Replace('\\', '/')))))
        .ToList();

// The lines that a git command writes. It throws when git ends with a code that is not in exitCodes.
List<string> GitLines(ProcessArgumentBuilder arguments, int[] exitCodes)
{
    var exitCode = StartProcess(
        "git",
        new ProcessSettings { Arguments = arguments, RedirectStandardOutput = true },
        out var lines);

    if (!exitCodes.Contains(exitCode))
    {
        throw new Exception($"git {arguments.Render()} failed with exit code {exitCode}.");
    }

    return lines.ToList();
}

// The last tag of a package: the tag that MinVer takes the version of the package from at this commit.
//
// This function goes through the history as MinVer 8.0.0 does in Versioner.GetCandidates. It goes back
// from this commit through each parent, and stops on each path at the first commit that has a tag of the
// package. The last tag is the highest version of the tags on those commits. It is not always the highest
// tag of the history. When 0.2.5 is on a later commit than 0.3.0, MinVer gives 0.2.5 to the package, and
// this function gives that tag. With a different result, the check compares the package with a tag that
// the build does not use.
//
// Each tag that MinVer reads counts, also one whose version IsReleaseVersion refuses. MinVer stops at
// such a tag too, and ignores the case of the letters in the prefix.
//
// For two tags with the same version, MinVer takes the one that it finds first, and OrderByDescending
// keeps that order.
string LastTag(string prefix)
{
    static string TagOf(string reference)
    {
        var tag = reference.Substring("refs/tags/".Length);
        return tag.EndsWith("^{}", StringComparison.Ordinal) ? tag.Substring(0, tag.Length - "^{}".Length) : tag;
    }

    // Each line is a commit and then its parents. The first line is this commit.
    var history = GitLines(
            new ProcessArgumentBuilder().Append("rev-list").Append("--parents").Append("HEAD"),
            exitCodes: new[] { 0 })
        .Select(line => line.Split(' '))
        .ToList();
    var parentsOf = history.ToDictionary(shas => shas[0], shas => shas.Skip(1).ToList(), StringComparer.Ordinal);

    // Each line is an object and then a tag that names it. An annotated tag has two lines. The first line
    // has the tag object, which is not in the history. The second line has the commit, and ^{} after the
    // tag. git show-ref ends with 1 when the repository has no tag.
    var tagsOf = GitLines(
            new ProcessArgumentBuilder().Append("show-ref").Append("--tags").Append("--dereference"),
            exitCodes: new[] { 0, 1 })
        .Select(line => line.Split(' '))
        .Select(fields => (Sha: fields[0], Tag: TagOf(fields[1])))
        .Where(pair =>
            pair.Tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && IsVersionThatMinVerReads(pair.Tag.Substring(prefix.Length)))
        .ToLookup(pair => pair.Sha, pair => pair.Tag, StringComparer.Ordinal);

    var nearest = new List<string>();
    var visited = new HashSet<string>(StringComparer.Ordinal);
    var next = new Stack<string>();
    next.Push(history[0][0]);
    while (next.Count > 0)
    {
        var commit = next.Pop();
        if (!visited.Add(commit))
        {
            continue;
        }

        if (tagsOf.Contains(commit))
        {
            nearest.AddRange(tagsOf[commit]);
            continue;
        }

        // The stack gives the first parent first, which is the order of MinVer.
        foreach (var parent in Enumerable.Reverse(parentsOf[commit]))
        {
            next.Push(parent);
        }
    }

    return nearest
        .OrderByDescending(tag => tag.Substring(prefix.Length), Comparer<string>.Create(CompareVersionsAsMinVer))
        .FirstOrDefault();
}

// Compares two versions that IsVersionThatMinVerReads accepts, in the order of MinVer, which is that of
// NuGet.Versioning. A version is after each of its prereleases: 0.3.0-0.1, 0.3.0-rc.1, 0.3.0-rc.2,
// 0.3.0, 0.10.0. The order is not that of git. With --sort=-v:refname, git puts 0.3.0-rc.1 before 0.3.0.
//
// It is also not that of SemVer 2.0.0 in two points. It ignores the case of a prerelease part. And a label
// is a number only when an int can hold it, thus a larger number is text, and -5 is a number.
int CompareVersionsAsMinVer(string left, string right)
{
    static string WithoutMetadata(string version) => version.Split('+')[0];

    static IEnumerable<int> NumbersOf(string version) =>
        version.Split('-')[0].Split('.').Select(number => int.Parse(number, CultureInfo.InvariantCulture));

    static string[] LabelsOf(string version) =>
        version.Contains('-') ? version.Substring(version.IndexOf('-') + 1).Split('.') : Array.Empty<string>();

    static int? NumberOf(string label) =>
        int.TryParse(label, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    // A label that is a number is before a label that is not one.
    static int CompareLabels(string left, string right) =>
        (NumberOf(left), NumberOf(right)) switch
        {
            (int leftNumber, int rightNumber) => leftNumber.CompareTo(rightNumber),
            (int, null) => -1,
            (null, int) => 1,
            _ => StringComparer.OrdinalIgnoreCase.Compare(left, right),
        };

    left = WithoutMetadata(left);
    right = WithoutMetadata(right);

    var numbers = NumbersOf(left)
        .Zip(NumbersOf(right), (leftNumber, rightNumber) => leftNumber.CompareTo(rightNumber))
        .FirstOrDefault(result => result != 0);
    if (numbers != 0)
    {
        return numbers;
    }

    var leftLabels = LabelsOf(left);
    var rightLabels = LabelsOf(right);
    if (leftLabels.Length == 0 || rightLabels.Length == 0)
    {
        return (leftLabels.Length == 0 ? 1 : 0) - (rightLabels.Length == 0 ? 1 : 0);
    }

    // When each label of the shorter list is the same, the longer list is the later version.
    var labels = leftLabels.Zip(rightLabels, CompareLabels).FirstOrDefault(result => result != 0);
    return labels != 0 ? labels : leftLabels.Length.CompareTo(rightLabels.Length);
}

// True when a folder is different at this commit and at a tag. A Markdown file does not count. The
// release notes and the readme of a package are in its folder, and a change to them does not change
// what the build compiles.
bool ChangedSince(string tag, DirectoryPath folder)
{
    // git diff --quiet gives 1 for a difference and 0 for none. A larger code is a failure of git.
    var exitCode = StartProcess(
        "git",
        new ProcessSettings
        {
            Arguments = new ProcessArgumentBuilder()
                .Append("diff").Append("--quiet").Append(tag).Append("HEAD")
                .Append("--")
                .AppendQuoted(folder.FullPath)
                .AppendQuoted($":(exclude,glob){folder.FullPath}/**/*.md"),
        });

    if (exitCode > 1)
    {
        throw new Exception($"git diff failed with exit code {exitCode}.");
    }

    return exitCode == 1;
}

// Each package of this repository that a project compiles against, directly or through a different
// project, and that changed after its last tag. The list puts a package after the packages that it
// compiles against, which is the order to release them in.
List<string> UnreleasedReferences(FilePath project, Dictionary<string, (string Id, FilePath Project)> packages)
{
    var prefixByProject = packages.ToDictionary(
        package => package.Value.Project.FullPath,
        package => package.Key,
        StringComparer.OrdinalIgnoreCase);
    var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var unreleased = new List<string>();

    void Visit(FilePath reference)
    {
        if (!visited.Add(reference.FullPath))
        {
            return;
        }

        foreach (var next in ProjectReferencesOf(reference))
        {
            Visit(next);
        }

        if (!prefixByProject.TryGetValue(reference.FullPath, out var prefix))
        {
            return;
        }

        var id = packages[prefix].Id;
        var folder = Context.Environment.WorkingDirectory.GetRelativePath(reference.GetDirectory());
        var lastTag = LastTag(prefix);
        if (lastTag == null)
        {
            unreleased.Add($"{id}: there is no tag {prefix}<version> in the history of this commit.");
        }
        else if (ChangedSince(lastTag, folder))
        {
            unreleased.Add($"{id}: {folder.FullPath} changed after {lastTag}.");
        }
    }

    foreach (var reference in ProjectReferencesOf(project))
    {
        Visit(reference);
    }

    return unreleased;
}

// Throws when this commit is not in the history of main on origin. A tag can be on any commit, and
// the build of a tag publishes what it builds. Thus, a tag on the head of a branch that is not merged
// publishes code that was never on main.
//
// The check reads origin/main as this clone has it. A tag build has it: the checkout of build.yml
// fetches each branch with the whole history. On a machine, fetch first.
void RequireCommitOnMain(string tag)
{
    const string main = "refs/remotes/origin/main";

    // git merge-base --is-ancestor gives 0 when the first commit is in the history of the second,
    // and 1 when it is not. A larger code is a failure of git, such as a ref that does not exist.
    var exitCode = StartProcess(
        "git",
        new ProcessSettings
        {
            Arguments = new ProcessArgumentBuilder()
                .Append("merge-base").Append("--is-ancestor").Append("HEAD").Append(main),
        });

    if (exitCode == 1)
    {
        throw new Exception(
            $"Tag '{tag}' is for this commit, and this commit is not in the history of origin/main. A " +
            "release comes from a commit on main, so nothing was built or published. Delete the tag if " +
            "it is pushed, merge the change, and tag a commit on main. If this commit is on main, this " +
            "clone has an old origin/main or not the whole history: fetch origin, and run this again.");
    }

    if (exitCode != 0)
    {
        throw new Exception(
            $"git could not compare this commit with {main} (exit code {exitCode}), so there is no way to " +
            $"tell that tag '{tag}' is for a commit on main. Nothing was built or published. The check " +
            "needs that ref and the whole history: fetch origin, and run this again.");
    }
}

// Throws when the release notes of a package do not start with the version that a tag releases. The
// package carries the newest section of the file only, which starts at its first line. See
// SetPackageReleaseNotesFromFile in src/Directory.Build.props. When the section of the new version is
// not there, the package gets the notes of the version before it, and nobody can replace them.
//
// A prerelease takes the section of its release: the tag 0.3.0-rc.1 needs the first line 0.3.0.
void RequireReleaseNotesFor(string tag, string packageId, FilePath project, string version)
{
    var notes = project.GetDirectory().CombineWithFilePath("PackageReleaseNotes.md");
    var path = Context.Environment.WorkingDirectory.GetRelativePath(MakeAbsolute(notes)).FullPath;
    var heading = version.Split('-')[0];
    var prerelease = heading == version
        ? string.Empty
        : $" A prerelease takes the section of its release, thus {version} needs the section of {heading}.";

    if (!System.IO.File.Exists(notes.FullPath))
    {
        throw new Exception(
            $"Tag '{tag}' releases {packageId} {version}, but {path} does not exist. Nothing was built or " +
            $"published. Write the section of {heading}, with the line {heading} as the first line of the " +
            "file, and tag the commit that has it." + prerelease);
    }

    var firstLine = System.IO.File.ReadLines(notes.FullPath).FirstOrDefault()?.Trim() ?? string.Empty;
    if (!string.Equals(firstLine, heading, StringComparison.Ordinal))
    {
        throw new Exception(
            $"Tag '{tag}' releases {packageId} {version}, but the first line of {path} is '{firstLine}'. " +
            "The package carries the section at the start of that file, so it would carry the notes of a " +
            $"different version. Nothing was built or published. Write the section of {heading} at the " +
            $"start of the file, with the line {heading} as its first line, and tag the commit that has " +
            "it." + prerelease);
    }
}

// A tag build packs all packages from the source at its commit. A package that the tagged package
// references declares the version of its last tag. But the build compiles the tagged package against
// the source of that package at this commit. If that source changed after its last tag, the release
// names a version of it that does not have what the build used. Nobody can replace a version after
// it is on nuget.org. Thus, a tag build runs this check before it builds, and the check names each
// package to release first.
//
// The check compares the folder of each project that the tagged project references, directly or
// through a different project, with the last tag of that project. It does not see a change that is
// not in those folders, for example in src/Directory.Build.props. It also does not see a change to a
// Markdown file in a folder. See ChangedSince.
//
// Before that, the target fails for a tag that PackageOfTag refuses, and for a commit that is not on
// main. It also fails for release notes that do not start with the version of the tag. See
// RequireCommitOnMain and RequireReleaseNotesFor.
Task("Verify-Release-Order")
    .Description(
        "Fails when the tag names no package or no version that a release can have, when the commit is not " +
        "on main, when the release notes do not start with the version, or when the tagged package compiles " +
        "against a package here that changed after its last tag.")
    .Does(() =>
{
    // With --tag, the check runs for a tag before the push.
    var tag = ReleaseTag();
    if (string.IsNullOrEmpty(tag))
    {
        Information("Not a tag build, and no --tag was given - nothing to check.");
        return;
    }

    // Fails here, before the build and the tests, for a tag that names no package or more than one. It
    // also fails for a tag whose version IsReleaseVersion refuses. This failure skips the publish job,
    // which would otherwise release nothing, the wrong package, or a version that the tag does not name.
    var packages = PackagesByPrefix();
    var (packageId, project, version) = PackageOfTag(tag, packages);
    RequireCommitOnMain(tag);
    RequireReleaseNotesFor(tag, packageId, project, version);
    var unreleased = UnreleasedReferences(project, packages);

    if (unreleased.Count > 0)
    {
        throw new Exception(
            $"Tag '{tag}' releases {packageId}, which compiles against packages of this repository that " +
            "changed after their last tag. Release them first, in this order:" + Environment.NewLine +
            string.Join(Environment.NewLine, unreleased.Select(entry => "  " + entry)) + Environment.NewLine +
            "Tag each one on this commit, and wait until nuget.org lists its version. Then run this build " +
            "again. RELEASING.md gives the steps.");
    }

    Information(
        "Tag '{0}' releases {1} {2}, this commit is on main, its release notes start with {3}, and each " +
        "package that it compiles against is released.",
        tag,
        packageId,
        version,
        version.Split('-')[0]);
});

// True for the build of a tag in GitHub Actions, which is the one build that publishes.
bool IsTagBuild() =>
    BuildSystem.IsRunningOnGitHubActions &&
    GitHubActions.Environment.Workflow.RefType == GitHubActionsRefType.Tag;

// The tag that this run releases: --tag, or else the tag of a tag build. Empty for each other run. Thus,
// --tag runs the release tasks on a machine, for a rehearsal, with the tag that a push gives.
string ReleaseTag()
{
    var tag = Argument("tag", IsTagBuild() ? GitHubActions.Environment.Workflow.RefName : string.Empty);
    if (IsTagBuild() && string.IsNullOrEmpty(tag))
    {
        throw new Exception(
            "This is a tag build but the tag name is empty, so there is no way to tell which " +
            "package it releases.");
    }

    return tag;
}

// The feed as a URL, or null when it is a folder.
Uri FeedUrl() =>
    Uri.TryCreate(nugetSource, UriKind.Absolute, out var source) &&
    (source.Scheme == Uri.UriSchemeHttp || source.Scheme == Uri.UriSchemeHttps)
        ? source
        : null;

// The one package file of a package in artifacts.
FilePath PackageFileOf(string packageId)
{
    // Matched by name rather than by glob, which would also match every package whose id extends
    // this one. The legacy *.symbols.nupkg that IncludeSymbols emits is excluded, because nuget.org
    // rejects it.
    var packages = GetFiles($"{artifactsDirectory.Path}/*.nupkg")
        .Where(p => !p.GetFilename().FullPath.EndsWith(".symbols.nupkg", StringComparison.OrdinalIgnoreCase))
        .Where(p =>
        {
            var name = p.GetFilename().FullPath;
            return name.StartsWith(packageId + ".", StringComparison.OrdinalIgnoreCase) &&
                   name.Length > packageId.Length + 1 &&
                   char.IsDigit(name[packageId.Length + 1]);
        })
        .ToList();

    if (packages.Count != 1)
    {
        throw new Exception(
            $"Expected exactly one {packageId} package in artifacts, found {packages.Count}.");
    }

    return packages[0];
}

// The package file in artifacts that a tag releases. It throws when the version in the file is not the
// version that the tag names. The two differ when the build did not see the tag. They also differ when
// the commit has a second tag of the package with a higher version, which MinVer takes. A push then
// publishes a version that the tag does not name. Or it pushes a version that is already on the feed,
// and --skip-duplicate hides that.
FilePath PackageFileOfTag(string tag, string packageId, string version)
{
    var package = PackageFileOf(packageId);
    var packed = VersionOf(package);

    if (!string.Equals(packed, version, StringComparison.Ordinal))
    {
        throw new Exception(
            $"Tag '{tag}' names version {version} of {packageId}, but {package.GetFilename()} has version " +
            $"{packed}. Nothing was pushed. The build takes the version from the highest tag of {packageId} " +
            "on the commit that it builds, and from an earlier tag when that commit has none. Make sure " +
            "that the tag is on that commit, that the build fetched the tags, and that the commit has no " +
            $"tag of {packageId} with a higher version.");
    }

    return package;
}

// The nuspec of a package file.
XDocument NuspecOf(FilePath package)
{
    using var archive = ZipFile.OpenRead(package.FullPath);
    return NuspecOf(archive);
}

// The nuspec of a package that is open as an archive.
XDocument NuspecOf(ZipArchive archive)
{
    var nuspec = archive.Entries.Single(entry =>
        !entry.FullName.Contains('/') && entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));

    using var stream = nuspec.Open();
    return XDocument.Load(stream);
}

// The version in the nuspec of a package file.
string VersionOf(FilePath package) =>
    NuspecOf(package)
        .Descendants()
        .Where(element => element.Name.LocalName == "version" && element.Parent?.Name.LocalName == "metadata")
        .Select(element => element.Value.Trim())
        .SingleOrDefault()
        ?? throw new Exception($"The nuspec of {package.GetFilename()} has no version.");

// The dependencies that the nuspec of a package declares, each with the lowest version of its
// range. Each target framework has its own group, thus a dependency can occur more than once. It
// throws for a range that does not include a lowest version, and names the package and the range.
List<(string Id, string Version)> DependenciesOf(FilePath package) =>
    NuspecOf(package)
        .Descendants()
        .Where(element => element.Name.LocalName == "dependency")
        .Select(element =>
        {
            var id = element.Attribute("id")?.Value
                ?? throw new Exception($"A dependency in {package.GetFilename()} has no id.");
            var range = element.Attribute("version")?.Value ?? string.Empty;
            var version = LowestVersionOf(range)
                ?? throw new Exception(
                    $"{package.GetFilename()} depends on {id} with the range '{range}', which does not include " +
                    "a lowest version. The release checks read that version: Pack compares it with a prerelease, " +
                    "and Verify-Published-Dependencies looks for it on the feed. Give the dependency a version, " +
                    "or a range that starts with '[' and a version.");
            return (Id: id, Version: version);
        })
        .Distinct()
        .ToList();

// The lowest version that a NuGet range accepts. A version with no brackets is the lowest version.
// Null for a range with no lowest version, or one that does not include it.
string LowestVersionOf(string range)
{
    var text = range.Trim();
    if (text.StartsWith("[", StringComparison.Ordinal))
    {
        text = text.Substring(1).Split(',', ']')[0].Trim();
    }
    else if (text.StartsWith("(", StringComparison.Ordinal))
    {
        text = string.Empty;
    }

    return text.Length == 0 ? null : text;
}

// True when the feed has the version of a package. For nuget.org, that is true only after it
// validates and indexes the package, and not when it accepts the push. The feed keeps a version with no
// build metadata.
async Task<bool> IsOnFeed(HttpClient client, Uri flatContainer, string id, string version) =>
    (await FeedVersionsOf(client, flatContainer, id))
        .Contains(version.Split('+')[0], StringComparer.OrdinalIgnoreCase);

// The address of the flat container of the feed, with a slash at the end. It is null when the feed is a
// folder, as in a rehearsal. The flat container gives the versions of a package and the package files.
// The service index of the feed gives its address.
async Task<Uri> FlatContainerOf(HttpClient client)
{
    var source = FeedUrl();
    if (source == null)
    {
        return null;
    }

    using var index = JsonDocument.Parse(await client.GetStringAsync(source));
    var baseAddress = index.RootElement.GetProperty("resources")
        .EnumerateArray()
        .Where(resource => resource.GetProperty("@type").GetString() == "PackageBaseAddress/3.0.0")
        .Select(resource => resource.GetProperty("@id").GetString())
        .FirstOrDefault()
        ?? throw new Exception($"The service index at {nugetSource} has no PackageBaseAddress/3.0.0 resource.");

    return new Uri(baseAddress.TrimEnd('/') + "/");
}

// The versions of a package on the feed, in lowercase. The list is empty when the feed has no version
// of the package. nuget.org then gives 404.
async Task<List<string>> FeedVersionsOf(HttpClient client, Uri flatContainer, string id)
{
    var lowerId = id.ToLowerInvariant();
    if (flatContainer == null)
    {
        return FolderFeedFilesOf(lowerId).Select(file => file.Version).ToList();
    }

    using var response = await client.GetAsync(new Uri(flatContainer, $"{lowerId}/index.json"));
    if (response.StatusCode == HttpStatusCode.NotFound)
    {
        return new List<string>();
    }

    response.EnsureSuccessStatusCode();

    using var versions = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    return versions.RootElement.GetProperty("versions")
        .EnumerateArray()
        .Select(listed => listed.GetString().ToLowerInvariant())
        .ToList();
}

// The bytes of the package file of one version on the feed, or null when the feed does not have it.
async Task<byte[]> FeedPackageOf(HttpClient client, Uri flatContainer, string id, string version)
{
    var lowerId = id.ToLowerInvariant();
    var lowerVersion = version.ToLowerInvariant();
    if (flatContainer == null)
    {
        return FolderFeedFilesOf(lowerId)
            .Where(file => file.Version == lowerVersion)
            .Select(file => System.IO.File.ReadAllBytes(file.Path))
            .FirstOrDefault();
    }

    var address = new Uri(flatContainer, $"{lowerId}/{lowerVersion}/{lowerId}.{lowerVersion}.nupkg");
    using var response = await client.GetAsync(address);
    if (response.StatusCode == HttpStatusCode.NotFound)
    {
        return null;
    }

    response.EnsureSuccessStatusCode();
    return await response.Content.ReadAsByteArrayAsync();
}

// The files of a package in a folder feed, each with its version in lowercase. dotnet nuget push puts a
// package at the top of the folder, with the case of its ID. Thus, this compares the name with no case,
// which also holds on a file system that has case.
List<(string Path, string Version)> FolderFeedFilesOf(string lowerId)
{
    var folder = MakeAbsolute(Directory(nugetSource)).FullPath;
    if (!System.IO.Directory.Exists(folder))
    {
        throw new Exception($"The feed {nugetSource} is not a URL, and no folder of that name exists.");
    }

    return System.IO.Directory.EnumerateFiles(folder, "*.nupkg")
        .Select(path => (Path: path, Name: System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant()))
        .Where(file => file.Name.StartsWith(lowerId + ".", StringComparison.Ordinal))
        .Select(file => (file.Path, Version: file.Name.Substring(lowerId.Length + 1)))
        .Where(file => IsVersionThatMinVerReads(file.Version))
        .ToList();
}

// nuget.org accepts a package whose dependency it does not have, and nobody can replace a version
// on it. The tag build of a package can push before the tag build of its dependency, or the build
// of the dependency can fail. Thus, before the push, this check reads the dependencies from the
// package itself, and it does not use the tags. Each dependency that is a package of this repository
// must be on the feed at the lowest version of its range. The publish job has no history, and this
// check needs none.
//
// The check first compares the version in the package file with the version in the tag. See
// PackageFileOfTag.
Task("Verify-Published-Dependencies")
    .Description(
        "Fails when the package to publish does not have the version that the tag names, or depends on a " +
        "package here that is not on the feed yet.")
    .Does(async () =>
{
    var tag = ReleaseTag();
    if (string.IsNullOrEmpty(tag))
    {
        Information("Not a tag build, and no --tag was given - nothing to check.");
        return;
    }

    var (packageId, _, taggedVersion) = PackageOfTag(tag, PackagesByPrefix());
    Information("Tag '{0}' releases {1} {2}.", tag, packageId, taggedVersion);

    var package = PackageFileOfTag(tag, packageId, taggedVersion);
    var ours = new HashSet<string>(PackagesByPrefix().Values.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
    var dependencies = DependenciesOf(package).Where(dependency => ours.Contains(dependency.Id)).ToList();

    using var client = new HttpClient();
    var flatContainer = await FlatContainerOf(client);
    var missing = new List<string>();
    foreach (var (id, version) in dependencies)
    {
        if (await IsOnFeed(client, flatContainer, id, version))
        {
            Information("{0} {1} is on {2}.", id, version, nugetSource);
        }
        else
        {
            missing.Add($"{id} {version}");
        }
    }

    if (missing.Count > 0)
    {
        throw new Exception(
            $"{package.GetFilename()} depends on packages of this repository that are not on {nugetSource} yet:" +
            Environment.NewLine +
            string.Join(Environment.NewLine, missing.Select(entry => "  " + entry)) + Environment.NewLine +
            "Nothing was pushed. Wait until the feed lists each one, then run the failed jobs of this run " +
            "again. RELEASING.md gives the steps.");
    }

    if (dependencies.Count == 0)
    {
        Information("{0} depends on no package of this repository.", package.GetFilename());
    }
    else
    {
        Information(
            "{0} depends on {1} package(s) of this repository, and the feed has each one.",
            package.GetFilename(),
            dependencies.Count);
    }
});

// A published package accepts each later patch of the packages under it, up to their next breaking
// version. When this build changes a member that a published package calls, that package fails at run
// time, for example with MissingMethodException. The restore and the build of the user give no warning.
// The build here compiles all projects together, thus no compile error shows the problem either. An
// internal member that a package reaches through InternalsVisibleTo has the same problem.
//
// For each package here, this check reads each stable version from the feed. Each reference from the
// assemblies of that version into an assembly of this repository must resolve against the packed
// assemblies. The check fails for a missing type or member, and for a method that changed between
// static and instance. It also fails for a type or a member that the published assembly cannot see, and
// for a signature with a type or a modifier from a different assembly. See SignatureProblemOf. It reads the
// code of the published assembly for a use that .NET refuses now, such as an object of a class that became
// abstract. See ProblemsOfUses. It sees signatures only, and not a change of behavior. CONTRIBUTING.md
// has a list of the breaks that it does not see.
//
// A published type can also implement an interface of this build, or derive from a class of it. It does
// not refer to a member that this build adds there, and the runtime then refuses to load the type.
// Thus, each abstract member of such an interface or class must have an implementation. See
// MembersToImplement. A class of this build can also become sealed, or an interface can become a class.
// See ProblemsOfBases.
//
// It reads each stable version, and not only the newest, because each one can go on this build. The
// next release of the package itself does not matter: when it starts a breaking version, the versions
// before it still accept the next patch of each package under them. A prerelease makes no such promise,
// thus the check does not read it. The versions are those that the feed lists and those that have a
// tag. For some hours after a release, some servers of nuget.org give a list without the new version,
// as seen on 2026-12-25. The file of that version is there.
//
// The next release of a package is the higher of the packed version and the first line of its
// PackageReleaseNotes.md. A build with no tag packs each package with the version of its last tag.
// Thus, a new section in the notes tells the check that the work for a breaking version started.
//
// The range of a published package can exclude the next release of a dependency. NuGet then does not
// pair the two, and the check does not either. MorseCode.Mvvm 0.1.0 has a range that goes past the next
// breaking version. A breaking version can remove a member, thus the check does not pair these two. See
// AcceptsWithoutABreak. The check compares a dependency that the package gets only through a different
// package.
//
// The packages here do not all have the same frameworks. Thus, for each framework of a published
// package, the check takes the assembly that NuGet takes for a user on that framework. A user on a
// later framework can get a different pair, and the check does not check that pair.
//
// This follows the task of the same name in SodaFlow. That one compares a major version, and only
// assemblies of the same framework.
Task("Verify-Binary-Compatibility")
    .Description(
        "Fails when an assembly of a published package of this repository refers to a type or a member that " +
        "the packed assemblies do not have, or do not let it see, or does not implement a member of theirs.")
    .IsDependentOn("Pack")
    .Does(async () =>
{
    var built = PackagesByPrefix()
        .Select(package => BuiltPackageOf(package.Key, package.Value.Id, package.Value.Project))
        .OrderBy(package => package.Id, StringComparer.Ordinal)
        .ToList();

    var failures = new List<string>();
    var assemblyCount = 0;
    var referenceCount = 0;
    var memberCount = 0;
    var leftOut = new List<string>();

    using var client = new HttpClient();
    var flatContainer = await FlatContainerOf(client);

    foreach (var package in built)
    {
        var listed = (await FeedVersionsOf(client, flatContainer, package.Id)).Select(NuGetVersion.Parse).ToHashSet();
        var versions = listed
            .Union(TaggedVersionsOf(package.TagPrefix))
            .Where(version => !version.IsPrerelease)
            .OrderBy(version => version)
            .ToList();

        Information(
            "{0}: the next release is {1}. Stable versions: {2}.",
            package.Id,
            package.NextRelease,
            versions.Count == 0 ? "none" : string.Join(", ", versions));

        foreach (var version in versions)
        {
            var image = await FeedPackageOf(client, flatContainer, package.Id, version.ToNormalizedString());
            if (image == null && listed.Contains(version))
            {
                throw new Exception($"{nugetSource} lists {package.Id} {version}, and does not have its file.");
            }

            if (image == null)
            {
                Information("  {0} {1} has a tag, and is not on {2}.", package.Id, version, nugetSource);
                continue;
            }

            using var archive = new ZipArchive(new System.IO.MemoryStream(image), ZipArchiveMode.Read);
            var ranges = NuspecOf(archive)
                .Descendants()
                .Where(element => element.Name.LocalName == "dependency")
                .ToLookup(
                    element => element.Attribute("id")?.Value ?? string.Empty,
                    element => VersionRange.Parse(element.Attribute("version")?.Value ?? string.Empty),
                    StringComparer.OrdinalIgnoreCase);

            foreach (var published in LibraryAssembliesOf(archive))
            {
                var result = CheckPublishedAssembly(
                    subject: $"{package.Id} {version} {published.Framework} {published.Name}.dll",
                    published: published,
                    built: built,
                    ranges: ranges);

                assemblyCount++;
                referenceCount += result.References;
                memberCount += result.Members;
                failures.AddRange(result.Failures);
                leftOut.AddRange(result.LeftOut);
                Information("  {0}", result.Summary);
            }
        }
    }

    Information(
        "Checked {0} references and {1} member(s) to implement of {2} published assemblies: {3} bad.",
        referenceCount,
        memberCount,
        assemblyCount,
        failures.Count);

    // NuGet can pair these, and the check does not. Thus, a new one must be easy to see.
    Information("Left out, because a breaking version is in the range before the next release: {0}.", leftOut.Count);
    foreach (var pair in leftOut)
    {
        Information("  {0}", pair);
    }

    if (failures.Count > 0)
    {
        throw new Exception(
            "Published assemblies of this repository refer to types or members that this build does not have, " +
            "or does not let them see, or do not implement a member that it has:" + Environment.NewLine +
            string.Join(Environment.NewLine, failures.Select(failure => "  " + failure)) + Environment.NewLine +
            "Each published package accepts the packages of this build, thus NuGet can pair them, and each call " +
            "or type above then fails at run time. Keep the old member as a forwarder to the new one until the " +
            "next breaking version, and put a new abstract member in a new type. Or, to release the change in " +
            "that version, start its section at the top of the PackageReleaseNotes.md of the package that " +
            "changes. \"A change that breaks a published package\" in CONTRIBUTING.md gives the rule.");
    }
});

// One assembly under lib/<framework>/ of a package. The name is the file name without .dll.
sealed record PackageAssembly(string Framework, string Name, byte[] Image);

// A package that this build packed, with the version of its next release and its assemblies.
sealed record BuiltPackage(
    string TagPrefix,
    string Id,
    NuGetVersion NextRelease,
    IReadOnlyList<PackageAssembly> Assemblies);

// Resolves each assembly of this build from its image in the package. It resolves each other assembly
// as Mono.Cecil does by default. The check needs that only for a member of a base type of .NET.
sealed class BuiltAssemblyResolver : DefaultAssemblyResolver
{
    private readonly IReadOnlyDictionary<string, byte[]> images;
    private readonly Dictionary<string, AssemblyDefinition> assemblies =
        new Dictionary<string, AssemblyDefinition>(StringComparer.OrdinalIgnoreCase);

    public BuiltAssemblyResolver(IReadOnlyDictionary<string, byte[]> images)
    {
        this.images = images;
    }

    public override AssemblyDefinition Resolve(AssemblyNameReference name)
    {
        if (!this.images.TryGetValue(name.Name, out var image))
        {
            return base.Resolve(name);
        }

        if (!this.assemblies.TryGetValue(name.Name, out var assembly))
        {
            assembly = AssemblyDefinition.ReadAssembly(
                new System.IO.MemoryStream(image),
                new ReaderParameters { AssemblyResolver = this });
            this.assemblies.Add(name.Name, assembly);
        }

        return assembly;
    }

    // The type that an assembly of this build forwards a type to, or null when it has the type itself, or
    // is not in this build. The module of the forward reads its assemblies with this resolver too.
    public TypeReference ForwardOf(string assemblyName, string typeName)
    {
        if (!this.images.ContainsKey(assemblyName))
        {
            return null;
        }

        var module = this.Resolve(new AssemblyNameReference(assemblyName, null)).MainModule;
        var forward = module.ExportedTypes.FirstOrDefault(type => type.IsForwarder && type.FullName == typeName);
        return forward == null
            ? null
            : new TypeReference(forward.Namespace, forward.Name, module, forward.Scope);
    }

    protected override void Dispose(bool disposing)
    {
        foreach (var assembly in this.assemblies.Values)
        {
            assembly.Dispose();
        }

        this.assemblies.Clear();
        base.Dispose(disposing);
    }
}

// How far a type or a member is visible outside its assembly. A protected member counts as public here,
// because a reference does not tell which type uses it. ProblemsOfUses finds a use that is not permitted.
enum Visibility
{
    Public,
    Internal,
    Private,
}

// The part of a version that a breaking change moves: the major, or 0 and the minor below 1.0.0. The
// ranges that src/Directory.Build.props writes end at the next one.
string BreakingPartOf(NuGetVersion version) =>
    version.Major == 0 ? $"0.{version.Minor}" : $"{version.Major}";

// True when a range has a version, and no breaking version is between the start of the range and that
// version.
bool AcceptsWithoutABreak(VersionRange range, NuGetVersion version) =>
    range.Satisfies(version) &&
    range.MinVersion != null &&
    BreakingPartOf(range.MinVersion) == BreakingPartOf(version);

// The versions that the release tags of a package name.
List<NuGetVersion> TaggedVersionsOf(string tagPrefix) =>
    GitLines(
            new ProcessArgumentBuilder().Append("tag").Append("--list").AppendQuoted(tagPrefix + "*"),
            exitCodes: new[] { 0 })
        .Select(tag => tag.Substring(tagPrefix.Length))
        .Where(IsReleaseVersion)
        .Select(NuGetVersion.Parse)
        .ToList();

// The package of an id in artifacts, with the version of its next release and its assemblies.
BuiltPackage BuiltPackageOf(string tagPrefix, string id, FilePath project)
{
    var file = PackageFileOf(id);
    using var archive = ZipFile.OpenRead(file.FullPath);
    return new BuiltPackage(
        TagPrefix: tagPrefix,
        Id: id,
        NextRelease: NextReleaseOf(project, NuGetVersion.Parse(VersionOf(file))),
        Assemblies: LibraryAssembliesOf(archive));
}

// The higher of the packed version of a package and the version on the first line of its release notes.
NuGetVersion NextReleaseOf(FilePath project, NuGetVersion packedVersion)
{
    var notes = project.GetDirectory().CombineWithFilePath("PackageReleaseNotes.md").FullPath;
    var firstLine = System.IO.File.ReadLines(notes).FirstOrDefault()?.Trim() ?? string.Empty;
    if (!IsReleaseVersion(firstLine))
    {
        throw new Exception(
            $"The first line of {notes} is '{firstLine}', which is not a version. The newest section of the " +
            "notes starts with its version on a line of its own.");
    }

    var newest = NuGetVersion.Parse(firstLine);
    return newest > packedVersion ? newest : packedVersion;
}

// Each assembly under lib/<framework>/ of a package. A package names each entry with forward slashes.
List<PackageAssembly> LibraryAssembliesOf(ZipArchive archive)
{
    static byte[] ImageOf(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var memory = new System.IO.MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    return archive.Entries
        .Select(entry => (Entry: entry, Parts: entry.FullName.Split('/')))
        .Where(pair =>
            pair.Parts.Length == 3 &&
            string.Equals(pair.Parts[0], "lib", StringComparison.OrdinalIgnoreCase) &&
            pair.Parts[2].EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        .Select(pair => new PackageAssembly(
            Framework: pair.Parts[1],
            Name: System.IO.Path.GetFileNameWithoutExtension(pair.Parts[2]),
            Image: ImageOf(pair.Entry)))
        .OrderBy(assembly => assembly.Framework, StringComparer.Ordinal)
        .ThenBy(assembly => assembly.Name, StringComparer.Ordinal)
        .ToList();
}

// The assemblies of a package that NuGet gives to a user on a framework: those of the nearest framework
// that the package has. The list is empty when the package has no framework that such a user can use.
List<PackageAssembly> AssembliesFor(BuiltPackage package, string framework)
{
    var folders = package.Assemblies
        .Select(assembly => assembly.Framework)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToDictionary(NuGetFramework.ParseFolder);
    var nearest = new FrameworkReducer().GetNearest(NuGetFramework.ParseFolder(framework), folders.Keys);

    return nearest == null
        ? new List<PackageAssembly>()
        : package.Assemblies.Where(assembly => assembly.Framework == folders[nearest]).ToList();
}

// True for the name of an assembly of this repository. Each one starts with MorseCode.
bool IsAssemblyOfThisRepository(string name) => name.StartsWith("MorseCode.", StringComparison.Ordinal);

// Checks each reference from one published assembly into the assemblies of this build that NuGet pairs
// it with, and each member of them that a type of the published assembly must implement. It gives the
// line to print, the number of references, the number of members, and a line for each failure. It also
// gives a line for each assembly that it left out although the range accepts it.
(string Summary, int References, int Members, List<string> Failures, List<string> LeftOut) CheckPublishedAssembly(
    string subject,
    PackageAssembly published,
    IReadOnlyList<BuiltPackage> built,
    ILookup<string, VersionRange> ranges)
{
    var paired = built
        .SelectMany(package => AssembliesFor(package, published.Framework)
            .Select(assembly => (Package: package, Assembly: assembly)))
        .ToDictionary(pair => pair.Assembly.Name, StringComparer.OrdinalIgnoreCase);

    var images = paired.ToDictionary(
        pair => pair.Key,
        pair => pair.Value.Assembly.Image,
        StringComparer.OrdinalIgnoreCase);

    // Each using statement is on one line. The Cake preprocessor reads one on more lines as a using
    // directive.
    using var resolver = new BuiltAssemblyResolver(images);
    var parameters = new ReaderParameters { AssemblyResolver = resolver };
    using var module = ModuleDefinition.ReadModule(new System.IO.MemoryStream(published.Image), parameters);

    var failures = new List<string>();
    var checkedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var checkedPackages = new List<string>();
    var skippedPackages = new List<string>();
    var leftOut = new List<string>();
    foreach (var name in module.AssemblyReferences
                 .Select(reference => reference.Name)
                 .Where(IsAssemblyOfThisRepository)
                 .OrderBy(name => name, StringComparer.Ordinal))
    {
        // The range comes first. A breaking version can also stop the support of a framework.
        var owner = built.FirstOrDefault(package => package.Assemblies.Any(assembly =>
            string.Equals(assembly.Name, name, StringComparison.OrdinalIgnoreCase)));
        var accepted = owner == null ? new List<VersionRange>() : ranges[owner.Id].Distinct().ToList();
        if (accepted.Count > 0 && !accepted.Any(range => AcceptsWithoutABreak(range, owner.NextRelease)))
        {
            var isLeftOut = accepted.Any(range => range.Satisfies(owner.NextRelease));
            var reason = isLeftOut ? "a later breaking version than the start of" : "outside";
            var skipped = $"{owner.Id} {owner.NextRelease}, {reason} {string.Join(" and ", accepted)}";
            skippedPackages.Add(skipped);
            if (isLeftOut)
            {
                leftOut.Add($"{subject} with {skipped}");
            }

            continue;
        }

        if (!paired.TryGetValue(name, out var pair))
        {
            failures.Add($"{subject}: no package of this build gives {name}.dll to {published.Framework}.");
            continue;
        }

        checkedNames.Add(name);
        checkedPackages.Add($"{pair.Package.Id} {pair.Package.NextRelease} {pair.Assembly.Framework}");
    }

    bool IsChecked(IMetadataScope scope) =>
        scope is AssemblyNameReference assembly && checkedNames.Contains(assembly.Name);

    var friend = module.Assembly.Name.Name;

    // A method of an array type is a method of the runtime, and not of the element type.
    var types = module.GetTypeReferences().Where(type => IsChecked(type.Scope)).ToList();
    var members = module.GetMemberReferences()
        .Where(member =>
            member.DeclaringType is not ArrayType &&
            IsChecked(member.DeclaringType?.GetElementType().Scope))
        .ToList();

    failures.AddRange(types
        .Select(type => ProblemOfType(type, friend))
        .Concat(members.Select(member => ProblemOfMember(member, friend)))
        .Where(problem => problem != null)
        .Select(problem => $"{subject}: {problem}"));

    // An assembly of this build can go on to each other one. The published assembly can go only to those
    // that its ranges accept.
    TypeDefinition DefinitionOf(TypeReference reference)
    {
        if (reference.Scope is AssemblyNameReference assembly &&
            paired.ContainsKey(assembly.Name) &&
            reference.Module == module &&
            !checkedNames.Contains(assembly.Name))
        {
            return null;
        }

        try
        {
            return reference.Resolve();
        }
        catch (AssemblyResolutionException)
        {
            return null;
        }
    }

    bool IsOfThisBuild(TypeDefinition type) =>
        type.Module != module && paired.ContainsKey(type.Module.Assembly.Name.Name);

    failures.AddRange(module.GetTypes()
        .SelectMany(type => ProblemsOfUses(type, IsChecked, DefinitionOf, friend)
            .Concat(ProblemsOfBases(type, DefinitionOf, IsOfThisBuild)))
        .Distinct()
        .Select(problem => $"{subject}: {problem}"));

    var membersToImplement = module.GetTypes()
        .Where(type => !type.IsInterface)
        .SelectMany(type => MembersToImplement(type, DefinitionOf, IsOfThisBuild)
            .Select(member => (Type: type, member.Member, member.Problem)))
        .ToList();

    failures.AddRange(membersToImplement
        .Where(member => member.Problem != null)
        .Select(member => $"{subject}: type {member.Type.FullName} {member.Problem} {member.Member.FullName}"));

    var references = types.Count + members.Count;
    var summary = $"{subject}: {references} references into " +
                  (checkedPackages.Count == 0 ? "no package of this build" : string.Join(" and ", checkedPackages)) +
                  $", {membersToImplement.Count} member(s) to implement, {failures.Count} bad." +
                  (skippedPackages.Count == 0
                      ? string.Empty
                      : $" Not paired with {string.Join("; ", skippedPackages)}.");
    return (summary, references, membersToImplement.Count, failures, leftOut);
}

// A type as a different type sees it. The key names the type with its type arguments. Each argument is the
// key of a type.
sealed record TypeView(TypeDefinition Definition, IReadOnlyList<string> Arguments, string Key);

// The abstract members of this build that a class or a structure of a published assembly must implement,
// each with its problem, or null when the type implements it. This follows the rules of the runtime:
//
// - An interface member has an implementation when a method overrides it explicitly. The method is in the
//   type, in a base type, or in an interface. A public virtual method of the type or of a base type with
//   the same name and signature is also one.
// - An abstract member of a base class has an implementation when a type below that class overrides it. An
//   abstract type does not have to.
// - A type cannot override a member of a base class that is final. The list has such a member too.
//
// A default interface member is not abstract, thus it is not in the list. The check cannot read a base
// type of a UI framework. Thus, it reports a member that only such a base type implements.
IEnumerable<(MethodDefinition Member, string Problem)> MembersToImplement(
    TypeDefinition type,
    Func<TypeReference, TypeDefinition> definitionOf,
    Func<TypeDefinition, bool> isOfThisBuild)
{
    IEnumerable<TypeView> ViewOf(TypeReference reference, IReadOnlyList<string> arguments)
    {
        var definition = reference == null ? null : definitionOf(reference);
        if (definition != null)
        {
            yield return new TypeView(
                Definition: definition,
                Arguments: ArgumentsOf(reference, arguments),
                Key: TypeKeyOf(reference, arguments));
        }
    }

    IEnumerable<TypeView> WithBaseTypes(TypeView view) =>
        ViewOf(view.Definition.BaseType, view.Arguments).SelectMany(WithBaseTypes).Prepend(view);

    IEnumerable<TypeView> InterfacesOf(TypeView view) =>
        view.Definition.Interfaces
            .SelectMany(implemented => ViewOf(implemented.InterfaceType, view.Arguments))
            .SelectMany(implemented => InterfacesOf(implemented).Prepend(implemented));

    IEnumerable<string> ExplicitOverridesOf(TypeView view) =>
        view.Definition.Methods
            .Where(method => !method.IsAbstract)
            .SelectMany(method => method.Overrides)
            .Select(overridden => MemberKeyOf(
                TypeKeyOf(overridden.DeclaringType, view.Arguments),
                overridden,
                ArgumentsOf(overridden.DeclaringType, view.Arguments)));

    IEnumerable<MethodDefinition> AbstractMembersOf(TypeView view) =>
        isOfThisBuild(view.Definition)
            ? view.Definition.Methods.Where(method => method.IsAbstract)
            : Enumerable.Empty<MethodDefinition>();

    (MethodDefinition Member, string Problem) ResultOf(MethodDefinition member, bool isImplemented) =>
        (member, isImplemented ? null : "does not implement");

    var own = type.GenericParameters.Select((_, position) => $"!{position}").ToList();
    var classes = WithBaseTypes(new TypeView(Definition: type, Arguments: own, Key: type.FullName)).ToList();
    var interfaces = classes.SelectMany(InterfacesOf).DistinctBy(view => view.Key).ToList();

    var explicitOverrides = classes.Concat(interfaces).SelectMany(ExplicitOverridesOf).ToHashSet();
    var publicMethods = classes
        .SelectMany(view => view.Definition.Methods
            .Where(method => method.IsVirtual && method.IsPublic && !method.IsStatic)
            .Select(method => SignatureOf(method, view.Arguments)))
        .ToHashSet();

    foreach (var view in interfaces)
    {
        foreach (var member in AbstractMembersOf(view))
        {
            yield return ResultOf(
                member,
                explicitOverrides.Contains(MemberKeyOf(view.Key, member, view.Arguments)) ||
                (!member.IsStatic && publicMethods.Contains(SignatureOf(member, view.Arguments))));
        }
    }

    // The overrides of the types below the class that the loop is at.
    var overrides = new HashSet<string>();
    foreach (var view in classes)
    {
        foreach (var member in type.IsAbstract ? Enumerable.Empty<MethodDefinition>() : AbstractMembersOf(view))
        {
            yield return ResultOf(
                member,
                explicitOverrides.Contains(MemberKeyOf(view.Key, member, view.Arguments)) ||
                overrides.Contains(SignatureOf(member, view.Arguments)));
        }

        foreach (var member in view.Definition.Methods.Where(method => method.IsVirtual && method.IsFinal))
        {
            if (isOfThisBuild(view.Definition) && overrides.Contains(SignatureOf(member, view.Arguments)))
            {
                yield return (member, "overrides the final");
            }
        }

        // A method with a new slot hides the member of the base class, and does not override it. The
        // overrides below it are of this method, and not of a member above it.
        overrides.ExceptWith(view.Definition.Methods
            .Where(method => method.IsVirtual && method.IsNewSlot)
            .Select(method => SignatureOf(method, view.Arguments)));
        overrides.UnionWith(view.Definition.Methods
            .Where(method => method.IsVirtual && !method.IsAbstract && !method.IsNewSlot)
            .Select(method => SignatureOf(method, view.Arguments)));
    }
}

// The key of each type argument of a type. The arguments are those of the type that holds the reference.
IReadOnlyList<string> ArgumentsOf(TypeReference type, IReadOnlyList<string> arguments) =>
    type is GenericInstanceType instance
        ? instance.GenericArguments.Select(argument => TypeKeyOf(argument, arguments)).ToList()
        : Array.Empty<string>();

// Text that is equal for the same type in two assemblies. It has the type argument in the place of each
// type parameter. It does not name the assembly, because one framework can move a type to a different one.
string TypeKeyOf(TypeReference type, IReadOnlyList<string> arguments) =>
    type switch
    {
        GenericParameter { Type: GenericParameterType.Method } parameter => $"!!{parameter.Position}",
        GenericParameter parameter => arguments[parameter.Position],
        GenericInstanceType instance =>
            $"{instance.ElementType.FullName}<{string.Join(",", ArgumentsOf(instance, arguments))}>",
        ArrayType array => $"{TypeKeyOf(array.ElementType, arguments)}[{array.Rank}]",
        ByReferenceType reference => $"{TypeKeyOf(reference.ElementType, arguments)}&",
        PointerType pointer => $"{TypeKeyOf(pointer.ElementType, arguments)}*",
        IModifierType modifier =>
            $"{TypeKeyOf(modifier.ElementType, arguments)} {ModifierNameOf(modifier)}",
        _ => type.FullName,
    };

// The name of a method with the types that two methods must share for one to implement the other.
string SignatureOf(MethodReference method, IReadOnlyList<string> arguments) =>
    $"{TypeKeyOf(method.ReturnType, arguments)} {method.Name}`{method.GenericParameters.Count}(" +
    string.Join(",", method.Parameters.Select(parameter => TypeKeyOf(parameter.ParameterType, arguments))) + ")";

string MemberKeyOf(string typeKey, MethodReference method, IReadOnlyList<string> arguments) =>
    $"{typeKey}::{SignatureOf(method, arguments)}";

// The problems of the uses in the methods of one published type. A reference alone does not tell which
// type uses it, or that it makes an object. The code of each method does:
//
// - Only a type that derives from the owner of a protected member can use it, or a type inside one. The
//   published assembly can have other uses when the member was public.
// - No code can make an object of an abstract class. A derived constructor still calls the constructor.
IEnumerable<string> ProblemsOfUses(
    TypeDefinition type,
    Func<IMetadataScope, bool> isChecked,
    Func<TypeReference, TypeDefinition> definitionOf,
    string friend)
{
    bool DerivesFrom(TypeDefinition derived, TypeDefinition ancestor)
    {
        for (var current = derived; current != null;)
        {
            if (current == ancestor)
            {
                return true;
            }

            current = current.BaseType == null ? null : definitionOf(current.BaseType);
        }

        return false;
    }

    bool CanUseProtectedOf(TypeDefinition ancestor)
    {
        for (var current = type; current != null; current = current.DeclaringType)
        {
            if (DerivesFrom(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    var uses = type.Methods
        .Where(method => method.HasBody)
        .SelectMany(method => method.Body.Instructions)
        .Where(instruction => instruction.Operand is MethodReference or FieldReference)
        .Select(instruction => (
            Member: (MemberReference)instruction.Operand,
            IsNew: instruction.OpCode == Mono.Cecil.Cil.OpCodes.Newobj))
        .Where(use =>
            use.Member.DeclaringType is not ArrayType &&
            isChecked(use.Member.DeclaringType?.GetElementType().Scope));

    foreach (var (member, isNew) in uses)
    {
        // ProblemOfMember reports a member that does not resolve.
        IMemberDefinition definition;
        try
        {
            definition = member.Resolve();
        }
        catch (Exception)
        {
            continue;
        }

        if (definition == null)
        {
            continue;
        }

        if (isNew && definition.DeclaringType.IsAbstract)
        {
            yield return $"type {type.FullName} makes a {definition.DeclaringType.FullName}, which is abstract";
            continue;
        }

        // An assembly that sees the internal members does not need to derive for "protected internal", and
        // does for "private protected".
        var isProtected = definition switch
        {
            MethodDefinition method => method.IsFamily || method.IsFamilyAndAssembly ||
                                       (method.IsFamilyOrAssembly && !IsFriendOf(method.Module.Assembly, friend)),
            FieldDefinition field => field.IsFamily || field.IsFamilyAndAssembly ||
                                     (field.IsFamilyOrAssembly && !IsFriendOf(field.Module.Assembly, friend)),
            _ => false,
        };

        if (isProtected && !CanUseProtectedOf(definition.DeclaringType))
        {
            yield return $"type {type.FullName} uses {member.FullName}, which is protected";
        }
    }
}

// The problems of the base class and the interfaces of a published type. The runtime refuses to load a
// type when its base class is sealed, when its base class is an interface now, or when an interface of it
// is a class now.
IEnumerable<string> ProblemsOfBases(
    TypeDefinition type,
    Func<TypeReference, TypeDefinition> definitionOf,
    Func<TypeDefinition, bool> isOfThisBuild)
{
    var baseType = type.BaseType == null ? null : definitionOf(type.BaseType);
    if (baseType != null && isOfThisBuild(baseType) && (baseType.IsSealed || baseType.IsInterface))
    {
        yield return $"type {type.FullName} derives from {baseType.FullName}, which is " +
                     (baseType.IsInterface ? "an interface" : "sealed");
    }

    foreach (var implemented in type.Interfaces.Select(implemented => definitionOf(implemented.InterfaceType)))
    {
        if (implemented != null && isOfThisBuild(implemented) && !implemented.IsInterface)
        {
            yield return $"type {type.FullName} implements {implemented.FullName}, which is not an interface";
        }
    }
}

// The problem of a reference to a type, or null when it resolves and the referring assembly can see it.
string ProblemOfType(TypeReference reference, string friend)
{
    TypeDefinition definition;
    try
    {
        definition = reference.Resolve();
    }
    catch (Exception exception)
    {
        return $"type {reference.FullName} does not resolve: {exception.Message}";
    }

    // The compiler puts this type in the signature of an init accessor, as a mark. The signatures of the
    // caller and of the accessor must name the same type, thus it must be there. The runtime does not
    // check that the caller can see it. The control 0.3.0 proves that: it sets an init property of
    // MorseCode.Controls.ViewModels, and works on net472, where this type is internal there.
    if (definition?.FullName == "System.Runtime.CompilerServices.IsExternalInit")
    {
        return null;
    }

    return definition == null
        ? $"missing type {reference.FullName} in {reference.Scope.Name}"
        : VisibilityProblemOf(
            what: $"type {reference.FullName}",
            visibility: VisibilityOf(definition),
            owner: definition.Module.Assembly,
            friend: friend);
}

// The problem of a reference to a method or a field, or null when it resolves and the referring
// assembly can see it.
string ProblemOfMember(MemberReference reference, string friend)
{
    try
    {
        switch (reference)
        {
            case MethodReference method:
                // This is also null for a method that changed between static and instance.
                var methodDefinition = method.Resolve();
                if (methodDefinition == null)
                {
                    return $"missing method {method.FullName}";
                }

                return SignatureProblemOf(
                    what: $"method {method.FullName}",
                    published: TypesInSignatureOf(method),
                    built: TypesInSignatureOf(methodDefinition)) ?? VisibilityProblemOf(
                    what: $"method {method.FullName}",
                    visibility: VisibilityOf(
                        isPublic: methodDefinition.IsPublic ||
                                  methodDefinition.IsFamily ||
                                  methodDefinition.IsFamilyOrAssembly,
                        isInternal: methodDefinition.IsAssembly || methodDefinition.IsFamilyAndAssembly),
                    owner: methodDefinition.Module.Assembly,
                    friend: friend);

            case FieldReference field:
                var fieldDefinition = field.Resolve();
                if (fieldDefinition == null)
                {
                    return $"missing field {field.FullName}";
                }

                // The compiler puts the value of a constant in the caller. Thus, a reference to the field shows
                // that it was not a constant, and the runtime finds no field.
                if (fieldDefinition.IsLiteral)
                {
                    return $"field {field.FullName} is a constant";
                }

                return SignatureProblemOf(
                    what: $"field {field.FullName}",
                    published: new[] { field.FieldType },
                    built: new[] { fieldDefinition.FieldType }) ?? VisibilityProblemOf(
                    what: $"field {field.FullName}",
                    visibility: VisibilityOf(
                        isPublic: fieldDefinition.IsPublic ||
                                  fieldDefinition.IsFamily ||
                                  fieldDefinition.IsFamilyOrAssembly,
                        isInternal: fieldDefinition.IsAssembly || fieldDefinition.IsFamilyAndAssembly),
                    owner: fieldDefinition.Module.Assembly,
                    friend: friend);

            default:
                return null;
        }
    }
    catch (Exception exception)
    {
        return $"{reference.FullName} does not resolve: {exception.Message}";
    }
}

IReadOnlyCollection<TypeReference> TypesInSignatureOf(MethodReference method) =>
    method.Parameters.Select(parameter => parameter.ParameterType).Prepend(method.ReturnType).ToList();

// The problem of a signature that Mono.Cecil finds and the runtime does not, or null.
string SignatureProblemOf(
    string what,
    IReadOnlyCollection<TypeReference> published,
    IReadOnlyCollection<TypeReference> built) =>
    ModifierProblemOf(what, published, built) ?? NamedTypeProblemOf(what, published, built);

// The problem of a signature whose types have the same names and are not the same types, or null. Mono.Cecil
// compares the names. The runtime compares the types themselves, and if each is a class or a structure.
//
// The check compares the assemblies of a type only when one of the two is of this repository. It cannot
// follow the type forwards of a different package, thus a type that such a package moved gives no report.
string NamedTypeProblemOf(
    string what,
    IEnumerable<TypeReference> published,
    IEnumerable<TypeReference> built)
{
    foreach (var (before, now) in published.SelectMany(NamedTypesIn).Zip(built.SelectMany(NamedTypesIn)))
    {
        var (ownerBefore, ownerNow) = (OwnerOf(before), OwnerOf(now));
        if (ownerBefore != ownerNow &&
            (IsAssemblyOfThisRepository(ownerBefore) || IsAssemblyOfThisRepository(ownerNow)))
        {
            return $"{what} has {before.FullName} of {ownerBefore} in the published reference, and of " +
                   $"{ownerNow} in this build";
        }

        if (before.IsValueType != now.IsValueType)
        {
            return $"{what} has {before.FullName} as a {(before.IsValueType ? "structure" : "class")} in the " +
                   $"published reference, and as a {(now.IsValueType ? "structure" : "class")} in this build";
        }
    }

    return null;
}

// Each type with a name in a type, from the outside in. A type parameter has no name of its own.
IEnumerable<TypeReference> NamedTypesIn(TypeReference type) =>
    type switch
    {
        GenericParameter => Enumerable.Empty<TypeReference>(),
        GenericInstanceType instance =>
            instance.GenericArguments.SelectMany(NamedTypesIn).Prepend(instance.ElementType),
        FunctionPointerType function => function.Parameters
            .Select(parameter => parameter.ParameterType)
            .Prepend(function.ReturnType)
            .SelectMany(NamedTypesIn),
        TypeSpecification specification => NamedTypesIn(specification.ElementType),
        _ => new[] { type },
    };

// The problem of a signature whose modifiers are not the same in the published assembly and in this
// build, or null. A modifier is a type that the compiler puts in a signature as a mark, such as
// IsExternalInit for an init accessor. Mono.Cecil finds a member by the names of the types. The runtime
// compares the types themselves. Thus, when the mark comes from .NET on one side and from a package on
// the other, the runtime does not find the member, and throws MissingMethodException.
string ModifierProblemOf(
    string what,
    IEnumerable<TypeReference> published,
    IEnumerable<TypeReference> built)
{
    var publishedModifiers = published.SelectMany(ModifiersIn).ToList();
    var builtModifiers = built.SelectMany(ModifiersIn).ToList();
    return publishedModifiers.SequenceEqual(builtModifiers)
        ? null
        : $"{what} has the modifiers {string.Join(", ", publishedModifiers)} in the published reference, and " +
          $"{(builtModifiers.Count == 0 ? "none" : string.Join(", ", builtModifiers))} in this build";
}

// Each modifier in a type, from the outside in, with the assembly that has it.
IEnumerable<string> ModifiersIn(TypeReference type) =>
    type switch
    {
        IModifierType modifier => ModifiersIn(modifier.ElementType).Prepend(ModifierNameOf(modifier)),
        GenericInstanceType instance => instance.GenericArguments.SelectMany(ModifiersIn),
        FunctionPointerType function => function.Parameters
            .Select(parameter => parameter.ParameterType)
            .Prepend(function.ReturnType)
            .SelectMany(ModifiersIn),
        TypeSpecification specification => ModifiersIn(specification.ElementType),
        _ => Enumerable.Empty<string>(),
    };

// A required modifier and an optional one are not the same to the runtime.
string ModifierNameOf(IModifierType modifier) =>
    $"{(modifier is RequiredModifierType ? "modreq" : "modopt")} {modifier.ModifierType.FullName} of " +
    OwnerOf(modifier.ModifierType);

// The assembly that has a type for a user of this build. It follows each type forward in the assemblies
// of this build. Each assembly of .NET gives the same name, because .NET forwards its types between its
// own assemblies, and one framework has a type in a different one than the next.
string OwnerOf(TypeReference type)
{
    var name = type.Scope is AssemblyNameReference reference ? reference.Name : type.Module.Assembly.Name.Name;
    if (name is "mscorlib" or "netstandard" or "System" || name.StartsWith("System.", StringComparison.Ordinal))
    {
        return ".NET";
    }

    var forward = type.Module.AssemblyResolver is BuiltAssemblyResolver resolver
        ? resolver.ForwardOf(name, type.FullName)
        : null;
    return forward == null ? name : OwnerOf(forward);
}

Visibility VisibilityOf(bool isPublic, bool isInternal) =>
    isPublic ? Visibility.Public : isInternal ? Visibility.Internal : Visibility.Private;

// The visibility of a type: the lowest visibility of the type and of each type that contains it.
Visibility VisibilityOf(TypeDefinition type)
{
    if (!type.IsNested)
    {
        return type.IsPublic ? Visibility.Public : Visibility.Internal;
    }

    var own = VisibilityOf(
        isPublic: type.IsNestedPublic || type.IsNestedFamily || type.IsNestedFamilyOrAssembly,
        isInternal: type.IsNestedAssembly || type.IsNestedFamilyAndAssembly);
    var outer = VisibilityOf(type.DeclaringType);
    return own > outer ? own : outer;
}

// True when an assembly names friend in InternalsVisibleTo.
bool IsFriendOf(AssemblyDefinition owner, string friend) =>
    owner.CustomAttributes
        .Where(attribute =>
            attribute.AttributeType.FullName == "System.Runtime.CompilerServices.InternalsVisibleToAttribute")
        .Select(attribute => attribute.ConstructorArguments[0].Value as string ?? string.Empty)
        .Any(name => string.Equals(name.Split(',')[0].Trim(), friend, StringComparison.OrdinalIgnoreCase));

// Null when the assembly named friend can see a type or a member, or else the reason that it cannot. An
// internal one is visible only when its assembly names friend in InternalsVisibleTo.
string VisibilityProblemOf(string what, Visibility visibility, AssemblyDefinition owner, string friend)
{
    switch (visibility)
    {
        case Visibility.Public:
            return null;
        case Visibility.Private:
            return $"{what} is private";
        default:
            return IsFriendOf(owner, friend)
                ? null
                : $"{what} is internal, and {owner.Name.Name} does not name {friend} in InternalsVisibleTo";
    }
}

Task("Publish")
    .Description("Pushes the one package this build's tag names to nuget.org.")
    .IsDependentOn("Verify-Published-Dependencies")
    .Does(() =>
{
    // Gated on a tag, and a tag build publishes exactly the one package its tag names, so the order
    // packages reach nuget.org is the order their tags are pushed. Verify-Published-Dependencies
    // refuses a package that is early. RELEASING.md gives the order.
    var tag = ReleaseTag();
    if (string.IsNullOrEmpty(tag))
    {
        Information("Not a tag build, and no --tag was given - skipping NuGet push.");
        return;
    }

    // A rehearsal pushes to a folder only. From a machine, a push to a URL is a real release, and
    // nobody can replace a version on nuget.org.
    if (!IsTagBuild() && FeedUrl() != null)
    {
        throw new Exception(
            $"--tag rehearses a release, and a rehearsal pushes only to a folder, not to {nugetSource}. " +
            "Give --nuget-source=<folder>. A release pushes its tag, and GitHub Actions publishes it.");
    }

    // Minted by the NuGet login step in build.yml through trusted publishing; nothing here stores a
    // key. Thrown rather than skipped: a tag build that quietly released nothing is the failure
    // hardest to notice. A push to a folder needs no key.
    var apiKey = EnvironmentVariable("NUGET_API_KEY");
    if (IsTagBuild() && string.IsNullOrEmpty(apiKey))
    {
        throw new Exception(
            "NUGET_API_KEY is not set. It is minted by the NuGet login step in "
            + ".github/workflows/build.yml, which exchanges this run's OIDC token for a short-lived "
            + "key. An empty value means that exchange did not happen or was refused - check that a "
            + "trusted publishing policy for this repository and workflow exists on nuget.org, owned "
            + "by the MorseCodeSoftware organization.");
    }

    // Verify-Release-Order already failed for a tag that names no package, more than one, or a version
    // that IsReleaseVersion refuses, and its failure skips this job. Checked again, and against the
    // version in the package file. Thus, this target alone never pushes the wrong package or the wrong
    // version, or quietly pushes none.
    var (packageId, _, taggedVersion) = PackageOfTag(tag, PackagesByPrefix());
    Information("Tag '{0}' releases {1} {2}.", tag, packageId, taggedVersion);

    var package = PackageFileOfTag(tag, packageId, taggedVersion);
    Information("Pushing {0} to {1}", package.GetFilename(), nugetSource);

    // --skip-duplicate makes re-running a tag build a no-op for a package it already pushed.
    DotNetNuGetPush(
        package.FullPath,
        new DotNetNuGetPushSettings
        {
            ApiKey = string.IsNullOrEmpty(apiKey) ? null : apiKey,
            Source = nugetSource,
            SkipDuplicate = true,
        });
});

// Inspect-Code is listed last so a default run still packs first: leaving the packages and the
// coverage behind is worth more than failing a few seconds earlier.
Task("Default")
    .Description(
        "Restore, build, test with coverage, pack, check the published packages against the new ones, run " +
        "the analyzers on their oldest Roslyn, and inspect.")
    .IsDependentOn("Verify-Binary-Compatibility")
    .IsDependentOn("Verify-Roslyn-Floor")
    .IsDependentOn("Inspect-Code");

RunTarget(target);
