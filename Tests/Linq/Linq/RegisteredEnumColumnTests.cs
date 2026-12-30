using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	// A column declared as an enum that maps onto another enum: SetDefaultFromEnumType(typeof(ApiKind), typeof(DbKind)).
	[TestFixture]
	public class RegisteredEnumColumnTests : TestBase
	{
		public enum DbKind
		{
			[MapValue("M")] Male,
			[MapValue("F")] Female,
		}

		public enum ApiKind
		{
			Male,
			Female,
		}

		public enum DbLevel
		{
			[MapValue(10)] Low,
			[MapValue(20)] High,
		}

		public enum ApiLevel
		{
			Low,
			High,
		}

		// Maps onto DbKind through its own MapValues, in another order and without a registration.
		public enum SwappedKind
		{
			[MapValue(DbKind.Female)] Girl,
			[MapValue(DbKind.Male)]   Boy,
		}

		// Stored by name through a schema default.
		public enum DbColor
		{
			Red,
			Green,
		}

		public enum ApiColor
		{
			Red,
			Green,
		}

		// No MapValues anywhere: stored as numbers.
		public enum DbNumber
		{
			One = 1,
			Two = 2,
		}

		public enum ApiNumber
		{
			One = 1,
			Two = 2,
		}

		[Table("RegisteredEnumColumn")]
		sealed class ApiRow
		{
			[PrimaryKey] public int      Id           { get; set; }
			[Column]     public ApiKind  Kind         { get; set; }
			[Column]     public ApiKind? OptionalKind { get; set; }
		}

		[Table("RegisteredEnumColumn")]
		sealed class DbRow
		{
			[PrimaryKey] public int     Id           { get; set; }
			[Column]     public DbKind  Kind         { get; set; }
			[Column]     public DbKind? OptionalKind { get; set; }
		}

		// Reads the stored codes.
		[Table("RegisteredEnumColumn")]
		sealed class TextRow
		{
			[PrimaryKey]                                                          public int     Id           { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)] public string  Kind         { get; set; } = null!;
			[Column(DataType = DataType.VarChar, Length = 20)]                    public string? OptionalKind { get; set; }
		}

		[Table("RegisteredEnumMix")]
		sealed class MixRow
		{
			[PrimaryKey] public int         Id      { get; set; }
			[Column]     public ApiLevel    Level   { get; set; }
			[Column]     public SwappedKind Swapped { get; set; }
			[Column]     public ApiColor    Color   { get; set; }
			[Column]     public ApiNumber   Number  { get; set; }
		}

		[Table("RegisteredEnumMix")]
		sealed class MixTextRow
		{
			[PrimaryKey]                                                          public int    Id      { get; set; }
			[Column]                                                              public int    Level   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)] public string Swapped { get; set; } = null!;
			[Column(DataType = DataType.NVarChar, CanBeNull = false)]             public string Color   { get; set; } = null!;
			[Column]                                                              public int    Number  { get; set; }
		}

		static MappingSchema CreateSchema()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiKind),   typeof(DbKind));
			ms.SetDefaultFromEnumType(typeof(ApiLevel),  typeof(DbLevel));
			ms.SetDefaultFromEnumType(typeof(ApiColor),  typeof(DbColor));
			ms.SetDefaultFromEnumType(typeof(DbColor),   typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiNumber), typeof(DbNumber));

			return ms;
		}

		static string StoredCodes(IDataContext db)
		{
			var rows = db.GetTable<TextRow>()
				.OrderBy(r => r.Id)
				.ToArray();

			return string.Join(";", rows.Select(r => $"{r.Id}:{r.Kind.Trim()},{r.OptionalKind?.Trim() ?? "null"}"));
		}

		static ApiRow[] CreateRows()
		{
			return
			[
				new ApiRow { Id = 1, Kind = ApiKind.Male,   OptionalKind = ApiKind.Female },
				new ApiRow { Id = 2, Kind = ApiKind.Female, OptionalKind = null },
			];
		}

		static TextRow[] CreateTextRows()
		{
			return
			[
				new TextRow { Id = 1, Kind = "M", OptionalKind = "F" },
				new TextRow { Id = 2, Kind = "F", OptionalKind = null },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void CreatedTableRoundTrips([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var tb = db.CreateLocalTable(CreateRows());

			StoredCodes(db)
				.ShouldBe("1:M,F;2:F,null");

			var rows = tb
				.OrderBy(r => r.Id)
				.ToArray();

			var read = string.Join(";", rows.Select(r => $"{r.Id}:{r.Kind},{r.OptionalKind?.ToString() ?? "null"}"));

			read.ShouldBe("1:Male,Female;2:Female,null");
		}

		// No column attributes: the type of a column comes from the member alone.
		[Table("RegisteredEnumColumn", IsColumnAttributeRequired = false)]
		sealed class PlainRow
		{
			[PrimaryKey]
			public int      Id           { get; set; }
			public ApiKind  Kind         { get; set; }
			public ApiKind? OptionalKind { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void ColumnWithoutAttributesRoundTrips([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var tb = db.CreateLocalTable<PlainRow>();

			var api      = ApiKind.Female;
			var optional = (ApiKind?)ApiKind.Male;

			db.Insert(new PlainRow { Id = 1, Kind = api, OptionalKind = optional });
			tb.Insert(() => new PlainRow { Id = 2, Kind = api, OptionalKind = null });

			StoredCodes(db)
				.ShouldBe("1:F,M;2:F,null");

			var rows = tb
				.Where(r => r.Kind == api)
				.OrderBy(r => r.Id)
				.ToArray();
			var read = string.Join(";", rows.Select(r => $"{r.Id}:{r.Kind},{r.OptionalKind?.ToString() ?? "null"}"));

			read.ShouldBe("1:Female,Male;2:Female,null");
		}

		sealed class ConvertedRow
		{
			[PrimaryKey]
			public int      Id           { get; set; }
			public ApiKind  Kind         { get; set; }
			public ApiKind? OptionalKind { get; set; }
		}

		[Table("ConvertedRow", IsColumnAttributeRequired = false)]
		sealed class ConvertedNumberRow
		{
			public int Id   { get; set; }
			public int Kind { get; set; }
		}

		// A value converter decides how its column is stored, whatever the enum is registered onto.
		[Test]
		public void ValueConverterWinsOverTheRegistration([DataSources] string context)
		{
			var ms = CreateSchema();

			new FluentMappingBuilder(ms)
				.Entity<ConvertedRow>()
				.Property(r => r.Kind)
				.HasConversion(k => (int)k + 100, v => (ApiKind)(v - 100))
				.Property(r => r.OptionalKind)
				.HasConversion(k => (int)k! + 100, v => (ApiKind?)(v - 100))
				.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<ConvertedRow>();

			var api = ApiKind.Female;

			db.Insert(new ConvertedRow { Id = 1, Kind = api, OptionalKind = api });

			db.GetTable<ConvertedNumberRow>()
				.Single()
				.Kind
				.ShouldBe(101);

			tb
				.Where(r => r.Kind == api)
				.Single()
				.Kind
				.ShouldBe(ApiKind.Female);

			tb
				.Where(r => r.OptionalKind.GetValueOrDefault() == api)
				.Count()
				.ShouldBe(1);
		}

		// The nullable enum is stored the way the enum is, also when it is registered too.
		[Test]
		public void NullableFollowsTheEnum([DataSources] string context, [Values] bool registered)
		{
			var ms = CreateSchema();

			if (registered)
				ms.SetDefaultFromEnumType(typeof(ApiKind?), typeof(DbKind?));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<ApiRow>();

			var api      = ApiKind.Female;
			var optional = (ApiKind?)ApiKind.Female;

			db.Insert(new ApiRow { Id = 1, Kind = ApiKind.Male, OptionalKind = optional });
			tb.Insert(() => new ApiRow { Id = 2, Kind = optional!.Value, OptionalKind = api });

			StoredCodes(db)
				.ShouldBe("1:M,F;2:F,F");

			var rows = tb
				.OrderBy(r => r.Id)
				.Select(r => new { Kind = (ApiKind?)r.Kind, OptionalKind = r.OptionalKind!.Value })
				.ToArray();

			string
				.Join(";", rows.Select(r => $"{r.Kind},{r.OptionalKind}"))
				.ShouldBe("Male,Female;Female,Female");

			tb
				.Count(r => r.OptionalKind == api && r.Kind == optional)
				.ShouldBe(1);
		}

		public enum WriteShape
		{
			SetVariable,
			SetValue,
			SetLiteral,
			SetNull,
			UpdateNew,
			UpdateEntity,
			InsertEntity,
			InsertNew,
			InsertValue,
			InsertSelect,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void WriteStoresTheCode([DataSources] string context, [Values] WriteShape shape)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			var tb = db.GetTable<ApiRow>();

			db.GetTable<TextRow>()
				.Insert(() => new TextRow { Id = 1, Kind = "M", OptionalKind = "M" });

			var api      = ApiKind.Female;
			var optional = (ApiKind?)ApiKind.Female;
			var none     = (ApiKind?)null;
			var first    = tb.Where(r => r.Id == 1);

			var expected = "1:F,F";

			switch (shape)
			{
				case WriteShape.SetVariable:
					first
						.Set(r => r.Kind,         r => api)
						.Set(r => r.OptionalKind, r => optional)
						.Update();
					break;
				case WriteShape.SetValue:
					first
						.Set(r => r.Kind,         api)
						.Set(r => r.OptionalKind, optional)
						.Update();
					break;
				case WriteShape.SetLiteral:
					first
						.Set(r => r.Kind,         r => ApiKind.Female)
						.Set(r => r.OptionalKind, r => ApiKind.Female)
						.Update();
					break;
				case WriteShape.SetNull:
					expected = "1:M,null";
					first
						.Set(r => r.OptionalKind, r => none)
						.Update();
					break;
				case WriteShape.UpdateNew:
					first.Update(r => new ApiRow { Kind = api, OptionalKind = optional });
					break;
				case WriteShape.UpdateEntity:
					db.Update(new ApiRow { Id = 1, Kind = api, OptionalKind = optional });
					break;
				case WriteShape.InsertEntity:
					expected = "1:M,M;2:F,F";
					db.Insert(new ApiRow { Id = 2, Kind = api, OptionalKind = optional });
					break;
				case WriteShape.InsertNew:
					expected = "1:M,M;2:F,null";
					tb.Insert(() => new ApiRow { Id = 2, Kind = api, OptionalKind = none });
					break;
				case WriteShape.InsertValue:
					expected = "1:M,M;2:F,F";
					tb
						.Value(r => r.Id,           2)
						.Value(r => r.Kind,         api)
						.Value(r => r.OptionalKind, () => optional)
						.Insert();
					break;
				case WriteShape.InsertSelect:
					expected = "1:M,M;2:F,M";
					first.Insert(tb, r => new ApiRow { Id = 2, Kind = api, OptionalKind = r.Kind });
					break;
			}

			StoredCodes(db)
				.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void InsertOrUpdateStoresTheCode([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			var tb = db.GetTable<ApiRow>();

			var api = ApiKind.Male;

			db.InsertOrReplace(new ApiRow { Id = 1, Kind = ApiKind.Female, OptionalKind = ApiKind.Male });
			tb.InsertOrUpdate(() => new ApiRow { Id = 1, Kind = api }, r => new ApiRow { Kind = api });
			tb.InsertOrUpdate(() => new ApiRow { Id = 2, Kind = api }, r => new ApiRow { Kind = api });

			StoredCodes(db)
				.ShouldBe("1:M,M;2:M,null");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void MergeStoresTheCode([MergeDataContextSource] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			var tb = db.GetTable<ApiRow>();

			db.GetTable<TextRow>()
				.Insert(() => new TextRow { Id = 1, Kind = "F", OptionalKind = "M" });

			tb
				.Merge()
				.Using(CreateRows())
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.Merge();

			StoredCodes(db)
				.ShouldBe("1:M,F;2:F,null");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void BulkCopyStoresTheCode([DataSources(false)] string context, [Values] BulkCopyType type)
		{
			using var db = GetDataConnection(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			db.BulkCopy(new BulkCopyOptions { BulkCopyType = type }, CreateRows());

			StoredCodes(db)
				.ShouldBe("1:M,F;2:F,null");
		}

		public enum FilterShape
		{
			Equal,
			NotEqual,
			EqualLiteral,
			EqualsMethod,
			OptionalEqual,
			OptionalEqualLiteral,
			OptionalEqualNull,
			Contains,
			OptionalContains,
			Compiled,
		}

		static readonly Func<IDataContext, ApiKind, IEnumerable<int>> _compiled = CompiledQuery.Compile(
			(IDataContext db, ApiKind kind) => db.GetTable<ApiRow>()
				.Where(r => r.Kind == kind)
				.Select(r => r.Id));

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void FilterByAClientValue([DataSources] string context, [Values] FilterShape shape)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			var tb = db.GetTable<ApiRow>();

			db.GetTable<TextRow>()
				.Insert(() => new TextRow { Id = 1, Kind = "M", OptionalKind = "F" });
			db.GetTable<TextRow>()
				.Insert(() => new TextRow { Id = 2, Kind = "F", OptionalKind = null });

			var api      = ApiKind.Female;
			var optional = (ApiKind?)ApiKind.Female;
			var none     = (ApiKind?)null;
			var list     = new[] { ApiKind.Female };
			var options  = new ApiKind?[] { ApiKind.Female, null };

			string Compiled()
			{
				var male   = _compiled(db, ApiKind.Male);
				var female = _compiled(db, api);

				return $"{string.Join(",", male)}|{string.Join(",", female)}";
			}

			var (expected, actual) = shape switch
			{
				FilterShape.Equal                => ("2",   Ids(tb.Where(r => r.Kind == api))),
				FilterShape.NotEqual             => ("1",   Ids(tb.Where(r => r.Kind != api))),
				FilterShape.EqualLiteral         => ("2",   Ids(tb.Where(r => r.Kind == ApiKind.Female))),
				FilterShape.EqualsMethod         => ("2",   Ids(tb.Where(r => r.Kind.Equals(api)))),
				FilterShape.OptionalEqual        => ("1",   Ids(tb.Where(r => r.OptionalKind == optional))),
				FilterShape.OptionalEqualLiteral => ("1",   Ids(tb.Where(r => r.OptionalKind == ApiKind.Female))),
				FilterShape.OptionalEqualNull    => ("2",   Ids(tb.Where(r => r.OptionalKind == none))),
				FilterShape.Contains             => ("2",   Ids(tb.Where(r => list.Contains(r.Kind)))),
				FilterShape.OptionalContains     => ("1,2", Ids(tb.Where(r => options.Contains(r.OptionalKind)))),
				FilterShape.Compiled             => ("1|2", Compiled()),
				_                                => throw new InvalidOperationException(),
			};

			actual.ShouldBe(expected);

			static string Ids(IQueryable<ApiRow> query)
			{
				var ids = query
					.OrderBy(r => r.Id)
					.Select(r => r.Id)
					.ToArray();

				return string.Join(",", ids);
			}
		}

		// Native Access rejects the FROM-less SELECTs the source rows are built from: "Query input must contain at least one
		// table or query".
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void JoinInMemoryRows([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable(CreateTextRows());

			var rows = new[]
			{
				new ApiRow { Id = 3, Kind = ApiKind.Female },
				new ApiRow { Id = 4, Kind = ApiKind.Male   },
			};

			var query =
				from r in db.GetTable<ApiRow>()
				join v in rows on r.Kind equals v.Kind
				orderby r.Id
				select v.Id;

			query
				.ToArray()
				.ShouldBe([4, 3]);
		}

		[Test]
		public void ProjectedClientValueReadsBack([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable(CreateTextRows());

			var tb = db.GetTable<ApiRow>();

			var api = ApiKind.Female;

			var query =
				from r in tb
				orderby r.Id
				select new
				{
					Swapped = Sql.AsSql(r.Id == 1 ? api : r.Kind),
					Literal = Sql.AsSql(r.Id == 1 ? ApiKind.Female : r.Kind),
					Filled  = Sql.AsSql(r.OptionalKind ?? api),
					Alone   = Sql.AsSql(api),
					Mirror  = Sql.AsSql(r.Id != 1 ? r.Kind : api),
					Nested  = Sql.AsSql(r.Id == 1 ? (r.Id == 1 ? api : ApiKind.Male) : r.Kind),
				};

			var rows = query.ToArray();
			var read = string.Join(";", rows.Select(r => $"{r.Swapped},{r.Literal},{r.Filled},{r.Alone},{r.Mirror},{r.Nested}"));

			read.ShouldBe("Female,Female,Female,Female,Female,Female;Female,Female,Female,Female,Female,Female");
		}

		[Test]
		public void SetOperationReadsBack([DataSources] string context)
		{
			var stored = new[]
			{
				new DbRow { Id = 1, Kind = DbKind.Male,   OptionalKind = DbKind.Female },
				new DbRow { Id = 2, Kind = DbKind.Female, OptionalKind = null },
			};

			using var db = GetDataContext(context, CreateSchema());
			using var kinds = db.CreateLocalTable(stored);

			var tb = db.GetTable<ApiRow>();

			var api   = ApiKind.Female;
			var query = tb
				.Select(r => new { r.Id, r.Kind })
				.Concat(tb.Select(r => new { Id = r.Id + 10, Kind = api }));

			var rows = query
				.OrderBy(r => r.Id)
				.ToArray();

			string
				.Join(",", rows.Select(r => r.Kind))
				.ShouldBe("Male,Female,Female,Female");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void OtherStorageRoundTrips([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var tb = db.CreateLocalTable<MixRow>();

			db.Insert(new MixRow { Id = 1, Level = ApiLevel.High, Swapped = SwappedKind.Girl, Color = ApiColor.Green, Number = ApiNumber.Two });

			var level   = ApiLevel.Low;
			var swapped = SwappedKind.Boy;
			var color   = ApiColor.Red;
			var number  = ApiNumber.One;

			tb.Insert(() => new MixRow { Id = 2, Level = level, Swapped = swapped, Color = color, Number = number });

			var stored = db.GetTable<MixTextRow>()
				.OrderBy(r => r.Id)
				.ToArray();
			var codes  = string.Join(";", stored.Select(r => $"{r.Level},{r.Swapped.Trim()},{r.Color.Trim()},{r.Number}"));

			codes.ShouldBe("20,F,Green,2;10,M,Red,1");

			var rows = tb
				.OrderBy(r => r.Id)
				.ToArray();
			var read = string.Join(";", rows.Select(r => $"{r.Level},{r.Swapped},{r.Color},{r.Number}"));

			read.ShouldBe("High,Girl,Green,Two;Low,Boy,Red,One");

			var found = tb
				.Where(r => r.Level == level && r.Swapped == swapped && r.Color == color && r.Number == number)
				.Select(r => r.Id)
				.ToArray();

			string
				.Join(",", found)
				.ShouldBe("2");
		}

		[Table("RegisteredEnumOptional")]
		sealed class OptionalMixRow
		{
			[PrimaryKey] public int          Id      { get; set; }
			[Column]     public ApiLevel?    Level   { get; set; }
			[Column]     public SwappedKind? Swapped { get; set; }
			[Column]     public ApiNumber?   Number  { get; set; }
		}

		[Table("RegisteredEnumOptional")]
		sealed class OptionalMixTextRow
		{
			[PrimaryKey]                                       public int     Id      { get; set; }
			[Column]                                           public int?    Level   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20)] public string? Swapped { get; set; }
			[Column]                                           public int?    Number  { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void OtherOptionalStorageRoundTrips([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var tb = db.CreateLocalTable<OptionalMixRow>();

			var level   = (ApiLevel?)ApiLevel.Low;
			var swapped = (SwappedKind?)SwappedKind.Boy;
			var number  = (ApiNumber?)ApiNumber.One;

			db.Insert(new OptionalMixRow { Id = 1, Level = ApiLevel.High, Swapped = SwappedKind.Girl, Number = ApiNumber.Two });
			db.Insert(new OptionalMixRow { Id = 2 });
			tb.Insert(() => new OptionalMixRow { Id = 3, Level = level, Swapped = swapped, Number = number });

			var stored = db.GetTable<OptionalMixTextRow>()
				.OrderBy(r => r.Id)
				.ToArray();

			string
				.Join(";", stored.Select(r => $"{r.Level},{r.Swapped?.Trim()},{r.Number}"))
				.ShouldBe("20,F,2;,,;10,M,1");

			var rows = tb
				.OrderBy(r => r.Id)
				.ToArray();

			string
				.Join(";", rows.Select(r => $"{r.Level},{r.Swapped},{r.Number}"))
				.ShouldBe("High,Girl,Two;,,;Low,Boy,One");

			var found = tb
				.Where(r => r.Level == level && r.Swapped == swapped && r.Number == number)
				.Select(r => r.Id)
				.ToArray();

			string
				.Join(",", found)
				.ShouldBe("3");
		}

		public enum DbStep
		{
			[MapValue("A")] First  = 1,
			[MapValue("B")] Second = 2,
		}

		// The same names as DbStep with the numbers swapped.
		public enum ApiStep
		{
			First  = 2,
			Second = 1,
		}

		// Maps onto DbKind through ApiKind.
		public enum WebKind
		{
			Man,
			Woman,
		}

		[Table("RegisteredEnumChain")]
		sealed class ChainRow
		{
			[PrimaryKey] public int      Id           { get; set; }
			[Column]     public ApiStep  Step         { get; set; }
			[Column]     public WebKind  Kind         { get; set; }
			[Column]     public WebKind? OptionalKind { get; set; }
		}

		[Table("RegisteredEnumChain")]
		sealed class ChainTextRow
		{
			[PrimaryKey]                                                          public int     Id           { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)] public string  Step         { get; set; } = null!;
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)] public string  Kind         { get; set; } = null!;
			[Column(DataType = DataType.VarChar, Length = 20)]                    public string? OptionalKind { get; set; }
		}

		// Members correspond by number, not by name, and a chain is followed to its last enum.
		[Test]
		public void ChainAndNumbersDecideTheCode([DataSources] string context)
		{
			var ms = CreateSchema();

			ms.SetDefaultFromEnumType(typeof(ApiStep), typeof(DbStep));
			ms.SetDefaultFromEnumType(typeof(WebKind), typeof(ApiKind));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<ChainRow>();

			var step     = ApiStep.Second;
			var kind     = WebKind.Man;
			var optional = (WebKind?)WebKind.Woman;

			db.Insert(new ChainRow { Id = 1, Step = ApiStep.First, Kind = WebKind.Woman, OptionalKind = null });
			tb.Insert(() => new ChainRow { Id = 2, Step = step, Kind = kind, OptionalKind = optional });

			var stored = db.GetTable<ChainTextRow>()
				.OrderBy(r => r.Id)
				.ToArray();

			string
				.Join(";", stored.Select(r => $"{r.Step.Trim()},{r.Kind.Trim()},{r.OptionalKind?.Trim()}"))
				.ShouldBe("B,F,;A,M,F");

			var rows = tb
				.OrderBy(r => r.Id)
				.ToArray();

			string
				.Join(";", rows.Select(r => $"{r.Step},{r.Kind},{r.OptionalKind}"))
				.ShouldBe("First,Woman,;Second,Man,Woman");

			var byVariable = tb
				.Where(r => r.Step == step && r.Kind == kind && r.OptionalKind == optional)
				.Select(r => r.Id)
				.ToArray();
			var byLiteral  = tb
				.Where(r => r.Step == ApiStep.First && r.Kind == WebKind.Woman)
				.Select(r => r.Id)
				.ToArray();

			$"{string.Join(",", byVariable)}|{string.Join(",", byLiteral)}".ShouldBe("2|1");
		}

		public enum DbSize
		{
			[MapValue("S")] Small = 1,
		}

		public enum WideSize : long
		{
			Small = 1,
			Huge  = 0x1_0000_0001,
		}

		[Table]
		sealed class WideRow
		{
			[PrimaryKey] public int      Id   { get; set; }
			[Column]     public WideSize Size { get; set; }
		}

		// The low 32 bits of Huge are Small.
		[Test]
		public void NumberTheDatabaseEnumCannotHoldIsRefused([DataSources] string context, [Values] bool literal)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(WideSize), typeof(DbSize));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable<WideRow>();

			var huge = WideSize.Huge;

			db.Insert(new WideRow { Id = 1, Size = WideSize.Small });

			Assert.That(
				() => literal ? tb.Count(r => r.Size == WideSize.Huge) : tb.Count(r => r.Size == huge),
				Throws.InstanceOf<OverflowException>());
		}

		[Test]
		public void DefaultOfAnOptionalColumnIsACode([DataSources] string context)
		{
			using var db   = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable(CreateTextRows());

			var tb  = db.GetTable<ApiRow>();
			var api = ApiKind.Female;

			var values = tb
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Default  = Sql.AsSql(r.OptionalKind.GetValueOrDefault()),
					Variable = Sql.AsSql(r.OptionalKind.GetValueOrDefault(api)),
					Literal  = Sql.AsSql(r.OptionalKind.GetValueOrDefault(ApiKind.Female)),
				})
				.ToArray();

			string
				.Join(";", values.Select(r => $"{r.Default},{r.Variable},{r.Literal}"))
				.ShouldBe("Female,Female,Female;Male,Female,Female");

			var male = tb
				.Where(r => r.OptionalKind.GetValueOrDefault() == ApiKind.Male)
				.Select(r => r.Id)
				.ToArray();

			string
				.Join(",", male)
				.ShouldBe("2");

			var byVariable = tb.Count(r => r.OptionalKind.GetValueOrDefault(api) == r.Kind);
			var byLiteral  = tb.Count(r => r.OptionalKind.GetValueOrDefault(ApiKind.Female) == ApiKind.Female);

			$"{byVariable},{byLiteral}".ShouldBe("1,2");
		}

		// Only a column gives the value its code: without one the parameter keeps the number.
		[Test]
		public void ValueWithoutAColumnKeepsItsNumber([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db   = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			var api   = ApiKind.Female;
			var query = db.GetTable<ApiRow>()
				.Select(r => Sql.AsSql(api))
				.ToSqlQuery();

			query.Parameters.Count.ShouldBe(1);
			Convert
				.ToString(query.Parameters[0].Value, CultureInfo.InvariantCulture)
				.ShouldNotBe("F");
		}

		static string StepQuery(DataConnection db)
		{
			var builder   = db.DataProvider.CreateSqlBuilder(db.MappingSchema, db.Options);
			var id        = builder.ConvertInline(nameof(ChainTextRow.Id),   ConvertType.NameToQueryField);
			var step      = builder.ConvertInline(nameof(ChainTextRow.Step), ConvertType.NameToQueryField);
			var table     = builder.ConvertInline("RegisteredEnumChain",     ConvertType.NameToQueryTable);
			var parameter = builder.ConvertInline("p",                       ConvertType.NameToQueryParameter);

			return $"SELECT {id} FROM {table} WHERE {step} = {parameter}";
		}

		// The code of a member is not the first letter of its name, which a driver could cut the name to.
		// ClickHouse: a parameter in raw SQL is written with its type there, {p:String}.
		[Test]
		public void ParameterObjectSendsTheCode([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			var ms = CreateSchema();

			ms.SetDefaultFromEnumType(typeof(ApiStep), typeof(DbStep));

			using var db   = GetDataConnection(context, ms);
			using var text = db.CreateLocalTable<ChainTextRow>();

			db.Insert(new ChainTextRow { Id = 1, Step = "A", Kind = "M" });
			db.Insert(new ChainTextRow { Id = 2, Step = "B", Kind = "F" });

			var sql      = StepQuery(db);
			var value    = db
				.Query<int>(sql, new { p = ApiStep.First })
				.ToArray();
			var optional = db
				.Query<int>(sql, new { p = (ApiStep?)ApiStep.First })
				.ToArray();

			$"{string.Join(",", value)}|{string.Join(",", optional)}".ShouldBe("2|2");
		}

		[Test]
		public void PublicMappingOfTheEnumIsItsFirstStep()
		{
			var ms   = CreateSchema();
			var type = ms.GetDbDataType(typeof(ApiKind));

			Converter
				.GetDefaultMappingFromEnumType(ms, typeof(ApiKind))
				.ShouldBe(typeof(DbKind));
			Converter
				.GetDefaultMappingFromEnumType(ms, typeof(ApiKind?))
				.ShouldBe(typeof(int?));

			ColumnDescriptor
				.ApplyConversions(ms, Expression.Constant(ApiKind.Female), type, null, true)
				.Type
				.ShouldBe(typeof(DbKind));
		}

		// The name comes from the enum of the column, not from the database enum. Only enums stored as text have names in SQL.
		[Test]
		public void ToStringAnswersTheMemberName([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var tb = db.CreateLocalTable<MixRow>();

			db.Insert(new MixRow { Id = 1, Level = ApiLevel.High, Swapped = SwappedKind.Girl, Color = ApiColor.Green, Number = ApiNumber.Two });
			db.Insert(new MixRow { Id = 2, Level = ApiLevel.Low,  Swapped = SwappedKind.Boy,  Color = ApiColor.Red,   Number = ApiNumber.One });

			var names = tb
				.OrderBy(r => r.Id)
				.Select(r => new
				{
					Swapped = Sql.AsSql(r.Swapped.ToString()),
					Color   = Sql.AsSql(r.Color.ToString()),
				})
				.ToArray();

			string
				.Join(";", names.Select(r => $"{r.Swapped},{r.Color}"))
				.ShouldBe("Girl,Green;Boy,Red");

			var found = tb
				.Where(r => r.Swapped.ToString() == "Girl" && r.Color.ToString() == "Green")
				.Select(r => r.Id)
				.ToArray();

			string
				.Join(",", found)
				.ShouldBe("1");
		}

		[Test]
		public void ToStringOfAnOptionalColumnAnswersTheMemberName([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateSchema());
			using var tb = db.CreateLocalTable<OptionalMixRow>();

			db.Insert(new OptionalMixRow { Id = 1, Swapped = SwappedKind.Girl });

			tb
				.Select(r => Sql.AsSql(r.Swapped.ToString()))
				.Single()
				.ShouldBe("Girl");
		}

		public enum ApiMore
		{
			Male,
			Female,
			Other = 7,
		}

		[Table("RegisteredEnumColumn")]
		sealed class MoreRow
		{
			[PrimaryKey] public int     Id   { get; set; }
			[Column]     public ApiMore Kind { get; set; }
		}

		// DbKind has no member with this number, so the number itself is stored.
		[Test]
		public void ToStringOfAMemberWithoutACounterpart([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiMore), typeof(DbKind));

			using var db   = GetDataContext(context, ms);
			using var text = db.CreateLocalTable<TextRow>();

			db.Insert(new TextRow { Id = 1, Kind = "7" });

			db.GetTable<MoreRow>()
				.Select(r => Sql.AsSql(r.Kind.ToString()))
				.Single()
				.ShouldBe("Other");
		}

		public enum DbTurn
		{
			[MapValue("A")] Left,
			[MapValue("B")] Right,
		}

		public enum ApiTurn
		{
			Left,
			Right,
		}

		[Table("RegisteredEnumColumn")]
		sealed class TurnRow
		{
			[PrimaryKey] public int      Id           { get; set; }
			[Column]     public ApiTurn  Kind         { get; set; }
			[Column]     public ApiTurn? OptionalKind { get; set; }
		}

		// A registered converter between the two enums decides which members correspond, also when it is registered for
		// one direction only.
		[Test]
		public void RegisteredConverterDecidesTheCode([DataSources] string context, [Values] bool directed)
		{
			var ms   = new MappingSchema();
			var to   = directed ? ConversionType.ToDatabase   : ConversionType.Common;
			var from = directed ? ConversionType.FromDatabase : ConversionType.Common;

			ms.SetDefaultFromEnumType(typeof(ApiTurn), typeof(DbTurn));
			ms.SetConverter<ApiTurn, DbTurn>(v => v == ApiTurn.Left ? DbTurn.Right : DbTurn.Left, to);
			ms.SetConverter<DbTurn, ApiTurn>(v => v == DbTurn.Left ? ApiTurn.Right : ApiTurn.Left, from);

			using var db   = GetDataContext(context, ms);
			using var text = db.CreateLocalTable<TextRow>();

			var tb   = db.GetTable<TurnRow>();
			var left = ApiTurn.Left;

			db.Insert(new TurnRow { Id = 1, Kind = left, OptionalKind = left });
			tb.Insert(() => new TurnRow { Id = 2, Kind = left, OptionalKind = left });
			tb.Insert(() => new TurnRow { Id = 3, Kind = ApiTurn.Left, OptionalKind = ApiTurn.Left });

			StoredCodes(db)
				.ShouldBe("1:B,B;2:B,B;3:B,B");

			tb
				.ToArray()
				.ShouldAllBe(r => r.Kind == ApiTurn.Left && r.OptionalKind == ApiTurn.Left);
			tb
				.Count(r => r.Kind == left && r.OptionalKind == left)
				.ShouldBe(3);
		}

		public enum DbSide
		{
			[MapValue("A")] Left,
			[MapValue("B")] Right,
		}

		public enum ApiSide
		{
			Left,
			Right,
		}

		[Table("RegisteredEnumColumn")]
		sealed class SideRow
		{
			[PrimaryKey] public int      Id           { get; set; }
			[Column]     public ApiSide  Kind         { get; set; }
			[Column]     public ApiSide? OptionalKind { get; set; }
		}

		// The same with a converter that is registered for all schemas. It stays registered, so the enums are used only here.
		[Test]
		public void GlobalConverterDecidesTheCode([DataSources] string context)
		{
			Converter.SetConverter<ApiSide, DbSide>(v => v == ApiSide.Left ? DbSide.Right : DbSide.Left);
			Converter.SetConverter<DbSide, ApiSide>(v => v == DbSide.Left ? ApiSide.Right : ApiSide.Left);

			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiSide), typeof(DbSide));

			using var db   = GetDataContext(context, ms);
			using var text = db.CreateLocalTable<TextRow>();

			var tb   = db.GetTable<SideRow>();
			var left = ApiSide.Left;

			db.Insert(new SideRow { Id = 1, Kind = left, OptionalKind = left });
			tb.Insert(() => new SideRow { Id = 2, Kind = left, OptionalKind = left });
			tb.Insert(() => new SideRow { Id = 3, Kind = ApiSide.Left, OptionalKind = ApiSide.Left });

			StoredCodes(db)
				.ShouldBe("1:B,B;2:B,B;3:B,B");

			tb
				.ToArray()
				.ShouldAllBe(r => r.Kind == ApiSide.Left && r.OptionalKind == ApiSide.Left);
			tb
				.Count(r => r.Kind == left && r.OptionalKind == left)
				.ShouldBe(3);
		}

		public enum DbTyped
		{
			[MapValue("A")] First,
		}

		public enum ApiTyped
		{
			First,
		}

		[Table(IsColumnAttributeRequired = false)]
		sealed class TypedRow
		{
			public ApiTyped  Api         { get; set; }
			public DbTyped   Db          { get; set; }
			public ApiTyped? ApiOptional { get; set; }
			public DbTyped?  DbOptional  { get; set; }
		}

		[Test]
		public void DataTypeOfTheDatabaseEnumIsUsed()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiTyped), typeof(DbTyped));
			ms.SetDataType(typeof(DbTyped), DataType.NVarChar);

			var entity = ms.GetEntityDescriptor(typeof(TypedRow));

			entity[nameof(TypedRow.Api)]!.DataType.ShouldBe(entity[nameof(TypedRow.Db)]!.DataType);
			entity[nameof(TypedRow.ApiOptional)]!.DataType.ShouldBe(entity[nameof(TypedRow.DbOptional)]!.DataType);
			entity[nameof(TypedRow.Api)]!.DataType.ShouldBe(DataType.NVarChar);
		}

		public enum DbSent
		{
			[MapValue("A")] First,
		}

		public enum ApiSent
		{
			First,
		}

		[Table(IsColumnAttributeRequired = false)]
		sealed class SentRow
		{
			public ApiSent Value { get; set; }
		}

		// The converter does not say what it returns, so the column keeps the type it has without the registration.
		[Test]
		public void ParameterConverterKeepsTheTypeOfTheColumn()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiSent), typeof(DbSent));
			ms.SetConvertExpression<ApiSent, DataParameter>(v => new DataParameter(null, (int)v, DataType.Int32));

			ms.GetEntityDescriptor(typeof(SentRow))[nameof(SentRow.Value)]!.DataType.ShouldBe(DataType.Int32);
		}

		public enum DbParam
		{
			First,
			Second,
		}

		public enum ApiParam
		{
			First,
			Second,
		}

		// Three enums in a row, the converter is registered for the one in the middle.
		public enum LastParam
		{
			[MapValue("C")] First,
			[MapValue("D")] Second,
		}

		public enum MiddleParam
		{
			First,
			Second,
		}

		public enum WebParam
		{
			First,
			Second,
		}

		[Table(IsColumnAttributeRequired = false)]
		sealed class ParamRow
		{
			public ApiParam    Api         { get; set; }
			public DbParam     Db          { get; set; }
			public ApiParam?   ApiOptional { get; set; }
			public DbParam?    DbOptional  { get; set; }
			public WebParam    Web         { get; set; }
			public MiddleParam Middle      { get; set; }
		}

		static MappingSchema CreateParamSchema()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiParam), typeof(DbParam));
			ms.SetConvertExpression<DbParam, DataParameter>(v => new DataParameter(null, v == DbParam.First ? "A" : "B", DataType.VarChar));

			ms.SetDefaultFromEnumType(typeof(WebParam), typeof(MiddleParam));
			ms.SetDefaultFromEnumType(typeof(MiddleParam), typeof(LastParam));
			ms.SetConvertExpression<MiddleParam, DataParameter>(v => new DataParameter(null, v == MiddleParam.First ? "A" : "B", DataType.VarChar));

			return ms;
		}

		[Test]
		public void ParameterConverterOfTheDatabaseEnumDecidesTheType()
		{
			var ms     = CreateParamSchema();
			var entity = ms.GetEntityDescriptor(typeof(ParamRow));

			var api         = entity[nameof(ParamRow.Api)]!.GetConvertedDbDataType();
			var apiOptional = entity[nameof(ParamRow.ApiOptional)]!.GetConvertedDbDataType();
			var web         = entity[nameof(ParamRow.Web)]!.GetConvertedDbDataType();

			api.ShouldBe(entity[nameof(ParamRow.Db)]!.GetConvertedDbDataType());
			apiOptional.ShouldBe(entity[nameof(ParamRow.DbOptional)]!.GetConvertedDbDataType());
			web.ShouldBe(entity[nameof(ParamRow.Middle)]!.GetConvertedDbDataType());
		}

		// ClickHouse: a parameter in raw SQL is written with its type there, {p:String}.
		[Test]
		public void ParameterObjectUsesTheConverterOfTheDatabaseEnum([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			using var db   = GetDataConnection(context, CreateParamSchema());
			using var text = db.CreateLocalTable<ChainTextRow>();

			db.Insert(new ChainTextRow { Id = 1, Step = "A", Kind = "M" });
			db.Insert(new ChainTextRow { Id = 2, Step = "B", Kind = "F" });

			var sql       = StepQuery(db);
			var reference = db
				.Query<int>(sql, new { p = DbParam.Second })
				.ToArray();
			var value     = db
				.Query<int>(sql, new { p = ApiParam.Second })
				.ToArray();
			var optional  = db
				.Query<int>(sql, new { p = (ApiParam?)ApiParam.Second })
				.ToArray();
			var chained   = db
				.Query<int>(sql, new { p = WebParam.Second })
				.ToArray();

			$"{string.Join(",", reference)}|{string.Join(",", value)}|{string.Join(",", optional)}|{string.Join(",", chained)}".ShouldBe("2|2|2|2");
		}

		// SwappedKind has values of its own, which win over a registration.
		[Test]
		public void OwnValuesWinOverARegistration()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(SwappedKind), typeof(int));

			Converter
				.GetDefaultMappingFromEnumType(ms, typeof(SwappedKind))
				.ShouldBe(typeof(DbKind));
		}

		[Test]
		public void CompareWithANumber([DataSources] string context)
		{
			using var db   = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable(CreateTextRows());

			var tb = db.GetTable<ApiRow>();

			var byInt    = tb
				.Where(r => (int)r.Kind == 1)
				.Select(r => r.Id)
				.ToArray();
			var byLong   = tb
				.Where(r => (long)r.Kind == 1L)
				.Select(r => r.Id)
				.ToArray();
			var byDouble = tb
				.Where(r => (double)r.Kind == 1.0)
				.Select(r => r.Id)
				.ToArray();

			$"{string.Join(",", byInt)}|{string.Join(",", byLong)}|{string.Join(",", byDouble)}".ShouldBe("2|2|2");
		}

		[Table("RegisteredEnumColumn")]
		[InheritanceMapping(Code = ApiKind.Male,   Type = typeof(MaleRow))]
		[InheritanceMapping(Code = ApiKind.Female, Type = typeof(FemaleRow))]
		abstract class KindRow
		{
			[PrimaryKey]                     public int     Id   { get; set; }
			[Column(IsDiscriminator = true)] public ApiKind Kind { get; set; }
		}

		sealed class MaleRow : KindRow;

		sealed class FemaleRow : KindRow;

		[Table("RegisteredEnumColumn")]
		[InheritanceMapping(Code = ApiKind.Male,   Type = typeof(OptionalMaleRow))]
		[InheritanceMapping(Code = ApiKind.Female, Type = typeof(OptionalFemaleRow))]
		abstract class OptionalKindRow
		{
			[PrimaryKey]                     public int      Id           { get; set; }
			[Column]                         public ApiKind  Kind         { get; set; }
			[Column(IsDiscriminator = true)] public ApiKind? OptionalKind { get; set; }
		}

		sealed class OptionalMaleRow : OptionalKindRow;

		sealed class OptionalFemaleRow : OptionalKindRow;

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void DiscriminatorStoresTheCode([DataSources] string context)
		{
			using var db   = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			db.Insert(new MaleRow   { Id = 1, Kind = ApiKind.Male });
			db.Insert(new FemaleRow { Id = 2, Kind = ApiKind.Female });

			StoredCodes(db)
				.ShouldBe("1:M,null;2:F,null");

			var female = db.GetTable<KindRow>()
				.OfType<FemaleRow>()
				.ToArray();

			string
				.Join(",", female.Select(r => r.Id))
				.ShouldBe("2");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void NullableDiscriminatorStoresTheCode([DataSources] string context)
		{
			using var db   = GetDataContext(context, CreateSchema());
			using var text = db.CreateLocalTable<TextRow>();

			db.Insert(new OptionalMaleRow   { Id = 1, Kind = ApiKind.Male, OptionalKind = ApiKind.Male });
			db.Insert(new OptionalFemaleRow { Id = 2, Kind = ApiKind.Male, OptionalKind = ApiKind.Female });

			StoredCodes(db)
				.ShouldBe("1:M,M;2:M,F");

			var female = db.GetTable<OptionalKindRow>()
				.OfType<OptionalFemaleRow>()
				.ToArray();

			string
				.Join(",", female.Select(r => r.Id))
				.ShouldBe("2");
		}

		[Table("RegisteredEnumColumn")]
		[InheritanceMapping(Code = WebKind.Man,   Type = typeof(ManRow))]
		[InheritanceMapping(Code = WebKind.Woman, Type = typeof(WomanRow))]
		abstract class WebKindRow
		{
			[PrimaryKey]                     public int     Id   { get; set; }
			[Column(IsDiscriminator = true)] public WebKind Kind { get; set; }
		}

		sealed class ManRow : WebKindRow;

		sealed class WomanRow : WebKindRow;

		[Test]
		public void DiscriminatorFollowsTheChain([DataSources] string context)
		{
			var ms = CreateSchema();

			ms.SetDefaultFromEnumType(typeof(WebKind), typeof(ApiKind));

			using var db   = GetDataContext(context, ms);
			using var text = db.CreateLocalTable<TextRow>();

			db.Insert(new ManRow   { Id = 1, Kind = WebKind.Man });
			db.Insert(new WomanRow { Id = 2, Kind = WebKind.Woman });

			StoredCodes(db)
				.ShouldBe("1:M,null;2:F,null");

			var woman = db.GetTable<WebKindRow>()
				.OfType<WomanRow>()
				.ToArray();

			string
				.Join(",", woman.Select(r => r.Id))
				.ShouldBe("2");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6719")]
		public void ColumnTypeFollowsTheDatabaseEnum()
		{
			var ms  = CreateSchema();
			var api = ms.GetEntityDescriptor(typeof(ApiRow));
			var db  = ms.GetEntityDescriptor(typeof(DbRow));

			foreach (var name in new[] { nameof(ApiRow.Kind), nameof(ApiRow.OptionalKind) })
			{
				var actual   = api[name]!.GetDbDataType(true);
				var expected = db[name]!.GetDbDataType(true);

				actual
					.EqualsDbOnly(expected)
					.ShouldBeTrue($"{name}: {actual} instead of {expected}");
			}
		}

		public enum DbState
		{
			[MapValue(null)] None,
			[MapValue("A")]  Active,
		}

		public enum ApiState
		{
			Active = 1,
			None   = 0,
		}

		[Table("RegisteredEnumState")]
		sealed class ApiStateRow
		{
			[PrimaryKey] public int      Id    { get; set; }
			[Column]     public ApiState State { get; set; }
		}

		[Table("RegisteredEnumState")]
		sealed class StateTextRow
		{
			[PrimaryKey]                                       public int     Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20)] public string? State { get; set; }
		}

		// A member of the database enum that maps to NULL.
		[Test]
		public void NullMemberRoundTrips([DataSources] string context, [Values] bool createFromApi)
		{
			var ms = new MappingSchema();
			ms.SetDefaultFromEnumType(typeof(ApiState), typeof(DbState));

			using var db   = GetDataContext(context, ms);
			using var api  = createFromApi ? db.CreateLocalTable<ApiStateRow>() : null;
			using var text = createFromApi ? null : db.CreateLocalTable<StateTextRow>();

			var none   = ApiState.None;
			var active = ApiState.Active;
			var rows   = db.GetTable<ApiStateRow>();

			db.Insert(new ApiStateRow { Id = 1, State = active });
			db.Insert(new ApiStateRow { Id = 2, State = none });

			var textRows = db.GetTable<StateTextRow>()
				.OrderBy(r => r.Id)
				.ToArray();
			var apiRows = rows
				.OrderBy(r => r.Id)
				.ToArray();

			var stored = string.Join(",", textRows.Select(r => r.State ?? "null"));
			var read   = string.Join(",", apiRows.Select(r => r.State));

			$"{stored}|{read}".ShouldBe("A,null|Active,None");
		}

		public enum Left
		{
			One = 1,
		}

		public enum Right
		{
			One = 1,
		}

		sealed class LeftRow
		{
			[PrimaryKey] public int  Id    { get; set; }
			[Column]     public Left Value { get; set; }
		}

		// The two enums name each other, so neither has a storage type of its own.
		[Test]
		public void MutualRegistrationTerminates()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(Left),  typeof(Right));
			ms.SetDefaultFromEnumType(typeof(Right), typeof(Left));

			// On another thread, so that an endless loop fails the test instead of the run.
			var mapping = Task.Run(() =>
			{
				var column = ms.GetEntityDescriptor(typeof(LeftRow))[nameof(LeftRow.Value)]!;

				return (column.GetDbDataType(true).DataType, column.GetDbParamLambda());
			});

			mapping
				.Wait(TimeSpan.FromSeconds(30))
				.ShouldBeTrue();

			mapping.Result.DataType.ShouldBe(DataType.Int32);
			mapping.Result.Item2.ShouldNotBeNull();
		}
	}
}
