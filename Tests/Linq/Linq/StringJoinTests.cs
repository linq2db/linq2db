extern alias MySqlConnector;

using System;
using System.Collections.Generic;
using System.Globalization;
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

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6200")]
		// DuckDB and PostgreSQL: the result of the native CONCAT_WS is text, not the type of its first (int) item; SQLite (|| path) is the control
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

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6492")]
		// the '' that replaces a NULL item is text, so the item is converted to text too: beside a number the server read it as 0 or refused it
		public void StringJoinNullableNonStringItem([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// Sybase reads '' as one space, Oracle as NULL
			var empty       = context.IsAnyOf(TestProvName.AllSybase) ? " " : "";
			var emptySingle = context.IsAnyOf(TestProvName.AllOracle) ? null : empty;

			// built explicitly: on .NET Framework, String.Join(string, object[]) returns "" when the first item is null
			var expected = Parent
				.Select(p => $"{p.Value1?.ToString(CultureInfo.InvariantCulture) ?? empty},{p.ParentID}")
				.ToList();

			var query = db.Parent
				.Select(p => Sql.AsSql(string.Join(",", new object?[] { p.Value1, p.ParentID })));

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true, "joined string of a nullable non-string item");

			var expectedLast = Parent
				.Select(p => $"{p.ParentID},{p.Value1?.ToString(CultureInfo.InvariantCulture) ?? empty}")
				.ToList();

			var last = db.Parent
				.Select(p => Sql.AsSql(string.Join(",", new object?[] { p.ParentID, p.Value1 })));

			last
				.ToList()
				.ShouldBe(expectedLast, ignoreOrder: true, "joined string ending with a nullable non-string item");

			var expectedSingle = Parent
				.Select(p => p.Value1?.ToString(CultureInfo.InvariantCulture) ?? emptySingle)
				.ToList();

			var single = db.Parent
				.Select(p => Sql.AsSql(string.Join(",", new object?[] { p.Value1 })));

			single
				.ToList()
				.ShouldBe(expectedSingle, ignoreOrder: true, "joined string of a single nullable non-string item");

			// the item's own ?? and the one that replaces NULL become one COALESCE of three
			var expectedCoalesced = Parent
				.Select(p => $"{(p.Value1 ?? (p.ParentID > 4 ? null : (int?)p.ParentID))?.ToString(CultureInfo.InvariantCulture) ?? empty},{p.ParentID}")
				.ToList();

			var coalesced = db.Parent
				.Select(p => Sql.AsSql(string.Join(",", new object?[] { p.Value1 ?? (p.ParentID > 4 ? null : (int?)p.ParentID), p.ParentID })));

			coalesced
				.ToList()
				.ShouldBe(expectedCoalesced, ignoreOrder: true, "joined string of a nullable ?? item");
		}

		// the only item is a scalar sub-query, which these providers type as a number
		[Test]
		public void StringJoinSingleSubQueryItem([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => Sql.AsSql(string.Join(",", new object?[] { db.Child
					.Where(c => c.ParentID == p.ParentID && c.ChildID > 20)
					.OrderBy(c => c.ChildID)
					.Select(c => (int?)c.ChildID)
					.FirstOrDefault() })));

			var expected = Parent
				.Select(p => Child
					.Where(c => c.ParentID == p.ParentID && c.ChildID > 20)
					.OrderBy(c => c.ChildID)
					.Select(c => c.ChildID.ToString(CultureInfo.InvariantCulture))
					.FirstOrDefault() ?? "")
				.ToList();

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		sealed class SingleItemTable
		{
			[PrimaryKey] public int      Id { get; set; }
			[Column]     public double   D  { get; set; }
			[Column]     public double?  DN { get; set; }
			[Column]     public decimal? MN { get; set; }
			[Column]     public Guid     G  { get; set; }
			[Column]     public Guid?    GN { get; set; }
			[Column]     public bool     B  { get; set; }
		}

		// servers format these types in their own way, so the only item is read as its type and formatted on the client
		[Test]
		public void StringJoinSingleNonIntegerItem([DataSources] string context)
		{
			var guid = new Guid("bc7b663d-0fde-4327-8f92-5d8cc3a11d11");
			var row  = new SingleItemTable { Id = 1, D = 1234567.5, DN = 1234567.5, MN = 12.5m, G = guid, GN = guid, B = true };

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable([row]);

			var result = tb
				.Select(t => new
				{
					D  = Sql.AsSql(string.Join(",", new object?[] { t.D })),
					DN = Sql.AsSql(string.Join(",", new object?[] { t.DN })),
					MN = Sql.AsSql(string.Join(",", new object?[] { t.MN })),
					G  = Sql.AsSql(string.Join(",", new object?[] { t.G })),
					GN = Sql.AsSql(string.Join(",", new object?[] { t.GN })),
					B  = Sql.AsSql(string.Join(",", new object?[] { t.B })),
				})
				.Single();

			// the scale of the column decides how many zeros follow
			var mn = decimal.Parse(result.MN, CultureInfo.InvariantCulture);

			result.D.ShouldBe("1234567.5");
			result.DN.ShouldBe("1234567.5");
			mn.ShouldBe(12.5m);
			result.G.ShouldBe(guid.ToString());
			result.GN.ShouldBe(guid.ToString());
			result.B.ShouldBe("True");
		}

		enum MappedItem { None = 0, One = 1 }

		sealed class PlusHundredConverter() : ValueConverter<int?, int?>(v => v + 100, v => v - 100, false);

		sealed class SingleMappedItemTable
		{
			[PrimaryKey]                                                           public int         Id { get; set; }
			[Column]                                                               public MappedItem? E  { get; set; }
			[Column, ValueConverter(ConverterType = typeof(PlusHundredConverter))] public int?        C  { get; set; }
		}

		// the stored number of an enum or a converted value is not its text, so it is not cast to text on the server
		// (PostgreSQL, YDB and Sybase refuse the '' beside such an item)
		[Test]
		public void StringJoinSingleMappedItem([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable([new SingleMappedItemTable { Id = 1, E = MappedItem.One, C = 5 }]);

			// one item per query: DuckDB converts a '' that two columns share before it looks at the items, and refuses it
			tb
				.Select(t => Sql.AsSql(string.Join(",", new object?[] { t.E })))
				.Single()
				.ShouldBe("One");

			tb
				.Select(t => Sql.AsSql(string.Join(",", new object?[] { t.C })))
				.Single()
				.ShouldBe("5");
		}

		[Table("NonIntegerStoredItemTable")]
		sealed class NonIntegerStoredItemTable
		{
			[PrimaryKey]                                                     public int    Id { get; set; }
			[Column(DataType = DataType.Double)]                             public int?   D  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)] public int?   M  { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)] public sbyte? S  { get; set; }
		}

		// seeds the table: several providers refuse to write an int value to a double parameter
		[Table("NonIntegerStoredItemTable")]
		sealed class NonIntegerStoredItemSource
		{
			[PrimaryKey]                        public int      Id { get; set; }
			[Column]                            public double?  D  { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal? M  { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal? S  { get; set; }
		}

		// the server writes the text of the stored type, 5.0 or 5.00, which is not the text of an int
		[Test]
		public void StringJoinSingleIntegerInNonIntegerColumn([DataSources] string context)
		{
			// Sybase reads '' as one space, Oracle as NULL
			var empty = context.IsAnyOf(TestProvName.AllSybase) ? " " : context.IsAnyOf(TestProvName.AllOracle) ? null : "";

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<NonIntegerStoredItemSource>(
			[
				new() { Id = 1, D = 5,    M = 7,    S = -3   },
				new() { Id = 2, D = null, M = null, S = null },
			]);

			var rows = db.GetTable<NonIntegerStoredItemTable>()
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					D = Sql.AsSql(string.Join(",", new object?[] { t.D })),
					M = Sql.AsSql(string.Join(",", new object?[] { t.M })),
					S = Sql.AsSql(string.Join(",", new object?[] { t.S })),
				})
				.ToArray();

			rows[0].D.ShouldBe("5");
			rows[0].M.ShouldBe("7");
			rows[0].S.ShouldBe("-3");
			rows[1].D.ShouldBe(empty);
			rows[1].M.ShouldBe(empty);
			rows[1].S.ShouldBe(empty);
		}

		[Table("LargeDecimalStoredItemTable")]
		sealed class LargeDecimalStoredItemTable
		{
			[PrimaryKey]                                          public int    Id { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 20)] public ulong? U  { get; set; }
		}

		[Table("LargeDecimalStoredItemTable")]
		sealed class LargeDecimalStoredItemSource
		{
			[PrimaryKey]                        public int      Id { get; set; }
			[Column(Precision = 20, Scale = 0)] public decimal? U  { get; set; }
		}

		// a cast to the server's decimal type would lose or refuse the digits above its default precision (these servers have a
		// DECIMAL(20), SQLite and Access do not)
		[Test]
		public void StringJoinSingleLargeUnsignedInDecimalColumn([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable([new LargeDecimalStoredItemSource { Id = 1, U = 12345678901234567890m }]);

			db.GetTable<LargeDecimalStoredItemTable>()
				.Select(t => Sql.AsSql(string.Join(",", new object?[] { t.U })))
				.Single()
				.ShouldBe("12345678901234567890");
		}

		sealed class NationalCharItemTable
		{
			[PrimaryKey]                                        public int     Id { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 1)]  public char?   C  { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 50)] public string? N  { get; set; }
		}

		// Oracle does not mix VARCHAR2 and NVARCHAR2 in the CASE that skips a NULL item, so its '' keeps the character set of the
		// first item, although the C# type of that item is not string (SQLite has no such rule)
		[Test]
		public void StringJoinNationalCharFirstItem([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<NationalCharItemTable>(
			[
				new() { Id = 1, C = 'a',  N = "b" },
				new() { Id = 2, C = null, N = "c" },
			]);

			tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(string.Join(",", new object?[] { t.C, t.N })))
				.ToArray()
				.ShouldBe(["a,b", ",c"]);

			tb
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(string.Join(",", new object?[] { t.C, t.N }.Where(x => x != null))))
				.ToArray()
				.ShouldBe(["a,b", "c"]);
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

		// YDB's AsList needs one item type, so the non-string items are converted to text first
		[Test]
		public void StringJoinOverMixedItemTypes([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(JoinProbeData);

			var result = table
				.Select(e => Sql.AsSql(string.Join(",", new object[] { e.Value1, e.Name!, e.Id })))
				.ToArray();

			result.ShouldBe(["10,a,1"]);
		}

		// YDB joins a list, whose items need one type; without a NULL item there is no COALESCE that would cast them (SQLite is the control)
		[Test]
		public void StringJoinOverFilteredMixedItemTypes([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(JoinProbeData);

			tb
				.Select(e => Sql.AsSql(string.Join(",", new object?[] { e.Value1, e.Name, e.Id }.Where(x => x != null))))
				.ToArray()
				.ShouldBe(["10,a,1"]);
		}
	}
}
