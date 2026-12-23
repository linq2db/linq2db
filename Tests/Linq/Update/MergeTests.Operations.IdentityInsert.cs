using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.xUpdate
{
	public partial class MergeTests
	{
		[Test]
		public void ImplicitIdentityInsert([IdentityInsertMergeDataContextSource(false)] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				var idData = PrepareIdentityData(db, context);

				var nextId = db.GetTable<MPerson>().Select(_ => _.ID).Max() + 1;

				var rows = db.GetTable<MPerson>()
					.Merge()
					.Using(
						db.GetTable<MPerson>().Select(p => new MPerson()
						{
							ID         = p.ID + 50,
							FirstName  = p.FirstName,
							LastName   = p.LastName,
							Gender     = p.Gender,
							MiddleName = p.MiddleName
						}))
					.On((t, s) => t.ID + 50 == s.ID && t.FirstName != "first 3")
					.InsertWhenNotMatchedAnd(s => s.FirstName == "first 3")
					.Merge();

				var result = db.GetTable<MPerson>().OrderBy(_ => _.ID).ToList();

				AssertRowCount(1, rows, context);

				Assert.That(result, Has.Count.EqualTo(7));

				AssertPerson(idData.Persons[0], result[0]);
				AssertPerson(idData.Persons[1], result[1]);
				AssertPerson(idData.Persons[2], result[2]);
				AssertPerson(idData.Persons[3], result[3]);
				AssertPerson(idData.Persons[4], result[4]);
				AssertPerson(idData.Persons[5], result[5]);

				idData.Persons[2].ID = nextId;
				AssertPerson(idData.Persons[2], result[6]);
			}
		}

		[Test]
		public void ExplicitIdentityInsert([IdentityInsertMergeDataContextSource(false, TestProvName.AllSybase)]
			string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				var idData = PrepareIdentityData(db, context);

				var nextId = db.GetTable<MPerson>().Select(_ => _.ID).Max() + 1;

				var rows = db.GetTable<MPerson>()
					.Merge()
					.Using(db.GetTable<MPerson>())
					.On((t, s) => t.ID == s.ID && t.FirstName != "first 3")
					.InsertWhenNotMatchedAnd(
						s => s.Patient!.Diagnosis.Contains("sick"),
						s => new MPerson()
						{
							ID        = nextId + 1,
							FirstName = "Inserted 1",
							LastName  = "Inserted 2",
							Gender    = Gender.Male
						})
					.Merge();

				var result = db.GetTable<MPerson>().OrderBy(_ => _.ID).ToList();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(rows, Is.EqualTo(1));

					Assert.That(result, Has.Count.EqualTo(7));
				}

				AssertPerson(idData.Persons[0], result[0]);
				AssertPerson(idData.Persons[1], result[1]);
				AssertPerson(idData.Persons[2], result[2]);
				AssertPerson(idData.Persons[3], result[3]);
				AssertPerson(idData.Persons[4], result[4]);
				AssertPerson(idData.Persons[5], result[5]);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[6].ID, Is.EqualTo(nextId + 1));
					Assert.That(result[6].Gender, Is.EqualTo(Gender.Male));
					Assert.That(result[6].FirstName, Is.EqualTo("Inserted 1"));
					Assert.That(result[6].LastName, Is.EqualTo("Inserted 2"));
					Assert.That(result[6].MiddleName, Is.Null);
				}
			}
		}

		[Test]
		public void ExplicitNoIdentityInsert([IdentityInsertMergeDataContextSource(false, TestProvName.AllSybase)]
			string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (db.BeginTransaction())
			{
				var idData = PrepareIdentityData(db, context);

				var nextId = db.GetTable<MPerson>().Select(_ => _.ID).Max() + 1;

				var rows = db.GetTable<MPerson>()
					.Merge()
					.Using(db.GetTable<MPerson>())
					.On((t, s) => t.ID == s.ID && t.FirstName != "first 3")
					.InsertWhenNotMatchedAnd(
						s => s.Patient!.Diagnosis.Contains("sick"),
						s => new MPerson()
						{
							FirstName = "Inserted 1",
							LastName  = "Inserted 2",
							Gender    = Gender.Male
						})
					.Merge();

				var result = db.GetTable<MPerson>().OrderBy(_ => _.ID).ToList();

				AssertRowCount(1, rows, context);

				Assert.That(result, Has.Count.EqualTo(7));

				AssertPerson(idData.Persons[0], result[0]);
				AssertPerson(idData.Persons[1], result[1]);
				AssertPerson(idData.Persons[2], result[2]);
				AssertPerson(idData.Persons[3], result[3]);
				AssertPerson(idData.Persons[4], result[4]);
				AssertPerson(idData.Persons[5], result[5]);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[6].ID, Is.EqualTo(nextId));
					Assert.That(result[6].Gender, Is.EqualTo(Gender.Male));
					Assert.That(result[6].FirstName, Is.EqualTo("Inserted 1"));
					Assert.That(result[6].LastName, Is.EqualTo("Inserted 2"));
					Assert.That(result[6].MiddleName, Is.Null);
				}
			}
		}

		// see https://github.com/linq2db/linq2db/issues/914
		// rationale:
		// we shouldn't ignore SkipOnInsert attribute for insert operation with implicit field list
		[Test]
		public void ImplicitInsertIdentityWithSkipOnInsert(
			[IdentityInsertMergeDataContextSource] string context)
		{
			using var db = GetDataContext(context);
			var table = db.GetTable<TestMappingWithIdentity>();
			table.Delete();

			db.Insert(new TestMappingWithIdentity());

			var lastId = table.Select(_ => _.Id).Max();

			var source = new[]
				{
					new TestMappingWithIdentity()
					{
						Field = 22,
					},
					new TestMappingWithIdentity()
					{
						Field = 23
					}
				};

			var rows = table
					.Merge()
					.Using(source)
					.On((s, t) => s.Field == t.Field)
					.InsertWhenNotMatched()
					.Merge();

			var result = table.OrderBy(_ => _.Id).ToList();

			AssertRowCount(2, rows, context);

			Assert.That(result, Has.Count.EqualTo(3));

			var newRecord = new TestMapping1();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(lastId));
				Assert.That(result[0].Field, Is.Null);
				Assert.That(result[1].Id, Is.EqualTo(lastId + 1));
				Assert.That(result[1].Field, Is.EqualTo(22));
				Assert.That(result[2].Id, Is.EqualTo(lastId + 2));
				Assert.That(result[2].Field, Is.EqualTo(23));
			}
		}

		// Regression for parallel test execution (#5614): PrepareIdentityData builds and returns
		// per-invocation copies of the identity fixtures (Persons/Patients/Doctors), which it mutates
		// (DB-assigned identities, PersonID wiring). They must not be shared state: under parallel
		// execution two provider lanes run PrepareIdentityData concurrently, and sharing the arrays
		// corrupts each other's PersonIDs -> FK_Patient_Person violations and identity assertion
		// mismatches. This guards that each invocation owns independent data.
		[Test]
		public void IdentityFixtures_ArePerInvocation([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tx = db.BeginTransaction();

			var first  = PrepareIdentityData(db, context);
			var second = PrepareIdentityData(db, context);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(first.Persons,  Is.Not.SameAs(second.Persons));
				Assert.That(first.Patients, Is.Not.SameAs(second.Patients));
				Assert.That(first.Doctors,  Is.Not.SameAs(second.Doctors));
			}
		}

		// A SQL Server merge with an explicit identity value runs inside SET IDENTITY_INSERT ON/OFF. An error that aborts the
		// batch (a conversion error, MERGE error 8672, a timeout or a cancellation) skips the trailing OFF. Run as a plain batch,
		// that would leave IDENTITY_INSERT on for the connection: inserts that rely on the identity fail with "Explicit value
		// must be specified for identity column", and IDENTITY_INSERT for another table cannot be turned on. The merge runs in
		// an sp_executesql scope instead, which restores it: sent so by the client when the command has parameters, and wrapped
		// in EXEC sp_executesql when it has none. The tests run both forms: parameterized == false inlines every value.
		// Sybase ASE is not covered: it keeps identity_insert set by a batch that failed, even inside a procedure or exec().
		[Table]
		sealed class IdentityInsertLeak
		{
			[PrimaryKey, Identity] public int     Id    { get; set; }
			[Column              ] public string? Value { get; set; }
		}

		const string IdentityInsertLeakOther = "IdentityInsertLeakOther";

		// a CTE source makes the command start with WITH, which SQL Server accepts only after a terminated
		// SET IDENTITY_INSERT statement (Sybase has no CTE in MERGE)
		[Test]
		public void ExplicitIdentityInsert_CteSource([IdentityInsertMergeDataContextSource(TestProvName.AllSybase)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var source = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			target.Insert(() => new IdentityInsertLeak { Value = "1" });
			source.Insert(() => new IdentityInsertLeak { Value = "100" });

			var existingId = target.Single().Id;
			var sourceId   = source.Single().Id;

			var cte = source
				.Select(s => new IdentityInsertLeak { Id = s.Id + existingId + 100, Value = s.Value })
				.AsCte();

			target
				.Merge()
				.Using(cte)
				.OnTargetKey()
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = s.Id, Value = s.Value })
				.Merge();

			target
				.OrderBy(t => t.Id)
				.Select(t => t.Id)
				.ToArray()
				.ShouldBe([existingId, sourceId + existingId + 100]);
		}

		// a failed conversion (245) aborts the batch. SQL Server only: error 245 is SQL Server's, and 2008 is where MERGE starts.
		[Test]
		public async Task ExplicitIdentityInsert_BatchAbortingError_ResetsIdentityInsert(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context,
			[Values] bool async,
			[Values] bool parameterized)
		{
			using var db     = GetIdentityInsertLeakConnection(context, parameterized);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var other  = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			var suffix = "!";

			var merge = target
				.Merge()
				.Using(new[] { new IdentityInsertLeak { Id = 1, Value = "not a number" } })
				.OnTargetKey()
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = Sql.ConvertTo<int>.From(s.Value), Value = s.Value + suffix });

			var ex = async
				? await Shouldly.Should.ThrowAsync<DbException>(() => merge.MergeAsync())
				: Shouldly.Should.Throw<DbException>(() => merge.Merge());

			GetErrorNumber(ex)
				.ShouldBe(245);

			AssertSentThroughSpExecuteSql(db, parameterized);

			AssertIdentityInsertIsOff(target, other);
		}

		// MERGE error 8672 is SQL Server's
		[Test]
		public async Task ExplicitIdentityInsert_MergeError8672_ResetsIdentityInsert(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context,
			[Values] bool async,
			[Values] bool parameterized)
		{
			using var db     = GetIdentityInsertLeakConnection(context, parameterized);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var other  = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			target.Insert(() => new IdentityInsertLeak { Value = "1" });

			var suffix = "!";

			// two source rows match one target row: error 8672 aborts the batch even with default settings
			var merge = target
				.Merge()
				.Using(new[]
				{
					new IdentityInsertLeak { Id = 1, Value = "a" },
					new IdentityInsertLeak { Id = 1, Value = "b" },
					new IdentityInsertLeak { Id = 5, Value = "c" },
				})
				.OnTargetKey()
				.UpdateWhenMatched((t, s) => new IdentityInsertLeak { Value = s.Value + suffix })
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = s.Id, Value = s.Value + suffix });

			var ex = async
				? await Shouldly.Should.ThrowAsync<DbException>(() => merge.MergeAsync())
				: Shouldly.Should.Throw<DbException>(() => merge.Merge());

			GetErrorNumber(ex)
				.ShouldBe(8672);

			AssertSentThroughSpExecuteSql(db, parameterized);

			AssertIdentityInsertIsOff(target, other);
		}

		public enum IdentityInsertLeakMode
		{
			Merge,
			MergeAsync,
			MergeAsyncCancelled,
			MergeWithOutput,
			MergeWithOutputAsync,
		}

		// A timeout or a cancellation stops the batch on the client side, so no server-side handler runs.
		// SQL Server only: the blocking lock below uses its table hints.
		[Test]
		public async Task ExplicitIdentityInsert_TimeoutOrCancel_ResetsIdentityInsert(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context,
			[Values] IdentityInsertLeakMode mode,
			[Values] bool parameterized)
		{
			using var db     = GetIdentityInsertLeakConnection(context, parameterized);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var other  = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			var suffix = "!";

			var merge = target
				.Merge()
				.Using(new[] { new IdentityInsertLeak { Id = 10, Value = "10" } })
				.OnTargetKey()
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = s.Id, Value = s.Value + suffix });

			// another session holds an exclusive lock on the target, so the merge waits until it is stopped
			using (var blocker = GetDataConnection(context))
			using (blocker.BeginTransaction())
			{
				blocker.Execute<int>("SELECT COUNT(*) FROM [IdentityInsertLeak] WITH (TABLOCKX, HOLDLOCK)");

				if (mode != IdentityInsertLeakMode.MergeAsyncCancelled)
					db.CommandTimeout = 1;

				using var cts = new CancellationTokenSource();

				switch (mode)
				{
					case IdentityInsertLeakMode.Merge:
						Assert.That(() => merge.Merge(), Throws.InstanceOf<DbException>());
						break;
					case IdentityInsertLeakMode.MergeAsync:
						await Assert.ThatAsync(() => merge.MergeAsync(), Throws.InstanceOf<DbException>());
						break;
					case IdentityInsertLeakMode.MergeAsyncCancelled:
						cts.CancelAfter(TimeSpan.FromSeconds(1));
						await Assert.ThatAsync(() => merge.MergeAsync(cts.Token), Throws.Exception);
						break;
					case IdentityInsertLeakMode.MergeWithOutput:
						var output = merge.MergeWithOutput((a, d, i) => i.Id);

						Assert.That(() => output.ToList(), Throws.InstanceOf<DbException>());
						break;
					case IdentityInsertLeakMode.MergeWithOutputAsync:
						var outputAsync = merge.MergeWithOutputAsync((a, d, i) => i.Id);

						await Assert.ThatAsync(
							async () =>
							{
								await foreach (var _ in outputAsync)
								{
								}
							},
							Throws.InstanceOf<DbException>());
						break;
				}
			}

			db.ResetCommandTimeout();

			AssertSentThroughSpExecuteSql(db, parameterized);

			AssertIdentityInsertIsOff(target, other);
		}

		// A MergeWithOutput abandoned before its end (SqlClient drains the rest on close) leaves IDENTITY_INSERT off as well.
		// SQL Server only: Sybase has no OUTPUT clause.
		[Test]
		public async Task ExplicitIdentityInsert_MergeWithOutput_ReaderClosedEarly(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context,
			[Values] bool async,
			[Values] bool readToEnd,
			[Values] bool parameterized)
		{
			using var db     = GetIdentityInsertLeakConnection(context, parameterized);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var other  = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			var suffix = "!";

			var merge = target
				.Merge()
				.Using(new[]
				{
					new IdentityInsertLeak { Id = 10, Value = "10" },
					new IdentityInsertLeak { Id = 20, Value = "20" },
				})
				.OnTargetKey()
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = s.Id, Value = s.Value + suffix });

			var ids = new List<int>();

			if (async)
			{
				await foreach (var id in merge.MergeWithOutputAsync((a, d, i) => i.Id))
				{
					ids.Add(id);

					if (!readToEnd)
						break;
				}
			}
			else
			{
				foreach (var id in merge.MergeWithOutput((a, d, i) => i.Id))
				{
					ids.Add(id);

					if (!readToEnd)
						break;
				}
			}

			ids.Count.ShouldBe(readToEnd ? 2 : 1);

			AssertSentThroughSpExecuteSql(db, parameterized);

			AssertIdentityInsertIsOff(target, other);
		}

		// A MERGE that fails while it returns its OUTPUT rows raises its error, and does not return fewer rows instead.
		// SQL Server only: Sybase has no OUTPUT clause.
		[Test]
		public async Task ExplicitIdentityInsert_MergeWithOutputError_Throws(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context,
			[Values] bool async,
			[Values] bool parameterized)
		{
			using var db     = GetIdentityInsertLeakConnection(context, parameterized);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var other  = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			var suffix = "!";

			var merge = target
				.Merge()
				.Using(new[] { new IdentityInsertLeak { Id = 1, Value = "not a number" } })
				.OnTargetKey()
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = Sql.ConvertTo<int>.From(s.Value), Value = s.Value + suffix });

			if (async)
			{
				var output = merge.MergeWithOutputAsync((a, d, i) => i.Id);

				await Assert.ThatAsync(
					async () =>
					{
						await foreach (var _ in output)
						{
						}
					},
					Throws.InstanceOf<DbException>());
			}
			else
			{
				var output = merge.MergeWithOutput((a, d, i) => i.Id);

				Assert.That(() => output.ToList(), Throws.InstanceOf<DbException>());
			}

			AssertSentThroughSpExecuteSql(db, parameterized);

			AssertIdentityInsertIsOff(target, other);
		}

		// A trigger error that does not roll back leaves the merged row in place, as it does for a merge without an
		// explicit identity value. SQL Server only: the trigger is written in T-SQL.
		[Test]
		public void ExplicitIdentityInsert_TriggerErrorWithoutRollback_KeepsRow(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db     = GetDataConnection(context);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var other  = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			db.Execute("CREATE TRIGGER [IdentityInsertLeak_Insert] ON [IdentityInsertLeak] AFTER INSERT AS BEGIN RAISERROR('trigger error', 16, 1); END");

			var merge = target
				.Merge()
				.Using(new[] { new IdentityInsertLeak { Id = 10, Value = "10" } })
				.OnTargetKey()
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = s.Id, Value = s.Value });

			Assert.That(() => merge.Merge(), Throws.InstanceOf<DbException>());

			db.Execute("DROP TRIGGER [IdentityInsertLeak_Insert]");

			target
				.Count(r => r.Id == 10)
				.ShouldBe(1);

			AssertIdentityInsertIsOff(target, other);
		}

		// The client receives the server's errors unchanged: the duplicate key error followed by "The statement has been
		// terminated". SQL Server only: the error numbers are SQL Server's.
		[Test]
		public void ExplicitIdentityInsert_DuplicateKey_KeepsErrorList(
			[IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db     = GetDataConnection(context);
			using var target = db.CreateLocalTable<IdentityInsertLeak>();
			using var other  = db.CreateLocalTable<IdentityInsertLeak>(IdentityInsertLeakOther);

			var merge = target
				.Merge()
				.Using(new[]
				{
					new IdentityInsertLeak { Id = 7, Value = "a" },
					new IdentityInsertLeak { Id = 7, Value = "b" },
				})
				.On((t, s) => t.Value == s.Value)
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = s.Id, Value = s.Value });

			var ex = Shouldly.Should.Throw<DbException>(() => merge.Merge());

			var errors = (IEnumerable)ex
				.GetType()
				.GetProperty("Errors")!
				.GetValue(ex)!;

			var numbers = errors
				.Cast<object>()
				.Select(e => (int)e.GetType().GetProperty("Number")!.GetValue(e)!)
				.ToArray();

			numbers.ShouldBe([2627, 3621]);

			AssertIdentityInsertIsOff(target, other);
		}

		DataConnection GetIdentityInsertLeakConnection(string context, bool parameterized)
		{
			var db = GetDataConnection(context);

			db.InlineParameters = !parameterized;

			return db;
		}

		// parameterized selects the form the merge reaches the server in: a command with parameters is sent through
		// sp_executesql by the client, one without is wrapped in EXEC sp_executesql. Were a merge of a parameterized test to
		// stop producing a parameter, both arms would run the wrapped form.
		static void AssertSentThroughSpExecuteSql(DataConnection db, bool parameterized)
		{
			var lastQuery = db.LastQuery.ShouldNotBeNull();

			lastQuery.ShouldContain("MERGE");

			if (parameterized)
				lastQuery.ShouldNotContain("sp_executesql");
			else
				lastQuery.ShouldContain("EXEC sp_executesql N'");
		}

		// IDENTITY_INSERT is off again on this session: an insert relying on the identity works, and IDENTITY_INSERT can be
		// turned on for another table.
		static void AssertIdentityInsertIsOff(ITable<IdentityInsertLeak> target, ITable<IdentityInsertLeak> other)
		{
			target.Insert(() => new IdentityInsertLeak { Value = "after" });

			other
				.Merge()
				.Using(new[] { new IdentityInsertLeak { Id = 100, Value = "100" } })
				.OnTargetKey()
				.InsertWhenNotMatched(s => new IdentityInsertLeak { Id = s.Id, Value = s.Value })
				.Merge();

			var otherIds = other
				.Select(r => r.Id)
				.ToList();

			otherIds.ShouldBe([100]);

			target
				.Count(r => r.Value == "after")
				.ShouldBe(1);
		}

		static int GetErrorNumber(Exception ex)
		{
			// SqlException.Number (both SqlClient packages)
			return (int)ex
				.GetType()
				.GetProperty("Number")!
				.GetValue(ex)!;
		}

		#region Test Data (Identity/Association Tests)
		[Table("Doctor")]
		public class MDoctor
		{
			[PrimaryKey] public int    PersonID;
			[Column    ] public string Taxonomy = null!;
		}

		[Table("Patient")]
		public class MPatient
		{
			[PrimaryKey] public int    PersonID;
			[Column    ] public string Diagnosis = null!;

			[Association(ThisKey = nameof(PersonID), OtherKey = nameof(MPerson.ID), CanBeNull = false)]
			public MPerson Person = null!;
		}

		[Table("Person")]
		public class MPerson
		{
			[Column("PersonID", Configuration = ProviderName.ClickHouse)]
			[Column("PersonID", IsIdentity = true), PrimaryKey]
														   public int     ID;
			[Column(CanBeNull = false)                   ] public string  FirstName { get; set; } = null!;
			[Column(CanBeNull = false)                   ] public string  LastName = null!;
			[Column                                      ] public string? MiddleName;
			[Column(DataType = DataType.Char, Length = 1)] public Gender  Gender;

			[Association(ThisKey = "ID", OtherKey = "PersonID", CanBeNull = false)]
			public MPatient Patient = null!;

			[Association(QueryExpressionMethod = nameof(Query), CanBeNull = false)]
			public MPatient PatientQuery = null!;

			static Expression<Func<MPerson, IDataContext, IQueryable<MPatient>>> Query
				=> (t, ctx) => ctx.GetTable<MPatient>().Where(p => p.PersonID == t.ID);
		}

		private static void AssertPerson(MPerson expected, MPerson actual)
		{
			using (Assert.EnterMultipleScope())
			{
				Assert.That(actual.ID, Is.EqualTo(expected.ID));
				Assert.That(actual.Gender, Is.EqualTo(expected.Gender));
				Assert.That(actual.FirstName, Is.EqualTo(expected.FirstName));
				Assert.That(actual.LastName, Is.EqualTo(expected.LastName));
				Assert.That(actual.MiddleName, Is.EqualTo(expected.MiddleName));
			}
		}

		private sealed class IdentityData
		{
			public IdentityData(MPerson[] persons, MPatient[] patients, MDoctor[] doctors)
			{
				Persons  = persons;
				Patients = patients;
				Doctors  = doctors;
			}

			public MPerson[]  Persons  { get; }
			public MPatient[] Patients { get; }
			public MDoctor[]  Doctors  { get; }
		}

		// Returns per-invocation copies of the identity fixtures. They are mutated below (DB-assigned
		// identities, PersonID wiring), so building them locally per call isolates the data between
		// concurrently-running provider lanes under parallel execution (#5614) — sharing static
		// instances let two lanes corrupt each other's PersonIDs, causing FK_Patient_Person violations
		// and identity assertion mismatches.
		private IdentityData PrepareIdentityData(ITestDataContext db, string context)
		{
			using var _1 = new DisableBaseline("Test Setup");
			using var _2 = new DisableLogging();

			var persons = new[]
			{
				new MPerson() { ID = 101, Gender = Gender.Female,  FirstName = "first 1",  LastName = "last 1" },
				new MPerson() { ID = 102, Gender = Gender.Male,    FirstName = "first 2",  LastName = "last 2" },
				new MPerson() { ID = 103, Gender = Gender.Other,   FirstName = "first 3",  LastName = "last 3" },
				new MPerson() { ID = 104, Gender = Gender.Unknown, FirstName = "first 4",  LastName = "last 4" },
				new MPerson() { ID = 105, Gender = Gender.Female,  FirstName = "first 5",  LastName = "last 5" },
				new MPerson() { ID = 106, Gender = Gender.Male,    FirstName = "first 6",  LastName = "last 6" },
			};

			var doctors = new[]
			{
				new MDoctor() { PersonID = 105, Taxonomy = "Dr. Lector" },
				new MDoctor() { PersonID = 106, Taxonomy = "Dr. who???" },
			};

			var patients = new[]
			{
				new MPatient() { PersonID = 102, Diagnosis = "sick" },
				new MPatient() { PersonID = 103, Diagnosis = "very sick" },
			};

			// DuckDB bug: references, removed in transaction, still 'alive' till commit
			// so we cannot clear Person
			var update = db.ContextName.IsAnyOf(TestProvName.AllDuckDB);

			db.Patient.Delete();
			db.Doctor .Delete();
			if (!update)
				db.Person .Delete();

			var id = 1;
			foreach (var person in persons)
			{
				person.ID = id++;

				if (update)
				{
					if (db.Update(person) == 0)
						db.Insert(person);
				}
				else
					person.ID = Convert.ToInt32(db.InsertWithIdentity(person));
			}

			doctors[0].PersonID = persons[4].ID;
			doctors[1].PersonID = persons[5].ID;

			foreach (var doctor in doctors)
				db.Insert(doctor);

			patients[0].PersonID = persons[2].ID;
			patients[1].PersonID = persons[3].ID;

			foreach (var patient in patients)
				db.Insert(patient);

			return new IdentityData(persons, patients, doctors);
		}
		#endregion
	}
}
