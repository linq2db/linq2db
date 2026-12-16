# Analyzers

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if the build or IDE shows an `L2DB` diagnostic, or
you want the rules to fail a build.

The `linq2db` package brings `linq2db.Analyzers` (needs the .NET 10 SDK compiler). All rules are Info: visible in an
IDE, not in `dotnet build` output.

| Id | Reports | Fix |
|---|---|---|
| L2DB1001 | a legacy `Sql.Ext` window function | rewrites to `Sql.Window` |
| L2DB1002 | `==` / `!=` on a `[Duration]` column against a value its unit cannot represent | none |
| L2DB1003 | a throw-only SQL stub not marked server-side-only | adds the marker |
| L2DB1004 | a server-side-only stub that throws something other than `ServerSideOnlyException` | replaces the exception |
| L2DB1005 | a text hint with a typed equivalent ([hints.md](hints.md)) | rewrites to the typed helper |

- Raise one rule in `.editorconfig`: `dotnet_diagnostic.L2DB1001.severity = warning`; all of them:
  `dotnet_analyzer_diagnostic.category-LinqToDB.severity = warning`.
- Turn them off: `<EnableLinqToDBAnalyzers>false</EnableLinqToDBAnalyzers>` in the project.
