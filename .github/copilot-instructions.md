# GitHub Copilot Instructions

This file is **self-contained on purpose.** The full contributor ruleset lives in `.claude/AGENTS.md`, inside the [linq2db/agents](https://github.com/linq2db/agents) submodule — which is *not* checked out for GitHub-side review, so anything a reviewer must honour is stated here rather than linked. A local agent (Copilot in an IDE, with the submodule populated) should also read `.claude/AGENTS.md` for the complete rules.

## Repository invariants worth flagging in review

- **Generated files are never hand-edited:** `Source/**/CompatibilitySuppressions.xml` (ApiCompat baselines) and `linq2db.baselines` test baselines are tool output. A hand-written change to them is a finding.
- **New or changed public API** needs XML doc comments on the new public types/members (`TreatWarningsAsErrors` is on, so a dangling `<see cref="…"/>` is a build error, not doc rot). A missing `PublicAPI.Unshipped.txt` entry is **not** a finding — that drift is reconciled at release time.
- **Never interpolate a value into a SQL string.** linq2db generates SQL: a concatenated value is SQL injection by construction. Values go through a parameter or a `Sql.*` / AST builder.
- **A new fixed exception message text is a `const string` in `LinqToDB.Internal.Common.ErrorHelper`** (the provider's nested class, such as `ErrorHelper.Oracle`, for provider-specific texts), used by both the throw sites and the tests that pin it. A new inline message literal in a `throw`, or a `private const` holding one, is a finding.
- **Tabs for C#/VB; spaces for F#, YAML, shell, markdown.** Target frameworks include `net462` and `netstandard2.0`, so a BCL API newer than .NET Standard 2.0 needs a polyfill rather than an unguarded call.
- **Modern runtimes load the `netstandard2.0` build too**: an app gets it through a netstandard2.0 library, or because its runtime's TFM was dropped. A new `#if NETx_0_OR_GREATER` / `SUPPORTS_*` / `ADO_*` gate may withhold an opt-in feature (`DateOnly`, `DistinctBy`, …). It must not withhold recognition of a shape that net462-compilable source produces on a modern compiler or BCL, such as C# 14's span-based `array.Contains` (#6067), an overload re-binding, or a driver returning a modern type for a classic column. The same goes for a provider-discovery path (assembly names, probe lists). Those need name-based or `Type.GetType` detection instead.
- **Don't propose reformatting, renaming, or cleanup of lines the PR doesn't already touch** — the column-aligned formatting in this codebase is deliberate (see below).

## Pull request description

- **Only for an author without write access** (CONTRIBUTING.md › *Pull requests from outside contributors*): the description needs `Reproduction`, `Root cause`, `Why here`, `Tests`, `Provider impact`, `Verification` and `AI assistance`, and has to show understanding of the problem and that the author checked the change. Flag a missing or empty section, a root cause that only restates the symptom or the change, and a verification section with no concrete runs. Don't apply this to maintainers' pull requests.

## Pull request review — formatting

When performing a code review, **ignore minor or intentional formatting differences**, including:
- column-aligned code (table-like alignment),
- extra spaces inside qualified type names,
- minor spacing inconsistencies that do not affect readability,
- harmless whitespace or padding used for visual alignment.

When performing a code review, **comment on formatting only when it is clearly problematic**, such as:
- 3 or more consecutive blank lines,
- blank lines that contain only spaces or tabs,
- trailing whitespace repeated across multiple lines,
- indentation that is clearly broken (e.g., half-indented blocks or accidental deep indentation),
- mixed tabs and spaces *when it creates visibly misaligned code*.

## Using directives

- `using System;` is always the first using directive in every `.cs` file, even when that file's code doesn't reference any `System` type. This is an intentional, deliberate repo convention, not dead code — do not flag it for removal or suggest removing it as an "unused using" cleanup.

## Indentation

- Respect the repository's `.editorconfig` for indentation rules.

## Testing

- Use Shouldly for value assertions in tests instead of NUnit Assert.
- **Exception assertions use NUnit's constraint form:** `Assert.That(() => …, Throws.TypeOf<T>())` for an exact type, `Throws.InstanceOf<T>()` when subclasses are allowed, and `await Assert.ThatAsync(…)` in async code, with one `.With.Message…` / `.With.Property(…)` chain if needed. Use fully qualified `Shouldly.Should.Throw<T>` only when the exception object is needed afterwards, followed by `ShouldBeOfType<T>()` when the type must be exact. Never use Shouldly's `ThrowAsync` for a cancellation test: for a cancelled task it returns a new `TaskCanceledException` in place of the original `OperationCanceledException`. `Assert.Throws` / `ThrowsAsync` / `Catch` / `CatchAsync` / `DoesNotThrow*` and Shouldly's `NotThrow*` are banned (RS0030); for "does not throw", call the code directly.
- **New test code puts one call per line in a method chain**, for LINQ queries and assertion chains alike. A single call followed by an assertion (`query.ToList().ShouldBeEmpty();`) is a chain too. Prefer the query in a variable, asserted separately. Existing tests the PR does not rewrite are left as they are.
- **A test's own `UseTracing` callback calls `DataConnection.DefaultOnTraceConnection(info);` first.** The callback replaces the harness's default trace handler, which records the SQL baselines and the SQL in the test log; without the forward, the test writes no baseline and a CI failure shows no SQL.
- **A narrowed provider set is a claim.** `[DataSources]` runs every configured provider. An exclusion in `[DataSources(...)]`, or an `[IncludeDataSources(...)]` that is not a single-provider translator test, needs a `//` line above the test naming why each provider is in or out: a measured failure, or the provider-specific mechanism the test exists for. A test of a provider-independent fix (shared optimizer, evaluator or builder code) with a narrowed set and no stated reason is a finding: widen it to `[DataSources]` and let a real failure justify each exclusion. This holds in particular when a reviewer proposed the test as `[DataSources]` and the committed version narrows it.

## Agent skill consistency

`Source/Skills/linq2db/` is an Agent Skill that ships in the `linq2db` package (`SKILL.md` plus references in `references/`). When reviewing a pull request, flag as a comment, unless the PR already updates the skill:

- a public API, option, default or behaviour that the skill names is renamed, removed or changed;
- a new public API that replaces a common pattern (query, DML, mapping, configuration) has no entry in `Source/Skills/linq2db/references/recent-changes.md`.
