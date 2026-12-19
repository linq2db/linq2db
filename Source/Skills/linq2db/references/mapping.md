# Mapping

Part of the linq2db skill ([SKILL.md](../SKILL.md)). You are here if you map classes to tables: attributes or fluent
mapping, column types, conversions, enums, inheritance, query filters.

- Attributes (`LinqToDB.Mapping`): `[Table("name", Schema = "s")]`, `[Column("name")]`, `[PrimaryKey]` (`Order` for
  composite keys), `[Identity]`, `[NotNull]` / `[Nullable]` or `[Column(CanBeNull = false)]`, `[NotColumn]`,
  `[Column(Length = 100)]`, `[Column(DataType = DataType.NVarChar)]`, `[Column(DbType = "jsonb")]`. With `[Table]`
  only attributed members are columns (trap 1 in SKILL.md); `[Table(IsColumnAttributeRequired = false)]` maps the rest.
- Fluent: `var ms = new MappingSchema(); new FluentMappingBuilder(ms).Entity<T>().HasTableName("t")
  .Property(x => x.Id).IsPrimaryKey().IsIdentity() ... .Build();` then `options.UseMappingSchema(ms)`. Nothing is
  applied until `.Build()`. Build the schema once and reuse it.
- An entity mapped fluently maps all its public properties unless you call `.IsColumnRequired()`; exclude one with
  `.Property(x => x.P).IsNotColumn()`.
- Enums: stored as their underlying number unless members carry `[MapValue("A")]` (then the given values).
- Conversions: `.Property(x => x.Status).HasConversion(v => v.ToString(), s => Enum.Parse<Status>(s))`,
  `[ValueConverter(ConverterType = typeof(MyConverter))]`, or for a type everywhere `ms.SetScalarType(typeof(Money))`,
  `ms.SetConverter<Money, DataParameter>(m => new DataParameter { DataType = DataType.Decimal, Value = m.Amount })`
  (writes and parameters look this one up, not `<Money, decimal>`) and `ms.SetConverter<decimal, Money>(...)` for reads.
- Inheritance in one table: `[InheritanceMapping(Code = "C", Type = typeof(Car))]` on the base class and
  `[Column(IsDiscriminator = true)]` on the discriminator; `db.GetTable<Car>()` filters by it.
- Query filters: `.Entity<T>().HasQueryFilter(x => !x.IsDeleted)` (6.4 adds named filters, [recent-changes.md](recent-changes.md));
  `query.IgnoreFilters()` turns them off for a query.
- Associations: [eager-loading.md](eager-loading.md).

```csharp
var ms = new MappingSchema();
new FluentMappingBuilder(ms)
    .Entity<Product>().HasTableName("products")
        .Property(p => p.Id).IsPrimaryKey().IsIdentity()
        .Property(p => p.Name).HasLength(200).IsNullable(false)
        .Property(p => p.Cache).IsNotColumn()
    .Build();

var options = new DataOptions().UsePostgreSQL(cs).UseMappingSchema(ms);
```

Wrong: a fluent chain without `.Build()`, or a new `MappingSchema` and builder per context.
