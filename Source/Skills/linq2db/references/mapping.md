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
- An entity mapped fluently maps every public scalar member unless you call `.IsColumnRequired()`; exclude one with
  `.Property(x => x.P).IsNotColumn()`.
- Enums: stored as their underlying number unless members carry `[MapValue("A")]` (then the given values).
- Conversions: `.Property(x => x.Status).HasConversion(v => v.ToString(), s => Enum.Parse<Status>(s))`,
  `[ValueConverter(ConverterType = typeof(MyConverter))]` (a class deriving from
  `ValueConverter<TModel, TProvider>(toProvider, fromProvider, handlesNulls)`; the last argument is required, and `false`
  keeps `null` out of your lambdas), or for a type everywhere `ms.SetScalarType(typeof(Money))`,
  `ms.SetConverter<Money, DataParameter>(m => new DataParameter { DataType = DataType.Decimal, Value = m.Amount })`
  (writes and parameters look this one up, not `<Money, decimal>`) and `ms.SetConverter<decimal, Money>(...)` for reads.
  Register converters on a `MappingSchema` you build before the options (`UseMappingSchema(ms)`), never on
  `db.MappingSchema`: it can be the provider's shared schema, so the converter silently reaches every other context of
  that provider, or `SetConverter` throws "MappingSchema ... is locked".
- Inheritance in one table: `[InheritanceMapping(Code = "C", Type = typeof(Car))]` on the base class and
  `[Column(IsDiscriminator = true)]` on the discriminator; `db.GetTable<Car>()` filters by it.
- Query filters: `.Entity<T>().HasQueryFilter(x => !x.IsDeleted)` (6.4 adds named filters:
  `HasQueryFilter("SoftDelete", o => !o.IsDeleted)`); `query.IgnoreFilters()` turns them off for a query,
  `IgnoreFilters(["SoftDelete"])` drops one by key (6.4).
- 6.5 `[Duration(DurationUnit.Second)]` on a numeric `TimeSpan` column makes `TimeSpan` comparisons and arithmetic
  translate; `date + duration` throws on SAP HANA, DB2, Informix and native Access.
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

```csharp
sealed class TagsConverter : ValueConverter<List<string>, string>
{
    public TagsConverter()
        : base(
            v => string.Join(',', v),
            s => s.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(),
            handlesNulls: false)
    {
    }
}

[Column(DataType = DataType.NVarChar), ValueConverter(ConverterType = typeof(TagsConverter))]
public List<string> Tags { get; set; } = [];
```

Wrong: a fluent chain without `.Build()`, a new `MappingSchema` and builder per context, or
`db.MappingSchema.SetConverter(...)`.
