using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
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

		static InsertFromWithConstantsTable[] RepeatingSubquerySource() =>
		[
			new() { Id = 1, Value = 10, Value1 = "a" },
			new() { Id = 2 },
		];

		static void AssertRows(ITable<InsertFromWithConstantsTable> table, params (int Id, int? Value, string? Value1, string? Value2)[] expected)
		{
			table
				.ToArray()
				.Select(r => (r.Id, r.Value, r.Value1, r.Value2))
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select)]
		public void InsertValueRepeatingSubquery([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			// the first insert meets an empty target, the next ones a target with rows
			Insert(11, 1);
			Insert(12, 2);
			Insert(13, 1);

			AssertRows(target, (11, 1, "a", "a"), (12, 2, null, null), (13, 1, "a", "a"));

			void Insert(int newId, int sourceId)
			{
				var found = source
					.Where(r => r.Id == sourceId)
					.Select(r => r.Value1);

				target
					.Value(t => t.Id,     newId)
					.Value(t => t.Value,  sourceId)
					.Value(t => t.Value1, () => found.SingleOrDefault())
					.Value(t => t.Value2, () => found.SingleOrDefault())
					.Insert();
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void InsertValueRepeatingSubqueryFirst([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			// the first insert meets an empty target
			Insert(11);
			Insert(12);

			AssertRows(target, (11, 10, "a", "a"), (12, 10, "a", "a"));

			void Insert(int newId)
			{
				var found = source.Where(r => r.Id == 1);

				target
					.Value(t => t.Id,     newId)
					.Value(t => t.Value,  () => found.FirstOrDefault()!.Value)
					.Value(t => t.Value1, () => found.FirstOrDefault()!.Value1)
					.Value(t => t.Value2, () => found.Select(r => r.Value1).FirstOrDefault())
					.Insert();
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select)]
		public void InsertIntoRepeatingSubquery([DataSources] string context, [Values] bool into)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			Insert(11, 1);
			Insert(12, 2);
			Insert(13, 1);

			AssertRows(target, (11, 1, "a", "a"), (12, 2, null, null), (13, 1, "a", "a"));

			void Insert(int newId, int sourceId)
			{
				var found = source
					.Where(r => r.Id == sourceId)
					.Select(r => r.Value1);

				(into ? db.Into(target) : target.AsValueInsertable())
					.Value(t => t.Id,     newId)
					.Value(t => t.Value,  sourceId)
					.Value(t => t.Value1, () => found.SingleOrDefault())
					.Value(t => t.Value2, () => found.SingleOrDefault())
					.Insert();
			}
		}

		// Firebird 2.5 and 3 allow 31 characters, and the names of the generator and the trigger add 10.
		[Table("RepeatingIdentity")]
		sealed class RepeatingSubqueryIdentity
		{
			[PrimaryKey, Identity] public int     Id     { get; set; }
			[Column(Length = 50)]  public string? Value1 { get; set; }
			[Column(Length = 50)]  public string? Value2 { get; set; }
		}

		// ClickHouse has no identity; Oracle refuses RETURNING after INSERT ... SELECT.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select)]
		public void InsertValueWithIdentityRepeatingSubquery([DataSources(TestProvName.AllClickHouse, TestProvName.AllOracle)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<RepeatingSubqueryIdentity>();

			for (var i = 1; i <= 2; i++)
			{
				var sourceId = i;

				var found = source
					.Where(r => r.Id == sourceId)
					.Select(r => r.Value1);

				var id = target
					.Value(t => t.Value1, () => found.SingleOrDefault())
					.Value(t => t.Value2, () => found.SingleOrDefault())
					.InsertWithInt32Identity();

				target
					.Count()
					.ShouldBe(i);

				// the two rows differ, so the key of the first one is not accepted for the second
				var inserted = target.Single(r => r.Id == id);
				var expected = i == 1 ? "a" : null;

				inserted.Value1.ShouldBe(expected);
				inserted.Value2.ShouldBe(expected);
			}
		}

		// ClickHouse has no identity; Oracle refuses RETURNING after INSERT ... SELECT.
		[Test]
		public async Task InsertFromQueryWithIdentity([DataSources(TestProvName.AllClickHouse, TestProvName.AllOracle)] string context, [Values] bool isAsync)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<RepeatingSubqueryIdentity>();

			for (var i = 1; i <= 2; i++)
			{
				var sourceId = i;
				var query    = source.Where(r => r.Id == sourceId);

				var id = isAsync
					? await query.InsertWithInt32IdentityAsync(target, r => new RepeatingSubqueryIdentity { Value1 = r.Value1 })
					: query.InsertWithInt32Identity(target, r => new RepeatingSubqueryIdentity { Value1 = r.Value1 });

				target
					.Count()
					.ShouldBe(i);

				target
					.Single(r => r.Id == id)
					.Value1
					.ShouldBe(i == 1 ? "a" : null);
			}
		}

		// The key is read as one value, but every row must be stored. Firebird 3 and 4 refuse RETURNING for several rows.
		[Test]
		public async Task InsertFromQueryWithIdentitySeveralRows([IncludeDataSources(true, TestProvName.AllFirebird5Plus)] string context, [Values] bool isAsync)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<RepeatingSubqueryIdentity>();

			var id = isAsync
				? await source.InsertWithInt32IdentityAsync(target, r => new RepeatingSubqueryIdentity { Value1 = r.Value1 })
				: source.InsertWithInt32Identity(target, r => new RepeatingSubqueryIdentity { Value1 = r.Value1 });

			var rows = target.ToArray();

			rows
				.Select(r => r.Value1)
				.ShouldBe(["a", null], ignoreOrder: true);
			rows
				.Select(r => (int?)r.Id)
				.ShouldContain(id);
		}

		sealed class RepeatingSubqueryName
		{
			public string? First { get; set; }
			public string? Last  { get; set; }
		}

		[Table]
		[Column("FirstName", "Name.First", Length = 50)]
		[Column("LastName",  "Name.Last",  Length = 50)]
		sealed class RepeatingSubqueryPerson
		{
			[PrimaryKey] public int Id { get; set; }

			public RepeatingSubqueryName Name { get; set; } = null!;
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ErrorMessage = ErrorHelper.Error_Subquery_in_Fromless_Select)]
		public void InsertValueComplexTypeRepeatingSubquery([DataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<RepeatingSubqueryPerson>();

			var found = source
				.Where(r => r.Id == 1)
				.Select(r => r.Value1);

			for (var i = 1; i <= 2; i++)
			{
				var id = i;

				target
					.Value(t => t.Id,   () => id)
					.Value(t => t.Name, () => new RepeatingSubqueryName { First = found.SingleOrDefault(), Last = found.SingleOrDefault() })
					.Insert();
			}

			AssertNames((1, "a", "a"), (2, "a", "a"));

			source
				.Into(target)
				.Value(t => t.Id,   s => s.Id + 10)
				.Value(t => t.Name, s => new RepeatingSubqueryName { First = found.SingleOrDefault(), Last = found.SingleOrDefault() })
				.Insert();

			AssertNames((1, "a", "a"), (2, "a", "a"), (11, "a", "a"), (12, "a", "a"));

			void AssertNames(params (int Id, string? First, string? Last)[] expected)
			{
				target
					.OrderBy(r => r.Id)
					.Select(r => new { r.Id, r.Name.First, r.Name.Last })
					.ToArray()
					.Select(r => (r.Id, r.First, r.Last))
					.ShouldBe(expected);
			}
		}

		// Native Access, SqlCe, Sybase and SQL Server 2005 refuse a sub-query in VALUES.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryInInsert([InsertOrUpdateDataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllSqlServer2005)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			Upsert(11, 1);
			Upsert(12, 2);

			AssertRows(target, (11, 20, "a", "a"), (12, 2, null, null));

			Upsert(11, 1);

			AssertRows(target, (11, 8, "a", "a"), (12, 2, null, null));

			// several columns of one sub-query, and an aggregate
			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable
				{
					Id     = 13,
					Value  = (source.Max(r => r.Value) ?? 1) + (source.Max(r => r.Value) ?? 1),
					Value1 = source.SingleOrDefault(r => r.Id == 1)!.Value1,
					Value2 = source.SingleOrDefault(r => r.Id == 1)!.Value1,
				},
				t => new InsertFromWithConstantsTable { Value = 8 });

			AssertRows(target, (11, 8, "a", "a"), (12, 2, null, null), (13, 20, "a", "a"));

			// different columns of one row
			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable
				{
					Id     = 14,
					Value  = source.SingleOrDefault(r => r.Id == 1)!.Value,
					Value1 = source.SingleOrDefault(r => r.Id == 1)!.Value1,
				},
				t => new InsertFromWithConstantsTable { Value = 8 });

			AssertRows(target, (11, 8, "a", "a"), (12, 2, null, null), (13, 20, "a", "a"), (14, 10, "a", null));

			void Upsert(int id, int sourceId)
			{
				var found  = source.Where(r => r.Id == sourceId);
				var value  = found.Select(r => r.Value);
				var value1 = found.Select(r => r.Value1);

				target.InsertOrUpdate(
					() => new InsertFromWithConstantsTable
					{
						Id     = id,
						Value  = (value.SingleOrDefault() ?? 1) + (value.SingleOrDefault() ?? 1),
						Value1 = value1.SingleOrDefault(),
						Value2 = value1.SingleOrDefault(),
					},
					t => new InsertFromWithConstantsTable { Value = 8 });
			}
		}

		// As above; Informix refuses a limited sub-query in VALUES.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryFirstInInsert([InsertOrUpdateDataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllSqlServer2005, TestProvName.AllInformix)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			var found = source.Where(r => r.Id == 1);

			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable
				{
					Id     = 11,
					Value  = found.FirstOrDefault()!.Value,
					Value1 = found.FirstOrDefault()!.Value1,
				},
				t => new InsertFromWithConstantsTable { Value = 8 });

			AssertRows(target, (11, 10, "a", null));
		}

		// As above. An order by the key and an aggregate leave one possible row, like the key filter.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryFirstByKeyInInsert([InsertOrUpdateDataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllSqlServer2005, TestProvName.AllInformix)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			var first = source.OrderBy(r => r.Id);

			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable
				{
					Id     = 11,
					Value  = first.FirstOrDefault()!.Value,
					Value1 = first.FirstOrDefault()!.Value1,
				},
				t => new InsertFromWithConstantsTable { Value = 8 });

			var totals = source
				.GroupBy(r => 1)
				.Select(g => new { Last = g.Max(r => r.Id), First = g.Min(r => r.Value1) });

			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable
				{
					Id     = 12,
					Value  = totals.FirstOrDefault()!.Last,
					Value1 = totals.FirstOrDefault()!.First,
				},
				t => new InsertFromWithConstantsTable { Value = 8 });

			AssertRows(target, (11, 10, "a", null), (12, 2, "a", null));
		}

		// Native Access, SqlCe and DuckDB refuse a sub-query in the SET of an upsert.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryInUpdate([InsertOrUpdateDataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllDuckDB)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			Upsert(11, 1);
			Upsert(12, 2);

			AssertRows(target, (11, 7, "new", null), (12, 7, "new", null));

			Upsert(11, 1);

			AssertRows(target, (11, 20, "a", "a"), (12, 7, "new", null));

			Upsert(12, 2);

			AssertRows(target, (11, 20, "a", "a"), (12, 2, null, null));

			// different columns of one row
			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable { Id = 12, Value = 7 },
				t => new InsertFromWithConstantsTable
				{
					Value  = source.SingleOrDefault(r => r.Id == 1)!.Value,
					Value1 = source.SingleOrDefault(r => r.Id == 1)!.Value1,
				});

			AssertRows(target, (11, 20, "a", "a"), (12, 10, "a", null));

			void Upsert(int id, int sourceId)
			{
				var found  = source.Where(r => r.Id == sourceId);
				var value  = found.Select(r => r.Value);
				var value1 = found.Select(r => r.Value1);

				target.InsertOrUpdate(
					() => new InsertFromWithConstantsTable { Id = id, Value = 7, Value1 = "new" },
					t => new InsertFromWithConstantsTable
					{
						Value  = (value.SingleOrDefault() ?? 1) + (value.SingleOrDefault() ?? 1),
						Value1 = value1.SingleOrDefault(),
						Value2 = value1.SingleOrDefault(),
					});
			}
		}

		// These update with an UPDATE of their own, whose FROM can hold the join. Informix and SAP HANA do too, but name the source again in EXISTS.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryInUpdateKeepsJoin([IncludeDataSources(TestProvName.AllAccessLibRed, TestProvName.AllPostgreSQL93Minus, TestProvName.AllSqlServer2005, TestProvName.AllSybase)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db     = GetDataContext(context, o => o.UseInterceptor(queries));
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable([new InsertFromWithConstantsTable { Id = 11, Value = 5 }]);

			var found = source
				.Where(r => r.Id == 1)
				.Select(r => r.Value1);

			queries.Queries.Clear();

			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable { Id = 11, Value = 7 },
				t => new InsertFromWithConstantsTable
				{
					Value1 = found.SingleOrDefault(),
					Value2 = found.SingleOrDefault(),
				});

			var update = queries.Queries.Single(q => q.Contains("UPDATE"));

			update.ShouldContain("RepeatingSubquerySource");
			update
				.IndexOf("RepeatingSubquerySource", StringComparison.Ordinal)
				.ShouldBe(update.LastIndexOf("RepeatingSubquerySource", StringComparison.Ordinal));

			AssertRows(target, (11, 5, "a", "a"));
		}

		// A copy for each column would not read them from the same row, so these are refused instead of repeated. MySQL needs its
		// own refusal: it would run the statement and read the columns of the new row.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryOverSeveralColumns([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllAccessLibRed, TestProvName.AllMySql, TestProvName.AllMariaDB)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();
			using var source = db.CreateLocalTable(
				"RepeatingSubquerySource",
				[
					new InsertFromWithConstantsTable { Id = 1, Value = 10, Value1 = "a" },
					new InsertFromWithConstantsTable { Id = 2, Value = 10, Value1 = "b" },
					new InsertFromWithConstantsTable { Id = 3, Value = 20, Value1 = "c" },
					new InsertFromWithConstantsTable { Id = 4, Value = 30, Value1 = "0" },
				]);

			var distinct = source
				.Select(r => new { r.Value, r.Value1 })
				.Distinct()
				.OrderBy(r => r.Value1)
				.Skip(1);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = distinct.FirstOrDefault()!.Value,
				Value1 = distinct.FirstOrDefault()!.Value1,
			});

			var grouped = source
				.GroupBy(r => r.Value)
				.Select(g => new { g.Key, Last = g.Max(r => r.Value1) });

			var ordered = grouped.OrderByDescending(r => r.Key);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = ordered.FirstOrDefault()!.Key,
				Value1 = ordered.FirstOrDefault()!.Last,
			});

			// the grouping one level down
			var limited = grouped
				.OrderByDescending(r => r.Key)
				.Take(2)
				.OrderBy(r => r.Last);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = limited.FirstOrDefault()!.Key,
				Value1 = limited.FirstOrDefault()!.Last,
			});

			var nested = grouped
				.AsSubQuery()
				.OrderByDescending(r => r.Key);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = nested.FirstOrDefault()!.Key,
				Value1 = nested.FirstOrDefault()!.Last,
			});

			var first = source
				.Where(r => r.Id == 1)
				.Select(r => new { r.Value, r.Value1 });

			var concat = source
				.Where(r => r.Id == 9)
				.Select(r => new { r.Value, r.Value1 })
				.Concat(first);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = concat.SingleOrDefault()!.Value,
				Value1 = concat.SingleOrDefault()!.Value1,
			});

			// several rows can be the first one: there is no order, or it has ties
			var unordered = source.Where(r => r.Value == 10);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = unordered.FirstOrDefault()!.Id,
				Value1 = unordered.FirstOrDefault()!.Value1,
			});

			var tied = unordered.OrderBy(r => r.Value);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = tied.FirstOrDefault()!.Id,
				Value1 = tied.FirstOrDefault()!.Value1,
			});

			var skipped = tied.Skip(1);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = skipped.SingleOrDefault()!.Id,
				Value1 = skipped.SingleOrDefault()!.Value1,
			});

			var tiedBelow = tied
				.Take(1)
				.OrderBy(r => r.Id);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = tiedBelow.FirstOrDefault()!.Id,
				Value1 = tiedBelow.FirstOrDefault()!.Value1,
			});

			// raw SQL only declares its key
			var raw = db
				.FromSql<InsertFromWithConstantsTable>("SELECT 1 AS Id, Value, Value1, Value2, Value3, Value4 FROM RepeatingSubquerySource")
				.OrderBy(r => r.Id);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = raw.FirstOrDefault()!.Value,
				Value1 = raw.FirstOrDefault()!.Value1,
			});

			// filters by the key that several rows can pass
			var anyOf = source.Where(r => r.Id == 1 || r.Value == 20);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = anyOf.FirstOrDefault()!.Id,
				Value1 = anyOf.FirstOrDefault()!.Value1,
			});

			var sameRow = source.Where(r => r.Id == r.Value / 10);

			AssertRefused(() => new InsertFromWithConstantsTable
			{
				Id     = 11,
				Value  = sameRow.FirstOrDefault()!.Id,
				Value1 = sameRow.FirstOrDefault()!.Value1,
			});

			void AssertRefused(Expression<Func<InsertFromWithConstantsTable>> insert)
			{
				if (context.IsAnyOf(TestProvName.AllMySql, TestProvName.AllMariaDB))
					Assert.That(Upsert, Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.MySql.Error_JoinInUpsertSetter));
				else
					// the database refuses a column of the join that the statement cannot hold
					Assert.That(Upsert, Throws.Exception.With.Message.Contains(context.IsAnyOf(TestProvName.AllSQLite) ? "no such column" : "not found"));

				AssertRows(target);

				void Upsert() => target.InsertOrUpdate(insert, t => new InsertFromWithConstantsTable { Value = 8 });
			}
		}

		// The shapes of InsertOrUpdateRepeatingSubqueryOverSeveralColumns that a copy reads correctly.
		// Native Access, SqlCe, Sybase and SQL Server 2005 refuse a sub-query in VALUES.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryOverGroupedQuery([InsertOrUpdateDataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllSqlServer2005)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			// several columns without an order
			var grouped = source
				.GroupBy(r => r.Id)
				.Select(g => new { g.Key, First = g.Min(r => r.Value1), Last = g.Max(r => r.Value1) })
				.Where(r => r.Key == 1);

			// Oracle refuses a filter on the grouping column in the VALUES of a MERGE, also when the sub-query is used once
			if (context.IsAnyOf(TestProvName.AllOracle))
			{
				Assert.That(UpsertGrouped, Throws.Exception.With.Message.Contains("ORA-38101"));
			}
			else
			{
				UpsertGrouped();

				AssertRows(target, (11, 1, "a", "a"));

				target.Delete();
			}

			// one column of a DISTINCT
			var distinct = source
				.Where(r => r.Id == 1)
				.Select(r => r.Value1)
				.Distinct();

			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable
				{
					Id     = 12,
					Value  = 2,
					Value1 = distinct.SingleOrDefault(),
					Value2 = distinct.SingleOrDefault(),
				},
				t => new InsertFromWithConstantsTable { Value = 8 });

			AssertRows(target, (12, 2, "a", "a"));

			void UpsertGrouped() => target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable
				{
					Id     = 11,
					Value  = grouped.SingleOrDefault()!.Key,
					Value1 = grouped.SingleOrDefault()!.First,
					Value2 = grouped.SingleOrDefault()!.Last,
				},
				t => new InsertFromWithConstantsTable { Value = 8 });
		}

		// DuckDB refuses any sub-query in DO UPDATE, MySQL 5.7 doesn't know the updated row inside one, SqlCe has no scalar sub-queries, and the
		// native Access driver crashes.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryOverTargetInUpdate([InsertOrUpdateDataSources(TestProvName.AllDuckDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSqlCe)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable(
			[
				new InsertFromWithConstantsTable { Id = 11, Value = 1 },
				new InsertFromWithConstantsTable { Id = 12, Value = 2 },
			]);

			Upsert(11);
			Upsert(12);

			AssertRows(target, (11, 1, "a", "a"), (12, 2, null, null));

			void Upsert(int id)
			{
				target.InsertOrUpdate(
					() => new InsertFromWithConstantsTable { Id = id, Value = 7 },
					t => new InsertFromWithConstantsTable
					{
						Value1 = source.SingleOrDefault(r => r.Id == t.Value)!.Value1,
						Value2 = source.SingleOrDefault(r => r.Id == t.Value)!.Value1,
					});
			}
		}

		// Native Access, SqlCe, Sybase and SQL Server 2005 refuse a sub-query in VALUES.
		[Test]
		public void InsertOrUpdateRepeatingSubqueryInKey([InsertOrUpdateDataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllSqlServer2005)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			Upsert();
			AssertRows(target, (20, 7, null, null));

			Upsert();
			AssertRows(target, (20, 8, null, null));

			void Upsert()
			{
				var half = source
					.Where(r => r.Id == 1)
					.Select(r => r.Value!.Value);

				target.InsertOrUpdate(
					() => new InsertFromWithConstantsTable
					{
						Id    = half.SingleOrDefault() + half.SingleOrDefault(),
						Value = 7,
					},
					t => new InsertFromWithConstantsTable { Value = 8 });
			}
		}

		[Test]
		public void InsertOrUpdateRepeatingSubqueryInKeySelector([InsertOrUpdateDataSources] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable<InsertFromWithConstantsTable>();

			Upsert();
			AssertRows(target, (20, 7, null, null));

			Upsert();
			AssertRows(target, (20, 8, null, null));

			void Upsert()
			{
				var half = source
					.Where(r => r.Id == 1)
					.Select(r => r.Value!.Value);

				target.InsertOrUpdate(
					() => new InsertFromWithConstantsTable { Id = 20, Value = 7 },
					t => new InsertFromWithConstantsTable { Value = 8 },
					() => new InsertFromWithConstantsTable
					{
						Id = half.SingleOrDefault() + half.SingleOrDefault(),
					});
			}
		}

		[Table]
		sealed class RepeatingSubqueryChild
		{
			[PrimaryKey] public int  Id       { get; set; }
			[Column]     public int? Value    { get; set; }
			[Column]     public int? ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(Id), CanBeNull = true)]
			public RepeatingSubqueryChild? Parent { get; set; }
		}

		// The providers of InsertOrUpdateRepeatingSubqueryOverTargetInUpdate without SQL Server 2005, which refuses the target's own table here.
		[Test]
		public void InsertOrUpdateAssociationInUpdate([InsertOrUpdateDataSources(TestProvName.AllDuckDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSqlServer2005)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(
			[
				new RepeatingSubqueryChild { Id = 1, Value = 10, ParentId = 2 },
				new RepeatingSubqueryChild { Id = 2, Value = 5 },
				new RepeatingSubqueryChild { Id = 3, Value = 30, ParentId = 1 },
			]);

			Upsert(3, t => new RepeatingSubqueryChild { Value = t.Parent!.Value });
			AssertValue(3, 10);

			Upsert(3, t => new RepeatingSubqueryChild { Value = t.Parent!.Value + t.Parent!.Parent!.Value });
			AssertValue(3, 15);

			// no parent
			Upsert(2, t => new RepeatingSubqueryChild { Value = t.Parent!.Value });
			AssertValue(2, null);

			// a new row
			Upsert(50, t => new RepeatingSubqueryChild { Value = t.Parent!.Value });
			AssertValue(50, 7);

			void Upsert(int id, Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> update)
				=> target.InsertOrUpdate(() => new RepeatingSubqueryChild { Id = id, Value = 7 }, update);

			void AssertValue(int id, int? expected)
			{
				target
					.Single(r => r.Id == id)
					.Value
					.ShouldBe(expected);
			}
		}

		// Several rows can have the lowest Value, so a copy per column could read two of them. The join stays, and MySQL cannot write it.
		[Test]
		public void InsertOrUpdateJoinInUpdate([IncludeDataSources(TestProvName.AllMySql, TestProvName.AllMariaDB)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(
			[
				new RepeatingSubqueryChild { Id = 1, Value = 10 },
				new RepeatingSubqueryChild { Id = 3, Value = 30, ParentId = 1 },
			]);

			var lowest = target.OrderBy(r => r.Value);

			Assert.That(
				() => target.InsertOrUpdate(
					() => new RepeatingSubqueryChild { Id = 3, Value = 7 },
					t => new RepeatingSubqueryChild { Value = lowest.FirstOrDefault()!.Id + lowest.FirstOrDefault()!.Value }),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.MySql.Error_JoinInUpsertSetter));

			AssertValue(30);

			// also when the row is new and its setters would not run
			Assert.That(
				() => target.InsertOrUpdate(
					() => new RepeatingSubqueryChild { Id = 50, Value = 7 },
					t => new RepeatingSubqueryChild { Value = lowest.FirstOrDefault()!.Id + lowest.FirstOrDefault()!.Value }),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.MySql.Error_JoinInUpsertSetter));

			target
				.Count()
				.ShouldBe(2);

			target.InsertOrUpdate(
				() => new RepeatingSubqueryChild { Id = 3, Value = 7 },
				t => new RepeatingSubqueryChild { Value = t.Value + 1 });

			AssertValue(31);

			void AssertValue(int expected)
			{
				target
					.Single(r => r.Id == 3)
					.Value
					.ShouldBe(expected);
			}
		}

		// The providers of InsertOrUpdateAssociationInUpdate, for the same reason.
		[Test]
		public void InsertOrUpdateSubqueryOverUpdatedRow([InsertOrUpdateDataSources(TestProvName.AllDuckDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSqlServer2005)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(
			[
				new RepeatingSubqueryChild { Id = 1, Value = 10 },
				new RepeatingSubqueryChild { Id = 3, Value = 30, ParentId = 1 },
			]);

			// used once
			Upsert(3, t => new RepeatingSubqueryChild { Value = target.SingleOrDefault(r => r.Id == t.Id)!.Value + 1 });
			AssertValue(3, 31);

			Upsert(3, t => new RepeatingSubqueryChild { Value = target.SingleOrDefault(r => r.Id == t.ParentId)!.Value + 1 });
			AssertValue(3, 11);

			// and twice
			Upsert(3, t => new RepeatingSubqueryChild
			{
				Value = target.SingleOrDefault(r => r.Id == t.ParentId)!.Value + target.SingleOrDefault(r => r.Id == t.ParentId)!.Value,
			});
			AssertValue(3, 20);

			// a new row
			Upsert(50, t => new RepeatingSubqueryChild { Value = target.SingleOrDefault(r => r.Id == t.Id)!.Value + 1 });
			AssertValue(50, 7);

			void Upsert(int id, Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> update)
				=> target.InsertOrUpdate(() => new RepeatingSubqueryChild { Id = id, Value = 7 }, update);

			void AssertValue(int id, int expected)
			{
				target
					.Single(r => r.Id == id)
					.Value
					.ShouldBe(expected);
			}
		}

		// An aggregate stays a sub-query where a single row becomes a join. The providers of InsertOrUpdateRepeatingSubqueryOverTargetInUpdate, for the same reason.
		[Test]
		public void InsertOrUpdateCountOverUpdatedRow([InsertOrUpdateDataSources(TestProvName.AllDuckDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSqlCe)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(
			[
				new RepeatingSubqueryChild { Id = 1, Value = 10 },
				new RepeatingSubqueryChild { Id = 3, Value = 30, ParentId = 1 },
				new RepeatingSubqueryChild { Id = 4, Value = 40, ParentId = 1 },
			]);

			// used once
			Upsert(1, t => new RepeatingSubqueryChild { Value = target.Count(r => r.ParentId == t.Id) });
			AssertValue(1, 2);

			Upsert(3, t => new RepeatingSubqueryChild { Value = target.Count(r => r.ParentId == t.Id) });
			AssertValue(3, 0);

			// and twice
			Upsert(1, t => new RepeatingSubqueryChild { Value = target.Count(r => r.ParentId == t.Id) + target.Count(r => r.ParentId == t.Id) });
			AssertValue(1, 4);

			// a new row
			Upsert(50, t => new RepeatingSubqueryChild { Value = target.Count(r => r.ParentId == t.Id) });
			AssertValue(50, 7);

			void Upsert(int id, Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> update)
				=> target.InsertOrUpdate(() => new RepeatingSubqueryChild { Id = id, Value = 7 }, update);

			void AssertValue(int id, int expected)
			{
				target
					.Single(r => r.Id == id)
					.Value
					.ShouldBe(expected);
			}
		}

		// The providers of InsertOrUpdateAssociationInUpdate, for the same reason.
		[Test]
		public void UpsertAssociationInWhen([InsertOrUpdateDataSources(TestProvName.AllDuckDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSqlServer2005)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(
			[
				new RepeatingSubqueryChild { Id = 1, Value = 10 },
				new RepeatingSubqueryChild { Id = 3, Value = 30, ParentId = 1 },
			]);

			Upsert(5);
			AssertValue(30);

			Upsert(10);
			AssertValue(7);

			void Upsert(int parentValue)
			{
				target.Upsert(new RepeatingSubqueryChild { Id = 3, Value = 7 }, u => u
					.Update(v => v
						.When((t, s) => t.Parent!.Value == parentValue)
						.Set(x => x.Value, s => s.Value)));
			}

			void AssertValue(int expected)
			{
				target
					.Single(r => r.Id == 3)
					.Value
					.ShouldBe(expected);
			}
		}

		// MySQL 5.7 doesn't know the updated row inside a sub-query. It must refuse, not read a column of the sub-query's own table.
		[Test]
		public void InsertOrUpdateSubqueryOverUpdatedRowRefused([IncludeDataSources(TestProvName.AllMySql57)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(
			[
				new RepeatingSubqueryChild { Id = 1, Value = 10 },
				new RepeatingSubqueryChild { Id = 3, Value = 30, ParentId = 1 },
			]);

			AssertRefused(t => new RepeatingSubqueryChild { Value = t.Parent!.Value });
			AssertRefused(t => new RepeatingSubqueryChild { Value = t.Parent!.Value + t.Parent!.Value });
			AssertRefused(t => new RepeatingSubqueryChild { Value = target.SingleOrDefault(r => r.Id == t.Id)!.Value + 1 });
			AssertRefused(t => new RepeatingSubqueryChild { Value = target.SingleOrDefault(r => r.Id == t.ParentId)!.Value });

			void AssertRefused(Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> update)
			{
				// the row exists, then it is new
				Assert.That(() => Upsert(3), Throws.Exception.With.Message.Contains("Unknown column"));
				Assert.That(() => Upsert(50), Throws.Exception.With.Message.Contains("Unknown column"));

				target
					.OrderBy(r => r.Id)
					.Select(r => r.Value)
					.ToArray()
					.ShouldBe([10, 30]);

				void Upsert(int id) => target.InsertOrUpdate(() => new RepeatingSubqueryChild { Id = id, Value = 7 }, update);
			}
		}

		// MySQL assigns the columns from left to right: a sub-query must still find its row by the old value of a column set before it.
		// The providers of InsertOrUpdateAssociationInUpdate, for the same reason. No remote context: it has no BulkCopy.
		[Test]
		public void InsertOrUpdateSubqueryAfterChangedColumn([InsertOrUpdateDataSources(false, TestProvName.AllDuckDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSqlCe, TestProvName.AllSqlServer2005)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable<RepeatingSubqueryChild>();

			AssertStored(10, 2, t => new RepeatingSubqueryChild { ParentId = t.Parent!.ParentId, Value = t.Parent!.Value });
			AssertStored(10, 2, t => new RepeatingSubqueryChild { Value = t.Parent!.Value, ParentId = t.Parent!.ParentId });
			AssertStored(10, 2, t => new RepeatingSubqueryChild { ParentId = 2, Value = t.Parent!.Value });
			AssertStored(11, 2, t => new RepeatingSubqueryChild { ParentId = 2, Value = target.SingleOrDefault(r => r.Id == t.ParentId)!.Value + 1 });
			AssertStored(10, 1, t => new RepeatingSubqueryChild { ParentId = t.ParentId, Value = t.Parent!.Value });

			void AssertStored(int value, int parentId, Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> update)
			{
				target.Delete();
				target.BulkCopy(
				[
					new RepeatingSubqueryChild { Id = 1, Value = 10, ParentId = 2 },
					new RepeatingSubqueryChild { Id = 2, Value = 5 },
					new RepeatingSubqueryChild { Id = 3, Value = 30, ParentId = 1 },
				]);

				target.InsertOrUpdate(() => new RepeatingSubqueryChild { Id = 3, Value = 7 }, update);

				var row = target.Single(r => r.Id == 3);

				row.Value.ShouldBe(value);
				row.ParentId.ShouldBe(parentId);
			}
		}

		// Moving the sub-query of Value1 before the setter of Value must not give Value2 the new Value1.
		// The providers of InsertOrUpdateRepeatingSubqueryOverTargetInUpdate, for the same reason.
		[Test]
		public void InsertOrUpdateColumnAfterMovedSubquery([InsertOrUpdateDataSources(TestProvName.AllDuckDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess, TestProvName.AllSqlCe)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable([new InsertFromWithConstantsTable { Id = 11, Value = 1, Value1 = "x" }]);

			target.InsertOrUpdate(
				() => new InsertFromWithConstantsTable { Id = 11, Value = 7 },
				t => new InsertFromWithConstantsTable
				{
					Value  = 2,
					Value1 = source.SingleOrDefault(r => r.Id == t.Value)!.Value1,
					Value2 = t.Value1,
				});

			AssertRows(target, (11, 2, "a", "x"));
		}

		// Only MySQL and MariaDB assign from left to right, and MySQL 5.7 refuses the sub-query. Upsert writes the setters in the order of
		// the entity's columns, Value before ParentId.
		[Test]
		public void UpsertSubqueryAfterChangedColumn([IncludeDataSources(TestProvName.AllMySql8Plus)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable(
			[
				new RepeatingSubqueryChild { Id = 1, Value = 10 },
				new RepeatingSubqueryChild { Id = 2, Value = 5 },
				new RepeatingSubqueryChild { Id = 4, Value = 1 },
			]);

			target.Upsert(new RepeatingSubqueryChild { Id = 4, Value = 2 }, u => u
				.Update(v => v.Set(x => x.ParentId, (t, s) => target.SingleOrDefault(r => r.Id == t.Value)!.Value)));

			var row = target.Single(r => r.Id == 4);

			row.Value.ShouldBe(2);
			row.ParentId.ShouldBe(10);
		}

		// Only MySQL and MariaDB assign from left to right. Each setter needs the old value of the other's column, so no order is right.
		[Test]
		public void InsertOrUpdateSubqueriesOverEachOther([IncludeDataSources(TestProvName.AllMySql, TestProvName.AllMariaDB)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable([new RepeatingSubqueryChild { Id = 3, Value = 3, ParentId = 3 }]);

			AssertRefused(t => new RepeatingSubqueryChild
			{
				ParentId = target.SingleOrDefault(r => r.Id == t.Value)!.Id + 1,
				Value    = t.Parent!.Value + 1,
			});

			// one of the two reads is a plain column
			AssertRefused(t => new RepeatingSubqueryChild
			{
				ParentId = t.Value,
				Value    = t.Parent!.Value + 1,
			});

			// close to the pair of InsertOrUpdateColumnsFillingEachOther: Value can change although ParentId is NULL
			AssertRefused(t => new RepeatingSubqueryChild
			{
				Value    = t.Value    ?? t.ParentId ?? 1,
				ParentId = t.ParentId ?? target.SingleOrDefault(r => r.Id == t.Value)!.Value,
			});

			// and ParentId is replaced although it has a value
			AssertRefused(t => new RepeatingSubqueryChild
			{
				Value    = t.Value ?? t.ParentId,
				ParentId = target.SingleOrDefault(r => r.Id == t.Value)!.Value ?? t.ParentId,
			});

			void AssertRefused(Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> update)
			{
				Assert.That(
					() => target.InsertOrUpdate(() => new RepeatingSubqueryChild { Id = 3, Value = 7 }, update),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.MySql.Error_UpsertSetterOrder));

				var row = target.Single();

				row.Value.ShouldBe(3);
				row.ParentId.ShouldBe(3);
			}
		}

		// Each setter reads the other's column, but only to fill a missing value, so the written order is right.
		// Only MySQL and MariaDB assign from left to right, and MySQL 5.7 refuses the sub-query.
		[Test]
		public void InsertOrUpdateColumnsFillingEachOther([IncludeDataSources(TestProvName.AllMySql8Plus)] string context)
		{
			using var db     = GetDataContext(context);
			using var target = db.CreateLocalTable<RepeatingSubqueryChild>();

			Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> fill = t => new RepeatingSubqueryChild
			{
				Value    = t.Value    ?? t.ParentId,
				ParentId = t.ParentId ?? target.SingleOrDefault(r => r.Id == t.Value)!.Value,
			};

			AssertFilled(null, 2,    2,    2,    fill);
			AssertFilled(1,    null, 1,    10,   fill);
			AssertFilled(1,    2,    1,    2,    fill);
			AssertFilled(null, null, null, null, fill);

			// written the other way round, Value would get the count
			AssertFilled(null, null, null, 0, t => new RepeatingSubqueryChild
			{
				Value    = t.Value    ?? t.ParentId,
				ParentId = t.ParentId ?? target.Count(r => r.Id == t.Value),
			});

			target.Delete(r => r.Id == 3);
			target.Insert(() => new RepeatingSubqueryChild { Id = 3, Value = 1 });

			target.Upsert(new RepeatingSubqueryChild { Id = 3, Value = 7 }, u => u
				.Update(v => v
					.Set(x => x.Value,    (t, s) => t.Value ?? t.ParentId)
					.Set(x => x.ParentId, (t, s) => t.ParentId ?? target.SingleOrDefault(r => r.Id == t.Value)!.Value)));

			var upserted = target.Single(r => r.Id == 3);

			upserted.Value.ShouldBe(1);
			upserted.ParentId.ShouldBe(10);

			void AssertFilled(int? value, int? parentId, int? expectedValue, int? expectedParentId, Expression<Func<RepeatingSubqueryChild, RepeatingSubqueryChild?>> update)
			{
				target.Delete();
				target.BulkCopy(
				[
					new RepeatingSubqueryChild { Id = 1, Value = 10 },
					new RepeatingSubqueryChild { Id = 2, Value = 5 },
					new RepeatingSubqueryChild { Id = 3, Value = value, ParentId = parentId },
				]);

				target.InsertOrUpdate(() => new RepeatingSubqueryChild { Id = 3, Value = 7 }, update);

				var row = target.Single(r => r.Id == 3);

				row.Value.ShouldBe(expectedValue);
				row.ParentId.ShouldBe(expectedParentId);
			}
		}

		// Like the pair of InsertOrUpdateColumnsFillingEachOther, but Value1 can change although Value2 is NULL.
		// Only MySQL and MariaDB assign from left to right, and MySQL 5.7 refuses the sub-query.
		[Test]
		public void InsertOrUpdateColumnFilledFromThirdColumn([IncludeDataSources(TestProvName.AllMySql8Plus)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable("RepeatingSubquerySource", RepeatingSubquerySource());
			using var target = db.CreateLocalTable([new InsertFromWithConstantsTable { Id = 11, Value3 = "a" }]);

			AssertRefused(t => new InsertFromWithConstantsTable
			{
				Value1 = t.Value3 ?? t.Value2,
				Value2 = t.Value2 ?? source
					.Where(r => r.Value1 == t.Value1)
					.Select(r => r.Value1)
					.FirstOrDefault(),
			});

			// or the sub-query is used although Value2 has a value
			AssertRefused(t => new InsertFromWithConstantsTable
			{
				Value1 = t.Value1 ?? t.Value2,
				Value2 = t.Value4 ?? source
					.Where(r => r.Value1 == t.Value1)
					.Select(r => r.Value1)
					.FirstOrDefault(),
			});

			// the setter of Value2 is written first and doesn't find the new Value1
			Upsert(t => new InsertFromWithConstantsTable
			{
				Value1 = t.Value1 ?? t.Value3,
				Value2 = t.Value2 ?? source
					.Where(r => r.Value1 == t.Value1)
					.Select(r => r.Value1)
					.FirstOrDefault(),
			});

			AssertRows(target, (11, null, "a", null));

			void AssertRefused(Expression<Func<InsertFromWithConstantsTable, InsertFromWithConstantsTable?>> update)
			{
				Assert.That(() => Upsert(update), Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.MySql.Error_UpsertSetterOrder));

				AssertRows(target, (11, null, null, null));
			}

			void Upsert(Expression<Func<InsertFromWithConstantsTable, InsertFromWithConstantsTable?>> update) =>
				target.InsertOrUpdate(() => new InsertFromWithConstantsTable { Id = 11, Value = 7 }, update);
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
