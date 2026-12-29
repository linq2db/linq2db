using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Linq.Expressions;
using System.Runtime.InteropServices;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class EnumMappingTests : TestBase
	{
		enum TestEnum1
		{
			[MapValue(ProviderName.Access, 11), MapValue(11L)] Value1 = 3,
			[MapValue(ProviderName.Access, 12), MapValue(12L)] Value2,
		}

		enum TestEnum2
		{
			Value1 = 3,
			Value2,
		}

		enum TestEnum21
		{
			[MapValue(ProviderName.Access, 11), MapValue(11L)] Value1 = 3,
			[MapValue(ProviderName.Access, 12), MapValue(12L)] Value2,
		}

		enum TestEnum3
		{
			Value1 = 3,
			Value2,
		}

		enum UndefinedEnum
		{
			[MapValue(ProviderName.Access, 11), MapValue(11L)]
			Value1,
			[MapValue(ProviderName.Access, 12), MapValue(12L)]
			Value2,
		}

		[Table("LinqDataTypes")]
		sealed class TestTable1
		{
			[PrimaryKey, Column("ID")] public int       Id;
			[Column("BigIntValue")]    public TestEnum1 TestField;
		}

		[Table("LinqDataTypes")]
		sealed class TestTable2
		{
			[PrimaryKey, Column("ID")] public int        Id;
			[Column("BigIntValue")]    public TestEnum21 TestField;
			[Column("IntValue")]       public TestEnum3  Int32Field;
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable1
		{
			[PrimaryKey, Column("ID")] public int?       Id;
			[Column("BigIntValue")]    public TestEnum1? TestField;
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable2
		{
			[PrimaryKey, Column("ID")] public int?        Id;
			[Column("BigIntValue")]    public TestEnum21? TestField;
			[Column("IntValue")]       public TestEnum3?  Int32Field;
		}

		[Table("LinqDataTypes")]
		sealed class RawTable
		{
			[PrimaryKey, Column("ID")] public int  Id;
			[Column("BigIntValue")]    public long TestField;
			[Column("IntValue")]       public int  Int32Field;
		}

		[Table("LinqDataTypes")]
		sealed class UndefinedValueTest
		{
			[PrimaryKey, Column("ID")] public int?          Id;
			[Column("BigIntValue")]    public UndefinedEnum TestField;
		}

		sealed class Cleaner : IDisposable
		{
			private readonly int _records;
			readonly ITestDataContext _db;

			public Cleaner(ITestDataContext db, int records = 1)
			{
				_records = records;
				_db = db;
				Clean();
			}

			private void Clean()
			{
				_db.GetTable<RawTable>().Where(r => r.Id >= RID && r.Id < RID + _records).Delete();
			}

			public void Dispose()
			{
				try
				{
					// rollback emulation for WCF
					Clean();
				}
				catch
				{
				}
			}
		}

		const long VAL2 = 12;
		const long VAL1 = 11;
		const int  RID  = 101;

		[Test]
		public void EnumMapInsert1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<TestTable1>().Insert(() => new TestTable1
				{
					Id = RID,
					TestField = TestEnum1.Value2
				});

				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsert2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<TestTable2>().Insert(() => new TestTable2
				{
					Id = RID,
					TestField = TestEnum21.Value2
				});

				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsert3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<NullableTestTable1>().Insert(() => new NullableTestTable1
				{
					Id = RID,
					TestField = TestEnum1.Value2
				});

				Assert.That(db.GetTable<RawTable>()
					.Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsert4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<NullableTestTable2>().Insert(() => new NullableTestTable2
				{
					Id = RID,
					TestField = TestEnum21.Value2
				});

				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapWhere1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<TestTable1>().Where(r => r.Id == RID && r.TestField == TestEnum1.Value2).Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(TestEnum1.Value2));
			}
		}

		[Test]
		public void EnumMapWhere2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<TestTable2>().Where(r => r.Id == RID && r.TestField == TestEnum21.Value2).Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(TestEnum21.Value2));
			}
		}

		[Test]
		public void EnumMapWhere3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value2)
					.Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(TestEnum1.Value2));
			}
		}

		[Test]
		public void EnumMapWhere4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value2)
					.Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(TestEnum21.Value2));
			}
		}

		[Test]
		public void EnumMapUpdate1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<TestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value1)
					.Update(r => new TestTable1 { TestField = TestEnum1.Value2 });

				var result = db.GetTable<RawTable>()
					.Where(r => r.Id == RID && r.TestField == VAL2)
					.Select(r => r.TestField)
					.FirstOrDefault();

				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapUpdate2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<TestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value1)
					.Update(r => new TestTable2 { TestField = TestEnum21.Value2 });

				var result = db.GetTable<RawTable>()
					.Where(r => r.Id == RID && r.TestField == VAL2)
					.Select(r => r.TestField)
					.FirstOrDefault();

				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapUpdate3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value1)
					.Update(r => new NullableTestTable1 { TestField = TestEnum1.Value2 });

				var result = db.GetTable<RawTable>()
					.Where(r => r.Id == RID && r.TestField == VAL2)
					.Select(r => r.TestField)
					.FirstOrDefault();

				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapUpdate4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value1)
					.Update(r => new NullableTestTable2 { TestField = TestEnum21.Value2 });

				var result = db.GetTable<RawTable>()
					.Where(r => r.Id == RID && r.TestField == VAL2)
					.Select(r => r.TestField)
					.FirstOrDefault();

				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapSelectAnon1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<TestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value2)
					.Select(r => new { r.TestField })
					.FirstOrDefault()!;

				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.EqualTo(TestEnum1.Value2));
			}
		}

		[Test]
		public void EnumMapSelectAnon2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<TestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value2)
					.Select(r => new { r.TestField })
					.FirstOrDefault()!;

				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.EqualTo(TestEnum21.Value2));
			}
		}

		[Test]
		public void EnumMapSelectAnon3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value2)
					.Select(r => new { r.TestField })
					.FirstOrDefault()!;

				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.EqualTo(TestEnum1.Value2));
			}
		}

		[Test]
		public void EnumMapSelectAnon4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value2)
					.Select(r => new { r.TestField })
					.FirstOrDefault()!;

				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.EqualTo(TestEnum21.Value2));
			}
		}

		[Test]
		public void EnumMapDelete1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<TestTable1>().Delete(r => r.Id == RID && r.TestField == TestEnum1.Value2);
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapDelete2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<TestTable2>().Delete(r => r.Id == RID && r.TestField == TestEnum21.Value2);
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapDelete3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<NullableTestTable1>().Delete(r => r.Id == RID && r.TestField == TestEnum1.Value2);
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapDelete4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<NullableTestTable2>().Delete(r => r.Id == RID && r.TestField == TestEnum21.Value2);
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapSet1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<TestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value1)
					.Set(r => r.TestField, TestEnum1.Value2).Update();
				var result = db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapSet2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<TestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value1)
					.Set(r => r.TestField, TestEnum21.Value2).Update();
				var result = db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapSet3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					Int32Field = 3
				});

				db.GetTable<TestTable2>()
					.Where(r => r.Id == RID && r.Int32Field == TestEnum3.Value1)
					.Set(r => r.Int32Field, () => TestEnum3.Value2).Update();

				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.Int32Field == 4).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapSet4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value1)
					.Set(r => r.TestField, TestEnum1.Value2).Update();
				var result = db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapSet5([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL1
				});

				db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value1)
					.Set(r => r.TestField, TestEnum21.Value2).Update();
				var result = db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Select(r => r.TestField).FirstOrDefault();
				Assert.That(result, Is.EqualTo(VAL2));
			}
		}

		[Test]
		public void EnumMapSet6([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					Int32Field = 3
				});

				db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && r.Int32Field == TestEnum3.Value1)
					.Set(r => r.Int32Field, () => TestEnum3.Value2).Update();
				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.Int32Field == 4).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapContains1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(db.GetTable<TestTable1>()
					.Where(r => r.Id == RID && new[] { TestEnum1.Value2 }.Contains(r.TestField)).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapContains2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(db.GetTable<TestTable2>().Where(r => r.Id == RID && new[] { TestEnum21.Value2 }.Contains(r.TestField)).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapContains3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID && new[] { (TestEnum1?)TestEnum1.Value2 }.Contains(r.TestField)).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapContains4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && new[] { (TestEnum21?)TestEnum21.Value2 }.Contains(r.TestField)).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapSelectNull1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID
				});

				var result = db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID)
					.Select(r => new { r.TestField })
					.FirstOrDefault()!;

				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.Null);
			}
		}

		[Test]
		public void EnumMapSelectNull2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID
				});

				var result = db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID)
					.Select(r => new { r.TestField })
					.FirstOrDefault()!;

				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.Null);
			}
		}

		[Test]
		public void EnumMapWhereNull1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID
				});

				var result = db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID && r.TestField == null)
					.Select(r => new { r.TestField }).FirstOrDefault()!;
				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.Null);
			}
		}

		[Test]
		public void EnumMapWhereNull2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID
				});

				var result = db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && r.TestField == null)
					.Select(r => new { r.TestField }).FirstOrDefault()!;
				Assert.That(result, Is.Not.Null);
				Assert.That(result.TestField, Is.Null);
			}
		}

		[Test]
		public void EnumMapInsertObject1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.Insert(new TestTable1
				{
					Id = RID,
					TestField = TestEnum1.Value2
				});

				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsertObject2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.Insert(new TestTable2
				{
					Id = RID,
					TestField = TestEnum21.Value2
				});

				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsertObject3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.Insert(new NullableTestTable1
				{
					Id = RID,
					TestField = TestEnum1.Value2
				});

				Assert.That(db.GetTable<RawTable>()
					.Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsertObject4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.Insert(new NullableTestTable2
				{
					Id = RID,
					TestField = TestEnum21.Value2
				});

				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID && r.TestField == VAL2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsertFromSelectWithParam1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 2))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var param = TestEnum1.Value1;

				// insert a distinct row (RID + 1) rather than a duplicate of the source PK: YDB enforces
				// the LinqDataTypes primary key, so re-inserting RID would conflict.
				var result = db.GetTable<TestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value2)
					.Select(r => new TestTable1
					{
						Id = r.Id + 1,
						TestField = param
					})
					.Insert(db.GetTable<TestTable1>(), r => r);

				if (context.SupportsRowcount())
					Assert.That(result, Is.EqualTo(1));
				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID + 1 && r.TestField == VAL1).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsertFromSelectWithParam2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 2))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var param = TestEnum21.Value1;

				// insert a distinct row (RID + 1) rather than a duplicate of the source PK: YDB enforces
				// the LinqDataTypes primary key, so re-inserting RID would conflict.
				var result = db.GetTable<TestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value2)
					.Select(r => new TestTable2
					{
						Id = r.Id + 1,
						TestField = param
					})
					.Insert(db.GetTable<TestTable2>(), r => r);

				if (context.SupportsRowcount())
					Assert.That(result, Is.EqualTo(1));
				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID + 1 && r.TestField == VAL1).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsertFromSelectWithParam3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 2))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var param = TestEnum1.Value1;

				// insert a distinct row (RID + 1) rather than a duplicate of the source PK: YDB enforces
				// the LinqDataTypes primary key, so re-inserting RID would conflict.
				var result = db.GetTable<NullableTestTable1>()
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value2)
					.Select(r => new NullableTestTable1
					{
						Id = r.Id + 1,
						TestField = param
					})
					.Insert(db.GetTable<NullableTestTable1>(), r => r);

				if (context.SupportsRowcount())
					Assert.That(result, Is.EqualTo(1));
				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID + 1 && r.TestField == VAL1).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapInsertFromSelectWithParam4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 2))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var param = TestEnum21.Value1;

				// insert a distinct row (RID + 1) rather than a duplicate of the source PK: YDB enforces
				// the LinqDataTypes primary key, so re-inserting RID would conflict.
				var result = db.GetTable<NullableTestTable2>()
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value2)
					.Select(r => new NullableTestTable2
					{
						Id = r.Id + 1,
						TestField = param
					})
					.Insert(db.GetTable<NullableTestTable2>(), r => r);

				if (context.SupportsRowcount())
					Assert.That(result, Is.EqualTo(1));
				Assert.That(db.GetTable<RawTable>().Where(r => r.Id == RID + 1 && r.TestField == VAL1).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapDeleteEquals1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<TestTable1>().Delete(r => r.Id == RID && r.TestField.Equals(TestEnum1.Value2));
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapDeleteEquals2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<TestTable2>().Delete(r => r.Id == RID && r.TestField.Equals(TestEnum21.Value2));
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapDeleteEquals3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<NullableTestTable1>().Delete(r => r.Id == RID && r.TestField.Equals(TestEnum1.Value2));

				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapDeleteEquals4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var cnt = db.GetTable<NullableTestTable2>().Delete(r => r.Id == RID && r.TestField.Equals(TestEnum21.Value2));

				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapCustomPredicate1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var entityParameter = Expression.Parameter(typeof(TestTable1), "entity"); // parameter name required for BLToolkit
				var filterExpression = Expression.Equal(Expression.Field(entityParameter, "TestField"), Expression.Constant(TestEnum1.Value2));
				var filterPredicate = Expression.Lambda<Func<TestTable1, bool>>(filterExpression, entityParameter);
				var result = db.GetTable<TestTable1>().Where(filterPredicate).ToList();

				Assert.That(result, Has.Count.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapCustomPredicate2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var entityParameter = Expression.Parameter(typeof(TestTable2), "entity"); // parameter name required for BLToolkit
				var filterExpression = Expression.Equal(Expression.Field(entityParameter, "TestField"), Expression.Constant(TestEnum21.Value2));
				var filterPredicate = Expression.Lambda<Func<TestTable2, bool>>(filterExpression, entityParameter);
				var result = db.GetTable<TestTable2>().Where(filterPredicate).ToList();

				Assert.That(result, Has.Count.EqualTo(1));
			}
		}

		[Table("LinqDataTypes")]
		sealed class TestTable3
		{
			[PrimaryKey]            public int        ID;
			[Column("BigIntValue")] public TestEnum1? TargetType;
			[Column("IntValue")]    public int?       TargetID;
		}

		[StructLayout(LayoutKind.Auto)]
		struct ObjectReference
		{
			public TestEnum1 TargetType;

			public int TargetID;

			public ObjectReference(TestEnum1 targetType, int tagetId)
			{
				TargetType = targetType;
				TargetID = tagetId;
			}
		}

		[Test]
		public void Test_4_1_18_Regression1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2,
					Int32Field = 10
				});

				var result = db.GetTable<TestTable3>().Where(r => r.ID == RID).Select(_ => new
				{
					Target = _.TargetType != null && _.TargetID != null
					  ? new ObjectReference(_.TargetType.Value, _.TargetID.Value)
					  : default(ObjectReference?)
				})
				.ToArray();

				Assert.That(result, Has.Length.EqualTo(1));
				Assert.That(result[0].Target, Is.Not.Null);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[0].Target!.Value.TargetID, Is.EqualTo(10));
					Assert.That(result[0].Target!.Value.TargetType, Is.EqualTo(TestEnum1.Value2));
				}
			}
		}

		[Table("LinqDataTypes")]
		sealed class TestTable4
		{
			[PrimaryKey]            public int        ID;
			[Column("BigIntValue")] public TestEnum2? TargetType;
			[Column("IntValue")]    public int?       TargetID;
		}

		[StructLayout(LayoutKind.Auto)]
		struct ObjectReference2
		{
			public TestEnum2 TargetType;

			public int TargetID;

			public ObjectReference2(TestEnum2 targetType, int tagetId)
			{
				TargetType = targetType;
				TargetID = tagetId;
			}
		}

		[Test]
		public void Test_4_1_18_Regression2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable()
				{
					Id = RID,
					TestField = (long)TestEnum2.Value2,
					Int32Field = 10
				});

				var result = db.GetTable<TestTable4>().Where(r => r.ID == RID).Select(_ => new
				{
					Target = _.TargetType != null && _.TargetID != null
					  ? new ObjectReference2(_.TargetType.Value, _.TargetID.Value)
					  : default(ObjectReference2?)
				})
				.ToArray();

				Assert.That(result, Has.Length.EqualTo(1));
				Assert.That(result[0].Target, Is.Not.Null);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[0].Target!.Value.TargetID, Is.EqualTo(10));
					Assert.That(result[0].Target!.Value.TargetType, Is.EqualTo(TestEnum2.Value2));
				}
			}
		}

		sealed class NullableResult
		{
			public TestEnum1? Value;
		}

		TestEnum1 Convert(TestEnum1 val)
		{
			return val;
		}

		[Test]
		public void EnumMapSelectNull_Regression([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				var result = db.GetTable<TestTable1>()
					.Where(r => r.Id == RID)
					.Select(r => new NullableResult { Value = Convert(r.TestField) })
					.FirstOrDefault()!;

				Assert.That(result, Is.Not.Null);
				Assert.That(result.Value, Is.EqualTo(TestEnum1.Value2));
			}
		}

		[Flags]
		enum TestFlag
		{
			Value1 = 0x1,
			Value2 = 0x2
		}

		[Table]
		sealed class TestTable5
		{
			[PrimaryKey] public int      ID;
			[Column]     public TestFlag IntValue;
		}

		[Test]
		public void TestFlagEnum([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<TestTable5>();
			// MA0192 wants HasFlag here, but this is an expression tree translated to SQL and the bitwise
			// form is exactly what this test covers — HasFlag would exercise a different translation path.
#pragma warning disable MA0192 // Use HasFlag instead of bitwise checks
			var result =
					from t in table
					where (t.IntValue & TestFlag.Value1) != 0
					select t;
#pragma warning restore MA0192

			result.ToArray();

			var sql = result.ToSqlQuery().Sql;

			Assert.That(sql, Is.Not.Contains("Convert").And.Not.Contains("Int(").And.Not.Contains("Cast"));
		}

		[Test]
		public void EnumMapIntermediateObject1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(
					db.GetTable<TestTable1>()
					.Select(r => new { r.Id, r.TestField })
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapIntermediateObject2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(
					db.GetTable<TestTable2>()
					.Select(r => new { r.Id, r.TestField })
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapIntermediateObject3([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(
					db.GetTable<NullableTestTable1>()
					.Select(r => new { r.Id, r.TestField })
					.Where(r => r.Id == RID && r.TestField == TestEnum1.Value2).Count(), Is.EqualTo(1));
			}
		}

		[Test]
		public void EnumMapIntermediateObject4([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = VAL2
				});

				Assert.That(
					db.GetTable<NullableTestTable2>()
					.Select(r => new { r.Id, r.TestField })
					.Where(r => r.Id == RID && r.TestField == TestEnum21.Value2).Count(), Is.EqualTo(1));
			}
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable01
		{
			[PrimaryKey, Column("ID")] public int?           Id;
			[Column("IntValue")]       public NullableEnum01 Value;
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable02
		{
			[PrimaryKey, Column("ID")] public int?            Id;
			[Column("IntValue")]       public NullableEnum01? Value;
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable03
		{
			[PrimaryKey, Column("ID")] public int?           Id;
			[Column("StringValue")]    public NullableEnum02 Value;
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable04
		{
			[PrimaryKey, Column("ID")] public int?            Id;
			[Column("StringValue")]    public NullableEnum02? Value;
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable05
		{
			[PrimaryKey, Column("ID")] public int?           Id;
			[Column("IntValue")]       public NullableEnum03 Value;
		}

		[Table("LinqDataTypes")]
		sealed class NullableTestTable06
		{
			[PrimaryKey, Column("ID")] public int?            Id;
			[Column("IntValue")]       public NullableEnum03? Value;
		}

		enum NullableEnum01
		{
			[MapValue(11)]   Value1 = 3,
			[MapValue(22)]   Value2,
			[MapValue(null)] Value3
		}

		enum NullableEnum02
		{
			[MapValue("11")] Value1 = 3,
			[MapValue("22")] Value2,
			[MapValue(null)] Value3
		}

		enum NullableEnum03
		{
			[MapValue(11)]   Value1 = 3,
			[MapValue(0)]    Value2,
			[MapValue(null)] Value3
		}

		[Table("LinqDataTypes")]
		sealed class RawTable2
		{
			[PrimaryKey, Column("ID")] public int     Id;
			[Column("IntValue")]       public int?    Int32;
			[Column("StringValue")]    public string? String;
		}

		[Test]
		public void NullableEnumWithNullValue01([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 3))
			{
				db.Insert(new NullableTestTable01()
				{
					Id = RID,
					Value = NullableEnum01.Value1
				});

				db.Insert(new NullableTestTable01()
				{
					Id = RID + 1,
					Value = NullableEnum01.Value2
				});

				db.Insert(new NullableTestTable01()
				{
					Id = RID + 2,
					Value = NullableEnum01.Value3
				});

				var records = db.GetTable<NullableTestTable01>().Where(r => r.Id >= RID && r.Id <= RID + 2).OrderBy(r => r.Id).ToArray();
				var rawRecords = db.GetTable<RawTable2>().Where(r => r.Id >= RID && r.Id <= RID + 2).OrderBy(r => r.Id).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(records, Has.Length.EqualTo(3));
					Assert.That(rawRecords, Has.Length.EqualTo(3));
					Assert.That(records[0].Id, Is.EqualTo(RID));
					Assert.That(rawRecords[0].Id, Is.EqualTo(RID));
					Assert.That(records[0].Value, Is.EqualTo(NullableEnum01.Value1));
					Assert.That(rawRecords[0].Int32, Is.EqualTo(11));

					Assert.That(records[1].Id, Is.EqualTo(RID + 1));
					Assert.That(rawRecords[1].Id, Is.EqualTo(RID + 1));
					Assert.That(records[1].Value, Is.EqualTo(NullableEnum01.Value2));
					Assert.That(rawRecords[1].Int32, Is.EqualTo(22));

					Assert.That(records[2].Id, Is.EqualTo(RID + 2));
					Assert.That(rawRecords[2].Id, Is.EqualTo(RID + 2));
					// for non-nullable enum on read null value mapped
					Assert.That(records[2].Value, Is.EqualTo(NullableEnum01.Value3));
					Assert.That(rawRecords[2].Int32, Is.Null);
				}
			}
		}

		[Test]
		public void NullableEnumWithNullValue02([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 4))
			{
				db.Insert(new NullableTestTable02()
				{
					Id = RID,
					Value = NullableEnum01.Value1
				});

				db.Insert(new NullableTestTable02()
				{
					Id = RID + 1,
					Value = NullableEnum01.Value2
				});

				db.Insert(new NullableTestTable02()
				{
					Id = RID + 2,
					Value = NullableEnum01.Value3
				});

				db.Insert(new NullableTestTable02()
				{
					Id = RID + 3
				});

				var records = db.GetTable<NullableTestTable02>().Where(r => r.Id >= RID && r.Id <= RID + 3).OrderBy(r => r.Id).ToArray();
				var rawRecords = db.GetTable<RawTable2>().Where(r => r.Id >= RID && r.Id <= RID + 3).OrderBy(r => r.Id).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(records, Has.Length.EqualTo(4));
					Assert.That(rawRecords, Has.Length.EqualTo(4));
					Assert.That(records[0].Id, Is.EqualTo(RID));
					Assert.That(rawRecords[0].Id, Is.EqualTo(RID));
					Assert.That(records[0].Value, Is.EqualTo(NullableEnum01.Value1));
					Assert.That(rawRecords[0].Int32, Is.EqualTo(11));

					Assert.That(records[1].Id, Is.EqualTo(RID + 1));
					Assert.That(rawRecords[1].Id, Is.EqualTo(RID + 1));
					Assert.That(records[1].Value, Is.EqualTo(NullableEnum01.Value2));
					Assert.That(rawRecords[1].Int32, Is.EqualTo(22));

					Assert.That(records[2].Id, Is.EqualTo(RID + 2));
					Assert.That(rawRecords[2].Id, Is.EqualTo(RID + 2));
					// for nullable enum on read null is preferred before mapped value
					Assert.That(records[2].Value, Is.Null);
					Assert.That(rawRecords[2].Int32, Is.Null);

					Assert.That(records[3].Id, Is.EqualTo(RID + 3));
					Assert.That(rawRecords[3].Id, Is.EqualTo(RID + 3));
					Assert.That(records[3].Value, Is.Null);
					Assert.That(rawRecords[3].Int32, Is.Null);
				}
			}
		}

		[Test]
		public void NullableEnumWithNullValue03([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 3))
			{
				db.Insert(new NullableTestTable03()
				{
					Id = RID,
					Value = NullableEnum02.Value1
				});

				db.Insert(new NullableTestTable03()
				{
					Id = RID + 1,
					Value = NullableEnum02.Value2
				});

				db.Insert(new NullableTestTable03()
				{
					Id = RID + 2,
					Value = NullableEnum02.Value3
				});

				var records = db.GetTable<NullableTestTable03>().Where(r => r.Id >= RID && r.Id <= RID + 2).OrderBy(r => r.Id).ToArray();
				var rawRecords = db.GetTable<RawTable2>().Where(r => r.Id >= RID && r.Id <= RID + 2).OrderBy(r => r.Id).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(records, Has.Length.EqualTo(3));
					Assert.That(rawRecords, Has.Length.EqualTo(3));
					Assert.That(records[0].Id, Is.EqualTo(RID));
					Assert.That(rawRecords[0].Id, Is.EqualTo(RID));
					Assert.That(records[0].Value, Is.EqualTo(NullableEnum02.Value1));
					Assert.That(rawRecords[0].String, Is.EqualTo("11"));

					Assert.That(records[1].Id, Is.EqualTo(RID + 1));
					Assert.That(rawRecords[1].Id, Is.EqualTo(RID + 1));
					Assert.That(records[1].Value, Is.EqualTo(NullableEnum02.Value2));
					Assert.That(rawRecords[1].String, Is.EqualTo("22"));

					Assert.That(records[2].Id, Is.EqualTo(RID + 2));
					Assert.That(rawRecords[2].Id, Is.EqualTo(RID + 2));
					// for non-nullable enum on read null value mapped
					Assert.That(records[2].Value, Is.EqualTo(NullableEnum02.Value3));
					Assert.That(rawRecords[2].String, Is.Null);
				}
			}
		}

		[Test]
		public void NullableEnumWithNullValue04([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 4))
			{
				db.Insert(new NullableTestTable04()
				{
					Id = RID,
					Value = NullableEnum02.Value1
				});

				db.Insert(new NullableTestTable04()
				{
					Id = RID + 1,
					Value = NullableEnum02.Value2
				});

				db.Insert(new NullableTestTable04()
				{
					Id = RID + 2,
					Value = NullableEnum02.Value3
				});

				db.Insert(new NullableTestTable04()
				{
					Id = RID + 3
				});

				var records = db.GetTable<NullableTestTable04>().Where(r => r.Id >= RID && r.Id <= RID + 3).OrderBy(r => r.Id).ToArray();
				var rawRecords = db.GetTable<RawTable2>().Where(r => r.Id >= RID && r.Id <= RID + 3).OrderBy(r => r.Id).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(records, Has.Length.EqualTo(4));
					Assert.That(rawRecords, Has.Length.EqualTo(4));
					Assert.That(records[0].Id, Is.EqualTo(RID));
					Assert.That(rawRecords[0].Id, Is.EqualTo(RID));
					Assert.That(records[0].Value, Is.EqualTo(NullableEnum02.Value1));
					Assert.That(rawRecords[0].String, Is.EqualTo("11"));

					Assert.That(records[1].Id, Is.EqualTo(RID + 1));
					Assert.That(rawRecords[1].Id, Is.EqualTo(RID + 1));
					Assert.That(records[1].Value, Is.EqualTo(NullableEnum02.Value2));
					Assert.That(rawRecords[1].String, Is.EqualTo("22"));

					Assert.That(records[2].Id, Is.EqualTo(RID + 2));
					Assert.That(rawRecords[2].Id, Is.EqualTo(RID + 2));
					// for nullable enum on read null is preferred before mapped value
					Assert.That(records[2].Value, Is.Null);
					Assert.That(rawRecords[2].String, Is.Null);

					Assert.That(records[3].Id, Is.EqualTo(RID + 3));
					Assert.That(rawRecords[3].Id, Is.EqualTo(RID + 3));
					Assert.That(records[3].Value, Is.Null);
					Assert.That(rawRecords[3].Int32, Is.Null);
				}
			}
		}

		[Test]
		public void NullableEnumWithNullValue05([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 3))
			{
				db.Insert(new NullableTestTable05()
				{
					Id = RID,
					Value = NullableEnum03.Value1
				});

				db.Insert(new NullableTestTable05()
				{
					Id = RID + 1,
					Value = NullableEnum03.Value2
				});

				db.Insert(new NullableTestTable05()
				{
					Id = RID + 2,
					Value = NullableEnum03.Value3
				});

				var records = db.GetTable<NullableTestTable05>().Where(r => r.Id >= RID && r.Id <= RID + 2).OrderBy(r => r.Id).ToArray();
				var rawRecords = db.GetTable<RawTable2>().Where(r => r.Id >= RID && r.Id <= RID + 2).OrderBy(r => r.Id).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(records, Has.Length.EqualTo(3));
					Assert.That(rawRecords, Has.Length.EqualTo(3));
					Assert.That(records[0].Id, Is.EqualTo(RID));
					Assert.That(rawRecords[0].Id, Is.EqualTo(RID));
					Assert.That(records[0].Value, Is.EqualTo(NullableEnum03.Value1));
					Assert.That(rawRecords[0].Int32, Is.EqualTo(11));

					Assert.That(records[1].Id, Is.EqualTo(RID + 1));
					Assert.That(rawRecords[1].Id, Is.EqualTo(RID + 1));
					Assert.That(records[1].Value, Is.EqualTo(NullableEnum03.Value2));
					Assert.That(rawRecords[1].Int32, Is.Zero);

					Assert.That(records[2].Id, Is.EqualTo(RID + 2));
					Assert.That(rawRecords[2].Id, Is.EqualTo(RID + 2));
					// for non-nullable enum on read null value mapped
					Assert.That(records[2].Value, Is.EqualTo(NullableEnum03.Value3));
					Assert.That(rawRecords[2].Int32, Is.Null);
				}
			}
		}

		[Test]
		public void NullableEnumWithNullValue06([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new Cleaner(db, 4))
			{
				db.Insert(new NullableTestTable06()
				{
					Id = RID,
					Value = NullableEnum03.Value1
				});

				db.Insert(new NullableTestTable06()
				{
					Id = RID + 1,
					Value = NullableEnum03.Value2
				});

				db.Insert(new NullableTestTable06()
				{
					Id = RID + 2,
					Value = NullableEnum03.Value3
				});

				db.Insert(new NullableTestTable06()
				{
					Id = RID + 3
				});

				var records = db.GetTable<NullableTestTable06>().Where(r => r.Id >= RID && r.Id <= RID + 3).OrderBy(r => r.Id).ToArray();
				var rawRecords = db.GetTable<RawTable2>().Where(r => r.Id >= RID && r.Id <= RID + 3).OrderBy(r => r.Id).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(records, Has.Length.EqualTo(4));
					Assert.That(rawRecords, Has.Length.EqualTo(4));
					Assert.That(records[0].Id, Is.EqualTo(RID));
					Assert.That(rawRecords[0].Id, Is.EqualTo(RID));
					Assert.That(records[0].Value, Is.EqualTo(NullableEnum03.Value1));
					Assert.That(rawRecords[0].Int32, Is.EqualTo(11));

					Assert.That(records[1].Id, Is.EqualTo(RID + 1));
					Assert.That(rawRecords[1].Id, Is.EqualTo(RID + 1));
					Assert.That(records[1].Value, Is.EqualTo(NullableEnum03.Value2));
					Assert.That(rawRecords[1].Int32, Is.Zero);

					Assert.That(records[2].Id, Is.EqualTo(RID + 2));
					Assert.That(rawRecords[2].Id, Is.EqualTo(RID + 2));
					// for nullable enum on read null is preferred before mapped value
					Assert.That(records[2].Value, Is.Null);
					Assert.That(rawRecords[2].Int32, Is.Null);

					Assert.That(records[3].Id, Is.EqualTo(RID + 3));
					Assert.That(rawRecords[3].Id, Is.EqualTo(RID + 3));
					Assert.That(records[3].Value, Is.Null);
					Assert.That(rawRecords[3].Int32, Is.Null);
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/363")]
		public void EnumMappingWriteUndefinedValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using (new Cleaner(db))
			{
				db.GetTable<UndefinedValueTest>().Insert(() => new UndefinedValueTest
				{
					Id = RID,
					TestField = (UndefinedEnum)5
				});

				var result = db.GetTable<RawTable>()
						.Select(r => new { r.Id, r.TestField })
						.Where(r => r.Id == RID)
						.ToList();

				Assert.That(result, Has.Count.EqualTo(1));
				Assert.That(result[0].TestField, Is.EqualTo(5));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/363")]
		public void EnumMappingReadUndefinedValue([DataSources] string context)
		{
			GetProviderName(context, out var isLinqService);

			using var db = GetDataContext(context, suppressSequentialAccess: true);
			using (new Cleaner(db))
			{
				db.GetTable<RawTable>().Insert(() => new RawTable
				{
					Id = RID,
					TestField = 5
				});

				Assert.That(() =>
					db.GetTable<UndefinedValueTest>()
						.Select(r => new { r.Id, r.TestField })
						.Where(r => r.Id == RID)
						.ToList(),
					Throws.TypeOf<LinqToDBConvertException>());
			}
		}

		[Table]
		public class EnumConverterTable
		{
			[PrimaryKey]
			public int Id { get; set; }
			[Column]
			public string? SomeText { get; set; }
		}

		public enum EnumConverterValue
		{
			Value1, Value2
		}

		[Sql.Expression("{0} = {1}", InlineParameters = true, ServerSideOnly = true, IsPredicate = true)]
		private static bool SomeComparison(string? column, EnumConverterValue value) => throw new ServerSideOnlyException(nameof(SomeComparison));

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1622")]
		public void ValueToSqlConverterForEnumInSqlExpression([DataSources] string context)
		{
			var ms = new MappingSchema();
				ms.SetValueToSqlConverter(typeof(EnumConverterValue),
					(sb, dt, v) =>
					{
						sb.Append('\'').Append(((EnumConverterValue)v).ToString()).Append("_suffix'");
					});

			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable<EnumConverterTable>();
			var item = new EnumConverterTable() { Id = 1, SomeText = "Value1_suffix" };
			db.Insert(item);

			var res = table.Where(e => SomeComparison(e.SomeText, EnumConverterValue.Value1)).Single();
			var res2 = table.Where(e => e.Id == 1).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(item.Id, Is.EqualTo(res.Id));
				Assert.That(item.SomeText, Is.EqualTo(res.SomeText));
				Assert.That(item.Id, Is.EqualTo(res2.Id));
				Assert.That(item.SomeText, Is.EqualTo(res2.SomeText));
			}
		}

		public enum CharEnum
		{
			[MapValue('A')]
			A = 6,
			[MapValue('B')]
			B = 5,
			[MapValue('C')]
			C = 4
		}

		public enum CharEnumS : ushort
		{
			[MapValue('A')]
			A = 6,
			[MapValue('B')]
			B = 5,
			[MapValue('C')]
			C = 4
		}

		public enum CharEnumL : ulong
		{
			[MapValue('A')]
			A = 0xFFFFFFFFFFFFFFFF,
			[MapValue('B')]
			B = 0xFFFFFFFFFFFFFFFE,
			[MapValue('C')]
			C = 0xFFFFFFFFFFFFFFFD
		}

		[Table]
		public class EnumCardinality
		{
			[Column]
			public int Id { get; set; }

			[Column] public CharEnum   Property1 { get; set; }
			[Column] public CharEnum?  Property2 { get; set; }
			[Column] public CharEnumS  Property3 { get; set; }
			[Column] public CharEnumS? Property4 { get; set; }
			[Column] public CharEnumL  Property5 { get; set; }
			[Column] public CharEnumL? Property6 { get; set; }

			public static EnumCardinality[] Seed { get; }
				= new[]
				{
					new EnumCardinality() { Id = 1, Property1 = CharEnum.A, Property2 = CharEnum.A, Property3 = CharEnumS.A, Property4 = CharEnumS.A, Property5 = CharEnumL.A, Property6 = CharEnumL.A },
					new EnumCardinality() { Id = 2, Property1 = CharEnum.B, Property2 = CharEnum.B, Property3 = CharEnumS.B, Property4 = CharEnumS.B, Property5 = CharEnumL.B, Property6 = CharEnumL.B },
					new EnumCardinality() { Id = 3, Property1 = CharEnum.C, Property2 = CharEnum.C, Property3 = CharEnumS.C, Property4 = CharEnumS.C, Property5 = CharEnumL.C, Property6 = CharEnumL.C },
				};
		}

		[Test]
		public void TestCardinalityOperators_Less([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property1 < CharEnum.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property1, Is.EqualTo(CharEnum.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_LessOrEqual([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property1 <= CharEnum.A).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property1, Is.EqualTo(CharEnum.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_Greater([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property1 > CharEnum.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property1, Is.EqualTo(CharEnum.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_GreaterOrEqual([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property1 >= CharEnum.C).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property1, Is.EqualTo(CharEnum.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_Less_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property2 < CharEnum.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property2, Is.EqualTo(CharEnum.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_LessOrEqual_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property2 <= CharEnum.A).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property2, Is.EqualTo(CharEnum.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_Greater_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property2 > CharEnum.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property2, Is.EqualTo(CharEnum.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_GreaterOrEqual_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property2 >= CharEnum.C).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property2, Is.EqualTo(CharEnum.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_Less_Short([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property3 < CharEnumS.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property3, Is.EqualTo(CharEnumS.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_LessOrEqual_Short([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property3 <= CharEnumS.A).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property3, Is.EqualTo(CharEnumS.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_Greater_Short([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property3 > CharEnumS.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property3, Is.EqualTo(CharEnumS.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_GreaterOrEqual_Short([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property3 >= CharEnumS.C).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property3, Is.EqualTo(CharEnumS.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_Less_Short_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property4 < CharEnumS.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property4, Is.EqualTo(CharEnumS.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_LessOrEqual_Short_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property4 <= CharEnumS.A).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property4, Is.EqualTo(CharEnumS.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_Greater_Short_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property4 > CharEnumS.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property4, Is.EqualTo(CharEnumS.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_GreaterOrEqual_Short_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property4 >= CharEnumS.C).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property4, Is.EqualTo(CharEnumS.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_Less_Long([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property5 < CharEnumL.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property5, Is.EqualTo(CharEnumL.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_LessOrEqual_Long([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property5 <= CharEnumL.A).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property5, Is.EqualTo(CharEnumL.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_Greater_Long([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property5 > CharEnumL.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property5, Is.EqualTo(CharEnumL.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_GreaterOrEqual_Long([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property5 >= CharEnumL.C).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property5, Is.EqualTo(CharEnumL.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_Less_Long_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property6 < CharEnumL.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property6, Is.EqualTo(CharEnumL.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_LessOrEqual_Long_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property6 <= CharEnumL.A).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(1));
				Assert.That(res.Property6, Is.EqualTo(CharEnumL.A));
			}
		}

		[Test]
		public void TestCardinalityOperators_Greater_Long_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property6 > CharEnumL.B).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property6, Is.EqualTo(CharEnumL.C));
			}
		}

		[Test]
		public void TestCardinalityOperators_GreaterOrEqual_Long_Nullable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(EnumCardinality.Seed);
			var res = table.Where(_ => _.Property6 >= CharEnumL.C).Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res.Id, Is.EqualTo(3));
				Assert.That(res.Property6, Is.EqualTo(CharEnumL.C));
			}
		}

		enum EnumChar
		{
			[MapValue("A")] Value1 = 1,
			[MapValue("B")] Value2 = 2,
		}

		[Table]
		class EnumCharTable
		{
			[Column(DbType="char(1)", DataType=DataType.Char, Length=1), Nullable] 
			public EnumChar? EnumValue { get; set; }

			[Column]
			public int? IntValue { get; set; }

			[Column]
			public double? DoubleValue { get; set; }
		}

		[Test]
		public void TestEqualityFromObject([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db  = GetDataContext(context);
			
			EnumCharTable[] items =
			[
				new () { EnumValue = EnumChar.Value1, IntValue = 1, DoubleValue    = 1.0 },
				new () { EnumValue = null, IntValue            = null, DoubleValue = null },
			];

			using var tmp = db.CreateLocalTable(items);

			object? charValue      = "A";
			object? intValue       = 1;
			object? stringIntValue = "1";
			object? doubleValue    = 1.0;

			CheckCount();

			charValue      = null;
			intValue       = null;
			stringIntValue = null;
			doubleValue    = null;

			CheckCount();

			void CheckCount()
			{
				var count = tmp.Count(t =>
					t.EnumValue.Equals(charValue)
					&& t.EnumValue.Equals(intValue)
					&& t.IntValue.Equals(stringIntValue)
					&& t.DoubleValue.Equals(doubleValue)
				);

				Assert.That(count, Is.EqualTo(1));

				count = db.GetTable<EnumCharTable>().Count(t =>
					charValue!.Equals(t.EnumValue)
					&& intValue!.Equals(t.EnumValue)
					&& stringIntValue!.Equals(t.IntValue)
					&& doubleValue!.Equals(t.DoubleValue)
				);

				Assert.That(count, Is.EqualTo(1));
			}
		}

		sealed class EnumMethodArgumentModel
		{
			public enum TestStatus
			{
				Outstanding = 0,
				Completed   = 1,
			}

			[Table]
			public sealed class Test
			{
				[Column] public TestStatus Status { get; set; }

				public static readonly Test[] Data =
				[
					new () { Status = TestStatus.Outstanding }
				];
			}

			public static class Ext
			{
				public static string GetStrValue(Enum e)
				{
					return e.ToString();
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5012")]
		public void EnumConditionalArgumentToMethod([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db  = GetDataContext(context);
			using var tb  = db.CreateLocalTable(EnumMethodArgumentModel.Test.Data);

			_ = tb
				.Select(i => new
				{
					Status = EnumMethodArgumentModel.Ext.GetStrValue(i.Status == EnumMethodArgumentModel.TestStatus.Completed
					? EnumMethodArgumentModel.TestStatus.Completed
					: EnumMethodArgumentModel.TestStatus.Outstanding)
				})
				.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5012")]
		public void EnumConditionalCastArgumentToMethod([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db  = GetDataContext(context);
			using var tb  = db.CreateLocalTable(EnumMethodArgumentModel.Test.Data);

			_ = tb
				.Select(i => new
				{
					Status = EnumMethodArgumentModel.Ext.GetStrValue((EnumMethodArgumentModel.TestStatus)(i.Status == EnumMethodArgumentModel.TestStatus.Completed
					? EnumMethodArgumentModel.TestStatus.Completed
					: EnumMethodArgumentModel.TestStatus.Outstanding))
				})
				.ToList();
		}

		[Test]
		public void EnumConditionalEqualInlinedParameter([DataSources] string context, [Values] bool female)
		{
			using var db = GetDataContext(context);

			// Inlined, the parameter is evaluated beside the mapped literals 'F' and 'M'.
			db.InlineParameters = true;

			var gender = female ? Gender.Female : Gender.Male;

			var query = db.Person
				.Where(p => (p.ID > 2 ? Gender.Female : Gender.Male) == gender);

			AssertQuery(query);
		}

		[Test]
		public void EnumConditionalNotEqualInlinedParameter([DataSources] string context, [Values] bool female)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var gender = female ? Gender.Female : Gender.Male;

			var query = db.Person
				.Where(p => (p.ID > 2 ? Gender.Female : Gender.Male) != gender);

			AssertQuery(query);
		}

		[Test]
		public void EnumCaseEqualInlinedParameter([DataSources] string context, [Values] Gender gender)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			// Other matches a WHEN, Female the ELSE, Unknown nothing.
			var query = db.Person
				.Where(p => (p.ID > 3 ? Gender.Male : p.ID > 2 ? Gender.Other : Gender.Female) == gender);

			AssertQuery(query);
		}

		[Test]
		public void EnumCaseOverNullableConditionEqualInlinedParameter([DataSources] string context, [Values] Gender gender)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			// Value1 is NULL for two parents: no WHEN matches them, so they take the ELSE.
			var query = db.Parent
				.Where(p => (p.Value1 > 4 ? Gender.Male : p.Value1 > 2 ? Gender.Other : Gender.Female) == gender);

			AssertQuery(query);
		}

		[Test]
		public void EnumCaseOverNullableConditionInsideNot([DataSources] string context, [Values] Gender gender)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var query = db.Parent
				.Where(p => !((p.Value1 > 4 ? Gender.Male : p.Value1 > 2 ? Gender.Other : Gender.Female) == gender && p.ParentID > 0));

			AssertQuery(query);
		}

		[Test]
		public void EnumCaseWithNullResultNotEqualInlinedParameter([DataSources] string context, [Values] Gender gender)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var query = db.Parent
				.Where(p => (p.ParentID > 4 ? Gender.Male : p.ParentID > 2 ? Gender.Other : (Gender?)null) != gender);

			AssertQuery(query);
		}

		[Test]
		public void EnumCaseWithNullResultNotEqualInsideNot([DataSources] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			db.InlineParameters = true;

			var gender = Gender.Other;

			// NULL <> 'O' is true in C# and UNKNOWN in SQL: NOT gives no rows for the NULL result in either.
			var query = db.Parent
				.Where(p => !((p.ParentID > 4 ? (Gender?)null : p.ParentID > 2 ? Gender.Other : Gender.Male) != gender && p.ParentID > 0));

			AssertQuery(query);
		}

		[Test]
		public void EnumCaseConditionUsedByTwoBranches([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var gender = Gender.Other;

			// The first condition is negated for both the NULL result and the ELSE.
			var query = db.Parent
				.Where(p => (!(p.Value1 > 2) ? Gender.Other : p.Value1 != null ? (Gender?)null : Gender.Male) != gender);

			AssertQuery(query);
		}

		// SQLite only: providers without a boolean type write the comparison as CASE WHEN ... THEN 1 ELSE 0 END, which loses UNKNOWN.
		[Test]
		public void EnumComparisonWithNullResultAsConditionalResult(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			db.InlineParameters = true;

			var gender = Gender.Female;

			// NULL = 'F' is UNKNOWN for parents 5 and 7, and so is its comparison with false.
			var ids = db.Parent
				.Where(p => p.ParentID <= 7 && (p.ParentID > 4 ? (p.ParentID % 2 == 0 ? Gender.Female : (Gender?)null) == gender : false) == false)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToArray();

			ids.ShouldBe([1, 2, 3, 4]);
		}

		[Table]
		sealed class NullableGenderRow
		{
			[Column] public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 1)]
			public Gender? Gender { get; set; }
		}

		// SQLite only: providers without a boolean type write the comparison as CASE WHEN ... THEN 1 ELSE 0 END, which loses UNKNOWN.
		[Test]
		public void NullableEnumColumnComparisonAsConditionalResult(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(
			[
				new NullableGenderRow { Id = 1, Gender = Gender.Male },
				new NullableGenderRow { Id = 2, Gender = Gender.Female },
				new NullableGenderRow { Id = 3 },
			]);

			var gender = Gender.Female;

			// NULL = 'F' is UNKNOWN for row 3, and both forms keep it.
			tb
				.Where(r => !(r.Id > 0 ? r.Gender == gender : false))
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			tb
				.Where(r => (r.Id > 0 ? r.Gender == gender : false) == false)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			tb
				.Where(r => !(r.Id > 0 ? r.Gender == Gender.Female : false))
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		// The SQL shape doesn't depend on the provider, so SQLite stands for all.
		[Test]
		public void EnumCaseFoldsInlinedParameter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var gender = Gender.Other;

			var equal = db.Person
				.Where(p => (p.ID > 3 ? Gender.Male : p.ID > 2 ? Gender.Other : Gender.Female) == gender);

			AssertQuery(equal);

			var equalSql = equal.ToSqlQuery().Sql;
			equalSql.ShouldNotContain("CASE");

			var notEqual = db.Person
				.Where(p => (p.ID > 3 ? Gender.Male : p.ID > 2 ? Gender.Other : Gender.Female) != gender);

			AssertQuery(notEqual);

			var notEqualSql = notEqual.ToSqlQuery().Sql;
			notEqualSql.ShouldNotContain("CASE");
		}

		enum MixedCaseMappedEnum
		{
			[MapValue("a")] A,
			[MapValue("B")] B,
			[MapValue("c")] C,
		}

		// SQLite compares strings by code point: 'B' is less than 'a'. A client comparison orders them the other way.
		[Test]
		public void StringMappedEnumOrderingIsLeftToDatabase([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var value = MixedCaseMappedEnum.B;

			var conditional = db.Parent
				.Where(p => (p.ParentID > 3 ? MixedCaseMappedEnum.A : MixedCaseMappedEnum.C) < value)
				.Select(p => p.ParentID)
				.ToArray();

			conditional.ShouldBeEmpty();

			var multiBranch = db.Parent
				.Where(p => (p.ParentID > 3 ? MixedCaseMappedEnum.A : p.ParentID > 1 ? MixedCaseMappedEnum.B : MixedCaseMappedEnum.C) < value)
				.Select(p => p.ParentID)
				.ToArray();

			multiBranch.ShouldBeEmpty();

			var constants = db.Parent
				.Where(p => Sql.AsSql(MixedCaseMappedEnum.A) < value)
				.Select(p => p.ParentID)
				.ToArray();

			constants.ShouldBeEmpty();
		}

		[Test]
		public void EnumLiteralIsDistinctFromParameter([DataSources] string context, [Values] bool inline, [Values(Gender.Male, Gender.Female)] Gender gender)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = inline;

			var query = db.Person
				.Where(p => Sql.AsSql(Gender.Female).IsDistinctFrom(gender));

			AssertQuery(query);
		}

		[Test]
		public void EnumConditionalOverColumnEqualInlinedParameter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.InlineParameters = true;

			var gender = Gender.Female;

			// Only one result is a constant; direct access has to fold 'F' = 'F' as the remote server does.
			var query = db.Person
				.Where(p => (p.ID > 2 ? Gender.Female : p.Gender) == gender);

			AssertQuery(query);
		}

		[Test]
		public void EnumConditionalWithValueToSqlConverterEqualParameter([DataSources] string context, [Values] bool inline)
		{
			var ms = new MappingSchema();

			// Keeps Gender literals as enum values instead of mapping them to 'M' / 'F'.
			ms.SetValueToSqlConverter(typeof(Gender), (sb, dt, v) => sb
				.Append('\'')
				.Append((Gender)v switch { Gender.Male => "M", Gender.Female => "F", Gender.Unknown => "U", _ => "O" })
				.Append('\''));

			using var db = GetDataContext(context, ms);

			db.InlineParameters = inline;

			var gender = Gender.Female;

			var query = db.Person
				.Where(p => (p.ID > 2 ? Gender.Female : Gender.Male) == gender);

			AssertQuery(query);
		}

		enum ByteMappedToStringEnum : byte
		{
			[MapValue("A")] A = 1,
			[MapValue("B")] B = 2,
		}

		[Table]
		sealed class StringMappedEnumRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public ByteMappedToStringEnum M { get; set; }
		}

		[ActiveIssue(6544, Configurations = [TestProvName.AllSQLite, TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllSapHana], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was",
			Details = "The (Enum)int value is sent as an integer, so the varchar column never matches; measured on SQLite, Access ACE OleDb, DB2, Firebird 5, MySqlConnector 8.0, and on CI: SAP HANA Native/ODBC.")]
		[ActiveIssue(6544, Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "A character to numeric conversion process failed",
			Details = "Integer parameter compared with the varchar column; measured on CI: Informix.DB2.")]
		[ActiveIssue(6544, Configuration = ProviderName.ClickHouseMySql, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "There is no supertype for types String, UInt8",
			Details = "Integer parameter compared with the String column; measured on CI: ClickHouse.MySql.")]
		[ActiveIssue(6544, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "ClickHouse.Driver.ClickHouseServerException", ErrorMessage = "There is no supertype for types String, UInt8",
			Details = "Integer parameter compared with the String column.")]
		[ActiveIssue(6544, Configuration = ProviderName.ClickHouseOctonica, ErrorTypeName = "Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ErrorMessage = "There is no supertype for types String, UInt8",
			Details = "Integer parameter compared with the String column.")]
		[ActiveIssue(6544, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException", ErrorMessage = "Could not convert string 'A' to INT32",
			Details = "Integer parameter compared with the varchar column.")]
		[ActiveIssue(6544, Configuration = TestProvName.AllOracleManaged, ErrorTypeName = "Oracle.ManagedDataAccess.Client.OracleException", ErrorMessage = "ORA-01722",
			Details = "Integer parameter compared with the varchar column; measured on Oracle 11 managed.")]
		[ActiveIssue(6544, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "operator does not exist: character varying = integer",
			Details = "Integer parameter compared with the varchar column; measured on PostgreSQL 18.")]
		[ActiveIssue(6544, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "Data conversion failed",
			Details = "Integer parameter compared with the varchar column.")]
		[ActiveIssue(6544, Configuration = TestProvName.AllSqlServerSystem, ErrorTypeName = "System.Data.SqlClient.SqlException", ErrorMessage = "Conversion failed when converting the varchar value 'A' to data type int",
			Details = "Integer parameter compared with the varchar column; measured on SQL Server 2022.")]
		[ActiveIssue(6544, Configuration = TestProvName.AllSqlServerMS, ErrorTypeName = "Microsoft.Data.SqlClient.SqlException", ErrorMessage = "Conversion failed when converting the varchar value 'A' to data type int",
			Details = "Integer parameter compared with the varchar column; same server error as the measured System.Data.SqlClient run on SQL Server 2022.")]
		[ActiveIssue(6544, Configuration = ProviderName.SybaseManaged, ErrorTypeName = "AdoNetCore.AseClient.AseException", ErrorMessage = "Implicit conversion from datatype 'VARCHAR' to 'INT' is not allowed",
			Details = "Integer parameter compared with the varchar column.")]
		[ActiveIssue(6544, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Uncompatible types in compare: Utf8 '==' Int32",
			Details = "Integer parameter compared with the Utf8 column.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6544")]
		public void CompareStringMappedEnumColumnWithCastIntVariable([DataSources] string context)
		{
			StringMappedEnumRow[] data =
			[
				new () { Id = 1, M = ByteMappedToStringEnum.A },
				new () { Id = 2, M = ByteMappedToStringEnum.B },
			];

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(data);

			var i = 2;

			var count = tb.Count(x => x.M == (ByteMappedToStringEnum)i);

			count.ShouldBe(1);
		}

		enum ItemTypeEnum
		{
			[MapValue("type1")]
			Type1,
			[MapValue("type2")]
			Type2,
			[MapValue("type3")]
			Type3,
		}

		sealed class Item
		{
			[PrimaryKey]
			public ItemTypeEnum Type { get; set; }
			public int? OwnerId { get; set; }

			[Association(ThisKey = nameof(OwnerId), OtherKey = nameof(Owner.Id), CanBeNull = true)]
			public Owner Owner => throw new InvalidOperationException();
		}

		sealed class Owner
		{
			[PrimaryKey]
			public int Id { get; set; }
			public string? Name { get; set; }
		}

		enum ApiGender
		{
			Male,
			Female,
			Unknown,
			Other,
		}

		static MappingSchema CreateApiGenderSchema()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiGender), typeof(Gender));

			return ms;
		}

		static MappingSchema CreateApiGenderObjectParameterSchema()
		{
			var ms = CreateApiGenderSchema();

			ms.SetConverter<object?, DataParameter>(value => new DataParameter(null, value is Enum e ? ms.EnumToValue(e) : value, DataType.Undefined));

			return ms;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastSelect([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => p.Gender == ApiGender.Female);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastEqualParameter([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => p.Gender == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastNullableEqualParameter([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			ApiGender? gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender?)p.Gender })
				.Where(p => p.Gender == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastEqualsObject([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => p.Gender.Equals(gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastNotEqualsObject([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => !p.Gender.Equals(gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.OrderBy(p => p.Gender)
				.ThenBy(p => p.ID);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastGroupBy([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.GroupBy(p => p.Gender)
				.Select(g => new { g.Key, Count = g.Count() });

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { Gender = (ApiGender)p.Gender })
				.Distinct();

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastConcat([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Concat(db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender }));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastUnionEagerLoad([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var result = db.Person
				.OrderBy(p => p.ID)
				.Select(p => new
				{
					p.ID,
					First = db.Person
						.Where(o => o.ID == p.ID)
						.Select(o => new { Gender = (ApiGender)o.Gender })
						.ToList(),
					Second = db.Person
						.Where(o => o.ID == p.ID)
						.Select(o => new { o.ID, Gender = (ApiGender)o.Gender })
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var expected = Person
				.OrderBy(p => p.ID)
				.Select(p => (ApiGender)p.Gender)
				.ToArray();

			result
				.Select(r => r.First.Single().Gender)
				.ToArray()
				.ShouldBe(expected);

			result
				.Select(r => r.Second.Single().Gender)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastEqualsObjectWithObjectConverter([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderObjectParameterSchema());

			object gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => p.Gender.Equals(gender));

			AssertQuery(query);
		}

		enum UnmappedEnum
		{
			Value1 = 1,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsObjectOfUnmappedEnumThrows([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object value = UnmappedEnum.Value1;

			var query = db.Person
				.Where(p => p.Gender.Equals(value));

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsObjectOfRegisteredEnumOnColumnThrows([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object value = ApiGender.Female;

			// Gender.Equals(ApiGender) is false in C#: the receiver is the column enum, not the registered cast.
			var query = db.Person
				.Where(p => p.Gender.Equals(value));

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsObjectOfRegisteredEnumMirroredThrows([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object value = ApiGender.Female;

			var query = db.Person
				.Where(p => value.Equals(p.Gender));

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>());
		}

		public enum ObjectListShape
		{
			Array,
			List,
			InlineLiteral,
			InlineValue,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ContainsObjectOfRegisteredEnumOnColumnThrows([DataSources] string context, [Values] ObjectListShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api   = ApiGender.Female;
			var array = new object[] { ApiGender.Female };
			var items = new List<object> { ApiGender.Female };

			// EqualityComparer<object>.Default: Gender.Equals(ApiGender) is false for every row.
			var query = shape switch
			{
				ObjectListShape.Array         => db.Person.Where(p => array.Contains((object)p.Gender)),
				ObjectListShape.List          => db.Person.Where(p => items.Contains(p.Gender)),
				ObjectListShape.InlineLiteral => db.Person.Where(p => new object[] { ApiGender.Female }.Contains((object)p.Gender)),
				_                             => db.Person.Where(p => new object[] { api }.Contains((object)p.Gender)),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.Contains("to type 'Tests.Model.Gender'"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ContainsObjectOfRegisteredEnumOnProjectedCast([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api = ApiGender.Female;

			// The searched value is an ApiGender here, so an ApiGender item matches.
			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => new object[] { api }.Contains((object)p.Gender));

			AssertQuery(query);
		}

		public enum RegisteredEqualsShape
		{
			DirectBoxed,
			DirectBoxedMirrored,
			NullableNull,
			NotEqualsNull,
			NullLiteral,
			ProjectedOwnConverter,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsObjectMatchesAsCSharp([DataSources] string context, [Values] RegisteredEqualsShape shape)
		{
			var ms = CreateApiGenderSchema();

			// ApiGender's own parameter converter writes the value; the Equals value still compares as an ApiGender.
			if (shape == RegisteredEqualsShape.ProjectedOwnConverter)
				ms.SetConverter<ApiGender, DataParameter>(value => new DataParameter(null, value == ApiGender.Female ? "F" : "M", DataType.VarChar));

			using var db = GetDataContext(context, ms);

			object  boxed   = ApiGender.Female;
			object? nothing = null;

			var query = shape switch
			{
				RegisteredEqualsShape.DirectBoxed         => db.Person.Where(p => ((ApiGender)p.Gender).Equals(boxed)),
				RegisteredEqualsShape.DirectBoxedMirrored => db.Person.Where(p => boxed.Equals((ApiGender)p.Gender)),
				RegisteredEqualsShape.NullableNull        => db.Person.Where(p => ((ApiGender?)p.Gender).Equals(nothing)),
				RegisteredEqualsShape.NotEqualsNull       => db.Person.Where(p => !((ApiGender)p.Gender).Equals(nothing)),
				RegisteredEqualsShape.NullLiteral         => db.Person.Where(p => ((ApiGender)p.Gender).Equals(null)),
				_                                         => db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Where(p => p.Gender.Equals(boxed))
					.Select(p => new Person { ID = p.ID }),
			};

			AssertQuery(query.Select(p => p.ID));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsObjectOfOtherTypeThrows([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object one = 1;

			// ApiGender.Equals((object)1) is false in C#: a value that is not an ApiGender is refused rather than converted.
			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => p.Gender.Equals(one));

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.Contains("Cannot convert value '1: System.Int32' to type 'Tests.Linq.EnumMappingTests+ApiGender'"));
		}

		public enum OtherTypeShape
		{
			StringLiteral,
			StringLiteralAsObject,
			IntLiteral,
			StringValue,
			IntValue,
			StringMirrored,
			IntMirrored,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsTypedValueOfOtherTypeThrows([DataSources] string context, [Values] OtherTypeShape shape, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var str = "F";
			var num = 1;

			var direct = db.Person;
			var cast   = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// ApiGender.Equals(object) is false in C# for a string or a number, whatever static type the value has.
			var query = (shape, projected) switch
			{
				(OtherTypeShape.StringLiteral,         false) => direct
					.Where(p => ((ApiGender)p.Gender).Equals("F"))
					.Select(p => p.ID),
				(OtherTypeShape.StringLiteralAsObject, false) => direct
					.Where(p => ((ApiGender)p.Gender).Equals((object)"F"))
					.Select(p => p.ID),
				(OtherTypeShape.IntLiteral,            false) => direct
					.Where(p => ((ApiGender)p.Gender).Equals(1))
					.Select(p => p.ID),
				(OtherTypeShape.StringValue,           false) => direct
					.Where(p => ((ApiGender)p.Gender).Equals(str))
					.Select(p => p.ID),
				(OtherTypeShape.IntValue,              false) => direct
					.Where(p => ((ApiGender)p.Gender).Equals(num))
					.Select(p => p.ID),
				(OtherTypeShape.StringMirrored,        false) => direct
					.Where(p => str.Equals((object)(ApiGender)p.Gender))
					.Select(p => p.ID),
				(OtherTypeShape.IntMirrored,           false) => direct
					.Where(p => num.Equals((object)(ApiGender)p.Gender))
					.Select(p => p.ID),
				(OtherTypeShape.StringLiteral,         true)  => cast
					.Where(p => p.Gender.Equals("F"))
					.Select(p => p.ID),
				(OtherTypeShape.StringLiteralAsObject, true)  => cast
					.Where(p => p.Gender.Equals((object)"F"))
					.Select(p => p.ID),
				(OtherTypeShape.IntLiteral,            true)  => cast
					.Where(p => p.Gender.Equals(1))
					.Select(p => p.ID),
				(OtherTypeShape.StringValue,           true)  => cast
					.Where(p => p.Gender.Equals(str))
					.Select(p => p.ID),
				(OtherTypeShape.IntValue,              true)  => cast
					.Where(p => p.Gender.Equals(num))
					.Select(p => p.ID),
				(OtherTypeShape.StringMirrored,        true)  => cast
					.Where(p => str.Equals((object)p.Gender))
					.Select(p => p.ID),
				_                                             => cast
					.Where(p => num.Equals((object)p.Gender))
					.Select(p => p.ID),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.Contains("to type 'Tests.Linq.EnumMappingTests+ApiGender'"));
		}

		public enum TypedEqualsShape
		{
			Direct,
			DirectConstant,
			Mirrored,
			Projected,
			ProjectedMirrored,
			ColumnLess,
			ColumnLessMirrored,
			Nullable,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsTypedValue([DataSources] string context, [Values] TypedEqualsShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var        api      = ApiGender.Female;
			ApiGender? nullable = ApiGender.Female;

			var persons = db.Person;
			var cast    = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// The compiler boxes the value for Equals(object); it compares as == does.
			var query = shape switch
			{
				TypedEqualsShape.Direct             => persons
					.Where(p => ((ApiGender)p.Gender).Equals(api))
					.Select(p => p.ID),
				TypedEqualsShape.DirectConstant     => persons
					.Where(p => ((ApiGender)p.Gender).Equals(ApiGender.Female))
					.Select(p => p.ID),
				TypedEqualsShape.Mirrored           => persons
					.Where(p => api.Equals((ApiGender)p.Gender))
					.Select(p => p.ID),
				TypedEqualsShape.Projected          => cast
					.Where(p => p.Gender.Equals(api))
					.Select(p => p.ID),
				TypedEqualsShape.ProjectedMirrored  => cast
					.Where(p => api.Equals(p.Gender))
					.Select(p => p.ID),
				TypedEqualsShape.ColumnLess         => persons
					.Where(p => ((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)).Equals(api))
					.Select(p => p.ID),
				TypedEqualsShape.ColumnLessMirrored => persons
					.Where(p => api.Equals((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)))
					.Select(p => p.ID),
				_                                   => persons
					.Where(p => ((ApiGender)p.Gender).Equals(nullable))
					.Select(p => p.ID),
			};

			AssertQuery(query);
		}

		enum ByteApiGender : byte
		{
			Male,
			Female,
			Unknown,
			Other,
		}

		public enum ByteEnumShape
		{
			Compare,
			EqualsTyped,
			EqualsBoxed,
			List,
			InlineList,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredByteEnumComparedWithIntEnumColumn([DataSources] string context, [Values] ByteEnumShape shape, [Values] bool projected)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ByteApiGender), typeof(Gender));

			using var db = GetDataContext(context, ms);

			var    api   = ByteApiGender.Female;
			object boxed = ByteApiGender.Female;
			var    list  = new[] { ByteApiGender.Female };

			var persons = db.Person;
			var cast    = db.Person
				.Select(p => new { p.ID, Gender = (ByteApiGender)p.Gender });

			// The two enums have different underlying types, so the cast also changes the number type.
			var query = (shape, projected) switch
			{
				(ByteEnumShape.Compare,     false) => persons
					.Where(p => (ByteApiGender)p.Gender == api)
					.Select(p => p.ID),
				(ByteEnumShape.EqualsTyped, false) => persons
					.Where(p => ((ByteApiGender)p.Gender).Equals(api))
					.Select(p => p.ID),
				(ByteEnumShape.EqualsBoxed, false) => persons
					.Where(p => ((ByteApiGender)p.Gender).Equals(boxed))
					.Select(p => p.ID),
				(ByteEnumShape.List,        false) => persons
					.Where(p => list.Contains((ByteApiGender)p.Gender))
					.Select(p => p.ID),
				(ByteEnumShape.InlineList,  false) => persons
					.Where(p => new[] { api }.Contains((ByteApiGender)p.Gender))
					.Select(p => p.ID),
				(ByteEnumShape.Compare,     true)  => cast
					.Where(p => p.Gender == api)
					.Select(p => p.ID),
				(ByteEnumShape.EqualsTyped, true)  => cast
					.Where(p => p.Gender.Equals(api))
					.Select(p => p.ID),
				(ByteEnumShape.EqualsBoxed, true)  => cast
					.Where(p => p.Gender.Equals(boxed))
					.Select(p => p.ID),
				(ByteEnumShape.List,        true)  => cast
					.Where(p => list.Contains(p.Gender))
					.Select(p => p.ID),
				_                                  => cast
					.Where(p => new[] { api }.Contains(p.Gender))
					.Select(p => p.ID),
			};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedColumnLessEnumCastJoinThrows([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var cast = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) });

			// Both keys hold Gender's mapped values, but a key cannot see its partner: refused as for a client value.
			var query =
				from l in cast
				join r in cast on l.Gender equals r.Gender
				select new { LeftId = l.ID, RightId = r.ID };

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedColumnLessEnumCastThrows([DataSources] string context, [Values] bool list)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api  = ApiGender.Female;
			var apis = new[] { ApiGender.Female };

			var cast = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) });

			// Read through the projection, neither side names a column whose mapping the value could take.
			var query = list
				? cast
					.Where(p => apis.Contains(p.Gender))
					.Select(p => p.ID)
				: cast
					.Where(p => p.Gender == api)
					.Select(p => p.ID);

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastComparedWithConvertedValueMarker([DataSources] string context, [Values] bool constant, [Values] bool inList, [Values] bool narrowed)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			ApiGender? nullable = ApiGender.Female;

			// (byte)257 is ApiGender.Female.
			var wide = 257;

			var persons = db.Person;

			var query = (constant, inList, narrowed) switch
			{
				(true,  false, false) => persons.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Constant(nullable)!),
				(true,  true,  false) => persons.Where(p => new[] { (ApiGender)Sql.Constant(nullable)! }.Contains((ApiGender)p.Gender)),
				(false, false, false) => persons.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Parameter(nullable)!),
				(false, true,  false) => persons.Where(p => new[] { (ApiGender)Sql.Parameter(nullable)! }.Contains((ApiGender)p.Gender)),
				(true,  false, true)  => persons.Where(p => (ApiGender)p.Gender == (ApiGender)(byte)Sql.Constant(wide)),
				(true,  true,  true)  => persons.Where(p => new[] { (ApiGender)(byte)Sql.Constant(wide) }.Contains((ApiGender)p.Gender)),
				(false, false, true)  => persons.Where(p => (ApiGender)p.Gender == (ApiGender)(byte)Sql.Parameter(wide)),
				_                     => persons.Where(p => new[] { (ApiGender)(byte)Sql.Parameter(wide) }.Contains((ApiGender)p.Gender)),
			};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastContainsStructCollection([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var genders = ImmutableArray.Create(ApiGender.Female, ApiGender.Other);

			var query = db.Person
				.Where(p => genders.Contains((ApiGender)p.Gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EnumCastContainsNullList([DataSources] string context, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			ApiGender[]? genders = null;

			var query = projected
				? db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Where(p => genders!.Contains(p.Gender))
					.Select(p => p.ID)
				: db.Person
					.Where(p => genders!.Contains((ApiGender)p.Gender))
					.Select(p => p.ID);

			// As a null list searched for a plain column.
			query
				.ToArray()
				.ShouldBeEmpty();
		}

		[Table]
		sealed class NullableGenderRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Char, Length = 1)]
			public Gender? Gender { get; set; }

			public static readonly NullableGenderRow[] Data =
			[
				new () { Id = 1, Gender = Model.Gender.Male },
				new () { Id = 2, Gender = Model.Gender.Female },
				new () { Id = 3 },
			];
		}

		public enum NullableSourceShape
		{
			Compare,
			NotEqual,
			EqualsBoxed,
			List,
			InlineList,
			ObjectList,
			InlineObjectList,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOfNullableColumn([DataSources] string context, [Values] NullableSourceShape shape, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());
			using var tb = db.CreateLocalTable(NullableGenderRow.Data);

			var    api   = ApiGender.Female;
			object boxed = ApiGender.Female;
			var    list  = new ApiGender?[] { ApiGender.Female };
			var    items = new object?[] { ApiGender.Female, null };

			var cast = tb
				.Select(r => new { r.Id, Gender = (ApiGender?)r.Gender });

			var query = (shape, projected) switch
			{
				(NullableSourceShape.Compare,     false) => tb
					.Where(r => (ApiGender?)r.Gender == api)
					.Select(r => r.Id),
				(NullableSourceShape.NotEqual,    false) => tb
					.Where(r => (ApiGender?)r.Gender != api)
					.Select(r => r.Id),
				(NullableSourceShape.EqualsBoxed, false) => tb
					.Where(r => ((ApiGender?)r.Gender).Equals(boxed))
					.Select(r => r.Id),
				(NullableSourceShape.List,        false) => tb
					.Where(r => list.Contains((ApiGender?)r.Gender))
					.Select(r => r.Id),
				(NullableSourceShape.InlineList,  false) => tb
					.Where(r => new ApiGender?[] { api }.Contains((ApiGender?)r.Gender))
					.Select(r => r.Id),
				(NullableSourceShape.ObjectList,  false) => tb
					.Where(r => items.Contains((object?)(ApiGender?)r.Gender))
					.Select(r => r.Id),
				(NullableSourceShape.InlineObjectList, false) => tb
					.Where(r => new object?[] { api, null }.Contains((object?)(ApiGender?)r.Gender))
					.Select(r => r.Id),
				(NullableSourceShape.ObjectList,  true)  => cast
					.Where(r => items.Contains((object?)r.Gender))
					.Select(r => r.Id),
				(NullableSourceShape.InlineObjectList, true)  => cast
					.Where(r => new object?[] { api, null }.Contains((object?)r.Gender))
					.Select(r => r.Id),
				(NullableSourceShape.Compare,     true)  => cast
					.Where(r => r.Gender == api)
					.Select(r => r.Id),
				(NullableSourceShape.NotEqual,    true)  => cast
					.Where(r => r.Gender != api)
					.Select(r => r.Id),
				(NullableSourceShape.EqualsBoxed, true)  => cast
					.Where(r => r.Gender.Equals(boxed))
					.Select(r => r.Id),
				(NullableSourceShape.List,        true)  => cast
					.Where(r => list.Contains(r.Gender))
					.Select(r => r.Id),
				_                                        => cast
					.Where(r => new ApiGender?[] { api }.Contains(r.Gender))
					.Select(r => r.Id),
			};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EnumEqualsObjectValueMarker([DataSources] string context, [Values] bool constant, [Values] bool registered)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object api    = ApiGender.Female;
			object gender = Gender.Female;

			var query = registered
				? constant
					? db.Person.Where(p => ((ApiGender)p.Gender).Equals(Sql.Constant(api)))
					: db.Person.Where(p => ((ApiGender)p.Gender).Equals(Sql.Parameter(api)))
				: constant
					? db.Person.Where(p => p.Gender.Equals(Sql.Constant(gender)))
					: db.Person.Where(p => p.Gender.Equals(Sql.Parameter(gender)));

			AssertQuery(query);

			var sql = query.ToSqlQuery();

			if (constant)
				sql.Parameters.ShouldBeEmpty();
			else if (!context.IsAnyOf(TestProvName.AllClickHouse))
				sql.Parameters.ShouldNotBeEmpty();

			// A literal of the first run must not be served to the second.
			api    = ApiGender.Male;
			gender = Gender.Male;

			AssertQuery(query);
		}

		enum StoredLevel
		{
			Low  = 1,
			High = 2,
		}

		enum ApiLevel
		{
			Low  = 1,
			High = 2,
		}

		[Table]
		sealed class StoredLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Int32)]
			public StoredLevel Level { get; set; }

			public static readonly StoredLevelRow[] Data =
			[
				new () { Id = 1, Level = StoredLevel.Low },
				new () { Id = 2, Level = StoredLevel.High },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void NumberEqualsRegisteredCastReadAsNumber([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiLevel), typeof(StoredLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(StoredLevelRow.Data);

			var num = 2;

			// int.Equals(int), not ApiLevel.Equals(object): the number is compared, not refused.
			var query = tb
				.Where(r => num.Equals((int)(ApiLevel)r.Level))
				.Select(r => r.Id);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ContainsObjectStructCollectionSearchedForRegisteredCast([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var items = ImmutableArray.Create<object>(ApiGender.Female, ApiGender.Other);

			var query = db.Person
				.Where(p => items.Contains((object)(ApiGender)p.Gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ContainsObjectSearchedForRegisteredCast([DataSources] string context, [Values] bool inline, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object api   = ApiGender.Female;
			var    items = new object?[] { ApiGender.Female, null };

			var cast = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			var query = (inline, projected) switch
			{
				(true,  false) => db.Person
					.Where(p => new object?[] { api, null }.Contains((object)(ApiGender)p.Gender))
					.Select(p => p.ID),
				(false, false) => db.Person
					.Where(p => items.Contains((object)(ApiGender)p.Gender))
					.Select(p => p.ID),
				(true,  true)  => cast
					.Where(p => new object?[] { api, null }.Contains((object)p.Gender))
					.Select(p => p.ID),
				_              => cast
					.Where(p => items.Contains((object)p.Gender))
					.Select(p => p.ID),
			};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ContainsObjectOfOtherTypeSearchedForRegisteredCastThrows([DataSources] string context, [Values] bool inline, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var items = new object[] { ApiGender.Male, "F" };

			var cast = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// ApiGender.Equals("F") is false in C#: the item is refused, as Equals refuses it.
			var query = (inline, projected) switch
			{
				(true,  false) => db.Person
					.Where(p => new object[] { ApiGender.Male, "F" }.Contains((object)(ApiGender)p.Gender))
					.Select(p => p.ID),
				(false, false) => db.Person
					.Where(p => items.Contains((object)(ApiGender)p.Gender))
					.Select(p => p.ID),
				(true,  true)  => cast
					.Where(p => new object[] { ApiGender.Male, "F" }.Contains((object)p.Gender))
					.Select(p => p.ID),
				_              => cast
					.Where(p => items.Contains((object)p.Gender))
					.Select(p => p.ID),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.Contains("to type 'Tests.Linq.EnumMappingTests+ApiGender'"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EnumEqualsColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query =
				from p in db.Person
				from c in db.Person
				where p.Gender.Equals(c.Gender)
				select new { p.ID, OtherID = c.ID };

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EnumEqualsConstantStaysLiteral([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Where(p => p.Gender.Equals(Gender.Female));

			AssertQuery(query);

			var sql = query.ToSqlQuery();

			sql.Parameters.ShouldBeEmpty();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void NullableEnumEqualsNull([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (Gender?)p.Gender })
				.Where(p => p.Gender.Equals(null));

			AssertQuery(query);

			var sql = query.ToSqlQuery();

			sql.Parameters.ShouldBeEmpty();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastJoinKey([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var left = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			var right = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			var query =
				from l in left
				join r in right on l.Gender equals r.Gender
				select new { LeftId = l.ID, RightId = r.ID, r.Gender };

			AssertQuery(query);
		}

#if NET8_0_OR_GREATER
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastDistinctBy([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.OrderBy(p => p.ID)
				.DistinctBy(p => p.Gender)
				.Select(p => p.Gender);

			AssertQuery(query, EqualityComparer<ApiGender>.Default);
		}
#endif

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastContains([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var genders = new[] { ApiGender.Female, ApiGender.Other };

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => genders.Contains(p.Gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastUnionEagerLoadOrdered([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var result = db.Person
				.OrderBy(p => p.ID)
				.Select(p => new
				{
					p.ID,
					First = db.Person
						.Where(o => o.ID == p.ID)
						.OrderBy(o => o.ID)
						.Select(o => new { Gender = (ApiGender)o.Gender })
						.ToList(),
					Second = db.Person
						.Where(o => o.ID == p.ID)
						.OrderBy(o => o.ID)
						.Select(o => new { o.ID, Gender = (ApiGender)o.Gender })
						.ToList(),
				})
				.WithUnionLoadStrategy()
				.ToList();

			var expected = Person
				.OrderBy(p => p.ID)
				.Select(p => (ApiGender)p.Gender)
				.ToArray();

			result
				.Select(r => r.First.Single().Gender)
				.ToArray()
				.ShouldBe(expected);

			result
				.Select(r => r.Second.Single().Gender)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Where(p => (ApiGender)p.Gender == ApiGender.Female);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastNotEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Where(p => (ApiGender)p.Gender != ApiGender.Female);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastEqualParameter([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var query = db.Person
				.Where(p => (ApiGender)p.Gender == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConditionalEqualParameter([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 1000 ? Gender.Male : p.Gender) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalEqualParameter([DataSources] string context, [Values] bool female)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = female ? ApiGender.Female : ApiGender.Male;

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantCaseEqualParameter([DataSources] string context, [Values] bool female)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = female ? ApiGender.Female : ApiGender.Male;

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 3 ? Gender.Male : p.ID > 2 ? Gender.Other : Gender.Female) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalEqualNullableParameter([DataSources] string context, [Values] bool? female)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			ApiGender? gender = female switch { true => ApiGender.Female, false => ApiGender.Male, null => null };

			var query = db.Person
				.Where(p => (ApiGender?)(p.ID > 2 ? Gender.Male : Gender.Female) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) == ApiGender.Female);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalContains([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var genders = new[] { ApiGender.Female };

			var query = db.Person
				.Where(p => genders.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalUsesEnumConverter([DataSources] string context)
		{
			var ms = CreateApiGenderSchema();

			// Swapped on purpose: the rows tell this converter's value from the registered enum's mapping.
			ms.SetConverter<ApiGender, DataParameter>(value => new DataParameter(null, value == ApiGender.Female ? "M" : "F", DataType.VarChar));

			using var db = GetDataContext(context, ms);

			var gender = ApiGender.Female;

			var ids = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) == gender)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			var expected = Person
				.Where(p => p.ID > 2)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			ids.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverParameterConditionalUsesEnumConverterInlined([DataSources] string context)
		{
			var ms = CreateApiGenderSchema();

			// The converter keeps the comparison from being rewritten into Gender's terms, so the inlined fold meets two enum types.
			ms.SetConverter<ApiGender, DataParameter>(value => new DataParameter(null, value == ApiGender.Female ? "M" : "F", DataType.VarChar));

			using var db = GetDataContext(context, ms);

			db.InlineParameters = true;

			var male   = Gender.Male;
			var female = Gender.Female;
			var gender = ApiGender.Female;

			var ids = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? male : female) == gender)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			var expected = Person
				.Where(p => p.ID > 2)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			ids.ShouldBe(expected);
		}

		enum ConvertedLevel
		{
			Low  = 1,
			High = 2,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EnumConditionalWithValueToSqlConverterNoMapValues([DataSources] string context, [Values] bool inline)
		{
			var ms = new MappingSchema();

			ms.SetValueToSqlConverter(typeof(ConvertedLevel), (sb, dt, v) => sb.Append((int)(ConvertedLevel)v));

			using var db = GetDataContext(context, ms);

			db.InlineParameters = inline;

			var level = ConvertedLevel.High;

			var ids = db.Person
				.Where(p => (p.ID > 2 ? ConvertedLevel.High : ConvertedLevel.Low) == level)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			var expected = Person
				.Where(p => p.ID > 2)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			ids.ShouldBe(expected);
		}

		// Keeps Gender literals as enum values instead of mapping them to 'M' / 'F'.
		static void SetGenderLiteralConverter(MappingSchema ms)
		{
			ms.SetValueToSqlConverter(typeof(Gender), (sb, dt, v) => sb
				.Append('\'')
				.Append((Gender)v switch { Gender.Male => "M", Gender.Female => "F", Gender.Unknown => "U", _ => "O" })
				.Append('\''));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverParameterConditionalEqualParameter([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// Inlined, all three values are evaluated beside each other and the CASE folds; the compared value arrives already cast to Gender.
			db.InlineParameters = true;

			var male   = Gender.Male;
			var female = Gender.Female;
			var gender = ApiGender.Female;

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? male : female) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverParameterConditionalEqualParameterNotInlined(
			// Firebird 2.5 to 5 cannot type a CASE of two parameters (-804 Data type unknown); 2.5 refuses it on master as well.
			// DB2 refuses it as an untyped parameter marker (SQL0418N). Tracked as #6335.
			[DataSources(TestProvName.AllFirebird, ProviderName.DB2)] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var male   = Gender.Male;
			var female = Gender.Female;
			var gender = ApiGender.Female;

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? male : female) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalWithLiteralConverter([DataSources] string context, [Values] bool inline)
		{
			var ms = CreateApiGenderSchema();

			// The compared value arrives as a Gender, like the literals the converter keeps, so inlined they fold as client values.
			SetGenderLiteralConverter(ms);

			using var db = GetDataContext(context, ms);

			db.InlineParameters = inline;

			var gender = ApiGender.Female;

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void SelectedEnumParameterReadsBack([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = Sql.AsSql(gender) });

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void SelectedEnumParameterGroupKeyReadsBack([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var query = db.Person
				.GroupBy(p => new { p.Gender, Api = Sql.AsSql(gender) })
				.Select(g => g.Key);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void SelectedEnumParameterConcatCompared(
			// Jet answers "Query is too complex" for a parameter projected through UNION ALL and filtered outside; master emits the same SQL on ACE.
			[DataSources(TestProvName.AllAccessJet)] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var selected = db.Person
				.Select(p => new { p.ID, Gender = Sql.AsSql(gender) });

			var query = selected
				.Concat(selected)
				.Where(p => p.Gender == gender);

			AssertQuery(query);
		}

		sealed record ApiGenderFilter(ApiGender Api)
		{
			public IQueryable<Person> Compared(ITestDataContext db) => db.Person.Where(p => (ApiGender)p.Gender == Api);
			public IQueryable<Person> Listed  (ITestDataContext db) => db.Person.Where(p => new[] { Api }.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastComparedWithInstanceValue([DataSources] string context, [Values] bool listed)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// An immutable value read off an instance is not in the cache key: each instance must send its own.
			foreach (var api in new[] { ApiGender.Female, ApiGender.Male })
			{
				var filter = new ApiGenderFilter(api);

				AssertQuery(listed ? filter.Listed(db) : filter.Compared(db));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalContainsNullable([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var genders = new ApiGender?[] { ApiGender.Female };

			var query = db.Person
				.Where(p => genders.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastContainsInlineArray([DataSources] string context, [Values] bool columnLess)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = columnLess
				? db.Person.Where(p => new[] { ApiGender.Female, ApiGender.Unknown }.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)))
				: db.Person.Where(p => new[] { ApiGender.Female, ApiGender.Unknown }.Contains((ApiGender)p.Gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastContainsInlineArrayEmptyOrMixed([DataSources] string context, [Values] bool empty)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var none = Array.Empty<ApiGender>();

			var query = empty
				? db.Person.Where(p => none.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)))
				: db.Person.Where(p => new[] { ApiGender.Male, (ApiGender)p.Gender }.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastContainsMixedInlineArrayNullableOrWrapped([DataSources] string context, [Values] bool nullable)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = nullable
				? db.Person.Where(p => new ApiGender?[] { ApiGender.Male, (ApiGender)p.Gender }.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)))
				: db.Person.Where(p => new[] { ApiGender.Male, (ApiGender)p.Gender }
					.AsEnumerable()
					.Contains((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastContainsOverColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var genders = new[] { ApiGender.Female, ApiGender.Unknown };

			var query = db.Person
				.Where(p => genders.Contains((ApiGender)p.Gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOrderedComparisonMatchesColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// Both compare the stored values, not C#'s ordinals.
			var cast = db.Person
				.Where(p => (ApiGender)p.Gender > ApiGender.Female)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			var column = db.Person
				.Where(p => p.Gender > Gender.Female)
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			cast.ShouldBe(column);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastCompiledQuery([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = CompiledQuery.Compile((ITestDataContext dc, ApiGender gender) =>
				dc.Person
					.Where(p => (ApiGender)p.Gender == gender)
					.Select(p => p.ID)
					.OrderBy(id => id)
					.ToArray());

			foreach (var gender in new[] { ApiGender.Female, ApiGender.Male })
			{
				var expected = Person
					.Where(p => (ApiGender)p.Gender == gender)
					.Select(p => p.ID)
					.OrderBy(id => id)
					.ToArray();

				var ids = query(db, gender);

				ids.ShouldBe(expected);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastOverConstantConditionalWithObjectConverter([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderObjectParameterSchema());

			var gender = ApiGender.Female;

			var query = db.Person
				.Where(p => (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastInsideConditionalEqualParameter([DataSources] string context, [Values] bool coalesce)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var query = coalesce
				? db.Person.Where(p => ((ApiGender?)p.Gender ?? ApiGender.Male) == gender)
				: db.Person.Where(p => (p.ID > 2 ? (ApiGender)p.Gender : ApiGender.Male) == gender);

			AssertQuery(query);
		}

		public enum EqualsShape
		{
			Typed,
			TypedAsObject,
			Mirrored,
			Constant,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsTypedRegisteredEnumOnColumnThrows([DataSources] string context, [Values] EqualsShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var value = ApiGender.Female;

			// Gender.Equals(ApiGender) is false in C#, whatever the static type the value is spelled with.
			var query = shape switch
			{
				EqualsShape.Typed         => db.Person.Where(p => p.Gender.Equals(value)),
				EqualsShape.TypedAsObject => db.Person.Where(p => p.Gender.Equals((object)value)),
				EqualsShape.Mirrored      => db.Person.Where(p => value.Equals(p.Gender)),
				_                         => db.Person.Where(p => p.Gender.Equals(ApiGender.Female)),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.Contains("to type 'Tests.Model.Gender'"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsTypedUnmappedEnumOnColumnThrows([DataSources] string context, [Values] bool mirrored)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var value = UnmappedEnum.Value1;

			var query = mirrored
				? db.Person.Where(p => value.Equals(p.Gender))
				: db.Person.Where(p => p.Gender.Equals(value));

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsNullTypedRegisteredEnumOnColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			ApiGender? value = null;

			var query = db.Person
				.Where(p => p.Gender.Equals(value));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsInterfaceTypedRegisteredEnumOnColumnThrows([DataSources] string context, [Values] bool mirrored)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			IComparable value = ApiGender.Female;

			var query = mirrored
				? db.Person.Where(p => value.Equals(p.Gender))
				: db.Person.Where(p => p.Gender.Equals(value));

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.Contains("to type 'Tests.Model.Gender'"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272"), QueryCacheTest]
		public void EqualsTypedRegisteredEnumCheckedPerExecution([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			ApiGender? value = null;

			// One query, so the later executions are cache hits: the check runs on each value, not once at build.
			var query = db.Person
				.Where(p => p.Gender.Equals(value));

			var rows = query.ToList();

			rows.ShouldBeEmpty();

			var misses = query.GetCacheMissCount();

			value = ApiGender.Female;

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>());

			value = null;

			rows = query.ToList();

			rows.ShouldBeEmpty();

			var missesAfter = query.GetCacheMissCount();

			missesAfter.ShouldBe(misses);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsOfTwoClientEnums([DataSources] string context, [Values] bool mirrored)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api    = ApiGender.Female;
			var gender = Gender.Female;

			// Neither side meets a column: the comparison is built as on master.
			var query = mirrored
				? db.Person.Where(p => gender.Equals((object)api))
				: db.Person.Where(p => api.Equals(gender));

			AssertQuery(query);
		}

		enum ShuffledGender
		{
			Female,
			Other,
			Male,
			Unknown,
		}

		public enum ShuffledShape
		{
			ProjectedConstant,
			ProjectedParameter,
			ProjectedEqualsObject,
			ProjectedContains,
			ProjectedInlineArray,
			DirectParameter,
			DirectInlineArray,
			ColumnLessParameter,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ShuffledRegisteredEnumComparesAsNumericCast([DataSources] string context, [Values] ShuffledShape shape)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ShuffledGender), typeof(Gender));

			using var db = GetDataContext(context, ms);

			// Neither names nor ordinals match Gender's: ShuffledGender.Female is 0, the numeric cast of Gender.Male.
			var    value  = ShuffledGender.Female;
			object boxed  = ShuffledGender.Female;
			var    values = new[] { ShuffledGender.Female };

			var projected = db.Person
				.Select(p => new { p.ID, Gender = (ShuffledGender)p.Gender });

			var query = shape switch
			{
				ShuffledShape.ProjectedConstant     => projected.Where(p => p.Gender == ShuffledGender.Female),
				ShuffledShape.ProjectedParameter    => projected.Where(p => p.Gender == value),
				ShuffledShape.ProjectedEqualsObject => projected.Where(p => p.Gender.Equals(boxed)),
				ShuffledShape.ProjectedContains     => projected.Where(p => values.Contains(p.Gender)),
				ShuffledShape.ProjectedInlineArray  => projected.Where(p => new[] { ShuffledGender.Female }.Contains(p.Gender)),
				ShuffledShape.DirectParameter       => db.Person
					.Where(p => (ShuffledGender)p.Gender == value)
					.Select(p => new { p.ID, Gender = (ShuffledGender)p.Gender }),
				ShuffledShape.DirectInlineArray     => db.Person
					.Where(p => new[] { ShuffledGender.Female }.Contains((ShuffledGender)p.Gender))
					.Select(p => new { p.ID, Gender = (ShuffledGender)p.Gender }),
				_                                   => db.Person
					.Where(p => (ShuffledGender)(p.ID > 2 ? Gender.Male : Gender.Female) == value)
					.Select(p => new { p.ID, Gender = (ShuffledGender)p.Gender }),
			};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumValueWithoutCounterpart([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// An API value Gender has no member for: no row holds it.
			var query = db.Person.Where(p => (ApiGender)p.Gender == (ApiGender)99);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumValueWithoutCounterpartParameter(
			// Firebird and DB2 type the parameter as the CHAR(1) column and refuse the unmapped '99' (string truncation); master Firebird does the same for a plain Gender parameter.
			[DataSources(TestProvName.AllFirebird, ProviderName.DB2)] string context, [Values] bool notEqual)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var missing = (ApiGender)99;

			var query = notEqual
				? db.Person.Where(p => (ApiGender)p.Gender != missing)
				: db.Person.Where(p => (ApiGender)p.Gender == missing);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumValueWithoutCounterpartInList(
			// ClickHouse's FixedString(1) column refuses the unmapped item, written as '99' (TOO_LARGE_STRING_SIZE).
			[DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var values = new[] { ApiGender.Female, (ApiGender)99 };

			var query = db.Person
				.Where(p => values.Contains((ApiGender)p.Gender));

			AssertQuery(query);
		}

		sealed class ConvertedGenderRow
		{
			[PrimaryKey]
			public int    Id     { get; set; }
			public Gender Gender { get; set; }
		}

		sealed record EqualsHolder(object Value)
		{
			public IQueryable<Person>             OnPerson   (ITestDataContext db)            => db.Person.Where(p => p.Gender.Equals(Value));
			public IQueryable<ConvertedGenderRow> OnConverted(IQueryable<ConvertedGenderRow> t) => t.Where(r => r.Gender.Equals(Value));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272"), QueryCacheTest]
		public void EqualsInstanceValueCheckedPerInstance([DataSources] string context, [Values] bool converted)
		{
			var ms      = CreateApiGenderSchema();
			var builder = new FluentMappingBuilder(ms);
			var entity  = builder.Entity<ConvertedGenderRow>();

			entity.Property(e => e.Gender)
				.HasDataType(DataType.VarChar)
				.HasLength(20)
				.HasConversion(v => v.ToString(), v => Enum.Parse<Gender>(v));

			entity.Build();

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(new[]
			{
				new ConvertedGenderRow { Id = 1, Gender = Gender.Male   },
				new ConvertedGenderRow { Id = 2, Gender = Gender.Female },
			});

			// The value is read off a constant instance: a second instance with another enum must be checked, not served the first build.
			var first = new EqualsHolder(Gender.Female);

			var ids = converted
				? first.OnConverted(table)
					.Select(r => r.Id)
				: first.OnPerson(db)
					.Select(p => p.ID);

			AssertQuery(ids);

			var misses = ids.GetCacheMissCount();

			var second = new EqualsHolder(ApiGender.Female);

			var others = converted
				? second.OnConverted(table)
					.Select(r => r.Id)
				: second.OnPerson(db)
					.Select(p => p.ID);

			Assert.That(() => others.ToArray(), Throws.TypeOf<LinqToDBConvertException>());

			// The second instance is served the first build, so the check has to run per execution.
			others
				.GetCacheMissCount()
				.ShouldBe(misses);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsColumnEnumOnRegisteredCastThrows([DataSources] string context, [Values] bool mirrored)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var value = Gender.Female;

			// ApiGender.Equals(Gender) is false in C#, in either direction.
			var query = mirrored
				? db.Person.Where(p => value.Equals((ApiGender)p.Gender))
				: db.Person.Where(p => ((ApiGender)p.Gender).Equals(value));

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastEqualsObjectMirrored([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => gender.Equals(p.Gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void EqualsInterfaceHoldingColumnEnum([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			IComparable value = Gender.Female;

			var query = db.Person
				.Where(p => p.Gender.Equals(value));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastChildReferencesParent([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var result = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.OrderBy(p => p.ID)
				.Select(p => new
				{
					p.ID,
					Same = db.Person
						.Where(o => (ApiGender)o.Gender == p.Gender)
						.Select(o => o.ID)
						.ToList(),
				})
				.ToList();

			var expected = Person
				.OrderBy(p => p.ID)
				.Select(p => Person.Count(o => o.Gender == p.Gender))
				.ToArray();

			result
				.Select(r => r.Same.Count)
				.ToArray()
				.ShouldBe(expected);
		}

		enum DtoGender
		{
			[MapValue("M")] Male,
			[MapValue("F")] Female,
			[MapValue("U")] Unknown,
			[MapValue("O")] Other,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectCastToEnumWithOwnMapValuesEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Where(p => (DtoGender)p.Gender == DtoGender.Female);

			AssertQuery(query);

			query
				.ToSqlQuery()
				.Sql
				.ShouldNotMatch(@"(?i:CAST)\s*\(\s*[^\s,]*Gender");
		}

		enum SpelledOutGender
		{
			[MapValue("Male")]    Male,
			[MapValue("Female")]  Female,
			[MapValue("Unknown")] Unknown,
			[MapValue("Other")]   Other,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectCastToEnumWithOtherMapValuesEqualParameter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var gender = SpelledOutGender.Female;

			var query = db.Person
				.Where(p => (SpelledOutGender)p.Gender == gender);

			AssertQuery(query);
		}

		[ActiveIssue(6298, ErrorMessage = "Expected and result lists are different")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6298")]
		public void DirectCastToEnumWithOtherMapValuesEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Where(p => (SpelledOutGender)p.Gender == SpelledOutGender.Female);

			AssertQuery(query);
		}

		[ActiveIssue(6298, ErrorMessage = "Expected and result lists are different")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6298")]
		public void DirectCastToEnumWithOtherMapValuesContains([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var genders = new[] { SpelledOutGender.Female, SpelledOutGender.Other };

			var query = db.Person
				.Where(p => genders.Contains((SpelledOutGender)p.Gender));

			AssertQuery(query);
		}

		enum UnmappedGender
		{
			Male,
			Female,
			Unknown,
			Other,
		}

		[ActiveIssue(6298, Details = "no-declaration: the column side is CAST(Gender AS Int) over the char column, so an engine that coerces it returns wrong rows and a strict one refuses it in its own words - '42883: operator does not exist: integer = character' on PostgreSQL, 'Conversion failed when converting the varchar value 'F' to data type int' on SQL Server.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6298")]
		// Access drops the integer cast and answers correctly: DirectCastToEnumWithoutMapValuesEqualParameterCastDropped.
		public void DirectCastToEnumWithoutMapValuesEqualParameter([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var gender = UnmappedGender.Female;

			var query = db.Person
				.Where(p => (UnmappedGender)p.Gender == gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6298")]
		// Access's ConvertConversion drops a cast to an integer, so the column is compared with the parameter's 'F' directly.
		public void DirectCastToEnumWithoutMapValuesEqualParameterCastDropped([IncludeDataSources(true, TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var gender = UnmappedGender.Female;

			var query = db.Person
				.Where(p => (UnmappedGender)p.Gender == gender);

			AssertQuery(query);
		}

		[ActiveIssue(6298, ErrorMessage = "Expected and result lists are different")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6298")]
		public void DirectCastToEnumWithoutMapValuesEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Where(p => (UnmappedGender)p.Gender == UnmappedGender.Female);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastConstantOnLeft([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Where(p => ApiGender.Female == (ApiGender)p.Gender);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastContainsInlineArray([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => new[] { ApiGender.Female, ApiGender.Other }.Contains(p.Gender));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastMirroredInlineArrayContains([DataSources] string context, [Values] bool projected, [Values] bool mixed)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// Mixed, the list also holds a client item; searched for Male, it matches every row only if that item is mapped too.
			var api = mixed ? ApiGender.Male : ApiGender.Female;

			// The list holds the cast and the client value is searched in it, so the value takes the items' terms.
			var query = projected
				? mixed
					? db.Person
						.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
						.Where(p => new[] { p.Gender, ApiGender.Male }.Contains(api))
						.Select(p => p.ID)
					: db.Person
						.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
						.Where(p => new[] { p.Gender }.Contains(api))
						.Select(p => p.ID)
				: mixed
					? db.Person
						.Where(p => new[] { (ApiGender)p.Gender, ApiGender.Male }.Contains(api))
						.Select(p => p.ID)
					: db.Person
						.Where(p => new[] { (ApiGender)p.Gender }.Contains(api))
						.Select(p => p.ID);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastComparedWithValueMarker([DataSources] string context, [Values] bool constant, [Values] bool inList)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api = ApiGender.Female;

			var query = constant
				? inList
					? db.Person.Where(p => new[] { Sql.Constant(api) }.Contains((ApiGender)p.Gender))
					: db.Person.Where(p => (ApiGender)p.Gender == Sql.Constant(api))
				: inList
					? db.Person.Where(p => new[] { Sql.Parameter(api) }.Contains((ApiGender)p.Gender))
					: db.Person.Where(p => (ApiGender)p.Gender == Sql.Parameter(api));

			AssertQuery(query);

			var sql = query.ToSqlQuery();

			if (constant)
				sql.Parameters.ShouldBeEmpty();
			else if (!context.IsAnyOf(TestProvName.AllClickHouse))
				sql.Parameters.ShouldNotBeEmpty();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastComparedWithValueMarkerOverInt([DataSources] string context, [Values] bool constant, [Values] bool inList)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// The marker holds an int; the enum cast is outside it.
			var value = (int)ApiGender.Female;

			var query = constant
				? inList
					? db.Person.Where(p => new[] { (ApiGender)Sql.Constant(value) }.Contains((ApiGender)p.Gender))
					: db.Person.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Constant(value))
				: inList
					? db.Person.Where(p => new[] { (ApiGender)Sql.Parameter(value) }.Contains((ApiGender)p.Gender))
					: db.Person.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Parameter(value));

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastEmitsNoSqlCast([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender = ApiGender.Female;

			var query = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Where(p => p.Gender == gender)
				.Select(p => p.ID);

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldNotMatch(@"(?i:CAST)\s*\(\s*[^\s,]*Gender");
			sql.ShouldNotContain("CASE", Case.Insensitive);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5416")]
		public void HandleEnumComparisonWithNull([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Item>();
			using var t2 = db.CreateLocalTable<Owner>();

			_ = t1
				.Select(x => new
				{
					x.Type,
					Owner = x.OwnerId.HasValue ? new
					{
						x.Owner.Id,
						x.Owner.Name,
					} : null,
				}).ToArray();
		}

		[Table("MappedEnumKeyRecord")]
		public class MappedEnumKeyRecord
		{
			[PrimaryKey]
			public int       Id              { get; set; }
			[Column]
			public MapValueKeyType  ClaimedKeyType  { get; set; }
			[Column]
			public MapValueKeyType? ClaimedKeyTypeN { get; set; }

			public static MappedEnumKeyRecord TestInstance = new MappedEnumKeyRecord()
			{
				Id              = 0,
				ClaimedKeyType  = MapValueKeyType.RSA,
				ClaimedKeyTypeN = MapValueKeyType.RSA
			};
		}

		public class FluentMappedEnumKeyRecord
		{
			public int       Id              { get; set; }
			public MapValueKeyType  ClaimedKeyType  { get; set; }
			public MapValueKeyType? ClaimedKeyTypeN { get; set; }

			public static FluentMappedEnumKeyRecord TestInstance = new FluentMappedEnumKeyRecord()
			{
				Id              = 0,
				ClaimedKeyType  = MapValueKeyType.RSA,
				ClaimedKeyTypeN = MapValueKeyType.RSA
			};
		}

		public enum MapValueKeyType : byte
		{
			[MapValue("RSA")]
			RSA = 1,
			[MapValue("EC")]
			EC  = 2
		}

		public enum MapValueAlternateKeyType
		{
			[MapValue("NOT_RSA")]
			RSA = 1,
			[MapValue("NOT_EC")]
			EC  = 2
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void UpdateSetMapValueEnumFromVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			db.Insert(MappedEnumKeyRecord.TestInstance);

			var claimedKeyType = MapValueKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void UpdateSetMapValueEnumFromBoxedVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			db.Insert(MappedEnumKeyRecord.TestInstance);

			object claimedKeyType = MapValueKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void UpdateSetMapValueEnumFromCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			db.Insert(MappedEnumKeyRecord.TestInstance);

			var claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void UpdateSetMapValueEnumFromBoxedCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			db.Insert(MappedEnumKeyRecord.TestInstance);

			object claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void UpdateSetMapValueEnumFromInlineCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			db.Insert(MappedEnumKeyRecord.TestInstance);

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Set(p => p.ClaimedKeyTypeN, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void InsertValueMapValueEnumFromVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			var claimedKeyType = MapValueKeyType.EC;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void InsertValueMapValueEnumFromBoxedVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			object claimedKeyType = MapValueKeyType.EC;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void InsertValueMapValueEnumFromCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			var claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void InsertValueMapValueEnumFromBoxedCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			object claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void InsertValueMapValueEnumFromInlineCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<MappedEnumKeyRecord>();
			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Value(p => p.ClaimedKeyTypeN, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentUpdateSetMapValueEnumFromVariable([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			db.Insert(FluentMappedEnumKeyRecord.TestInstance);

			var claimedKeyType = MapValueKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentUpdateSetMapValueEnumFromBoxedVariable([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			db.Insert(FluentMappedEnumKeyRecord.TestInstance);

			object claimedKeyType = MapValueKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentUpdateSetMapValueEnumFromCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			db.Insert(FluentMappedEnumKeyRecord.TestInstance);

			var claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentUpdateSetMapValueEnumFromBoxedCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			db.Insert(FluentMappedEnumKeyRecord.TestInstance);

			object claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, claimedKeyType)
				.Set(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentUpdateSetMapValueEnumFromInlineCast([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			db.Insert(FluentMappedEnumKeyRecord.TestInstance);

			table.Where(p => p.Id == 0).AsUpdatable()
				.Set(p => p.ClaimedKeyType, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Set(p => p.ClaimedKeyTypeN, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Update();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentInsertValueMapValueEnumFromVariable([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			var claimedKeyType = MapValueKeyType.EC;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentInsertValueMapValueEnumFromBoxedVariableAndNull([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			object  claimedKeyType     = MapValueKeyType.EC;
			object? claimedKeyTypeNull = null;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyTypeNull)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.Null);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentInsertValueMapValueEnumFromCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			var claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentInsertValueMapValueEnumFromBoxedCastVariable([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			object claimedKeyType = (MapValueKeyType)MapValueAlternateKeyType.EC;

			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, claimedKeyType)
				.Value(p => p.ClaimedKeyTypeN, claimedKeyType)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1554")]
		public void FluentInsertValueMapValueEnumFromInlineCast([DataSources] string context)
		{
			using var db = GetDataContext(context, ConfigureFluentKeyRecordMapping());
			using var table = db.CreateLocalTable<FluentMappedEnumKeyRecord>();
			table.Value(p => p.Id, 0)
				.Value(p => p.ClaimedKeyType, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Value(p => p.ClaimedKeyTypeN, (MapValueKeyType)MapValueAlternateKeyType.EC)
				.Insert();

			var record = table.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.ClaimedKeyType, Is.EqualTo(MapValueKeyType.EC));
				Assert.That(record.ClaimedKeyTypeN, Is.EqualTo(MapValueKeyType.EC));
			}
		}

		private static MappingSchema ConfigureFluentKeyRecordMapping()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<FluentMappedEnumKeyRecord>()
					.HasTableName("FluentMappedEnumKeyRecord")
					.Property(p => p.Id)
						.IsPrimaryKey()
					.Property(p => p.ClaimedKeyType)
					.Property(p => p.ClaimedKeyTypeN)
				.Build();

			return ms;
		}

		public enum UserReleaseVersion
		{
			FirstRelease = 0,
			SecondRelease = 1
		}

		[Table("Users")]
		public class NullableEnumVersionUser
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(CanBeNull = true)]
			public UserReleaseVersion? Version { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1946")]
		public void NullableEnumLessThanEnumVariable([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new NullableEnumVersionUser { Id = 1, Version = UserReleaseVersion.FirstRelease } });
			var maxVersion = UserReleaseVersion.SecondRelease;

			var query = from u in table
						where u.Version!.Value < maxVersion
						select u.Id;

			var ids1 = query.ToArray();
			Assert.That(ids1, Has.Length.EqualTo(1));
		}

		public enum StringMappedStatus
		{
			Undefined = 0,
			Used = 40,
			Finished = 88
		}

		public class StringMappedStatusRecord
		{
			public Guid Id { get; set; }

			public StringMappedStatus Status { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2372")]
		public void InsertEnumWithStringConvertersAndFluentDataType([DataSources] string context)
		{
			Model.ITestDataContext? db1 = null;
			try
			{
				var ms1 = new MappingSchema();
				var fmb1 = new FluentMappingBuilder(ms1);
				fmb1.Entity<StringMappedStatusRecord>()
				  .HasTableName("InventoryResource")
				  .Property(e => e.Id).IsPrimaryKey()
				  .Property(e => e.Status).HasDataType(DataType.NVarChar)
				  .Build();

				var ms2 = new MappingSchema();
				ms2.SetConverter<StringMappedStatus, string>((obj) =>
				{
					return obj.ToString();
				});
				ms2.SetConverter<StringMappedStatus, DataParameter>((obj) =>
				{
					return new DataParameter { Value = obj.ToString() };
				});
				ms2.SetConverter<string, StringMappedStatus>((txt) =>
				{
#pragma warning disable CA2263 // Prefer generic overload when type is known
					return (StringMappedStatus)Enum.Parse(typeof(StringMappedStatus), txt, true);
#pragma warning restore CA2263 // Prefer generic overload when type is known
				});

				var fmb2 = new FluentMappingBuilder(ms2);
				fmb2.Entity<StringMappedStatusRecord>()
				  .HasTableName("InventoryResource")
				  .Property(e => e.Id).IsPrimaryKey()
				  .Property(e => e.Status)
				  .Build();

				db1 = GetDataContext(context, ms1);
				db1.DropTable<StringMappedStatusRecord>(throwExceptionIfNotExists: false);
				using var t = db1.CreateLocalTable<StringMappedStatusRecord>();

				using var db2 = GetDataContext(context, ms2);
				var dto1 = new StringMappedStatusRecord
				{
					Status = StringMappedStatus.Used,
					Id     = TestData.Guid1
				};
				db2.Insert(dto1);
			}
			finally
			{
				if (db1 != null)
					db1.Dispose();
			}
		}

		public enum InEnumValue
		{
			Val1 = 1,
			Val2 = 2,
			Val3 = 3,
		}

		[Table]
		public class InEnumTable
		{
			[Column, PrimaryKey] public int  Id    { get; set; }
			[Column]             public int? Value { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5398")]
		public void CastNullableIntToEnumWithIn([DataSources] string context)
		{
			var testData = new[]
			{
				new InEnumTable { Id = 1, Value = 1 },
				new InEnumTable { Id = 2, Value = 2 },
				new InEnumTable { Id = 3, Value = 3 },
				new InEnumTable { Id = 4, Value = null },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);

			var actual = table
				.Where(i => ((InEnumValue)i.Value!).In(InEnumValue.Val1))
				.Select(i => i.Id)
				.ToList();

			var expected = testData
				.Where(i => i.Value != null && ((InEnumValue)i.Value!).In(InEnumValue.Val1))
				.Select(i => i.Id)
				.ToList();

			AreEqual(actual, expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5398")]
		public void CastNullableIntToEnumWithInMultipleValues([DataSources] string context)
		{
			var testData = new[]
			{
				new InEnumTable { Id = 1, Value = 1 },
				new InEnumTable { Id = 2, Value = 2 },
				new InEnumTable { Id = 3, Value = 3 },
				new InEnumTable { Id = 4, Value = null },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);

			var actual = table
				.Where(i => ((InEnumValue)i.Value!).In(InEnumValue.Val1, InEnumValue.Val2))
				.Select(i => i.Id)
				.OrderBy(id => id)
				.ToList();

			var expected = testData
				.Where(i => i.Value != null && ((InEnumValue)i.Value!).In(InEnumValue.Val1, InEnumValue.Val2))
				.Select(i => i.Id)
				.OrderBy(id => id)
				.ToList();

			AreEqual(actual, expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5398")]
		public void CastIntToEnumWithIn([DataSources] string context)
		{
			var testData = new[]
			{
				new InEnumTable { Id = 1, Value = 1 },
				new InEnumTable { Id = 2, Value = 2 },
				new InEnumTable { Id = 3, Value = 3 },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);

			var query = table
				.Where(i => ((InEnumValue)i.Value!).In(InEnumValue.Val1, InEnumValue.Val3))
				.Select(i => i.Id)
				.OrderBy(id => id);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5398")]
		public void CastNullableIntToNullableEnumWithIn([DataSources] string context)
		{
			var testData = new[]
			{
				new InEnumTable { Id = 1, Value = 1 },
				new InEnumTable { Id = 2, Value = 2 },
				new InEnumTable { Id = 3, Value = 3 },
				new InEnumTable { Id = 4, Value = null },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);

			var actual = table
				.Where(i => ((InEnumValue?)i.Value).In(InEnumValue.Val1))
				.Select(i => i.Id)
				.ToList();

			var expected = testData
				.Where(i => i.Value != null && ((InEnumValue?)i.Value).In(InEnumValue.Val1))
				.Select(i => i.Id)
				.ToList();

			AreEqual(actual, expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5398")]
		public void CastNullableIntToNullableEnumWithInMultipleValues([DataSources] string context)
		{
			var testData = new[]
			{
				new InEnumTable { Id = 1, Value = 1 },
				new InEnumTable { Id = 2, Value = 2 },
				new InEnumTable { Id = 3, Value = 3 },
				new InEnumTable { Id = 4, Value = null },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);

			var actual = table
				.Where(i => ((InEnumValue?)i.Value).In(InEnumValue.Val1, InEnumValue.Val2))
				.Select(i => i.Id)
				.OrderBy(id => id)
				.ToList();

			var expected = testData
				.Where(i => i.Value != null && ((InEnumValue?)i.Value).In(InEnumValue.Val1, InEnumValue.Val2))
				.Select(i => i.Id)
				.OrderBy(id => id)
				.ToList();

			AreEqual(actual, expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5398")]
		public void CastNullableIntToNullableEnumWithInNull([DataSources] string context)
		{
			var testData = new[]
			{
				new InEnumTable { Id = 1, Value = 1 },
				new InEnumTable { Id = 2, Value = 2 },
				new InEnumTable { Id = 3, Value = null },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(testData);

			var actual = table
				.Where(i => ((InEnumValue?)i.Value).In(InEnumValue.Val1, null))
				.Select(i => i.Id)
				.OrderBy(id => id)
				.ToList();

			var expected = testData
				.Where(i => i.Value == null || ((InEnumValue?)i.Value).In(InEnumValue.Val1, null))
				.Select(i => i.Id)
				.OrderBy(id => id)
				.ToList();

			AreEqual(actual, expected);
		}

#nullable disable

		enum ReceiptStatus
		{
			Ok,
			Fail,
		}

		class EnumStatusReceipt
		{
			[Column("RECEIPT_NO")]  public string ReceiptNo  { get; set; }
			[Column("SERV_CATG")]   public ReceiptStatus  Status     { get; set; }
			[Column("PROPERTY_ID")] public int?   PropertyId { get; set; }

			[Association(ThisKey = nameof(PropertyId), OtherKey = nameof(ReceiptProperty.Id))]
			public ReceiptProperty ReceiptProperty { get; }
		}

		class ReceiptProperty
		{
			public int Id { get; set; }
		}

		class OptionalStatusTable
		{
			[Column] public int    Id     { get; set; }
			[Column] public ReceiptStatus? Status { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5666")]
		public void NonNullableEnumColumnDoesNotLeakIntoAssociationJoin([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db        = GetDataContext(context);
			using var receipts  = db.CreateLocalTable(new[]
			{
				new EnumStatusReceipt { ReceiptNo = "R1", Status = ReceiptStatus.Ok,   PropertyId = 100 },
				new EnumStatusReceipt { ReceiptNo = "R2", Status = ReceiptStatus.Fail, PropertyId = 100 },
				new EnumStatusReceipt { ReceiptNo = "R3", Status = ReceiptStatus.Ok,   PropertyId = 999 },
			});
			using var lookup    = db.CreateLocalTable(new[]
			{
				new ReceiptProperty { Id = 100 },
			});

			var query =
				from i in db.GetTable<EnumStatusReceipt>()
				where i.ReceiptProperty.Id == 100
				select new { i.ReceiptNo };

			// R1 (Status = Ok = 0) and R2 (Status = Fail) both reference Property 100, so both must
			// be returned. The bug injects "SERV_CATG <> 0" into the join, silently dropping R1.
			var result = query.ToList();
			Assert.That(result.Select(x => x.ReceiptNo), Is.EquivalentTo(new[] { "R1", "R2" }));

			// The non-nullable enum column is never referenced by the query; it must not leak into the SQL.
			var sql = query.ToSqlQuery().Sql;
			Assert.That(sql, Does.Not.Contain("SERV_CATG"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5666")]
		public void NullableEnumNullComparison([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool notEqual)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new OptionalStatusTable { Id = 1, Status = ReceiptStatus.Ok }, // nullable-enum vs null goes through the generic null path (IS [NOT] NULL); the "<> 0" regression itself is guarded by NonNullableEnumColumnDoesNotLeakIntoAssociationJoin
				new OptionalStatusTable { Id = 2, Status = null },
			});

			var query = notEqual
				? db.GetTable<OptionalStatusTable>().Where(x => x.Status != null)
				: db.GetTable<OptionalStatusTable>().Where(x => x.Status == null);

			var sql = query.ToSqlQuery().Sql;
			Assert.That(sql, Does.Contain(notEqual ? "IS NOT NULL" : "IS NULL"));

			var result = query.Select(x => x.Id).ToList();
			Assert.That(result, Is.EquivalentTo(notEqual ? new[] { 1 } : new[] { 2 }));
		}

#nullable restore

		[Table(Name = "Person")]
		public class PersonWithNullableEnumMiddleName
		{
			[SequenceName(ProviderName.Firebird, "PersonID")]
			[Column("PersonID", Configuration = ProviderName.ClickHouse)]
			[Column("PersonID", IsIdentity = true)]
			[PrimaryKey]
			        public int     ID         { get; set; }

			[Column]public Gender  Gender     { get; set; }
			[Column]public string  FirstName  { get; set; } = null!;
			[DataType(DataType.NVarChar, Configuration = ProviderName.Sybase)]
			[Column]public MiddleNameKind?   MiddleName { get; set; }
			[Column]public string  LastName   { get; set; } = null!;
		}

		public enum MiddleNameKind
		{
			A
		}

		[ActiveIssue(5594, Configuration = TestProvName.AllYdb, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Writing value of 'null' is not supported without explicit mapping to the YdbDbType",
			Details = "YDB: null parameter requires an explicit type (potential type-propagation bug, not investigated)")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/693")]
		public void NullableEnumConvertedToStringAndDataParameter([DataSources(false)] string context)
		{
			ResetPersonIdentity(context);

			var ms = new MappingSchema();

			ms.SetConverter<MiddleNameKind?, string?>((obj) =>
			{
				if (obj != null)
					return obj.ToString();
				return null;
			});

			ms.SetConverter<MiddleNameKind?,DataParameter>((obj) =>
			{
				if (obj != null)
					return new DataParameter { Value = obj.ToString(), DataType = DataType.NVarChar };
				return new DataParameter { Value = DBNull.Value };
			});

			ms.SetConverter<string, MiddleNameKind?>((txt) =>
			{
				if (string.IsNullOrEmpty(txt))
					return null;
#pragma warning disable CA2263 // Prefer generic overload when type is known
				return (MiddleNameKind?)Enum.Parse(typeof(MiddleNameKind), txt, true);
#pragma warning restore CA2263 // Prefer generic overload when type is known
			});

			using (var db = GetDataContext(context, ms))
			using (new RestoreBaseTables(db))
			{
				var obj = new PersonWithNullableEnumMiddleName
				{
					FirstName  = "a",
					MiddleName = MiddleNameKind.A,
					LastName   = "b",
					Gender     = Gender.Male
				};

				int id1;
				if (context.IsAnyOf(TestProvName.AllClickHouse))
				{
					obj.ID = id1 = 100;
					db.Insert(obj);
				}
				else
					id1 = db.InsertWithInt32Identity(obj);

				var obj2 = new PersonWithNullableEnumMiddleName
				{
					FirstName  = "c",
					MiddleName = null,
					LastName   = "d",
					Gender     = Gender.Male
				};

				int id2;
				if (context.IsAnyOf(TestProvName.AllClickHouse))
				{
					obj2.ID = id2 = 101;
					db.Insert(obj2);
				}
				else
					id2 = db.InsertWithInt32Identity(obj2);

				var obj3 = db.GetTable<PersonWithNullableEnumMiddleName>().First(_ => _.ID == id1);
				var obj4 = db.GetTable<PersonWithNullableEnumMiddleName>().First(_ => _.ID == id2);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(obj4.MiddleName, Is.Null);
					Assert.That(obj3.MiddleName, Is.Not.Null);
				}
			}
		}
	}
}
