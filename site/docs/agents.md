---
title: Skills for coding agents
---
# Skills for coding agents

The packages bring instructions for coding agents, as [agent skills](https://agentskills.io). With them, an agent knows the types of this library, the order of the calls, and what is slow. Each skill is for one kind of task, and an agent reads only the files that it needs.

## Install them

Restore your project. Then run this in the root of your repository:

```sh
dotnet tool install --global dotnet-package-skills --prerelease
dotnet-package-skills install
```

This copies the skills of your packages into `.agents/skills`, where many agents look for them. Run `install` again after you update the packages, so that the skills match the version you use.

For Claude Code, choose its folder:

```sh
dotnet-package-skills install --destination .claude/skills
```

The [tool](https://github.com/NuGet/Client.Tools/tree/main/dotnet-package-skills) comes from the NuGet team and is a preview, so its commands can still change.

## What each package brings

| Package | Skill | For |
| :--- | :--- | :--- |
| `XenoAtom.Drawing` | `xenoatom-drawing` | Shapes, paths, paints, pictures, and the way to a bitmap. Start here |
| | `xenoatom-drawing-images` | Image files, pixels, animations and video |
| | `xenoatom-drawing-effects` | Layers, masks, shadows, blurs, filters and planes |
| | `xenoatom-drawing-performance` | Redrawing only what changed, allocations, memory and statistics |
| `XenoAtom.Drawing.Text` | `xenoatom-drawing-text` | Fonts, layouts, editing and your own text engine |
| `XenoAtom.Drawing.Vulkan` | `xenoatom-drawing-vulkan` | Windows, textures and HDR with Vulkan |
| `XenoAtom.Drawing.Metal` | `xenoatom-drawing-metal` | The same with Metal |
| `XenoAtom.Drawing.Svg` | `xenoatom-drawing-svg` | SVG files |

The tool looks only at packages that your project references itself, and not at the ones that they bring. So also add `XenoAtom.Drawing` if your project has only one of the others:

```sh
dotnet add package XenoAtom.Drawing
```

## Without the tool

Each skill is a folder with Markdown files. Copy the ones you want from the `skills` folder of the package to the place where your agent looks:

```sh
mkdir -p .claude/skills
cp -R ~/.nuget/packages/xenoatom.drawing/*/skills/* .claude/skills/
```

If you have several versions of the package, name one in the place of the star. You can also read the skills [in the repository](https://github.com/XenoAtom/XenoAtom.Drawing/tree/main/skills), which can be newer than your package.

The files are plain text. Look at them before you commit them, as with any instruction that your agent follows.
