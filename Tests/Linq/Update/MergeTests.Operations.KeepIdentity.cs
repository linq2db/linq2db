using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	public partial class MergeTests
	{
		[Table]
		sealed class KeepIdentityTarget
		{
			[PrimaryKey, Identity] public int Id    { get; set; }
			[Column              ] public int Value { get; set; }
		}

		// one row matches the row already in the target, two rows are new and carry identity values above the current one
		static KeepIdentityTarget[] KeepIdentitySource(int existingId)
		{
			return
			[
				new KeepIdentityTarget { Id = existingId,       Value = 20  },
				new KeepIdentityTarget { Id = existingId + 100, Value = 100 },
				new KeepIdentityTarget { Id = existingId + 200, Value = 200 },
			];
		}

		static int InsertKeepIdentityRow(ITable<KeepIdentityTarget> table)
		{
			table.Insert(() => new KeepIdentityTarget { Value = 1 });

			return table.Single().Id;
		}

		static (int Id, int Value)[] KeepIdentityRows(ITable<KeepIdentityTarget> table)
		{
			return table
				.OrderBy(t => t.Id)
				.AsEnumerable()
				.Select(t => (t.Id, t.Value))
				.ToArray();
		}

		[Test]
		public async Task KeepIdentity_DefaultInsert_InsertsSourceIdentity([IdentityInsertMergeDataContextSource] string context, [Values] bool async)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var merge = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched();

			var rows = async
				? await merge.MergeAsync()
				: merge.Merge();

			AssertRowCount(3, rows, context);

			var keptRows = KeepIdentityRows(table);

			keptRows.ShouldBe(
			[
				(existingId,       20),
				(existingId + 100, 100),
				(existingId + 200, 200),
			]);
		}

		[Test]
		public void KeepIdentity_WithoutKeepIdentity_GeneratesIdentity([IdentityInsertMergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var rows = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.Merge();

			AssertRowCount(3, rows, context);

			var result = KeepIdentityRows(table);

			result.Length.ShouldBe(3);
			result[0].ShouldBe((existingId, 20));

			result
				.Select(t => t.Value)
				.ShouldBe([20, 100, 200]);

			result
				.Skip(1)
				.Select(t => t.Id)
				.ShouldAllBe(id => id != existingId + 100 && id != existingId + 200);
		}

		[Test]
		public void KeepIdentity_SetterWithoutIdentity_GeneratesIdentity([IdentityInsertMergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var rows = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatched(s => new KeepIdentityTarget { Value = s.Value })
				.Merge();

			AssertRowCount(2, rows, context);

			var result = KeepIdentityRows(table);

			result
				.Select(t => t.Value)
				.ShouldBe([1, 100, 200]);

			result
				.Skip(1)
				.Select(t => t.Id)
				.ShouldAllBe(id => id != existingId + 100 && id != existingId + 200);
		}

		[Test]
		public void KeepIdentity_SetterWithIdentity_InsertsSetterIdentity([IdentityInsertMergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var rows = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatched(s => new KeepIdentityTarget { Id = s.Id + 1, Value = s.Value })
				.Merge();

			AssertRowCount(2, rows, context);

			var keptRows = KeepIdentityRows(table);

			keptRows.ShouldBe(
			[
				(existingId,       1),
				(existingId + 101, 100),
				(existingId + 201, 200),
			]);
		}

		// an insert operation with a condition and without a setter takes the identity column as well
		[Test]
		public void KeepIdentity_InsertWithCondition_InsertsSourceIdentity([IdentityInsertMergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var rows = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatchedAnd(s => s.Value == 200)
				.Merge();

			AssertRowCount(1, rows, context);

			var keptRows = KeepIdentityRows(table);

			keptRows.ShouldBe(
			[
				(existingId,       1),
				(existingId + 200, 200),
			]);
		}

		// Two insert operations: one without a setter (it inserts the identity column) and one whose setter leaves it out.
		// SQL Server allows one insert operation per command; Sybase ASE turns IDENTITY_INSERT on for the whole command and
		// rejects the insert that leaves the identity column out.
		[Test]
		[ThrowsForProvider("System.Data.SqlClient.SqlException",    TestProvName.AllSqlServerSystem, ErrorMessage = "An action of type 'WHEN NOT MATCHED' cannot appear more than once")]
		[ThrowsForProvider("Microsoft.Data.SqlClient.SqlException", TestProvName.AllSqlServerMS,     ErrorMessage = "An action of type 'WHEN NOT MATCHED' cannot appear more than once")]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException",     ProviderName.SybaseManaged,      ErrorMessage = "Explicit value must be specified for identity field")]
		[ThrowsForProvider("Sybase.Data.AseClient.AseException",    ProviderName.Sybase,             ErrorMessage = "Explicit value must be specified for identity field")]
		public void KeepIdentity_TwoInsertOperations(
			[IdentityInsertMergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var rows = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatchedAnd(s => s.Value == 200)
				.InsertWhenNotMatched(s => new KeepIdentityTarget { Value = s.Value })
				.Merge();

			AssertRowCount(2, rows, context);

			var result = KeepIdentityRows(table);

			result
				.Select(t => t.Value)
				.OrderBy(v => v)
				.ShouldBe([1, 100, 200]);

			result
				.Single(t => t.Value == 200)
				.Id
				.ShouldBe(existingId + 200);

			result
				.Single(t => t.Value == 100)
				.Id
				.ShouldNotBe(existingId + 100);
		}

		// update operations are not affected
		[Test]
		public void KeepIdentity_UpdateOnly_UpdatesValues([IdentityInsertMergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var rows = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.UpdateWhenMatched()
				.Merge();

			AssertRowCount(1, rows, context);

			KeepIdentityRows(table)
				.ShouldBe([(existingId, 20)]);
		}

		[Test]
		public void KeepIdentity_UsingTarget_UpdatesValues([IdentityInsertMergeDataContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var rows = table
				.Merge()
				.UsingTarget()
				.KeepIdentity()
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new KeepIdentityTarget { Value = s.Value + 1 })
				.Merge();

			AssertRowCount(1, rows, context);

			KeepIdentityRows(table)
				.ShouldBe([(existingId, 2)]);
		}

		[Test]
		public void KeepIdentity_MergeInto_InsertsSourceIdentity([IdentityInsertMergeDataContextSource] string context)
		{
			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable<KeepIdentityTarget>();
			using var source = db.CreateLocalTable<KeepIdentityTarget>("KeepIdentityMergeIntoSource");

			var existingId = InsertKeepIdentityRow(table);

			source.Insert(() => new KeepIdentityTarget { Value = 100 });

			var sourceId = source.Single().Id;

			var rows = source
				.Select(s => new KeepIdentityTarget { Id = s.Id + existingId + 100, Value = s.Value })
				.MergeInto(table)
				.KeepIdentity()
				.On((t, s) => t.Id == s.Id)
				.InsertWhenNotMatched()
				.Merge();

			AssertRowCount(1, rows, context);

			var keptRows = KeepIdentityRows(table);

			keptRows.ShouldBe(
			[
				(existingId,                  1),
				(sourceId + existingId + 100, 100),
			]);
		}

		[Test]
		public void KeepIdentity_SourceQuery_InsertsSourceIdentity([IdentityInsertMergeDataContextSource] string context)
		{
			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable<KeepIdentityTarget>();
			using var source = db.CreateLocalTable<KeepIdentityTarget>("KeepIdentitySource");

			var existingId = InsertKeepIdentityRow(table);

			source.Insert(() => new KeepIdentityTarget { Value = 1 });

			// the source table generates its own identity values: shift them above the target's
			var rows = table
				.Merge()
				.Using(source.Select(s => new KeepIdentityTarget { Id = s.Id + existingId + 100, Value = s.Value + 100 }))
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatched()
				.Merge();

			AssertRowCount(1, rows, context);

			var sourceId = source.Single().Id;

			var keptRows = KeepIdentityRows(table);

			keptRows.ShouldBe(
			[
				(existingId,                  1),
				(sourceId + existingId + 100, 101),
			]);
		}

		// a CTE source makes the SQL Server command start with WITH right after SET IDENTITY_INSERT ON
		[Test]
		public void KeepIdentity_CteSource_InsertsSourceIdentity([IdentityInsertMergeDataContextSource(TestProvName.AllSybase)] string context)
		{
			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable<KeepIdentityTarget>();
			using var source = db.CreateLocalTable<KeepIdentityTarget>("KeepIdentityCteSource");

			var existingId = InsertKeepIdentityRow(table);

			source.Insert(() => new KeepIdentityTarget { Value = 100 });

			var sourceId = source.Single().Id;

			var cte = source
				.Select(s => new KeepIdentityTarget { Id = s.Id + existingId + 100, Value = s.Value })
				.AsCte();

			table
				.Merge()
				.Using(cte)
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatched()
				.Merge();

			var keptRows = KeepIdentityRows(table);

			keptRows.ShouldBe(
			[
				(existingId,                  1),
				(sourceId + existingId + 100, 100),
			]);
		}

		[Test]
		public async Task KeepIdentity_MergeWithOutput_ReturnsSourceIdentity(
			// MERGE that returns rows: SQL Server (OUTPUT), PostgreSQL 17+ (RETURNING) and DuckDB; Sybase ASE has no OUTPUT clause
			[IncludeDataSources(true, TestProvName.AllSqlServer2008Plus, TestProvName.AllPostgreSQL17Plus, ProviderName.DuckDB)] string context,
			[Values] bool async)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			var merge = table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatched();

			var ids = new List<int>();

			if (async)
			{
				await foreach (var id in merge.MergeWithOutputAsync((a, deleted, inserted) => inserted.Id))
					ids.Add(id);
			}
			else
			{
				ids.AddRange(merge.MergeWithOutput((a, deleted, inserted) => inserted.Id));
			}

			ids
				.OrderBy(id => id)
				.ShouldBe([existingId + 100, existingId + 200]);
		}

		// Firebird identity values come from triggers (which replace inserted values) or from GENERATED ALWAYS columns
		// (which need a clause that fails for other columns), so KeepIdentity is rejected there, as in bulk copy. It is
		// rejected for an insert with a setter that assigns the identity column too; without KeepIdentity that insert works.
		[Test]
		public void KeepIdentity_Firebird_Throws([IncludeDataSources(true, TestProvName.AllFirebird3Plus)] string context, [Values] bool setter)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var merge = table
				.Merge()
				.Using(KeepIdentitySource(1))
				.KeepIdentity()
				.OnTargetKey();

			var insert = setter
				? merge.InsertWhenNotMatched(s => new KeepIdentityTarget { Id = s.Id, Value = s.Value })
				: merge.InsertWhenNotMatched();

			// the SQL is built on the server for a remote context, so the client gets the server's error
			var ex = Shouldly.Should.Throw<Exception>(() => insert.Merge());

			if (!context.IsRemote())
				ex.ShouldBeOfType<LinqToDBException>();

			ex
				.ToString()
				.ShouldContain(ErrorHelper.Firebird.Error_Merge_KeepIdentity);
		}

		// Tables created by Linq To DB on providers without identity insert support: DB2 creates GENERATED ALWAYS identity
		// columns, which reject explicit values; Oracle assigns identity values with a trigger, which replaces the inserted
		// values; Informix (SERIAL) and SAP HANA (GENERATED BY DEFAULT) keep them.
		[Test]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", TestProvName.AllDB2, ErrorMessage = "428C9")]
		public void KeepIdentity_OtherProviders_CreatedTable(
			[IncludeDataSources(TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllSapHana)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<KeepIdentityTarget>();

			var existingId = InsertKeepIdentityRow(table);

			table
				.Merge()
				.Using(KeepIdentitySource(existingId))
				.KeepIdentity()
				.OnTargetKey()
				.InsertWhenNotMatched()
				.Merge();

			var result = KeepIdentityRows(table);

			// the trigger on Oracle numbers the inserted rows in the order the database processes them
			result
				.Select(t => t.Value)
				.OrderBy(v => v)
				.ShouldBe([1, 100, 200]);

			if (context.IsAnyOf(TestProvName.AllOracle))
			{
				result
					.Skip(1)
					.Select(t => t.Id)
					.ShouldAllBe(id => id != existingId + 100 && id != existingId + 200);
			}
			else
			{
				result
					.Select(t => t.Id)
					.ShouldBe([existingId, existingId + 100, existingId + 200]);
			}
		}

		[Table("KeepIdentityAlways")]
		sealed class KeepIdentityAlways
		{
			[PrimaryKey, Identity] public int Id    { get; set; }
			[Column              ] public int Value { get; set; }
		}

		// GENERATED ALWAYS identity columns reject explicit values unless the insert says OVERRIDING SYSTEM VALUE, which
		// KeepIdentity adds to every insert operation that inserts an identity column: one without a setter, and one whose
		// setter assigns it. The remote context checks that the flag reaches the SQL builder on the server.
		// PostgreSQL only: OVERRIDING SYSTEM VALUE is PostgreSQL's, and 15 is where MERGE starts.
		[Test]
		public void KeepIdentity_PostgreSQLGeneratedAlways(
			[IncludeDataSources(true, TestProvName.AllPostgreSQL15Plus)] string context,
			[Values] bool setter)
		{
			using var dc = GetDataConnection(context.StripRemote());

			dc.Execute("DROP TABLE IF EXISTS \"KeepIdentityAlways\"");
			dc.Execute("CREATE TABLE \"KeepIdentityAlways\" (\"Id\" INT GENERATED ALWAYS AS IDENTITY PRIMARY KEY, \"Value\" INT NOT NULL)");

			try
			{
				using var db = GetDataContext(context);

				var table = db.GetTable<KeepIdentityAlways>();

				table.Insert(() => new KeepIdentityAlways { Value = 1 });

				var existingId = table.Single().Id;

				var source = new[]
				{
					new KeepIdentityAlways { Id = existingId,       Value = 20  },
					new KeepIdentityAlways { Id = existingId + 100, Value = 100 },
				};

				// without KeepIdentity an explicit identity value is rejected by the database
				var ex = Shouldly.Should.Throw<Exception>(() => table
					.Merge()
					.Using(source)
					.OnTargetKey()
					.InsertWhenNotMatched(s => new KeepIdentityAlways { Id = s.Id, Value = s.Value })
					.Merge());

				ex
					.ToString()
					.ShouldContain("428C9");

				var merge = table
					.Merge()
					.Using(source)
					.KeepIdentity()
					.OnTargetKey()
					.UpdateWhenMatched();

				var insert = setter
					? merge.InsertWhenNotMatched(s => new KeepIdentityAlways { Id = s.Id, Value = s.Value })
					: merge.InsertWhenNotMatched();

				var rows = insert.Merge();

				AssertRowCount(2, rows, context);

				table
					.OrderBy(t => t.Id)
					.Select(t => new { t.Id, t.Value })
					.ToArray()
					.ShouldBe([new { Id = existingId, Value = 20 }, new { Id = existingId + 100, Value = 100 }]);
			}
			finally
			{
				dc.Execute("DROP TABLE IF EXISTS \"KeepIdentityAlways\"");
			}
		}
	}
}
