---
title: "Publish a tagged version also when main has moved during the tests"
kind: problem
status: pending
created: 2026-12-30
summary: "The job that publishes waits more than an hour for all tests, and publishes only when the tag is still the last commit of main. Version 0.3.0 was skipped because of this."
---

## Why

The tag `0.3.0` was tested and green, but no package of it is on NuGet. In `.github/workflows/ci.yml`, the job `build` runs after all jobs `test`, which take 60 to 85 minutes. dotnet-releaser then publishes only when the tagged commit is the last one of `main`. A push to `main` during this time, also one that changes only a doc, makes it skip the packages, and the run is still green. Version `0.4.0` was published because nobody pushed until it had ended.

## What to do

One of these:

- Let the job of a tag check out the tag, and publish without looking at `main`, when dotnet-releaser has or gets an option for it.
- Or let the run fail when it was started by a tag and has published nothing, so that somebody sees it, and say in `doc/development.md` that nobody pushes to `main` before the packages are out.

A tag that has published nothing can be repaired only with a new version today.

## Where

`.github/workflows/ci.yml` (job `build`), `src/dotnet-releaser.toml`, `doc/development.md` ("Versions and releases").
