# linq2db.Analyzers

Roslyn analyzers and code fixes for [linq2db](https://github.com/linq2db/linq2db) users: they flag legacy
API usage and offer automatic migrations to the current API, and they report mistakes the compiler cannot
see — a query that is valid C# but cannot mean what it says. The package ships no runtime assembly.

You normally don't reference this package: `linq2db` depends on it, so the rules arrive with the library —
including in a project that references only a satellite package (`linq2db.Tools`, `linq2db.Remote.*`,
`linq2db.EntityFrameworkCore`). They require Roslyn 5.0 or later (.NET SDK 10.0.100+, Visual Studio 2026)
and are silently skipped on older toolchains.

Reference it directly only to run the rules against an **older** linq2db — e.g. to size a migration before
upgrading. The L2DB1001 code fix needs linq2db 6.4.0 or later, where the `Sql.Window` functions became
public; on an older version the rule only reports. The package carries no `linq2db` dependency, so any
combination restores:

```xml
<PackageReference Include="linq2db"           Version="6.3.0" />
<PackageReference Include="linq2db.Analyzers" Version="6.4.0" PrivateAssets="all" />
```

A rule withholds itself when the API it depends on is absent from the compilation, so an analyzer newer
than the runtime it runs against degrades to silence rather than to a broken fix.

## Diagnostics

| Id | Severity | Description |
|----|----------|-------------|
| [L2DB1001](https://linq2db.github.io/documentation/analyzers/L2DB1001.html) | Info | Legacy `Sql.Ext` analytic / window-function API is superseded by `Sql.Window`. A code fix migrates convertible chains. |
| [L2DB1002](https://linq2db.github.io/documentation/analyzers/L2DB1002.html) | Info | An `==` / `!=` against a `[Duration]` column compares a duration the declared unit cannot represent, so the comparison is degenerate — it can never match, or always does. Reported only; no code fix. |
| [L2DB1003](https://linq2db.github.io/documentation/analyzers/L2DB1003.html) | Info | A throw-only stub that nothing declares server-side-only. A code fix adds the marker. |
| [L2DB1004](https://linq2db.github.io/documentation/analyzers/L2DB1004.html) | Info | A server-side-only stub throwing something other than `ServerSideOnlyException`. A code fix replaces it. |
| [L2DB1005](https://linq2db.github.io/documentation/analyzers/L2DB1005.html) | Info | A hint passed as text (`TableHint("NOLOCK")`, `With`, `TablesInScopeHint`, `QueryHint`) has a typed provider helper that emits the same SQL (`AsSqlServer().WithNoLock()`). A code fix rewrites the call; when the call binds a generic overload it offers one rewrite per provider, each restricting the hint to that provider. |

### L2DB1001 — migrate `Sql.Ext` window functions to `Sql.Window`

```csharp
// before
var r = Sql.Ext.RowNumber().Over().PartitionBy(x.Category).OrderBy(x.Date).ToValue();

// after (code fix)
var r = Sql.Window.RowNumber(f => f.PartitionBy(x.Category).OrderBy(x.Date));
```

The `Sql.Ext` window API still works but will be removed in a future major release. The code fix keeps your
argument expressions and comments, but not the line breaks between the chain's calls. Chains that have no
direct `Sql.Window` equivalent (e.g. `ListAgg`) are reported but left for you to migrate manually. An
aggregate without `.Over()` is not a window function and is not reported.

The code fix withholds itself when the `Sql.Window` return type differs from the legacy `ToValue<TR>()`
slot (e.g. a `double` slot vs `Sql.Window`'s `double?`), so it never turns compiling code into a type
error. To apply it anyway and resolve the type change yourself, opt in (see below).

### L2DB1002 — duration comparison against a value the declared unit cannot represent

```csharp
[Column, Duration(DurationUnit.Second)] public TimeSpan InSeconds { get; set; }

// L2DB1002: InSeconds stores whole seconds, so this can never match
q.Where(r => r.InSeconds == TimeSpan.FromSeconds(1.5));

// L2DB1002: the same comparison negated always matches, which is no more useful
q.Where(r => r.InSeconds != TimeSpan.FromSeconds(1.5));
```

A column declared with `[Duration(DurationUnit.Second)]` holds a whole number of seconds, so asking whether
it equals one and a half of them asks for a value it cannot hold. The query is translated correctly — the
comparison becomes a range whose ends cross over, which is what equality means for an unrepresentable value —
and it returns nothing, with nothing in the log to say why. `!=` is reported for the same reason with the
outcome reversed: it excludes nothing, so it matches every row (every row that has a value, on a nullable
column). The rule reports the cases that are decidable without running the query: where the compared
duration is a constant, or reaches the comparison through a local, a loop over constants, or a LINQ
variable ranging over them.

Ordering operators are not reported. `> 1.5s` is exactly `> 1s` for a column of whole seconds, which is
already the right question.

There is no code fix: the intended value cannot be inferred — 1 second, 2 seconds, or a different column
unit are all plausible — so the rule reports and leaves the choice to you.

Only a unit declared through the **attribute** is visible to an analyzer. One configured through
`HasDuration` or a mapping schema is not, and is not diagnosed.

### L2DB1003 / L2DB1004 — keep a server-side-only member's declaration and implementation in step

These rules accept four declarations of a member that only makes sense on the server: `[ServerSideOnly]`,
`ServerSideOnly = true` on an `Sql.*` attribute (every `Sql.Extension` constructor sets it, so a bare
`[Sql.Extension("…")]` already counts), an `Sql.TableFunction`-derived attribute, or `[ExpressionMethod]`. Its
body is then a stub that throws. These two rules check the halves agree.

```csharp
// L2DB1003 - a stub with nothing declaring it server-side only
[Sql.Function("MY_FUNC")]
public static int MyFunc(int x) => throw new ServerSideOnlyException(nameof(MyFunc));
// code fix: [Sql.Function("MY_FUNC", ServerSideOnly = true)]

// L2DB1004 - declared, but the stub throws the wrong thing
[ServerSideOnly]
public static int Other(int x) => throw new NotImplementedException();
// code fix: throw new ServerSideOnlyException(nameof(Other));
```

`ServerSideOnlyException` names the API that was called on the client; `NotImplementedException` tells the
caller nothing about why the call could not run.

L2DB1003's other remedy — give the member a real implementation — is never applied automatically, since
synthesising a body is not a mechanical rewrite. Where the member carries no marker-capable attribute at all,
the rule only treats it as a stub when it throws `ServerSideOnlyException`, so ordinary
`throw new NotImplementedException()` placeholders are left alone.

On a member carrying several configuration-scoped `Sql.*` attributes, the code fix sets `ServerSideOnly = true`
on one of them, which is enough to satisfy the rule — but the runtime resolves the attribute per
configuration, so add it to the rest by hand if the member should be server-side-only on every provider.

### L2DB1005 — a string hint that has a typed equivalent

```csharp
// L2DB1005: Hint 'NOLOCK' has a typed equivalent: AsSqlServer().WithNoLock() for SQL Server,
//           AsSqlCe().WithNoLock() for SQL Server CE.
var q1 = db.Person.TableHint("NOLOCK");

// code fix (SQL Server)
var q1 = db.Person.AsSqlServer().WithNoLock();

// L2DB1005: Hint 'RECOMPILE' has a typed equivalent: OptionRecompile().
var q2 = db.Person.Where(p => p.Id > 0).AsSqlServer().QueryHint("RECOMPILE");

// code fix
var q2 = db.Person.Where(p => p.Id > 0).AsSqlServer().OptionRecompile();
```

The generic text overloads on `LinqExtensions` emit their text on every provider that writes that kind of hint (a
table hint: SQL Server, SQL Server CE, Oracle, MySQL, SQLite and ClickHouse); a typed helper is checked by the
compiler and emits only on its own provider. The rule reports a constant hint text
(case and surrounding blanks ignored) that a provider's typed helper emits as is, for `TableHint`, `With`,
`TablesInScopeHint` and `QueryHint`. Hints that take a value, an index name or a table id, and text no typed
helper produces, are not reported. Neither are join hints (`JoinHint("LOOP")`, which SQL Server's `JoinLoopHint()`
and ClickHouse's join helpers would replace), sub-query hints (`SubQueryHint("FOR UPDATE")`, MySQL's and Oracle's
`ForUpdateHint()`), and the PostgreSQL and YDB hints: the rule covers `TableHint`, `With`, `TablesInScopeHint` and
`QueryHint` only.

When the call binds a provider's own string overload (`AsSqlServer().TableHint("NOLOCK")`) the rewrite is exact.
When it binds a generic overload — including `AsSqlServer().With("NOLOCK")`, since only the generic `With`
exists — it also restricts the hint to the provider you pick, which is what you want when the query only ever
runs there, and a change of behaviour if the same query also runs on another database that accepted the text.
Each fix title says which provider it restricts the hint to. Such a rewrite also changes the call's type to the provider's query or table type. A text hint chained after it, directly or through a `var` local that keeps the new type, then binds the provider's own overload and is restricted to that provider too (`.TableHint("NOLOCK").TableHint("INDEX(IX_1)")` becomes `.AsSqlServer().WithNoLock().TableHint("INDEX(IX_1)")`); the title says so. The new type converts to the old one, so for the compiler it only matters where the expression's own type is captured: a `var` local, `is var x` or `is { } x`, a branch of `?:` or `??`, a switch expression arm, an element of `new[]`, a tuple or an anonymous object, a query's `select` or `let`, the result of a lambda whose return type is inferred (also an async lambda's `Task<T>`), and an argument or extension-method receiver bound to a parameter typed as a bare type parameter (`Wrap<T>(this T value)`, also an extension block's `extension<T>(T value)`). A parameter built on the type parameter, such as `Join`'s `IEnumerable<TInner>`, infers the element type, which does not change. When the call's chain initializes a `var` local that is assigned again later, passed with `ref`, `out` or `in`, aliased (`ref`, `__makeref`, `&`), or used in one of those positions, the local is given the original type (nullable where nullable annotations are on, as the `var` local was; text hints called on it later stay unrestricted); when the chain itself sits in such a position, or the local's type is anonymous, the rewrite is not offered. For a table hint most of these uses hold the rewrite back altogether, see below. The check reads the code around the call and the symbols it binds to, without compiling the rewritten code: it can hold back a rewrite that would have compiled, and a position outside this list is not checked. At run time the provider's table type cannot be renamed ([linq2db#5815](https://github.com/linq2db/linq2db/issues/5815)), so a restricting table rewrite is offered only where every use of the hinted table is one the fix knows cannot rename it: an operator of `System.Linq.Enumerable` or `Queryable` or a linq2db method whose result is checked the same way where it can be the same object (`Enumerable.Concat`, `AsQueryable()`) and ends where it cannot (`ToList()`, `Count()`, `First()`, and a `Queryable` operator such as `Where`, which builds a new query that may then go anywhere), a method of an interface, `object` or linq2db called on it, a linq2db property of a value type or `string` read on it (`ToSqlQuery().Sql`), `foreach`, a discard (`_ = ...`), `?.`, and a local or parameter whose every read in its method is such a use. A read that runs before the hint does not count (outside loops, lambdas, local functions, queries, `when` clauses, exception filters and members with `goto`), so `t = t.TableName(name).TableHint("NOLOCK")` keeps the rewrite. Any other use holds it back: `TableID`, `TableName`, `SchemaName`, `DatabaseName`, `ServerName`, `TableOptions` or `IsTemporary`, code outside linq2db, `Enumerable` and `Queryable` (also a lambda, an extension block's member or `AsParallel()`), a return of the table itself, a field, an array, a tuple, `?:`, a pattern, a `ref`, `__makeref` or `&` of a variable holding it (also in parentheses or after `!`), a primary constructor's parameter, under any type: a table passed on as `IQueryable<T>` or `object` can be cast back. Most table and tables-in-scope helpers are translated on their own provider only inside an expression tree ([linq2db#6761](https://github.com/linq2db/linq2db/issues/6761)): in a compiled query or a correlated subquery they throw on another provider, where the text is translated, so inside a lambda converted to an expression tree no rewrite to such a helper is offered. Fix All rewrites the hints of a document together: a chain such as `.TableHint("NOLOCK").TableHint("READPAST")` gets one `AsSqlServer()`. Typed helpers that emit their hint only from some
server version on (`WithForceScan`, `WithSnapshot`, `OptionNoPerformanceSpool` and a few other SQL Server ones)
are not offered: on an older server the rewrite would drop a hint the string still emits. A tables-in-scope or query hint on a
table goes through `AsQueryable()` first, since `AsSqlServer()` on a table yields the table form. No fix is offered
when the hint's argument list, or in the static form (`LinqExtensions.TableHint(t, "NOLOCK")`) the qualifier in
front of the hint's name, holds a preprocessor directive (`#if`): the rewrite would drop the branches not compiled now.
A new `using` joins the file's usings, or those of the enclosing namespace where the file keeps them inside namespaces
(unless a namespace or type of the same name, such as `App.LinqToDB`, hides it there).

Against linq2db 6.7 or later, the first version that ships it, the message ends with the path of the hints guide inside the `linq2db` package (`skills/linq2db/references/hints.md`); against an older linq2db it does not cite the guide. To have that guide in the repository for an agent, copy the package's skills into `.agents/skills/` with NuGet's `dotnet-package-skills install` (guide: `.agents/skills/linq2db/references/hints.md`).

## Configuration

Adjust severity in `.editorconfig`:

```ini
dotnet_diagnostic.L2DB1001.severity = warning
```

Every rule in this package is in the `LinqToDB` analyzer category, so one line sets them all:

```ini
dotnet_analyzer_diagnostic.category-LinqToDB.severity = warning
```

Apply the L2DB1001 fix even when the `Sql.Window` return type diverges from the legacy slot (default
`false`; when enabled you resolve any resulting type change, e.g. widening `int` to `long`, by hand):

```ini
linq2db.L2DB1001.apply_fix_on_return_type_mismatch = true
```

Both exception-type lists below are **additive** to their defaults and match type names **exactly**, not by
subclass. Add exception types your own stubs throw, so L2DB1004 accepts them:

```ini
linq2db.L2DB1004.allowed_exception_types = MyCompany.ServerSideException, MyCompany.SqlOnlyException
```

Add exception types that mark an *unattributed* stub as server-side-only, widening what L2DB1003 reports
(the default is `LinqToDB.ServerSideOnlyException` alone, which keeps ordinary `NotImplementedException`
placeholders out of the results):

```ini
linq2db.L2DB1003.unmarked_stub_exception_types = MyCompany.ServerSideException
```

Disable every rule of this package for a project — including when it arrives as a dependency of
`linq2db` rather than as a direct reference:

```xml
<PropertyGroup>
	<EnableLinqToDBAnalyzers>false</EnableLinqToDBAnalyzers>
</PropertyGroup>
```
