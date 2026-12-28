# Releasing

Each package in this repository releases on its own, from a tag. The tag is the project's
`MinVerTagPrefix` followed by the version, such as `morsecode-mvvm-x.y.z`. Pushing the tag starts
the Build workflow. Its Publish job pushes that one package to nuget.org, and only that package.

In this file, `x.y.z` stands for the version you release. Put the real one in its place.

The version in a tag is three numbers, such as `1.2.3`, and can end with a prerelease part, such as
`1.2.3-rc.1`. Each number is at most 2147483647, the largest that MinVer reads. The package takes
its version from the tag only when the tag has that form. A tag such as `morsecode-mvvm-1.2` or
`morsecode-mvvm-1.2.3.0` would leave the package at the version of an earlier tag, so the build
refuses it before it builds anything.

nuget.org accepts a prerelease part only when it starts with a letter or has a dot. So `1.2.3-rc1`
and `1.2.3-rc.1` are fine, and `1.2.3-0` and `1.2.3-1` are not. The build refuses such a tag too,
and the pack fails when a package, or the range of one of its dependencies, has such a version.

Write the prerelease part in lowercase. nuget.org and MinVer ignore its case, so to them
`1.2.3-RC.1` and `1.2.3-rc.1` are the same version, and the build refuses a tag with a capital
letter there.

A stable version can't depend on a prerelease. While `MorseCode.StagedConstruction` has only
`x.y.z-rc.1`, the build of `morsecode-mvvm-x.y.z` fails in the pack, and nothing is published.
Release the stable version of the dependency first, or give the package a prerelease version too.
Only the package that the tag releases is checked. Every build packs every package, and the others
keep the stable version of their last tag even when they depend on a release candidate. They aren't
released, so they don't fail the build.

A version on nuget.org can't be replaced or deleted. So the order of the tags matters, and so does
the way they're pushed.

## Release notes

A package carries the release notes of its own version only. The pack takes the top section of the
`PackageReleaseNotes.md` beside the project, from the first line to the next line that holds a
version and nothing else, and adds a link to the file for the earlier versions.

So write the section for a version before you tag it. The first line of the file must be the
version in the tag, such as `x.y.z`, and the release-order check fails before the build when it
isn't. A prerelease takes the section of its release: the tag `morsecode-mvvm-x.y.z-rc.1` needs the
first line `x.y.z`.

nuget.org refuses a package whose release notes are longer than 35,000 characters. The pack fails
when the top section and the link are over that, counted with two characters for each line end.
Every build packs, so a section that is too long fails the pull request that wrote it, and not the
release.

Every package needs that file. The pack also fails for a project that packs and has no
`PackageReleaseNotes.md`, and when the top section has nothing below its first line: an empty
file, a file that starts with a blank line or a title, or one whose lines end in CR only. The error
names the file to write.

## Steps

1. **Find what has to release with the package.** Run the release-order check for the tag you mean
   to push, on the commit you mean to tag:

   ```bash
   dotnet cake --target=Verify-Release-Order --tag=morsecode-controls-ui-avalonia-x.y.z
   ```

   If a package that it compiles against changed after its own last tag, the check fails and lists
   those packages in the order to release them. Release them first, starting at the top of the list.
   A change to a Markdown file in a package's folder, such as its README or its release notes,
   doesn't count, because it doesn't change what the other packages compile against.

   The check also fails for a tag that names no package, for a tag whose version doesn't have the
   form above, and when the first line of the package's `PackageReleaseNotes.md` isn't the version
   in the tag. The message says what it expected.

   It fails too when the commit isn't in the history of `origin/main`. It reads `origin/main` as
   your clone has it, so fetch first.

2. **Tag the commit**, on `main`:

   ```bash
   git tag morsecode-stagedconstruction-x.y.z <commit>
   ```

   The build of a tag runs the same check before it builds. A tag on a commit that `main` doesn't
   contain, such as the head of a pull request branch, fails there, and nothing is published.

3. **Push the tags of the first wave, each in a push of its own:**

   ```bash
   git push origin morsecode-stagedconstruction-x.y.z
   ```

   A wave is a set of packages that don't depend on each other, so they can release at the same
   time. [Release waves](#release-waves) lists them. The builds of one wave can run side by side, so
   push its next tag without waiting for the build of the last one.

   Don't push several tags in one push. GitHub starts no workflow at all when more than three tags
   arrive in one push, so nothing builds and nothing publishes, with no error.

   Each tag has a run of its own. When its build and its inspection pass, its Publish job waits for
   your approval. Open the run, choose **Review deployments**, select `release`, and choose
   **Approve and deploy**. Do this for every run of the wave.

4. **Wait until nuget.org lists the versions that the next wave depends on**, not just until the
   Publish jobs are green. nuget.org validates and indexes a package after it accepts it, which
   usually takes less than 15 minutes. A version is listed when it appears at
   `https://api.nuget.org/v3-flatcontainer/<package id in lowercase>/index.json`.

5. **Release the next wave.** Run the check of step 1 for each of its tags, then push them as in
   step 3. Repeat from step 4 until the last wave is out.

## Release waves

A package goes in the wave after the last package of this repository that it depends on:

| Wave | Packages | Waits for |
| --- | --- | --- |
| 1 | `MorseCode.StagedConstruction`, `MorseCode.Analyzers` | Nothing |
| 2 | `MorseCode.Mvvm` | `MorseCode.StagedConstruction` |
| 3 | `MorseCode.Controls.ViewModels` | `MorseCode.Mvvm` |
| 4 | `MorseCode.Controls.UI` | `MorseCode.Controls.ViewModels` |
| 5 | `MorseCode.Controls.UI.Avalonia`, `MorseCode.Controls.UI.Wpf` | `MorseCode.Controls.UI` |

Leave out each package that has nothing to release, and each wave that is then empty. A package
that nothing waits for doesn't hold up the next wave: `MorseCode.Mvvm` can go as soon as nuget.org
lists `MorseCode.StagedConstruction`, whether or not `MorseCode.Analyzers` is out.

The project references between the packages decide the waves, so a change to one of those changes
this table.

## The first 1.0.0

The first 1.0.0 isn't a release of one package. Every range that a published 0.x package has for
another package here ends before 1.0.0, so a package at 1.0.0 pairs with none of the published ones
above it. All seven packages go to 1.0.0 together, in all the waves, one after the other without a
break. That includes `MorseCode.Controls.UI`, which has no public API, and `MorseCode.Analyzers`,
which no other package depends on.

It starts with SodaFlow 7. The packages here wait for it, because their ranges end before the next
major version of SodaFlow.

1. **Move to SodaFlow 7.** Raise the version of each SodaFlow package in the projects, and commit
   the lock files that the restore rewrites. For a prerelease of SodaFlow, such as `7.0.0-rc.1`,
   write the whole range in the project, such as `[7.0.0-rc.1, 8.0.0-0.0)`:
   `src/Directory.Build.props` adds the upper bound only to a version of three numbers.
2. **Write the release notes.** The first line of each `PackageReleaseNotes.md` is `1.0.0`, also for
   a release candidate.
3. **Correct the texts that say the packages are before 1.0**: the root `README.md`,
   `docs/index.md`, and the first line and "Version ranges" of `docs/docs/packages.md`. Write the
   upgrade page for 1.0.0, in `docs/docs/upgrading.md`, with the new ids of the continuation rules.
4. **Release a candidate.** Go through all the waves with `1.0.0-rc.1`. Each package then depends on
   the candidates of the others. A stable package can't depend on a candidate, so don't mix the two.
5. **Try the candidate** in the samples and in an application.
6. **Release 1.0.0** in all the waves again. If a fix came after the candidate, release a candidate
   with the fix first, such as `1.0.0-rc.2`.

What to know about the candidate:

- Someone who tries it needs the candidate of every package they reference. With
  `MorseCode.Controls.UI.Avalonia` 0.3.2 beside `MorseCode.Mvvm` `1.0.0-rc.1`, the restore gives
  NU1608. The other way around, it fails with NU1605.
- One published package takes a candidate with no warning: `MorseCode.Mvvm` 0.1.0, whose range for
  `MorseCode.StagedConstruction` is `[0.1.0, 1.0.0)`. NuGet sorts `1.0.0-rc.1` before 1.0.0.
- `Verify-Binary-Compatibility` compares no published package with the candidate, because no range
  of a published package holds 1.0.0.

### Decided for 1.0.0

- No package has a build for .NET 6, whatever SodaFlow 7 does. An app on .NET 6 or .NET 7 takes the
  .NET Standard 2.0 build.
- The range for Avalonia on .NET 10 ends before the next major version of Avalonia, as the range for
  the other frameworks does.
- Each package of controls depends on one exact version of `MorseCode.Controls.UI`, because it calls
  the internal members of that package. So a release of `MorseCode.Controls.UI` needs a release of
  both.
- `Constructed<TResult>.Value` stays public.
- MC0003 stays a warning by default.
- The documentation site shows only the current version. The pages for 0.x don't stay online.

Three changes to `MorseCode.StagedConstruction` wait for 1.0.0, and don't go into a 0.4.0 before it:

- The continuation rules get new ids, MC0101 to MC0107, in place of MC1001 to MC1007.
- A new rule reports a second use of a handle. It ships with the new ids, as MC0108.
- `Unwrap` on `Constructor<T>` and `Stage<,,>` gives a value only for a result of that handle.

A 0.4.0 would be a breaking version, because it's below 1.0.0. `MorseCode.Mvvm` 0.3.0 doesn't accept
it, so it would need a release of every package above it, and 1.0.0 needs all of them again.

### Rehearse it

[Rehearse a release](#rehearse-a-release) works for all the packages at once. In the scratch clone,
put a section `1.0.0` at the top of each `PackageReleaseNotes.md`, commit it, and tag that commit
for each package with `1.0.0-rc.1`. Pack once, and then publish to the folder in the order of the
waves. The folder can start empty, because no package depends on a published one.

## When the check stops a release

The Publish job's first step, "Verify dependencies are published", reads the package it's about to
push. If the package depends on a package from this repository at a version that nuget.org doesn't
list yet, the step fails and nothing is pushed. This happens when a tag was pushed before its
dependency was listed, or when the dependency's own run failed.

Once nuget.org lists the dependency, open the failed run and choose **Re-run failed jobs**. That
runs the Publish job again, and the job pushes the package that the run already built. If the new
attempt can't download that package, **Re-run all jobs** builds it again from the same tag, at the
same version.

The same step fails, and so does the push itself, when the version of the package isn't the version
in the tag. That happens when the tagged commit already has a tag of the same package with a higher
version, because the package takes the highest one. Running the job again doesn't help: delete the
tag, and push one with the version you mean to release.

A red "NuGet login" step means that nuget.org refused to trade the job's token for a key, so
nothing was published. The trusted publishing policy and the job disagree: the workflow file of the
tagged commit doesn't name the `release` environment, or the policy names another one. For a tag on
an old commit, that is the guard at work, and the tag is the mistake. Otherwise, correct the policy
on nuget.org and run the failed jobs again.

## The settings that guard a release

A pushed tag is the release, and GitHub runs the workflow file and `build.cake` of the tagged
commit. So a tag on an old commit runs old checks, or none. These settings live outside the files of
the repository, so they hold for every commit. A repository admin makes them once, and nothing in
the tree shows whether they exist, which is why they're listed here.

1. **The `release` environment, with a required reviewer.** The Publish job names it
   (`environment: release` in `build.yml`). In the repository's Settings, under Environments, create
   `release`, select "Required reviewers", and add the person who releases. Leave "Prevent
   self-review" off, or the person who pushed the tag can't approve the job. Create the environment
   before the first tag build from a workflow file that names it: GitHub creates an environment that
   a workflow names and that doesn't exist, and the one it creates has no reviewer.
2. **The environment in the trusted publishing policy.** On nuget.org, in the policy for this
   repository, set "Environment" to `release`. The policy then holds only for a job in that
   environment, so a tag on a commit whose workflow file has no `environment` line gets no key.
3. **A ruleset for the release tags.** A tag ruleset that targets `morsecode-*` and restricts who
   may create, move, and delete a matching tag, with the person who releases on its bypass list.
   Then no other account can start a release or move a tag that published.

The first release after a change to any of these is its test, because only a tag runs the Publish
job. Do it with a prerelease version, such as `x.y.z-rc.1`, of a package that is due for a release.

## Rehearse a release

You can run the release on your own machine, against a folder instead of nuget.org. Do it in a
scratch clone, so the tags you add there can't be pushed by accident. Tag the commit in the clone,
pack, and then publish with `--tag` and a folder:

```bash
dotnet cake --target=Pack
```

```bash
dotnet cake --target=Publish --tag=morsecode-mvvm-x.y.z --nuget-source=C:/feed
```

Before the first Publish, copy into the folder the `.nupkg` of each package of this repository that
the new ones depend on and that nuget.org already has. For a release of only
`MorseCode.Controls.UI`, that is `MorseCode.Controls.ViewModels` at the version of its last tag. The
check reads only the folder, so without them it refuses every package that depends on them.

`--tag` stands in for the tag that GitHub Actions would build. Publish runs the dependency check
against the folder first, so a package whose dependency isn't in the folder yet is refused there,
just as it would be on nuget.org. With `--tag`, Publish pushes only to a folder: it refuses a URL,
so a rehearsal can't publish by mistake.

To try the packages, make a small app outside the repository, with a `nuget.config` that lists the
folder and nuget.org. Set `globalPackagesFolder` in it to a folder for the rehearsal only. NuGet
never downloads a version that its cache already has. In your normal cache, the rehearsed packages
would stand in for the released ones on your machine, because both have the same version.

Run the release-order check of step 1 in your own clone, not in the scratch clone. There,
`origin/main` is the `main` of the clone it was made from, which can be behind.

## After a release

The samples reference published packages at a pinned version. Moving them to the new version is a
change of its own, made in a pull request with the lock files that the restore rewrites.

The site is built from `main`, so a page can describe a version before nuget.org lists it. Such a
page says so in a note under its title:

```markdown
> [!NOTE]
> This page describes version x.y.z, which is not yet on nuget.org.
```

Remove each note, in a pull request, once nuget.org lists the version of the package that the page
needs:

- `MorseCode.StagedConstruction`: `docs/docs/staged-construction.md` and `docs/docs/multi-stage.md`.
- `MorseCode.Mvvm`: `docs/docs/view-models.md`, and `docs/docs/continuation-rules.md`, whose
  examples build on `ViewModelBase`.
- `MorseCode.Controls.ViewModels`, `MorseCode.Controls.UI.Avalonia`, and
  `MorseCode.Controls.UI.Wpf`: `docs/docs/virtualizing-items-control.md` and
  `docs/docs/write-a-control.md`.
- `MorseCode.Controls.UI.Avalonia` and `MorseCode.Controls.UI.Wpf`:
  `docs/docs/combo-box.md`, `docs/docs/maybe-converter.md`, and `docs/docs/run-on-dispatcher.md`.
- Every library that the page describes at the new version: `docs/docs/packages.md`.

The pages of the analyzers do this another way: `docs/docs/named-argument-order.md`,
`docs/docs/explicit-cast.md`, and `docs/docs/primary-constructor-parameter.md`. They install the
newest version of `MorseCode.Analyzers` on nuget.org, and mark each behavior that only a later
version has with a phrase such as "From version x.y.z". Once nuget.org lists that version, in a pull
request, change the `Version` of the package reference on the three pages. Then take out each mark
on them and on `docs/docs/packages.md`, so that each sentence states the behavior as it is.
