---
title: "Ignore messages of the Vulkan loader about duplicate layers in the GPU tests"
kind: problem
status: pending
created: 2026-12-30
summary: "On a Mac with two installations of the Vulkan SDK, the first GPU test of each run fails, because a warning of the loader counts as an error of the validation."
---

## Why
With the environment of the Vulkan SDK 1.4.370.0 loaded and other layers in `/usr/local/share/vulkan/explicit_layer.d`, the test that runs first fails, whichever it is:

- `Area_IsAsInACompleteFrame` when all tests or only these run
- `ManyFrames_AreTheSameAsWithANewRenderer` when only `ReuseTests` run

The message is `[Warning] General - (VK_OBJECT_TYPE_INSTANCE) Removing layer VK_LAYER_LUNARG_api_dump (…) because it is a duplicate of …`. Without `VK_ADD_LAYER_PATH` it is another one of the loader: `Path to given binary … was found to differ from OS loaded path …`. All other tests pass (2584 of 2586, one skipped).

## What to do
Leave out messages of the kind General about the instance that come from the loader, or read and drop what has come when the device was created. Messages of the validation must still fail a test.

## Where
`src/XenoAtom.Drawing.Vulkan.Tests/GpuDevice.cs`, `CheckMessages`
