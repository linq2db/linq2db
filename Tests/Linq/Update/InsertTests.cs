using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.SQLite;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Tools;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

#region ReSharper disable
// ReSharper disable ConvertToConstant.Local
#endregion

namespace Tests.xUpdate
{
	[TestFixture]
	public class InsertTests : TestBase
	{
		[Test]
		[NoBaselines("Client-side Guid generation", Configurations = [TestProvName.AllSapHana, TestProvName.AllYdb, TestProvName.AllAccessLibRed])]
		public void DistinctInsert1(
			[DataSources(
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllPostgreSQL12Minus,
				TestProvName.AllSQLite,
				TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);
			db.BeginTransaction();

			try
			{
				db.Types.Delete(c => c.ID > 1000);

				var cnt = db
						.Types
						.Select(_ => Math.Floor(_.ID / 3.0))
						.Distinct()
						.Insert(db.Types, _ => new LinqDataTypes
						{
							ID        = (int)(_ + 1001),
							GuidValue = Sql.NewGuid(),
							BoolValue = true
						});

				if (context.SupportsRowcount())
					Assert.That(
						cnt, Is.EqualTo(Types.Select(_ => _.ID / 3).Distinct().Count()));
			}
			finally
			{
				db.Types.Delete(c => c.ID > 1000);
			}
		}

		[Test]
		[NoBaselines("Client-side Guid generation", Configurations = [TestProvName.AllSapHana, TestProvName.AllYdb, TestProvName.AllAccessLibRed])]
		public void DistinctInsert2(
			[DataSources(
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllPostgreSQL12Minus,
				TestProvName.AllSQLite,
				TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.Types.Delete(c => c.ID > 1000);

				var cnt = db.Types
						.Select(_ => Math.Floor(_.ID / 3.0))
						.Distinct()
						.Into(db.Types)
							.Value(t => t.ID,        t => (int)(t + 1001))
							.Value(t => t.GuidValue, t => Sql.NewGuid())
							.Value(t => t.BoolValue, t => true)
						.Insert();

				if (context.SupportsRowcount())
					Assert.That(
						cnt, Is.EqualTo(Types.Select(_ => _.ID / 3).Distinct().Count()));
			}
			finally
			{
				db.Types.Delete(c => c.ID > 1000);
			}
		}

		[Test]
		public void Insert1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db.Child
						.Insert(() => new Child
						{
							ParentID = 1,
							ChildID  = id
						});
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db
							.Into(db.Child)
								.Value(c => c.ParentID, () => 1)
								.Value(c => c.ChildID,  () => id)
							.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public async Task Insert2Async([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				await db.Child.DeleteAsync(c => c.ChildID > 1000);

				var cnt = await db
							.Into(db.Child)
								.Value(c => c.ParentID, () => 1)
								.Value(c => c.ChildID,  () => id)
							.InsertAsync();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(await db.Child.CountAsync(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				await db.Child.DeleteAsync(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db.Child
							.Where(c => c.ChildID == 11)
							.Insert(db.Child, c => new Child
							{
								ParentID = c.ParentID,
								ChildID  = id
							});
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public async Task Insert3Async([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				await db.Child.DeleteAsync(c => c.ChildID > 1000);

				var cnt = await db.Child
							.Where(c => c.ChildID == 11)
							.InsertAsync(db.Child, c => new Child
							{
								ParentID = c.ParentID,
								ChildID  = id
							});
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(await db.Child.CountAsync(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				await db.Child.DeleteAsync(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert31([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db.Child
						.Where(c => c.ChildID == 11)
						.Select(c => new Child
						{
							ParentID = c.ParentID,
							ChildID  = id
						})
						.Insert(db.Child, c => c);
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db.Child
							.Where(c => c.ChildID == 11)
							.Into(db.Child)
								.Value(c => c.ParentID, c  => c.ParentID)
								.Value(c => c.ChildID,  () => id)
							.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert4String([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var id = 1;

			var insertable = db.Child
					.Where(c => c.ChildID == 111)
					.Into(db.Child)
					.Value(c => c.ParentID, c => c.ParentID)
					.Value(c => c.ChildID, () => id);

			var sql = insertable.Insert();
		}

		[Test]
		public async Task Insert4Async([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				await db.Child.DeleteAsync(c => c.ChildID > 1000);

				var cnt = await db.Child
							.Where(c => c.ChildID == 11)
							.Into(db.Child)
								.Value(c => c.ParentID, c  => c.ParentID)
								.Value(c => c.ChildID,  () => id)
							.InsertAsync();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(await db.Child.CountAsync(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				await db.Child.DeleteAsync(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db.Child
							.Where(c => c.ChildID == 11)
							.Into(db.Child)
								.Value(c => c.ParentID, c => c.ParentID)
								.Value(c => c.ChildID,  id)
							.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.Parent.Delete(p => p.Value1 == 11);

				var cnt = db.Child
							.Where(c => c.ChildID == 11)
							.Into(db.Parent)
								.Value(p => p.ParentID, c => c.ParentID + 1000)
								.Value(p => p.Value1,   c => (int?)c.ChildID)
							.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Parent.Count(p => p.Value1 == 11), Is.EqualTo(1));
			}
			finally
			{
				db.Parent.Delete(p => p.Value1 == 11);
			}
		}

		sealed class InsertTable
		{
			[PrimaryKey]
			public int Id { get; set; }
			[Column]
			public DateTime? CreatedOn { get; set; }
			[Column]
			public DateTime? ModifiedOn { get; set; }
		}

		[Test]
		public void Insert6WithSameFields([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new InsertTable{Id = 1, CreatedOn = TestData.DateTime, ModifiedOn = TestData.DateTime},
				new InsertTable{Id = 2, CreatedOn = TestData.DateTime, ModifiedOn = TestData.DateTime},
			});
			var affected = table
					.Where(c => c.Id > 0)
					.Into(table)
					.Value(p => p.Id, c => c.Id + 10)
					.Value(p => p.CreatedOn,  c => Sql.CurrentTimestamp)
					.Value(p => p.ModifiedOn, c => Sql.CurrentTimestamp)
					.Insert();

			if (context.SupportsRowcount())
				Assert.That(affected, Is.EqualTo(2));
		}

		[Test]
		public void Insert7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db
						.Child
							.Value(c => c.ChildID,  () => id)
							.Value(c => c.ParentID, 1)
						.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert8([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ChildID > 1000);

				var cnt = db
						.Child
							.Value(c => c.ParentID, 1)
							.Value(c => c.ChildID,  () => id)
						.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ChildID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ChildID > 1000);
			}
		}

		[Test]
		public void Insert9([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Child.Delete(c => c.ParentID > 1000);
				db.Parent.Delete(p => p.ParentID > 1000);

				db.Insert(new Parent { ParentID = id, Value1 = id });

				var cnt = db.Parent
						.Where(p => p.ParentID == id)
						.Insert(db.Child, p => new Child
						{
							ParentID = p.ParentID,
							ChildID  = p.ParentID,
						});
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Child.Count(c => c.ParentID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Child.Delete(c => c.ParentID > 1000);
				db.Parent.Delete(p => p.ParentID > 1000);
			}
		}

		[Table("LinqDataTypes")]
		public class LinqDataTypesArrayTest
		{
			[Column] public int       ID;
			[Column(Precision = 6, Scale = 2, Configuration = ProviderName.Ydb)]
			[Column] public decimal   MoneyValue;
			[Column] public DateTime? DateTimeValue;
			[Column] public bool      BoolValue;
			[Column] public Guid      GuidValue;
			[Column] public byte[]?   BinaryValue;
			[Column] public short     SmallIntValue;
		}

		[Test]
		public void InsertArray1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var types = db.GetTable<LinqDataTypesArrayTest>();

			try
			{
				types.Delete(t => t.ID > 1000);
				types.Insert(() => new LinqDataTypesArrayTest { ID = 1001, BoolValue = true, BinaryValue = null });

				Assert.That(types.Single(t => t.ID == 1001).BinaryValue, Is.Null);
			}
			finally
			{
				types.Delete(t => t.ID > 1000);
			}
		}

		[Test]
		public void InsertArray2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var types = db.GetTable<LinqDataTypesArrayTest>();

			try
			{
				types.Delete(t => t.ID > 1000);

				byte[]? arr = null;

				types.Insert(() => new LinqDataTypesArrayTest { ID = 1001, BoolValue = true, BinaryValue = arr });

				var res = types.Single(t => t.ID == 1001).BinaryValue;

				Assert.That(res, Is.Null);
			}
			finally
			{
				types.Delete(t => t.ID > 1000);
			}
		}

		[Test]
		public void InsertArray3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var types = db.GetTable<LinqDataTypesArrayTest>();

			try
			{
				types.Delete(t => t.ID > 1000);

				var arr = new byte[] { 1, 2, 3, 4 };

				types.Insert(() => new LinqDataTypesArrayTest { ID = 1001, BoolValue = true, BinaryValue = arr });

				var res = types.Single(t => t.ID == 1001).BinaryValue;

				Assert.That(res, Is.EqualTo(arr));
			}
			finally
			{
				types.Delete(t => t.ID > 1000);
			}
		}

		[Test]
		public void InsertArray4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var types = db.GetTable<LinqDataTypesArrayTest>();

			try
			{
				types.Delete(t => t.ID > 1000);

				var arr = new byte[] { 1, 2, 3, 4 };

				db.Insert(new LinqDataTypesArrayTest { ID = 1001, BoolValue = true, BinaryValue = arr });

				var res = types.Single(t => t.ID == 1001).BinaryValue;

				Assert.That(res, Is.EqualTo(arr));
			}
			finally
			{
				types.Delete(t => t.ID > 1000);
			}
		}

		[Test]
		public void InsertUnion1([DataSources] string context)
		{
			Child.Count();

			using var db = GetDataContext(context);
			try
			{
				db.Parent.Delete(p => p.ParentID > 1000);

				var q =
						db.Child.     Select(c => new Parent { ParentID = c.ParentID,      Value1 = (int) Math.Floor(c.ChildID / 10.0) }).Union(
						db.GrandChild.Select(c => new Parent { ParentID = c.ParentID ?? 0, Value1 = (int?)Math.Floor((c.GrandChildID ?? 0) / 100.0) }));

				q.Insert(db.Parent, p => new Parent
				{
					ParentID = p.ParentID + 1000,
					Value1 = p.Value1
				});

				Assert.That(
					db.Parent.Count(c => c.ParentID > 1000), Is.EqualTo(Child.Select(c => new { ParentID = c.ParentID }).Union(
					GrandChild.Select(c => new { ParentID = c.ParentID ?? 0 })).Count()));
			}
			finally
			{
				db.Parent.Delete(p => p.ParentID > 1000);
			}
		}

		[Test]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Syntax error (missing operator)")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Syntax error (missing operator)")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", TestProvName.AllInformix, ErrorMessage = "A syntax error has occurred")]
		public void InsertConcat([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.Parent.Delete(p => p.ParentID > 1000);

				// a plain setter keeps the set operator on the insert's own source
				db.Parent
					.Where(p => p.ParentID == 1)
					.Select(p => new Parent { ParentID = p.ParentID + 1000, Value1 = p.Value1 })
					.Concat(db.Parent
						.Where(p => p.ParentID == 2)
						.Select(p => new Parent { ParentID = p.ParentID + 1000, Value1 = p.Value1 }))
					.Insert(db.Parent, p => new Parent { ParentID = p.ParentID, Value1 = p.Value1 });

				db.Parent
					.Where(p => p.ParentID > 1000)
					.Select(p => p.ParentID)
					.OrderBy(id => id)
					.ToArray()
					.ShouldBe(new[] { 1001, 1002 });
			}
			finally
			{
				db.Parent.Delete(p => p.ParentID > 1000);
			}
		}

		[Test]
		public void InsertEnum1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Parent4.Delete(_ => _.ParentID > 1000);

				var p = new Parent4
				{
					ParentID = id,
					Value1   = TypeValue.Value2
				};

				var cnt = db.Parent4
						.Insert(() => new Parent4
						{
							ParentID = 1001,
							Value1   = p.Value1
						});
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Parent4.Count(_ => _.ParentID == id && _.Value1 == p.Value1), Is.EqualTo(1));
			}
			finally
			{
				db.Parent4.Delete(_ => _.ParentID > 1000);
			}
		}

		[Test]
		public void InsertEnum2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Parent4.Delete(_ => _.ParentID > 1000);

				var cnt = db.Parent4
							.Value(_ => _.ParentID, id)
							.Value(_ => _.Value1,   TypeValue.Value1)
						.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Parent4.Count(_ => _.ParentID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Parent4.Delete(_ => _.ParentID > 1000);
			}
		}

		[Test]
		public void InsertEnum3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				var id = 1001;

				db.Parent4.Delete(_ => _.ParentID > 1000);

				var cnt = db.Parent4
							.Value(_ => _.ParentID, id)
							.Value(_ => _.Value1,   () => TypeValue.Value1)
						.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Parent4.Count(_ => _.ParentID == id), Is.EqualTo(1));
			}
			finally
			{
				db.Parent4.Delete(_ => _.ParentID > 1000);
			}
		}

		[Test]
		public void InsertNull([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var cnt = db
					.Into(db.Parent)
						.Value(p => p.ParentID, 1001)
						.Value(p => p.Value1,   (int?)null)
					.Insert();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));

				Assert.That(db.Parent.Count(p => p.ParentID == 1001), Is.EqualTo(1));
			}
		}

		[Test]
		public void InsertWithIdentity1([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				var id =
					db.Person
						.InsertWithIdentity(() => new Person
						{
							FirstName = "John",
							LastName  = "Shepard",
							Gender    = Gender.Male
						});

				Assert.That(id, Is.Not.Null);

				var john = db.Person.Single(p => p.FirstName == "John" && p.LastName == "Shepard");

				Assert.That(john, Is.Not.Null);
				Assert.That(john.ID, Is.EqualTo(id));
			}
		}

		[Test]
		public async Task InsertWithIdentity1Async([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				var id =
					await db.Person
						.InsertWithIdentityAsync(() => new Person
						{
							FirstName = "John",
							LastName  = "Shepard",
							Gender    = Gender.Male
						});

				Assert.That(id, Is.Not.Null);

				var john = await db.Person.SingleAsync(p => p.FirstName == "John" && p.LastName == "Shepard");

				Assert.That(john, Is.Not.Null);
				Assert.That(john.ID, Is.EqualTo(id));
			}
		}

		[Test]
		public void InsertWithIdentity2([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				var id = db
					.Into(db.Person)
						.Value(p => p.FirstName, () => "John")
						.Value(p => p.LastName,  () => "Shepard")
						.Value(p => p.Gender,    () => Gender.Male)
					.InsertWithIdentity();

				Assert.That(id, Is.Not.Null);

				var john = db.Person.Single(p => p.FirstName == "John" && p.LastName == "Shepard");

				Assert.That(john, Is.Not.Null);
				Assert.That(john.ID, Is.EqualTo(id));
			}
		}

		[Test]
		public async Task InsertWithIdentity2Async([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				var id = await db
					.Into(db.Person)
						.Value(p => p.FirstName, () => "John")
						.Value(p => p.LastName,  () => "Shepard")
						.Value(p => p.Gender,    () => Gender.Male)
					.InsertWithIdentityAsync();

				Assert.That(id, Is.Not.Null);

				var john = await db.Person.SingleAsync(p => p.FirstName == "John" && p.LastName == "Shepard");

				Assert.That(john, Is.Not.Null);
				Assert.That(john.ID, Is.EqualTo(id));
			}
		}

		[Test]
		public void InsertWithIdentity3([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				var id = db
					.Into(db.Person)
						.Value(p => p.FirstName, "John")
						.Value(p => p.LastName,  "Shepard")
						.Value(p => p.Gender,    Gender.Male)
					.InsertWithIdentity();

				Assert.That(id, Is.Not.Null);

				var john = db.Person.Single(p => p.FirstName == "John" && p.LastName == "Shepard");

				Assert.That(john, Is.Not.Null);
				Assert.That(john.ID, Is.EqualTo(id));
			}
		}

		[Test]
		public void InsertWithIdentity4([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				for (var i = 0; i < 2; i++)
				{
					var id = db.InsertWithIdentity(
						new Person
						{
							FirstName = "John" + i,
							LastName  = "Shepard",
							Gender    = Gender.Male
						});

					Assert.That(id, Is.Not.Null);

					var john = db.Person.Single(p => p.FirstName == "John" + i && p.LastName == "Shepard");

					Assert.That(john, Is.Not.Null);
					Assert.That(john.ID, Is.EqualTo(id));
				}
			}
		}

		[Test]
		public async Task InsertWithIdentity4Async([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				for (var i = 0; i < 2; i++)
				{
					var id = await db.InsertWithIdentityAsync(
						new Person
						{
							FirstName = "John" + i,
							LastName  = "Shepard",
							Gender    = Gender.Male
						});

					Assert.That(id, Is.Not.Null);

					var john = await db.Person.SingleAsync(p => p.FirstName == "John" + i && p.LastName == "Shepard");

					Assert.That(john, Is.Not.Null);
					Assert.That(john.ID, Is.EqualTo(id));
				}
			}
		}

		[Test]
		public void InsertWithIdentity5([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new DeletePerson(db))
			{
				for (var i = 0; i < 2; i++)
				{
					var person = new Person
					{
						FirstName = "John" + i,
						LastName  = "Shepard",
						Gender    = Gender.Male
					};

					var id = db.InsertWithIdentity(person);

					Assert.That(id, Is.Not.Null);

					var john = db.Person.Single(p => p.FirstName == "John" + i && p.LastName == "Shepard");

					Assert.That(john, Is.Not.Null);
					Assert.That(john.ID, Is.EqualTo(id));
				}
			}
		}

		sealed class GuidID
		{
			[Identity] public Guid ID;
					   public int  Field1;
		}

		[Test]
		public void InsertWithGuidIdentity([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var id = (Guid)db.InsertWithIdentity(new GuidID { Field1 = 1 });
			Assert.That(id, Is.Not.EqualTo(Guid.Empty));
		}

		[Test]
		public void InsertWithGuidIdentityOutput([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, o => o.UseSqlServer(o => o with { GenerateScopeIdentity = false }));

			var id = (Guid) db.InsertWithIdentity(new GuidID {Field1 = 1});
			Assert.That(id, Is.Not.EqualTo(Guid.Empty));
		}

		[Test]
		public void InsertWithIdentityOutput([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context, o => o.UseSqlServer(o => o with { GenerateScopeIdentity = false }));
			using (new DeletePerson(db))
			{

				for (var i = 0; i < 2; i++)
				{
					var person = new Person
					{
						FirstName = "John" + i,
						LastName  = "Shepard",
						Gender    = Gender.Male
					};

					var id = db.InsertWithIdentity(person);

					Assert.That(id, Is.Not.Null);

					var john = db.Person.Single(p => p.FirstName == "John" + i && p.LastName == "Shepard");

					Assert.That(john, Is.Not.Null);
					Assert.That(john.ID, Is.EqualTo(id));
				}
			}
		}

		sealed class GuidID2
		{
			[Identity] public Guid ID;
		}

		[Test]
		public void InsertWithGuidIdentity2([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var id = (Guid)db.InsertWithIdentity(new GuidID2 {});
		}

		[Test]
		public void InsertOrUpdate1([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "John",
					LastName  = "Shepard",
					Gender    = Gender.Male
				};

				var id = db.InsertWithInt32Identity(person);

				for (var i = 0; i < 3; i++)
				{
					db.Patient.InsertOrUpdate(
						() => new Patient
						{
							PersonID  = id,
							Diagnosis = "abc",
						},
						p => new Patient
						{
							Diagnosis = (p.Diagnosis.Length + i).ToString(),
						});
				}

				Assert.That(db.Patient.Single(p => p.PersonID == id).Diagnosis, Is.EqualTo("3"));
			}
		}

		[Test]
		public void InsertOrUpdate2([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "test",
					LastName  = "subject",
					Gender    = Gender.Unknown
				};

				var id = db.InsertWithInt32Identity(person);

				var records = db.Patient.InsertOrUpdate(
						() => new Patient
						{
							PersonID  = id,
							Diagnosis = "negative"
						},
						p => new Patient
						{
						});

				List<Patient> patients;

				using (new DisableLogging())
					patients = db.Patient.Where(p => p.PersonID == id).ToList();

				if (context.IsAnyOf(TestProvName.AllOracleNative))
					Assert.That(records, Is.EqualTo(-1));
				else
					Assert.That(records, Is.EqualTo(1));

				Assert.That(patients, Has.Count.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(patients[0].PersonID, Is.EqualTo(id));
					Assert.That(patients[0].Diagnosis, Is.EqualTo("negative"));
				}

				records = db.Patient.InsertOrUpdate(
					() => new Patient
					{
						PersonID = id,
						Diagnosis = "positive"
					},
					p => new Patient
					{
					});

				using (new DisableLogging())
					patients = db.Patient.Where(p => p.PersonID == id).ToList();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(records, Is.LessThanOrEqualTo(0));
					Assert.That(patients, Has.Count.EqualTo(1));
					Assert.That(patients[0].PersonID, Is.EqualTo(id));
					Assert.That(patients[0].Diagnosis, Is.EqualTo("negative"));
				}
			}
		}

		[Test]
		public void InsertOrReplace1([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "John",
					LastName  = "Shepard",
					Gender    = Gender.Male
				};

				var id = db.InsertWithInt32Identity(person);

				for (var i = 0; i < 3; i++)
				{
					db.InsertOrReplace(new Patient()
					{
						PersonID = id,
						Diagnosis = ("abc" + i).ToString(),
					});
				}

				Assert.That(db.Patient.Single(p => p.PersonID == id).Diagnosis, Is.EqualTo("abc2"));
			}
		}

		[Test]
		public async Task InsertOrReplace1Async([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "John",
					LastName  = "Shepard",
					Gender    = Gender.Male
				};

				var id = db.InsertWithInt32Identity(person);

				for (var i = 0; i < 3; i++)
				{
					await db.InsertOrReplaceAsync(new Patient
					{
						PersonID  = id,
						Diagnosis = ("abc" + i).ToString(),
					});
				}

				Assert.That((await db.Patient.SingleAsync(p => p.PersonID == id)).Diagnosis, Is.EqualTo("abc2"));
			}
		}

		[Test]
		public void InsertOrReplaceWithIdentity()
		{
			Assert.That(() =>
			{
				using var db = new DataConnection();
				var p = new Person()
				{
					FirstName = TestData.Guid1.ToString(),
					ID = 1000,
				};

				db.InsertOrReplace(p);
			}, Throws.TypeOf<LinqToDBException>());
		}

		[Test]
		public void InsertOrUpdate3([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "John",
					LastName  = "Shepard",
					Gender    = Gender.Male
				};

				var id = db.InsertWithInt32Identity(person);

				var diagnosis = "abc";

				for (var i = 0; i < 3; i++)
				{
					db.Patient.InsertOrUpdate(
						() => new Patient
						{
							PersonID  = id,
							Diagnosis = "abc",
						},
						p => new Patient
						{
							Diagnosis = (p.Diagnosis.Length + i).ToString(),
						},
						() => new Patient
						{
							PersonID = id,
						});

					diagnosis = (diagnosis.Length + i).ToString();
				}

				Assert.That(db.Patient.Single(p => p.PersonID == id).Diagnosis, Is.EqualTo("3"));
			}
		}

		[Test]
		public async Task InsertOrUpdate3Async([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "John",
					LastName  = "Shepard",
					Gender    = Gender.Male
				};

				var id = db.InsertWithInt32Identity(person);

				var diagnosis = "abc";

				for (var i = 0; i < 3; i++)
				{
					await db.Patient.InsertOrUpdateAsync(
						() => new Patient
						{
							PersonID  = id,
							Diagnosis = "abc",
						},
						p => new Patient
						{
							Diagnosis = (p.Diagnosis.Length + i).ToString(),
						},
						() => new Patient
						{
							PersonID = id,
						});

					diagnosis = (diagnosis.Length + i).ToString();
				}

				Assert.That((await db.Patient.SingleAsync(p => p.PersonID == id)).Diagnosis, Is.EqualTo("3"));
			}
		}

		[Test]
		public async Task InsertOrUpdate3xAsync([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "John",
					LastName  = "Shepard",
					Gender    = Gender.Male
				};

				var id = db.InsertWithInt32Identity(person);

				var diagnosis = "abc";

				var id2 = id;

				for (var i = 0; i < 3; i++)
				{
					await db.Patient.InsertOrUpdateAsync(
						() => new Patient
						{
							PersonID  = id,
							Diagnosis = "abc",
						},
						p => new Patient
						{
							Diagnosis = (p.Diagnosis.Length + i).ToString(),
						},
						() => new Patient
						{
							PersonID = id2,
						});

					diagnosis = (diagnosis.Length + i).ToString();
				}

				Assert.That((await db.Patient.SingleAsync(p => p.PersonID == id)).Diagnosis, Is.EqualTo("3"));
			}
		}

		[Test]
		public void InsertOrUpdate4([InsertOrUpdateDataSources] string context)
		{
			ResetPersonIdentity(context);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var person = new Person
				{
					FirstName = "John",
					LastName  = "Shepard",
					Gender    = Gender.Male
				};

				var id = db.InsertWithInt32Identity(person);

				for (var i = 0; i < 3; i++)
				{
					var diagnosis = "abc";
					db.Patient.InsertOrUpdate(
						() => new Patient
						{
							PersonID = id,
							Diagnosis = (Sql.AsSql(diagnosis).Length + i).ToString(),
						},
						p => new Patient
						{
							Diagnosis = (p.Diagnosis.Length + i).ToString(),
						});
				}

				Assert.That(db.Patient.Single(p => p.PersonID == id).Diagnosis, Is.EqualTo("3"));
			}
		}

		[Test]
		public void InsertBatch1([IncludeDataSources(TestProvName.AllOracle, TestProvName.AllClickHouse)]
			string context)
		{
			using var db = GetDataContext(context);
			db.Types2.Delete(_ => _.ID > 1000);

			try
			{
				var data = new[]
					{
						new LinqDataTypes2 { ID = 1003, MoneyValue = 0m, DateTimeValue = null, BoolValue = true,  GuidValue = new Guid("ef129165-6ffe-4df9-bb6b-bb16e413c883"), SmallIntValue =  null, IntValue = null },
						new LinqDataTypes2 { ID = 1004, MoneyValue = 0m, DateTimeValue = null, BoolValue = true,  GuidValue = new Guid("ef129165-6ffe-4df9-bb6b-bb16e413c883"), SmallIntValue =  null, IntValue = null }
					};

				var options = new BulkCopyOptions { MaxBatchSize = 1 };

				if (context.IsAnyOf(ProviderName.ClickHouseDriver))
					options = options with { WithoutSession = true };

				((DataConnection)db).BulkCopy(options, data);
			}
			finally
			{
				db.Types2.Delete(_ => _.ID > 1000);
			}
		}

		[Test]
		public void InsertBatch2([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			db.Types2.Delete(_ => _.ID > 1000);

			try
			{
				var options = GetDefaultBulkCopyOptions(context) with { MaxBatchSize = 100 };

				((DataConnection)db).BulkCopy(options, new[]
				{
						new LinqDataTypes2 { ID = 1003, MoneyValue = 0m, DateTimeValue = null,              BoolValue = true,  GuidValue = new Guid("ef129165-6ffe-4df9-bb6b-bb16e413c883"), SmallIntValue =  null, IntValue = null    },
						new LinqDataTypes2 { ID = 1004, MoneyValue = 0m, DateTimeValue = TestData.DateTime, BoolValue = false, GuidValue = null,                                             SmallIntValue =  2,    IntValue = 1532334 }
					});
			}
			finally
			{
				db.Types2.Delete(_ => _.ID > 1000);
			}
		}

		[Test]
		public void Insert11([DataSources] string context)
		{
			var p = new ComplexPerson { Name = new FullName { FirstName = "fn", LastName = "ln" }, Gender = Gender.Male };

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var id = db.Person.Max(t => t.ID);

				db.Insert(p);

				var inserted = db.GetTable<ComplexPerson>().Single(p2 => p2.ID > id || p2.ID == 0);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(inserted.Name.FirstName, Is.EqualTo(p.Name.FirstName));
					Assert.That(inserted.Name.LastName, Is.EqualTo(p.Name.LastName));
					Assert.That(inserted.Gender, Is.EqualTo(p.Gender));
				}
			}
		}

		[Test]
		public void Insert12([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db
					.Into(db.GetTable<ComplexPerson>())
						.Value(_ => _.Name.FirstName, "FirstName")
						.Value(_ => _.Name.LastName,  () => "LastName")
						.Value(_ => _.Gender,         Gender.Female)
					.Insert();
			}
		}

		[Test]
		public void Insert13([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db
					.GetTable<ComplexPerson>()
					.Insert(() => new ComplexPerson
					{
						Name = new FullName
						{
							FirstName = "FirstName",
							LastName  = "LastName"
						},
						Gender = Gender.Male,
					});
			}
		}

		[Test]
		public void Insert14([DataSources(
			ProviderName.SqlCe,
			TestProvName.AllNativeAccess,
			TestProvName.AllClickHouse,
			TestProvName.AllSqlServer2005,
			TestProvName.AllSybase)]
			string context)
		{
			using var db = GetDataContext(context);

			try
			{
				db.Person.Delete(p => p.FirstName.StartsWith("Insert14"));

				using (Assert.EnterMultipleScope())
				{
					var affected = db.Person
						.Insert(() => new Person
						{
							FirstName = "Insert14" + db.Person.Where(p => p.ID == 1).Select(p => p.FirstName).SingleOrDefault(),
							LastName  = "Shepard",
							Gender    = Gender.Male,
						});

					if (context.SupportsRowcount())
						Assert.That(affected, Is.EqualTo(1));

					Assert.That(db.Person.Count(p => p.FirstName.StartsWith("Insert14")), Is.EqualTo(1));
				}
			}
			finally
			{
				db.Person.Delete(p => p.FirstName.StartsWith("Insert14"));
			}
		}

		[Test]
		public void Insert15([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Where(_ => _.FirstName.StartsWith("Insert15")).Delete();

			try
			{
				db.Insert(new ComplexPerson
				{
					Name = new FullName
					{
						FirstName = "Insert15",
						LastName = "Insert15"
					},
					Gender = Gender.Male,
				});

				var cnt = db.Person.Where(_ => _.FirstName.StartsWith("Insert15")).Count();
				Assert.That(cnt, Is.EqualTo(1));
			}
			finally
			{
				db.Person.Where(_ => _.FirstName.StartsWith("Insert15")).Delete();
			}
		}

		[Test]
		[ActiveIssue(5595, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Failed to convert type: Struct<'FirstName'",
			Details = "C# non-nullable string semantics aren't carried through translation: the computed (GetLength + idx).ToString() value is inferred nullable (Optional<Utf8>) and YDB rejects it into the non-null LastName column.")]
		public void Insert16([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Person.Where(_ => _.FirstName.StartsWith("Insert16")).Delete();

			try
			{
				var name = "Insert16";
				var idx = 4;

				db.Person.Insert(() => new Person()
				{
					FirstName = "Insert16",
					LastName = (Sql.AsSql(name).Length + idx).ToString(),
					Gender = Gender.Male,
				});

				var cnt = db.Person.Where(_ => _.FirstName.StartsWith("Insert16")).Count();
				Assert.That(cnt, Is.EqualTo(1));
			}
			finally
			{
				db.Person.Where(_ => _.FirstName.StartsWith("Insert16")).Delete();
			}
		}

		// YDB, Access, SQLite, Firebird before v4, Informix and SAP Hana do not support DEFAULT in inserted values,
		// see https://github.com/linq2db/linq2db/pull/2954#issuecomment-821798021
		[Test]
		public void InsertDefault([DataSources(
			TestProvName.AllNativeAccess,
			TestProvName.AllFirebirdLess4,
			TestProvName.AllInformix,
			TestProvName.AllSapHana,
			TestProvName.AllYdb,
			TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.Person.Insert(() => new Person
				{
					FirstName  = "InsertDefault",
					MiddleName = Sql.Default<string>(),
					LastName   = "InsertDefault",
					Gender     = Gender.Male,
				});
			}
			finally
			{
				db.Person.Delete(p => p.FirstName == "InsertDefault");
			}
		}

		[Test]
		public void InsertSingleIdentity([DataSources(
			TestProvName.AllInformix, ProviderName.SqlCe, TestProvName.AllSapHana, TestProvName.AllClickHouse, TestProvName.AllYdb)]
			string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.TestIdentity.Delete();

				var id = db.TestIdentity.InsertWithIdentity(() => new TestIdentity {});

				Assert.That(id, Is.Not.Null);
			}
			finally
			{
				db.TestIdentity.Delete();
			}
		}

		[Table("LinqDataTypes")]
		sealed class TestConvertTable1
		{
			[PrimaryKey]                        public int      ID;
			[Column(DataType = DataType.Int64)] public TimeSpan BigIntValue;
		}

		[Test]
		public void InsertConverted([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var tbl = db.GetTable<TestConvertTable1>();

			try
			{
				tbl.Delete(r => r.ID >= 1000);

				var tt = TimeSpan.FromMinutes(1);

				tbl.Insert(() => new TestConvertTable1 { ID = 1001, BigIntValue = tt });

				Assert.That(tbl.First(t => t.ID == 1001).BigIntValue, Is.EqualTo(tt));
			}
			finally
			{
				tbl.Delete(r => r.ID >= 1000);
			}
		}

		[Table("LinqDataTypes")]
		sealed class TestConvertTable2
		{
			[PrimaryKey]                        public int       ID;
			[Column(DataType = DataType.Int64)] public TimeSpan? BigIntValue;
		}

		[Test]
		public void InsertConvertedNullable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var tbl = db.GetTable<TestConvertTable2>();

			try
			{
				tbl.Delete(r => r.ID >= 1000);

				var tt = TimeSpan.FromMinutes(1);

				tbl.Insert(() => new TestConvertTable2 { ID = 1001, BigIntValue = tt });

				Assert.That(tbl.First(t => t.ID == 1001).BigIntValue, Is.EqualTo(tt));
			}
			finally
			{
				tbl.Delete(r => r.ID >= 1000);
			}
		}

		[Test]
		public void InsertWith([IncludeDataSources(TestProvName.AllSqlServer2008)]
			string context)
		{
			var m = null as int?;

			using var db = GetDataContext(context);
			(
				from c in db.Child.With("INDEX(IX_ChildIndex)")
				join id in db.GrandChild on c.ParentID equals id.ParentID
				where id.ChildID == m
				select c.ChildID
			)
			.Distinct()
			.Insert(db.Parent, t => new Parent { ParentID = t });
		}

		[Test]
		public void InsertByTableName([DataSources] string context)
		{
			const string? schemaName = null;
			var tableName  = "xxPerson";

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<Person>(tableName, schemaName: schemaName);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.TableName, Is.EqualTo(tableName));
				Assert.That(table.SchemaName, Is.EqualTo(schemaName));
			}

			var person = new Person()
			{
				FirstName = "Steven",
				LastName = "King",
				Gender = Gender.Male,
			};

			// insert a row into the table
			db.Insert(person, tableName: tableName, schemaName: schemaName);
			if (!context.IsAnyOf(TestProvName.AllClickHouse))
			{
				var newId1 = db.InsertWithInt32Identity(person, tableName: tableName, schemaName: schemaName);
				var newId2 = db.InsertWithIdentity(person, tableName: tableName, schemaName: schemaName);

				var newCount = table.Count();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(newCount, Is.EqualTo(3));

					Assert.That(newId2, Is.Not.EqualTo(newId1));
				}

				var integritycount = table.Where(p => p.FirstName == "Steven" && p.LastName == "King" && p.Gender == Gender.Male).Count();
				Assert.That(integritycount, Is.EqualTo(3));
			}
		}

		[Test]
		public async Task InsertByTableNameAsync([DataSources] string context)
		{
			const string? schemaName = null;
			var tableName  = "xxPerson";

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<Person>(tableName, schemaName: schemaName);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.TableName, Is.EqualTo(tableName));
				Assert.That(table.SchemaName, Is.EqualTo(schemaName));
			}

			var person = new Person()
			{
				FirstName = "Steven",
				LastName = "King",
				Gender = Gender.Male,
			};

			// insert a row into the table
			await db.InsertAsync(person, tableName: tableName, schemaName: schemaName);
			if (!context.IsAnyOf(TestProvName.AllClickHouse))
			{
				var newId1 = await db.InsertWithInt32IdentityAsync(person, tableName: tableName, schemaName: schemaName);
				var newId2 = await db.InsertWithIdentityAsync(person, tableName: tableName, schemaName: schemaName);

				var newCount = await table.CountAsync();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(newCount, Is.EqualTo(3));

					Assert.That(newId2, Is.Not.EqualTo(newId1));
				}

				var integritycount = await table.Where(p => p.FirstName == "Steven" && p.LastName == "King" && p.Gender == Gender.Male).CountAsync();
				Assert.That(integritycount, Is.EqualTo(3));
			}
		}

		[Test]
		public void InsertOrReplaceByTableName([InsertOrUpdateDataSources] string context)
		{
			const string? schemaName = null;
			var tableName  = "xxPatient";

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<Patient>(tableName, schemaName: schemaName);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.TableName, Is.EqualTo(tableName));
				Assert.That(table.SchemaName, Is.EqualTo(schemaName));
			}

			var person1 = new Patient()
			{
				PersonID = 1,
				Diagnosis = "ABC1",
			};

			var person2 = new Patient()
			{
				PersonID = 2,
				Diagnosis = "ABC2",
			};

			db.InsertOrReplace(person1, tableName: tableName, schemaName: schemaName);
			db.InsertOrReplace(person2, tableName: tableName, schemaName: schemaName);

			Assert.That(table.Count(), Is.EqualTo(2));

			db.InsertOrReplace(person1, tableName: tableName, schemaName: schemaName);
			db.InsertOrReplace(person2, tableName: tableName, schemaName: schemaName);

			Assert.That(table.Count(), Is.EqualTo(2));
		}

		[Test]
		public async Task InsertOrReplaceByTableNameAsync([InsertOrUpdateDataSources] string context)
		{
			const string? schemaName = null;
			var tableName  = "xxPatient";

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<Patient>(tableName, schemaName: schemaName);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.TableName, Is.EqualTo(tableName));
				Assert.That(table.SchemaName, Is.EqualTo(schemaName));
			}

			var person1 = new Patient()
			{
				PersonID = 1,
				Diagnosis = "ABC1",
			};

			var person2 = new Patient()
			{
				PersonID = 2,
				Diagnosis = "ABC2",
			};

			await db.InsertOrReplaceAsync(person1, tableName: tableName, schemaName: schemaName);
			await db.InsertOrReplaceAsync(person2, tableName: tableName, schemaName: schemaName);

			Assert.That(await table.CountAsync(), Is.EqualTo(2));

			await db.InsertOrReplaceAsync(person1, tableName: tableName, schemaName: schemaName);
			await db.InsertOrReplaceAsync(person2, tableName: tableName, schemaName: schemaName);

			Assert.That(await table.CountAsync(), Is.EqualTo(2));
		}

		[Test]
		public void TestInsertWithColumnFilter([DataSources] string context, [Values] bool withMiddleName)
		{
			using var db = GetDataContext(context);
			var newName = "InsertColumnFilter";
			try
			{
				var p = new Person()
				{
					FirstName  = newName,
					LastName   = "whatever",
					MiddleName = "som middle name",
					Gender     = Gender.Male
				};

				db.Insert(p, (a, b) => b.ColumnName != nameof(Model.Person.MiddleName) || withMiddleName);

				p = db.GetTable<Person>().Where(x => x.FirstName == p.FirstName).First();

				Assert.That(string.IsNullOrWhiteSpace(p.MiddleName), Is.EqualTo(!withMiddleName));
			}
			finally
			{
				db.Person.Where(x => x.FirstName == newName).Delete();
			}
		}

		[Test]
		public void TestUpdateWithColumnFilter([DataSources] string context, [Values] bool withMiddleName)
		{
			ResetPersonIdentity(context);

			using var db = GetDataContext(context);
			var newName = "InsertColumnFilter";
			try
			{
				var p = new Person()
				{
					FirstName = newName,
					LastName = "whatever",
					MiddleName = "som middle name",
					Gender = Gender.Male
				};

				db.Insert(p);

				p = db.GetTable<Person>().Where(x => x.FirstName == p.FirstName).First();

				p.MiddleName = "updated name";

				db.Update(p, (a, b) => b.ColumnName != nameof(Model.Person.MiddleName) || withMiddleName);

				p = db.GetTable<Person>().Where(x => x.FirstName == p.FirstName).First();

				if (withMiddleName)
					Assert.That(p.MiddleName, Is.EqualTo("updated name"));
				else
					Assert.That(p.MiddleName, Is.Not.EqualTo("updated name"));
			}
			finally
			{
				db.Person.Where(x => x.FirstName == newName).Delete();
			}
		}

		[Table]
		sealed class TestInsertOrReplaceTable
		{
			[PrimaryKey] public int     ID         { get; set; }
			[Column]     public string? FirstName  { get; set; }
			[Column]     public string? LastName   { get; set; }
			[Column]     public string? MiddleName { get; set; }
		}

		[Test]
		public void TestInsertOrReplaceWithColumnFilter([InsertOrUpdateDataSources] string context, [Values] bool withMiddleName, [Values] bool skipOnInsert)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceTable>();
			var newName = "InsertOrReplaceColumnFilter";
			var p = new TestInsertOrReplaceTable()
			{
				FirstName = newName,
				LastName = "whatever",
				MiddleName = "som middle name",
			};

			db.InsertOrReplace(p, (a, b, isInsert) => b.ColumnName != nameof(TestInsertOrReplaceTable.MiddleName) || withMiddleName || !skipOnInsert);

			p = db.GetTable<TestInsertOrReplaceTable>().Where(x => x.FirstName == p.FirstName).First();

			Assert.That(string.IsNullOrWhiteSpace(p.MiddleName), Is.EqualTo(!withMiddleName && skipOnInsert));

			p.MiddleName = "updated name";
			db.InsertOrReplace(p, (a, b, isInsert) => b.ColumnName != nameof(TestInsertOrReplaceTable.MiddleName) || withMiddleName || skipOnInsert);

			p = db.GetTable<TestInsertOrReplaceTable>().Where(x => x.FirstName == p.FirstName).First();

			if (skipOnInsert || withMiddleName)
				Assert.That(p.MiddleName, Is.EqualTo("updated name"));
			else
				Assert.That(p.MiddleName, Is.Not.EqualTo("updated name"));
		}

		[Test]
		public void AsValueInsertableTest([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceTable>();
			var vi = table.AsValueInsertable();
			vi = vi.Value(x => x.ID, 123).Value(x => x.FirstName, "John");

			var cnt = vi.Insert();
			if (context.SupportsRowcount())
				Assert.That(cnt, Is.EqualTo(1));
			Assert.That(table.Count(x => x.ID == 123 && x.FirstName == "John"), Is.EqualTo(1));
		}

		[Test]
		public void AsValueInsertableEmptyTest([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var vi = db.Person.AsValueInsertable();

			Assert.That(
				() => vi.Insert(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo("Insert query has no setters defined."));
		}

		class InsertEntity
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public string Name { get; set; } = null!;

			public bool IsDeleted { get; set; }
		}

		[Test]
		public void InsertIntoTableWithFilter([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var ms = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);

			builder.Entity<InsertEntity>()
				.HasQueryFilter(e => !e.IsDeleted);

			builder.Build();

			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable<InsertEntity>();

			var affected = table.Insert(() => new InsertEntity()
			{
				Id = 1,
				Name = "test",
				IsDeleted = false
			});

			var entity = table.Single(e => e.Id == 1);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(affected, Is.EqualTo(1));
				Assert.That(entity.Name, Is.EqualTo("test"));
				Assert.That(entity.IsDeleted, Is.False);
			}
		}

		[Test]
		public void InsertFromQueryIntoTableWithFilter([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var ms      = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);

			builder.Entity<InsertEntity>()
				.HasQueryFilter(e => !e.IsDeleted);

			builder.Build();

			using var db = GetDataContext(context, ms);

			using var table = db.CreateLocalTable<InsertEntity>([
				new InsertEntity() { Id = 1, Name = "test1", IsDeleted = false },
				new InsertEntity() { Id = 2, Name = "test2", IsDeleted = true },
			]);

			var affected = table.AsQueryable()
				.Insert(table, s => new InsertEntity()
				{
					Id = s.Id + 100, 
					Name = s.Name, 
					IsDeleted = s.IsDeleted
				});

			var entities = table.ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(affected, Is.EqualTo(1));
				Assert.That(entities, Has.Count.EqualTo(2));
			}
		}

		[Test]
		public void InsertViaValueIntoTableWithFilter([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var ms      = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);

			builder.Entity<InsertEntity>()
				.HasQueryFilter(e => !e.IsDeleted);

			builder.Build();

			using var db = GetDataContext(context, ms);

			using var table = db.CreateLocalTable<InsertEntity>([
				new InsertEntity() { Id = 1, Name = "test1", IsDeleted = false }
			]);

			var affected = table
				.Value(s => s.Id, 2)
				.Value(s => s.Name, "test2")
				.Value(s => s.IsDeleted, () => false)
				.Insert();

			var entities = table.ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(affected, Is.EqualTo(1));
				Assert.That(entities, Has.Count.EqualTo(2));
			}
		}

		sealed class TableWithMoney
		{
			[PrimaryKey]
			public int       ID;
			[Column(DataType = DataType.Decimal, Scale = 4)]
			public decimal   MoneyValue;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5272")]
		public void InsertOrReplaceDecimal([InsertOrUpdateDataSources] string context)
		{
			var       values = new decimal[] { 0, 0.5m, 0.05m, 0.0005m, 1.5m, 1.05m, 1.0005m };
			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable<TableWithMoney>();

			for (var i = 0; i < values.Length; i++)
			{
				var data = new TableWithMoney()
				{
					ID         = i + 1,
					MoneyValue = values[i]
				};
				db.Insert(data);
				db.InsertOrReplace(data);
			}
		}

		#region InsertIfNotExists (https://github.com/linq2db/linq2db/issues/3005)
		private int GetEmptyRowCount(string context)
		{
			var provider = GetProviderName(context, out _);

			// those providers generate IF (), which doesn't return rowcount if not entered
			// for some reason it doesn't affect managed sybase provider (provider bug?)
			// and oracle native provider always was "special"
			return provider.IsAnyOf(ProviderName.Sybase)
				|| provider.IsAnyOf(TestProvName.AllOracleNative)
				|| provider.IsAnyOf(TestProvName.AllSqlServer2005)
				? -1
				: 0;
		}

		private int GetNonEmptyRowCount(string context)
		{
			var provider = GetProviderName(context, out _);

			// oracle native provider and rowcount are not familiar with each other
			return provider.IsAnyOf(TestProvName.AllOracleNative)
				? -1
				: 1;
		}

		[Test]
		public void InsertIfNotExists_EmptyInit1([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo() { });
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo() { });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}

		[Test]
		public void InsertIfNotExists_EmptyInit2([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo() { },
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo() { },
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}

		[Test]
		public void InsertIfNotExists_EmptyNew1([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo());
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo());
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}

		[Test]
		public void InsertIfNotExists_EmptyNew2([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo(),
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => new TestInsertOrReplaceInfo(),
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}

		[Test]
		public void InsertIfNotExists_NullExpr1([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => null);
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}

		[Test]
		public void InsertIfNotExists_NullExpr2([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => null,
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					p => null,
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}

		[Test]
		public void InsertIfNotExists_Null1([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					null);
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}

		[Test]
		public void InsertIfNotExists_Null2([InsertOrUpdateDataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var cnt1 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					null,
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			var cnt2 = table.InsertOrUpdate(
					() => new TestInsertOrReplaceInfo()
					{
						Id   = 1,
						Name = "test"
					},
					null,
					() => new TestInsertOrReplaceInfo() { Id = 1 });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(cnt1, Is.EqualTo(GetNonEmptyRowCount(context)));
				Assert.That(cnt2, Is.EqualTo(GetEmptyRowCount(context)));
			}
		}
		#endregion

		[Table("test_insert_or_replace")]
		public partial class TestInsertOrReplaceInfo
		{
			[Column("id"), PrimaryKey, NotNull]                   public int       Id        { get; set; } // bigint
			[Column("name"), Nullable]                            public string?   Name      { get; set; } // character varying(100)
			[Column("created_by", SkipOnUpdate = true), Nullable] public string?   CreatedBy { get; set; } // character varying(100)
			[Column("updated_by", SkipOnInsert = true), Nullable] public string?   UpdatedBy { get; set; } // character varying(100)
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2243")]
		public void InsertOrReplaceHonorsSkipOnInsertAndSkipOnUpdate([InsertOrUpdateDataSources] string context, [Values(1, 2, 3)] int seed)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<TestInsertOrReplaceInfo>();
			var user = $"TEST_USER{seed}";
			var item = new TestInsertOrReplaceInfo()
			{
				Id        = 1,
				Name      = "Test1",
				CreatedBy = user
			};

			db.InsertOrReplace(item);

			var res = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Name, Is.EqualTo("Test1"));
				Assert.That(res.CreatedBy, Is.EqualTo(user));
				Assert.That(res.UpdatedBy, Is.Null);
			}

			item.Name = "Test2";
			item.UpdatedBy = user;

			db.InsertOrReplace(item);

			res = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Name, Is.EqualTo("Test2"));
				Assert.That(res.CreatedBy, Is.EqualTo(user));
				Assert.That(res.UpdatedBy, Is.EqualTo(user));
			}
		}

		[Table]
		sealed class UpsertItem
		{
			[PrimaryKey] public int  Id       { get; set; }
			[Column]     public int? Value    { get; set; }
			[Column]     public int? ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(UpsertParent.Id), CanBeNull = true)]
			public UpsertParent? Parent { get; set; }
		}

		[Table]
		sealed class UpsertParent
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		// MySQL 5.7 is left out: a sub-query in its ON DUPLICATE KEY UPDATE cannot read the updated row under any name
		[ActiveIssue(6876, Configuration = TestProvName.AllSQLite, ErrorMessage = "no such column: UpsertItem.ParentId",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on SQLite.MS and SQLite.Classic; the MiniProfiler configurations are not measured.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllDuckDB, ErrorMessage = "DO UPDATE SET clause cannot contain a subquery",
			Details = "The sub-query in the update setter is refused. Measured on DuckDB.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllPostgreSQL95Plus, ErrorMessage = "invalid reference to FROM-clause entry for table \"UpsertItem\"",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on PostgreSQL 9.5, 18 and 19; 10 to 17 are not measured. 9.2 and 9.3 pass.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllSqlServer2008Plus, ErrorMessage = "The multi-part identifier \"UpsertItem.ParentId\" could not be bound.",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient; the other versions and the System client are not measured.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllOracle11, ErrorMessage = "ORA-00904: \"T1\".\"Value_1\": invalid identifier",
			Details = "The update setter reads a source that the MERGE does not contain. Measured on Oracle 11 with the managed client; the other clients are not measured.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllOracle12Plus, ErrorMessage = "ORA-00904: \"UpsertItem\".\"ParentId\": invalid identifier",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on Oracle 12, 18, 19, 21 and 23 with the managed client; the other clients are not measured.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllFirebird, ErrorMessage = "Column unknown{0}UpsertItem.ParentId",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on Firebird 2.5, 3 and 5; 4 is not measured.")]
		[ActiveIssue(6876, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42703]",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on DB2, where the client showed only the SQLSTATE and not the server text.")]
		// The SQL CE server and the Microsoft Access drivers reject a sub-query in SET; Sybase has no TOP in a correlated sub-query.
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsCannotBeConverted(TestProvName.AllSybase)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6876")]
		public void UpsertSetterSubQueryReadsTargetRow([InsertOrUpdateDataSources(TestProvName.AllMySql57)] string context)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(new[]
			{
				new UpsertParent { Id = 1, Value = 10 },
				new UpsertParent { Id = 2, Value = 20 },
			});
			using var items   = db.CreateLocalTable(new[]
			{
				new UpsertItem { Id = 1, Value = 30, ParentId = 2 },
			});

			var id = 1;

			items.InsertOrUpdate(
				() => new UpsertItem { Id = id, Value = 7 },
				x  => new UpsertItem
				{
					Value = parents
						.Where(p => p.Id == x.ParentId)
						.Select(p => p.Value)
						.FirstOrDefault(),
				});

			var value = items
				.Select(r => r.Value)
				.Single();

			value.ShouldBe(20);
		}

		// MySQL 5.7 is left out: a sub-query in its ON DUPLICATE KEY UPDATE cannot read the updated row under any name
		[ActiveIssue(6876, Configuration = TestProvName.AllSQLite, ErrorMessage = "no such column: UpsertItem.ParentId",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on SQLite.MS and SQLite.Classic; the MiniProfiler configurations are not measured.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllDuckDB, ErrorMessage = "DO UPDATE SET clause cannot contain a subquery",
			Details = "The sub-query in the update setter is refused. Measured on DuckDB.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllPostgreSQL95Plus, ErrorMessage = "invalid reference to FROM-clause entry for table \"UpsertItem\"",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on PostgreSQL 9.5, 18 and 19; 10 to 17 are not measured. 9.2 and 9.3 pass.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllSqlServer2008Plus, ErrorMessage = "The multi-part identifier \"UpsertItem.ParentId\" could not be bound.",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient; the other versions and the System client are not measured.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00904: \"UpsertItem\".\"ParentId\": invalid identifier",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client; the other clients are not measured.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllFirebird, ErrorMessage = "Column unknown{0}UpsertItem.ParentId",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on Firebird 2.5, 3 and 5; 4 is not measured.")]
		[ActiveIssue(6876, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42703]",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on DB2, where the client showed only the SQLSTATE and not the server text.")]
		[ActiveIssue(6876, Configuration = TestProvName.AllSybase, ErrorMessage = "The column prefix 'UpsertItem' does not match with a table name or alias name used in the query.",
			Details = "The sub-query in the update setter names the target by its table name and is refused. Measured on Sybase.Managed; the native client is not measured.")]
		// The SQL CE server and the Microsoft Access drivers reject a sub-query in SET.
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Operation must use an updateable query")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6876")]
		public void UpsertSetterCountSubQueryReadsTargetRow([InsertOrUpdateDataSources(TestProvName.AllMySql57)] string context)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(new[]
			{
				new UpsertParent { Id = 1, Value = 10 },
				new UpsertParent { Id = 2, Value = 20 },
			});
			using var items   = db.CreateLocalTable(new[]
			{
				new UpsertItem { Id = 1, Value = 30, ParentId = 2 },
			});

			var id = 1;

			items.InsertOrUpdate(
				() => new UpsertItem { Id = id, Value = 7 },
				x  => new UpsertItem
				{
					Value = parents
						.Where(p => p.Id == x.ParentId)
						.Count(),
				});

			var value = items
				.Select(r => r.Value)
				.Single();

			value.ShouldBe(1);
		}

		// TestProvName.AllMySql8Plus is excluded: PR #6863 tests both shapes there. The SQL CE server rejects any sub-query in SET.
		[ActiveIssue(6877, Configuration = TestProvName.AllSQLite, ErrorMessage = "no such column: a_Parent.Value",
			Details = "The statement reads the associated table without joining it and is refused. Measured on SQLite.MS and SQLite.Classic; the MiniProfiler configurations are not measured.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Referenced table \"a_Parent\" not found!",
			Details = "The statement reads the associated table without joining it and is refused. Measured on DuckDB.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllPostgreSQL95Plus, ErrorMessage = "missing FROM-clause entry for table \"a_Parent\"",
			Details = "The statement reads the associated table without joining it and is refused. Measured on PostgreSQL 9.5, 18 and 19; 10 to 17 are not measured. 9.2 and 9.3 pass.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllSqlServer2008Plus, ErrorMessage = "The multi-part identifier \"a_Parent.Value\" could not be bound.",
			Details = "The statement reads the associated table without joining it and is refused. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient; the other versions and the System client are not measured.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00904: \"A_PARENT\".\"Value\": invalid identifier",
			Details = "The statement reads the associated table without joining it and is refused. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client; the other clients are not measured.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllFirebird, ErrorMessage = "Column unknown{0}a_Parent.Value",
			Details = "The statement reads the associated table without joining it and is refused. Measured on Firebird 2.5, 3 and 5; 4 is not measured.")]
		[ActiveIssue(6877, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42703]",
			Details = "The statement reads the associated table without joining it and is refused. Measured on DB2, where the client showed only the SQLSTATE and not the server text.")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ActiveIssue(6877, Configuration = TestProvName.AllMySql57, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[10, null]{1}but was",
			Details = "Both rows keep their old value 30 and no error is reported. Measured on MySQL 5.7 with MySqlConnector.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6877")]
		public void UpsertSetterReadsAssociation([InsertOrUpdateDataSources(TestProvName.AllMySql8Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(new[]
			{
				new UpsertParent { Id = 1, Value = 10 },
			});
			using var items   = db.CreateLocalTable(new[]
			{
				new UpsertItem { Id = 1, Value = 30, ParentId = 1 },
				new UpsertItem { Id = 2, Value = 30, ParentId = 5 },
			});

			var id = 1;

			items.InsertOrUpdate(
				() => new UpsertItem { Id = id, Value = 7 },
				x  => new UpsertItem { Value = x.Parent!.Value });

			// no associated row
			id = 2;

			items.InsertOrUpdate(
				() => new UpsertItem { Id = id, Value = 7 },
				x  => new UpsertItem { Value = x.Parent!.Value });

			var values = items
				.OrderBy(r => r.Id)
				.Select(r => r.Value)
				.ToList();

			values.ShouldBe([10, null]);
		}

		// TestProvName.AllMySql8Plus is excluded: PR #6863 tests both shapes there. The SQL CE server rejects any sub-query in SET.
		[ActiveIssue(6877, Configuration = TestProvName.AllSQLite, ErrorMessage = "no such column: a_Parent.Value",
			Details = "The statement reads the associated table without joining it and is refused, although the row is new. Measured on SQLite.MS and SQLite.Classic; the MiniProfiler configurations are not measured.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Referenced table \"a_Parent\" not found!",
			Details = "The statement reads the associated table without joining it and is refused, although the row is new. Measured on DuckDB.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllPostgreSQL95Plus, ErrorMessage = "missing FROM-clause entry for table \"a_Parent\"",
			Details = "The statement reads the associated table without joining it and is refused, although the row is new. Measured on PostgreSQL 9.5, 18 and 19; 10 to 17 are not measured. 9.2 and 9.3 pass.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllSqlServer2008Plus, ErrorMessage = "The multi-part identifier \"a_Parent.Value\" could not be bound.",
			Details = "The statement reads the associated table without joining it and is refused, although the row is new. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient; the other versions and the System client are not measured.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00904: \"A_PARENT\".\"Value\": invalid identifier",
			Details = "The statement reads the associated table without joining it and is refused, although the row is new. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client; the other clients are not measured.")]
		[ActiveIssue(6877, Configuration = TestProvName.AllFirebird, ErrorMessage = "Column unknown{0}a_Parent.Value",
			Details = "The statement reads the associated table without joining it and is refused, although the row is new. Measured on Firebird 2.5, 3 and 5; 4 is not measured.")]
		[ActiveIssue(6877, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42703]",
			Details = "The statement reads the associated table without joining it and is refused, although the row is new. Measured on DB2, where the client showed only the SQLSTATE and not the server text.")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6877")]
		public void UpsertSetterReadsAssociationOnInsert([InsertOrUpdateDataSources(TestProvName.AllMySql8Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(new[]
			{
				new UpsertParent { Id = 1, Value = 10 },
			});
			using var items   = db.CreateLocalTable<UpsertItem>();

			var id = 1;

			items.InsertOrUpdate(
				() => new UpsertItem { Id = id, Value = 7, ParentId = 1 },
				x  => new UpsertItem { Value = x.Parent!.Value });

			var value = items
				.Select(r => r.Value)
				.Single();

			value.ShouldBe(7);
		}

		[Table]
		sealed class SerialNumberPageTable
		{
			[Column(DataType = DataType.Char, Length = 11), PrimaryKey, NotNull] public string SerialNumber { get; set; } = null!;
			[Column(DataType = DataType.Int32)] public int PageNumber { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3927")]
		public void InsertFromFilteredQueryWithValueConstant([DataSources(TestProvName.AllSybase, TestProvName.AllSapHana, TestProvName.AllMariaDB, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<SerialNumberPageTable>();

			var serialNumber = "12345678901";
			var pageNumber = 9;
			tb
				.Where(display => display.SerialNumber == serialNumber)
				.Into(tb)
				.Value(display => display.PageNumber, pageNumber)
				.Insert();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3927")]
		public void InsertFromFilteredQueryWithValueLambda([DataSources(TestProvName.AllSybase, TestProvName.AllSapHana, TestProvName.AllMariaDB, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<SerialNumberPageTable>();

			var serialNumber = "12345678901";
			var pageNumber = 9;
			tb
				.Where(display => display.SerialNumber == serialNumber)
				.Into(tb)
				.Value(display => display.PageNumber, r => pageNumber)
				.Insert();
		}

		[Table]
		public partial class KeepIdentityTable
		{
			//[SequenceName("KeepIdentityTable_Id_seq")]
			[PrimaryKey, Identity] public int Id { get; set; }
			[Column] public string? Text { get; set; }
		}

		// Every named provider does fail, in two groups. Access, Firebird and HANA never reach the database -
		// linq2db refuses KeepIdentity up front, by mode for Access and HANA and by provider name for Firebird.
		// The rest do reach it and the identity value collides, each server saying so in its own words.
		[ActiveIssue(4702, Configurations = [TestProvName.AllAccess, TestProvName.AllSapHana],
			ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "BulkCopyOptions.KeepIdentity = true is not supported by BulkCopyType.RowByRow mode",
			Details = "no-issue: Update test to test different RetrieveIdentity modes for all providers with sequences")]
		[ActiveIssue(4702, Configuration = TestProvName.AllFirebird, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "BulkCopyOptions.KeepIdentity = true is not supported by Firebird provider",
			Details = "no-issue: as above, but Firebird is refused by name before the RowByRow check is reached.")]
		[ActiveIssue(4702, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException",
			ErrorMessage = "23505: duplicate key value violates unique constraint \"PK_KeepIdentityTable\"",
			Details = "no-issue: as above; the identity value is written rather than generated, so the key collides.")]
		[ActiveIssue(4702, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException",
			ErrorMessage = "Constraint Error: Duplicate key", Details = "no-issue: as the PostgreSQL half.")]
		[ActiveIssue(4702, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception",
			ErrorMessage = "SQL0798N{0}A value cannot be specified for column", Details = "no-issue: as the PostgreSQL half; DB2 rejects the explicit value outright.")]
		[ActiveIssue(4702, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException",
			ErrorMessage = "A duplicate value cannot be inserted into a unique index.", Details = "no-issue: as the PostgreSQL half.")]
		[ActiveIssue(4702, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException",
			ErrorMessage = "Status: PreconditionFailed", Details = "no-issue: as the PostgreSQL half.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4702")]
		public void BulkCopyKeepIdentityWithRetrieveIdentity([DataSources(false)] string context, [Values] bool useSequence)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<KeepIdentityTable>();

			List<KeepIdentityTable> records = [
				new() { Text = "Text 1" },
				new() { Text = "Text 2" }
			];

			db.BulkCopy(new BulkCopyOptions { KeepIdentity = true }, records.RetrieveIdentity(db, useSequence));
			tb.Insert(() => new KeepIdentityTable() { Text = "Text 3" });
		}

		#region Set with Coalesce
		[Table]
		public partial class Thing
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public string? ThingSequence { get; set; }
			[Column] public int ThingCounter { get; set; }
			[Column] public string? UserFacingId { get; set; }
		}

		[Test]
		public void InsertFromWithCoalesce([IncludeDataSources(
			true,
			// native oracle provider crashes with AV
			TestProvName.AllOracleManaged,
			TestProvName.AllOracleDevart,
			TestProvName.AllSqlServer2012Plus,
			TestProvName.AllClickHouse,
			// PostgreSQL < 10 fails with "unknown to text" conversion on the coalesced untyped literal
			TestProvName.AllPostgreSQL10Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<Thing>();

			var nextCounterQuery =
				from thingSequence in db.SelectQuery(() => "test")
				from lastThingInSequence in tb
					.Where(thing => thing.ThingSequence == thingSequence)
					.DefaultIfEmpty()
				select Sql.ToNullable(
					Sql.Ext
						.Max(lastThingInSequence.ThingCounter)
						.Over()
						.PartitionBy(lastThingInSequence.ThingSequence)
						.ToValue());

			_ = nextCounterQuery
				.Distinct()
				.Insert(
					tb,
					lastCounter => new()
					{
						Id = 1,
						ThingCounter = (lastCounter ?? 0) + 1,
					});
		}

		#endregion

		sealed class InsertFromWithConstantsTable
		{
			[PrimaryKey]
			public int     Id     { get; set; }
			public int?    Value  { get; set; }
			public string? Value1 { get; set; }
			public string? Value2 { get; set; }
			public string? Value3 { get; set; }
			public string? Value4 { get; set; }
		}

		[Test(Description = "Tests that client/duplicate columns not removed (v6.2.0 regression)")]
		public void InsertFromWithSubqueryColumn_Same([DataSources(TestProvName.AllSqlCe, TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllSqlServer2005, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<InsertFromWithConstantsTable>();

			var id1 = 1;
			var id2 = 2;
			var id3 = 3;

			tb.Insert(() => new InsertFromWithConstantsTable()
			{
				Id     = id1,
				Value  = id3,
				// same expressions
				Value1 = tb.Where(r => r.Id == id2).Select(r => r.Value4).SingleOrDefault(),
				Value2 = tb.Where(r => r.Id == id2).Select(r => r.Value4).SingleOrDefault(),
				Value3 = "string 1",
				Value4 = "string 2",
			});
		}

		[Test(Description = "Tests that client/duplicate columns not removed (v6.2.0 regression)")]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void InsertFromWithSubqueryColumn_Different([DataSources(TestProvName.AllSqlCe, TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllSqlServer2005)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<InsertFromWithConstantsTable>();

			var id1 = 1;
			var id2 = 2;
			var id3 = 3;
			var id4 = 4;

			tb.Insert(() => new InsertFromWithConstantsTable()
			{
				Id = id1,
				Value = id3,
				// different expressions
				Value1 = tb.Where(r => r.Id == id2).Select(r => r.Value4).SingleOrDefault(),
				Value2 = tb.Where(r => r.Id == id4).Select(r => r.Value3).FirstOrDefault(),
				Value3 = "string 1",
				Value4 = "string 2",
			});
		}

		[Test(Description = "Tests that client/duplicate columns not removed (v6.2.0 regression)")]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void InsertFromWithSubqueryColumn_DifferentWithDuplicate([DataSources(TestProvName.AllSqlCe, TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllSqlServer2005)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<InsertFromWithConstantsTable>();

			var id1 = 1;
			var id2 = 2;
			var id3 = 3;
			var id4 = 4;

			tb.Insert(() => new InsertFromWithConstantsTable()
			{
				Id = id1,
				Value = id3,
				// different expressions
				Value1 = tb.Where(r => r.Id == id2).Select(r => r.Value4).SingleOrDefault(),
				Value2 = tb.Where(r => r.Id == id4).Select(r => r.Value3).FirstOrDefault(),
				// duplicate
				Value3 = tb.Where(r => r.Id == id2).Select(r => r.Value4).SingleOrDefault(),
				Value4 = "string 2",
			});
		}

		[Table]
		sealed class ArchivableDocument
		{
			[PrimaryKey] public int    Id         { get; set; }
			[Column    ] public string Title      { get; set; } = null!;
			[Column    ] public bool   IsArchived { get; set; }
		}

		// Emulates InsertOrReplace with an UPDATE followed by an INSERT, as a provider without a native upsert does.
		sealed class NoNativeUpsertSQLiteProvider : SQLiteDataProvider
		{
			public NoNativeUpsertSQLiteProvider() : base("SQLite.NoNativeUpsert.ArchiveGuard", SQLiteProvider.Microsoft)
			{
				SqlProviderFlags.IsInsertOrUpdateSupported = false;
			}
		}

		// Archived documents are read-only: every UPDATE this connection runs skips them.
		sealed class ArchiveGuardConnection(DataOptions options) : DataConnection(options)
		{
			protected override SqlStatement ProcessQuery(SqlStatement statement, EvaluationContext context)
			{
				if (statement is SqlUpdateStatement update)
				{
					var isArchived = ((SqlTable)update.Update.Table!).FindFieldByMemberName(nameof(ArchivableDocument.IsArchived))!;

					update.SelectQuery.Where
						.EnsureConjunction()
						.AddEqual(isArchived, new SqlValue(false), CompareNulls.LikeSql);
				}

				return base.ProcessQuery(statement, context);
			}
		}

		// ProcessQuery is the shipped hook for rewriting every statement a connection runs, so the UPDATE an emulated
		// InsertOrReplace runs has to reach it like any other.
		[Test]
		public void EmulatedInsertOrReplace_UpdateGoesThroughProcessQuery()
		{
			using var db = new ArchiveGuardConnection(new DataOptions()
				.UseConnectionString(new NoNativeUpsertSQLiteProvider(), "Data Source=:memory:"));

			using var documents = db.CreateLocalTable(new[]
			{
				new ArchivableDocument { Id = 1, Title = "Signed contract", IsArchived = true },
			});

			Action replace = () => db.InsertOrReplace(new ArchivableDocument { Id = 1, Title = "Edited", IsArchived = true });

			// the guarded UPDATE matches nothing, so the emulation goes on to INSERT a key that already exists
			replace.ShouldThrow<Microsoft.Data.Sqlite.SqliteException>();

			documents
				.Single()
				.Title
				.ShouldBe("Signed contract");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1110")]
		public void InsertIntoReservedWordColumn([DataSources] string configuration)
		{
			using var db = GetDataContext(configuration);
			using (db.CreateLocalTable<ReservedWordColumnRecord>())
			{
				db.Insert(new ReservedWordColumnRecord() { Id = 10, TimeStamp = TestData.DateTime });
			}
		}

		[Table(Name = "ReservedWordColumn")]
		sealed class ReservedWordColumnRecord
		{
			[Column(IsPrimaryKey = true)]
			public int Id { get; set; }

			[Column(IsDiscriminator = true)]
			public DateTime TimeStamp { get; set; }
		}

		// PostgreSQL and SQLite disabled because they need real unique constrain on database side
		// DB2 needs merge api + arraycontext features from 3.0
		[ActiveIssue(1239, Configuration = ProviderName.DB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "SQL0418N{0}untyped parameter marker",
			Details = "DB2 rejects the emulated INSERT OR UPDATE: the null key value reaches it as an untyped parameter marker.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1238")]
		public void InsertOrUpdateWithNullKeyColumn([InsertOrUpdateDataSources(false, TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using (var db = GetDataConnection(context))
			using (db.BeginTransaction())
			{
				db.GetTable<NullableKeyRecord>().Delete();

				db.GetTable<NullableKeyRecord>()
					.InsertOrUpdate(
						() => new NullableKeyRecord()
						{
							Key1 = 143,
							Key2 = null,
							Data = 1
						},
						p => new NullableKeyRecord()
						{
							Data = 1
						});

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));

				db.GetTable<NullableKeyRecord>()
					.InsertOrUpdate(
						() => new NullableKeyRecord()
						{
							Key1 = 143,
							Key2 = null,
							Data = 1
						},
						p => new NullableKeyRecord()
						{
							Data = 1
						});

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));
			}
		}

		// PostgreSQL, SQLite and DuckDB disabled because they need real unique constrain on database side
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1238")]
		public void InsertOrReplaceWithNullKeyColumn([InsertOrUpdateDataSources(false, TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using (var db = GetDataConnection(context))
			using (db.BeginTransaction())
			{
				db.GetTable<NullableKeyRecord>().Delete();

				var record = new NullableKeyRecord()
				{
					Key1 = 143,
					Key2 = null,
					Data = 1
				};

				db.InsertOrReplace(record);

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));

				db.InsertOrReplace(record);

				Assert.That(db.GetTable<NullableKeyRecord>().Count(), Is.EqualTo(1));
			}
		}

		// #5482 / SUG001 regression. The PR rewired SAP HANA's legacy 3-arg
		// InsertOrUpdate(insert, update, keySelector) onto the native `UPSERT … WITH PRIMARY KEY`, which
		// keys on the table PRIMARY KEY and ignores a caller-supplied non-PK key selector — whereas the
		// old 2-statement emulation honored the arbitrary key. Here the match key is the non-PK `Code`
		// column: since Code=100 already exists, the second call must UPDATE that row (count stays 1),
		// not INSERT a new row keyed on the PK `Id=2` (which would make 2 rows).
		// Insert and Update branches are deliberately aligned on their non-key columns (Id, Val) so the
		// native single-statement path is actually exercised — divergent branches fall back to the
		// UPDATE→INSERT emulation (HasDivergentInsertOrUpdateBranches) and would mask the regression.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/5482")]
		public void InsertOrUpdate_NonPkKey_MatchesKeyNotPrimaryKey([IncludeDataSources(TestProvName.AllSapHana)] string context)
		{
			using var db = GetDataConnection(context);
			using var _  = db.CreateLocalTable<NonPkKeyUpsert>();

			db.Insert(new NonPkKeyUpsert { Id = 1, Code = 100, Val = 10 });

			db.GetTable<NonPkKeyUpsert>().InsertOrUpdate(
				() => new NonPkKeyUpsert { Id = 2, Code = 100, Val = 20 },
				p  => new NonPkKeyUpsert { Id = 2, Val = 20 },
				() => new NonPkKeyUpsert { Code = 100 });

			var rows = db.GetTable<NonPkKeyUpsert>().ToList();
			Assert.That(rows, Has.Count.EqualTo(1));
			Assert.That(rows[0].Val, Is.EqualTo(20));
		}

		[Table("InheritanceParent")]
		public class NullableKeyRecord
		{
			[Column("InheritanceParentId"), PrimaryKey]           public int     Key1;
			[Column("Name"),                PrimaryKey, Nullable] public string? Key2;
			[Column("TypeDiscriminator")]                         public int?    Data;
		}

		[Table("SUG001NonPkKey")]
		sealed class NonPkKeyUpsert
		{
			[PrimaryKey] public int Id   { get; set; }
			[Column]     public int Code { get; set; }
			[Column]     public int Val  { get; set; }
		}

		// Not attributed to the issue this test reproduces: that is what the test checks, not why this gate exists. That issue is "Use of null
		// value for parameter of subquery makes it ignore non-null values on next calls", which is unrelated to
		// the INSERT syntax these providers reject.
		[ActiveIssue(Configuration = TestProvName.AllSybase, ErrorTypeName = "AdoNetCore.AseClient.AseException",
			ErrorMessage = "The name 'required_field' is illegal in this context",
			Details = "no-issue: Sybase rejects a column reference where it wants a constant. SqlCe was dropped from this gate - it passes, direct and remote.")]
		// Jet and ACE reject the subquery in the SELECT without FROM that the inserted value becomes; linq2db refuses it first.
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1363")]
		public void InsertSubqueryValueWithNullThenNonNullParameter([DataSources(TestProvName.AllSqlServer2005, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tbl = db.CreateLocalTable<GuidSubqueryInsertRecord>();
			var id1 = TestData.Guid1;
			var id2 = TestData.Guid2;

			insert(id1, null);
			insert(id2, id1);

			var record = tbl.Where(_ => _.Required == id2).Single();
			Assert.That(record.Optional, Is.EqualTo(id1));

			void insert(Guid id, Guid? testId)
			{
				tbl.Insert(() => new GuidSubqueryInsertRecord()
				{
					Required = id,
					Optional = tbl.Where(_ => _.Required == testId).Select(_ => (Guid?)_.Required).SingleOrDefault()
				});
			}
		}

		[Table("GuidSubqueryInsertRecord")]
		public sealed class GuidSubqueryInsertRecord
		{
			[PrimaryKey, Column("required_field")] public Guid  Required { get; set; }
			[Column("optional_field")] public Guid? Optional { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2743")]
		public void InsertProjectedComplexObjectIntoOtherTable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using (db.CreateLocalTable<MessageEventDTO>())
			using (db.CreateLocalTable<MessageEventDTO>(tableName: "MessageEventDTOTb2"))
			{
				var evtQry = db.GetTable<MessageEventDTO>();
				var q = from evt in evtQry
						select new MessageEventCombinedWithoutTranslationDTO
						{
							MessageEventDTO = evt,
						};

				var query = q.Select(x => x.MessageEventDTO!);

				var destination = db.GetTable<MessageEventDTO>().TableName("MessageEventDTOTb2");

				query.Insert(destination, x => x);
			}
		}

		[Table]
		class MessageEventDTO
		{
			[PrimaryKey]
			public int Id { get; set; }
		}

		class MessageEventCombinedWithoutTranslationDTO
		{
			public virtual MessageEventDTO? MessageEventDTO { get; set; }

		}

		[Test]
		public void InsertFromSelectWithNullableFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(InsertSelectAssociationRow.TestData);

			Query(true);

			Query(false);

			var data = tb.ToArray();
			Assert.That(data, Has.Length.EqualTo(5));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(data.Count(r => r.ID == 0 && r.intDataType == 0), Is.EqualTo(2));
				Assert.That(data.Count(r => r.ID == 123 && r.intDataType == 1234), Is.EqualTo(1));
				Assert.That(data.Count(r => r.ID == 1234 && r.intDataType == 1234), Is.EqualTo(2));
			}

			void Query(bool isNull)
			{
				var rows = db.GetTable<InsertSelectAssociationRow>()
					.Where(_ => _.ID == GetNullableShortId(isNull))
					.SelectMany(_ => _.Association)
					.Select(_ => _.ID)
					.Distinct()
					.Insert(
						db.GetTable<InsertSelectAssociationRow>(),
						_ => new InsertSelectAssociationRow()
						{
							Pk = _,
							ID = 123,
							intDataType = _
						});

				if (context.SupportsRowcount())
					Assert.That(rows, Is.EqualTo(isNull ? 0 : 1));
			}
		}

		private short? GetNullableShortId(bool isNull)
		{
			return isNull ? (short?)null : 1234;
		}

		[Table]
		private sealed class InsertSelectAssociationRow
		{
			[PrimaryKey] public int Pk { get; set; }
			[Column] public short ID;

			[Column] public int? intDataType;

			[Association(ThisKey = nameof(ID), OtherKey = nameof(intDataType), CanBeNull = true)]
			public IQueryable<InsertSelectAssociationRow> Association => throw new InvalidOperationException();

			public static InsertSelectAssociationRow[] TestData =
			[
				new InsertSelectAssociationRow() { Pk = 1, ID = 0, intDataType = 0 },
				new InsertSelectAssociationRow() { Pk = 2, ID = 0, intDataType = 0 },
				new InsertSelectAssociationRow() { Pk = 3, ID = 1234, intDataType = 1234 },
				new InsertSelectAssociationRow() { Pk = 4, ID = 1234, intDataType = 1234 },
			];
		}
	}
}
