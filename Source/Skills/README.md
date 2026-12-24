# Agent Skills <!-- omit in toc -->

This directory holds the [Agent Skills](https://agentskills.io/) that ship inside the linq2db NuGet
package. A skill is a folder with a `SKILL.md` entry point (YAML frontmatter with `name` and
`description`, then instructions) and supporting files. Coding agents load it to write and review
code that uses linq2db, with guidance that matches the package version.

These files are package content, not maintainer documentation and not library source code.

## Layout

The layout follows the [Agent Skills specification](https://agentskills.io/specification) and the package layout
that NuGet's `dotnet-package-skills` tool reads: one folder per skill under `skills/` in the package, each with a
`SKILL.md`.

| Path | Role |
| --- | --- |
| `README.md` | This file (maintainers only; not packed). |
| `linq2db/SKILL.md` | Skill entry point: what linq2db is, its architecture, the traps that most often produce wrong code, and the Areas list that links every reference. |
| `linq2db/references/<area>.md` | Optional references, one area each, opened only when a task needs them. One level: no subfolders. |

`Source/LinqToDB/LinqToDB.csproj` packs `linq2db/**/*.md` into the package as:

```text
skills/
  linq2db/
    SKILL.md
    references/
      ...
```

`references/hints.md` is named in the message of analyzer L2DB1005 (`StringHintAnalyzer.GuidePath`); keep that path.

The skill folder is the lowercased package id (`linq2db`). NuGet recommends prefixing every skill folder with it
(`skills/linq2db-<skill-name>/` for any further skill), since skills of all packages share one folder in a
repository. Only the `linq2db` package carries the skill, since the same skill name from two packages is a collision
for `dotnet-package-skills`. Integration packages depend on `linq2db`; the packages that do not (the T4 provider
packages and `linq2db.cli`) are used next to it.

Frontmatter: `name` (equals the folder name), `description` and `license`, all from the specification. There is no
version field: the specification has none at the top level, the package version is already part of the path the skill
is read from, and `dotnet-package-skills` records the version of every skill it copies.

The skill is used from one of two places:

- the restored package, `<global-packages>/linq2db/<version>/skills/linq2db/`;
- a copy in the consuming repository, made by `dotnet-package-skills install` (`.agents/skills/linq2db/` by default,
  `--destination .claude/skills` for Claude Code). The tool reads the project's direct package references; when
  `linq2db` comes through another package, `dotnet-package-skills install --package linq2db@<version>`.

## Rules for skill content

- The skill must work from both places above. Links between skill files are relative and stay
  inside `linq2db/`. Do not link to package-root paths such as `lib/<tfm>/linq2db.xml` or to
  repository paths such as `Source/...`; `SKILL.md` explains once where the package's
  `linq2db.xml` is, and references refer to it by name.
- `SKILL.md` frontmatter: `name` equals the folder name (`linq2db`); `description` says what the
  skill covers and when to use it, on one line, without `: ` or ` #` sequences (they need YAML quoting).
- Write for an agent that has the task in front of it and most of linq2db in its training data. Text
  that a model would write correctly without the skill costs context and adds nothing. The exception is
  the frame of `SKILL.md` (what linq2db is and its architecture), which stays.
  Outside the frame, add a line for an error that agents make without it (an API they do not know, a
  habit from another ORM that is wrong here, a semantic they get wrong), and drop lines that no longer
  prevent one. APIs that postdate model training data are described in the file of their area and listed in
  `references/recent-changes.md`, which is only a map.
- State rules plainly. Do not mark files as required or tell the reader to read everything first:
  agents then load every reference for every task.
- Verify every API name, signature and version against the code before writing it.
- Text written into the user's code (comments, names) must be ordinary code text, never notes
  about the agent that wrote it.
- Keep guidance versioned with the code it describes: a change to a public API or behaviour that
  the skill documents updates the skill in the same PR.
- Do not put maintainer prompts, roadmaps, test prompts or internal notes under `linq2db/`; every
  file there ships to consumers.
- Files are UTF-8 without BOM; line endings follow `.gitattributes`.

## Where new content goes

`SKILL.md` holds the frame (what linq2db is, architecture), a handful of traps, and an Areas list: one line per area
of the library and of its companion packages, with the rule agents most often get wrong there and a link to the
area's reference. Each reference starts with a pointer back to `SKILL.md` and a "You are here if" line, then gives the
rules, one minimal correct example and the common wrong way.

| Area | File |
| --- | --- |
| `DataOptions`, timeouts, logging, retries | `references/configuration.md` |
| Dependency injection and logging (`linq2db.Extensions`) | `references/dependency-injection.md` |
| Providers, driver packages, dialect versions, named configurations | `references/providers.md` |
| Connections and transactions | `references/transactions.md` |
| Mapping: attributes, fluent mapping, conversions, enums, inheritance, query filters | `references/mapping.md` |
| Null comparison (`CompareNulls`) | `references/null-comparison.md` |
| Joins, grouping, CTEs, set operations | `references/queries.md` |
| Associations, eager loading, its strategies and transaction | `references/eager-loading.md` |
| Insert, update, delete, identity, output, optimistic concurrency | `references/writes.md` |
| `Merge`, `Upsert`, `InsertOrUpdate` | `references/merge.md` |
| `BulkCopy` | `references/bulk-copy.md` |
| Raw SQL: `FromSql`, `Query<T>`, `Execute`, procedures | `references/raw-sql.md` |
| .NET members as SQL: `[ExpressionMethod]`, `[Sql.Expression]`, `[Sql.Function]` | `references/sql-extensions.md` |
| Interceptors | `references/interceptors.md` |
| Hints | `references/hints.md` |
| `CreateTable`, temp tables, schema reading | `references/ddl.md` |
| Performance | `references/performance.md` |
| Testing and diagnostics | `references/testing.md` |
| Analyzers | `references/analyzers.md` |
| Code written for linq2db 5 or earlier | `references/migration-v6.md` |
| `linq2db.Compat` | `references/compat.md` |
| `linq2db.EntityFrameworkCore` | `references/efcore.md` |
| `linq2db.Remote.*` | `references/remote.md` |
| `linq2db.FSharp` | `references/fsharp.md` |
| `linq2db.cli`, T4 templates | `references/scaffolding.md` |
| Map to the APIs that postdate model training data | `references/recent-changes.md` |

Companion packages are covered here rather than by skills of their own: only `linq2db` carries a skill (see Layout).
An integration package depends on it, so the skill is restored with it; next to a package that does not (a T4
provider package, `linq2db.cli`) or when only a companion package is a direct reference, install it with
`dotnet-package-skills install --package linq2db@<version>`. A
companion package that needs more than one reference can get its own skill folder (`skills/linq2db-<name>/`) in the
`linq2db` package.

A finding (from blind checks of agents with and without the skill, or from a review) goes into the file of its
area. A trap moves into `SKILL.md` only when it is among the most damaging; an entry leaves the map in
`recent-changes.md` once agents know the API without it.

## Size budget

The skill is loaded into the agent's context: the `description` always, `SKILL.md` when the skill is
activated, a reference when the agent opens it. Budgets, in estimated tokens (UTF-8 bytes with LF line
endings / 3.5, rounded up; an estimate, not the count of a particular tokenizer: it is close to GPT and Qwen
tokenizers, and Claude's tokenizer counts about 1.5 times as many tokens for the same text):

| Part | Budget |
| --- | --- |
| `description` | 500 characters |
| `SKILL.md` | 2,600 tokens and 500 lines |
| each file in `references/` | 1,500 tokens |
| the whole skill | 21,000 tokens |

An agent pays for `SKILL.md` on activation and for the one or two references its task needs, not for the whole
skill: the whole-skill budget bounds the package content, not what a task loads.

`SKILL.md` was raised from 2,000 to 2,200 tokens for the Areas list, which covers every area of linq2db and its
companion packages (a new area adds one line there and a reference), and then to 2,600 for the namespaces block that
a coverage study of agent errors asked for. It stays in context for the whole session, and Claude counts about 1.5
times the estimate, so 2,600 is about 3,900 Claude tokens, under the 5,000 that the specification recommends. The
whole skill was raised from 18,000 to 20,000 tokens for the APIs added in 6.7 and for provider limits that a review
found missing (where `UpdateWithOutput`, `Upsert`, `CreateIfNotExists`, combined commands and native bulk copy do
not apply), and then to 21,000 for the corrections of a later review (provider limits of hints, `MERGE`, DDL and
bulk copy, and statements that were wrong), which left no room under 20,000 for the next one.

A budget is raised in the PR that needs it, with the reason (for example, a measured agent error that the
extra text prevents).

`Tests/Tests.Analyzers/SkillContentTests.cs` checks the budgets, the frontmatter, the single level of `references/`,
that `SKILL.md` links every reference, that relative links resolve inside the skill, the absence of a BOM, and that
only the `linq2db` package packs `skills/`.
