# Mapping .NET members to SQL

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if a query needs a database function linq2db does not
know, a reusable expression, or a computed property that must translate.

- `[ExpressionMethod(nameof(Impl))]` on a method or property: linq2db inlines the expression that `Impl` returns, so
  it composes with the rest of the query. With `IsColumn = true` on a property, every select of the entity loads it;
  add `[NotColumn]` unless the class has `[Table]`, or the property is also a real column that inserts write.
- `[Sql.Function("NAME")]` maps a static method to a SQL function call with the same arguments;
  `[Sql.Expression("{0} || {1}")]` to a SQL template whose `{n}` are the arguments. Both take a first argument with a
  provider name (`ProviderName.PostgreSQL`, ...) to give each database its own form; repeat the attribute per provider.
- `ServerSideOnly = true`: the method is never evaluated on the client; its body throws `ServerSideOnlyException`
  (analyzer L2DB1004). Without it, a call
  whose arguments are all known on the client may be computed there.
- `IsPredicate = true` lets a `bool` expression stand alone in `Where`.
- `[Sql.Extension(typeof(Builder))]` with an `Sql.IExtensionCallBuilder` builds SQL with variable structure.
- Many SQL functions already exist under `Sql.*` (`Sql.DateDiff`, `Sql.Like`, `Sql.Between`, `Sql.Lower`, ...); check
  `linq2db.xml` before writing your own.
- A raw fragment once: `Sql.Expr<T>($"...")`.

```csharp
public static class Db
{
    [Sql.Expression(ProviderName.PostgreSQL, "{0} ILIKE {1}", IsPredicate = true, ServerSideOnly = true)]
    public static bool ILike(string value, string pattern) => throw new ServerSideOnlyException(nameof(ILike));
}

public partial class Person
{
    [ExpressionMethod(nameof(FullNameExpr), IsColumn = true), NotColumn]
    public string FullName { get; set; } = "";

    static Expression<Func<Person, string>> FullNameExpr() => p => p.FirstName + " " + p.LastName;
}
```

Wrong: a C# method without an attribute inside `Where` (throws: no translation), or an `[ExpressionMethod]`
implementation that calls another untranslatable method.
