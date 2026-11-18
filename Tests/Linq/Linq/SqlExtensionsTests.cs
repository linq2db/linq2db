using System;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Remote;
using LinqToDB.SqlQuery;

using Tests.Model;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class SqlExtensionsTests : TestBase
	{
		[Table("sample_table")]
		sealed class SampleClass
		{
			[Column("id")]    public int Id    { get; set; }
			[Column("value")] public int Value { get; set; }
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName)]
		public void FieldNameTests1([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>("sample_table_temp", new[] { new SampleClass { Id = 1, Value = 2 } });
			var query = from t in table
						select new
						{
							FieldIdName1  = Sql.FieldName(t.Id),
							FieldIdName2  = Sql.FieldName(t.Id, true),
							FieldIdNameNQ = Sql.FieldName(t.Id, false),
						};

			var result = query.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.FieldIdName1, Is.EqualTo("[id]"));
				Assert.That(result.FieldIdName2, Is.EqualTo("[id]"));
				Assert.That(result.FieldIdNameNQ, Is.EqualTo("id"));
			}
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName)]
		public void FieldNameTests2([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>("sample_table_temp", new[] { new SampleClass { Id = 1, Value = 2 } });
			var query = from t in table
						select new
						{
							FieldIdName1  = Sql.FieldName(table, _ => _.Id),
							FieldIdName2  = Sql.FieldName(table, _ => _.Id, true),
							FieldIdNameNQ = Sql.FieldName(table, _ => _.Id, false),
						};

			var result = query.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.FieldIdName1, Is.EqualTo("[id]"));
				Assert.That(result.FieldIdName2, Is.EqualTo("[id]"));
				Assert.That(result.FieldIdNameNQ, Is.EqualTo("id"));

				Assert.That(Sql.FieldName(table, _ => _.Value), Is.EqualTo("[value]"));
				Assert.That(Sql.FieldName(table, _ => _.Value, true), Is.EqualTo("[value]"));
				Assert.That(Sql.FieldName(table, _ => _.Value, false), Is.EqualTo("value"));
			}
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName, Context = "SqlServer")]
		public void TableNameTests1([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>("sample_table_temp", new[] { new SampleClass { Id = 1, Value = 2 } });
			var tt = db.GetTable<SampleClass>().TableName("table_name").SchemaName("schema").DatabaseName("database");

			var query = from t in table
						select new
						{
							TableName1 = Sql.TableName(tt),
							TableName2 = Sql.TableName(tt,   Sql.TableQualification.Full),
							TableName3 = Sql.TableName(tt,   Sql.TableQualification.TableName),
							TableName4 = Sql.TableName(tt,   Sql.TableQualification.None),
							TableName_Schema   = Sql.TableName(tt,   Sql.TableQualification.SchemaName),
							TableName_Database = Sql.TableName(tt, Sql.TableQualification.DatabaseName),
						};

			var result = query.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.TableName1, Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(result.TableName2, Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(result.TableName3, Is.EqualTo("[table_name]"));
				Assert.That(result.TableName4, Is.EqualTo("table_name"));
				Assert.That(result.TableName_Schema, Is.EqualTo("[schema].[table_name]"));
				Assert.That(result.TableName_Database, Is.EqualTo("[database]..[table_name]"));
			}
		}

		[Test]
		public void TableNameTests2([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context)
		{
			using var db = GetDataContext(context);
			var tt = db.GetTable<SampleClass>().TableName("table_name").SchemaName("schema").DatabaseName("database");

			var query = from t in tt
						select new
						{
							TableName1 = Sql.TableName(t),
							TableName2 = Sql.TableName(t,   Sql.TableQualification.Full),
							TableName3 = Sql.TableName(t,   Sql.TableQualification.TableName),
							TableName4 = Sql.TableName(t,   Sql.TableQualification.None),
							TableName_Schema   = Sql.TableName(t, Sql.TableQualification.SchemaName),
							TableName_Database = Sql.TableName(t, Sql.TableQualification.DatabaseName),
						};

			BaselinesManager.LogQuery(query.ToSqlQuery().Sql);

			var ast = query.GetSelectQuery();

			string GetColumnValue(int index)
			{
				return (string)((SqlValue)ast.Select.Columns[index].Expression).Value!;
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(GetColumnValue(0), Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(GetColumnValue(1), Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(GetColumnValue(2), Is.EqualTo("[table_name]"));
				Assert.That(GetColumnValue(3), Is.EqualTo("table_name"));
				Assert.That(GetColumnValue(4), Is.EqualTo("[schema].[table_name]"));
				Assert.That(GetColumnValue(5), Is.EqualTo("[database]..[table_name]"));
			}
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName, Context = "SqlServer")]
		public void TableExprTests1([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>("sample_table_temp", new[] { new SampleClass { Id = 1, Value = 2 } });
			var tt = db.GetTable<SampleClass>().TableName("table_name").SchemaName("schema").DatabaseName("database");

			var query = from t in table
						select new
						{
							TableName1 = Sql.Expr<string>($"'{Sql.TableExpr(tt)}'"),
							TableName2 = Sql.Expr<string>($"'{Sql.TableExpr(tt,   Sql.TableQualification.Full)}'"),
							TableName3 = Sql.Expr<string>($"'{Sql.TableExpr(tt,   Sql.TableQualification.TableName)}'"),
							TableName4 = Sql.Expr<string>($"'{Sql.TableExpr(tt,   Sql.TableQualification.None)}'"),
							TableName_Schema   = Sql.Expr<string>($"'{Sql.TableExpr(tt, Sql.TableQualification.SchemaName)}'"),
							TableName_Database = Sql.Expr<string>($"'{Sql.TableExpr(tt, Sql.TableQualification.DatabaseName)}'")
						};

			var result = query.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.TableName1, Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(result.TableName2, Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(result.TableName3, Is.EqualTo("[table_name]"));
				Assert.That(result.TableName4, Is.EqualTo("table_name"));
				Assert.That(result.TableName_Schema, Is.EqualTo("[schema].[table_name]"));
				Assert.That(result.TableName_Database, Is.EqualTo("[database]..[table_name]"));
			}
		}

		[Test]
		public void TableExprTests2([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context)
		{
			using var db = GetDataContext(context);
			var tt = db.GetTable<SampleClass>().TableName("table_name").SchemaName("schema").DatabaseName("database");

			var query = from t in tt
						select new
						{
							TableName1 = Sql.TableExpr(t),
							TableName2 = Sql.TableExpr(t,   Sql.TableQualification.Full),
							TableName3 = Sql.TableExpr(t,   Sql.TableQualification.TableName),
							TableName4 = Sql.TableExpr(t,   Sql.TableQualification.None),
							TableName_Schema   = Sql.TableExpr(t, Sql.TableQualification.SchemaName),
							TableName_Database = Sql.TableExpr(t, Sql.TableQualification.DatabaseName),
						};

			BaselinesManager.LogQuery(query.ToSqlQuery().Sql);

			var ast = query.GetSelectQuery();

			string GetColumnValue(int index)
			{
				return ((SqlFragment)ast.Select.Columns[index].Expression).Expr;
			}

			using (Assert.EnterMultipleScope())
			{
				Assert.That(GetColumnValue(0), Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(GetColumnValue(1), Is.EqualTo("[database].[schema].[table_name]"));
				Assert.That(GetColumnValue(2), Is.EqualTo("[table_name]"));
				Assert.That(GetColumnValue(3), Is.EqualTo("table_name"));
				Assert.That(GetColumnValue(4), Is.EqualTo("[schema].[table_name]"));
				Assert.That(GetColumnValue(5), Is.EqualTo("[database]..[table_name]"));
			}
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName)]
		public void ExprPredicateTest([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var sampleData = new[]
			{
				new SampleClass{Id = 1, Value = 2},
				new SampleClass{Id = 3, Value = 2}
			};

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>("sample_table_temp", sampleData);
			var query = from t in table
						where Sql.Expr<bool>($"{t.Id} BETWEEN {new DataParameter("z", 0, DataType.Int32)} AND {Sql.FieldExpr(t.Value)}")
						select t;

			Assert.That(query.Count(), Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_FormatChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>("sample_table_temp", new[] { new SampleClass { Id = 1 }, new SampleClass { Id = 2 } });

			IQueryable<int> Query(string sql) =>
				from t in table
				where t.Id == Sql.Expr<int>(FormattableStringFactory.Create(sql))
				select t.Id;

			Query("1")
				.ToArray()
				.ShouldBe([1]);

			Query("2")
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_RawSqlString_ArgumentsChange([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<SampleClass>("sample_table_temp", new[] { new SampleClass { Id = 1 }, new SampleClass { Id = 2 } });

			IQueryable<int> Query(params object[] arguments) =>
				from t in table
				where t.Id == Sql.Expr<int>("{0}", arguments)
				select t.Id;

			Query(1)
				.ToArray()
				.ShouldBe([1]);

			Query(2L)
				.ToArray()
				.ShouldBe([2]);

			Query(1, 3)
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_Compiled_Interpolated_BuildsOnce([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, int id) =>
				dc.GetTable<Model.Person>()
					.Where(p => p.ID == Sql.Expr<int>($"{id}"))
					.Select(p => p.ID));

			var query1 = query(db, 1);
			query1.ToArray().ShouldBe([1]);

			var query2 = query(db, 2);
			query2.ToArray().ShouldBe([2]);

			query2.GetCompiledQueryInfo().ShouldBeSameAs(query1.GetCompiledQueryInfo());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_Compiled_CapturedArgumentArray([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool reassign)
		{
			using var db = GetDataConnection(context);

			var args = new object[] { 1 };

			var query = CompiledQuery.Compile((IDataContext dc) =>
				dc.GetTable<Model.Person>()
					.Where(p => p.ID == Sql.Expr<int>("{0}", args))
					.Select(p => p.ID));

			query(db)
				.ToArray()
				.ShouldBe([1]);

			if (reassign)
				args = [2];
			else
				args[0] = 2;

			query(db)
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_Compiled_ArgumentArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, object?[] args) =>
				dc.GetTable<Model.Person>()
					.Where(p => p.ID == Sql.Expr<int?>("{0}", args!))
					.Select(p => p.ID));

			var query1 = query(db, [1]);

			query1
				.ToArray()
				.ShouldBe([1]);

			query(db, [null])
				.ToArray()
				.ShouldBeEmpty();

			query(db, [2])
				.ToArray()
				.ShouldBe([2]);

			var query4 = query(db, [1]);

			query4
				.ToArray()
				.ShouldBe([1]);

			query4
				.GetCompiledQueryInfo()
				.ShouldBeSameAs(query1.GetCompiledQueryInfo());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_Compiled_CapturedArgumentArray_Null([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var args = new object?[] { null };

			var query = CompiledQuery.Compile((IDataContext dc) =>
				dc.GetTable<Model.Person>()
					.Where(p => p.ID == Sql.Expr<int?>("{0}", args!))
					.Select(p => p.ID));

			// Nothing keys the build on a captured array, so a null element must not be baked into it.
			// Like master, the first call cannot translate it.
			var firstCallFailed = false;

			try
			{
				query(db).ToArray();
			}
			catch (LinqToDBException)
			{
				firstCallFailed = true;
			}

			args[0] = 2;

			query(db)
				.ToArray()
				.ShouldBe([2]);

			firstCallFailed.ShouldBeTrue();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_Compiled_CapturedFormattable_Null([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			FormattableString fs = $"COALESCE({(int?)null}, {2})";

			var query = CompiledQuery.Compile((IDataContext dc) =>
				dc.GetTable<Model.Person>()
					.Where(p => p.ID == Sql.Expr<int>(fs))
					.Select(p => p.ID));

			query(db)
				.ToArray()
				.ShouldBe([2]);

			query(db)
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void Expr_Captured_AfterRowReference([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			db.Person
				.Where(p => p.ID == Sql.Expr<int>($"{p.ID}"))
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([1, 2, 3, 4]);

			FormattableString sql = $"{2}";

			db.Person
				.Where(p => p.ID == Sql.Expr<int>(sql))
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000"), QueryCacheTest]
		public void Expr_Captured_ArgumentChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FormattableString sql) =>
				from p in db.Person
				where p.ID == Sql.Expr<int>(sql)
				select p.ID;

			Query($"{1}")
				.ToArray()
				.ShouldBe([1]);

			var query  = Query($"{2}");
			var misses = query.GetCacheMissCount();

			query.ToArray().ShouldBe([2]);
			query.GetCacheMissCount().ShouldBe(misses);

			Query($"{1}")
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5857"), QueryCacheTest]
		public void Expr_Interpolated_ArgumentChanges_Cached([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int value) =>
				db.Person
					.Where(p => p.ID == 1)
					.Select(_ => Sql.Expr<int>($"{value}"));

			Query(1)
				.ToArray()
				.ShouldBe([1]);

			var query  = Query(2);
			var misses = query.GetCacheMissCount();

			query.ToArray().ShouldBe([2]);
			query.GetCacheMissCount().ShouldBe(misses);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void SqlQueryDependent_ObjectsEqual_FormattableString()
		{
			var attribute = new SqlQueryDependentAttribute();

			FormattableString value1      = $"SELECT {1}";
			FormattableString sameValue1  = $"SELECT {1}";
			FormattableString value2      = $"SELECT {2}";
			FormattableString otherFormat = $"SELECT {1} + 0";

			attribute.ObjectsEqual(value1, sameValue1) .ShouldBeTrue();
			attribute.ObjectsEqual(value1, value2)     .ShouldBeFalse();
			attribute.ObjectsEqual(value1, otherFormat).ShouldBeFalse();
		}

		sealed class InlineFormatBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var sql = builder.GetValue<FormattableString>("sql");
				builder.ResultExpression = new SqlExpression(builder.Mapping.GetDbDataType(typeof(int)), sql.ToString(CultureInfo.InvariantCulture), Precedence.Primary);
			}
		}

		[Sql.Extension("", BuilderType = typeof(InlineFormatBuilder), ServerSideOnly = true)]
		static int InlineFormat([SqlQueryDependent] FormattableString sql) => throw new ServerSideOnlyException(nameof(InlineFormat));

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void CustomExtension_DependentFormattableString_ArgumentChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			int[] Query(int value) =>
				db.Person
					.Where(p => p.ID == 1)
					.Select(_ => InlineFormat($"{value}"))
					.ToArray();

			Query(1).ShouldBe([1]);
			Query(2).ShouldBe([2]);
			Query(1).ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void CustomExtension_DependentFormattableString_Compiled([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((IDataContext dc, int value) =>
				dc.GetTable<Person>()
					.Where(p => p.ID == 1)
					.Select(_ => InlineFormat($"{value}")));

			query(db, 1)
				.ToArray()
				.ShouldBe([1]);

			query(db, 2)
				.ToArray()
				.ShouldBe([2]);

			query(db, 1)
				.ToArray()
				.ShouldBe([1]);
		}

		public class FreeTextKey<T>
		{
			public T   Key = default!;
			public int Rank;
		}

		[Test]
		public void FreeTextTableTest([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context)
		{
			using var db = GetDataContext(context);
			var table = db.GetTable<SampleClass>().TableName("table_name").SchemaName("schema").DatabaseName("database");

			var queryText = "some query text";

			var query1 = from t in table
						 from ft in db.FromSql<FreeTextKey<int>>(
							$"FREETEXTTABLE({Sql.TableExpr(t)}, {Sql.FieldExpr(table, f => f.Value)}, {queryText})")
						.InnerJoin(ft => ft.Key == t.Id)
						 select t;

			var query1Str = query1.ToSqlQuery().Sql;

			BaselinesManager.LogQuery(query1Str);

			var query2 = from t in table
						 from ft in db.FromSql<FreeTextKey<int>>(
							$"FREETEXTTABLE({Sql.TableExpr(t)}, {Sql.FieldExpr(t.Value)}, {queryText})")
						.InnerJoin(ft => ft.Key == t.Id)
						 select t;

			var query2Str = query2.ToSqlQuery().Sql;

			BaselinesManager.LogQuery(query2Str);

			var query3 = db.FromSql<FreeTextKey<int>>(
					$"FREETEXTTABLE({Sql.TableExpr(table)}, {Sql.FieldExpr(table, t => t.Value)}, {queryText})");

			var query3Str = query3.ToSqlQuery().Sql;

			BaselinesManager.LogQuery(query3Str);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(query1Str, Does.Contain("FREETEXTTABLE([database].[schema].[table_name], [value],"));
				Assert.That(query2Str, Does.Contain("FREETEXTTABLE([database].[schema].[table_name], [value],"));
				Assert.That(query3Str, Does.Contain("FREETEXTTABLE([database].[schema].[table_name], [value],"));
			}
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "SQLite")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "PostgreSQL")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "SqlServer")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "Oracle")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "DuckDB")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "Firebird")]
		public void TestSqlCollate1(
			[DataSources(
				ProviderName.SqlCe,
				TestProvName.AllYdb,
				TestProvName.AllClickHouse,
				TestProvName.AllAccess,
				TestProvName.AllSapHana,
				TestProvName.AllOracle11,
				TestProvName.AllInformix,
				TestProvName.AllSybase)]
			string context)
		{
			var collation = TestUtils.GetValidCollationName(GetProviderName(context, out _));

			using var db = GetDataContext(context);
			db.Person.OrderBy(_ => "1" + Sql.Collate(_.FirstName, collation) + "2").ToList();
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "SQLite")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "PostgreSQL")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "SqlServer")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "Oracle")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "DuckDB")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression, Context = "Firebird")]
		public void TestSqlCollate2(
			[DataSources(
				ProviderName.SqlCe,
				TestProvName.AllYdb,
				TestProvName.AllClickHouse,
				TestProvName.AllAccess,
				TestProvName.AllSapHana,
				TestProvName.AllOracle11,
				TestProvName.AllInformix,
				TestProvName.AllSybase)]
			string context)
		{
			var collation = TestUtils.GetValidCollationName(GetProviderName(context, out _));

			using var db = GetDataContext(context);
			db.Person.Select(_ => new { CollatedName = "1" + Sql.Collate(_.FirstName, collation) + "2" }).ToList();
		}
	}
}
