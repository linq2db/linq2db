using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Remote;
using LinqToDB.SqlQuery;
using LinqToDB.Tools.Comparers;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class FromSqlTests : TestBase
	{
		[Table(Name = "sample_class")]
		sealed class SampleClass
		{
			[Column("id"), PrimaryKey]
			public int Id    { get; set; }

			[Column("value", Length = 50)]
			public string? Value { get; set; }

			public SomeOtherClass? AssociatedOne { get; set; }
		}

		[Table(Name = "sample_other_class")]
		sealed class SomeOtherClass
		{
			[Column("id")]
			public int Id       { get; set; }

			[Column("parent_id")]
			public int ParentId { get; set; }

			[Column("value", Length = 50)]
			public string? Value { get; set; }
		}

		static SampleClass[] GenerateTestData()
		{
			return Enumerable.Range(1, 20).Select(i => new SampleClass {Id = i, Value = "Str_" + i}).ToArray();
		}

		sealed class ToTableName<T> : IToSqlConverter
			where T : notnull
		{
			public ToTableName(ITable<T> table)
			{
				_table = table;
			}

			readonly ITable<T> _table;

			public ISqlExpression ToSql(object value)
			{
				return new SqlTable(MappingSchema.Default.GetEntityDescriptor(typeof(T)))
				{
					TableName = new (_table.TableName)
				};
			}
		}

		ToTableName<T> GetName<T>(ITable<T> table)
			where T : notnull
		{
			return new ToTableName<T>(table);
		}

		sealed class ToColumnName : IToSqlConverter
		{
			public ToColumnName(string columnName)
			{
				_columnName = columnName;
			}

			readonly string _columnName;

			public ISqlExpression ToSql(object value)
			{
				return new SqlField(_columnName, _columnName);
			}
		}

		IToSqlConverter GetColumn(string columnName)
		{
			return new ToColumnName(columnName);
		}

		[Test]
		public void TestFormattable([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 5;

			var query = db.FromSql<SampleClass>($"SELECT * FROM {GetName(table)} where {GetColumn("id")} >= {startId} and {GetColumn("id")} < {endId}");
			var projection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		[Test]
		public void TestFormattable2([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 5;

			var query = db.FromSql<SampleClass>(
					$"SELECT * FROM {GetName(table)} where {GetColumn("id")} >= {new DataParameter("startId", startId, DataType.Int64)} and {GetColumn("id")} < {endId}");
			var projection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		[Test]
		public void TestFormattableSameParam([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 5;

			var startIdParam = new DataParameter("startId", startId, DataType.Int64);
			var query = db.FromSql<SampleClass>($"SELECT * FROM {GetName(table)} where {GetColumn("id")} >= {startIdParam} and {GetColumn("id")} < {endId}");
			var queryWithProjection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id });

			var projection = queryWithProjection.OrderBy(_ => _.Id).ToArray();

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		[Test]
		public void TestFormattableInExpr([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 5;

			var query =
					from t in table
					from s in db.FromSql<SampleClass>($"SELECT * FROM {GetName(table)} where {GetColumn("id")} >= {startId} and {GetColumn("id")} < {endId}").InnerJoin(s => s.Id == t.Id)
					select s;

			var projection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		[Test]
		public void TestFormattableInExpr2([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 5;

			var query =
					from t in table
					from s in db.FromSql<SampleClass>($"SELECT * FROM {GetName(table)} where {GetColumn("id")} >= {new DataParameter("startId", startId, DataType.Int64)} and {GetColumn("id")} < {endId}").InnerJoin(s => s.Id == t.Id)
					select s;

			var projection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		[Test, QueryCacheTest]
		public void TestParameters([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(1, 2)] int iteration, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 5;

			var query = db.FromSql<SampleClass>("SELECT * FROM\n{0}\nwhere {3} >= {1} and {3} < {2}",
					GetName(table), new DataParameter("startId", startId, DataType.Int64), endId, GetColumn("id"));

			var save = query.GetCacheMissCount();

			var projection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			if (iteration > 1)
			{
				query.GetCacheMissCount().ShouldBe(save);
			}

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		[Test]
		public void TestParametersInExpr([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 1;

			var query =
					from t in table
					from s in db.FromSql<SampleClass>("SELECT * FROM {0} where {3} >= {1} and {3} < {2}",
						GetName(table), new DataParameter("startId", startId, DataType.Int64), endId, GetColumn("id")).InnerJoin(s => s.Id == t.Id)
					select s;

			var projection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		[Test]
		public void TestParametersInExpr2([DataSources(ProviderName.DB2, TestProvName.AllSapHana)] string context, [Values(14, 15)] int endId)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			int startId = 5;

			var parameters = new object[] { GetName(table), new DataParameter("startId", startId, DataType.Int64), endId, GetColumn("id") };

			var query =
					from t in table
					from s in db.FromSql<SampleClass>("SELECT * FROM {0} where {3} >= {1} and {3} < {2}", parameters).InnerJoin(s => s.Id == t.Id)
					select s;

			var projection = query
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			var expected = table
					.Where(t => t.Id >= startId && t.Id < endId)
					.Where(c => c.Id > 10)
					.Select(c => new { c.Value, c.Id })
					.OrderBy(_ => _.Id)
					.ToArray();

			Assert.That(projection, Is.EqualTo(expected));
		}

		private const string someGeneratedSqlString = "SELECT * FROM sample_other_class where parent_id = {0} and id >= {1}";

		[Test]
		public void TestAssociation(
			[IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context,
			[Values(14, 15)] int startId
		)
		{
			var ms = new MappingSchema();

			var idFilter = 1;

			new FluentMappingBuilder(ms)
				.Entity<SampleClass>()
				.Association(x => x.AssociatedOne,
					(x, db) => db.FromSql<SomeOtherClass>(someGeneratedSqlString, x.Id, idFilter))
				.Build();

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(GenerateTestData());
			using var __    = db.CreateLocalTable<SomeOtherClass>();

			var query =
				from t in table
				select new
				{
					t.Id,
					t.AssociatedOne
				};

			_ = query.ToArray();
		}

		[Test]
		public void FluentMappingTest([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context)
		{
			Run();
			Run();

			void Run()
			{
				var ms = new MappingSchema();

				var idFilter = 1;

				new FluentMappingBuilder(ms)
					.Entity<SampleClass>()
						.Association(x => x.AssociatedOne, (x, db) => db.FromSql<SomeOtherClass>(someGeneratedSqlString, x.Id, idFilter))
					.Build();

				using var db    = GetDataContext(context, ms);
				using var table = db.CreateLocalTable(GenerateTestData());
				using var __    = db.CreateLocalTable<SomeOtherClass>();

				var query =
					from t in table
					select new
					{
						t.Id,
						t.AssociatedOne
					};

				_ = query.ToArray();
			}
		}

		[Test]
		public void TestTableValueFunction(
			[IncludeDataSources(true, TestProvName.AllSqlServer2008Plus)] string context,
			[Values(0, 1)] int offset)
		{
			using var db = GetDataContext(context);
			var query =
					from t in db.Child
					from p in db.FromSql<Parent>($"GetParentByID({t.ParentID + offset})")
					select new
					{
						t,
						p
					};

			var expected =
					from t in db.Child
					from p in db.Parent.Where(p => p.ParentID == t.ParentID + offset)
					select new
					{
						t,
						p
					};

			AreEqual(expected, query);
		}

		[Test]
		public void TestScalarSubquery(
			[IncludeDataSources(true, TestProvName.AllPostgreSQL93Plus)]
			string context)
		{
			using var db = GetDataContext(context);
			// ::text hint needed for pgsql < 10
			var query =
					from c in db.SelectQuery(() => "hello world")
					from s in db.FromSqlScalar<string>($"regexp_split_to_table({c}::text, E'\\\\s+') {Sql.AliasExpr()}")
					select s;
			var result = query.ToArray();
			var expected = new[] { "hello", "world" };
			AreEqual(expected, result);
		}

		public class UnnestEnvelope<T>
		{
			[Column("value")]
			public T Value = default!;
			[Column("index")]
			public int Index;
		}

		[ExpressionMethod(nameof(UnnestWithOrdinalityImpl))]
		static IQueryable<UnnestEnvelope<TValue>> UnnestWithOrdinality<TValue>(IDataContext db, TValue[] member)
			=> db.FromSql<UnnestEnvelope<TValue>>($"unnest({member}) with ordinality {Sql.AliasExpr()} (value, index)");

		static Expression<Func<IDataContext, TValue[], IQueryable<UnnestEnvelope<TValue>>>> UnnestWithOrdinalityImpl<TValue>()
			=> (db, member) => db.FromSql<UnnestEnvelope<TValue>>($"unnest({member}) with ordinality {Sql.AliasExpr()} (value, index)");

		[Sql.Expression("{0}", ServerSideOnly = true, Precedence = Precedence.Primary)]
		static T AsTyped<T>(string str)
		{
			throw new ServerSideOnlyException(nameof(AsTyped));
		}

		[Test]
		public void TestUnnest(
			// `with ordinality` added to pgsql 9.4
			[IncludeDataSources(true, TestProvName.AllPostgreSQL95Plus)]
			string context)
		{
			using var db = GetDataContext(context);
			var query =
					from c in db.SelectQuery(() => Sql.Expr<int[]>("ARRAY[1,2]::int[]"))
					from s in db.FromSql<UnnestEnvelope<int>>($"unnest({c}) with ordinality {Sql.AliasExpr()} (value, index)")
					select s.Value;
			var result = query.ToArray();
			var expected = new []{1, 2};
			AreEqual(expected, result);
		}

		[Test]
		public void TestUnnestFunction(
			// `with ordinality` added to pgsql 9.4
			[IncludeDataSources(true, TestProvName.AllPostgreSQL95Plus)]
			string context)
		{
			using var db = GetDataContext(context);
			var query =
					from c in db.SelectQuery(() => Sql.Expr<int[]>("ARRAY[10,20]::int[]"))
					from s in UnnestWithOrdinality(db, c)
					select s;
			var result = query.ToArray();
			var expected = new[]
				{
					new UnnestEnvelope<int> { Value = 10, Index = 1 }, new UnnestEnvelope<int> { Value = 20, Index = 2 }
				};

			AreEqual(expected, result, ComparerBuilder.GetEqualityComparer<UnnestEnvelope<int>>());
		}

		class StringSplitTable
		{
			[Column("value")] public string Value { get; set; } = default!;
		}

		[Test, QueryCacheTest]
		public void TestSplitStringParametrized(
			[IncludeDataSources(true, TestProvName.AllSqlServer2016Plus)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var values = iteration == 1
					? "a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q,r,s,t,u,v,w,x,y,z"
					: "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20";

			var query  = db.FromSql<StringSplitTable>($"STRING_SPLIT({values},',')").Select(x => x.Value);

			var cacheMissCount = query.GetCacheMissCount();

			var result = query.ToArray();

			var expectedValues = values.Split(',').Select(x => x.Trim()).ToArray();

			AreEqual(expectedValues, result);

			if (iteration > 1)
			{
				query.GetCacheMissCount().ShouldBe(cacheMissCount);
			}

			query.GetSelectQuery().HasQueryParameter().ShouldBeTrue();
		}

		[Test, QueryCacheTest]
		public void TestSplitStringParametrizedExplicitParameter(
			[IncludeDataSources(true, TestProvName.AllSqlServer2016Plus)]
			string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			var values = iteration == 1
					? "a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q,r,s,t,u,v,w,x,y,z"
					: "1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20";

			var query = db.FromSql<StringSplitTable>($"STRING_SPLIT({new DataParameter("p", values, DataType.VarChar)},',')").Select(x => x.Value);

			var cacheMissCount = query.GetCacheMissCount();

			var result = query.ToArray();

			var expectedValues = values.Split(',').Select(x => x.Trim()).ToArray();

			AreEqual(expectedValues, result);

			if (iteration > 1)
			{
				query.GetCacheMissCount().ShouldBe(cacheMissCount);
			}

			query.GetSelectQuery().HasQueryParameter().ShouldBeTrue();
		}

		[Test]
		public void TestInvaildAliasExprUsage(
			[IncludeDataSources(TestProvName.AllPostgreSQL15Minus)]
			string context)
		{
			using var db = GetDataContext(context);
			var query =
					from c in db.FromSql<int>($"select {1} {Sql.AliasExpr()}")
					select c;

			// Sql.AliasExpr() placed where it cannot become a table alias produces invalid SQL that the
			// database rejects (there is no build-time validation for placeholder position in raw SQL).
			// Fully-qualified: the test-local Tests.Should type shadows Shouldly.Should here.
			Shouldly.Should.Throw<Npgsql.PostgresException>(() => query.ToArray());
		}

		[Test, QueryCacheTest]
		public void TestQueryCaching_Interpolated_DataParameter([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			var qry1 = GetQuery(1, 114);
			var qry2 = GetQuery(1, 115);

			var expr1 = (IQueryExpressions)new RuntimeExpressionsContainer(qry1.Expression);
			var expr2 = (IQueryExpressions)new RuntimeExpressionsContainer(qry2.Expression);

			var query1 = Query<SampleClass>.GetQuery(db, ref expr1, out _);
			var query2 = Query<SampleClass>.GetQuery(db, ref expr2, out _);

			Assert.That(ReferenceEquals(query1, query2), Is.True);

			IQueryable<SampleClass> GetQuery(int startId, int endId)
			{
				return db.FromSql<SampleClass>(
					$"SELECT * FROM {GetName(table)} where id >= {DataParameter.Int32("startId", startId)} and id < {DataParameter.Int32("endId", endId)}");
			}
		}

		[Test, QueryCacheTest]
		public void TestQueryCaching_Interpolated_ValueParameter([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			var qry1 = GetQuery(1, 114);
			var qry2 = GetQuery(1, 115);

			var expr1 = (IQueryExpressions)new RuntimeExpressionsContainer(qry1.Expression);
			var expr2 = (IQueryExpressions)new RuntimeExpressionsContainer(qry2.Expression);

			var query1 = Query<SampleClass>.GetQuery(db, ref expr1, out _);
			var query2 = Query<SampleClass>.GetQuery(db, ref expr2, out _);

			Assert.That(ReferenceEquals(query1, query2), Is.True);

			IQueryable<SampleClass> GetQuery(int startId, int endId)
			{
				return db.FromSql<SampleClass>(
					$"SELECT * FROM {GetName(table)} where id >= {DataParameter.Int32("startId", startId)} and id < {endId}");
			}
		}

		[Test, QueryCacheTest]
		public void TestQueryCaching_InterpolatedCache_BySqlExpressionParameter([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable(GenerateTestData());
			using var table2 = db.CreateLocalTable<SomeOtherClass>();
			var qry1 = GetQuery(table1, 1, 114);
			var qry2 = GetQuery(table2, 1, 115);

			var expr1 = (IQueryExpressions)new RuntimeExpressionsContainer(qry1.Expression);
			var expr2 = (IQueryExpressions)new RuntimeExpressionsContainer(qry2.Expression);

			var query1 = Query<SampleClass>.GetQuery(db, ref expr1, out _);
			var query2 = Query<SampleClass>.GetQuery(db, ref expr2, out _);

			Assert.That(ReferenceEquals(query1, query2), Is.False);

			IQueryable<SampleClass> GetQuery<T>(ITable<T> table, int startId, int endId)
				where T : notnull
			{
				return db.FromSql<SampleClass>(
					$"SELECT * FROM {GetName(table)} where id >= {DataParameter.Int32("startId", startId)} and id < {DataParameter.Int32("endId", endId)}");
			}
		}

		[Test, QueryCacheTest]
		public void TestQueryCaching_Format_DataParameter([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			var qry1 = GetQuery(1, 114);
			var qry2 = GetQuery(1, 115);

			var expr1 = (IQueryExpressions)new RuntimeExpressionsContainer(qry1.Expression);
			var expr2 = (IQueryExpressions)new RuntimeExpressionsContainer(qry2.Expression);

			var query1 = Query<SampleClass>.GetQuery(db, ref expr1, out _);
			var query2 = Query<SampleClass>.GetQuery(db, ref expr2, out _);

			Assert.That(ReferenceEquals(query1, query2), Is.True);

			IQueryable<SampleClass> GetQuery(int startId, int endId)
			{
				return db.FromSql<SampleClass>(
					"SELECT * FROM {0} where id >= {1} and id < {2}",
					GetName(table),
					DataParameter.Int32("startId", startId),
					DataParameter.Int32("endId", endId));
			}
		}

		[Test, QueryCacheTest]
		public void TestQueryCaching_Format_ValueParameter([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(GenerateTestData());
			var qry1 = GetQuery(1, 114);
			var qry2 = GetQuery(1, 115);

			var expr1 = (IQueryExpressions)new RuntimeExpressionsContainer(qry1.Expression);
			var expr2 = (IQueryExpressions)new RuntimeExpressionsContainer(qry2.Expression);

			var query1 = Query<SampleClass>.GetQuery(db, ref expr1, out _);
			var query2 = Query<SampleClass>.GetQuery(db, ref expr2, out _);

			Assert.That(ReferenceEquals(query1, query2), Is.True);

			IQueryable<SampleClass> GetQuery(int startId, int endId)
			{
				return db.FromSql<SampleClass>(
					"SELECT * FROM {0} where id >= {1} and id < {2}",
					GetName(table),
					DataParameter.Int32("startId", startId),
					endId);
			}
		}

		[Test, QueryCacheTest]
		public void TestQueryCaching_Format_BySqlExpressionParameter([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable(GenerateTestData());
			using var table2 = db.CreateLocalTable<SomeOtherClass>();
			var qry1 = GetQuery(table1, 1, 114);
			var qry2 = GetQuery(table2, 1, 115);

			var expr1 = (IQueryExpressions)new RuntimeExpressionsContainer(qry1.Expression);
			var expr2 = (IQueryExpressions)new RuntimeExpressionsContainer(qry2.Expression);

			var query1 = Query<SampleClass>.GetQuery(db, ref expr1, out _);
			var query2 = Query<SampleClass>.GetQuery(db, ref expr2, out _);

			Assert.That(ReferenceEquals(query1, query2), Is.False);

			IQueryable<SampleClass> GetQuery<T>(ITable<T> table, int startId, int endId)
				where T : notnull
			{
				return db.FromSql<SampleClass>(
					"SELECT * FROM {0} where id >= {1} and id < {2}",
					GetName(table),
					new DataParameter("startId", startId, DataType.Int32),
					new DataParameter("endId", endId, DataType.Int32));
			}
		}

		sealed class Scalar<T>
		{
			public T Value1 = default!;
		}

		sealed class Values<T>
		{
			public T Value1 = default!;
			public T Value2 = default!;
		}

		[Test]
		public void TestQueryCaching_ByParameter_Interpolation1([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null);
			Test(1);
			Test(null);
			Test(2);
			Test(3);

			void Test(int? value)
			{
				var res = db.FromSql<Scalar<int?>>($"SELECT {new DataParameter("value", value, DataType.Int32)} as Value1 /*TestQueryCaching_ByParameter_Interpolation1*/").ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				Assert.That(res[0].Value1, Is.EqualTo(value));
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Formatted1([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null);
			Test(1);
			Test(null);
			Test(2);
			Test(3);

			void Test(int? value)
			{
				var res = db.FromSql<Scalar<int?>>("SELECT {0} as Value1 /*TestQueryCaching_ByParameter_Formatted1*/", new DataParameter("value", value, DataType.Int32)).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				Assert.That(res[0].Value1, Is.EqualTo(value));
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Interpolation2([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null, null);
			Test(1, 2);
			Test(null, 2);
			Test(2, null);
			Test(3, 3);

			void Test(int? value1, int? value2)
			{
				var res = db.FromSql<Values<int?>>($"SELECT {new DataParameter("value1", value1, DataType.Int32)} as Value1, {new DataParameter("value2", value2, DataType.Int32)} as Value2 /*TestQueryCaching_ByParameter_Interpolation2*/").ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Value1, Is.EqualTo(value1));
					Assert.That(res[0].Value2, Is.EqualTo(value2));
				}
			}
		}

		[Test, QueryCacheTest]
		public void TestQueryCaching_ByParameter_Formatted2([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null, null);

			var saveCount = Query<Values<int?>>.CacheMissCount;

			Test(1, 2);
			Test(null, 2);
			Test(2, null);
			Test(3, 3);

			Query<Values<int?>>.CacheMissCount.ShouldBe(saveCount);

			void Test(int? value1, int? value2)
			{
				var res = db.FromSql<Values<int?>>("SELECT {0} as Value1, {1} as Value2 /*TestQueryCaching_ByParameter_Formatted2*/", new DataParameter("value1", value1, DataType.Int32), new DataParameter("value2", value2, DataType.Int32)).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Value1, Is.EqualTo(value1));
					Assert.That(res[0].Value2, Is.EqualTo(value2));
				}
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Formatted21([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null, null);
			Test(1, 2);
			Test(null, 2);
			Test(2, null);
			Test(3, 3);

			void Test(int? value1, int? value2)
			{
				var res = db.FromSql<Values<int?>>("SELECT {0} as Value1, {1} as Value2 /*TestQueryCaching_ByParameter_Formatted21*/", new object?[] { new DataParameter("value1", value1, DataType.Int32), new DataParameter("value2", value2, DataType.Int32) }).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Value1, Is.EqualTo(value1));
					Assert.That(res[0].Value2, Is.EqualTo(value2));
				}
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Interpolation3([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null);
			Test(1);
			Test(null);
			Test(2);
			Test(3);

			void Test(int? value)
			{
				var p = new DataParameter("value", value, DataType.Int32);
				var res = db.FromSql<Scalar<int?>>($"SELECT {p} as Value1 /*TestQueryCaching_ByParameter_Interpolation3*/").ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				Assert.That(res[0].Value1, Is.EqualTo(value));
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Formatted3([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null);
			Test(1);
			Test(null);
			Test(2);
			Test(3);

			void Test(int? value)
			{
				var p = new DataParameter("value", value, DataType.Int32);
				var res = db.FromSql<Scalar<int?>>("SELECT {0} as Value1 /*TestQueryCaching_ByParameter_Formatted3*/", p).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				Assert.That(res[0].Value1, Is.EqualTo(value));
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Interpolation4([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null);
			Test(1);
			Test(null);
			Test(2);
			Test(3);

			void Test(int? value)
			{
				var p = new DataParameter("value", value, DataType.Int32);
				var res = db.FromSql<Scalar<int?>>($"SELECT {null} as Value1 /*TestQueryCaching_ByParameter_Interpolation4*/").ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				Assert.That(res[0].Value1, Is.Null);
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Formatted4([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null);
			Test(1);
			Test(null);
			Test(2);
			Test(3);

			void Test(int? value)
			{
				var p = new DataParameter("value", value, DataType.Int32);
				var res = db.FromSql<Scalar<int?>>("SELECT {0} as Value1 /*TestQueryCaching_ByParameter_Formatted4*/", new object?[] { null }).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				Assert.That(res[0].Value1, Is.Null);
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Interpolation5([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null, null);
			Test(1, 2);
			Test(null, 2);
			Test(2, null);
			Test(3, 3);

			void Test(int? value1, int? value2)
			{
				var res = db.FromSql<Values<int?>>($"SELECT {value1} as Value1, {value2} as Value2 /*TestQueryCaching_ByParameter_Interpolation5*/").ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Value1, Is.EqualTo(value1));
					Assert.That(res[0].Value2, Is.EqualTo(value2));
				}
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Formatted5([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null, null);
			Test(1, 2);
			Test(null, 2);
			Test(2, null);
			Test(3, 3);

			void Test(int? value1, int? value2)
			{
				var res = db.FromSql<Values<int?>>("SELECT {0} as Value1, {1} as Value2 /*TestQueryCaching_ByParameter_Formatted5*/", value1, value2).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Value1, Is.EqualTo(value1));
					Assert.That(res[0].Value2, Is.EqualTo(value2));
				}
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Formatted51([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			using var db = GetDataContext(context);
			Test(null, null);
			Test(1, 2);
			Test(null, 2);
			Test(2, null);
			Test(3, 3);

			void Test(int? value1, int? value2)
			{
				var res = db.FromSql<Values<int?>>("SELECT {0} as Value1, {1} as Value2 /*TestQueryCaching_ByParameter_Formatted51*/", new object?[] { value1, value2 }).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Value1, Is.EqualTo(value1));
					Assert.That(res[0].Value2, Is.EqualTo(value2));
				}
			}
		}

		[Test]
		public void TestQueryCaching_ByParameter_Formatted52([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			// important: comment added to avoid use of cached query from other test
			var sql = "SELECT {0} as Value1, {1} as Value2 /*TestQueryCaching_ByParameter_Formatted52*/";

			using var db = GetDataContext(context);
			Test(null, null);
			Test(1, 2);
			Test(null, 2);
			Test(2, null);
			Test(3, 3);

			void Test(int? value1, int? value2)
			{
				var res = db.FromSql<Values<int?>>(sql, new object?[] { value1, value2 }).ToArray();
				Assert.That(res, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Value1, Is.EqualTo(value1));
					Assert.That(res[0].Value2, Is.EqualTo(value2));
				}
			}
		}

		static string QuoteTableName(string tableName, string context)
		{
			if (context.IsAnyOf(TestProvName.AllPostgreSQL, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllFirebird, TestProvName.AllDB2))
				return "\"" + tableName + "\"";
			return tableName;
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void TestBasicScalarQuery([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var tableName = "Person";

			tableName = QuoteTableName(tableName, context);

			// YDB uses backtick identifier quoting; ANSI double-quote is read as a string literal there.
			var alias          = context.IsAnyOf(TestProvName.AllYdb) ? "`value`" : "\"value\"";
			var sql            = $"SELECT 1 AS {alias} FROM {tableName}";
			var formattableSql = FormattableStringFactory.Create(sql);

			var query =
				from p in db.Person
				from s in db.FromSqlScalar<int>(formattableSql)
					.Where(s => s == p.ID)
				select p;

			var result = query.ToArray();
			result.Length.ShouldBe(4);
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "PostgreSQL")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "MySql")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "SqlServer")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "DuckDB")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "DB2")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "Firebird")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "Informix")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "Sybase")]
		public void TestBasicScalarQueryWithoutExplicitAlias([DataSources(
			TestProvName.AllAccess, 
			TestProvName.AllMySql57,
			TestProvName.AllMariaDB,
			ProviderName.SqlCe,
			TestProvName.AllSQLite,
			TestProvName.AllClickHouse,
			TestProvName.AllSapHana,
			TestProvName.AllOracle,
			TestProvName.AllYdb
			)] string context)
		{
			using var db = GetDataContext(context);

			var tableName = "Person";

			tableName = QuoteTableName(tableName, context);

			var sql            = $"SELECT 1 FROM {tableName}";
			var formattableSql = FormattableStringFactory.Create(sql);

			var query = from p in db.Person
				from s in db.FromSqlScalar<int>(formattableSql)
					.Where(s => s == p.ID)
				select p;

			var result = query.ToArray();
			result.Length.ShouldBe(4);
		}

		const string MyTableNameStringConstant = "Person";

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3782")]
		public void FromSqlScalarConstantParameterPostgreSQL([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			FormattableString statement = $@"
	SELECT CASE
		WHEN EXISTS (
			SELECT 1
			FROM information_schema.tables
			WHERE table_name = {MyTableNameStringConstant}
		)
		THEN true
		ELSE false
	END AS result";

			var exists = db.FromSqlScalar<bool>(statement).First();

			Assert.That(exists, Is.True);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3782")]
		public void FromSqlScalarConstantParameterInSubqueryPostgreSQL([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			FormattableString statement = $@"
	SELECT CASE
		WHEN EXISTS (
			SELECT 1
			FROM information_schema.tables
			WHERE table_name = {MyTableNameStringConstant}
		)
		THEN true
		ELSE false
	END AS result";

			var query = from p in db.Person
						where db.FromSqlScalar<bool>(statement).Any()
						select p;

			query.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3782")]
		public void FromSqlScalarConstantParameterSqlServer([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			FormattableString statement = $"SELECT IIF(EXISTS(SELECT * FROM [INFORMATION_SCHEMA].[TABLES] [x] WHERE [x].[TABLE_NAME] = {MyTableNameStringConstant}),1,0) ttt";

			var tableExists = db.FromSqlScalar<bool>(statement).Any();

			Assert.That(tableExists, Is.True);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3782")]
		public void FromSqlScalarConstantParameterInSubquerySqlServer([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = inline;

			FormattableString statement = $"SELECT IIF(EXISTS(SELECT * FROM [INFORMATION_SCHEMA].[TABLES] [x] WHERE [x].[TABLE_NAME] = {MyTableNameStringConstant}),1,0) ttt";

			var query = from p in db.Person
						where db.FromSqlScalar<bool>(statement).Any()
						select p;

			query.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_FormatChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(string sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(FormattableStringFactory.Create(sql)))
				select p.ID;

			Query("SELECT 1 AS value")
				.ToArray()
				.ShouldBe([1]);

			Query("SELECT 2 AS value")
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000"), QueryCacheTest]
		public void FromSqlScalar_Nested_Interpolated_ArgumentChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int id) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>($"SELECT {id} AS value"))
				select p.ID;

			var query = Query(1);
			query.ToArray().ShouldBe([1]);
			var misses = query.GetCacheMissCount();

			query = Query(2);
			query.ToArray().ShouldBe([2]);
			query.GetCacheMissCount().ShouldBe(misses);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000"), QueryCacheTest]
		public void FromSqlScalar_Nested_Captured_ArgumentChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FormattableString sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(sql))
				select p.ID;

			var query = Query($"SELECT {1} AS value");
			query.ToArray().ShouldBe([1]);
			var misses = query.GetCacheMissCount();

			query = Query($"SELECT {2} AS value");
			query.ToArray().ShouldBe([2]);
			query.GetCacheMissCount().ShouldBe(misses);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_Captured_FormatChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FormattableString sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(sql))
				select p.ID;

			Query($"SELECT {1} AS value")
				.ToArray()
				.ShouldBe([1]);

			Query($"SELECT {1} + 1 AS value")
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_Captured_ArgumentTypeChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FormattableString sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(sql))
				select p.ID;

			Query($"SELECT {1} AS value")
				.ToArray()
				.ShouldBe([1]);

			Query($"SELECT {2L} AS value")
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_Captured_SqlExpressionArgumentChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FormattableString sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(sql))
				select p.ID;

			Query($"SELECT {new SqlValue(1)} AS value")
				.ToArray()
				.ShouldBe([1]);

			Query($"SELECT {new SqlValue(2)} AS value")
				.ToArray()
				.ShouldBe([2]);

			Query($"SELECT {new SqlValue(1)} AS value")
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Nested_FormatChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(string sql) =>
				from p in db.Person
				where db.FromSql<Person>(FormattableStringFactory.Create(sql)).Any(s => s.ID == p.ID)
				select p.ID;

			Query("SELECT * FROM Person WHERE PersonID = 1")
				.ToArray()
				.ShouldBe([1]);

			Query("SELECT * FROM Person WHERE PersonID = 2")
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Nested_RawSqlString_FormatChanges([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(RawSqlString sql) =>
				from p in db.Person
				where db.FromSql<Person>(sql).Any(s => s.ID == p.ID)
				select p.ID;

			Query("SELECT * FROM Person WHERE PersonID = 1")
				.ToArray()
				.ShouldBe([1]);

			Query("SELECT * FROM Person WHERE PersonID = 2")
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Nested_RawSqlString_ArgumentsChange([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(params object[] arguments) =>
				from p in db.Person
				where db.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", arguments).Any(s => s.ID == p.ID)
				select p.ID;

			Query(1)
				.ToArray()
				.ShouldBe([1]);

			Query(2L)
				.ToArray()
				.ShouldBe([2]);

			Query(3, 4)
				.ToArray()
				.ShouldBe([3]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_Interpolated_ArgumentIsParameter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, int id) =>
				dc.FromSql<Person>($"SELECT * FROM Person WHERE PersonID = {id}")
					.Select(p => p.ID));

			query(db, 1)
				.ToArray()
				.ShouldBe([1]);
			var sql = db.LastQuery;

			query(db, 2)
				.ToArray()
				.ShouldBe([2]);
			db.LastQuery.ShouldBe(sql);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_Compiled_ArgumentIsParameter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, int id) =>
				dc.GetTable<Person>()
					.Where(p => p.ID.In(dc.FromSqlScalar<int>($"SELECT {id} AS value")))
					.Select(p => p.ID));

			query(db, 1)
				.ToArray()
				.ShouldBe([1]);
			var sql = db.LastQuery;

			query(db, 2)
				.ToArray()
				.ShouldBe([2]);
			db.LastQuery.ShouldBe(sql);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_FormattableStringArgument([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, FormattableString fs) =>
				dc.FromSql<Person>(fs)
					.Select(p => p.ID));

			var query1 = query(db, $"SELECT * FROM Person WHERE PersonID = {1}");
			query1.ToArray().ShouldBe([1]);
			var sql = db.LastQuery;

			query(db, $"SELECT * FROM Person WHERE PersonID = {2}")
				.ToArray()
				.ShouldBe([2]);
			db.LastQuery.ShouldBe(sql);

			var query3 = query(db, $"SELECT * FROM Person WHERE PersonID = {1}");
			query3.ToArray().ShouldBe([1]);
			query3.GetCompiledQueryInfo().ShouldBeSameAs(query1.GetCompiledQueryInfo());

			var ids = query(db, $"SELECT * FROM Person WHERE PersonID <> {1}").ToArray();
			db.LastQuery.ShouldNotBe(sql);
			ids.ShouldNotContain(1);
			ids.ShouldContain(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_RawSqlStringArgument([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((IDataContext dc, RawSqlString sql, int id) =>
				dc.FromSql<Person>(sql, id)
					.Select(p => p.ID));

			query(db, "SELECT * FROM Person WHERE PersonID = {0}", 1)
				.ToArray()
				.ShouldBe([1]);

			query(db, "SELECT * FROM Person WHERE PersonID = {0}", 2)
				.ToArray()
				.ShouldBe([2]);

			var ids = query(db, "SELECT * FROM Person WHERE PersonID <> {0}", 1).ToArray();
			ids.ShouldNotContain(1);
			ids.ShouldContain(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_RawSqlString_TopLevel_QueryReused([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", 1).Select(p => p.ID);

			query.ToArray().ShouldBe([1]);

			// the built query is memoised on the IQueryable only when expose leaves the tree unchanged
			query.GetCompiledQueryInfo().ShouldNotBeNull();
		}

		[ActiveIssue(Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "System.NotSupportedException",
			ErrorMessage = "Positional ('?') parameters are not supported yet",
			Details = "LibRed binds parameters by name only. LibRed.Ado 11.0.0-alpha.4 and beta.1; re-check when a newer LibRed ships.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_PositionalPlaceholder_DataParameter([IncludeDataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			db.FromSql<Person>("SELECT * FROM Person WHERE PersonID = ?", new DataParameter("id", 2, DataType.Int32))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);

			db.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0} OR PersonID = ?", 1, new DataParameter("id", 2, DataType.Int32))
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([1, 2]);

			db.FromSql<Person>("SELECT * FROM Person WHERE LastName = ? AND PersonID = {1}", new DataParameter("name", "Pupkin", DataType.NVarChar), 1)
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([1]);
		}

		static string OutOfFormatOrderSql(string context, bool repeated)
		{
			var person   = QuoteTableName("Person",   context);
			var personId = QuoteTableName("PersonID", context);
			var lastName = QuoteTableName("LastName", context);

			var idFilter = repeated ? $"({personId} = {{1}} OR {personId} = {{1}})" : $"{personId} = {{1}}";

			return $"SELECT * FROM {person} WHERE {idFilter} AND {lastName} <> {{0}}";
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void FromSql_ArgumentsOutOfFormatOrder([DataSources] string context, [Values] bool repeated)
		{
			using var db = GetDataContext(context);

			db.FromSql<Person>(FormattableStringFactory.Create(OutOfFormatOrderSql(context, repeated), "X", 1))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void FromSql_Nested_Captured_ArgumentsOutOfFormatOrder([DataSources] string context, [Values] bool repeated)
		{
			using var db = GetDataContext(context);

			var sql = FormattableStringFactory.Create(OutOfFormatOrderSql(context, repeated), "X", 1);

			db.Person
				.Where(p => db.FromSql<Person>(sql).Select(x => x.ID).Contains(p.ID))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_ArgumentArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, object[] args) =>
				dc.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", args)
					.Select(p => p.ID));

			var query1 = query(db, [1]);

			query1
				.ToArray()
				.ShouldBe([1]);

			query(db, [2])
				.ToArray()
				.ShouldBe([2]);

			var query3 = query(db, [1]);

			query3
				.ToArray()
				.ShouldBe([1]);

			query3
				.GetCompiledQueryInfo()
				.ShouldBeSameAs(query1.GetCompiledQueryInfo());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_ArgumentArray_Null([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, object?[] args) =>
				dc.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", args!)
					.Select(p => p.ID));

			query(db, [null])
				.ToArray()
				.ShouldBeEmpty();

			query(db, [2])
				.ToArray()
				.ShouldBe([2]);

			query(db, [null])
				.ToArray()
				.ShouldBeEmpty();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_CapturedArgumentArray_Null([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var args = new object?[] { null };

			var query = CompiledQuery.Compile((IDataContext dc) =>
				dc.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", args!)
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
		public void FromSql_Compiled_CapturedFormattable_Null([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			FormattableString fs = $"SELECT * FROM Person WHERE {(int?)null} IS NULL AND PersonID = {1}";

			var query = CompiledQuery.Compile((IDataContext dc) =>
				dc.FromSql<Person>(fs)
					.Select(p => p.ID));

			query(db)
				.ToArray()
				.ShouldBe([1]);

			query(db)
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_MixedArgumentArray_Null([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var captured = new object?[] { null };

			var query = CompiledQuery.Compile((IDataContext dc, object?[]? args) =>
				dc.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", (args ?? captured)!)
					.Select(p => p.ID));

			// The build is keyed on args only, so a null taken from the captured array must not be baked into it.
			var firstCallFailed = false;

			try
			{
				query(db, null).ToArray();
			}
			catch (LinqToDBException)
			{
				firstCallFailed = true;
			}

			captured[0] = 2;

			query(db, null)
				.ToArray()
				.ShouldBe([2]);

			firstCallFailed.ShouldBeTrue();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_CapturedArgumentArray([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool reassign)
		{
			using var db = GetDataConnection(context);

			var args = new object[] { 1 };

			var query = CompiledQuery.Compile((IDataContext dc) =>
				dc.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", args)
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

		sealed class LastParameterInterceptor : CommandInterceptor
		{
			public object? Value { get; private set; }

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				Value = command.Parameters.Count > 0 ? command.Parameters[0].Value : null;
				return command;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_EqualArgumentsBindCurrentValue([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var interceptor = new LastParameterInterceptor();
			db.AddInterceptor(interceptor);

			var formattable = CompiledQuery.Compile((IDataContext dc, FormattableString fs) =>
				dc.FromSqlScalar<int>(fs));

			// equal by Equals, so the second call reuses the first build, but bound with a different offset
			var d1 = new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.FromHours(2));
			var d2 = d1.ToOffset(TimeSpan.Zero);

			var query1 = formattable(db, $"SELECT 1 AS value WHERE {d1} IS NOT NULL");
			query1.ToArray().ShouldBe([1]);

			var query2 = formattable(db, $"SELECT 1 AS value WHERE {d2} IS NOT NULL");
			query2.ToArray().ShouldBe([1]);
			query2.GetCompiledQueryInfo().ShouldBeSameAs(query1.GetCompiledQueryInfo());
			interceptor.Value
				.ShouldBeOfType<DateTimeOffset>()
				.Offset
				.ShouldBe(TimeSpan.Zero);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_EqualArgumentArrayBindsCurrentValue([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var interceptor = new LastParameterInterceptor();
			db.AddInterceptor(interceptor);

			var array = CompiledQuery.Compile((IDataContext dc, object[] args) =>
				dc.FromSql<Person>("SELECT * FROM Person WHERE {0} IS NOT NULL", args)
					.Select(p => p.ID));

			// equal by Equals, so the second call reuses the first build, but bound with a different offset
			var d1 = new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.FromHours(2));
			var d2 = d1.ToOffset(TimeSpan.Zero);

			var query1 = array(db, [d1]);
			query1.ToArray().ShouldNotBeEmpty();

			var query2 = array(db, [d2]);
			query2.ToArray().ShouldNotBeEmpty();
			query2.GetCompiledQueryInfo().ShouldBeSameAs(query1.GetCompiledQueryInfo());
			interceptor.Value
				.ShouldBeOfType<DateTimeOffset>()
				.Offset
				.ShouldBe(TimeSpan.Zero);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_CollectionArgumentTypeChanges([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, FormattableString fs) =>
				dc.FromSqlScalar<int>(fs));

			// equal elements in another collection type, read back as the first build's type
			query(db, $"SELECT 1 AS value WHERE 1 = ANY({new[] { 1 }})")
				.ToArray()
				.ShouldBe([1]);

			query(db, $"SELECT 1 AS value WHERE 1 = ANY({new List<int> { 1 }})")
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Compiled_Interpolated_BuildsOnce([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, int id) =>
				dc.FromSql<Person>($"SELECT * FROM Person WHERE PersonID = {id}")
					.Select(p => p.ID));

			var query1 = query(db, 1);
			query1.ToArray().ShouldBe([1]);

			var query2 = query(db, 2);
			query2.ToArray().ShouldBe([2]);

			query2.GetCompiledQueryInfo().ShouldBeSameAs(query1.GetCompiledQueryInfo());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_Compiled_BuildsOnce([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var query = CompiledQuery.Compile((IDataContext dc, int id) =>
				dc.GetTable<Person>()
					.Where(p => p.ID.In(dc.FromSqlScalar<int>($"SELECT {id} AS value")))
					.Select(p => p.ID));

			var query1 = query(db, 1);
			query1.ToArray().ShouldBe([1]);

			var query2 = query(db, 2);
			query2.ToArray().ShouldBe([2]);

			query2.GetCompiledQueryInfo().ShouldBeSameAs(query1.GetCompiledQueryInfo());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000"), QueryCacheTest]
		public void FromSqlScalar_Nested_FormatChanges_Cached([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(string sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(FormattableStringFactory.Create(sql)))
				select p.ID;

			Query("SELECT 1 AS value")
				.ToArray()
				.ShouldBe([1]);

			Query("SELECT 2 AS value")
				.ToArray()
				.ShouldBe([2]);

			var query  = Query("SELECT 1 AS value");
			var misses = query.GetCacheMissCount();

			query.ToArray().ShouldBe([1]);
			query.GetCacheMissCount().ShouldBe(misses);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSql_Nested_RawSqlString_ArgumentsShrinkAndNull([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(params object?[] arguments) =>
				from p in db.Person
				where db.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", arguments).Any(s => s.ID == p.ID)
				select p.ID;

			Query(3, 4)
				.ToArray()
				.ShouldBe([3]);

			Query(4)
				.ToArray()
				.ShouldBe([4]);

			Query([null])
				.ToArray()
				.ShouldBeEmpty();

			Query(1)
				.ToArray()
				.ShouldBe([1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_Captured_NullArgument([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FormattableString sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(sql))
				select p.ID;

			Query($"SELECT {1} AS value")
				.ToArray()
				.ShouldBe([1]);

			Query($"SELECT {(int?)null} AS value")
				.ToArray()
				.ShouldBeEmpty();

			Query($"SELECT {2} AS value")
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6000")]
		public void FromSqlScalar_Nested_Captured_ArgumentCountShrinks([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FormattableString sql) =>
				from p in db.Person
				where p.ID.In(db.FromSqlScalar<int>(sql))
				select p.ID;

			Query(FormattableStringFactory.Create("SELECT {0} AS value", 1, 99))
				.ToArray()
				.ShouldBe([1]);

			Query(FormattableStringFactory.Create("SELECT {0} AS value", 2))
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void UnreferencedArgumentIsNotSent([DataSources(TestProvName.AllAccess, TestProvName.AllSapHana, ProviderName.Informix)] string context)
		{
			using var db = GetDataContext(context);

			var table = QuoteTableName("Person",   context);
			var id    = QuoteTableName("PersonID", context);
			var alias = context.IsAnyOf(TestProvName.AllYdb) ? "`value`" : "\"value\"";

			var fs = FormattableStringFactory.Create($"SELECT {id} AS {alias} FROM {table} WHERE {id} = {{0}}", 1, 99);

			var query = db.Person.Where(p => p.ID.In(db.FromSqlScalar<int>(fs)));

			query
				.AsEnumerable()
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([1]);

			query
				.ToSqlQuery()
				.Parameters
				.ShouldNotContain(p => Equals(p.Value, 99));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		// the Access catalog has ({0}) as an expression of its own
		[RejectedWhenUntrusted(RemoteRejectionReason.TextAllowedForOtherKind, SqlTextKind.Expression, ExceptContext = "Access")]
		public void UnreferencedExprArgumentIsNotSent([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSapHana, ProviderName.Informix)] string context)
		{
			using var db = GetDataContext(context);

			var fs = FormattableStringFactory.Create("({0})", 1, 99);

			var query = db.Person.Where(p => p.ID == Sql.Expr<int>(fs));

			query
				.AsEnumerable()
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([1]);

			query
				.ToSqlQuery()
				.Parameters
				.ShouldNotContain(p => Equals(p.Value, 99));
		}

		// a compiled query reads lambda parameters as Convert(ps[i], T)
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		public void UnreferencedCompiledArgumentIsNotSent([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);

			var interceptor = new SaveCommandInterceptor();
			db.AddInterceptor(interceptor);

			var fromParams = CompiledQuery.Compile((IDataContext dc, int id, int extra) =>
				dc.FromSql<Person>("SELECT * FROM Person WHERE PersonID = {0}", id, extra)
					.Select(p => p.ID));

			var fromCreate = CompiledQuery.Compile((IDataContext dc, int id, int extra) =>
				dc.FromSql<Person>(FormattableStringFactory.Create("SELECT * FROM Person WHERE PersonID = {0}", id, extra))
					.Select(p => p.ID));

			var fromExpr = CompiledQuery.Compile((IDataContext dc, int id, int extra) =>
				dc.GetTable<Person>()
					.Where(p => p.ID == Sql.Expr<int>(FormattableStringFactory.Create("({0})", id, extra)))
					.Select(p => p.ID));

			fromParams(db, 1, 99)
				.ToArray()
				.ShouldBe([1]);

			interceptor.Parameters
				.ShouldNotContain(p => Equals(p.Value, 99));

			fromCreate(db, 1, 99)
				.ToArray()
				.ShouldBe([1]);

			interceptor.Parameters
				.ShouldNotContain(p => Equals(p.Value, 99));

			fromExpr(db, 1, 99)
				.ToArray()
				.ShouldBe([1]);

			interceptor.Parameters
				.ShouldNotContain(p => Equals(p.Value, 99));
		}

		// a hand-built tree can pass the FormattableString as a constant, which expose leaves as is
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		public void FromSql_ConstantFormattableString([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var fs    = FormattableStringFactory.Create($"SELECT * FROM {QuoteTableName("Person", context)} WHERE {QuoteTableName("PersonID", context)} = {{0}}", 2);
			var call  = (MethodCallExpression)db.FromSql<Person>(fs).Expression;
			var query = db.Person.Provider.CreateQuery<Person>(call.Update(call.Object, [call.Arguments[0], Expression.Constant(fs, typeof(FormattableString))]));

			query
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextAllowedForOtherKind, SqlTextKind.Expression)]
		public void Expr_ConstantFormattableString([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var fs     = FormattableStringFactory.Create("({0})", 2);
			var expr   = ((MethodCallExpression)((Expression<Func<int>>)(() => Sql.Expr<int>(fs))).Body).Method;
			var p      = Expression.Parameter(typeof(Person), "p");
			var filter = Expression.Lambda<Func<Person, bool>>(Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Call(expr, Expression.Constant(fs, typeof(FormattableString)))), p);

			db.Person
				.Where(filter)
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void ArgumentReferencedByNameIsSent([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllSQLite, TestProvName.AllMySql, TestProvName.AllPostgreSQL, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var prefix = context.IsAnyOf(TestProvName.AllOracle, TestProvName.AllPostgreSQL) ? ":" : "@";

			AssertArgumentReferencedByName(db, context, prefix);
		}

		// the mixed format has a {0} item, so the filter runs and must keep the DataParameter no item references
		static void AssertArgumentReferencedByName(ITestDataContext db, string context, string prefix)
		{
			var table = QuoteTableName("Person",   context);
			var id    = QuoteTableName("PersonID", context);

			db.FromSql<Person>($"SELECT * FROM {table} WHERE {id} = {prefix}p", new DataParameter("p", 2, DataType.Int32))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);

			db.FromSql<Person>($"SELECT * FROM {table} WHERE {id} = {{0}} OR {id} = {prefix}byName", 1, new DataParameter("byName", 2, DataType.Int32))
				.Select(p => p.ID)
				.OrderBy(i => i)
				.ToArray()
				.ShouldBe([1, 2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "PostgreSQL")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "MySql")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "MariaDB")]
		public void ArgumentReferencedByAlternateNameIsSent([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllMySql)] string context)
		{
			using var db = GetDataContext(context);

			var prefix = context.IsAnyOf(TestProvName.AllPostgreSQL) ? "@" : "?";

			AssertArgumentReferencedByName(db, context, prefix);
		}

		[ActiveIssue(Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "System.NotSupportedException",
			ErrorMessage = "Positional ('?') parameters are not supported yet",
			Details = "LibRed binds parameters by name only. LibRed.Ado 11.0.0-alpha.4 and beta.1; re-check when a newer LibRed ships.")]
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void ArgumentReferencedByPositionIsSent([IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSapHana, TestProvName.AllSQLiteClassic, TestProvName.AllMySql)] string context, [Values] bool dataParameter)
		{
			using var db = GetDataContext(context);

			// own SQL text: FromSql_PositionalPlaceholder_DataParameter's would share its query-cache entry and parameter name
			var sql      = $"SELECT * FROM {QuoteTableName("Person", context)} WHERE ? = {QuoteTableName("PersonID", context)}";
			var argument = dataParameter ? new DataParameter("p", 2, DataType.Int32) : (object)2;

			db.FromSql<Person>(sql, argument)
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);
		}

		// positional binding only: on a provider that binds by name (LibRed) an argument no {n} references is not sent
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable, Context = "SapHana")]
		public void PlainArgumentReferencedByPositionIsSent([IncludeDataSources(true, TestProvName.AllNativeAccess, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataContext(context);

			var id    = QuoteTableName("PersonID", context);
			var query = db.FromSql<Person>($"SELECT * FROM {QuoteTableName("Person", context)} WHERE {id} = {{0}} OR {id} = ?", 1, 2);

			query
				.ToSqlQuery()
				.Parameters
				.ShouldContain(p => Equals(p.Value, 2));

			query
				.Select(p => p.ID)
				.OrderBy(i => i)
				.ToArray()
				.ShouldBe([1, 2]);
		}

		// positional binding only: on a provider that binds by name (LibRed) an argument no {n} references is not sent
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.Expression)]
		public void PlainExprArgumentReferencedByPositionIsSent([IncludeDataSources(true, TestProvName.AllNativeAccess, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataContext(context);

			var fs = FormattableStringFactory.Create("({0} * 0 + ?)", 1, 2);

			var query = db.Person.Where(p => p.ID == Sql.Expr<int>(fs));

			query
				.ToSqlQuery()
				.Parameters
				.ShouldContain(p => Equals(p.Value, 2));

			query
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6007")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void NestedScalar_InToExists_SqlExpressionArgument([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context, o => o.UsePreferExistsForScalar(true));

			var table = QuoteTableName("Person",   context);
			var id    = QuoteTableName("PersonID", context);
			var alias = context.IsAnyOf(TestProvName.AllYdb) ? "`value`" : "\"value\"";

			var sql = FormattableStringFactory.Create($"SELECT {id} AS {alias} FROM {table} WHERE {id} = {{0}}", new SqlValue(1));

			for (var i = 0; i < 3; i++)
			{
				var query = db.Person.Where(p => p.ID.In(db.FromSqlScalar<int>(sql)));

				query
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([1]);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6007")]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.RawSqlTable)]
		public void NestedScalar_InToExists_NullableSqlExpressionArgument([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var table  = QuoteTableName("Person",     context);
			var id     = QuoteTableName("PersonID",   context);
			var middle = QuoteTableName("MiddleName", context);
			var alias  = context.IsAnyOf(TestProvName.AllYdb) ? "`value`" : "\"value\"";

			var sql = FormattableStringFactory.Create($"SELECT {middle} AS {alias} FROM {table} WHERE {id} = {{0}}", new SqlValue(4));

			for (var i = 0; i < 3; i++)
			{
				var query = db.Person.Where(p => p.MiddleName.In(db.FromSqlScalar<string?>(sql)));

				query
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([4]);
			}
		}

		sealed record Projection1(int i1, int i2);

		sealed record Projection2(int i);

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5176")]
		public void InsertFromSql([IncludeDataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tempTable = db.CreateTempTable<Projection2>();

			var tempRows = db.FromSql<Projection1>("(with Rows as (select 1 as i1, 2 as i2) select * from Rows)");

			tempRows
				.Select(t1 => new Projection2(t1.i1))
				.Insert(tempTable, row => row);

			var record = tempTable.Single();

			Assert.That(record.i, Is.EqualTo(1));
		}
	}
}
