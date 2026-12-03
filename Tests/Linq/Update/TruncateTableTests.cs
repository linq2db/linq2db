using System;
using System.Data.Common;
using System.Linq;

using JetBrains.Annotations;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Interceptors;
using LinqToDB.Mapping;
using LinqToDB.Remote;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	[TestFixture]
	public class TruncateTableTests : TestBase
	{
		[Table]
		[UsedImplicitly]
		sealed class TestTrun
		{
			[Column, PrimaryKey] public int     ID;
			[Column]             public decimal Field1;
		}

		[Test]
		public void TruncateTableTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.DropTable<TestTrun>(throwExceptionIfNotExists: false);

			var table = db.CreateTable<TestTrun>();
			table.Truncate();
			table.Drop();
		}

		[Table]
		sealed class TestIdTrun
		{
			[Column, Identity, PrimaryKey] public int     ID;
			[Column]                       public decimal Field1;
		}

		[Test]
		// YDB cannot reset a SERIAL sequence on TRUNCATE (only column/table recreation resets it).
		public void TruncateIdentityTest([DataSources(TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllYdb)]
			string context)
		{
			using var db = GetDataContext(context);
			db.DropTable<TestIdTrun>(throwExceptionIfNotExists: false);

			var table = db.CreateTable<TestIdTrun>();

			table.Insert(() => new TestIdTrun { Field1 = 1m });
			table.Insert(() => new TestIdTrun { Field1 = 1m });

			var id = table.OrderBy(t => t.ID).Skip(1).Single().ID;

			table.Truncate();

			db.Close();

			table.Insert(() => new TestIdTrun { Field1 = 1m });
			table.Insert(() => new TestIdTrun { Field1 = 1m });

			var r = table.OrderBy(t => t.ID).Skip(1).Single();

			// Oracle sequence is not guaranted to be sequential
			// (in short sequence values generated in batches that could be discarded for whatever reason leading to gaps)
			if (context.IsAnyOf(TestProvName.AllOracle))
				Assert.That(r.ID, Is.GreaterThanOrEqualTo(id));
			else
				Assert.That(r.ID, Is.EqualTo(id));

			// Firebird: the garbage collector can pin the table after the DELETE that Truncate issues, failing the DROP with
			// "object TABLE is in use"; evicting the database's connections releases it
			TestUtils.DiscardFirebirdConnection(db);

			table.Drop();
		}

		[Test]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName)]
		public void TruncateIdentityNoResetTest([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			using var table = db.CreateLocalTable<TestIdTrun>("test_temp");

			table.Truncate(false);

			table.Insert(() => new TestIdTrun { Field1 = 1m });
			table.Insert(() => new TestIdTrun { Field1 = 1m });

			var id = table.OrderBy(t => t.ID).Skip(1).Single().ID;

			table.Truncate(false);

			table.Insert(() => new TestIdTrun { Field1 = 1m });
			table.Insert(() => new TestIdTrun { Field1 = 1m });

			var r = table.OrderBy(t => t.ID).Skip(1).Single();

			// Oracle sequence is not guaranted to be sequential
			// (in short sequence values generated in batches that could be discarded for whatever reason leading to gaps)
			if (context.IsAnyOf(TestProvName.AllOracle))
				Assert.That(r.ID, Is.GreaterThanOrEqualTo(id + 2));
			else
				Assert.That(r.ID, Is.EqualTo(id + 2));
		}

		sealed class SqliteSeqResetCapture : CommandInterceptor
		{
			public string? ResetSql;

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				if (command.CommandText.Contains("SQLITE_SEQUENCE", StringComparison.OrdinalIgnoreCase))
					ResetSql = command.CommandText;

				return command;
			}
		}

		[Test]
		public void SQLiteTruncateReset_RendersTableNameInline([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// GetDataConnection rather than GetDataContext: [IncludeDataSources] already excludes the remote contexts
			// (its params overload passes includeLinqService: false), so every case here is a DataConnection and the
			// interceptor and assertions need no runtime guard.
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<TestIdTrun>();

			var capture = new SqliteSeqResetCapture();
			db.AddInterceptor(capture);

			table.Insert(() => new TestIdTrun { Field1 = 1m });
			table.Truncate();

			// The sqlite_sequence reset carries the table name as an inline SqlValue inside a SqlRawStatement
			// (IsParameterDependent is false), so the whole-query parameterization pass leaves it inline. Guard that:
			// the reset must render WHERE NAME='TestIdTrun', never a parameter.
			capture.ResetSql
				.ShouldNotBeNull()
				.ShouldContain("'TestIdTrun'", Case.Sensitive);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2847")]
		public void TruncateWithMissingIdentitySequence([IncludeDataSources(TestProvName.AllOracle)] string context, [Values] bool withIdentity)
		{
			using var db = GetDataContext(context);

			using var table = db.CreateLocalTable<TestIdTrun>();

			table.Insert(() => new TestIdTrun { Field1 = 1m });

			db.Execute("DROP SEQUENCE \"SIDENTITY_TestIdTrun\"");

			if (withIdentity)
			{
				Assert.That(() => table.Truncate(withIdentity), Throws.Exception.With.Message.Contain("ORA-02289"));
			}
			else
			{
				table.Truncate(withIdentity);
			}
		}

		[Table]
		sealed class TestTrunDetail
		{
			[Column, PrimaryKey] public int ID;
			[Column]             public int TestTrunID;
			[Column]             public bool IsActive;
		}

		static MappingSchema _queryFilterSchema = CreateQueryFilterSchema();

		static MappingSchema CreateQueryFilterSchema()
		{
			var builder = new FluentMappingBuilder(new MappingSchema());

			// complex filter using association-like subquery: filters TestTrun rows
			// to only those that have at least one active detail with matching ID > 0
			builder.Entity<TestTrun>().HasQueryFilter((q, dc) =>
				q.Where(e => e.ID > 0
					&& dc.GetTable<TestTrunDetail>().Any(d => d.TestTrunID == e.ID && d.IsActive)));

			builder.Build();

			return builder.MappingSchema;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5417")]
		public void TruncateWithQueryFilterTest([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, _queryFilterSchema);
			db.DropTable<TestTrun>(throwExceptionIfNotExists: false);
			db.DropTable<TestTrunDetail>(throwExceptionIfNotExists: false);

			var detailTable = db.CreateTable<TestTrunDetail>();
			var table       = db.CreateTable<TestTrun>();
			table.Truncate();
			table.Drop();
			detailTable.Drop();
		}
	}
}
