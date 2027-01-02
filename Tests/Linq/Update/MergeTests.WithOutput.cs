using System;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	public partial class MergeTests
	{
		// DuckDB excluded: BasicSqlBuilder.GetTableAlias() returns null for SqlTableLikeSource (non-virtual method),
		// causing Source alias to be unresolved in RETURNING clause. Needs shared code change to fix.
		private const string SIMPLE_OUTPUT = $"{TestProvName.AllSqlServer2008Plus},{TestProvName.AllPostgreSQL17Plus},{TestProvName.AllFirebird3Plus},{ProviderName.DuckDB}";
		private const string SIMPLE_OUTPUT_WITH_SOURCE = $"{TestProvName.AllSqlServer2008Plus},{TestProvName.AllPostgreSQL17Plus},{TestProvName.AllFirebird3Plus}";
		private const string OUTPUT_WITH_ACTION = $"{TestProvName.AllSqlServer2008Plus},{TestProvName.AllPostgreSQL17Plus},{ProviderName.DuckDB}";
		private const string OUTPUT_WITH_ACTION_WITH_SOURCE = $"{TestProvName.AllSqlServer2008Plus},{TestProvName.AllPostgreSQL17Plus}";
		private const string OUTPUT_WITH_HISTORY = $"{TestProvName.AllSqlServer2008Plus},{TestProvName.AllFirebird3Plus},{TestProvName.AllPostgreSQL18Plus}";
		private const string OUTPUT_WITH_ACTION_AND_HISTORY = $"{TestProvName.AllSqlServer2008Plus},{TestProvName.AllPostgreSQL18Plus}";
		private const string OUTPUT_INTO_WITH_ACTION_AND_HISTORY = $"{TestProvName.AllSqlServer2008Plus}";

		[Test]
		public void MergeWithOutputFull([IncludeDataSources(true, OUTPUT_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutput((a, deleted, inserted) => new {a, deleted, inserted});

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.a.ShouldBe("INSERT");
			record.deleted.Id.ShouldBe(0);

			record.inserted.Id.ShouldBe(5);
			record.inserted.Field1.ShouldBe(10);
		}

		[Test]
		public void MergeWithOutputWithoutAction([IncludeDataSources(true, OUTPUT_WITH_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutput((a, deleted, inserted) => new { deleted, inserted});

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.deleted.Id.ShouldBe(0);

			record.inserted.Id.ShouldBe(5);
			record.inserted.Field1.ShouldBe(10);
		}

		[Test]
		public async Task MergeWithOutputFullAsync([IncludeDataSources(true, OUTPUT_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputAsync((a, deleted, inserted) => new {a, deleted, inserted});

			var cnt = 0;
			await foreach (var record in outputRows)
			{
				cnt++;

				record.a.ShouldBe("INSERT");
				record.deleted.Id.ShouldBe(0);

				record.inserted.Id.ShouldBe(5);
				record.inserted.Field1.ShouldBe(10);
			}

			Assert.That(cnt, Is.EqualTo(1));
		}

		[Test]
		public async Task MergeWithOutputWithoutActionAsync([IncludeDataSources(true, OUTPUT_WITH_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputAsync((a, deleted, inserted) => new {deleted, inserted});

			var hasRecord = false;
			await foreach (var record in outputRows)
			{
				Assert.That(hasRecord, Is.False);
				hasRecord = true;

				record.deleted.Id.ShouldBe(0);

				record.inserted.Id.ShouldBe(5);
				record.inserted.Field1.ShouldBe(10);
			}

			Assert.That(hasRecord, Is.True);
		}
		
		[Test]
		public async Task MergeWithOutputWithoutOldAsync([IncludeDataSources(true, OUTPUT_WITH_ACTION)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputAsync((a, deleted, inserted) => new {a, inserted});

			var cnt = 0;
			await foreach (var record in outputRows)
			{
				cnt++;

				record.a.ShouldBe("INSERT");

				record.inserted.Id.ShouldBe(5);
				record.inserted.Field1.ShouldBe(10);
			}

			Assert.That(cnt, Is.EqualTo(1));
		}

		[Test]
		public void MergeWithOutputProjected([IncludeDataSources(true, OUTPUT_WITH_ACTION)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutput((a, deleted, inserted) => new {a, inserted.Id});

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.a.ShouldBe("INSERT");

			record.Id.ShouldBe(5);
		}

		[Test]
		public void MergeWithOutputRepeatedColumn([IncludeDataSources(true, SIMPLE_OUTPUT)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var row = GetTarget(db)
				.Merge()
				.Using(GetSource1(db).Where(_ => _.Id == 5))
				.OnTargetKey()
				.InsertWhenNotMatched()
				.MergeWithOutput((a, deleted, inserted) => new { Key = inserted.Id, SameKey = inserted.Id, inserted.Field1 })
				.AsEnumerable()
				.Single();

			row.ShouldBe(new { Key = 5, SameKey = 5, Field1 = (int?)10 });
		}

		[Test]
		public void MergeWithOutputCapturedValue([IncludeDataSources(true, SIMPLE_OUTPUT)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var tag = $"run {iteration}";

			var row = GetTarget(db)
				.Merge()
				.Using(GetSource1(db).Where(_ => _.Id == 5))
				.OnTargetKey()
				.InsertWhenNotMatched()
				.MergeWithOutput((a, deleted, inserted) => new { Tag = tag, inserted.Id })
				.AsEnumerable()
				.Single();

			row.ShouldBe(new { Tag = tag, Id = 5 });
		}

		[Test]
		public void MergeWithOutputSource([IncludeDataSources(true, OUTPUT_WITH_ACTION_WITH_SOURCE)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutput((a, deleted, inserted, source) => new
					{
						source.Field1,
						Filed1 = Sql.AsSql(source.Field1.ToString()),
						a,
						Id = Sql.AsSql(inserted.Id.ToString())
					});

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.a.ShouldBe("INSERT");

			record.Id.ShouldBe("5");
		}

		[Test]
		public void MergeWithOutputSourceNoAction([IncludeDataSources(true, SIMPLE_OUTPUT_WITH_SOURCE)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutput((a, deleted, inserted, source) => new
					{
						source.Field1,
						Filed1 = Sql.AsSql(source.Field1.ToString()),
						Id = Sql.AsSql(inserted.Id.ToString())
					});

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Id.ShouldBe("5");
		}

		[Test]
		public void MergeWithOutputFromQuery([IncludeDataSources(true, SIMPLE_OUTPUT_WITH_SOURCE)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db))
					.OnTargetKey()
					.UpdateWhenMatchedAnd(
						(t, s) => s.Id == 3,
						(t, s) => new TestMapping1()
						{
							Field1 = t.Field1 + s.Field5
						})
					.MergeWithOutput((a, deleted, inserted, source) => new
					{
						// Field2 used only in output
						source.Field2
					});

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);
			var record = result[0];

			record.Field2.ShouldBe(3);
		}

		[Test]
		public void MergeWithOutputProjectedWithoutAction([IncludeDataSources(true, SIMPLE_OUTPUT)] string context)
		{
			using var db = GetDataContext(context);
			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutput((a, deleted, inserted) => new {inserted.Id});

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Id.ShouldBe(5);
		}

		sealed class InsertTempTable
		{
			public string? Action    { get; set; }
			public int     NewId     { get; set; }
			public int?    DeletedId { get; set; }
			public int?    SourceId  { get; set; }
		}

		[Test]
		public void MergeWithOutputInto([IncludeDataSources(false, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("#InsertTempTable");

			PrepareData(db);

			var table = GetTarget(db);

			var affected = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputInto(temp,
						(a, deleted, inserted, source) => new ()
						{
							Action    = a,
							NewId     = inserted.Id,
							DeletedId = deleted.Id,
							SourceId  = source.Id + 1
						}
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");
			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
			record.SourceId.ShouldBe(6);
		}
		
		[Test]
		public async Task MergeWithOutputIntoWithSourceAsync([IncludeDataSources(false, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("#InsertTempTable");

			PrepareData(db);

			var table = GetTarget(db);

			var affected = await table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputIntoAsync(temp,
						(a, deleted, inserted, source) => new ()
						{
							Action    = a,
							NewId     = inserted.Id,
							DeletedId = deleted.Id,
							SourceId  = source.Id + 1
						}
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");
			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
			record.SourceId.ShouldBe(6);
		}

		[Test]
		public void MergeWithOutputConditionalInto([IncludeDataSources(false, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("#InsertTempTable");

			PrepareData(db);

			var table = GetTarget(db);

			var affected = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputInto(temp,
						(a, deleted, inserted, source) => new ()
						{
							Action    = a == "DELETE" ? "Row Deleted" : a == "INSERT" ? "Row Inserted" : "Row Updated",
							NewId     = inserted.Id,
							DeletedId = deleted.Id,
							SourceId  = source.Id + 1
						}
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("Row Inserted");
			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
			record.SourceId.ShouldBe(6);
		}

		[Test]
		public void MergeWithOutputIntoTempTable([IncludeDataSources(false, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("InsertTempTable", tableOptions: TableOptions.IsTemporary);

			PrepareData(db);

			var table = GetTarget(db);

			var affected = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputInto(temp,
						(a, deleted, inserted) => new InsertTempTable { Action = a, NewId = inserted.Id, DeletedId = deleted.Id }
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);
			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");

			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
		}
		
		[Test]
		public void MergeWithOutputIntoTempTableByTableName([IncludeDataSources(false, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("InsertTempTable_42", tableOptions: TableOptions.IsTemporary);
			var tempRef = db.GetTable<InsertTempTable>()
					.TableOptions(TableOptions.IsTemporary)
					.TableName(temp.TableName);

			PrepareData(db);

			var table = GetTarget(db);

			var affected = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputInto(tempRef,
						(a, deleted, inserted) => new InsertTempTable { Action = a, NewId = inserted.Id, DeletedId = deleted.Id }
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);
			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");

			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
		}

		[Test]
		public void MergeWithOutputIntoNonTemp([IncludeDataSources(true, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateLocalTable<InsertTempTable>();
			PrepareData(db);

			var table = GetTarget(db);

			var affected = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputInto(temp,
						(a, deleted, inserted) => new InsertTempTable { Action = a, NewId = inserted.Id, DeletedId = deleted.Id }
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);
			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");

			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
		}

		[Test]
		public async Task MergeWithOutputIntoAsync([IncludeDataSources(OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("#InsertTempTable");

			PrepareData(db);

			var table = GetTarget(db);

			var affected = await table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputIntoAsync(temp,
						(a, deleted, inserted) => new InsertTempTable { Action = a, NewId = inserted.Id, DeletedId = deleted.Id }
					);

			affected.ShouldBe(1);

			var result = await temp.ToArrayAsync();

			result.Length.ShouldBe(1);
			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");

			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
		}

		[Test]
		public async Task MergeWithOutputIntoTempTableByTableNameAsync([IncludeDataSources(OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("InsertTempTable_42");
			var tempRef = db.GetTable<InsertTempTable>()
					.TableOptions(TableOptions.IsTemporary)
					.TableName(temp.TableName);

			PrepareData(db);

			var table = GetTarget(db);

			var affected = await table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputIntoAsync(tempRef,
						(a, deleted, inserted) => new InsertTempTable { Action = a, NewId = inserted.Id, DeletedId = deleted.Id }
					);

			affected.ShouldBe(1);

			var result = await temp.ToArrayAsync();

			result.Length.ShouldBe(1);
			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");

			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
		}

		[Test]
		public void MergeWithOutputIntoTempTableByTableNameWithSource([IncludeDataSources(false, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("InsertTempTable_42");
			var tempRef = db.GetTable<InsertTempTable>()
					.TableOptions(TableOptions.IsTemporary)
					.TableName(temp.TableName);

			PrepareData(db);

			var table = GetTarget(db);

			var affected = table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputInto(tempRef,
						(a, deleted, inserted, source) => new ()
						{
							Action    = a,
							NewId     = inserted.Id,
							DeletedId = deleted.Id,
							SourceId  = source.Id + 1
						}
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");
			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
			record.SourceId.ShouldBe(6);
		}

		[Test]
		public async Task MergeWithOutputIntoTempTableByTableNameWithSourceAsync([IncludeDataSources(false, OUTPUT_INTO_WITH_ACTION_AND_HISTORY)] string context)
		{
			using var db = GetDataContext(context);
			using var temp = db.CreateTempTable<InsertTempTable>("InsertTempTable_42");
			var tempRef = db.GetTable<InsertTempTable>()
					.TableOptions(TableOptions.IsTemporary)
					.TableName(temp.TableName);

			PrepareData(db);

			var table = GetTarget(db);

			var affected = await table
					.Merge()
					.Using(GetSource1(db).Where(_ => _.Id == 5))
					.OnTargetKey()
					.InsertWhenNotMatched()
					.MergeWithOutputIntoAsync(tempRef,
						(a, deleted, inserted, source) => new ()
						{
							Action    = a,
							NewId     = inserted.Id,
							DeletedId = deleted.Id,
							SourceId  = source.Id + 1
						}
					);

			affected.ShouldBe(1);

			var result = temp.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Action.ShouldBe("INSERT");
			record.NewId.ShouldBe(5);
			record.DeletedId.ShouldBeNull();
			record.SourceId.ShouldBe(6);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4213")]
		public void MergeWithOutputIntoCte([IncludeDataSources(false, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Where(x => x.FirstName == "unknown").AsCte()
				.Merge()
				.Using(db.Child)
				.On((dest, src) => dest.ID == src.ChildID)
				.UpdateWhenMatched((dest, temp) => new Model.Person()
				{
					MiddleName = "unpdated"
				})
				.MergeWithOutput((a, d, i) => i.Gender)
				.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5194")]
		public void MergeWithOutputAsTupleFactory([IncludeDataSources(true, SIMPLE_OUTPUT_WITH_SOURCE)] string context)
		{
			using var db = GetDataContext(context);

			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
				.Merge()
				.Using(GetSource1(db).Where(_ => _.Id == 5))
				.OnTargetKey()
				.InsertWhenNotMatched()
				.MergeWithOutput((a, deleted, inserted, source)
					=> Tuple.Create(
						source.Field1,
						Sql.AsSql(source.Field1.ToString()),
						Sql.AsSql(inserted.Id.ToString())));

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Item3.ShouldBe("5");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5194")]
		public void MergeWithOutputAsTupleConstructor([IncludeDataSources(true, SIMPLE_OUTPUT_WITH_SOURCE)] string context)
		{
			using var db = GetDataContext(context);

			PrepareData(db);

			var table = GetTarget(db);

			var outputRows = table
				.Merge()
				.Using(GetSource1(db).Where(_ => _.Id == 5))
				.OnTargetKey()
				.InsertWhenNotMatched()
				.MergeWithOutput((a, deleted, inserted, source)
					=> new Tuple<int?, string, string>(
						source.Field1,
						Sql.AsSql(source.Field1.ToString()!),
						Sql.AsSql(inserted.Id.ToString())));

			var result = outputRows.ToArray();

			result.Length.ShouldBe(1);

			var record = result[0];

			record.Item3.ShouldBe("5");
		}
	}
}
