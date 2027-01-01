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

		public enum EqualsInSelectShape
		{
			NullableEnum,
			BoxedEnum,
			NullLiteral,
			NullNullableEnum,
			NullObject,
			Value,
			Mirrored,
			NotBoxedEnum,
			NotNullObject,
			DistinctNullObject,
			DistinctBoxedEnum,
			CastOverConditional,
			OtherCast,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsInSelect([DataSources] string context, [Values] EqualsInSelectShape shape, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var        api          = ApiGender.Female;
			ApiGender? nullable     = ApiGender.Female;
			ApiGender? nullNullable = null;
			object     boxed        = ApiGender.Female;
			object?    nothing      = null;

			var persons = db.Person;
			var cast    = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			var query = (shape, projected) switch
			{
				(EqualsInSelectShape.NullableEnum,        false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals(nullable) }),
				(EqualsInSelectShape.BoxedEnum,           false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals(boxed) }),
				(EqualsInSelectShape.NullLiteral,         false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals((object?)null) }),
				(EqualsInSelectShape.NullNullableEnum,    false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals(nullNullable) }),
				(EqualsInSelectShape.NullObject,          false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals(nothing) }),
				(EqualsInSelectShape.Value,               false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals(api) }),
				(EqualsInSelectShape.Mirrored,            false) => persons
					.Select(p => new { p.ID, IsSame = boxed.Equals((ApiGender)p.Gender) }),
				(EqualsInSelectShape.NotBoxedEnum,        false) => persons
					.Select(p => new { p.ID, IsSame = !((ApiGender)p.Gender).Equals(boxed) }),
				(EqualsInSelectShape.NotNullObject,       false) => persons
					.Select(p => new { p.ID, IsSame = !((ApiGender)p.Gender).Equals(nothing) }),
				// 1, not 0: native Access fails on SELECT DISTINCT 0, False.
				(EqualsInSelectShape.DistinctNullObject,  false) => persons
					.Select(p => new { ID = 1, IsSame = ((ApiGender)p.Gender).Equals(nothing) })
					.Distinct(),
				(EqualsInSelectShape.DistinctBoxedEnum,   false) => persons
					.Select(p => new { ID = 0, IsSame = ((ApiGender)p.Gender).Equals(boxed) })
					.Distinct(),
				(EqualsInSelectShape.CastOverConditional, false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)).Equals(boxed) }),
				(_,                                       false) => persons
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals((ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female)) }),
				(EqualsInSelectShape.NullableEnum,        true)  => cast
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(nullable) }),
				(EqualsInSelectShape.BoxedEnum,           true)  => cast
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(boxed) }),
				(EqualsInSelectShape.NullLiteral,         true)  => cast
					.Select(p => new { p.ID, IsSame = p.Gender.Equals((object?)null) }),
				(EqualsInSelectShape.NullNullableEnum,    true)  => cast
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(nullNullable) }),
				(EqualsInSelectShape.NullObject,          true)  => cast
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(nothing) }),
				(EqualsInSelectShape.Value,               true)  => cast
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(api) }),
				(EqualsInSelectShape.Mirrored,            true)  => cast
					.Select(p => new { p.ID, IsSame = nullable.Equals(p.Gender) }),
				(EqualsInSelectShape.NotBoxedEnum,        true)  => cast
					.Select(p => new { p.ID, IsSame = !p.Gender.Equals(boxed) }),
				(EqualsInSelectShape.NotNullObject,       true)  => cast
					.Select(p => new { p.ID, IsSame = !p.Gender.Equals(nothing) }),
				(EqualsInSelectShape.DistinctNullObject,  true)  => cast
					.Select(p => new { ID = 1, IsSame = p.Gender.Equals(nothing) })
					.Distinct(),
				(EqualsInSelectShape.DistinctBoxedEnum,   true)  => cast
					.Select(p => new { ID = 0, IsSame = p.Gender.Equals(boxed) })
					.Distinct(),
				(EqualsInSelectShape.CastOverConditional, true)  => persons
					.Select(p => new { p.ID, Gender = (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) })
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(boxed) }),
				_                                                => persons
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender, Other = (ApiGender)(p.ID > 2 ? Gender.Male : Gender.Female) })
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(p.Other) }),
			};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsOverNullableColumnInSelect([DataSources] string context, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());
			using var tb = db.CreateLocalTable(NullableGenderCastRow.Data);

			object  boxed   = ApiGender.Female;
			object? nothing = null;

			var query = projected
				? tb
					.Select(r => new { r.Id, Gender = (ApiGender?)r.Gender })
					.Select(r => new { r.Id, Same = r.Gender.Equals(boxed), NotSame = !r.Gender.Equals(boxed), IsNull = r.Gender.Equals(nothing) })
				: tb
					.Select(r => new { r.Id, Same = ((ApiGender?)r.Gender).Equals(boxed), NotSame = !((ApiGender?)r.Gender).Equals(boxed), IsNull = ((ApiGender?)r.Gender).Equals(nothing) });

			var result = query.ToList();

			// Spelled out: AssertQuery answers a call on a null receiver with the default value, where C# compares the nulls.
			result.ShouldBe(
				[
					new { Id = 1, Same = false, NotSame = true,  IsNull = false },
					new { Id = 2, Same = true,  NotSame = false, IsNull = false },
					new { Id = 3, Same = false, NotSame = true,  IsNull = true  },
				],
				ignoreOrder: true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsObjectOfOtherTypeInSelectThrows([DataSources] string context, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			object one = 1;

			// Refused in a projection as it is in a filter.
			var query = projected
				? db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Select(p => new { p.ID, IsSame = p.Gender.Equals(one) })
				: db.Person
					.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals(one) });

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.Contains("Cannot convert value '1: System.Int32' to type 'Tests.Linq.EnumMappingTests+ApiGender'"));
		}

		// SQLite only: the client runs the call, on every provider alike.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsInSelectOnClient([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o
				.UseMappingSchema(CreateApiGenderSchema())
				.UsePreferClientCalculation(true));

			object boxed = ApiGender.Female;
			object one   = 1;

			// The client answers false for a value of another type instead of refusing it.
			var query = db.Person
				.Select(p => new { p.ID, IsSame = ((ApiGender)p.Gender).Equals(boxed), IsOther = ((ApiGender)p.Gender).Equals(one) });

			AssertQuery(query);
		}

		// SQLite only: the call is built before any provider code.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumEqualsInEagerLoad(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values] EagerLoadingStrategy strategy,
			[Values] bool outer)
		{
			using var db = GetDataContext(context, o => o
				.UseMappingSchema(CreateApiGenderSchema())
				.UseDefaultEagerLoadingStrategy(strategy));

			object boxed = ApiGender.Female;

			// KeyedQuery takes an outer column only when the child's filter compares it too.
			var query = outer
				? db.Person
					.Select(p => new
					{
						p.ID,
						Same = db.Person
							.Where(c => c.ID == p.ID && c.Gender == p.Gender)
							.Select(c => new { c.ID, IsSame = ((ApiGender)p.Gender).Equals(boxed) })
							.ToList(),
						Differs = db.Person
							.Where(c => c.ID == p.ID && c.Gender == p.Gender)
							.Select(c => new { c.ID, IsSame = !((ApiGender)p.Gender).Equals(boxed) })
							.ToList(),
					})
				: db.Person
					.Select(p => new
					{
						p.ID,
						Same = db.Person
							.Where(c => c.ID == p.ID)
							.Select(c => new { c.ID, IsSame = ((ApiGender)c.Gender).Equals(boxed) })
							.ToList(),
						Differs = db.Person
							.Where(c => c.ID == p.ID)
							.Select(c => new { c.ID, IsSame = !((ApiGender)c.Gender).Equals(boxed) })
							.ToList(),
					});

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

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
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

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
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

			var sql = query.ToSqlQuery();

			if (constant)
				sql.Parameters.ShouldBeEmpty();
			else if (!context.IsAnyOf(TestProvName.AllClickHouse))
				sql.Parameters.ShouldNotBeEmpty();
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
		public void EnumCastContainsNullList([DataSources] string context, [Values] bool projected, [Values] bool boxed)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			ApiGender[]? genders = null;
			object?[]?   items   = null;

			var query = (projected, boxed) switch
			{
				(true,  false) => db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Where(p => genders!.Contains(p.Gender))
					.Select(p => p.ID),
				(false, false) => db.Person
					.Where(p => genders!.Contains((ApiGender)p.Gender))
					.Select(p => p.ID),
				(true,  true)  => db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Where(p => items!.Contains((object?)p.Gender))
					.Select(p => p.ID),
				_              => db.Person
					.Where(p => items!.Contains((object?)(ApiGender)p.Gender))
					.Select(p => p.ID),
			};

			// As a null list searched for a plain column.
			query
				.ToArray()
				.ShouldBeEmpty();
		}

		[Table]
		sealed class NullableGenderCastRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Char, Length = 1)]
			public Gender? Gender { get; set; }

			public static readonly NullableGenderCastRow[] Data =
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
			using var tb = db.CreateLocalTable(NullableGenderCastRow.Data);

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

		public enum FilterOrderingShape
		{
			Enum,
			Nullable,
			Int,
			Projected,
			Conditional,
			Arithmetic,
			Any,
			Count,
			Method,
			Sum,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOrderedInFilterThrows([DataSources] string context, [Values] FilterOrderingShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var projected = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// The database orders the stored 'M' and 'F', C# the members' numbers.
			var query = shape switch
			{
				FilterOrderingShape.Enum        => db.Person
					.Where(p => (ApiGender)p.Gender > ApiGender.Male),
				FilterOrderingShape.Nullable    => db.Person
					.Where(p => (ApiGender?)p.Gender >= ApiGender.Female),
				FilterOrderingShape.Int         => db.Person
					.Where(p => (int)(ApiGender)p.Gender < 1),
				FilterOrderingShape.Projected   => db.Person
					.Where(p => projected
						.Where(r => r.Gender > ApiGender.Male)
						.Select(r => r.ID)
						.Contains(p.ID)),
				FilterOrderingShape.Conditional => db.Person
					.Where(p => (p.ID > 1 ? (ApiGender)p.Gender : ApiGender.Male) > ApiGender.Male),
				FilterOrderingShape.Arithmetic  => db.Person
					.Where(p => (ApiGender)p.Gender + 1 > ApiGender.Female),
				FilterOrderingShape.Any         => db.Person
					.Where(p => db.Person.Any(r => r.ID == p.ID && (ApiGender)r.Gender > ApiGender.Male)),
				FilterOrderingShape.Count       => db.Person
					.Where(p => db.Person.Count(r => (ApiGender)r.Gender > ApiGender.Male) == p.ID),
				FilterOrderingShape.Method      => db.Person
					.Where(p => Math.Abs((ApiGender)p.Gender > ApiGender.Male ? 2 : 1) > 1),
				_                               => db.Person
					.Where(p => db.Person
						.GroupBy(r => r.ID)
						.Where(g => g.Sum(r => (ApiGender)r.Gender > ApiGender.Male ? 1 : 0) == 1)
						.Select(g => g.Key)
						.Contains(p.ID)),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOrderedInKeyThrows([DataSources] string context, [Values] bool grouped)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// Grouped or sorted by the stored value, the rows would be in the wrong groups or order.
			var query = grouped
				? db.Person
					.GroupBy(p => (ApiGender)p.Gender >= ApiGender.Male)
					.Select(g => g.Key ? g.Count() : 0)
				: db.Person
					.OrderBy(p => (ApiGender)p.Gender > ApiGender.Male)
					.Select(p => p.ID);

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		public enum FunctionArgumentShape
		{
			NullIf,
			NullIfOfKey,
			Between,
			BetweenCompared,
			Format,
			ToNullable,
			GetValueOrDefault,
			IsDistinctFrom,
			MaxOrdered,
			MaxOfKey,
			Max,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastInFunctionArgumentThrows([DataSources] string context, [Values] FunctionArgumentShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// The function returns the stored 'F' as an ApiGender, and nothing says which column it came from.
			var query = shape switch
			{
				FunctionArgumentShape.NullIf            => db.Person
					.Where(p => Sql.NullIf((ApiGender?)p.Gender, ApiGender.Other) == ApiGender.Female)
					.Select(p => p.ID),
				FunctionArgumentShape.NullIfOfKey       => db.Person
					.GroupBy(p => (ApiGender?)p.Gender)
					.Where(g => Sql.NullIf(g.Key, ApiGender.Other) == ApiGender.Female)
					.Select(g => g.Count()),
				FunctionArgumentShape.Between           => db.Person
					.Where(p => Sql.Between((ApiGender)p.Gender, ApiGender.Male, ApiGender.Female))
					.Select(p => p.ID),
				FunctionArgumentShape.BetweenCompared   => db.Person
					.Where(p => Sql.Between((ApiGender)p.Gender, ApiGender.Male, ApiGender.Female) == true)
					.Select(p => p.ID),
				FunctionArgumentShape.Format            => db.Person
					.Where(p => string.Format("{0}!", (ApiGender)p.Gender) == "F!")
					.Select(p => p.ID),
				FunctionArgumentShape.ToNullable        => db.Person
					.Where(p => Sql.ToNullable((ApiGender)p.Gender) == ApiGender.Female)
					.Select(p => p.ID),
				FunctionArgumentShape.GetValueOrDefault => db.Person
					.Where(p => ((ApiGender?)p.Gender).GetValueOrDefault() == ApiGender.Female)
					.Select(p => p.ID),
				FunctionArgumentShape.IsDistinctFrom    => db.Person
					.GroupBy(p => (ApiGender?)p.Gender)
					.Where(g => g.Key.IsDistinctFrom(ApiGender.Male))
					.Select(g => g.Count()),
				FunctionArgumentShape.MaxOfKey          => db.Person
					.GroupBy(p => (ApiGender)p.Gender)
					.Select(g => new { g.Key, Count = g.Count() })
					.GroupBy(r => r.Count)
					.Where(g => g.Max(r => r.Key) == ApiGender.Female)
					.Select(g => g.Key),
				FunctionArgumentShape.MaxOrdered        => db.Person
					.GroupBy(p => p.ID)
					.Where(g => g.Max(p => (ApiGender)p.Gender) > ApiGender.Male)
					.Select(g => g.Key),
				_                                       => db.Person
					.GroupBy(p => p.ID)
					.Where(g => g.Max(p => (ApiGender)p.Gender) == ApiGender.Female)
					.Select(g => g.Key),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		public enum SelectedFunctionShape
		{
			Between,
			BetweenOfKey,
			BetweenDistinct,
			Format,
			FormatOfCompositeKey,
			ToNullableCompared,
			GetValueOrDefault,
			IsDistinctFromOfKey,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastInSelectedFunction([DataSources] string context, [Values] SelectedFunctionShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// Selected, the client calculates the function from the cast itself.
			switch (shape)
			{
				case SelectedFunctionShape.Between:
					AssertQuery(db.Person
						.Select(p => new { p.ID, Value = Sql.Between((ApiGender)p.Gender, ApiGender.Female, ApiGender.Female) }));
					break;
				case SelectedFunctionShape.BetweenOfKey:
					AssertQuery(db.Person
						.GroupBy(p => (ApiGender)p.Gender)
						.Select(g => new { Value = Sql.Between(g.Key, ApiGender.Female, ApiGender.Female), Count = g.Count() }));
					break;
				case SelectedFunctionShape.BetweenDistinct:
					AssertQuery(db.Person
						.Select(p => new { p.ID, Value = Sql.Between((ApiGender)p.Gender, ApiGender.Female, ApiGender.Female) })
						.Distinct());
					break;
				case SelectedFunctionShape.Format:
					AssertQuery(db.Person
						.Select(p => new { p.ID, Value = string.Format("{0}!", (ApiGender)p.Gender) }));
					break;
				case SelectedFunctionShape.FormatOfCompositeKey:
					AssertQuery(db.Person
						.GroupBy(p => new { Gender = (ApiGender)p.Gender, p.LastName })
						.Select(g => new { g.Key.LastName, Value = string.Format("{0}!", g.Key.Gender), IsFemale = g.Key.Gender == ApiGender.Female }));
					break;
				case SelectedFunctionShape.ToNullableCompared:
					AssertQuery(db.Person
						.Select(p => new { p.ID, Value = Sql.ToNullable((ApiGender)p.Gender), IsFemale = Sql.ToNullable((ApiGender)p.Gender) == ApiGender.Female }));
					break;
				case SelectedFunctionShape.GetValueOrDefault:
					AssertQuery(db.Person
						.Select(p => new { p.ID, Value = ((ApiGender?)p.Gender).GetValueOrDefault() }));
					break;
				default:
					AssertQuery(db.Person
						.GroupBy(p => (ApiGender?)p.Gender)
						.Select(g => new { Value = g.Key.IsDistinctFrom(ApiGender.Male), Count = g.Count() }));
					break;
			}
		}

		[Sql.Expression("({0})", ServerSideOnly = true)]
		static string StoredGender(ApiGender gender) => throw new ServerSideOnlyException(nameof(StoredGender));

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastInOwnFunction([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// A function of the cast alone reads the column, 'F' for Female.
			var ids = db.Person
				.Where(p => StoredGender((ApiGender)p.Gender) == "F")
				.Select(p => p.ID)
				.ToList();

			var expected = Person
				.Where(p => p.Gender == Gender.Female)
				.Select(p => p.ID);

			ids.ShouldBe(expected, ignoreOrder: true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOrderedOverStoredNumbers([DataSources] string context)
		{
			var ms = CreateApiGenderSchema();

			ms.SetDefaultFromEnumType(typeof(ApiLevel), typeof(StoredLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(StoredLevelRow.Data);

			// StoredLevel stores ApiLevel's numbers, so the database orders them as C# does.
			AssertQuery(tb.Where(r => (ApiLevel)r.Level > ApiLevel.Low));
			AssertQuery(tb.Select(r => new { r.Id, IsAbove = (ApiLevel)r.Level > ApiLevel.Low }));
			AssertQuery(tb.Where(r => Sql.Between((ApiLevel)r.Level, ApiLevel.High, ApiLevel.High) == true));
			AssertQuery(tb
				.GroupBy(r => r.Id)
				.Where(g => g.Max(r => (ApiLevel)r.Level) > ApiLevel.Low)
				.Select(g => g.Key));
			AssertQuery(tb
				.OrderByDescending(r => (ApiLevel)r.Level > ApiLevel.Low)
				.Select(r => r.Id));
			AssertQuery(tb
				.GroupBy(r => (ApiLevel)r.Level > ApiLevel.Low)
				.Select(g => new { g.Key, Count = g.Count() }));
		}

		public enum SelectedOrderingShape
		{
			Enum,
			Int,
			Long,
			Nullable,
			Projected,
			Combined,
			Arithmetic,
			Method,
			Any,
			Divisor,
			Distinct,
			Concat,
			Conditional,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOrderedInSelect([DataSources] string context, [Values] SelectedOrderingShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// Selected, the client orders the cast by C#'s numbers.
			var query = shape switch
			{
				SelectedOrderingShape.Enum        => db.Person
					.Select(p => new { p.ID, IsAbove = (ApiGender)p.Gender > ApiGender.Male }),
				SelectedOrderingShape.Int         => db.Person
					.Select(p => new { p.ID, IsAbove = (int)(ApiGender)p.Gender >= 1 }),
				SelectedOrderingShape.Long        => db.Person
					.Select(p => new { p.ID, IsAbove = (long)(ApiGender)p.Gender > 0L }),
				SelectedOrderingShape.Nullable    => db.Person
					.Select(p => new { p.ID, IsAbove = (ApiGender?)p.Gender > ApiGender.Male }),
				SelectedOrderingShape.Projected   => db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Select(p => new { p.ID, IsAbove = p.Gender > ApiGender.Male }),
				SelectedOrderingShape.Combined    => db.Person
					.Select(p => new { p.ID, IsAbove = p.ID > 1 && (ApiGender)p.Gender > ApiGender.Male }),
				SelectedOrderingShape.Arithmetic  => db.Person
					.Select(p => new { p.ID, IsAbove = (ApiGender)p.Gender + 1 > ApiGender.Female }),
				SelectedOrderingShape.Method      => db.Person
					.Select(p => new { p.ID, IsAbove = Math.Max((ApiGender)p.Gender > ApiGender.Male ? 1 : 2, 0) == 1 }),
				SelectedOrderingShape.Any         => db.Person
					.Select(p => new { p.ID, IsAbove = db.Person.Any(r => r.ID == p.ID && (ApiGender)r.Gender > ApiGender.Male) }),
				SelectedOrderingShape.Divisor     => db.Person
					.Select(p => new { p.ID, IsAbove = p.ID / ((ApiGender)p.Gender > ApiGender.Male ? 1 : 2) > p.ID / 2 }),
				SelectedOrderingShape.Distinct    => db.Person
					.Select(p => new { p.ID, IsAbove = (ApiGender)p.Gender > ApiGender.Male })
					.Distinct(),
				SelectedOrderingShape.Concat      =>
					(
						from p in db.Person
						from n in db.Person
						where n.ID == p.ID + 1
						select new { p.ID, IsAbove = (ApiGender)n.Gender > (ApiGender)p.Gender }
					)
					.Concat(
						from p in db.Person
						from n in db.Person
						where p.ID > 2 && n.ID == p.ID + 1
						select new { p.ID, IsAbove = (ApiGender)n.Gender > (ApiGender)p.Gender }),
				_                                 => db.Person
					.Select(p => new { p.ID, IsAbove = (ApiGender)p.Gender > ApiGender.Male ? p.ID > 2 : p.ID > 3 }),
			};

			AssertQuery(query);
		}

		public enum MappedOrderingShape
		{
			Enum,
			Less,
			Mirrored,
			Variable,
			Long,
			Projected,
			Conditional,
			Combined,
			Method,
			Distinct,
			Number,
			Converter,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverMappedNumbersOrderedInSelectThrows([DataSources] string context, [Values] MappedOrderingShape shape)
		{
			using var db = GetDataContext(context, CreateMappedLevelSchema());
			using var tb = db.CreateLocalTable(StoredNumberRow.Data);

			var level = ApiMappedLevel.Low;

			// The client reads the column as the number its member is mapped to, 11 for Low, not as ApiMappedLevel's 1.
			var query = shape switch
			{
				MappedOrderingShape.Enum        => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel)r.Mapped > ApiMappedLevel.Low }),
				MappedOrderingShape.Less        => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel)r.Mapped < ApiMappedLevel.High }),
				MappedOrderingShape.Mirrored    => tb
					.Select(r => new { r.Id, Result = ApiMappedLevel.Low < (ApiMappedLevel)r.Mapped }),
				MappedOrderingShape.Variable    => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel)r.Mapped > level }),
				MappedOrderingShape.Long        => tb
					.Select(r => new { r.Id, Result = (long)(ApiMappedLevel)r.Mapped > 1L }),
				MappedOrderingShape.Projected   => tb
					.Select(r => new { r.Id, Level = (ApiMappedLevel)r.Mapped })
					.Select(r => new { r.Id, Result = r.Level > ApiMappedLevel.Low }),
				MappedOrderingShape.Conditional => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel)r.Mapped > ApiMappedLevel.Low ? r.Id > 1 : r.Id > 2 }),
				MappedOrderingShape.Combined    => tb
					.Select(r => new { r.Id, Result = r.Id > 1 && (ApiMappedLevel)r.Mapped > ApiMappedLevel.Low }),
				MappedOrderingShape.Method      => tb
					.Select(r => new { r.Id, Result = Math.Max((ApiMappedLevel)r.Mapped > ApiMappedLevel.Low ? 1 : 2, 0) == 1 }),
				MappedOrderingShape.Distinct    => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel)r.Mapped > ApiMappedLevel.Low })
					.Distinct(),
				MappedOrderingShape.Number      => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel)r.Mapped > (ApiMappedLevel)r.Id }),
				_                               => tb
					.Select(r => new { r.Id, Result = (ApiScaledLevel)r.Scaled > ApiScaledLevel.Low }),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		public enum MappedSelectShape
		{
			TwoCasts,
			Nullable,
			NullableLong,
			Equal,
			EqualLong,
			NotEqual,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverMappedNumbersComparedInSelect([DataSources] string context, [Values] MappedSelectShape shape)
		{
			using var db = GetDataContext(context, CreateMappedLevelSchema());
			using var tb = db.CreateLocalTable(StoredNumberRow.Data);

			var level = ApiMappedLevel.Low;

			// Two casts are read alike, as their mapped numbers, a nullable cast is read as the member, and equality is compared in SQL.
			var query = shape switch
			{
				MappedSelectShape.TwoCasts     =>
					from r in tb
					from n in tb
					where n.Id == r.Id + 1
					select new { r.Id, Result = (ApiMappedLevel)n.Mapped > (ApiMappedLevel)r.Mapped },
				MappedSelectShape.Nullable     => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel?)r.Mapped > level }),
				MappedSelectShape.NullableLong => tb
					.Select(r => new { r.Id, Result = (long?)(ApiMappedLevel?)r.Mapped > 1L }),
				MappedSelectShape.Equal        => tb
					.Select(r => new { r.Id, Result = (ApiMappedLevel)r.Mapped == ApiMappedLevel.High }),
				MappedSelectShape.EqualLong    => tb
					.Select(r => new { r.Id, Result = (long)(ApiMappedLevel)r.Mapped == 2L }),
				_                              => tb
					.Select(r => new { r.Id, Result = ApiMappedLevel.High != (ApiMappedLevel)r.Mapped }),
			};

			AssertQuery(query);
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
			using var tb = db.CreateLocalTable(NullableGenderCastRow.Data);

			// Male is the literal arm's value too: rows reach it only if that arm is compared in Gender's terms.
			var gender = ApiGender.Male;

			var query = coalesce
				? tb
					.Where(r => ((ApiGender?)r.Gender ?? ApiGender.Male) == gender)
					.Select(r => r.Id)
				: db.Person
					.Where(p => (p.ID > 2 ? (ApiGender)p.Gender : ApiGender.Male) == gender)
					.Select(p => p.ID);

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
		public void DirectEnumCastComparedWithValueMarker([DataSources] string context, [Values] bool constant, [Values] bool inList, [Values] bool literal)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api = ApiGender.Female;

			// Over a literal, Sql.Parameter still has to send a parameter.
			var query = (constant, inList, literal) switch
			{
				(true,  true,  false) => db.Person.Where(p => new[] { Sql.Constant(api) }.Contains((ApiGender)p.Gender)),
				(true,  false, false) => db.Person.Where(p => (ApiGender)p.Gender == Sql.Constant(api)),
				(false, true,  false) => db.Person.Where(p => new[] { Sql.Parameter(api) }.Contains((ApiGender)p.Gender)),
				(false, false, false) => db.Person.Where(p => (ApiGender)p.Gender == Sql.Parameter(api)),
				(true,  true,  true)  => db.Person.Where(p => new[] { Sql.Constant(ApiGender.Female) }.Contains((ApiGender)p.Gender)),
				(true,  false, true)  => db.Person.Where(p => (ApiGender)p.Gender == Sql.Constant(ApiGender.Female)),
				(false, true,  true)  => db.Person.Where(p => new[] { Sql.Parameter(ApiGender.Female) }.Contains((ApiGender)p.Gender)),
				_                     => db.Person.Where(p => (ApiGender)p.Gender == Sql.Parameter(ApiGender.Female)),
			};

			AssertQuery(query);

			var sql = query.ToSqlQuery();

			if (constant)
				sql.Parameters.ShouldBeEmpty();
			else if (!context.IsAnyOf(TestProvName.AllClickHouse))
				sql.Parameters.ShouldNotBeEmpty();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void DirectEnumCastComparedWithValueMarkerOverInt([DataSources] string context, [Values] bool constant, [Values] bool inList, [Values] bool literal)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			// The marker holds an int; the enum cast is outside it.
			var value = (int)ApiGender.Female;

			var query = (constant, inList, literal) switch
			{
				(true,  true,  false) => db.Person.Where(p => new[] { (ApiGender)Sql.Constant(value) }.Contains((ApiGender)p.Gender)),
				(true,  false, false) => db.Person.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Constant(value)),
				(false, true,  false) => db.Person.Where(p => new[] { (ApiGender)Sql.Parameter(value) }.Contains((ApiGender)p.Gender)),
				(false, false, false) => db.Person.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Parameter(value)),
				(true,  true,  true)  => db.Person.Where(p => new[] { (ApiGender)Sql.Constant(1) }.Contains((ApiGender)p.Gender)),
				(true,  false, true)  => db.Person.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Constant(1)),
				(false, true,  true)  => db.Person.Where(p => new[] { (ApiGender)Sql.Parameter(1) }.Contains((ApiGender)p.Gender)),
				_                     => db.Person.Where(p => (ApiGender)p.Gender == (ApiGender)Sql.Parameter(1)),
			};

			AssertQuery(query);

			var sql = query.ToSqlQuery();

			if (constant)
				sql.Parameters.ShouldBeEmpty();
			else if (!context.IsAnyOf(TestProvName.AllClickHouse))
				sql.Parameters.ShouldNotBeEmpty();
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

		static MappingSchema CreateApiAndShuffledGenderSchema()
		{
			var ms = CreateApiGenderSchema();

			ms.SetDefaultFromEnumType(typeof(ShuffledGender), typeof(Gender));

			new FluentMappingBuilder(ms)
				.Entity<ConvertedGenderRow>()
					.Property(e => e.Gender)
						.HasDataType(DataType.VarChar)
						.HasLength(20)
						.HasConversion(v => v.ToString(), v => Enum.Parse<Gender>(v))
				.Build();

			return ms;
		}

		static readonly ConvertedGenderRow[] ConvertedGenderData =
		[
			new () { Id = 1, Gender = Gender.Male   },
			new () { Id = 2, Gender = Gender.Female },
			new () { Id = 3, Gender = Gender.Female },
			new () { Id = 4, Gender = Gender.Other  },
		];

		public enum ConditionalSelectShape
		{
			Projected,
			Mirrored,
			Nullable,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void ProjectedEnumCastConditionalSelect([DataSources] string context, [Values] ConditionalSelectShape shape)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());
			using var tb = db.CreateLocalTable(NullableGenderCastRow.Data);

			var api = ApiGender.Female;

			void AssertWithSecondValue<T>(IQueryable<T> query)
			{
				AssertQuery(query);

				api = ApiGender.Male;

				AssertQuery(query);
			}

			var projected = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// The CASE is read back as ApiGender, so its column arm and its client arm are both read in Gender's terms.
			switch (shape)
			{
				case ConditionalSelectShape.Projected:
					AssertWithSecondValue(projected
						.Select(p => new { p.ID, Result = p.Gender == api ? ApiGender.Other : p.Gender }));
					break;
				case ConditionalSelectShape.Mirrored:
					AssertWithSecondValue(projected
						.Select(p => new { p.ID, Result = p.Gender != api ? p.Gender : ApiGender.Other }));
					break;
				default:
					AssertWithSecondValue(tb
						.Select(r => new { r.Id, Gender = (ApiGender?)r.Gender })
						.Select(r => new { r.Id, Result = r.Gender == api ? null : r.Gender }));
					break;
			}
		}

		public enum ConditionalArmShape
		{
			Direct,
			Distinct,
			LiteralArm,
			NullableArm,
			Mirrored,
			Nested,
			Shuffled,
			CoalesceDistinct,
			ProjectedCoalesceDistinct,
			NestedCoalesceDistinct,
			UndefinedLiteral,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastConditionalArmComparedWithParameter([DataSources] string context, [Values] ConditionalArmShape shape)
		{
			using var db = GetDataContext(context, CreateApiAndShuffledGenderSchema());
			using var tb = db.CreateLocalTable(NullableGenderCastRow.Data);

			var        api          = ApiGender.Female;
			var        other        = ApiGender.Male;
			var        shuffled     = ShuffledGender.Female;
			ApiGender? nullable     = ApiGender.Female;

			// A client arm beside the cast is compared in Gender's terms, as the cast is.
			var query = shape switch
			{
				ConditionalArmShape.Direct      => db.Person
					.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : api })
					.Where(p => p.Gender == api)
					.Select(p => p.ID),
				ConditionalArmShape.Distinct    => db.Person
					.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : api })
					.Distinct()
					.Where(p => p.Gender == api)
					.Select(p => p.ID),
				ConditionalArmShape.LiteralArm  => db.Person
					.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : ApiGender.Female })
					.Distinct()
					.Where(p => p.Gender == api)
					.Select(p => p.ID),
				ConditionalArmShape.NullableArm => tb
					.Select(r => new { r.Id, Gender = r.Id > 1 ? (ApiGender?)r.Gender : nullable })
					.Where(r => r.Gender == api)
					.Select(r => r.Id),
				ConditionalArmShape.Mirrored    => db.Person
					.Select(p => new { p.ID, Gender = p.ID > 2 ? api : (ApiGender)p.Gender })
					.Where(p => p.Gender == api)
					.Select(p => p.ID),
				ConditionalArmShape.Nested      => db.Person
					.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : p.ID > 1 ? api : other })
					.Where(p => p.Gender == api)
					.Select(p => p.ID),
				// ?? is the conditional it stands for: behind Distinct its client arm is a column of the derived table too.
				ConditionalArmShape.CoalesceDistinct => tb
					.Select(r => new { r.Id, Gender = (ApiGender?)r.Gender ?? api })
					.Distinct()
					.Where(r => r.Gender == api)
					.Select(r => r.Id),
				ConditionalArmShape.ProjectedCoalesceDistinct => tb
					.Select(r => new { r.Id, Gender = (ApiGender?)r.Gender })
					.Select(r => new { r.Id, Gender = r.Gender ?? api })
					.Distinct()
					.Where(r => r.Gender == api)
					.Select(r => r.Id),
				ConditionalArmShape.NestedCoalesceDistinct => tb
					.Select(r => new { r.Id, Gender = (ApiGender?)r.Gender ?? (ApiGender?)r.Gender ?? api })
					.Distinct()
					.Where(r => r.Gender == api)
					.Select(r => r.Id),
				// Gender has no member 99: compared, the arm is that number in Gender's terms, equal to no stored value.
				ConditionalArmShape.UndefinedLiteral => db.Person
					.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : (ApiGender)99 })
					.Where(p => p.Gender == api)
					.Select(p => p.ID),
				_                               => db.Person
					.Select(p => new { p.ID, Gender = p.ID > 2 ? (ShuffledGender)p.Gender : shuffled })
					.Where(p => p.Gender == shuffled)
					.Select(p => p.ID),
			};

			AssertQuery(query);

			api      = ApiGender.Male;
			other    = ApiGender.Female;
			shuffled = ShuffledGender.Other;
			nullable = ApiGender.Male;

			AssertQuery(query);
		}

		public enum ConditionalArmReadShape
		{
			Column,
			ConvertedColumn,
			WideValue,
			UnmappedLiteral,
			DistinctColumn,
			DistinctConvertedColumn,
			ConcatColumn,
			ConcatConvertedColumn,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastConditionalArmReadBack([DataSources] string context, [Values] ConditionalArmReadShape shape)
		{
			var ms = CreateApiAndShuffledGenderSchema();

			ms.SetDefaultFromEnumType(typeof(WideGender), typeof(Gender));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(ConvertedGenderData);

			var api  = ApiGender.Female;
			var wide = (WideGender)0x1_0000_0001L;

			void AssertWithSecondValue<T>(IQueryable<T> query)
			{
				AssertQuery(query);

				api  = ApiGender.Other;
				wide = WideGender.Other;

				AssertQuery(query);
			}

			// A terminal projection keeps the client conditional over the column, as on head: each arm is read as it is written.
			switch (shape)
			{
				case ConditionalArmReadShape.Column:
					AssertWithSecondValue(db.Person
						.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : api }));
					break;
				case ConditionalArmReadShape.ConvertedColumn:
					AssertWithSecondValue(tb
						.Select(r => new { r.Id, Gender = r.Id > 2 ? (ApiGender)r.Gender : api }));
					break;
				case ConditionalArmReadShape.WideValue:
					AssertWithSecondValue(db.Person
						.Select(p => new { p.ID, Gender = p.ID > 2 ? (WideGender)p.Gender : wide }));
					break;
				// Behind Distinct or Concat the projection is SQL: the conditional is one CASE in the column's terms, read back as it.
				case ConditionalArmReadShape.DistinctColumn:
					AssertWithSecondValue(db.Person
						.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : api })
						.Distinct());
					break;
				case ConditionalArmReadShape.DistinctConvertedColumn:
					AssertWithSecondValue(tb
						.Select(r => new { r.Id, Gender = r.Id > 2 ? (ApiGender)r.Gender : api })
						.Distinct());
					break;
				case ConditionalArmReadShape.ConcatColumn:
					AssertWithSecondValue(db.Person
						.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : api })
						.Concat(db.Person
							.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : api })));
					break;
				case ConditionalArmReadShape.ConcatConvertedColumn:
					AssertWithSecondValue(tb
						.Select(r => new { r.Id, Gender = r.Id > 2 ? (ApiGender)r.Gender : api })
						.Concat(tb
							.Select(r => new { r.Id, Gender = r.Id > 2 ? (ApiGender)r.Gender : api })));
					break;
				default:
					AssertQuery(db.Person
						.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : (ApiGender)99 }));
					break;
			}
		}

		sealed record GenderKey(int Id, ApiGender Gender);

		public enum CompositeKeyShape
		{
			Join,
			ProjectedJoin,
			EqualsObject,
			Reversed,
			NullableMember,
			Shuffled,
			Converted,
			Tuple,
			TupleConstructor,
			Record,
			Nested,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastCompositeKey([DataSources] string context, [Values] CompositeKeyShape shape)
		{
			using var db        = GetDataContext(context, CreateApiAndShuffledGenderSchema());
			using var nullables = db.CreateLocalTable(NullableGenderCastRow.Data);
			using var converted = db.CreateLocalTable(ConvertedGenderData);

			var        api      = ApiGender.Female;
			var        shuffled = ShuffledGender.Female;
			ApiGender? nullable = ApiGender.Female;

			var projected = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// The client member is written in the terms of the cast it is paired with.
			var query = shape switch
			{
				CompositeKeyShape.Join             =>
					from p in db.Person
					join r in db.Person on new { p.ID, Gender = (ApiGender)p.Gender } equals new { r.ID, Gender = api }
					select p.ID,
				CompositeKeyShape.ProjectedJoin    =>
					from p in projected
					join r in db.Person on new { p.ID, p.Gender } equals new { r.ID, Gender = api }
					select p.ID,
				CompositeKeyShape.EqualsObject     => db.Person
					.Where(p => new { p.ID, Gender = (ApiGender)p.Gender }.Equals(new { ID = 3, Gender = api }))
					.Select(p => p.ID),
				CompositeKeyShape.Reversed         =>
					from r in db.Person
					join p in db.Person on new { r.ID, Gender = api } equals new { p.ID, Gender = (ApiGender)p.Gender }
					select p.ID,
				CompositeKeyShape.NullableMember   =>
					from p in nullables
					join r in nullables on new { p.Id, Gender = (ApiGender?)p.Gender } equals new { r.Id, Gender = nullable }
					select p.Id,
				CompositeKeyShape.Shuffled         =>
					from p in db.Person
					join r in db.Person on new { p.ID, Gender = (ShuffledGender)p.Gender } equals new { r.ID, Gender = shuffled }
					select p.ID,
				CompositeKeyShape.Converted        =>
					from p in converted
					join r in converted on new { p.Id, Gender = (ApiGender)p.Gender } equals new { r.Id, Gender = api }
					select p.Id,
				CompositeKeyShape.Tuple            =>
					from p in db.Person
					join r in db.Person on Tuple.Create(p.ID, (ApiGender)p.Gender) equals Tuple.Create(r.ID, api)
					select p.ID,
				CompositeKeyShape.TupleConstructor =>
					from p in db.Person
					join r in db.Person on new Tuple<int, ApiGender>(p.ID, (ApiGender)p.Gender) equals new Tuple<int, ApiGender>(r.ID, api)
					select p.ID,
				CompositeKeyShape.Record           =>
					from p in db.Person
					join r in db.Person on new GenderKey(p.ID, (ApiGender)p.Gender) equals new GenderKey(r.ID, api)
					select p.ID,
				_                                  =>
					from p in db.Person
					join r in db.Person on new { Key = new { p.ID, Gender = (ApiGender)p.Gender } } equals new { Key = new { r.ID, Gender = api } }
					select p.ID,
			};

			AssertQuery(query);

			api      = ApiGender.Male;
			shuffled = ShuffledGender.Other;
			nullable = ApiGender.Male;

			AssertQuery(query);
		}

		public enum BoxedListShape
		{
			Direct,
			Projected,
			Literal,
			ClientItem,
			Shuffled,
			NullableValue,
			NullableItem,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastSearchesBoxedObjectList([DataSources] string context, [Values] BoxedListShape shape)
		{
			using var db = GetDataContext(context, CreateApiAndShuffledGenderSchema());
			using var tb = db.CreateLocalTable(NullableGenderCastRow.Data);

			var        api      = ApiGender.Female;
			var        shuffled = ShuffledGender.Female;
			ApiGender? nullable = ApiGender.Female;

			// The list holds the cast, so the searched value is written in Gender's terms.
			var query = shape switch
			{
				BoxedListShape.Direct        => db.Person
					.Where(p => new object[] { (ApiGender)p.Gender }.Contains(api))
					.Select(p => p.ID),
				BoxedListShape.Projected     => db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Where(p => new object[] { p.Gender }.Contains(api))
					.Select(p => p.ID),
				BoxedListShape.Literal       => db.Person
					.Where(p => new object[] { (ApiGender)p.Gender }.Contains(ApiGender.Female))
					.Select(p => p.ID),
				BoxedListShape.ClientItem    => db.Person
					.Where(p => new object[] { (ApiGender)p.Gender, ApiGender.Male }.Contains(api))
					.Select(p => p.ID),
				BoxedListShape.Shuffled      => db.Person
					.Where(p => new object[] { (ShuffledGender)p.Gender }.Contains(shuffled))
					.Select(p => p.ID),
				BoxedListShape.NullableValue => db.Person
					.Where(p => new object[] { (ApiGender)p.Gender }.Contains(nullable))
					.Select(p => p.ID),
				_                            => tb
					.Where(r => new object?[] { (ApiGender?)r.Gender }.Contains(api))
					.Select(r => r.Id),
			};

			AssertQuery(query);

			api      = ApiGender.Male;
			shuffled = ShuffledGender.Other;
			nullable = ApiGender.Male;

			AssertQuery(query);
		}

		public enum ToStringShape
		{
			Filter,
			ProjectedFilter,
			Concat,
			GroupKey,
			Selected,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastToString([DataSources] string context, [Values] ToStringShape shape)
		{
			using var db = GetDataContext(context, CreateApiAndShuffledGenderSchema());

			// ShuffledGender's names are not Gender's at the same number: (ShuffledGender)Gender.Male is Female.
			var name = nameof(ShuffledGender.Female);

			void AssertWithSecondValue<T>(IQueryable<T> query)
			{
				AssertQuery(query);

				name = nameof(ShuffledGender.Other);

				AssertQuery(query);
			}

			switch (shape)
			{
				case ToStringShape.Filter:
					AssertWithSecondValue(db.Person
						.Where(p => ((ShuffledGender)p.Gender).ToString() == name)
						.Select(p => p.ID));
					break;
				case ToStringShape.ProjectedFilter:
					AssertWithSecondValue(db.Person
						.Select(p => new { p.ID, Gender = (ShuffledGender)p.Gender })
						.Where(p => p.Gender.ToString() == name)
						.Select(p => p.ID));
					break;
				case ToStringShape.Concat:
					AssertWithSecondValue(db.Person
						.Where(p => "!" + ((ShuffledGender)p.Gender).ToString() == "!" + name)
						.Select(p => p.ID));
					break;
				case ToStringShape.GroupKey:
					AssertQuery(db.Person
						.GroupBy(p => ((ShuffledGender)p.Gender).ToString())
						.Select(g => new { g.Key, Count = g.Count() }));
					break;
				default:
					AssertQuery(db.Person
						.Select(p => new { p.ID, Name = ((ShuffledGender)p.Gender).ToString() }));
					break;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastConcatWithClientBranch([DataSources] string context, [Values] bool filtered)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api = ApiGender.Female;

			var merged = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
				.Select(p => p.Gender)
				.Concat(db.Person
					.Where(p => p.ID == 1)
					.Select(p => api));

			if (filtered)
			{
				var query = merged
					.Where(g => g == api);

				// One column holds Gender's values and ApiGender's: a filter over it cannot be written in either.
				Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}
			else
			{
				AssertQuery(merged);

				api = ApiGender.Male;

				AssertQuery(merged);
			}
		}

		enum WideGender : long
		{
			Male,
			Female,
			Unknown,
			Other,
		}

		public enum WideValueShape
		{
			Parameter,
			Literal,
			InlineList,
			List,
			Projected,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredWideEnumValueOutOfRangeThrows([DataSources] string context, [Values] WideValueShape shape)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(WideGender), typeof(Gender));

			using var db = GetDataContext(context, ms);

			// Outside int the value has no Gender; C#'s cast would truncate it to Female.
			var wide = (WideGender)0x1_0000_0001L;
			var list = new List<WideGender> { wide };

			var overflow = string.Format(
				System.Globalization.CultureInfo.InvariantCulture,
				LinqToDB.Internal.Common.ErrorHelper.Error_CannotConvertValue,
				"4294967297",
				"Tests.Linq.EnumMappingTests+WideGender",
				"Tests.Model.Gender");

			var query = shape switch
			{
				WideValueShape.Parameter  => db.Person
					.Where(p => (WideGender)p.Gender == wide)
					.Select(p => p.ID),
				WideValueShape.Literal    => db.Person
					.Where(p => (WideGender)p.Gender == (WideGender)0x1_0000_0001L)
					.Select(p => p.ID),
				WideValueShape.InlineList => db.Person
					.Where(p => new[] { wide, WideGender.Male }.Contains((WideGender)p.Gender))
					.Select(p => p.ID),
				WideValueShape.List       => db.Person
					.Where(p => list.Contains((WideGender)p.Gender))
					.Select(p => p.ID),
				_                         => db.Person
					.Select(p => new { p.ID, Gender = (WideGender)p.Gender })
					.Where(p => p.Gender == wide)
					.Select(p => p.ID),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.EqualTo(overflow));

			if (shape == WideValueShape.Literal)
				return;

			// The value is checked per execution: in range, the same query is answered, and out of range refused again.
			wide    = WideGender.Female;
			list[0] = WideGender.Female;

			AssertQuery(query);

			wide    = (WideGender)0x1_0000_0001L;
			list[0] = wide;

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBConvertException>().With.Message.EqualTo(overflow));
		}

		public enum NumberReadShape
		{
			Direct,
			Projected,
			Arithmetic,
			List,
			IntColumn,
			IntSubquery,
			IntStoredToString,
			LongOrdering,
			ByteOrdering,
			DoubleOrdering,
			Fraction,
			WideNumber,
			FractionLeft,
			WideNumberLeft,
			EnumArithmetic,
			LongArithmetic,
			LongBits,
			LongBitsLeft,
			DoubleBits,
			ByteArithmetic,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastReadAsNumberThrows([DataSources] string context, [Values] NumberReadShape shape)
		{
			var ms = CreateApiGenderSchema();

			ms.SetDefaultFromEnumType(typeof(ApiLevel), typeof(StoredLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(StoredLevelRow.Data);

			var one = 1;

			var projected = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// Gender stores 'M' and 'F', and StoredLevel its numbers: neither column holds the text or number C# reads off the cast.
			var query = shape switch
			{
				NumberReadShape.Direct         => db.Person
					.Where(p => (int)(ApiGender)p.Gender == one)
					.Select(p => p.ID),
				NumberReadShape.Projected      => projected
					.Where(p => (int)p.Gender == one)
					.Select(p => p.ID),
				NumberReadShape.Arithmetic     => projected
					.Where(p => (int)p.Gender + 1 == 2)
					.Select(p => p.ID),
				NumberReadShape.List           => projected
					.Where(p => new[] { one }.Contains((int)p.Gender))
					.Select(p => p.ID),
				NumberReadShape.IntColumn      =>
					from p in db.Person
					from r in db.Person
					where (ApiGender)p.Gender == (ApiGender)r.ID
					select p.ID * 10 + r.ID,
				NumberReadShape.IntSubquery    => db.Person
					.Where(p => db.Person
						.Select(r => (ApiGender)r.ID)
						.Contains((ApiGender)p.Gender))
					.Select(p => p.ID),
				NumberReadShape.LongOrdering   => db.Person
					.Where(p => (long)(ApiGender)p.Gender > 0L)
					.Select(p => p.ID),
				NumberReadShape.ByteOrdering   => db.Person
					.Where(p => (byte)(ApiGender)p.Gender > 0)
					.Select(p => p.ID),
				NumberReadShape.DoubleOrdering => projected
					.Where(p => (double)p.Gender > 0.0)
					.Select(p => p.ID),
				NumberReadShape.Fraction       => projected
					.Where(p => (double)p.Gender == 1.4)
					.Select(p => p.ID),
				NumberReadShape.WideNumber     => projected
					.Where(p => (long)p.Gender == 0x1_0000_0001L)
					.Select(p => p.ID),
				NumberReadShape.FractionLeft   => projected
					.Where(p => 1.4 == (double)p.Gender)
					.Select(p => p.ID),
				NumberReadShape.WideNumberLeft => projected
					.Where(p => 0x1_0000_0001L == (long)p.Gender)
					.Select(p => p.ID),
				NumberReadShape.EnumArithmetic => db.Person
					.Where(p => (ApiGender)p.Gender + 1 == ApiGender.Female)
					.Select(p => p.ID),
				NumberReadShape.LongArithmetic => db.Person
					.Where(p => (long)((ApiGender)p.Gender + 1) == 1L)
					.Select(p => p.ID),
				NumberReadShape.LongBits       => db.Person
					.Where(p => (long)((ApiGender)p.Gender & ApiGender.Female) == 1L)
					.Select(p => p.ID),
				NumberReadShape.LongBitsLeft   => projected
					.Where(p => 1L == (long)(p.Gender & ApiGender.Female))
					.Select(p => p.ID),
				NumberReadShape.DoubleBits     => projected
					.Where(p => (double)(p.Gender | ApiGender.Female) == 1.0)
					.Select(p => p.ID),
				NumberReadShape.ByteArithmetic => db.Person
					.Where(p => (byte)((ApiGender)p.Gender + 1) == 1)
					.Select(p => p.ID),
				_                              => tb
					.Where(r => ((ApiLevel)r.Level).ToString() == nameof(ApiLevel.High))
					.Select(r => r.Id),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		public enum NumberLiteralShape
		{
			IntStored,
			Int,
			Long,
			Byte,
			Double,
			LongBits,
			NullableLong,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastComparedWithNumber([DataSources] string context, [Values] NumberLiteralShape shape)
		{
			var ms = CreateApiGenderSchema();

			ms.SetDefaultFromEnumType(typeof(ApiLevel), typeof(StoredLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(StoredLevelRow.Data);
			using var nb = db.CreateLocalTable(NullableGenderCastRow.Data);

			var one = 1;

			var projected = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// A literal is read as the enum member it numbers, and StoredLevel stores ApiLevel's numbers: both are answered.
			var query = shape switch
			{
				NumberLiteralShape.IntStored    => tb
					.Select(r => new { r.Id, Level = (ApiLevel)r.Level })
					.Where(r => (int)r.Level == one)
					.Select(r => r.Id),
				NumberLiteralShape.Int          => projected
					.Where(p => (int)p.Gender == 1)
					.Select(p => p.ID),
				NumberLiteralShape.Long         => projected
					.Where(p => (long)p.Gender == 1L)
					.Select(p => p.ID),
				NumberLiteralShape.Byte         => projected
					.Where(p => (byte)p.Gender == 1)
					.Select(p => p.ID),
				NumberLiteralShape.LongBits     => tb
					.Where(r => (long)((ApiLevel)r.Level & ApiLevel.High) == 2L)
					.Select(r => r.Id),
				NumberLiteralShape.NullableLong =>
					from r in nb
					from p in db.Person
					where (long?)(ApiGender?)r.Gender == (long?)(ApiGender)p.Gender
					select r.Id * 10 + p.ID,
				_                               => projected
					.Where(p => (double)p.Gender == 1.0)
					.Select(p => p.ID),
			};

			AssertQuery(query);

			one = 2;

			AssertQuery(query);
		}

		public enum CastNumberShape
		{
			Direct,
			Projected,
			Shuffled,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastComparedWithCastNumber([DataSources] string context, [Values] CastNumberShape shape)
		{
			using var db = GetDataContext(context, CreateApiAndShuffledGenderSchema());

			var number = 1;

			// (ApiGender)number is a client value of the enum, written in the terms of the cast it meets.
			var query = shape switch
			{
				CastNumberShape.Direct    => db.Person
					.Where(p => (ApiGender)p.Gender == (ApiGender)number)
					.Select(p => p.ID),
				CastNumberShape.Projected => db.Person
					.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
					.Where(p => p.Gender == (ApiGender)number)
					.Select(p => p.ID),
				_                         => db.Person
					.Select(p => new { p.ID, Gender = (ShuffledGender)p.Gender })
					.Where(p => p.Gender == (ShuffledGender)number)
					.Select(p => p.ID),
			};

			AssertQuery(query);

			number = 0;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		[ThrowsRequiresCorrelatedSubquery(simple: true, AlsoWhenParameter = "except", AlsoWhenValue = true)]
		public void RegisteredIntEnumSetOperationWithClientBranch([DataSources] string context, [Values] bool except)
		{
			// Jet answers "Query is too complex" for a parameter projected through UNION ALL and filtered outside, as SelectedEnumParameterConcatCompared excludes it.
			if (!except && context.IsAnyOf(TestProvName.AllAccessJet))
				Assert.Ignore("Jet answers \"Query is too complex\" for a parameter projected through UNION ALL and filtered outside.");

			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiLevel), typeof(StoredLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(StoredLevelRow.Data);

			var level = ApiLevel.Low;

			var cast = tb
				.Select(r => new { r.Id, Level = (ApiLevel)r.Level })
				.Select(r => r.Level);

			var client = tb
				.Where(r => r.Id == 1)
				.Select(r => level);

			// StoredLevel stores the numbers ApiLevel has, so both branches hold one representation.
			var query = except
				? cast.Except(client)
				: cast
					.Concat(client)
					.Where(l => l == level);

			AssertQuery(query);

			level = ApiLevel.High;

			AssertQuery(query);
		}

		enum NamedLevel
		{
			None,
			Low,
			High,
		}

		enum ApiNamedLevel
		{
			None,
			Low,
			High,
		}

		[Table]
		sealed class NamedLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public NamedLevel Level { get; set; }

			public static readonly NamedLevelRow[] Data =
			[
				new () { Id = 1, Level = NamedLevel.Low  },
				new () { Id = 2, Level = NamedLevel.High },
				new () { Id = 3, Level = NamedLevel.Low  },
				new () { Id = 4, Level = NamedLevel.None },
			];
		}

		static MappingSchema CreateNamedLevelSchema()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(NamedLevel),    typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiNamedLevel), typeof(NamedLevel));

			return ms;
		}

		public enum NameStoredShape
		{
			Projected,
			Named,
			Selected,
			Literal,
			NullableLiteral,
			NullableLiteralProjected,
			NullableLiteralList,
			ConditionalSelected,
			ConditionalDistinct,
			ConditionalConcat,
			ProjectedConditionalSelected,
			Mirrored,
			MirroredLiteral,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNameStoredColumn([DataSources] string context, [Values] NameStoredShape shape)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedLevelRow.Data);

			var level = ApiNamedLevel.Low;
			var name  = nameof(ApiNamedLevel.High);

			void AssertWithSecondValue<T>(IQueryable<T> query)
			{
				AssertQuery(query);

				level = ApiNamedLevel.High;
				name  = nameof(ApiNamedLevel.Low);

				AssertQuery(query);
			}

			// NamedLevel is stored by name, which ApiNamedLevel's members share.
			switch (shape)
			{
				case NameStoredShape.Projected:
					AssertWithSecondValue(tb
						.Select(r => new { r.Id, Level = (ApiNamedLevel)r.Level })
						.Where(r => r.Level == level)
						.Select(r => r.Id));
					break;
				case NameStoredShape.Named:
					AssertWithSecondValue(tb
						.Where(r => ((ApiNamedLevel)r.Level).ToString() == name)
						.Select(r => r.Id));
					break;
				// A literal is not null: it is written as the column's NamedLevel, not lifted to NamedLevel?.
				case NameStoredShape.Literal:
					AssertQuery(tb
						.Where(r => (ApiNamedLevel)r.Level == ApiNamedLevel.Low)
						.Select(r => r.Id));
					break;
				case NameStoredShape.NullableLiteral:
					AssertQuery(tb
						.Where(r => (ApiNamedLevel?)r.Level == ApiNamedLevel.Low)
						.Select(r => r.Id));
					break;
				case NameStoredShape.NullableLiteralProjected:
					AssertQuery(tb
						.Select(r => new { r.Id, Level = (ApiNamedLevel?)r.Level })
						.Where(r => r.Level == ApiNamedLevel.Low)
						.Select(r => r.Id));
					break;
				case NameStoredShape.NullableLiteralList:
					AssertQuery(tb
						.Where(r => new ApiNamedLevel?[] { ApiNamedLevel.Low }.Contains((ApiNamedLevel?)r.Level))
						.Select(r => r.Id));
					break;
				// Read back, the conditional stays a client one over the column, as on head.
				case NameStoredShape.ConditionalSelected:
					AssertQuery(tb
						.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.Low }));
					break;
				// A NamedLevel? arm cannot share a CASE with the name-stored column: behind Distinct, Concat or a projected cast the
				// conditional keeps the build it has on head.
				case NameStoredShape.ConditionalDistinct:
					AssertQuery(tb
						.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.Low })
						.Distinct());
					break;
				case NameStoredShape.ConditionalConcat:
					AssertQuery(tb
						.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.Low })
						.Concat(tb
							.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.Low })));
					break;
				case NameStoredShape.ProjectedConditionalSelected:
					AssertQuery(tb
						.Select(r => new { r.Id, Level = (ApiNamedLevel?)r.Level })
						.Select(r => new { r.Id, Level = r.Id > 2 ? r.Level : ApiNamedLevel.Low }));
					break;
				case NameStoredShape.Mirrored:
					AssertWithSecondValue(tb
						.Where(r => new[] { (ApiNamedLevel)r.Level }.Contains(level))
						.Select(r => r.Id));
					break;
				case NameStoredShape.MirroredLiteral:
					AssertQuery(tb
						.Where(r => new[] { (ApiNamedLevel)r.Level }.Contains(ApiNamedLevel.Low))
						.Select(r => r.Id));
					break;
				default:
					AssertQuery(tb
						.Select(r => new { r.Id, Level = (ApiNamedLevel)r.Level }));
					break;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastNestedUnmappedLiteralDistinct(
			// SQLite.MS only: the client arms are one column of the derived table, a text and a number. On master too, DuckDB refuses it,
			// and System.Data.SQLite returns the 99 as a text that cannot be read as Gender.
			[IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var api = ApiGender.Female;

			// Gender cannot name 99, so the conditional is not rebuilt as one CASE in Gender's terms.
			AssertQuery(db.Person
				.Select(p => new { p.ID, Gender = p.ID > 2 ? (ApiGender)p.Gender : p.ID > 1 ? (ApiGender)99 : api })
				.Distinct());
		}

		[Table("NullableNamedLevelRow")]
		sealed class NullableNamedLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public NamedLevel? Level { get; set; }
		}

		// NamedLevel? has no name default, so its column holds the number as text.
		[Table("NullableNamedLevelRow")]
		sealed class NullableNamedLevelStoredRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public string? Level { get; set; }

			public static readonly NullableNamedLevelStoredRow[] Data =
			[
				new () { Id = 1, Level = "1" },
				new () { Id = 2 },
				new () { Id = 3, Level = "1" },
				new () { Id = 4, Level = "2" },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNullableNameStoredColumnConditional([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			// Filled through a text column: a remote insert of a NamedLevel? value sends the int, which PostgreSQL rejects.
			using var _ = db.CreateLocalTable(NullableNamedLevelStoredRow.Data);

			var            tb    = db.GetTable<NullableNamedLevelRow>();
			ApiNamedLevel? level = ApiNamedLevel.Low;

			// The column holds the number as text: the literal arm cannot share a CASE with it. Read, the conditional keeps the build it
			// had; compared, it is refused.
			AssertQuery(tb
				.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.High })
				.Distinct());

			AssertQuery(tb
				.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiNamedLevel)r.Level!.Value : ApiNamedLevel.High })
				.Distinct());

			Assert.That(
				() => tb
					.Where(r => (r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.High) == level)
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

			Assert.That(
				() => tb
					.Where(r => (r.Id > 2 ? (ApiNamedLevel)r.Level!.Value : ApiNamedLevel.High) == level)
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		public enum NullableNameStoredShape
		{
			Parameter,
			Cast,
			Literal,
			LiteralNotEqual,
			LiteralList,
			CapturedList,
			Mirrored,
			Projected,
			ProjectedLiteral,
			ProjectedCastNumber,
			CompositeKey,
			ProjectedCompositeKey,
		}

		// The NamedLevel? column holds the number, and a NamedLevel value beside it is written by name: r.Level.Value == NamedLevel.Low
		// finds nothing without any registration. The registered cast over it is refused instead.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNullableNameStoredColumnValueThrows([DataSources] string context, [Values] NullableNameStoredShape shape)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var _  = db.CreateLocalTable(NullableNamedLevelStoredRow.Data);

			var level  = ApiNamedLevel.Low;
			var number = (int)ApiNamedLevel.Low;
			var levels = new List<ApiNamedLevel> { ApiNamedLevel.Low };
			var tb     = db.GetTable<NullableNamedLevelRow>();

			var query = shape switch
			{
				NullableNameStoredShape.Parameter             => tb.Where(r => (ApiNamedLevel)r.Level!.Value == level),
				NullableNameStoredShape.Cast                  => tb.Where(r => (ApiNamedLevel)r.Level! == level),
				NullableNameStoredShape.Literal               => tb.Where(r => (ApiNamedLevel)r.Level!.Value == ApiNamedLevel.Low),
				NullableNameStoredShape.LiteralNotEqual       => tb.Where(r => (ApiNamedLevel)r.Level!.Value != ApiNamedLevel.Low),
				NullableNameStoredShape.LiteralList           => tb.Where(r => new[] { ApiNamedLevel.Low, ApiNamedLevel.High }.Contains((ApiNamedLevel)r.Level!.Value)),
				NullableNameStoredShape.CapturedList          => tb.Where(r => levels.Contains((ApiNamedLevel)r.Level!.Value)),
				NullableNameStoredShape.Mirrored              => tb.Where(r => new[] { (ApiNamedLevel)r.Level!.Value }.Contains(level)),
				NullableNameStoredShape.Projected             => tb
					.Select(r => new { Row = r, Level = (ApiNamedLevel)r.Level!.Value })
					.Where(r => r.Level == level)
					.Select(r => r.Row),
				NullableNameStoredShape.ProjectedLiteral      => tb
					.Select(r => new { Row = r, Level = (ApiNamedLevel)r.Level!.Value })
					.Where(r => r.Level == ApiNamedLevel.Low)
					.Select(r => r.Row),
				NullableNameStoredShape.ProjectedCastNumber   => tb
					.Select(r => new { Row = r, Level = (ApiNamedLevel)r.Level!.Value })
					.Where(r => r.Level == (ApiNamedLevel)number)
					.Select(r => r.Row),
				NullableNameStoredShape.CompositeKey          => tb.Where(r => new { r.Id, Level = (ApiNamedLevel)r.Level!.Value }.Equals(new { Id = 3, Level = level })),
				NullableNameStoredShape.ProjectedCompositeKey => tb
					.Select(r => new { Row = r, Key = new { r.Id, Level = (ApiNamedLevel)r.Level!.Value } })
					.Where(r => r.Key.Equals(new { Id = 3, Level = level }))
					.Select(r => r.Row),
				_ => throw new InvalidOperationException(),
			};

			Assert.That(
				() => query.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumColumnsStoredDifferentlyThrows([DataSources] string context)
		{
			using var db    = GetDataContext(context, CreateNamedLevelSchema());
			using var _     = db.CreateLocalTable(NullableNamedLevelStoredRow.Data);
			using var named = db.CreateLocalTable(NamedLevelRow.Data);

			// One column holds the number, the other the name.
			var pairs =
				from r in db.GetTable<NullableNamedLevelRow>()
				from n in named
				where r.Id == n.Id
				select new { r.Id, Number = r.Level, Name = n.Level };

			Assert.That(
				() => pairs
					.Where(p => (ApiNamedLevel?)p.Number == (ApiNamedLevel?)p.Name)
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

			// Selected, the two are read and compared on the client.
			AssertQuery(pairs.Select(p => new { p.Id, Same = (ApiNamedLevel?)p.Number == (ApiNamedLevel?)p.Name }));

			// Two columns that both hold the name are compared as they are.
			AssertQuery(
				from a in named
				from b in named
				where (ApiNamedLevel)a.Level == (ApiNamedLevel)b.Level
				select new { a.Id, Other = b.Id });
		}

		[Table("NamedAndNumberedLevelRow")]
		sealed class NamedAndNumberedLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public NamedLevel Named { get; set; }

			[Column(DataType = DataType.Int32)]
			public NamedLevel? Numbered { get; set; }

			public static readonly NamedAndNumberedLevelRow[] Data =
			[
				new () { Id = 1, Named = NamedLevel.Low,  Numbered = NamedLevel.High },
				new () { Id = 2, Named = NamedLevel.High, Numbered = NamedLevel.Low  },
				new () { Id = 3, Named = NamedLevel.Low,  Numbered = NamedLevel.High },
				new () { Id = 4, Named = NamedLevel.None, Numbered = NamedLevel.Low  },
				new () { Id = 5, Named = NamedLevel.High },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumColumnsStoredDifferentlyTogether([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedAndNumberedLevelRow.Data);

			ApiNamedLevel? level = ApiNamedLevel.High;

			// One CASE cannot hold the number and the name: read behind Distinct, the conditional keeps the build it had.
			AssertQuery(tb
				.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiNamedLevel?)r.Numbered : (ApiNamedLevel?)r.Named })
				.Distinct());

			AssertQuery(tb
				.Select(r => new { r.Id, Level = (ApiNamedLevel?)r.Numbered ?? (ApiNamedLevel?)r.Named })
				.Distinct());

			// Compared, or one list, it is refused whichever column comes first.
			foreach (var query in new[]
			{
				tb.Where(r => (r.Id > 2 ? (ApiNamedLevel?)r.Numbered : (ApiNamedLevel?)r.Named) == level),
				tb.Where(r => (r.Id > 2 ? (ApiNamedLevel?)r.Named : (ApiNamedLevel?)r.Numbered) == level),
				tb.Where(r => ((ApiNamedLevel?)r.Numbered ?? (ApiNamedLevel?)r.Named) == level),
				tb.Where(r => ((ApiNamedLevel?)r.Named ?? (ApiNamedLevel?)r.Numbered) == level),
				tb.Where(r => (r.Id > 3 ? (ApiNamedLevel?)r.Numbered : r.Id > 2 ? (ApiNamedLevel?)r.Named : (ApiNamedLevel?)r.Numbered) == level),
				tb.Where(r => new[] { (ApiNamedLevel?)r.Numbered, (ApiNamedLevel?)r.Named }.Contains(level)),
				tb.Where(r => new[] { (ApiNamedLevel?)r.Named, (ApiNamedLevel?)r.Numbered }.Contains(level)),
				tb.Where(r => new[] { (ApiNamedLevel?)r.Named, null }.Contains((ApiNamedLevel?)r.Numbered)),
				// A number cast to the enum becomes text in SQL.
				tb.Where(r => (ApiNamedLevel?)(r.Id > 2 ? r.Numbered : (NamedLevel?)(short?)r.Numbered) == level),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}

			var projected = tb
				.Select(r => new { r.Id, Row = r, Numbered = (ApiNamedLevel?)r.Numbered, Named = (ApiNamedLevel?)r.Named });

			foreach (var query in new[]
			{
				projected.Where(p => new[] { p.Numbered, p.Named }.Contains(level)),
				projected.Where(p => new[] { p.Named, p.Numbered }.Contains(level)),
				projected.Where(p => new[] { p.Numbered, (ApiNamedLevel?)p.Row.Named }.Contains(level)),
				projected.Where(p => new[] { p.Named, null }.Contains(p.Numbered)),
				projected.Where(p => new[] { p.Numbered }.Contains(p.Named)),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumColumnsStoredDifferentlyInSetOperation([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedAndNumberedLevelRow.Data);

			ApiNamedLevel? level  = ApiNamedLevel.High;
			var            levels = new ApiNamedLevel?[] { ApiNamedLevel.High, ApiNamedLevel.Low };

			var numbered = tb.Select(r => new { r.Id, Level = (ApiNamedLevel?)r.Numbered });
			var named    = tb.Select(r => new { r.Id, Level = (ApiNamedLevel?)(NamedLevel?)r.Named });

			// One output column holds the number from one branch and the name from the other.
			foreach (var query in new[]
			{
				numbered
					.Concat(named)
					.Where(x => x.Level == level),
				named
					.Concat(numbered)
					.Where(x => x.Level == level),
				numbered
					.Union(named)
					.Where(x => x.Level == level),
				numbered
					.Concat(named)
					.Where(x => levels.Contains(x.Level)),
				numbered
					.Concat(numbered)
					.Concat(named)
					.Where(x => x.Level == level),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}
		}

		sealed class ShortLevelConverter() : ValueConverter<NamedLevel, string>(
			v => v == NamedLevel.High ? "hi" : "lo",
			s => s == "hi" ? NamedLevel.High : NamedLevel.Low,
			false);

		[Table]
		sealed class ShortAndNamedLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public NamedLevel Named { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(ShortLevelConverter))]
			public NamedLevel Short { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(ShortLevelConverter))]
			public NamedLevel OtherShort { get; set; }

			public static readonly ShortAndNamedLevelRow[] Data =
			[
				new () { Id = 1, Named = NamedLevel.Low,  Short = NamedLevel.Low,  OtherShort = NamedLevel.High },
				new () { Id = 2, Named = NamedLevel.High, Short = NamedLevel.Low,  OtherShort = NamedLevel.Low  },
				new () { Id = 3, Named = NamedLevel.Low,  Short = NamedLevel.High, OtherShort = NamedLevel.High },
				new () { Id = 4, Named = NamedLevel.High, Short = NamedLevel.High, OtherShort = NamedLevel.Low  },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumConvertedColumnBesideNameColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(ShortAndNamedLevelRow.Data);

			var level     = ApiNamedLevel.High;
			var projected = tb.Select(r => new { r.Id, Named = (ApiNamedLevel)r.Named, Short = (ApiNamedLevel)r.Short });

			// Both columns hold text, and only one of them through a converter.
			foreach (var query in new[]
			{
				tb
					.Where(r => new[] { (ApiNamedLevel)r.Short, (ApiNamedLevel)r.Named }.Contains(level))
					.Select(r => r.Id),
				tb
					.Where(r => new[] { (ApiNamedLevel)r.Named, (ApiNamedLevel)r.Short }.Contains(level))
					.Select(r => r.Id),
				tb
					.Where(r => new[] { (ApiNamedLevel)r.Named }.Contains((ApiNamedLevel)r.Short))
					.Select(r => r.Id),
				tb
					.Where(r => new[] { (ApiNamedLevel)r.Short }.Contains((ApiNamedLevel)r.Named))
					.Select(r => r.Id),
				projected
					.Where(p => new[] { p.Short, p.Named }.Contains(level))
					.Select(p => p.Id),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}

			// Two columns with the same conversion share one list.
			AssertQuery(tb
				.Where(r => new[] { (ApiNamedLevel)r.Short, (ApiNamedLevel)r.OtherShort }.Contains(level))
				.Select(r => r.Id));
			AssertQuery(tb
				.Where(r => new[] { (ApiNamedLevel)r.Short }.Contains((ApiNamedLevel)r.OtherShort))
				.Select(r => r.Id));
			AssertQuery(tb
				.Where(r => (ApiNamedLevel)(r.Id > 2 ? r.Short : r.OtherShort) == level)
				.Select(r => r.Id));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumNumberColumnCoalescedWithValue([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedAndNumberedLevelRow.Data);

			var            level    = ApiNamedLevel.High;
			var            stored   = NamedLevel.High;
			ApiNamedLevel? nullable = ApiNamedLevel.High;

			// The column holds the number, and the literal is written by name: read, it stays a column of its own; compared, it is refused.
			AssertQuery(tb
				.Select(r => new { r.Id, Level = (ApiNamedLevel?)r.Numbered ?? ApiNamedLevel.High })
				.Distinct());

			foreach (var query in new[]
			{
				tb.Where(r => ((ApiNamedLevel?)r.Numbered ?? ApiNamedLevel.High) == level),
				tb.Where(r => ((ApiNamedLevel?)r.Numbered ?? level) == level),
				// The other way round: a nullable value is the number, and this column holds the name.
				tb.Where(r => ((ApiNamedLevel?)r.Named ?? nullable) == nullable),
				tb.Where(r => (ApiNamedLevel?)(r.Numbered ?? NamedLevel.High) == nullable),
				tb.Where(r => (ApiNamedLevel?)(NamedLevel?)(r.Numbered ?? NamedLevel.High) == nullable),
				tb.Where(r => (ApiNamedLevel?)(NamedLevel?)(r.Numbered ?? stored) == nullable),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}

			// A nullable value is the number, as the column is.
			AssertQuery(tb.Where(r => ((ApiNamedLevel?)r.Numbered ?? nullable) == nullable));
		}

		// The default is a number, and the column holds numbers: x.Value is written as the column is, although S? misses the default.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNullableNumberDefaultColumnValue([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(NamedLevel),    typeof(short));
			ms.SetDefaultFromEnumType(typeof(ApiNamedLevel), typeof(NamedLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(NumberedLevelRow.Data);

			var level = ApiNamedLevel.High;

			AssertQuery(tb
				.Where(r => (ApiNamedLevel)r.Level!.Value == level)
				.Select(r => r.Id));
			AssertQuery(tb
				.Where(r => (ApiNamedLevel)r.Level!.Value == ApiNamedLevel.High)
				.Select(r => r.Id));
		}

		[Table]
		sealed class NumberedLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Int32)]
			public NamedLevel? Level { get; set; }

			public static readonly NumberedLevelRow[] Data =
			[
				new () { Id = 1, Level = NamedLevel.Low  },
				new () { Id = 2, Level = NamedLevel.High },
				new () { Id = 3, Level = NamedLevel.High },
			];
		}

		[Table("NumberAndTextLevelRow")]
		sealed class NumberAndTextLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Int32)]
			public WideNumberLevel? Number { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public WideNumberLevel? Text { get; set; }
		}

		[Table("NumberAndTextLevelRow")]
		sealed class NumberAndTextLevelStoredRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Int32)]
			public int? Number { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public string? Text { get; set; }

			public static readonly NumberAndTextLevelStoredRow[] Data =
			[
				new () { Id = 1, Number = 1, Text = "2" },
				new () { Id = 2, Number = 2, Text = "1" },
				new () { Id = 3, Number = 1, Text = "2" },
				new () { Id = 4 },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumNumberAndTextColumnsTogether([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiWideNumberLevel), typeof(WideNumberLevel));

			using var db = GetDataContext(context, ms);
			using var _  = db.CreateLocalTable(NumberAndTextLevelStoredRow.Data);

			var                 tb    = db.GetTable<NumberAndTextLevelRow>();
			ApiWideNumberLevel? level = ApiWideNumberLevel.High;

			// Both hold the number, one of them as text.
			foreach (var query in new[]
			{
				tb.Where(r => (r.Id > 2 ? (ApiWideNumberLevel?)r.Number : (ApiWideNumberLevel?)r.Text) == level),
				tb.Where(r => new[] { (ApiWideNumberLevel?)r.Number, (ApiWideNumberLevel?)r.Text }.Contains(level)),
				tb.Where(r => ((ApiWideNumberLevel?)r.Number ?? (ApiWideNumberLevel?)r.Text) == level),
				tb.Where(r => ((ApiWideNumberLevel?)r.Text ?? level) == level),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}

			var number = tb.Select(r => new { r.Id, Level = (ApiWideNumberLevel?)r.Number });
			var text   = tb.Select(r => new { r.Id, Level = (ApiWideNumberLevel?)r.Text });

			foreach (var query in new[]
			{
				number
					.Concat(text)
					.Where(x => x.Level == level),
				text
					.Concat(number)
					.Where(x => x.Level == level),
				number
					.Union(text)
					.Where(x => x.Level == level),
				number
					.Concat(number)
					.Concat(text)
					.Where(x => x.Level == level),
				// Cast outside the set operation: the comparison is written in the stored enum.
				tb
					.Select(r => new { r.Id, Level = r.Number })
					.Concat(tb.Select(r => new { r.Id, Level = r.Text }))
					.Where(x => (ApiWideNumberLevel?)x.Level == level)
					.Select(x => new { x.Id, Level = (ApiWideNumberLevel?)x.Level }),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverMixedStorage([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiWideNumberLevel), typeof(WideNumberLevel));

			using var db = GetDataContext(context, ms);
			using var _  = db.CreateLocalTable(NumberAndTextLevelStoredRow.Data);

			var                 tb     = db.GetTable<NumberAndTextLevelRow>();
			ApiWideNumberLevel? level  = ApiWideNumberLevel.High;
			WideNumberLevel?    stored = WideNumberLevel.High;

			var merged = tb
				.Select(r => new { r.Id, Level = r.Number })
				.Concat(tb.Select(r => new { r.Id, Level = r.Text }));

			// The cast is written outside a value read from two columns, or from a column that holds the number as text.
			foreach (var query in new[]
			{
				tb
					.Where(r => (ApiWideNumberLevel?)(r.Id > 2 ? r.Number : r.Text) == level)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiWideNumberLevel?)(r.Text ?? r.Number) == level)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiWideNumberLevel?)(r.Number ?? r.Text) == level)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiWideNumberLevel?)(r.Id > 2 ? r.Text : null) == level)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiWideNumberLevel?)(r.Id > 2 ? r.Text : WideNumberLevel.High) == level)
					.Select(r => r.Id),
				merged
					.Where(x => (ApiWideNumberLevel?)(x.Level ?? stored) == level)
					.Select(x => x.Id),
				tb
					.GroupBy(r => r.Id)
					.Where(g => (ApiWideNumberLevel?)g.Max(x => x.Text) == level)
					.Select(g => g.Key),
				tb
					.Select(r => new { r.Id, Level = (ApiWideNumberLevel?)(r.Id > 2 ? r.Number : r.Text) })
					.Where(p => p.Level == level)
					.Select(p => p.Id),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}

			// One column that holds the number, beside NULL or a value written as it is.
			AssertQuery(tb
				.Where(r => (ApiWideNumberLevel?)(r.Id > 1 ? r.Number : null) == level)
				.Select(r => r.Id));
			AssertQuery(tb
				.Where(r => (ApiWideNumberLevel?)(r.Number ?? stored) == level)
				.Select(r => r.Id));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverNameColumnReadAsNullable([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedAndNumberedLevelRow.Data);

			ApiNamedLevel? level  = ApiNamedLevel.High;
			NamedLevel?    stored = NamedLevel.High;

			// The column holds the name, and a value of NamedLevel? is written as the number, a literal too.
			foreach (var query in new[]
			{
				tb
					.Where(r => (ApiNamedLevel?)(r.Id > 2 ? (NamedLevel?)r.Named : null) == ApiNamedLevel.High)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiNamedLevel?)(r.Id > 2 ? (NamedLevel?)r.Named : null) != ApiNamedLevel.High)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiNamedLevel?)(r.Id > 2 ? (NamedLevel?)r.Named : null) == level)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiNamedLevel?)(r.Id > 2 ? (NamedLevel?)r.Named : stored) == ApiNamedLevel.High)
					.Select(r => r.Id),
				tb
					.Where(r => new ApiNamedLevel?[] { ApiNamedLevel.High }.Contains((ApiNamedLevel?)(NamedLevel?)r.Named))
					.Select(r => r.Id),
				tb
					.Select(r => new { r.Id, Level = (NamedLevel?)r.Named })
					.Where(x => (ApiNamedLevel?)x.Level == ApiNamedLevel.High)
					.Select(x => x.Id),
				tb
					.Select(r => new { r.Id, Level = (NamedLevel?)r.Named })
					.Concat(tb.Select(r => new { r.Id, Level = (NamedLevel?)NamedLevel.High }))
					.Where(x => (ApiNamedLevel?)x.Level == ApiNamedLevel.High)
					.Select(x => x.Id),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}

			// Selected, the comparison is made on the client.
			AssertQuery(tb.Select(r => new { r.Id, Same = (ApiNamedLevel?)(r.Id > 2 ? (NamedLevel?)r.Named : null) == ApiNamedLevel.High }));
			AssertQuery(tb.Select(r => new { r.Id, Same = (ApiNamedLevel?)(r.Id > 2 ? (NamedLevel?)r.Named : null) == level }));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverColumnAndClientRowValue([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedAndNumberedLevelRow.Data);

			ApiNamedLevel? level = ApiNamedLevel.High;

			var clients = NamedAndNumberedLevelRow.Data
				.Select(r => new { r.Id, Level = r.Named })
				.ToArray();

			// No column says how the client rows are written: here by name, beside a column that holds the number.
			foreach (var query in new[]
			{
				from r in tb
				from c in clients
				where c.Id == r.Id
				where (ApiNamedLevel?)(r.Id > 2 ? r.Numbered : (NamedLevel?)c.Level) == level
				select r.Id,

				from r in tb
				from c in clients
				where c.Id == r.Id
				where (ApiNamedLevel?)(r.Id > 2 ? (NamedLevel?)c.Level : r.Numbered) == level
				select r.Id,
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverValueWithNoColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedAndNumberedLevelRow.Data);

			var            value = ApiNamedLevel.High;
			ApiNamedLevel? level = ApiNamedLevel.High;

			var clients = NamedAndNumberedLevelRow.Data
				.Select(r => new { r.Id, Level = r.Named })
				.ToArray();

			// NamedLevel is written by name and NamedLevel? as the number, and no column tells which one the operand is.
			foreach (var query in new[]
			{
				from r in tb
				from c in clients
				where c.Id == r.Id
				where (ApiNamedLevel?)c.Level == level
				select r.Id,

				from r in tb
				from c in clients
				where c.Id == r.Id
				where (ApiNamedLevel)c.Level == value
				select r.Id,

				tb
					.Where(r => (ApiNamedLevel?)(r.Id > 2 ? NamedLevel.High : NamedLevel.Low) == level)
					.Select(r => r.Id),
				tb
					.Where(r => (ApiNamedLevel)(r.Id > 2 ? NamedLevel.High : NamedLevel.Low) == value)
					.Select(r => r.Id),
				tb
					.Where(r => new[] { (ApiNamedLevel?)(r.Id > 2 ? NamedLevel.High : NamedLevel.Low) }.Contains(level))
					.Select(r => r.Id),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}

			// Selected, the comparison is made on the client.
			AssertQuery(tb.Select(r => new { r.Id, Same = (ApiNamedLevel?)(r.Id > 2 ? NamedLevel.High : NamedLevel.Low) == level }));
		}

		// Behind Distinct or Concat, a value is built for the projected member, whose type is the cast's enum.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverClientValueInSetOperation([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var gender   = Gender.Female;
			var nullable = db.Person.Select(p => new { p.ID, Gender = (ApiGender?)(p.ID > 2 ? gender : Gender.Male) });
			var value    = db.Person.Select(p => new { p.ID, Gender = (ApiGender)(p.ID > 2 ? gender : Gender.Male) });

			AssertQuery(nullable.Distinct());
			AssertQuery(value.Distinct());
			AssertQuery(nullable.Concat(nullable));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverNamedClientValueInSetOperation(
			// An enum stored by name through a schema default is sent as a text typed as a number, without the cast too. Strict drivers, System.Data.SQLite among them, refuse it.
			[IncludeDataSources(true, ProviderName.SQLiteMS, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedAndNumberedLevelRow.Data);

			var level    = NamedLevel.High;
			var nullable = tb.Select(r => new { r.Id, Level = (ApiNamedLevel?)(r.Id > 2 ? level : NamedLevel.Low) });
			var value    = tb.Select(r => new { r.Id, Level = (ApiNamedLevel)(r.Id > 2 ? level : NamedLevel.Low) });

			AssertQuery(nullable.Distinct());
			AssertQuery(value.Distinct());
			AssertQuery(nullable.Concat(nullable));
		}

		// Selected, the comparison is made on the client. A strict server rejects the CASE over a number and a text.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastOverMixedStorageSelected([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiWideNumberLevel), typeof(WideNumberLevel));

			using var db = GetDataContext(context, ms);
			using var _  = db.CreateLocalTable(NumberAndTextLevelStoredRow.Data);

			var                 tb    = db.GetTable<NumberAndTextLevelRow>();
			ApiWideNumberLevel? level = ApiWideNumberLevel.High;

			AssertQuery(tb.Select(r => new { r.Id, Same = (ApiWideNumberLevel?)(r.Id > 2 ? r.Number : r.Text) == level }));
			AssertQuery(tb.Select(r => new { r.Id, Same = (ApiWideNumberLevel?)(r.Id > 2 ? r.Text : WideNumberLevel.High) == level }));
		}

		[Table("ConvertedNullableNameRow")]
		sealed class ConvertedNullableNameRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public ConvertedNameLevel? Converted { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public ParameterNameLevel? Parameter { get; set; }
		}

		[Table("ConvertedNullableNameRow")]
		sealed class ConvertedNullableNameStoredRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public string? Converted { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public string? Parameter { get; set; }

			public static readonly ConvertedNullableNameStoredRow[] Data =
			[
				new () { Id = 1, Converted = "lo", Parameter = "pLow"  },
				new () { Id = 2, Converted = "hi", Parameter = "pHigh" },
				new () { Id = 3, Converted = "lo", Parameter = "pLow"  },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverConvertedNullableNameColumnValue([DataSources] string context, [Values] ConvertedNameStorage storage)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ConvertedNameLevel),    typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiConvertedNameLevel), typeof(ConvertedNameLevel));
			ms.SetDefaultFromEnumType(typeof(ParameterNameLevel),    typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiParameterNameLevel), typeof(ParameterNameLevel));

			ms.SetConverter<ParameterNameLevel, DataParameter>(v => new DataParameter { Value = "p" + v.ToString(), DataType = DataType.VarChar });
			ms.SetConverter<string, ParameterNameLevel>(v => Enum.Parse<ParameterNameLevel>(v.Substring(1)));

			new FluentMappingBuilder(ms)
				.Entity<ConvertedNullableNameRow>()
					.Property(r => r.Converted)
						.HasConversion(v => v == ConvertedNameLevel.Low ? "lo" : v == ConvertedNameLevel.High ? "hi" : "no", v => v == "lo" ? ConvertedNameLevel.Low : v == "hi" ? ConvertedNameLevel.High : ConvertedNameLevel.None)
				.Build();

			using var db = GetDataContext(context, ms);
			using var _  = db.CreateLocalTable(ConvertedNullableNameStoredRow.Data);

			var tb        = db.GetTable<ConvertedNullableNameRow>();
			var converted = ApiConvertedNameLevel.Low;
			var parameter = ApiParameterNameLevel.Low;

			// The converter writes S in the column's terms, whatever S? defaults to: answered.
			var query = storage == ConvertedNameStorage.ValueConverter
				? tb
					.Where(r => (ApiConvertedNameLevel)r.Converted!.Value == converted)
					.Select(r => r.Id)
				: tb
					.Where(r => (ApiParameterNameLevel)r.Parameter!.Value == parameter)
					.Select(r => r.Id);

			// Not AssertQuery: it loads the table, and a remote server cannot read a ParameterNameLevel? back.
			var ids = query.ToArray();

			ids.ShouldBe([1, 3], ignoreOrder: true);

			converted = ApiConvertedNameLevel.High;
			parameter = ApiParameterNameLevel.High;

			ids = query.ToArray();

			ids.ShouldBe([2], ignoreOrder: true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNumberColumnWithNullableNameDefault([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(WideNumberLevel?),   typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiWideNumberLevel), typeof(WideNumberLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(WideNumberRow.Data);

			var                 level    = ApiWideNumberLevel.High;
			ApiWideNumberLevel? nullable = ApiWideNumberLevel.High;

			AssertQuery(tb
				.Where(r => (ApiWideNumberLevel)r.Wide == level)
				.Select(r => r.Id));

			// Only WideNumberLevel? is written by name, and the column holds the number.
			foreach (var query in new[]
			{
				tb.Where(r => (ApiWideNumberLevel?)r.Wide == nullable),
				tb.Where(r => new ApiWideNumberLevel?[] { ApiWideNumberLevel.High, null }.Contains((ApiWideNumberLevel?)r.Wide)),
				tb.Where(r => (r.Id > 2 ? (ApiWideNumberLevel?)r.Wide : ApiWideNumberLevel.High) == nullable),
			})
			{
				Assert.That(
					() => query.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}
		}

		// SQLite and DuckDB only: a number is compared with a text column, which a strict server refuses.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNullableNameStoredColumn([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var _  = db.CreateLocalTable(NullableNamedLevelStoredRow.Data);

			var            tb    = db.GetTable<NullableNamedLevelRow>();
			ApiNamedLevel? level = ApiNamedLevel.Low;

			AssertQuery(tb
				.Where(r => (ApiNamedLevel?)r.Level == level)
				.Select(r => r.Id));
			AssertQuery(tb
				.Where(r => (ApiNamedLevel?)r.Level == ApiNamedLevel.Low)
				.Select(r => r.Id));
			AssertQuery(tb
				.Where(r => (ApiNamedLevel?)r.Level != ApiNamedLevel.Low)
				.Select(r => r.Id));

			// The number searched among text columns: SQLite would find nothing, a server would refuse it.
			Assert.That(
				() => tb
					.Where(r => new[] { (ApiNamedLevel?)r.Level }.Contains(level))
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		[Table("NullableNamedLevelRow")]
		sealed class NumberAsTextLevelRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public WideNumberLevel? Level { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNumberStoredAsTextConditional([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiWideNumberLevel), typeof(WideNumberLevel));

			using var db = GetDataContext(context, ms);
			using var _  = db.CreateLocalTable(NullableNamedLevelStoredRow.Data);

			var                 tb    = db.GetTable<NumberAsTextLevelRow>();
			ApiWideNumberLevel? level = ApiWideNumberLevel.Low;

			// No name default at all: the text column still cannot share a CASE with the number of the literal arm.
			AssertQuery(tb
				.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiWideNumberLevel?)r.Level : ApiWideNumberLevel.High })
				.Distinct());

			AssertQuery(tb
				.Select(r => new { r.Id, Level = r.Id > 2 ? (ApiWideNumberLevel)r.Level!.Value : ApiWideNumberLevel.High })
				.Distinct());

			AssertQuery(tb
				.Select(r => new { r.Id, Level = (ApiWideNumberLevel?)r.Level ?? ApiWideNumberLevel.High })
				.Distinct());

			Assert.That(
				() => tb
					.Where(r => (r.Id > 2 ? (ApiWideNumberLevel?)r.Level : ApiWideNumberLevel.High) == level)
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		enum ConvertedNameLevel
		{
			None,
			Low,
			High,
		}

		enum ApiConvertedNameLevel
		{
			None,
			Low,
			High,
		}

		enum ParameterNameLevel
		{
			None,
			Low,
			High,
		}

		enum ApiParameterNameLevel
		{
			None,
			Low,
			High,
		}

		enum WideNumberLevel
		{
			None,
			Low,
			High,
		}

		enum ApiWideNumberLevel
		{
			None,
			Low,
			High,
		}

		[Table]
		sealed class ConvertedNameRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public ConvertedNameLevel Converted { get; set; }

			[Column(DataType = DataType.VarChar, Length = 10)]
			public ParameterNameLevel Parameter { get; set; }

			public static readonly ConvertedNameRow[] Data =
			[
				new () { Id = 1, Converted = ConvertedNameLevel.Low,  Parameter = ParameterNameLevel.Low  },
				new () { Id = 2, Converted = ConvertedNameLevel.High, Parameter = ParameterNameLevel.High },
				new () { Id = 3, Converted = ConvertedNameLevel.Low,  Parameter = ParameterNameLevel.Low  },
				new () { Id = 4, Converted = ConvertedNameLevel.None, Parameter = ParameterNameLevel.None },
			];
		}

		[Table]
		sealed class WideNumberRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public WideNumberLevel Wide { get; set; }

			public static readonly WideNumberRow[] Data =
			[
				new () { Id = 1, Wide = WideNumberLevel.Low  },
				new () { Id = 2, Wide = WideNumberLevel.High },
				new () { Id = 3, Wide = WideNumberLevel.Low  },
				new () { Id = 4, Wide = WideNumberLevel.None },
			];
		}

		public enum ConvertedNameStorage
		{
			ValueConverter,
			DataParameterConverter,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNumberDefaultColumnWithNullableValue([DataSources] string context, [Values] bool projected)
		{
			var ms = new MappingSchema();

			// A short default: S maps to short and S? to the underlying int, so the nullable guards are reached, and Access has the column.
			ms.SetDefaultFromEnumType(typeof(WideNumberLevel),    typeof(short));
			ms.SetDefaultFromEnumType(typeof(ApiWideNumberLevel), typeof(WideNumberLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(WideNumberRow.Data);

			ApiWideNumberLevel? wide = ApiWideNumberLevel.Low;

			// A default to a number stores the ordinals: a nullable value is that number, answered.
			var query = projected
				? tb
					.Select(r => new { r.Id, Wide = (ApiWideNumberLevel)r.Wide })
					.Where(r => r.Wide == wide)
					.Select(r => r.Id)
				: tb
					.Where(r => (ApiWideNumberLevel?)r.Wide == wide)
					.Select(r => r.Id);

			AssertQuery(query);

			wide = ApiWideNumberLevel.High;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverConvertedNameColumnWithNullableValue([DataSources] string context, [Values] ConvertedNameStorage storage, [Values] bool projected)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ConvertedNameLevel),    typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiConvertedNameLevel), typeof(ConvertedNameLevel));
			ms.SetDefaultFromEnumType(typeof(ParameterNameLevel),    typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiParameterNameLevel), typeof(ParameterNameLevel));

			ms.SetConverter<ParameterNameLevel, DataParameter>(v => new DataParameter { Value = "p" + v.ToString(), DataType = DataType.VarChar });
			ms.SetConverter<string, ParameterNameLevel>(v => Enum.Parse<ParameterNameLevel>(v.Substring(1)));

			new FluentMappingBuilder(ms)
				.Entity<ConvertedNameRow>()
					.Property(r => r.Converted)
						.HasConversion(v => v == ConvertedNameLevel.Low ? "lo" : v == ConvertedNameLevel.High ? "hi" : "no", v => v == "lo" ? ConvertedNameLevel.Low : v == "hi" ? ConvertedNameLevel.High : ConvertedNameLevel.None)
				.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(ConvertedNameRow.Data);

			ApiConvertedNameLevel? converted = ApiConvertedNameLevel.Low;
			ApiParameterNameLevel? parameter = ApiParameterNameLevel.Low;

			var cast = tb
				.Select(r => new { r.Id, Converted = (ApiConvertedNameLevel)r.Converted, Parameter = (ApiParameterNameLevel)r.Parameter });

			// A nullable value is written through the column's value converter or the enum's DataParameter converter: answered.
			var query = (storage, projected) switch
			{
				(ConvertedNameStorage.ValueConverter, false) => tb
					.Where(r => (ApiConvertedNameLevel?)r.Converted == converted)
					.Select(r => r.Id),
				(ConvertedNameStorage.ValueConverter, true)  => cast
					.Where(r => r.Converted == converted)
					.Select(r => r.Id),
				(_,                                   false) => tb
					.Where(r => (ApiParameterNameLevel?)r.Parameter == parameter)
					.Select(r => r.Id),
				_                                            => cast
					.Where(r => r.Parameter == parameter)
					.Select(r => r.Id),
			};

			AssertQuery(query);

			converted = ApiConvertedNameLevel.High;
			parameter = ApiParameterNameLevel.High;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNumberDefaultColumnInListWithNull([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(WideNumberLevel),    typeof(short));
			ms.SetDefaultFromEnumType(typeof(ApiWideNumberLevel), typeof(WideNumberLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(WideNumberRow.Data);

			// The column stores the ordinals: a nullable item is that number, answered.
			AssertQuery(tb
				.Where(r => new ApiWideNumberLevel?[] { ApiWideNumberLevel.Low, null }.Contains((ApiWideNumberLevel?)r.Wide))
				.Select(r => r.Id));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverConvertedNameColumnInListWithNull([DataSources] string context, [Values] ConvertedNameStorage storage)
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ConvertedNameLevel),    typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiConvertedNameLevel), typeof(ConvertedNameLevel));
			ms.SetDefaultFromEnumType(typeof(ParameterNameLevel),    typeof(string));
			ms.SetDefaultFromEnumType(typeof(ApiParameterNameLevel), typeof(ParameterNameLevel));

			ms.SetConverter<ParameterNameLevel, DataParameter>(v => new DataParameter { Value = "p" + v.ToString(), DataType = DataType.VarChar });
			ms.SetConverter<string, ParameterNameLevel>(v => Enum.Parse<ParameterNameLevel>(v.Substring(1)));

			new FluentMappingBuilder(ms)
				.Entity<ConvertedNameRow>()
					.Property(r => r.Converted)
						.HasConversion(v => v == ConvertedNameLevel.Low ? "lo" : v == ConvertedNameLevel.High ? "hi" : "no", v => v == "lo" ? ConvertedNameLevel.Low : v == "hi" ? ConvertedNameLevel.High : ConvertedNameLevel.None)
				.Build();

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(ConvertedNameRow.Data);

			// S? items with a null, written through the column's value converter or the enum's DataParameter converter: answered.
			var query = storage == ConvertedNameStorage.ValueConverter
				? tb
					.Where(r => new ApiConvertedNameLevel?[] { ApiConvertedNameLevel.Low, null }.Contains((ApiConvertedNameLevel?)r.Converted))
					.Select(r => r.Id)
				: tb
					.Where(r => new ApiParameterNameLevel?[] { ApiParameterNameLevel.Low, null }.Contains((ApiParameterNameLevel?)r.Parameter))
					.Select(r => r.Id);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNameColumnWithNullableMapping([DataSources] string context, [Values] bool enumDefault, [Values] bool list)
		{
			var ms = new MappingSchema();

			// S? has the name mapping too, its own or through the default for every enum: a NamedLevel? value is written by name.
			if (enumDefault)
			{
				ms.SetDefaultFromEnumType(typeof(Enum), typeof(string));
			}
			else
			{
				ms.SetDefaultFromEnumType(typeof(NamedLevel),  typeof(string));
				ms.SetDefaultFromEnumType(typeof(NamedLevel?), typeof(string));
			}

			ms.SetDefaultFromEnumType(typeof(ApiNamedLevel), typeof(NamedLevel));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(NamedLevelRow.Data);

			ApiNamedLevel? nullable = ApiNamedLevel.Low;

			var query = list
				? tb
					.Where(r => new ApiNamedLevel?[] { ApiNamedLevel.Low, null }.Contains((ApiNamedLevel?)r.Level))
					.Select(r => r.Id)
				: tb
					.Where(r => (ApiNamedLevel?)r.Level == nullable)
					.Select(r => r.Id);

			AssertQuery(query);

			nullable = ApiNamedLevel.High;

			AssertQuery(query);
		}

		[Table("ApiGenderColumnRow")]
		sealed class ApiGenderColumnRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Char, Length = 1)]
			public ApiGender Gender { get; set; }
		}

		[Table("ApiGenderColumnRow")]
		sealed class ApiGenderColumnStoredRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.Char, Length = 1)]
			public Gender Gender { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCoalesceOfClientValuesSet([DataSources] string context)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());
			// Filled through the stored enum: a remote insert of an ApiGender column sends the enum itself, which PostgreSQL and
			// Firebird reject.
			using var _ = db.CreateLocalTable(new[]
			{
				new ApiGenderColumnStoredRow { Id = 1, Gender = Gender.Male   },
				new ApiGenderColumnStoredRow { Id = 2, Gender = Gender.Female },
			});

			var     tb     = db.GetTable<ApiGenderColumnRow>();
			Gender? gender = null;
			var     api    = ApiGender.Other;

			// Both operands are client values: one value is set, not a conditional over parameters.
			tb
				.Set(r => r.Gender, r => (ApiGender?)gender ?? api)
				.Update();

			tb
				.Select(r => r.Gender)
				.ToArray()
				.ShouldAllBe(g => g == ApiGender.Other);

			gender = Gender.Female;

			tb
				.Set(r => r.Gender, r => (ApiGender?)gender ?? api)
				.Update();

			tb
				.Select(r => r.Gender)
				.ToArray()
				.ShouldAllBe(g => g == ApiGender.Female);
		}

		public enum NameStoredRefusal
		{
			Number,
			IntColumn,
			NullableValueProjected,
			NullableValueDirect,
			ListWithNull,
			ConstantMarkerList,
			ConstantMarkerListWithNull,
			MirroredList,
			ConditionalCompared,
			ConditionalComparedWithNullable,
			ConditionalComparedWithLiteral,
			CapturedList,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverNameStoredColumnThrows([DataSources] string context, [Values] NameStoredRefusal shape)
		{
			using var db = GetDataContext(context, CreateNamedLevelSchema());
			using var tb = db.CreateLocalTable(NamedLevelRow.Data);

			var            one      = 1;
			var            level    = ApiNamedLevel.Low;
			ApiNamedLevel? nullable = ApiNamedLevel.Low;
			var            levels   = new List<ApiNamedLevel?> { ApiNamedLevel.Low, null };

			var projected = tb
				.Select(r => new { r.Id, Level = (ApiNamedLevel)r.Level });

			// The column holds names: a number has none, and a NamedLevel? value or item misses the schema default that names it.
			var query = shape switch
			{
				NameStoredRefusal.ListWithNull                    => tb
					.Where(r => new ApiNamedLevel?[] { ApiNamedLevel.Low, null }.Contains((ApiNamedLevel?)r.Level))
					.Select(r => r.Id),
				NameStoredRefusal.ConstantMarkerList              => tb
					.Where(r => new ApiNamedLevel?[] { Sql.Constant(nullable) }.Contains((ApiNamedLevel?)r.Level))
					.Select(r => r.Id),
				NameStoredRefusal.ConstantMarkerListWithNull      => tb
					.Where(r => new ApiNamedLevel?[] { Sql.Constant(nullable), null }.Contains((ApiNamedLevel?)r.Level))
					.Select(r => r.Id),
				NameStoredRefusal.MirroredList                    => tb
					.Where(r => new ApiNamedLevel?[] { (ApiNamedLevel?)r.Level, ApiNamedLevel.High }.Contains(nullable))
					.Select(r => r.Id),
				NameStoredRefusal.ConditionalCompared             => tb
					.Where(r => (r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.Low) == level)
					.Select(r => r.Id),
				NameStoredRefusal.ConditionalComparedWithNullable => tb
					.Where(r => (r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.Low) == nullable)
					.Select(r => r.Id),
				NameStoredRefusal.ConditionalComparedWithLiteral  => tb
					.Where(r => (r.Id > 2 ? (ApiNamedLevel?)r.Level : ApiNamedLevel.Low) == ApiNamedLevel.High)
					.Select(r => r.Id),
				NameStoredRefusal.CapturedList                    => tb
					.Where(r => levels.Contains((ApiNamedLevel?)r.Level))
					.Select(r => r.Id),
				NameStoredRefusal.Number                 => projected
					.Where(r => (int)r.Level == one)
					.Select(r => r.Id),
				NameStoredRefusal.IntColumn              =>
					from p in tb
					from r in tb
					where (ApiNamedLevel)p.Level == (ApiNamedLevel)r.Id
					select p.Id * 10 + r.Id,
				NameStoredRefusal.NullableValueProjected => projected
					.Where(r => r.Level == nullable)
					.Select(r => r.Id),
				_                                        => tb
					.Where(r => (ApiNamedLevel?)r.Level == nullable)
					.Select(r => r.Id),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		public enum ConvertCallShape
		{
			ToInt32,
			ConvertToString,
			SqlConvertTo,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastConvertedThrows([DataSources] string context, [Values] ConvertCallShape shape, [Values] bool projected)
		{
			using var db = GetDataContext(context, CreateApiGenderSchema());

			var one = 1;

			var cast = db.Person
				.Select(p => new { p.ID, Gender = (ApiGender)p.Gender });

			// Converted, the cast would be read as the stored 'M' / 'F', not as ApiGender's number or name.
			var query = (shape, projected) switch
			{
				(ConvertCallShape.ToInt32,         true)  => cast
					.Where(p => System.Convert.ToInt32(p.Gender) == one)
					.Select(p => p.ID),
				(ConvertCallShape.ConvertToString, true)  => cast
					.Where(p => System.Convert.ToString(p.Gender) == nameof(ApiGender.Female))
					.Select(p => p.ID),
				(_,                                true)  => cast
					.Where(p => Sql.ConvertTo<int>.From(p.Gender) == one)
					.Select(p => p.ID),
				(ConvertCallShape.ToInt32,         false) => db.Person
					.Where(p => System.Convert.ToInt32((ApiGender)p.Gender) == one)
					.Select(p => p.ID),
				(ConvertCallShape.ConvertToString, false) => db.Person
					.Where(p => System.Convert.ToString((ApiGender)p.Gender) == nameof(ApiGender.Female))
					.Select(p => p.ID),
				_                                         => db.Person
					.Where(p => Sql.ConvertTo<int>.From((ApiGender)p.Gender) == one)
					.Select(p => p.ID),
			};

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		enum MappedLevel
		{
			[MapValue(10)] None,
			[MapValue(11)] Low,
			[MapValue(12)] High,
		}

		enum ScaledLevel
		{
			None,
			Low,
			High,
		}

		enum ApiMappedLevel
		{
			None,
			Low,
			High,
		}

		enum ApiScaledLevel
		{
			None,
			Low,
			High,
		}

		[Table]
		sealed class StoredNumberRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public MappedLevel Mapped { get; set; }

			[Column]
			public ScaledLevel Scaled { get; set; }

			public static readonly StoredNumberRow[] Data =
			[
				new () { Id = 1, Mapped = MappedLevel.Low,  Scaled = ScaledLevel.Low  },
				new () { Id = 2, Mapped = MappedLevel.High, Scaled = ScaledLevel.High },
				new () { Id = 3, Mapped = MappedLevel.Low,  Scaled = ScaledLevel.Low  },
				new () { Id = 4, Mapped = MappedLevel.None, Scaled = ScaledLevel.None },
			];
		}

		static MappingSchema CreateMappedLevelSchema()
		{
			var ms = new MappingSchema();

			ms.SetDefaultFromEnumType(typeof(ApiMappedLevel), typeof(MappedLevel));
			ms.SetDefaultFromEnumType(typeof(ApiScaledLevel), typeof(ScaledLevel));
			ms.SetConverter<ScaledLevel, int>(v => (int)v * 10);
			ms.SetConverter<int, ScaledLevel>(v => (ScaledLevel)(v / 10));

			return ms;
		}

		public enum StoredNumberShape
		{
			Number,
			DirectNumber,
			IntColumn,
			Concat,
			Except,
			ToInt32,
			SqlConvertTo,
			Named,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumOverConvertedStorageThrows([DataSources] string context, [Values] bool scaled, [Values] StoredNumberShape shape)
		{
			using var db = GetDataContext(context, CreateMappedLevelSchema());
			using var tb = db.CreateLocalTable(StoredNumberRow.Data);

			var one    = 1;
			var mapped = ApiMappedLevel.Low;
			var level  = ApiScaledLevel.Low;

			var mappedCast = tb
				.Select(r => new { r.Id, Level = (ApiMappedLevel)r.Mapped });

			var scaledCast = tb
				.Select(r => new { r.Id, Level = (ApiScaledLevel)r.Scaled });

			var mappedClient = tb
				.Where(r => r.Id == 1)
				.Select(r => mapped);

			var scaledClient = tb
				.Where(r => r.Id == 1)
				.Select(r => level);

			// The columns store 10 + n and n * 10, not the number C# reads off the cast.
			IQueryable query = (scaled, shape) switch
			{
				(false, StoredNumberShape.Number)       => mappedCast
					.Where(r => (int)r.Level == one),
				(false, StoredNumberShape.DirectNumber) => tb
					.Where(r => (int)(ApiMappedLevel)r.Mapped == one),
				(false, StoredNumberShape.IntColumn)    => tb
					.Where(r => (ApiMappedLevel)r.Mapped == (ApiMappedLevel)r.Id),
				(false, StoredNumberShape.Concat)       => mappedCast
					.Select(r => r.Level)
					.Concat(mappedClient)
					.Where(l => l == mapped),
				(false, StoredNumberShape.Except)       => mappedCast
					.Select(r => r.Level)
					.Except(mappedClient),
				(false, StoredNumberShape.ToInt32)      => mappedCast
					.Where(r => System.Convert.ToInt32(r.Level) == one),
				(false, StoredNumberShape.SqlConvertTo) => mappedCast
					.Where(r => Sql.ConvertTo<int>.From(r.Level) == one),
				(false, _)                              => mappedCast
					.Where(r => r.Level.ToString() == nameof(ApiMappedLevel.High)),
				(true,  StoredNumberShape.Number)       => scaledCast
					.Where(r => (int)r.Level == one),
				(true,  StoredNumberShape.DirectNumber) => tb
					.Where(r => (int)(ApiScaledLevel)r.Scaled == one),
				(true,  StoredNumberShape.IntColumn)    => tb
					.Where(r => (ApiScaledLevel)r.Scaled == (ApiScaledLevel)r.Id),
				(true,  StoredNumberShape.Concat)       => scaledCast
					.Select(r => r.Level)
					.Concat(scaledClient)
					.Where(l => l == level),
				(true,  StoredNumberShape.Except)       => scaledCast
					.Select(r => r.Level)
					.Except(scaledClient),
				(true,  StoredNumberShape.ToInt32)      => scaledCast
					.Where(r => System.Convert.ToInt32(r.Level) == one),
				(true,  StoredNumberShape.SqlConvertTo) => scaledCast
					.Where(r => Sql.ConvertTo<int>.From(r.Level) == one),
				(true,  _)                              => scaledCast
					.Where(r => r.Level.ToString() == nameof(ApiScaledLevel.High)),
			};

			// Except is refused while its branches are compared, before a provider without EXCEPT would emulate it.
			var message = shape == StoredNumberShape.Except
				? "in different terms"
				: "could not be converted to SQL";

			Assert.That(
				() =>
				{
					var rows = query.GetEnumerator();

					rows.MoveNext();
				},
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(message));
		}

		sealed class ApiGenderRow
		{
			public int       Id     { get; set; }
			public ApiGender Gender { get; set; }
		}

		public enum ClientRowsShape
		{
			Join,
			ProjectedJoin,
			ReadBack,
			Selected,
			Converted,
			ConvertedProjected,
			ConvertedSelected,
			ConvertedValues,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastJoinedWithClientRows(
			// Client rows joined as a VALUES table: the providers EnumerableSourceTests.InnerJoinArray excludes for the same join.
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix)] string context,
			[Values] ClientRowsShape shape)
		{
			using var db        = GetDataContext(context, CreateApiAndShuffledGenderSchema());
			using var converted = db.CreateLocalTable(ConvertedGenderData);

			var rows = new[]
			{
				new ApiGenderRow { Id = 10, Gender = ApiGender.Female },
				new ApiGenderRow { Id = 11, Gender = ApiGender.Male   },
			};

			var apis = new[] { ApiGender.Female };

			// Client rows of ApiGender met with the cast are written, and read back, in the column's terms.
			switch (shape)
			{
				case ClientRowsShape.Join:
					AssertQuery(
						from p in db.Person
						join d in rows.AsQueryable(db) on (ApiGender)p.Gender equals d.Gender
						select p.ID * 100 + d.Id);
					break;
				case ClientRowsShape.ProjectedJoin:
					AssertQuery(
						from p in db.Person.Select(p => new { p.ID, Gender = (ApiGender)p.Gender })
						join d in rows.AsQueryable(db) on p.Gender equals d.Gender
						select p.ID * 100 + d.Id);
					break;
				case ClientRowsShape.ReadBack:
					AssertQuery(
						from p in db.Person
						join d in rows.AsQueryable(db) on (ApiGender)p.Gender equals d.Gender
						select p.ID * 100 + d.Id + (int)d.Gender * 1000);
					break;
				case ClientRowsShape.Selected:
					AssertQuery(
						from p in db.Person
						join d in rows.AsQueryable(db) on (ApiGender)p.Gender equals d.Gender
						select new { p.ID, d.Gender });
					break;
				case ClientRowsShape.Converted:
					AssertQuery(
						from c in converted
						join d in rows.AsQueryable(db) on (ApiGender)c.Gender equals d.Gender
						select c.Id * 100 + d.Id);
					break;
				case ClientRowsShape.ConvertedProjected:
					AssertQuery(
						from c in converted.Select(c => new { c.Id, Gender = (ApiGender)c.Gender })
						join d in rows.AsQueryable(db) on c.Gender equals d.Gender
						select c.Id * 100 + d.Id);
					break;
				case ClientRowsShape.ConvertedSelected:
					AssertQuery(
						from c in converted
						join d in rows.AsQueryable(db) on (ApiGender)c.Gender equals d.Gender
						select new { c.Id, d.Gender });
					break;
				default:
					AssertQuery(
						from c in converted
						join d in apis.AsQueryable(db) on (ApiGender)c.Gender equals d
						select c.Id);
					break;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredEnumCastJoinedWithParameterizedClientRows(
			// The providers of RegisteredEnumCastJoinedWithClientRows without ClickHouse, which has no parameters.
			[DataSources(TestProvName.AllNativeAccess, ProviderName.DB2, TestProvName.AllInformix, TestProvName.AllClickHouse)] string context,
			[Values] bool selected)
		{
			using var db = GetDataContext(context, CreateApiAndShuffledGenderSchema());

			var rows = new[]
			{
				new ApiGenderRow { Id = 10, Gender = ApiGender.Female },
				new ApiGenderRow { Id = 11, Gender = ApiGender.Male   },
			};

			// AssertQuery keeps a builder-taking AsQueryable on the database, so the expected rows are spelled over the arrays.
			if (selected)
			{
				var result =
					from p in db.Person
					join d in rows.AsQueryable(db, b => b.Parameterize()) on (ApiGender)p.Gender equals d.Gender
					select new { p.ID, d.Gender };

				var expected =
					from p in Person
					join d in rows on (ApiGender)p.Gender equals d.Gender
					select new { p.ID, d.Gender };

				AreEqual(expected, result);

				var sql = result.ToSqlQuery().Sql;

				sql.ShouldNotContain("'F'");
			}
			else
			{
				var result =
					from p in db.Person
					join d in rows.AsQueryable(db, b => b.Parameterize()) on (ApiGender)p.Gender equals d.Gender
					select p.ID * 100 + d.Id;

				var expected =
					from p in Person
					join d in rows on (ApiGender)p.Gender equals d.Gender
					select p.ID * 100 + d.Id;

				AreEqual(expected, result);

				var sql = result.ToSqlQuery().Sql;

				sql.ShouldNotContain("'F'");
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6272")]
		public void RegisteredConvertedEnumComparedWithConditionalValue(
			// A CASE of two parameters beside a converted column (#6335), measured: Firebird 2.5
			// cannot type it (-804 Data type unknown; Firebird 3, 4 and 5 run it), and DB2 refuses it as an untyped parameter marker (SQLSTATE 42610).
			[DataSources(TestProvName.AllFirebirdLess3, ProviderName.DB2)] string context)
		{
			using var db = GetDataContext(context, CreateApiAndShuffledGenderSchema());
			using var tb = db.CreateLocalTable(ConvertedGenderData);

			var api   = ApiGender.Female;
			var other = ApiGender.Male;

			// The CASE of two parameters has no descriptor of its own: it takes the converter of the column beside it.
			var query = tb
				.Select(r => new { r.Id, Gender = (ApiGender)r.Gender })
				.Where(r => r.Gender == (r.Id > 2 ? api : other))
				.Select(r => r.Id);

			AssertQuery(query);

			api   = ApiGender.Other;
			other = ApiGender.Female;

			AssertQuery(query);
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
