# Releasing

Each package in this repository releases on its own, from a tag. The tag is the project's
`MinVerTagPrefix` followed by the version, such as `morsecode-mvvm-0.3.0`. Pushing the tag starts
the Build workflow. Its Publish job pushes that one package to nuget.org, and only that package.

A version on nuget.org can't be replaced or deleted. So the order of the tags matters, and so does
the way they're pushed.

## Steps

1. **Find what has to release with the package.** Run the release-order check for the tag you mean
   to push, on the commit you mean to tag:

   ```bash
   dotnet cake --target=Verify-Release-Order --tag=morsecode-controls-ui-avalonia-0.3.0
   ```

   If a package that it compiles against changed after its own last tag, the check fails and lists
   those packages in the order to release them. Release them first, starting at the top of the list.

2. **Tag the commit**, on `main`:

   ```bash
   git tag morsecode-stagedconstruction-0.3.0 <commit>
   ```

3. **Push one tag at a time:**

   ```bash
   git push origin morsecode-stagedconstruction-0.3.0
   ```

   Don't push several tags in one push. GitHub starts no workflow at all when more than three tags
   arrive in one push, so nothing builds and nothing publishes, with no error. Up to three tags in
   one push build at the same time, in no particular order.

4. **Wait until nuget.org lists the version**, not just until the Publish job is green. nuget.org
   validates and indexes a package after it accepts it, which usually takes less than 15 minutes.
   The version is listed when it appears at
   `https://api.nuget.org/v3-flatcontainer/<package id in lowercase>/index.json`.

5. **Push the next tag**, and repeat from step 4 until the last package is out.

## When the check stops a release

The Publish job's first step, "Verify dependencies are published", reads the package it's about to
push. If the package depends on a package from this repository at a version that nuget.org doesn't
list yet, the step fails and nothing is pushed. This happens when a tag was pushed before its
dependency was listed, or when the dependency's own run failed.

Once nuget.org lists the dependency, open the failed run and choose **Re-run failed jobs**. That
runs the Publish job again, and the job pushes the package that the run already built. If the new
attempt can't download that package, **Re-run all jobs** builds it again from the same tag, at the
same version.

## Rehearse a release

You can run the release on your own machine, against a folder instead of nuget.org. Do it in a
scratch clone, so the tags you add there can't be pushed by accident. Tag the commit in the clone,
pack, and then publish with `--tag` and a folder:

```bash
dotnet cake --target=Pack
```

```bash
dotnet cake --target=Publish --tag=morsecode-mvvm-0.3.0 --nuget-source=C:/feed
```

`--tag` stands in for the tag that GitHub Actions would build. Publish runs the dependency check
against the folder first, so a package whose dependency isn't in the folder yet is refused there,
just as it would be on nuget.org. With `--tag`, Publish pushes only to a folder: it refuses a URL,
so a rehearsal can't publish by mistake.

## After a release

The samples reference published packages at a pinned version. Moving them to the new version is a
change of its own, made in a pull request with the lock files that the restore rewrites.

The site is built from `main`, so a page can describe a version before nuget.org lists it. Such a
page says so in a note under its title. Remove each note, in a pull request, once nuget.org lists
the version of the package that the page needs:

- `MorseCode.StagedConstruction` 0.3.0: `docs/docs/staged-construction.md` and
  `docs/docs/multi-stage.md`.
- `MorseCode.Mvvm` 0.3.0: `docs/docs/view-models.md`, and `docs/docs/continuation-rules.md`, whose
  examples build on `ViewModelBase`.
- `MorseCode.Controls.UI.Avalonia` 0.3.0: `docs/docs/packages.md`,
  `docs/docs/virtualizing-items-control.md`, `docs/docs/combo-box.md`, and
  `docs/docs/maybe-converter.md`. This package depends on the other libraries at 0.3.0, so they are
  listed by then, and `packages.md` describes all of them.

The pages of the analyzers do this another way. They install `MorseCode.Analyzers` 0.1.2, the
newest version on nuget.org, and mark each behavior that only 0.1.3 has with "From version 0.1.3".
Once nuget.org lists `MorseCode.Analyzers` 0.1.3, in a pull request, change `Version="0.1.2"` to
`Version="0.1.3"` in `docs/docs/named-argument-order.md`, `docs/docs/explicit-cast.md`, and
`docs/docs/primary-constructor-parameter.md`. Then take out each mark of 0.1.3 on those pages and
on `docs/docs/packages.md`, such as "From version 0.1.3" or "from 0.1.3", so that each sentence
states the behavior as it is.
