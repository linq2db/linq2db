extern alias MySqlConnector;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;
using LinqToDB.Schema;

using NUnit.Framework;

using Shouldly;

#pragma warning disable CA1820

namespace Tests.Linq
{
	public class StringJoinTests : TestBase
	{
		[Table]
		sealed class SampleClass
		{
			[PrimaryKey]                                                          public int     PK               { get; set; }
			[Column]                                                              public int     Id               { get; set; }
			[Column(Length = 50, CanBeNull = true)]                               public string? NullableValue    { get; set; }
			[Column(Length = 50, CanBeNull = false)]                              public string  NotNullableValue { get; set; } = string.Empty;
			[Column(Length = 50, CanBeNull = true, DataType = DataType.VarChar)]  public string? VarcharValue     { get; set; }
			[Column(Length = 50, CanBeNull = true, DataType = DataType.NVarChar)] public string? NVarcharValue    { get; set; }

			public static SampleClass[] GenerateDataUniqueId()
			{
				var data = new[]
				{
					new SampleClass { PK = 1, Id = 1, NullableValue = "A", NotNullableValue = "B", VarcharValue = "C", NVarcharValue = "D" },
					new SampleClass { PK = 2, Id = 2, NullableValue = "E", NotNullableValue = "F", VarcharValue = "G", NVarcharValue = "H" },
					new SampleClass { PK = 3, Id = 3, NullableValue = "I", NotNullableValue = "J", VarcharValue = "K", NVarcharValue = "L" },
					new SampleClass { PK = 4, Id = 4, NullableValue = null, NotNullableValue = "M", VarcharValue = null, NVarcharValue = null },
				};
				return data;
			}

			public static SampleClass[] GenerateDataNotUniqueId()
			{
				var data = new[]
				{
					new SampleClass { PK = 1, Id = 1, NullableValue = "A", NotNullableValue  = "B", VarcharValue = "C", NVarcharValue  = "D" },
					new SampleClass { PK = 2, Id = 1, NullableValue = "E", NotNullableValue  = "F", VarcharValue = "G", NVarcharValue  = "H" },
					new SampleClass { PK = 3, Id = 2, NullableValue = "I", NotNullableValue  = "J", VarcharValue = "K", NVarcharValue  = "L" },
					new SampleClass { PK = 4, Id = 2, NullableValue = null, NotNullableValue = "M", VarcharValue = null, NVarcharValue = null },
				};
				return data;
			}

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Id), CanBeNull = true)]
			public List<SampleClass> Children { get; set; } = null!;

			[Association(ThisKey = nameof(PK), OtherKey = nameof(Id), CanBeNull = true)]
			public List<SampleClass> ChildrenByPK { get; set; } = null!;
		}

		[Test]
		public void JoinWithGrouping([DataSources] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id = g.Key,
					Nullable = string.Join(", ", g.Select(x => x.NullableValue)),
					NotNullable = string.Join(", ", g.Select(x => x.NotNullableValue)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[Test]
		public void JoinWithGroupingParameter([DataSources] string context, [Values(", ", ": ")]string separator)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id          = g.Key,
					Nullable    = string.Join(separator, g.Select(x => x.NullableValue)),
					NotNullable = string.Join(separator, g.Select(x => x.NotNullableValue)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void JoinWithGroupingVarious([DataSources(TestProvName.AllSqlServer2016Plus, TestProvName.AllOracle)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id                                     = g.Key,

					NullableDistinct                       = string.Join(", ", g.Select(x => x.NullableValue).Distinct()),
					NullableDistinctNotNullDistinct        = string.Join(", ", g.Select(x => x.NullableValue).Where(x => x != null).Distinct()),
					NullableDistinctNotNullDistinctOrdered = string.Join(", ", g.Select(x => x.NullableValue).Where(x => x != null).Distinct().OrderByDescending(x => x)),

					NotNullableDistinct                    = string.Join(", ", g.Select(x => x.NotNullableValue).Distinct()),
					NotNullableDistinctOrdered             = string.Join(", ", g.Select(x => x.NotNullableValue).Distinct().OrderByDescending(x => x)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllDB2], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void JoinWithGroupingAndUnsupportedMethod([DataSources(TestProvName.AllOracle)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id          = g.Key,
					Nullable    = string.Join(", ", g.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue).Take(2)),
					NotNullable = string.Join(", ", g.OrderBy(x => x.NotNullableValue).Select(x => x.NotNullableValue).Take(2)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		sealed class NameHolder
		{
			public string? Name { get; set; }
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllDB2], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void JoinWithGroupingAndUnsupportedMethodMemberInit([DataSources(TestProvName.AllOracle)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// Uses MemberInitExpression in Select (new NameHolder { ... }) rather than anonymous type
			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id          = g.Key,
					Nullable    = string.Join(", ", g.OrderBy(x => x.NotNullableValue).Select(x => new NameHolder { Name = x.NullableValue }).Select(h => h.Name).Take(2)),
					NotNullable = string.Join(", ", g.OrderBy(x => x.NotNullableValue).Select(x => x.NotNullableValue).Take(2)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[ActiveIssue(5952, Configuration = TestProvName.AllPostgreSQL93Minus, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "syntax error at or near \"FILTER\"", Details = "STRING_AGG(...) FILTER (WHERE ...) needs PostgreSQL 9.4+; measured on CI: PostgreSQL 9.2 and 9.3")]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		// SQL Server 2017+ refuses several ordered STRING_AGG with different orderings in one scope, 2016 was not checked; Oracle stores '' as NULL, so the joined values differ
		public void JoinWithGroupingOrdered([DataSources(TestProvName.AllSqlServer2016Plus, TestProvName.AllOracle)] string context)
		{
			var       data  = SampleClass.GenerateDataNotUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			string?[] values = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", null, null, null, null, "", "" };

			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id          = g.Key,

					Nullable    = string.Join(", ", g
						.OrderBy(x => x.NotNullableValue)
						.ThenByDescending(x => x.NullableValue)
						.Select(x => x.NullableValue)
					),

					NullableFiltered = string.Join(", ", g
						.OrderBy(x => x.NotNullableValue)
						.ThenByDescending(x => x.NullableValue)
						.Select(x => x.NullableValue)
						.Where(x => x != null && x != "")
					),

					NotNullable = string.Join(", ", g
						.OrderByDescending(x => x.NotNullableValue)
						.ThenByDescending(x => x.NullableValue)
						.Select(x => x.NotNullableValue)),

					NullableDoubleOrder    = string.Join(", ", g
						.OrderBy(x => x.NotNullableValue)
						.ThenByDescending(x => x.NullableValue)
						.OrderByDescending(x => x.NotNullableValue)
						.Select(x => x.NullableValue)
					),

					NotNullableDoubleOrder = string.Join(", ", g
						.OrderByDescending(x => x.NullableValue)
						.ThenByDescending(x => x.NotNullableValue)
						.OrderByDescending(x => x.NotNullableValue)
						.Select(x => x.NotNullableValue)),

					NotNullableeOrderedCustom = string.Join(", ", g
						.OrderBy(x => x.NullableValue == null ? 0 : 1)
						.ThenByDescending(x => x.NotNullableValue)
							.ThenBy(x => x.NullableValue)
						.Select(x => x.NotNullableValue)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[Test]
		public void JoinWithGroupingOrderSimple([DataSources(TestProvName.AllSqlServer2016Plus, TestProvName.AllOracle, TestProvName.AllDB2)] string context)
		{
			var       data  = SampleClass.GenerateDataNotUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id = g.Key,

					NotNullableeOrderedNoNulls = string.Join(", ", g
						.Where(x => x.NullableValue != null)
						.OrderBy(x => x.NullableValue)
						.ThenBy(x => x.Id)
						.Select(x => x.NullableValue)),

					NotNullableeOrderedNulls = string.Join(", ", g
						.OrderBy(x => x.NullableValue)
						.Select(x => x.NullableValue)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void JoinWithGroupingDistinctSimple([DataSources(TestProvName.AllSqlServer2016Plus, TestProvName.AllSapHana, TestProvName.AllOracle, TestProvName.AllSybase)] string context)
		{
			var       data  = SampleClass.GenerateDataNotUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = from t in table
				group t by t.Id
				into g
				select new
				{
					Id = g.Key,

					NotNullableOrderedNoNulls = string.Join(", ", g
						.Where(x => x.NullableValue != null)
						.OrderBy(x => x.NullableValue)
						.ThenBy(x => x.Id)
						.Select(x => x.NullableValue)
						.Distinct()),

					NotNullableOrderedNulls = string.Join(", ", g
						.Select(x => x.NullableValue ?? "")
						.OrderBy(x => x)
						.Distinct()),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[Test]
		public void JoinAggregateExecuteNullable([DataSources(TestProvName.AllOracle)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var allAggregated = table.AggregateExecute(e => string.Join(", ", e.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue)));
			var expected      = string.Join(", ", data.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue));

			Assert.That(allAggregated, Is.EqualTo(expected));
		}

		[Test]
		public void JoinAggregateExecuteNullableButFiltered([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var allAggregated = table.AggregateExecute(e => string.Join(", ", e.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue).Where(x => x != null)));
			var expected      = string.Join(", ", data.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue).Where(x => x != null));

			Assert.That(allAggregated, Is.EqualTo(expected));
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[Test]
		// PostgreSQL 9.4+ (FILTER clause)
		public void JoinAggregateExecuteFiltered([DataSources(true, TestProvName.AllPostgreSQL93Minus)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var allAggregated = table.AggregateExecute(e => string.Join(", ", e.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue).Where(x => x != null && x.In("A", "B"))));
			var expected      = string.Join(", ", data.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue).Where(x => x != null && x.In("A", "B")));

			Assert.That(allAggregated, Is.EqualTo(expected));
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[Test]
		public async Task JoinAggregateExecuteNullableButFilteredAsync([DataSources] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var allAggregated = await table.AggregateExecuteAsync(e => string.Join(", ", e.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue).Where(x => x != null)));
			var expected      = string.Join(", ", data.OrderBy(x => x.NotNullableValue).Select(x => x.NullableValue).Where(x => x != null));

			Assert.That(allAggregated, Is.EqualTo(expected));
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[Test]
		public void JoinAggregateExecuteNullableOnlyNotNull([DataSources] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var allAggregated = table.AggregateExecute(e => string.Join(", ", e.OrderBy(x => x.NotNullableValue).Where(e => e.NullableValue != null).Select(x => x.NullableValue)));
			var expected      = string.Join(", ", data.OrderBy(x => x.NotNullableValue).Where(e => e.NullableValue != null).Select(x => x.NullableValue));

			Assert.That(allAggregated, Is.EqualTo(expected));
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void JoinAggregateArray([DataSources(TestProvName.AllSqlServer2016Plus, TestProvName.AllOracle, TestProvName.AllMariaDB, TestProvName.AllMySql57)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					Aggregated = Sql.AsSql(string.Join(", ", new [] {t.NullableValue, t.NotNullableValue, t.VarcharValue, t.NVarcharValue})),

					AggregatedNotNullFilteredDistinct = Sql.AsSql(string.Join(", ", new [] {t.NotNullableValue, t.NotNullableValue, t.NotNullableValue, t.NVarcharValue}
						.Where(x=> x != null)
						.Distinct()
						.OrderBy(x => x))),

					AggregatedFilteredDistinct = Sql.AsSql(string.Join(", ", new [] {t.NotNullableValue, t.NotNullableValue, t.NotNullableValue, t.NVarcharValue}
						.Where(x=> x != "A")
						.Distinct()
						.OrderBy(x => x == null ? 0 : 1)
						.ThenBy(x => x))),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllOracle11], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void JoinAggregateArrayNotNull([DataSources(TestProvName.AllMariaDB, TestProvName.AllMySql57)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					NotNullValue = Sql.AsSql(string.Join(", ", new[] { t.NullableValue, t.NotNullableValue, t.VarcharValue, t.NVarcharValue }.Where(x => x != null))),
					NotNullDistinctValue = Sql.AsSql(string.Join(", ", new[] { t.NullableValue, t.NotNullableValue, t.VarcharValue, t.NVarcharValue }.Where(x => x != null).Distinct().OrderBy(x => x)))
				};

			AssertQuery(query);
		}

		[Test]
		public void JoinAggregateArrayNotNullAndFilter([DataSources(true, TestProvName.AllSybase)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select Sql.AsSql(string.Join(", ", new[] { t.NullableValue, t.NotNullableValue, t.VarcharValue, t.NVarcharValue }.Where(x => x != null).Where(x => x!.Contains("A"))));

			query = query.Where(x => !string.IsNullOrEmpty(x));

			AssertQuery(query);
		}

		[Table]
		sealed class FilteredJoinRow
		{
			[Column, PrimaryKey]                     public int     Id { get; set; }
			[Column(Length = 20, CanBeNull = false)] public string  A  { get; set; } = null!;
			[Column(Length = 20, CanBeNull = true)]  public string? B  { get; set; }

			public static readonly FilteredJoinRow[] Data =
			{
				new() { Id = 1, A = "a", B = "b"  },
				new() { Id = 2, A = "a", B = null },
			};
		}

		// Sybase reads an empty string as a single space, so the place of a skipped item is never empty there
		// Oracle is left out: it reads an empty string as NULL
		[ActiveIssue(6963,
			Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllYdb],
			ErrorMessage = "{ Id = 1, Value = a } <> { Id = 1, Value = a- }",
			Details = "The excluded item adds a separator. Measured on at least one version of every listed database; not measured: Access Jet, Firebird 4, PostgreSQL 10 to 17 and SQL Server before 2017")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6963")]
		public void JoinFilteredInlineArraySkipsExcludedItems([DataSources(TestProvName.AllSybase, TestProvName.AllOracle)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(FilteredJoinRow.Data);

			var query =
				from r in table
				select new
				{
					r.Id,
					Value = string.Join("-", new[] { r.A, "x" }.Where(s => s != "x")),
				};

			AssertQuery(query);
		}

		// Sybase reads an empty string as a single space, so the place of a skipped item is never empty there
		[ActiveIssue(6963,
			Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllYdb],
			ErrorMessage = "{ Id = 1, Value = x } <> { Id = 1, Value = -x }",
			Details = "The excluded column adds a separator. Measured on at least one version of every listed database; not measured: Access Jet, Firebird 4, PostgreSQL 10 to 17 and SQL Server before 2017")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6963")]
		public void JoinFilteredInlineArraySkipsExcludedColumn([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(FilteredJoinRow.Data);

			var query =
				from r in table
				select new
				{
					r.Id,
					Value = string.Join("-", new[] { r.A, "x" }.Where(s => s != "a")),
				};

			AssertQuery(query);
		}

		// Sybase reads an empty string as a single space, so the NULL item of row 2 can't be joined as an empty one
		[ActiveIssue(6963, ErrorMessage = "{ Id = 1, Value = a-x } <> { Id = 1, Value = a--x }",
			Details = "The excluded item adds a separator; the row with the NULL item is right. Measured on every database of the test, not on every version")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6963")]
		public void JoinFilteredInlineArrayKeepsNullItem([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(FilteredJoinRow.Data);

			var query =
				from r in table
				select new
				{
					r.Id,
					Value = string.Join("-", new[] { r.A, r.B, "x" }.Where(s => s != "b")),
				};

			AssertQuery(query);
		}

		// The expected value is an empty string: Oracle stores it as NULL, Sybase reads it as a single space
		[ActiveIssue(6963, ErrorMessage = "{ Id = 1, Value =  } <> { Id = 1, Value = a }",
			Details = "The only item is returned although the filter excludes it. Measured on every database of the test, not on every version")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6963")]
		public void JoinFilteredOneItemArraySkipsExcludedItem([DataSources(TestProvName.AllOracle, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(FilteredJoinRow.Data);

			var query =
				from r in table
				select new
				{
					r.Id,
					Value = string.Join("-", new[] { r.A }.Where(s => s != "a")),
				};

			AssertQuery(query);
		}

		[ActiveIssue(6963, ErrorMessage = "Expected: property Count equal to 2{0}But was:  0",
			Details = "The filter selects no row instead of both. Measured on every database of the test, not on every version")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6963")]
		public void JoinFilteredOneItemArrayInFilter([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(FilteredJoinRow.Data);

			var query = table.Where(r => string.Join("-", new[] { r.A }.Where(s => s != "a")) == "");

			AssertQuery(query);
		}

		[Test]
		public void JoinOnClient([DataSources(true)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					Result = string.Join(", ", data.Select(x => x.NullableValue).Where(x => x != null))
				};

			_ = query.ToList();
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[Test]
		public void StringJoinAssociationSubqueryUpdate1([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllMySql57)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t,
					Result = t.Children.Select(ag => ag.VarcharValue).StringAggregate(" | ").ToValue(),
				};

			query.Update(
				t => t.t,
				t => new SampleClass
				{
					VarcharValue  = t.Result,
					NVarcharValue = t.Result
				});
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[Test]
		public void StringJoinAssociationSubqueryUpdate2([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse, TestProvName.AllMySql57)] string context)
		{
			var       data  = SampleClass.GenerateDataUniqueId();
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t,
					Result = string.Join(", ", t.Children!.Select(x => x.VarcharValue))
				};

			query.Update(
				t => t.t,
				t => new SampleClass
				{
					VarcharValue  = t.Result,
					NVarcharValue = t.Result
				});
		}

		// No row has Id 3, so row 3 has no children: string.Join over nothing is an empty string, not NULL.
		// Two setters read the result, so it stays a joined subquery instead of being inlined into the setter.
		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "ClickHouse.Driver.ClickHouseServerException", ErrorMessage = "Unknown expression")]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseOctonica, ErrorTypeName = "Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ErrorMessage = "Unknown expression")]
		[ActiveIssue(6641, Configuration = ProviderName.ClickHouseMySql, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "Unknown expression")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		public void StringJoinAssociationSubqueryUpdateWithoutChildren([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new SampleClass { PK = 1, Id = 2, NotNullableValue = "A", VarcharValue = "old", NVarcharValue = "old" },
				new SampleClass { PK = 2, Id = 1, NotNullableValue = "B", VarcharValue = "old", NVarcharValue = "old" },
				new SampleClass { PK = 3, Id = 0, NotNullableValue = "C", VarcharValue = "old", NVarcharValue = "old" },
			]);

			var query =
				from t in table
				select new
				{
					t,
					Result = string.Join(", ", t.ChildrenByPK.Select(c => c.NotNullableValue))
				};

			query.Update(
				r => r.t,
				r => new SampleClass
				{
					VarcharValue  = r.Result,
					NVarcharValue = r.Result
				});

			var records = table
				.OrderBy(t => t.PK)
				.ToList()
				.Select(t => $"{t.PK}:{t.VarcharValue ?? "-"}:{t.NVarcharValue ?? "-"}")
				.ToArray();

			// Oracle stores an empty string as NULL
			var empty = context.IsAnyOf(TestProvName.AllOracle) ? "-" : "";

			records.ShouldBe(["1:B:B", "2:A:A", $"3:{empty}:{empty}"]);
		}

		[ActiveIssue(6200, Configurations = [TestProvName.AllDuckDB, TestProvName.AllPostgreSQL], ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Mapping of column 'concat_ws", Details = "CONCAT_WS typed as its int first item fails to materialize '1,7,1'; measured on DuckDB and PostgreSQL 18")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6200")]
		// DuckDB and PostgreSQL: native CONCAT_WS is typed as its first (int) item and fails to materialize; SQLite (|| path) is the control
		public void StringJoinObjectItemsFirstItemNotString([IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL, TestProvName.AllSQLiteBase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => string.Join(",", new object[] { e.Id, e.Value1 - 3, e.Id }))
				.ToArray();

			result.ShouldBe(["1,7,1"]);
		}

		[ActiveIssue(6283, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException", ErrorMessage = "column \"ChildID\" must appear in the GROUP BY clause", Details = "Outer ORDER BY on the non-grouped ChildID is kept after GROUP BY; measured on DuckDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6283")]
		// DuckDB: an ORDER BY on a non-grouped column survives GROUP BY and DuckDB rejects it; SQLite is the control
		public void StringAggregateOverOrderedNonKeyColumnGroupBy([IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				orderby c.ChildID descending
				group c by c.ParentID into g
				select new
				{
					g.Key,
					S = g
						.StringAggregate(",", x => x.ChildID.ToString())
						.ToValue(),
					C = g.Count(),
				};

			var result = query.ToList();

			var expected =
				from c in Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Ids = g
						.Select(x => x.ChildID)
						.OrderBy(x => x)
						.ToArray(),
				};

			// the order of items inside the aggregated string is not asserted
			result
				.Select(r => r.Key)
				.OrderBy(k => k)
				.ShouldBe(expected.Select(e => e.Key).OrderBy(k => k));

			foreach (var r in result)
			{
				var ids = r.S
					.Split(',')
					.Select(int.Parse)
					.OrderBy(x => x)
					.ToArray();

				ids.ShouldBe(expected.Single(e => e.Key == r.Key).Ids);
				r.C.ShouldBe(ids.Length);
			}
		}

		[Table]
		sealed class AggregateOrderRow
		{
			[Column, PrimaryKey]                     public int    Id   { get; set; }
			[Column(Length = 20, CanBeNull = false)] public string Name { get; set; } = null!;

			public static readonly AggregateOrderRow[] Data =
			{
				new() { Id = 1, Name = "n1" },
				new() { Id = 2, Name = "n2" },
				new() { Id = 3, Name = "n3" },
				new() { Id = 4, Name = "n4" },
			};
		}

		// The databases the issue names as affected, without DB2, MySQL, MariaDB, Oracle and SAP HANA: there the aggregate doesn't follow
		// the order of its source in the control below either, so a fix of the issue would not show.
		[ActiveIssue(6962,
			Configurations = [TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllPostgreSQL, TestProvName.AllSQLite],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"n4,n3,n2,n1\"{1}but was",
			Details = "The names come back in ascending order. Measured on ClickHouse (three clients), DuckDB, Firebird 2.5, 3 and 5, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SQLite MS and Classic; Firebird 4 and PostgreSQL 10 to 17 were not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6962")]
		public void StringAggregateOrderBeforeOtherAggregate([IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllSQLite, TestProvName.AllFirebird, TestProvName.AllClickHouse, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(AggregateOrderRow.Data);

			var result = table
				.OrderByDescending(x => x.Id)
				.AsSubQuery()
				.GroupBy(x => 1)
				.Select(g => new
				{
					Text  = g
						.StringAggregate(",", x => x.Name)
						.ToValue(),
					Count = g.Count(),
				})
				.Single();

			result.Text.ShouldBe("n4,n3,n2,n1");
			result.Count.ShouldBe(4);
		}

		// Control for the test above, over the same providers: the other aggregate stands first.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6962")]
		public void StringAggregateOrderAfterOtherAggregate([IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllSQLite, TestProvName.AllFirebird, TestProvName.AllClickHouse, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(AggregateOrderRow.Data);

			var result = table
				.OrderByDescending(x => x.Id)
				.AsSubQuery()
				.GroupBy(x => 1)
				.Select(g => new
				{
					Count = g.Count(),
					Text  = g
						.StringAggregate(",", x => x.Name)
						.ToValue(),
				})
				.Single();

			result.Text.ShouldBe("n4,n3,n2,n1");
			result.Count.ShouldBe(4);
		}

		[ActiveIssue(6401, Configuration = TestProvName.AllOracle, ErrorTypeName = "Oracle.ManagedDataAccess.Client.OracleException", ErrorMessage = "ORA-01722", Details = "Unparenthesized Seq - :ahead after || is evaluated as (Name || Seq) - :ahead; measured on Oracle 11 Managed")]
		[ActiveIssue(6401, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "ERROR [22018]", Details = "Unparenthesized Seq - :ahead after || is evaluated as (Name || Seq) - :ahead (invalid cast, SQLSTATE 22018); measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6401")]
		// Oracle and DB2: string.Join leaves an arithmetic item as a bare operand of ||, and both group it differently; SQLite is the control
		public void StringJoinArithmeticOperandAfterString([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllSQLiteBase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var ahead     = 3;
			var reference = "a7";

			var query =
				from e in table
				where string.Join("", new object[] { e.Name!, e.Value1 - ahead }) == reference
				select e.Id;

			query
				.ToArray()
				.ShouldBe([1]);
		}

		[ActiveIssue(6492, Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Mapping of column 'Expr1000' value failed", Details = "the joined string '1,1' fails to map (FormatException on column Expr1000); measured on CI: Access LibRed")]
		[ActiveIssue(6492, Configuration = TestProvName.AllSqlCe, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "joined string of a nullable non-string item", Details = "NULL Value1 is replaced by 0 instead of an empty string; measured on SqlCe")]
		[ActiveIssue(6492, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException", ErrorMessage = "Could not convert string '' to INT32", Details = "Coalesce(Value1, '') is typed as INT32; measured on DuckDB")]
		[ActiveIssue(6492, Configuration = ProviderName.PostgreSQL18, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "invalid input syntax for type integer", Details = "Coalesce(Value1, '') is typed as integer; measured on PostgreSQL 18")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6492")]
		// The '' replacing a NULL item takes the item's type: SqlCe, DuckDB, PostgreSQL 18 and Access LibRed fail here; SQLite and native Access are reported affected but pass
		public void StringJoinNullableNonStringItem([IncludeDataSources(true, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllAccess, TestProvName.AllDuckDB, ProviderName.PostgreSQL18)] string context)
		{
			using var db = GetDataContext(context);

			// built explicitly: on .NET Framework, String.Join(string, object[]) returns "" when the first item is null
			var expected = Parent
				.Select(static p => $"{p.Value1},{p.ParentID}")
				.ToList();

			var query = db.Parent
				.Select(p => Sql.AsSql(string.Join(",", new object?[] { p.Value1, p.ParentID })));

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true, "joined string of a nullable non-string item");
		}

		#region Issue 5984

		[Table]
		sealed class JoinProbeEntity
		{
			[PrimaryKey] public int     Id     { get; set; }
			[Column]     public int     Value1 { get; set; }
			[Column]     public string? Name   { get; set; }
		}

		static readonly JoinProbeEntity[] JoinProbeData = [new JoinProbeEntity { Id = 1, Value1 = 10, Name = "a" }];

		// SQLite and Firebird bind `||` tighter than `+`, so `[Value1] + 1 || ',' || [Value1]` used to be evaluated as `[Value1] + (1 || ',' || [Value1])`
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5984")]
		public void StringJoinArithmeticFirst([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllFirebird)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => string.Join(",", new object[] { e.Value1 + 1, e.Value1 }))
				.ToArray();

			result.ShouldBe(["11,10"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5984")]
		public void StringJoinArithmeticMiddle([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllFirebird)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => string.Join(",", new object[] { e.Id, e.Value1 - 3, e.Id }))
				.ToArray();

			result.ShouldBe(["1,7,1"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5984")]
		public void StringJoinArithmeticLast([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllFirebird)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => string.Join(",", new object[] { e.Value1, e.Value1 * 2 + 1 }))
				.ToArray();

			result.ShouldBe(["10,21"]);
		}

		// Firebird binds `||` tighter than unary minus too
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5984")]
		public void StringJoinNegatedArithmeticFirst([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllFirebird)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => string.Join(",", new object[] { -(e.Value1 + 1), e.Id }))
				.ToArray();

			result.ShouldBe(["-11,1"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5984")]
		public void StringPlusArithmetic([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllFirebird)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => e.Name + (e.Value1 + 1))
				.ToArray();

			result.ShouldBe(["a11"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5984")]
		public void StringJoinPlainItems([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => string.Join(",", new object[] { e.Value1, e.Id, e.Name!.ToUpper(), e.Name + "-" + e.Id, -e.Value1 }))
				.ToArray();

			result.ShouldBe(["10,1,A,a-1,-10"]);

			// columns, literals, functions, CAST, unary minus and a nested concat must stay without parentheses
			LastQuery!.ShouldContain("[e].[Value1] || ',' || [e].[Id] || ',' || Coalesce(Upper([e].[Name]), '') || ',' || Coalesce([e].[Name], '') || '-' || CAST([e].[Id] AS NVarChar(11)) || ',' || -[e].[Value1]");
		}

		#endregion
	}
}
