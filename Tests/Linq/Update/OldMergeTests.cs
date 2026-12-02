using System;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Tests.Model;

namespace Tests.xUpdate
{
	[TestFixture]
	[Obsolete("Tests for obsolete API. Will be removed with API under question.")]
	public class OldMergeTests : TestBase
	{
		[Test]
		public void Merge(
			[MergeDataContextSource(
				false,
				TestProvName.AllInformix,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSybase,
				TestProvName.AllSapHana)]
			string context)
		{
			using var db = GetDataConnection(context);
			db.Merge(db.Types2);
		}

		[Test]
		public void MergeWithEmptySource(
			[DataSources(
				false,
				TestProvName.AllNativeAccess,
				TestProvName.AllInformix,
				TestProvName.AllSQLite,
				ProviderName.SqlCe,
				TestProvName.AllSqlServer2005)]
			string context)
		{
			using var db = GetDataConnection(context);
			db.Merge(Array.Empty<Person>());
		}

		[Test]
		public void MergeWithDelete(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataConnection(context);
			db.Merge(true, db.Types2);
		}

		[Test]
		public void MergeWithDeletePredicate1(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataConnection(context);
			db.Merge(t => t.ID > 5, db.Types2.Where(t => t.ID > 5));
		}

		[Test]
		public void MergeWithDeletePredicate2(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataConnection(context);
			db.Merge(db.Types2, t => t.ID > 5);
		}

		[Test]
		public async Task MergeWithDeletePredicate2Async(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataConnection(context);
			await db.MergeAsync(db.Types2, t => t.ID > 5);
		}

		[Test]
		public void MergeWithDeletePredicate3(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataConnection(context);
			var patient = db.Patient.First();
			db.Merge(db.Person, t => t.Patient == patient);
		}

		[Test]
		public void MergeWithDeletePredicate4(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataConnection(context);
			var patient = db.Patient.First().PersonID;
			db.Merge(db.Person, t => t.Patient!.PersonID == patient);
			patient++;
			db.Merge(db.Person, t => t.Patient!.PersonID == patient);
		}

		[Test]
		public void MergeWithDeletePredicate5(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllFirebird,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataConnection(context);
			db.Merge(db.Child, t => t.Parent!.ParentID == 2 && t.GrandChildren.Any(g => g.Child!.ChildID == 22));
		}

		[Table("AllTypes")]
		sealed class AllType
		{
			[PrimaryKey, Identity] public int ID;
			[Column(DataType = DataType.Char,  Length = 1)]  public char    charDataType;
			[Column(DataType = DataType.NChar, Length = 20)] public string? ncharDataType;
		}

		[Test]
		public void MergeChar1(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllSapHana)]
			string context)
		{
			ResetAllTypesIdentity(context);

			using (var db = GetDataConnection(context))
			using (db.BeginTransaction())
			{
				var id = ConvertTo<int>.From(db.GetTable<AllType>().InsertWithIdentity(() => new AllType
				{
					charDataType  = '\x0',
					ncharDataType = "\x0"
				}));

				db.Merge(db.GetTable<AllType>().Where(t => t.ID == id));
			}
		}

		[Test]
		public void MergeChar2(
			[MergeDataContextSource(
				false,
				ProviderName.DB2,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllSybase,
				TestProvName.AllInformix,
				TestProvName.AllSapHana)]
			string context)
		{
			using (var db = GetDataConnection(context))
			using (db.BeginTransaction())
			{
				db.Merge(new[]
				{
					new AllType
					{
						ID            = 10,
						charDataType  = '\x0',
						ncharDataType = "\x0"
					}
				});
			}
		}

		[Table]
		sealed class LegacyKeepIdentity
		{
			[PrimaryKey, Identity] public int Id    { get; set; }
			[Column              ] public int Value { get; set; }
		}

		[Test]
		public async Task MergeKeepIdentity([IdentityInsertMergeDataContextSource] string context, [Values] bool keepIdentity, [Values] bool async)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<LegacyKeepIdentity>();

			table.Insert(() => new LegacyKeepIdentity { Value = 1 });

			var existingId = table.Single().Id;

			var source = new[]
			{
				new LegacyKeepIdentity { Id = existingId,       Value = 20  },
				new LegacyKeepIdentity { Id = existingId + 100, Value = 100 },
			};

			var rows = async
				? await table.MergeAsync(source, keepIdentity: keepIdentity)
				: table.Merge(source, keepIdentity: keepIdentity);

			if (!context.IsAnyOf(TestProvName.AllSybase))
				Assert.That(rows, Is.EqualTo(2));

			var result = table.OrderBy(t => t.Value).ToArray();

			Assert.That(result.Select(t => t.Value), Is.EqualTo(new[] { 20, 100 }));
			Assert.That(result[0].Id, Is.EqualTo(existingId));

			if (keepIdentity)
				Assert.That(result[1].Id, Is.EqualTo(existingId + 100));
			else
				Assert.That(result[1].Id, Is.Not.EqualTo(existingId + 100));
		}

		[Test]
		public async Task MergeKeepIdentityDataConnection([IdentityInsertMergeDataContextSource(false)] string context, [Values] bool async)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<LegacyKeepIdentity>();

			table.Insert(() => new LegacyKeepIdentity { Value = 1 });

			var existingId = table.Single().Id;

			var source = new[] { new LegacyKeepIdentity { Id = existingId + 100, Value = 100 } };

			var rows = async
				? await db.MergeAsync(source, keepIdentity: true)
				: db.Merge(source, keepIdentity: true);

			if (!context.IsAnyOf(TestProvName.AllSybase))
				Assert.That(rows, Is.EqualTo(1));

			Assert.That(table.OrderBy(t => t.Id).Select(t => t.Id).ToArray(), Is.EqualTo(new[] { existingId, existingId + 100 }));
		}
	}
}
