---
uid: analyzers
title: Analyzers
---

# Analyzers

Roslyn analyzers for code that uses linq2db. They ship in the [`linq2db.Analyzers`](https://www.nuget.org/packages/linq2db.Analyzers) package, which comes in with [`linq2db`](https://www.nuget.org/packages/linq2db): no extra reference is needed. Reference the package directly only to run the rules against an older linq2db.

Since 6.6.0 the package needs Roslyn 5.0 or later (.NET SDK 10.0.100+, Visual Studio 2026); older toolchains skip the rules silently. Generated code is not analyzed.

| Rule | Title | Severity | Since |
|------|-------|----------|-------|
| [L2DB1001](L2DB1001.md) | Use the `Sql.Window` API instead of the legacy `Sql.Ext` window functions | Info | [6.4.0](../release-notes/6.4.0.md) |
| [L2DB1002](L2DB1002.md) | Duration comparison against a value the declared unit cannot represent | Info | [6.5.0](../release-notes/6.5.0.md) |
| [L2DB1003](L2DB1003.md) | Declare a server-side-only stub, or implement it | Info | [6.5.0](../release-notes/6.5.0.md) |
| [L2DB1004](L2DB1004.md) | A server-side-only stub should throw `ServerSideOnlyException` | Info | [6.5.0](../release-notes/6.5.0.md) |
| [L2DB1005](L2DB1005.md) | String hint has a typed equivalent | Info | 6.7.0 |

## Configuration

Every rule is in the `LinqToDB` analyzer category, so one `.editorconfig` line sets the severity of the whole set:

```ini
dotnet_analyzer_diagnostic.category-LinqToDB.severity = warning
```

A single rule is configured by its id:

```ini
dotnet_diagnostic.L2DB1001.severity = none
```

To turn the analyzers off entirely for a project, including when they arrive as a dependency of `linq2db`, set the MSBuild property:

```xml
<PropertyGroup>
	<EnableLinqToDBAnalyzers>false</EnableLinqToDBAnalyzers>
</PropertyGroup>
```

Rule-specific options are described on each rule's page.
