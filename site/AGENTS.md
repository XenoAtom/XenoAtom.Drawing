---
discard: true # No page of the website
---

# The website

The public website, <https://xenoatom.github.io/drawing>, built with [lunet](https://github.com/lunet-io/lunet). The rules for the whole repository are in [`../AGENTS.md`](../AGENTS.md).

## Where things are

| Path | What it is |
| :--- | :--- |
| `readme.md` | The front page, in HTML |
| `gallery.md` | One picture for each page of `samples/Gallery` |
| `docs/*.md` | The user guide |
| `docs/menu.yml`, `menu.yml` | The menu of the guide, and the one at the top. A new page needs an entry |
| `img/gallery/*.png` | Drawn by `dotnet run --project samples/Gallery -c Release -- docs`. A test compares them with the sample |
| `img/banner.png` | The picture of a link to the website, and the top of the readme. Drawn with the ones of the gallery |
| `img/web/*.webp` | Smaller copies for the front page and the gallery, made by `eng/images/web.sh` |
| `img/*.png` | The small pictures of the guide |
| `img/benchmarks.svg` | The chart of `docs/benchmarks.md`. `eng/images/benchmarks.py` draws it from the reports, and prints the numbers of the page |
| `.lunet/layouts`, `.lunet/css`, `.lunet/js` | The look, over the [template of XenoAtom](https://github.com/XenoAtom/lunet_template): the header and the footer, the front page, the gallery |
| `.lunet/includes` | The description of a page, and the links to the style sheet and the scripts. Their address has the time of the build, so that a browser never shows a new page with old styles |
| `config.scriban` | The name, the address, and the packages of the API reference with a line about each. The pages of the reference show these lines, because two packages share a namespace |
| `../src/*/apidocs/*.md` | What the API reference says about each namespace. `<xref:XenoAtom.Drawing.Picture>` is a link to a type. If several projects have a namespace, lunet only reads the file of the first one in `config.scriban` |

How the library works inside, and how to work on it, is in [`../doc`](../doc/readme.md). It does not belong here.

## Build

```sh
dotnet tool install -g lunet
cd site
lunet --define skip_api=true serve   # http://localhost:4000/drawing/
lunet build                          # the whole site, in .lunet/build/www
```

Without the API reference, a build takes seconds. Restart `serve` after a change of `config.scriban` or a new layout.

The repository [XenoAtom/drawing](https://github.com/XenoAtom/drawing) deploys the site. Start its workflow `site` by hand after a push to `main`.

## Writing the guide

- **Write for someone who uses the library.** Say what they can do and how. Leave out how the renderer does it, how we measured it, and what may come later.
- **Start a page with one sentence** that says what it is for, then the smallest complete example.
- **Short sentences, one idea each.** Use `you` and active verbs. Prefer common words.
- **Code before prose.** All C# is compiled by `src/XenoAtom.Drawing.Docs.Tests`. A block that cannot compile has `<!-- does not compile: reason -->` on the line above it.
- **A list has up to six points**, and a point up to two sentences. Use a table to choose between things.
- **Edge cases go into the XML docs** of the member, which the API reference shows. The guide has only those that a reader meets early.
- **No numbers of one computer**, except in `docs/benchmarks.md`.
- **Length:** 400 to 1,300 words. Above 1,800, split the page or cut it.
- **Front matter** has a `title`. The first heading repeats it.
- **Headings** start with a letter and have only letters, digits, spaces, commas and hyphens. Their links are then the same on GitHub and on the website.
- **Links between pages** are relative, with `.md`. A test follows them.
