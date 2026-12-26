using System;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Interceptors;
using LinqToDB.Mapping;

using NUnit.Framework;

namespace Tests.xUpdate
{
	[TestFixture]
	public class DropTableTests : TestBase
	{
		sealed class DropTableTest
		{
			[PrimaryKey] public int ID { get; set; }
		}

		[Test]
		public void DropCurrentDatabaseTableTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			// cleanup
			db.DropTable<DropTableTest>(throwExceptionIfNotExists: false);

			var table = db.CreateTable<DropTableTest>();

			table.Insert(() => new DropTableTest { ID = 123 });

			var data = table.ToList();

			table.Drop();

			Assert.That(data, Is.Not.Null);
			Assert.That(data, Has.Count.EqualTo(1));
			Assert.That(data[0].ID, Is.EqualTo(123));

			// check that table dropped
			Assert.That(() => table.ToList(), Throws.Exception);
		}

		sealed class DropTableTestID
		{
			[Identity, PrimaryKey]
			public int ID  { get; set; }
			public int ID1 { get; set; }
		}

		[Test]
		public void DropCurrentDatabaseTableWithIdentityTest([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			// cleanup
			db.DropTable<DropTableTestID>(throwExceptionIfNotExists: false);
			db.Close();

			var table = db.CreateTable<DropTableTestID>();

			table.Insert(() => new DropTableTestID { ID1 = 2 });

			var data = table.Select(t => new { t.ID, t.ID1 }).ToList();

			table.Drop();

			Assert.That(data, Is.EquivalentTo(new[]
			{
					new { ID = 1, ID1 = 2 }
				}));

			// check that table dropped
			Assert.That(() => table.ToList(), Throws.Exception);
		}

		[Test]
		public void DropSpecificDatabaseTableTest([DataSources(false, TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataConnection(context);
			// cleanup
			db.DropTable<DropTableTest>(throwExceptionIfNotExists: false);

			var schema = TestUtils.GetSchemaName(db, context);
			var database = TestUtils.GetDatabaseName(db, context);

			// no idea why, but Access ODBC needs database set in CREATE TABLE for INSERT to work
			// still it doesn't distinguish CREATE TABLE with and without database name
			var table = db.CreateTable<DropTableTest>(databaseName: context.IsAnyOf(TestProvName.AllAccessOdbc) ? database : null)
					.SchemaName(schema)
					.DatabaseName(database);

			table.Insert(() => new DropTableTest() { ID = 123 });

			var data = table.ToList();

			Assert.That(data, Is.Not.Null);
			Assert.That(data, Has.Count.EqualTo(1));
			Assert.That(data[0].ID, Is.EqualTo(123));

			table.Drop();

			var sql = db.LastQuery!;

			// check that table dropped
			Assert.That(() => table.ToList(), Throws.Exception);

			// TODO: we need better assertion here
			// Right now we just check generated sql query, not that it is
			// executed properly as we use only one test database
			if (database != TestUtils.NO_DATABASE_NAME)
				Assert.That(sql, Does.Contain(database));

			if (!string.IsNullOrEmpty(schema) && schema != TestUtils.NO_SCHEMA_NAME)
				Assert.That(sql, Does.Contain(schema));
		}

		[Table]
		sealed class Table
		{
			[PrimaryKey] public int ID { get; set; }
		}

		// ! don't use it for other tests
		sealed class NotTable
		{
			public int ID { get; set; }
		}

#pragma warning disable CA1064 // Exceptions should be public
		sealed class CustomException() : Exception("You shall not pass!");
#pragma warning restore CA1064 // Exceptions should be public

		[Test]
		public void DropTable_Existing([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.CreateTable<Table>();
			db.DropTable<Table>(throwExceptionIfNotExists: true);
		}

		[Test]
		public void DropTable_Missing_Ignore([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.DropTable<Table>(throwExceptionIfNotExists: false);
		}

		[Test]
		public void DropTable_Missing_Fail([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(() => db.DropTable<Table>(throwExceptionIfNotExists: true), Throws.InstanceOf<Exception>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/798")]
		public void DropTable_Fail_NotFromExistCheck_EarlyError([DataSources] string context, [Values] bool throwIfNotExists)
		{
			using var db = GetDataContext(context, o => o.UseOnEntityDescriptorCreated((_, _) => throw new CustomException()));

			Assert.That(() => db.DropTable<NotTable>(throwExceptionIfNotExists: throwIfNotExists), Throws.InstanceOf<CustomException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/798")]
		public void DropTable_Fail_NotFromExistCheck_LateError([DataSources] string context, [Values] bool throwIfNotExists)
		{
			using var db = GetDataContext(context, o => o.UseConnectionString("BAD").UseOnEntityDescriptorCreated((_, _) => throw new CustomException()));

			Assert.That(() => db.DropTable<NotTable>(throwExceptionIfNotExists: throwIfNotExists), Throws.InstanceOf<CustomException>());
		}

		[Test]
		public void DropTable_Fail_OnExecution([DataSources] string context, [Values] bool throwIfNotExists)
		{
			using var db = GetDataContext(context, interceptor: new FailingCommandInterceptor());

			Assert.That(
				() => db.DropTable<Table>(throwExceptionIfNotExists: throwIfNotExists),
				Throws.Exception.With.Message.Contains(FailingCommandInterceptor.Message));
		}

		[Test]
		public async Task DropTableAsync_Fail_OnExecution([DataSources] string context, [Values] bool throwIfNotExists)
		{
			await using var db = GetDataContext(context, interceptor: new FailingCommandInterceptor());

			await Assert.ThatAsync(
				() => db.DropTableAsync<Table>(throwExceptionIfNotExists: throwIfNotExists),
				Throws.Exception.With.Message.Contains(FailingCommandInterceptor.Message));
		}

		[Test]
		[NoBaselines("With a cancelled token, whether the SQL is captured depends on the driver and its connection pool")]
		public async Task DropTableAsync_Canceled([DataSources] string context, [Values] bool throwIfNotExists)
		{
			await using var db = GetDataContext(context);

			await Assert.ThatAsync(async () =>
			{
				try
				{
					await db.DropTableAsync<Table>(throwExceptionIfNotExists: throwIfNotExists, token: new CancellationToken(canceled: true));
				}
				catch (Exception ex) when (ex.Message.Contains("ORA-01013") && context.IsAnyOf(TestProvName.AllOracleManaged))
				{
					// the managed Oracle driver reports cancellation with its own exception
					throw new OperationCanceledException(ex.Message, ex);
				}
			}, Throws.InstanceOf<OperationCanceledException>());

			// the cancelled token leaves a pending server-side cancel on a Firebird attachment (#6012)
			TestUtils.DiscardFirebirdConnection(db);
		}

		[Test]
		public void DropTable_IfExists_IdentifierWithApostrophe(
			[IncludeDataSources(true, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllOracle, TestProvName.AllFirebird)] string context)
		{
			const string tableName = "Drop'ApostropheTest";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<DropTableTest>(tableName: tableName);

			db.DropTable<DropTableTest>(tableName: tableName, throwExceptionIfNotExists: false);
		}

		[Test]
		public void Drop_Existing([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var t = db.CreateTable<Table>();
			t.Drop(throwExceptionIfNotExists: true);
		}

		[Test]
		public void Drop_Missing_Ignore([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<Table>().Drop(throwExceptionIfNotExists: false);
		}

		[Test]
		public void Drop_Missing_Fail([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(() => db.GetTable<Table>().Drop(throwExceptionIfNotExists: true), Throws.InstanceOf<Exception>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/798")]
		public void Drop_Fail_NotFromExistCheck_EarlyError([DataSources] string context, [Values] bool throwIfNotExists)
		{
			using var db = GetDataContext(context, o => o.UseOnEntityDescriptorCreated((_, _) => throw new CustomException()));

			Assert.That(() => db.GetTable<NotTable>().Drop(throwExceptionIfNotExists: throwIfNotExists), Throws.InstanceOf<CustomException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/798")]
		public void Drop_Fail_NotFromExistCheck_LateError([DataSources] string context, [Values] bool throwIfNotExists)
		{
			using var db = GetDataContext(context, o => o.UseConnectionString("BAD").UseOnEntityDescriptorCreated((_, _) => throw new CustomException()));

			Assert.That(() => db.GetTable<NotTable>().Drop(throwExceptionIfNotExists: throwIfNotExists), Throws.InstanceOf<CustomException>());
		}

		// fails when the command is executed, after the query is built
		sealed class FailingCommandInterceptor : CommandInterceptor
		{
			public const string Message = "Simulated DROP TABLE failure";

			public override Option<int> ExecuteNonQuery(CommandEventData eventData, DbCommand command, Option<int> result)
				=> throw new InvalidOperationException(Message);

			public override Task<Option<int>> ExecuteNonQueryAsync(CommandEventData eventData, DbCommand command, Option<int> result, CancellationToken cancellationToken)
				=> throw new InvalidOperationException(Message);
		}

		[Test]
		public void Drop_Fail_OnExecution([DataSources] string context, [Values] bool throwIfNotExists)
		{
			using var db = GetDataContext(context, interceptor: new FailingCommandInterceptor());

			var table = db.GetTable<Table>();

			Assert.That(
				() => table.Drop(throwExceptionIfNotExists: throwIfNotExists),
				Throws.Exception.With.Message.Contains(FailingCommandInterceptor.Message));
		}

		[Test]
		public async Task DropAsync_Fail_OnExecution([DataSources] string context, [Values] bool throwIfNotExists)
		{
			await using var db = GetDataContext(context, interceptor: new FailingCommandInterceptor());

			var table = db.GetTable<Table>();

			await Assert.ThatAsync(
				() => table.DropAsync(throwExceptionIfNotExists: throwIfNotExists),
				Throws.Exception.With.Message.Contains(FailingCommandInterceptor.Message));
		}

		[Test]
		public async Task DropAsync_Missing_Ignore([DataSources] string context)
		{
			await using var db = GetDataContext(context);

			await db
				.GetTable<Table>()
				.DropAsync(throwExceptionIfNotExists: false);
		}

		[Test]
		public async Task DropAsync_Missing_Fail([DataSources] string context)
		{
			await using var db = GetDataContext(context);

			var table = db.GetTable<Table>();

			await Assert.ThatAsync(
				() => table.DropAsync(throwExceptionIfNotExists: true),
				Throws.Exception);
		}

		[Test]
		[NoBaselines("With a cancelled token, whether the SQL is captured depends on the driver and its connection pool")]
		public async Task DropAsync_Canceled([DataSources] string context, [Values] bool throwIfNotExists)
		{
			await using var db = GetDataContext(context);

			var table = db.GetTable<Table>();

			await Assert.ThatAsync(async () =>
			{
				try
				{
					await table.DropAsync(throwExceptionIfNotExists: throwIfNotExists, new CancellationToken(canceled: true));
				}
				catch (Exception ex) when (ex.Message.Contains("ORA-01013") && context.IsAnyOf(TestProvName.AllOracleManaged))
				{
					// the managed Oracle driver reports cancellation with its own exception
					throw new OperationCanceledException(ex.Message, ex);
				}
			}, Throws.InstanceOf<OperationCanceledException>());

			// the cancelled token leaves a pending server-side cancel on a Firebird attachment (#6012)
			TestUtils.DiscardFirebirdConnection(db);
		}

		[Table("AllTypesView")]
		sealed class ViewAsTable
		{
			[Column] public int ID { get; set; }
		}

		// SQLite refuses to drop a view with DROP TABLE, IF EXISTS included
		[Test]
		public void Drop_Fail_View([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool throwIfNotExists)
		{
			using var db = GetDataContext(context);

			var table = db.GetTable<ViewAsTable>();

			Assert.That(
				() => table.Drop(throwExceptionIfNotExists: throwIfNotExists),
				Throws.Exception.With.Message.Contains("use DROP VIEW"));
		}

		// SQLite only, see Drop_Fail_View
		[Test]
		public async Task DropAsync_Fail_View([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool throwIfNotExists)
		{
			await using var db = GetDataContext(context);

			var table = db.GetTable<ViewAsTable>();

			await Assert.ThatAsync(
				() => table.DropAsync(throwExceptionIfNotExists: throwIfNotExists),
				Throws.Exception.With.Message.Contains("use DROP VIEW"));
		}
	}
}
