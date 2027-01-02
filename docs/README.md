# Documentation site

Sources of <https://linq2db.github.io>: articles, table of contents and the docfx configuration under
`source/`, API reference generated from the projects under `Source/`. The Contributing article includes the
repository's `CONTRIBUTING.md`. Code samples with SQL come from the projects under `samples/`, see
[Samples](#samples).

`source/redirects/` keeps old URLs working: each file there is a static HTML page that sends the browser to
the new location, `#anchor` included, published at the path it has under `redirects/`
(`redirects/articles/faq.html` becomes `articles/faq.html`). When an article moves or is renamed, add a stub
for its old path; the site is on GitHub Pages, which has no server-side redirects. API pages get no stubs.

## Building locally

```powershell
./docs/build.ps1                    # output: .build/docs/_site
./docs/build.ps1 -WarningsAsErrors  # what CI runs
./docs/build.ps1 -ArticlesOnly      # samples and articles only; output: .build/docs/_preview
```

Needs only the .NET SDK from `global.json`; tested on Windows only. The script cleans the previous output, downloads the pinned
docfx on first use (cached under `.build/docfx/<sha256>/`), builds `LinqToDB.FSharp` (its API is read from
the built assembly), generates the [samples](#samples) and runs docfx. Open `.build/docs/_site/index.html`,
or serve it with `dotnet .build/docfx/<sha256>/docfx.dll serve .build/docs/_site`.

`-ArticlesOnly` is for editing articles: it skips the API metadata and pages, which take nearly all of a
full build, and resolves links to the API through the xref map of the last full build, so run a full build
once first. Links from articles to the API are checked, but the API pages themselves are not in `_preview`.
It takes seconds once the samples and the libraries they use are built, and can be combined with
`-WarningsAsErrors`.

When you edit the theme, docfx copies `source/templates/custom/public/` (`main.css`, `main.js`)
unchanged into `.build/docs/_site/public/`. For a CSS or JS change, copy the file there and reload
the page; no rebuild is needed. A change to content or to `docfx.json` needs a build, but a
build-only pass reuses the API metadata of the last full build and takes minutes:
`dotnet .build/docfx/<sha256>/docfx.dll build docs/source/docfx.json`.

## Samples

A sample is one block with the code in C# and F# and the SQL of every database, switched by the reader. All of
it comes from compiled code in `samples/`; nothing in the block is written by hand.

- `CSharp/` and `FSharp/` hold the shop data model (`ShopDb`) and one file per article under `Articles/`, with
  a method per sample.
- `Generator/` pairs the two versions by id, generates the SQL without a database, checks it and writes one
  include per sample to `source/samples/` (not committed). `build.ps1` runs it before docfx.

A new article needs a class `CSharp/Articles/<Name>.cs` and a module `FSharp/Articles/<Name>.fs`, both named like
their file and marked with `[Article("<article>")]`. Add the F# file to `DocsSamples.FSharp.fsproj`: a file that is
not listed there is reported as a missing F# version.

To add a sample, write a method in both projects and include it in the article:

```csharp
[Sample("cheap-products")]
public static IQueryable CheapProducts(ShopDb db)
{
	// <sample cheap-products>
	var query =
		from p in db.Products
		where p.Price < 100
		select p;
	// </sample>

	return query;
}
```

```fsharp
[<FSharpSample("cheap-products")>]
let cheapProducts (db: ShopDb) =
    // <sample cheap-products>
    let query =
        query {
            for p in db.Products do
            where (p.Price < 100m)
            select p
        }
    // </sample>
    query
```

```markdown
[!include[](~/samples/<article>/cheap-products.md)]
```

The page shows what is between the markers. A method returns its query, or `void` when it changes data; such a
sample shows every command it sends. One that reads rows itself returns them, as `IEnumerable`: the run on real
databases then compares them too, not only the shop's tables. Name the members of a projection in alphabetical
order: F# sorts the fields of an anonymous record, and the SQL of both versions has to be the same.

| Setting | Where | Meaning |
|---|---|---|
| `[Article(name)]` | class, F# module | Folder of the includes. `Databases` replaces the default list for its samples; `SqlWidth` is the longest SQL line |
| `Databases` | `[Sample]` | The databases to show. Default: the article's list, then `_sampleDatabases` in `source/docfx.json` |
| `Unsupported`, `Refusal` | `[Sample]` | Databases Linq To DB refuses to generate the sample for, and a part of the exception's message. They show a text instead of SQL |
| `UnsupportedText` | `[Sample]` | That text; `{0}` is the database |
| `NoFSharp` | `[Sample]` | Why there is no F# version; shown instead of the code |
| `NoRows` | `[Sample]` | The generator reads no rows: for a query that can't read its row of `NULL` |
| `SqlDiffers` | `[FSharpSample]` | Why the SQL of the F# version differs, for maintainers: the page doesn't show it. The SQL on the page then follows the chosen language |
| `[KnownIssue(database, issue, error)]` | method | The database refuses the generated SQL because of a bug: a link to the issue and a part of the error |

The databases and the versions their SQL is generated for are listed in `Generator/Database.cs`.

Code that makes no SQL, such as mapping or configuration, goes into a file under `Snippets/` of the C# or F#
project. It is compiled, and the page shows the part between `// <name>` and `// </name>`. A new F# file also goes
into `DocsSamples.FSharp.fsproj`:

```markdown
[!code-csharp[](~/../samples/CSharp/Snippets/Mapping.cs#fluent)]
```

The demo on the landing page (`source/index.md`) has its own switches, made with CSS only, and no check covers them:

- a new tab needs a radio with its label, a `demo-panel-<n>` and its line in the visibility rule of `main.css`.
  The rules for `#demo-tab-8` and `.demo-panel-8` belong to Temp Table and move with it;
- a database added to `_sampleDatabases` needs a radio with its label and a `#demo-dialect-<id>` line in the same
  rule. Without them its SQL is on the page, but nobody can open it.

The generator fails when a version is missing, when the SQL of C# and F# differs in anything but aliases and whitespace,
when a database marked as unsupported translates the sample or another one doesn't, when a sample or a snippet is
empty or on no page, when a page includes one that doesn't exist, and when the F# project doesn't compile a snippet
file. `build.yml` runs the same checks on every pull request:

```powershell
dotnet run -c Release --project docs/samples/Generator -- --check
```

The `Run samples` job of `docs.yml` also runs every sample on real databases: they have to accept the SQL, which
has to be the SQL shown, and return the same rows, at least one, to C# and F#. A sample that returns nothing has to
change the shop's tables, in the same way in both languages. The order of the rows and the associations that
`LoadWith` fills aren't compared, and a sample without an F# version has nothing to compare with. To run it locally, put the
connection strings into a JSON file under `.build/`, which git ignores, as at the end of
`Build/CI/docs-sample-databases.sh`. **It drops and creates the shop's tables**, so use a database that has none
of your own:

```powershell
dotnet run -c Release --project docs/samples/Generator -- --live .build/databases.json --only postgresql,sqlite
```

## Command-line tool reference

The pages in `source/documentation/cli/reference/` are generated from the options that `linq2db.cli` defines
in code, so don't edit them. The tests of the tool fail when a page doesn't match the code. After changing an
option or its help text, regenerate the pages and commit them:

```powershell
$env:LINQ2DB_UPDATE_CLI_DOCS = '1'
dotnet test --project Tests/LinqToDB.CLI/Tests.LinqToDB.CLI.csproj -c Testing --filter "FullyQualifiedName~CliReferenceDocsTests"
Remove-Item Env:LINQ2DB_UPDATE_CLI_DOCS
```

`-c Testing` builds one target framework, so that two test runs don't write the same files at the same time.

The other pages in `source/documentation/cli/` are written by hand, and so is the `toc.yml` there: add an entry for a
new command.

## Publishing

`.github/workflows/docs.yml` builds the site on every pull request that touches `docs/`, `README.md`,
`CONTRIBUTING.md`, the build settings it depends on (`global.json`, `Directory.Build.props`,
`Directory.Packages.props`, `Source/**/Directory.Build.props`, `Source/Analyzers.Common.props`) or the
workflow itself, runs the samples on real databases when the pull request touches them or targets `release`,
and publishes the site to `linq2db/linq2db.github.io` when a GitHub release is published,
prereleases included. It publishes only after both jobs succeed; when a database didn't start, re-run the failed
job. The site is a single snapshot replaced on every deploy, so a release whose version
is below the highest existing `v*` tag (a servicing release, or a stable release while a higher preview
exists) is not deployed: its tree lacks the release-notes pages of newer versions, which packages link to.
To re-publish the latest release:

```
gh workflow run docs.yml --repo linq2db/linq2db --ref v<version> -f deploy=true
```

The same version check applies to a dispatch, so it deploys nothing from a lower tag. Tags up to v6.6.0
carry a workflow without the check: never dispatch, re-run or re-publish those, as that would replace the
site with that tag's tree. Don't re-run an older deploying run either: "Re-run failed jobs" and a re-run of a
single job reuse the answer the check gave back then, and can deploy over a newer release. To check what the
guard decides for a tag without deploying, dispatch with `-f guard_tag=v<version>` and read the `Release guard`
step of the build.

Deployment uses the `DOCS_DEPLOY_KEY` secret of the `docs` environment, which only accepts `v*` tags.

## Release notes

`source/documentation/release-notes/` holds one page per release, `<version>.md`; prereleases are sections of
their final release's page. Each page carries its release date (the NuGet publish date; for the few versions
nuget.org does not list — 4.0.0's previews and release candidates, 1.0.7.5 — the date of the git tag's
commit, which can be a day or more earlier) as `releaseDate:` in the front matter and as a "Released …"
line under the title. The release preparation writes the new
version's page with `/release-notes` and regenerates the folder's `toc.yml` and `index.md` as a whole, plus
the home page's "What's new" link (between the `rn:latest` markers) — hand edits to those three are
overwritten; `release-notes-draft.ps1 -Action rebuild-nav` regenerates them after a page's date is fixed. In the version page being
prepared, correct an entry in its draft under `.claude/release-notes/` and re-run it rather than editing the
generated text; pages of released versions are ordinary files, fixed by an ordinary PR. `main.css` limits "In this article" to H2 headings on these pages through the
modern template's `link-secondary` class for H3 entries, and replaces the "Previous" / "Next" labels of the
article footer with the adjacent versions; after a docfx update, check that a release-notes page still
lists only its components there and that its footer still names the versions.

## Analyzer rules

`source/documentation/analyzers/` holds one page per rule of the `linq2db.Analyzers` package, `<id>.md` (front
matter `uid: analyzers-<id in lower case>`, first heading `# <id>: <title>`), plus a hand-maintained
`index.md` table and `toc.yml`. Each rule's `helpLinkUri` points at the page's site URL. A new or changed
rule updates its page, index row and toc entry in the same PR; `Tests/Tests.Analyzers/AnalyzerDocumentationTests`
fails when a page, its index link or its toc entry is missing, or when a help link, packed readme link or
`AnalyzerReleases.*.md` link is missing or is not the page's site URL. It does not compare titles, severities or
versions: check those by hand.

## Why a custom docfx build

linq2db documents many assemblies in one docfx project and many of them declare the same namespaces,
most of all `LinqToDB`. A docfx UID is derived from the fully qualified name of an API alone, so those
APIs collide: pages overwrite each other, `DuplicateUids` is reported and links resolve to whichever
assembly happened to win. See <https://github.com/dotnet/docfx/issues/8966>.

`source/docfx.json` therefore uses an option that is not in released docfx yet
(<https://github.com/dotnet/docfx/pull/11090>):

- **`assemblyUids`** — the assemblies whose APIs carry the assembly they are declared in as a component of
  their UID, as in `linq2db.Tools::LinqToDB.Tools.Activity.ActivityStatistics`. It sits at the top level of
  `docfx.json` next to `metadata`, because every metadata entry has to agree: an entry mints UIDs for the
  APIs it references as well as the ones it documents.

The assembly is a component of the identity, not a namespace segment: `LinqToDB` still reads as `LinqToDB`
in titles, breadcrumbs and links, and only the UID and the file name carry the assembly (`::` becomes `--`
in file names). Nothing displayed names the assembly, because `assemblyLabel` is left at its default of
`none`.

It also uses options that exist only in the fork:

- **`targetFrameworks`** with **`defaultFramework`** and **`variantIgnore`** — every target framework of a
  project on one set of pages, which say what each API applies to and what differs.
- **`axes`** — the same for the Entity Framework Core projects, which build one assembly,
  `linq2db.EntityFrameworkCore`, against different EF Core versions. To add a version, add its project to
  `files` and a value to the axis.
- **`_enableApiAppliesToPicker`**, **`_disableApiAppliesToFrameworks`** and **`_enableApiImplementingTypes`** —
  the framework and EF Core pickers in the navigation bar, `Applies to` without frameworks on EF Core
  pages, and the list of implementing types on interface pages.

## How the docfx build is produced

`docfx-version.json` pins a `docfx.zip` released from <https://github.com/MaceWindu/docfx>, branch
`custom/linq2db-full`: upstream `main` plus dotnet/docfx#11090, dotnet/docfx#11219, dotnet/docfx#11264, the
fork's own multi-framework work and small fixes (its pull requests), and the `linq2db-build.yml` workflow.
Roslyn is the one upstream uses for net11.0. Pushing a `linq2db-<yyyymmdd>-<sha7>` tag there runs that
workflow, which builds the templates and
`dotnet publish src/docfx -c Release -f net11.0`, and attaches `docfx.zip` and `docfx.zip.sha256` to a
release of that tag. Copy the tag, asset URL and the hash from `docfx.zip.sha256` into
`docfx-version.json`.

docfx's Roslyn must be at least the `Microsoft.CodeAnalysis.CSharp` version `Source/CodeGenerators` is
built against (the netstandard2.0 pin in `Directory.Packages.props`). With an older one the CodeGenerators
source generator does not load, the build fails with `CS8795` on `ExpressionBuilder.FindBuilderImpl`, and
docfx reports `No .NET API detected`. The release preparation (`/release-deps`) re-syncs the fork with
upstream and checks this.

## When can this go away

Once `assemblyUids` and the fork's options above ship in a released docfx, replace the download in
`build.ps1` with the `docfx` tool and drop `docfx-version.json`. `source/docfx.json` does not need to change.
