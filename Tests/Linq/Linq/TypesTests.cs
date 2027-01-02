using System;
using System.Collections.Generic;
using System.Data.Linq;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;

using LinqToDB;
using LinqToDB.Internal.Extensions;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class TypesTests : TestBase
	{
		[Test]
		public void Bool1([DataSources] string context)
		{
			var value = true;

			using var db = GetDataContext(context);
			AreEqual(
				from p in    Parent where p.ParentID > 2 && value && true && !false select p,
				from p in db.Parent where p.ParentID > 2 && value && true && !false select p);
		}

		[Test]
		public void Bool2([DataSources] string context)
		{
			var value = true;

			using var db = GetDataContext(context);
			AreEqual(
				from p in    Parent where (p.ParentID > 2 && value) || (true && !false) select p,
				from p in db.Parent where (p.ParentID > 2 && value) || (true && !false) select p);
		}

		[Test]
		public void Bool3([DataSources] string context)
		{
			var values = Array.Empty<int>();

			using var db = GetDataContext(context);
			AreEqual(
				from p in    Parent where (values.Contains(p.ParentID) && !false) || p.ParentID > 2 select p,
				from p in db.Parent where (values.Contains(p.ParentID) && !false) || p.ParentID > 2 select p);
		}

		[Test]
		public void BoolField1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in    Types where t.BoolValue select t.MoneyValue,
				from t in db.Types where t.BoolValue select t.MoneyValue);
		}

		[Test]
		public void BoolField2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in    Types where !t.BoolValue select t.MoneyValue,
				from t in db.Types where !t.BoolValue select t.MoneyValue);
		}

		[Test]
		public void BoolField3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in    Types where t.BoolValue == true select t.MoneyValue,
				from t in db.Types where t.BoolValue == true select t.MoneyValue);
		}

		[Test]
		public void BoolField4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from t in    Types where t.BoolValue == false select t.MoneyValue,
				from t in db.Types where t.BoolValue == false select t.MoneyValue);
		}

		[Test]
		public void BoolField5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from p in from t in    Types select new { t.MoneyValue, b = !t.BoolValue } where p.b == false select p.MoneyValue,
				from p in from t in db.Types select new { t.MoneyValue, b = !t.BoolValue } where p.b == false select p.MoneyValue);
		}

		[Test]
		public void BoolField6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqualWithinDelta(
				from p in from t in    Types select new { t.MoneyValue, b = !t.BoolValue } where p.b select p.MoneyValue,
				from p in from t in db.Types select new { t.MoneyValue, b = !t.BoolValue } where p.b select p.MoneyValue);
		}

		[Test]
		public void BoolResult1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in    Person select new { p.Patient, IsPatient = p.Patient != null },
				from p in db.Person select new { p.Patient, IsPatient = p.Patient != null });
		}

		[Test]
		public void BoolResult2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in    Person select new { IsPatient = Sql.AsSql(p.Patient != null) },
				from p in db.Person select new { IsPatient = Sql.AsSql(p.Patient != null) });
		}

		[Test]
		public void BoolResult3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in    Person select Sql.AsSql(p.ID == 1),
				from p in db.Person select Sql.AsSql(p.ID == 1));
		}

		[Test]
		[NoBaselines("Server-side guid generation test")]
		public void GuidNew([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in    Types where p.GuidValue != Guid.NewGuid() select p.GuidValue,
				from p in db.Types where p.GuidValue != Guid.NewGuid() select p.GuidValue);
		}

		[Test]
		public void Guid1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in    Types where p.GuidValue == new Guid("D2F970C0-35AC-4987-9CD5-5BADB1757436") select p.GuidValue,
				from p in db.Types where p.GuidValue == new Guid("D2F970C0-35AC-4987-9CD5-5BADB1757436") select p.GuidValue);
		}

		[Test]
		public void Guid2([DataSources] string context)
		{
			var guid3 = new Guid("D2F970C0-35AC-4987-9CD5-5BADB1757436");
			var guid4 = new Guid("40932fdb-1543-4e4a-ac2c-ca371604fb4b");

			var parm = Expression.Parameter(typeof(LinqDataTypes), "p");

			using var db = GetDataContext(context);
			Assert.That(
					db.Types
						.Where(
							Expression.Lambda<Func<LinqDataTypes, bool>>(
								Expression.Equal(
									Expression.PropertyOrField(parm, "GuidValue"),
									Expression.Constant(guid4),
									false,
									typeof(Guid).GetMethodEx("op_Equality")),
								new[] { parm }))
						.Single().GuidValue,
				Is.Not.EqualTo(
					db.Types
						.Where(
							Expression.Lambda<Func<LinqDataTypes, bool>>(
								Expression.Equal(
									Expression.PropertyOrField(parm, "GuidValue"),
									Expression.Constant(guid3),
									false,
									typeof(Guid).GetMethodEx("op_Equality")),
								new[] { parm }))
						.Single().GuidValue));
		}

		[Test]
		public void ContainsGuid([DataSources] string context)
		{
			var ids = new [] { new Guid("D2F970C0-35AC-4987-9CD5-5BADB1757436") };

			using var db = GetDataContext(context);
			AreEqual(
				from p in    Types where ids.Contains(p.GuidValue) select p.GuidValue,
				from p in db.Types where ids.Contains(p.GuidValue) select p.GuidValue);
		}

		[Test]
		[NoBaselines("Server-side guid generation test")]
		public void NewGuid(
			[DataSources(
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllFirebird,
				TestProvName.AllSQLite,
				TestProvName.AllNativeAccess,
				TestProvName.AllSapHana)]
			string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db.Types.Insert(() => new LinqDataTypes
				{
					ID            = 1001,
					MoneyValue    = 1001,
					DateTimeValue = Sql.CurrentTimestamp,
					BoolValue     = true,
					GuidValue     = Sql.NewGuid(),
					BinaryValue   = new Binary(new byte[] { 1 }),
					SmallIntValue = 1001
				});

				var guid = db.Types.Single(_ => _.ID == 1001).GuidValue;

				Assert.That(db.Types.Single(_ => _.GuidValue == guid).ID, Is.EqualTo(1001));
			}
		}

		[Test]
		public void BinaryLength([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			db.Types
				.Where(t => t.ID == 1)
				.Set(t => t.BinaryValue, new Binary(new byte[] { 1, 2, 3, 4, 5 }))
				.Update();

			Assert.That(
				(from t in db.Types where t.ID == 1 select t.BinaryValue!.Length).First(),
				Is.EqualTo(5));

			db.Types
				.Where(t => t.ID == 1)
				.Set(t => t.BinaryValue, (Binary?)null)
				.Update();
		}

		[Test]
		public void InsertBinary1(
			[DataSources(
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllSQLite)]
			string context)
		{
			using var db = GetDataContext(context);
			Binary? data = null;

			db.Types.Delete(_ => _.ID > 1000);
			db.Types.Insert(() => new LinqDataTypes
			{
				ID = 1001,
				BinaryValue = data,
				BoolValue = true,
			});
			db.Types.Delete(_ => _.ID > 1000);
		}

		[Test]
		public void UpdateBinary1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db.Types
					.Where(t => t.ID == 1)
					.Set(t => t.BinaryValue, new Binary(new byte[] { 1, 2, 3, 4, 5 }))
					.Update();

				var g = from t in db.Types where t.ID == 1 select t.BinaryValue;

				foreach (var binary in g)
				{
				}
			}
		}

		[Test]
		public void UpdateBinary2([DataSources(ProviderName.SqlCe)] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var ints     = new[] { 1, 2 };
				var binaries = new[] { new byte[] { 1, 2, 3, 4, 5 }, new byte[] { 5, 4, 3, 2, 1 } };

				for (var i = 1; i <= 2; i++)
				{
					db.Types
						.Where(t => t.ID == ints[i - 1])
						.Set(t => t.BinaryValue, binaries[i - 1])
						.Update();
				}

				var g = from t in db.Types where new[] { 1, 2 }.Contains(t.ID) select t;

				foreach (var binary in g)
					Assert.That(binary.BinaryValue!.ToArray(), Is.EqualTo(binaries[binary.ID - 1]));
			}
		}

		[Test]
		public void DateTime1([DataSources] string context)
		{
			var dt = Types2[3].DateTimeValue;

			using var db = GetDataContext(context);
			AreEqual(
				AdjustExpectedData(db,  from t in    Types2 where t.DateTimeValue!.Value.Date > dt!.Value.Date select t),
										from t in db.Types2 where t.DateTimeValue!.Value.Date > dt!.Value.Date select t);
		}

		[Table]
		sealed class DateBoundRow
		{
			[Column]                               public int      Id    { get; set; }
			[Column(DataType = DataType.DateTime)] public DateTime Value { get; set; }
		}

		/// <summary>
		/// A bound compared against a date-truncated column keeps its own type rather than taking the column's.
		/// </summary>
		/// <remarks>
		/// The descriptor walk sees through a cast that kept the CLR type, which is what lets a value converter be
		/// found underneath one. A cast can keep the CLR type and change the database type all the same -
		/// <c>CAST(x AS Date)</c> over a <c>datetime</c> column - and typing the bound from the column then narrows
		/// its domain to the column's. SQL Server's <c>datetime</c> begins in 1753, so a bound before that reached
		/// the driver as a value it cannot represent and the query failed with <em>SqlDateTime overflow</em> where
		/// it had answered.
		/// <para>
		/// From 2008 up, where there is a <c>date</c> type to cast to and a <c>datetime2</c> to write the bound down
		/// as. SQL Server 2005 has neither: <c>.Date</c> truncates through <c>DateAdd</c>/<c>DateDiff</c> rather than
		/// a cast, and its own default for <see cref="DateTime"/> is <c>datetime</c>, so a bound before 1753 is out
		/// of reach there however it is typed.
		/// </para>
		/// </remarks>
		[Test]
		public void ADateBoundBeforeTheColumnsRange([IncludeDataSources(false, TestProvName.AllSqlServer2008Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new DateBoundRow { Id = 1, Value = new DateTime(2009, 9, 20) },
			});

			// A captured local, so the bound reaches the statement as a parameter rather than as an inlined literal.
			var bound = new DateTime(1700, 1, 1);

			t.Count(r => r.Value.Date > bound).ShouldBe(1);
		}

		[Test]
		public void DateTime21([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			var pdt = db.Types2.First(t => t.ID == 1).DateTimeValue;
			var dt  = DateTime.Parse("2010-12-14T05:00:07.4250141Z", DateTimeFormatInfo.InvariantInfo);

			db.Types2.Update(t => t.ID == 1, t => new LinqDataTypes2 { DateTimeValue = dt });

			var dt2 = db.Types2.First(t => t.ID == 1).DateTimeValue;

			db.Types2.Update(t => t.ID == 1, t => new LinqDataTypes2 { DateTimeValue = pdt });

			Assert.That(dt2!.Value.Ticks, Is.Not.EqualTo(dt.Ticks));
		}

		[Test]
		public void DateTime22(
			[DataSources(
				TestProvName.AllSQLite,
				ProviderName.SqlCe,
				TestProvName.AllAccess,
				TestProvName.AllSqlServer2005,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllFirebird,
				TestProvName.AllOracle,
				TestProvName.AllPostgreSQL,
				TestProvName.AllMySql,
				TestProvName.AllSybase,
				TestProvName.AllSapHana,
				TestProvName.AllYdb)]
			string context)
		{
			using var db = GetDataContext(context);
			var pdt = db.Types2.First(t => t.ID == 1).DateTimeValue2;
			var dt  = DateTime.Parse("2010-12-14T05:00:07.4250141Z", DateTimeFormatInfo.InvariantInfo);

			db.Types2.Update(t => t.ID == 1, t => new LinqDataTypes2 { DateTimeValue2 = dt });

			var dt2 = db.Types2.First(t => t.ID == 1).DateTimeValue2;

			db.Types2.Update(t => t.ID == 1, t => new LinqDataTypes2 { DateTimeValue2 = pdt });

			if (context.IsAnyOf(ProviderName.ClickHouseMySql, TestProvName.AllDuckDB))
				dt = dt.AddTicks(-dt.Ticks % 10);

			Assert.That(dt2, Is.EqualTo(dt));
		}

		[Test]
		public void DateTime23(
			[DataSources(
				TestProvName.AllSQLite,
				ProviderName.SqlCe,
				TestProvName.AllAccess,
				TestProvName.AllSqlServer2005,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllFirebird,
				TestProvName.AllOracle,
				TestProvName.AllPostgreSQL,
				TestProvName.AllMySql,
				TestProvName.AllSybase,
				TestProvName.AllSapHana,
				TestProvName.AllYdb)]
			string context)
		{
			using var db = GetDataContext(context);
			var pdt = db.Types2.First(t => t.ID == 1).DateTimeValue2;
			var dt  = DateTime.Parse("2010-12-14T05:00:07.4250141Z", DateTimeFormatInfo.InvariantInfo);

			db.Types2
				.Where(t => t.ID == 1)
			.Set(_ => _.DateTimeValue2, dt)
				.Update();

			var dt2 = db.Types2.First(t => t.ID == 1).DateTimeValue2;

			db.Types2.Update(t => t.ID == 1, t => new LinqDataTypes2 { DateTimeValue2 = pdt });

			if (context.IsAnyOf(ProviderName.ClickHouseMySql, TestProvName.AllDuckDB))
				dt = dt.AddTicks(-dt.Ticks % 10);

			Assert.That(dt2, Is.EqualTo(dt));
		}

		[Test]
		public void DateTime24(
			[DataSources(
				TestProvName.AllSQLite,
				ProviderName.SqlCe,
				TestProvName.AllAccess,
				TestProvName.AllSqlServer2005,
				ProviderName.DB2,
				TestProvName.AllInformix,
				TestProvName.AllFirebird,
				TestProvName.AllOracle,
				TestProvName.AllPostgreSQL,
				TestProvName.AllMySql,
				TestProvName.AllSybase,
				TestProvName.AllSapHana,
				TestProvName.AllYdb)]
			string context)
		{
			using var db = GetDataContext(context);
			var pdt = db.Types2.First(t => t.ID == 1).DateTimeValue2;
			var dt  = DateTime.Parse("2010-12-14T05:00:07.4250141Z", DateTimeFormatInfo.InvariantInfo);
			var tt  = db.Types2.First(t => t.ID == 1);

			tt.DateTimeValue2 = dt;

			db.Update(tt);

			var dt2 = db.Types2.First(t => t.ID == 1).DateTimeValue2;

			db.Types2.Update(t => t.ID == 1, t => new LinqDataTypes2 { DateTimeValue2 = pdt });

			if (context.IsAnyOf(ProviderName.ClickHouseMySql, TestProvName.AllDuckDB))
				dt = dt.AddTicks(-dt.Ticks % 10);

			Assert.That(dt2, Is.EqualTo(dt));
		}

		[Test]
		// PostgreSQL 9.4+ (make_timestamp)
		public void DateTimeArray1([DataSources(TestProvName.AllPostgreSQL93Minus)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				AdjustExpectedData(db,  from t in    Types2 where new DateTime?[] { new DateTime(2001, 1, 11, 1, 11, 21, 100) }.Contains(t.DateTimeValue) select t),
										from t in db.Types2 where new DateTime?[] { new DateTime(2001, 1, 11, 1, 11, 21, 100) }.Contains(t.DateTimeValue) select t);
		}

		[Test]
		public void DateTimeArray2([DataSources(TestProvName.AllAccessOleDb)] string context)
		{
			var arr = new DateTime?[] { new DateTime(2001, 1, 11, 1, 11, 21, 100), new DateTime(2012, 11, 7, 19, 19, 29, 90) };

			using var db = GetDataContext(context);
				AreEqual(
				AdjustExpectedData(db, from t in Types2 where arr.Contains(t.DateTimeValue) select t),
											from t in db.Types2 where arr.Contains(t.DateTimeValue) select t);
		}

		[Test]
		public void DateTimeArray3([DataSources(TestProvName.AllAccessOleDb)] string context)
		{
			var arr = new List<DateTime?> { new DateTime(2001, 1, 11, 1, 11, 21, 100) };

			using var db = GetDataContext(context);
			AreEqual(
				AdjustExpectedData(db,  from t in    Types2 where arr.Contains(t.DateTimeValue) select t),
										from t in db.Types2 where arr.Contains(t.DateTimeValue) select t);
		}

		[Test]
		public void DateTimeParams([DataSources] string context)
		{
			var arr = new List<DateTime?>
			{
				new DateTime(1992, 1, 11, 1, 11, 21, 100),
				new DateTime(1993, 1, 11, 1, 11, 21, 100)
			};

			using var db = GetDataContext(context);
			foreach (var dateTime in arr)
			{
				var dt = DateTimeParams(db, dateTime);
				Assert.That(dt, Is.EqualTo(dateTime));
			}
		}

		static DateTime DateTimeParams(ITestDataContext db, DateTime? dateTime)
		{
			var q =
				from t in db.Types2
				where t.DateTimeValue > dateTime
				select new
					{
						t.DateTimeValue,
						dateTime!.Value
					};

			return q.First().Value;
		}

		[Test]
		public void Nullable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in    Parent select new { Value = p.Value1.GetValueOrDefault() },
				from p in db.Parent select new { Value = p.Value1.GetValueOrDefault() });
		}

		[Test]
		public void Unicode([DataSources(
			TestProvName.AllInformix, TestProvName.AllFirebird, TestProvName.AllSybase)]
			string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db.BeginTransaction();

				db.Insert(new Person()
				{
					ID        = 100,
					FirstName = "擊敗奴隸",
					LastName  = "Юникодкин",
					Gender    = Gender.Male
				});

				var person = db.Person.Single(p => p.FirstName == "擊敗奴隸" && p.LastName == "Юникодкин");

				Assert.That(person, Is.Not.Null);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(person.FirstName, Is.EqualTo("擊敗奴隸"));
					Assert.That(person.LastName, Is.EqualTo("Юникодкин"));
				}
			}
		}

		[Test]
		public void TestCultureInfo([DataSources(TestProvName.AllInformix)] string context)
		{
			var current = Thread.CurrentThread.CurrentCulture;

			Thread.CurrentThread.CurrentCulture = new CultureInfo("ru-RU");

			using (var db = GetDataContext(context))
			AreEqual(
				from t in    Types where t.MoneyValue > 0.5m select t,
				from t in db.Types where t.MoneyValue > 0.5m select t);

			Thread.CurrentThread.CurrentCulture = current;
		}

		[Test]
		public void SmallInt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t1 in GetTypes(context)
				join t2 in GetTypes(context) on t1.SmallIntValue equals t2.ID
				select t1,
				from t1 in db.Types
				join t2 in db.Types on t1.SmallIntValue equals t2.ID
				select t1);
		}

		[Table("Person", IsColumnAttributeRequired=false)]
		public class PersonCharTest
		{
			public int     PersonID;
			public string  FirstName = null!;
			public string  LastName  = null!;
			public string? MiddleName;
			public char    Gender;
		}

		[Test]
		public void CharTest11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person                        where p.Gender == Gender.Male select p.ID,
				from p in db.GetTable<PersonCharTest>() where p.Gender == 'M'         select p.PersonID);
		}

		[Test]
		public void CharTest12([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person                        where p.Gender == Gender.Male select p.ID,
				from p in db.GetTable<PersonCharTest>() where p.Gender == 77          select p.PersonID);
		}

		[Test]
		public void CharTest2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Person                        where p.Gender == Gender.Male select p.ID,
				from p in db.GetTable<PersonCharTest>() where 'M' == p.Gender         select p.PersonID);
		}

		[Test]
		public void BoolTest31([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				AdjustExpectedData(db,  from t in Types2 where (t.BoolValue ?? false) select t),
										from t in db.Types2 where t.BoolValue!.Value select t);
		}

		[Test]
		public void BoolTest32([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				AdjustExpectedData(db,  from t in Types2 where (t.BoolValue ?? false) select t),
										from t in db.Types2 where t.BoolValue == true select t);
		}

		[Test]
		public void BoolTest33([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				AdjustExpectedData(db,  from t in Types2 where (t.BoolValue ?? false) select t),
										from t in db.Types2 where true == t.BoolValue select t);
		}

		[Test]
		public void LongTest1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			uint value = 0;

			var q =
				from t in db.Types2
				where t.BigIntValue == value
				select t;

			q.ToList();
		}

		[Test]
		public void CompareNullableInt([DataSources] string context)
		{
			int? param = null;

			using (var db = GetDataContext(context))
				AreEqual(
					from t in    Parent where param == null || t.Value1 == param select t,
					from t in db.Parent where param == null || t.Value1 == param select t);

			param = 1;

			using (var db = GetDataContext(context))
				AreEqual(
					from t in    Parent where param == null || t.Value1 == param select t,
					from t in db.Parent where param == null || t.Value1 == param select t);
		}

		[Test]
		public void CompareNullableBoolean1([DataSources] string context)
		{
			bool? param = null;

			using (var db = GetDataContext(context))
				AreEqual(
					from t in GetTypes(context) where param == null || t.BoolValue == param select t,
					from t in db.Types          where param == null || t.BoolValue == param select t);

			param = true;

			using (var db = GetDataContext(context))
				AreEqual(
					from t in GetTypes(context) where param == null || t.BoolValue == param select t,
					from t in db.Types          where param == null || t.BoolValue == param select t);
		}

		[Test]
		public void CompareNullableBoolean2([DataSources] string context)
		{
			short? param1 = null;
			bool?  param2 = null;

			using (var db = GetDataContext(context))
				AreEqual(
					from t1 in GetTypes(context)
					join t2 in GetTypes(context) on t1.ID equals t2.ID
					where (param1 == null || t1.SmallIntValue == param1) && (param2 == null || t1.BoolValue == param2)
					select t1,
					from t1 in db.Types
					join t2 in db.Types on t1.ID equals t2.ID
					where (param1 == null || t1.SmallIntValue == param1) && (param2 == null || t1.BoolValue == param2)
					select t1);

			//param1 = null;
			param2 = false;

			using (var db = GetDataContext(context))
				AreEqual(
					from t1 in GetTypes(context)
					join t2 in GetTypes(context) on t1.ID equals t2.ID
					where (param1 == null || t1.SmallIntValue == param1) && (param2 == null || t1.BoolValue == param2)
					select t1,
					from t1 in db.Types
					join t2 in db.Types on t1.ID equals t2.ID
					where (param1 == null || t1.SmallIntValue == param1) && (param2 == null || t1.BoolValue == param2)
					select t1);
		}

		[Test]
		public void CompareNullableBoolean3([DataSources] string context)
		{
			short? param1 = null;
			bool?  param2 = false;

			using var db = GetDataContext(context);
			AreEqual(
				from t in GetTypes(context) where (param1 == null || t.SmallIntValue == param1) && (param2 == null || t.BoolValue == param2) select t,
				from t in db.Types          where (param1 == null || t.SmallIntValue == param1) && (param2 == null || t.BoolValue == param2) select t);
		}

		// AllTypes is mess...
		[Table]
		[Table("ALLTYPES", Configuration = ProviderName.DB2)]
		sealed class AllTypes
		{
			[Column] public int     ID             { get; set; }

			[Column]
			[Column("REALDATATYPE", Configuration = ProviderName.DB2)]
			[Column("realDataType", Configuration = ProviderName.Informix)]
			[Column("realDataType", Configuration = ProviderName.Oracle)]
			[Column("realDataType", Configuration = ProviderName.PostgreSQL)]
			[Column("realDataType", Configuration = ProviderName.SapHana)]
			[Column("realDataType", Configuration = ProviderName.SqlCe)]
			[Column("realDataType", Configuration = ProviderName.SqlServer)]
			[Column("realDataType", Configuration = ProviderName.Sybase)]
			public float? floatDataType { get; set; }

			[Column]
			[Column("DOUBLEDATATYPE", Configuration = ProviderName.DB2)]
			[Column("realDataType"  , Configuration = ProviderName.Access)]
			[Column("realDataType"  , Configuration = ProviderName.SQLite)]
			[Column("floatDataType" , Configuration = ProviderName.Informix)]
			[Column("floatDataType" , Configuration = ProviderName.Oracle)]
			[Column("floatDataType" , Configuration = ProviderName.SapHana)]
			[Column("floatDataType" , Configuration = ProviderName.SqlCe)]
			[Column("floatDataType" , Configuration = ProviderName.SqlServer)]
			[Column("floatDataType" , Configuration = ProviderName.Sybase)]
			public double? doubleDataType { get; set; }
		}

		[Test]
		public void TestSpecialValues(
			[DataSources(
				TestProvName.AllSQLite,
				TestProvName.AllAccess,
				TestProvName.AllInformix,
				TestProvName.AllSybase,
				TestProvName.AllSqlServer,
				TestProvName.AllMySql,
				TestProvName.AllSapHana,
				ProviderName.DB2,
				// SQL CE allows special values using parameters, but no idea how to generate them as literal
				ProviderName.SqlCe
				)] string context,
			[Values] bool inline)
		{
			// Firebird25: https://github.com/FirebirdSQL/firebird/issues/6750
			var skipFloatInf = context.IsAnyOf(ProviderName.Firebird25) && inline;
			var skipId       = context.IsAnyOf(ProviderName.DB2) || context.IsAnyOf(TestProvName.AllSybase) || context.IsAnyOf(ProviderName.SqlCe);

			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db.InlineParameters = inline;

				var maxID = db.GetTable<AllTypes>().Select(_ => _.ID).Max();
				var real  = float.NaN;
				var dbl   = double.NaN;
				if (skipId)
					db.GetTable<AllTypes>().Insert(() => new AllTypes()
					{
						floatDataType = real,
						doubleDataType = dbl,
					});
				else
					db.GetTable<AllTypes>().Insert(() => new AllTypes()
					{
						ID             = 1000,
						floatDataType  = real,
						doubleDataType = dbl,
					});
				real = skipFloatInf ? float.NaN : float.NegativeInfinity;
				dbl  = double.NegativeInfinity;
				if (skipId)
					db.GetTable<AllTypes>().Insert(() => new AllTypes()
					{
						floatDataType  = real,
						doubleDataType = dbl,
					});
				else
					db.GetTable<AllTypes>().Insert(() => new AllTypes()
					{
						ID             = 1001,
						floatDataType  = real,
						doubleDataType = dbl,
					});
				real = skipFloatInf ? float.NaN : float.PositiveInfinity;
				dbl  = double.PositiveInfinity;
				if (skipId)
					db.GetTable<AllTypes>().Insert(() => new AllTypes()
					{
						floatDataType  = real,
						doubleDataType = dbl,
					});
				else
					db.GetTable<AllTypes>().Insert(() => new AllTypes()
					{
						ID             = 1002,
						floatDataType  = real,
						doubleDataType = dbl,
					});

				var res = db.GetTable<AllTypes>()
					.Where(_ => _.ID > maxID)
					.OrderBy(_ => _.ID)
					.Select(_ => new { _.floatDataType, _.doubleDataType})
					.ToArray();

				Assert.That(res, Has.Length.EqualTo(3));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].floatDataType, Is.NaN);
					Assert.That(res[0].doubleDataType, Is.NaN);

					Assert.That(res[1].floatDataType, Is.Not.Null);
					Assert.That(res[1].doubleDataType, Is.Not.Null);
				}

				if (skipFloatInf)
					Assert.That(res[0].floatDataType, Is.NaN);
				else
					Assert.That(float.IsNegativeInfinity(res[1].floatDataType!.Value), Is.True);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(double.IsNegativeInfinity(res[1].doubleDataType!.Value), Is.True);

					Assert.That(res[2].floatDataType, Is.Not.Null);
					Assert.That(res[2].doubleDataType, Is.Not.Null);
				}

				if (skipFloatInf)
					Assert.That(res[0].floatDataType, Is.NaN);
				else
					Assert.That(float.IsPositiveInfinity(res[2].floatDataType!.Value), Is.True);
				Assert.That(double.IsPositiveInfinity(res[2].doubleDataType!.Value), Is.True);
			}
		}

		[ActiveIssue(4469, Configurations = [TestProvName.AllSQLite], ErrorMessage = "Assert.That(Math.Round(result.Decimal, 5), Is.EqualTo(Math.Round(NumericDivisionTable.Data[0].Decimal / param, 5)))",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. The decimal division loses its scale on SQLite - the constant-versus-variable datatype difference #4469 reports.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4469")]
		public void DivisionByIntParameterKeepsScale([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumericDivisionTable.Data);
			db.InlineParameters = inline;

			var param = 33;

			var result = (from v in tb
						 select new
						 {
							 Integer = Sql.AsSql(v.Integer / param),
							 Decimal = Sql.AsSql(v.Decimal / param),
							 Double = Sql.AsSql(v.Double / param),
						 })
						 .Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.Integer, Is.EqualTo(NumericDivisionTable.Data[0].Integer / param));
				Assert.That(Math.Round(result.Decimal, 5), Is.EqualTo(Math.Round(NumericDivisionTable.Data[0].Decimal / param, 5)));
				Assert.That(result.Double, Is.EqualTo(NumericDivisionTable.Data[0].Double / param));
			}
		}

		// Split by the inline argument, because the two arms are not equally broken: inlined, the division loses
		// its scale on every SQLite driver; as a parameter, only the Classic ones still get it wrong. A gate cannot
		// target a [Values] argument, so one gate over both marked the working cases as failing.
		[ActiveIssue(4469, Configurations = [TestProvName.AllSQLite], ErrorMessage = "Math.Round(result.Integer, 5)",
			Details = "the division loses its scale, so the result rounds to 3 where 3.0303 is due - the constant-versus-variable datatype difference #4469 reports.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4469")]
		public void DivisionByDecimalParameterKeepsScaleInlined([DataSources] string context)
		{
			DivisionByDecimalParameterCore(context, inline: true);
		}

		[ActiveIssue(4469, Configurations = [TestProvName.AllSQLiteClassic], ErrorMessage = "Math.Round(result.Integer, 5)",
			Details = "as DivisionByDecimalParameterKeepsScaleInlined, but Microsoft.Data.Sqlite keeps the scale when the divisor travels as a parameter.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4469")]
		public void DivisionByDecimalParameterKeepsScale([DataSources] string context)
		{
			DivisionByDecimalParameterCore(context, inline: false);
		}

		void DivisionByDecimalParameterCore(string context, bool inline)
		{
			if (context.IsAnyOf(TestProvName.AllFirebirdLess4) && !inline)
				Assert.Ignore("Hard-to-workaround overflow bug");

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumericDivisionTable.Data);
			db.InlineParameters = inline;

			var param = 33m;

			var result = (from v in tb
						  select new
						  {
							  Integer = Sql.AsSql(v.Integer / param),
							  Decimal = Sql.AsSql(v.Decimal / param),
							  Double  = Sql.AsSql(v.Double / (double)param),
						  })
						 .Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Math.Round(result.Integer, 5), Is.EqualTo(Math.Round(NumericDivisionTable.Data[0].Integer / param, 5)));
				Assert.That(Math.Round(result.Decimal, 5), Is.EqualTo(Math.Round(NumericDivisionTable.Data[0].Decimal / param, 5)));
				Assert.That(result.Double, Is.EqualTo(NumericDivisionTable.Data[0].Double / (double)param));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4469")]
		public void DivisionByDoubleParameterKeepsScale([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumericDivisionTable.Data);
			db.InlineParameters = inline;

			var param = 33D;

			var result = (from v in tb
						  select new
						  {
							  Integer = Sql.AsSql(v.Integer / param),
							  Decimal = Sql.AsSql((double)v.Decimal / param),
							  Double = Sql.AsSql(v.Double / param),
						  })
						 .Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(Math.Round(result.Integer, 5), Is.EqualTo(Math.Round(NumericDivisionTable.Data[0].Integer / param, 5)));
				Assert.That(Math.Round(result.Decimal, 5), Is.EqualTo(Math.Round((double)NumericDivisionTable.Data[0].Decimal / param, 5)));
				Assert.That(Math.Round(result.Double, 5), Is.EqualTo(Math.Round(NumericDivisionTable.Data[0].Double / param, 5)));
			}
		}

		// A conversion of an integer operand to a wider or floating type decides the type the database computes in
		// when the other operand is an integer too: without it 1.0 / (double)x.Value is an integer division (the
		// literal is written as 1), and int.MaxValue * (long)x.Value an int overflow. Beside a floating or decimal
		// operand the database promotes the integer itself, and a cast must not narrow it.

		[ActiveIssue(Configuration = TestProvName.AllMySql57, ErrorMessage = "should be within{0}1E-09d",
			Details = "no-issue: MySQL 5.7 has no CAST AS DOUBLE, so the widening is written as DECIMAL(29, 10), and a decimal division keeps four digits of scale (0.3333) - as on master, where 1 / x.Int gives 0.3333 too.")]
		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionByIntegerConvertedToDoubleKeepsFraction([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			var result = tb
				.Select(x => new
				{
					CastColumn      = 1.0 / (double)x.Value,
					CastInSum       = 1.0 / (60 + (double)x.Value),
					ImplicitInt     = 1.0 / x.Value,
					ImplicitLongSum = 1.0 / (60 + x.Big),
					ImplicitNull    = 1.0 / x.Nullable,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.CastColumn.ShouldBe(1.0 / 3, 1e-9);
				result.CastInSum.ShouldBe(1.0 / 63, 1e-9);
				result.ImplicitInt.ShouldBe(1.0 / 3, 1e-9);
				result.ImplicitLongSum.ShouldBe(1.0 / 63, 1e-9);
				result.ImplicitNull!.Value.ShouldBe(1.0 / 3, 1e-9);
			}
		}

		[ActiveIssue(Configuration = TestProvName.AllMySql57, ErrorMessage = "should be within{0}1E-09d",
			Details = "no-issue: MySQL 5.7 has no CAST AS DOUBLE, so the widening is written as DECIMAL(29, 10), and a decimal division keeps four digits of scale (0.3333) - as on master, where 1 / x.Int gives 0.3333 too.")]
		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void ArithmeticOnIntegerConvertedToDoubleKeepsFraction([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			var result = tb
				.Select(x => new
				{
					Subtract = (1.0 - x.Value) / 4,
					Multiply = 2.0 * x.Value / 4,
					Modulo   = (10.0 % x.Value) / 4,
					Negate   = 4.0 / -x.Value,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Subtract.ShouldBe(-0.5, 1e-9);
				result.Multiply.ShouldBe(1.5, 1e-9);
				result.Modulo.ShouldBe(0.25, 1e-9);
				result.Negate.ShouldBe(-4.0 / 3, 1e-9);
			}
		}

		[ActiveIssue(5611, Configurations = [TestProvName.AllSQLite], ErrorMessage = "should be{0}0.3333m{1}but was",
			Details = "the decimal division loses its scale on SQLite: a CAST to Decimal keeps an integer value an integer.")]
		[ActiveIssue(6789, Configuration = TestProvName.AllFirebird, ErrorMessage = "should be{0}0.3333m{1}but was",
			Details = "Firebird gives a decimal division the sum of its operands' scales, so 1 / CAST(x AS Decimal(10, 0)) has scale 0 - as on master, where the operand was not cast at all.")]
		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionByIntegerConvertedToDecimalKeepsFraction([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			var result = tb
				.Select(x => new
				{
					Implicit = 1m / x.Value,
					Cast     = 1m / (decimal)x.Big,
				})
				.Single();

			// Four digits: MySQL and MariaDB give a decimal division four digits of scale more than the dividend's
			// (div_precision_increment), so 1 / 3 is 0.3333 there.
			using (Assert.EnterMultipleScope())
			{
				Math
					.Round(result.Implicit, 4)
					.ShouldBe(0.3333m);
				Math
					.Round(result.Cast, 4)
					.ShouldBe(0.3333m);
			}
		}

		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file. An ACCDB stores it, but Access writes no numeric cast, so the product stays a 32-bit integer
		// and overflows - the same SQL as without the widening.
		[ThrowsForProvider(typeof(OverflowException), TestProvName.AccessLibRedAccdb)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void MultiplicationByIntegerConvertedToLongDoesNotOverflow([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			var result = tb
				.Select(x => int.MaxValue * (long)x.Value)
				.Single();

			result.ShouldBe(int.MaxValue * 3L);
		}

		[ActiveIssue(Configuration = TestProvName.AllMySql57, ErrorMessage = "should be within{0}1E-09d",
			Details = "no-issue: MySQL 5.7 has no CAST AS DOUBLE, so the widening is written as DECIMAL(29, 10), and a decimal division keeps four digits of scale (0.3333) - as on master, where 1 / x.Int gives 0.3333 too.")]
		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfInlinedParameterByIntegerKeepsFraction([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			var one = 1.0;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			db.InlineParameters = true;

			var result = tb
				.Select(x => one / x.Value)
				.Single();

			result.ShouldBe(1.0 / 3, 1e-9);
		}

		// Sybase read through AseClient on .NET 11 gives decimals noise in the last digits (4.5000000000000002498m), with or
		// without the widening, so the decimal results below are compared within this tolerance.
		const decimal DecimalTolerance = 0.000000001m;

		[ActiveIssue(5611, Configurations = [TestProvName.AllSQLite], ErrorMessage = "should be{0}25000000.125m{1}but was",
			Details = "the decimal division loses its scale on SQLite: a CAST to Decimal keeps an integer value an integer.")]
		[ActiveIssue(6789, Configuration = TestProvName.AllFirebird, ErrorMessage = "should be{0}25000000.125m{1}but was",
			Details = "Firebird gives a decimal division the sum of its operands' scales, so (1 * CAST(x AS Decimal(10, 0))) / 8 has scale 0 - as on master, where the operand was not cast at all.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfLargeIntegerConvertedToDecimalDoesNotOverflow([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 3)
				.Select(x => 1m * x.Value / 8)
				.Single();

			result.ShouldBe(25_000_000.125m, DecimalTolerance);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfDecimalByLargeIntegerDoesNotOverflow([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 2)
				.Select(x => 999_999_999m % x.Value)
				.Single();

			result.ShouldBe(199_999_999m);
		}

		[ActiveIssue(5994, Configuration = $"{ProviderName.DB2},{TestProvName.AllSapHana}", ErrorMessage = "should be{0}1.5d{1}but was",
			Details = "DB2 and SAP HANA type a parameter from the integer column beside it, so 0.5 and 1.5 are read as integers; the SQL has no widening cast to change, and is the same without this change.")]
		[ActiveIssue(6788, Configuration = ProviderName.InformixDB2, ErrorMessage = "should be{0}4.5m{1}but was",
			Details = "Informix gives @rate::Decimal(2, 1) * an integer column no fraction (5.0); the SQL has no widening cast to change, and is the same without this change.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void FractionalParameterBesideNullableInteger([DataSources] string context)
		{
			var factor = 0.5;
			var rate   = 1.5m;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => new
				{
					Double  = factor * x.Nullable,
					Decimal = rate * x.Nullable,
					Sum     = factor + x.Nullable,
					Divided = factor / x.Nullable,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Double.ShouldBe(1.5);
				result.Decimal!.Value.ShouldBe(4.5m, DecimalTolerance);
				result.Sum.ShouldBe(3.5);
				// MySQL computes the division in decimals, to five digits, when the client writes the double parameter
				// into the command text as a literal (MySql.Data).
				result.Divided!.Value.ShouldBe(0.5 / 3, 1e-4);
			}

			tb
				.Count(x => factor * x.Nullable > 1)
				.ShouldBe(3);
		}

		[ActiveIssue(5994, Configuration = $"{ProviderName.DB2},{TestProvName.AllSapHana}", ErrorMessage = "should be{0}1.5d{1}but was",
			Details = "DB2 and SAP HANA type a parameter from the integer column beside it, so 0.5 and 1.5 are read as integers; the SQL has no widening cast to change, and is the same without this change.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void FractionalValueBesideConvertedInteger([DataSources] string context)
		{
			var factor = 0.5;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => new { Parameter = factor * x.Value, Constant = 1.5m * x.Value })
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Parameter.ShouldBe(1.5);
				result.Constant.ShouldBe(4.5m, DecimalTolerance);
			}
		}

		[ActiveIssue(5994, Configuration = $"{ProviderName.DB2},{TestProvName.AllSapHana}", ErrorMessage = "should be{0}300000000m{1}but was",
			Details = "DB2 and SAP HANA type a parameter from the integer column beside it, so 0.5 and 1.5 are read as integers; the SQL has no widening cast to change, and is the same without this change.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DecimalBesideLargeIntegerDoesNotOverflow([DataSources] string context)
		{
			var price = 1.5m;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 2)
				.Select(x => new
				{
					Parameter  = price * x.Value,
					Expression = (x.Price + 1) * x.Value,
					Constant   = 1.5m * x.Value,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Parameter.ShouldBe(300_000_000m);
				result.Expression.ShouldBe(700_000_000m);
				result.Constant.ShouldBe(300_000_000m);
			}

			tb
				.GroupBy(x => 1)
				.Select(g => g.Sum(x => x.Price) * g.Sum(x => x.Value))
				.Single()
				.ShouldBe(7.5m * 400_000_004);
		}

		// The value of an inlined parameter is not known when the query is translated, so a fractional one must not be
		// taken for an integer: the remainder of 10.5 by 3 is 1.5, not a whole number.
		[ActiveIssue(6790, Configurations = [TestProvName.AllSQLite, TestProvName.AllFirebird, TestProvName.AllSqlCe, TestProvName.AllAccess, TestProvName.AllInformix], ErrorMessage = "should be{0}1.5m{1}but was",
			Details = "the remainder of a fractional dividend is computed over integers: SQLite's % casts its operands to INTEGER, Firebird's MOD rounds a fractional argument, SQL CE casts the dividend to Int, Access's MOD rounds its operands, and Informix's MOD returns 1 - as on master. Informix is not measured here.")]
		[ActiveIssue(6384, Configuration = TestProvName.AllDB2, ErrorMessage = "should be{0}1.5m{1}but was",
			Details = "DB2 writes MOD(INT(left), right), so the fraction of the dividend is dropped - as on master.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfInlinedDecimalParameterKeepsFraction([DataSources] string context)
		{
			var rate = 10.5m;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			db.InlineParameters = true;

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => rate % x.Value)
				.Single();

			result.ShouldBe(1.5m, DecimalTolerance);
		}

		// As RemainderOfInlinedDecimalParameterKeepsFraction, for a double and a float.
		[ActiveIssue(6790, Configurations = [TestProvName.AllSQLite, TestProvName.AllFirebird, TestProvName.AllSqlCe, TestProvName.AllAccess, TestProvName.AllSqlServer, TestProvName.AllInformix], ErrorMessage = "should be within{0}1.5d{1}but was",
			Details = "the remainder of a fractional dividend is computed over integers: SQLite's % casts its operands to INTEGER, Firebird's MOD rounds a fractional argument, SQL CE and SQL Server convert the dividend to Int, Access's MOD rounds its operands, and Informix's MOD returns 1 - as on master. Informix is not measured here.")]
		[ActiveIssue(6384, Configuration = TestProvName.AllDB2, ErrorMessage = "should be within{0}1.5d{1}but was",
			Details = "DB2 writes MOD(INT(left), right), so the fraction of the dividend is dropped - as on master.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfInlinedFloatingParameterKeepsFraction([DataSources] string context)
		{
			var factor = 10.5;
			var ratio  = 10.5f;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			db.InlineParameters = true;

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => new
				{
					Double = factor % x.Value,
					Single = ratio % x.Value,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Double.ShouldBe(1.5, 1e-9);
				result.Single.ShouldBe(1.5f, 1e-6f);
			}
		}

		// A coalesce is typed by its first operand, an int here, while its value is the fractional second one: the remainder
		// over it is not one of integers.
		[ActiveIssue(6790, Configurations = [TestProvName.AllSQLite, TestProvName.AllFirebird, TestProvName.AllAccess, TestProvName.AllInformix], ErrorMessage = "should be{0}1.5m{1}but was",
			Details = "the remainder of a fractional dividend is computed over integers: SQLite's % casts its operands to INTEGER, Firebird's MOD rounds a fractional argument, Access's MOD rounds its operands, and Informix's MOD returns 1 - as on master. Informix is not measured here.")]
		[ActiveIssue(6820, Configuration = TestProvName.AllYdb, ErrorMessage = "uncompatible coalesce types",
			Details = "the conversion of the integer to decimal inside the coalesce is dropped, and YQL refuses a coalesce of an Int32 and a Decimal - as on master.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe,
			Details = "SQL CE takes no remainder of a numeric or floating operand (its documentation: modulo is not supported on real, float, money and numeric), and a coalesce typed int by its first operand is not cast to Int - as on master. Not measured here: no SQL CE on Linux.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfCoalesceKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CoalesceOperandTable.Data);

			var result = tb
				.Select(x => new
				{
					Literal = (x.Nullable ?? 10.5m) % x.Value,
					Column  = (x.Nullable ?? x.Price) % x.Value,
					Divisor = 10.00m % (x.Nullable ?? 2.75m),
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Literal.ShouldBe(1.5m, DecimalTolerance);
				result.Column.ShouldBe(1.5m, DecimalTolerance);
				result.Divisor.ShouldBe(1.75m, DecimalTolerance);

				tb
					.Sum(x => (x.Nullable ?? 10.5m) % x.Value)
					.ShouldBe(1.5m, DecimalTolerance);

				tb
					.Count(x => (x.Nullable ?? 10.5m) % x.Value > 1.25m && (x.Nullable ?? 10.5m) % x.Value < 1.75m)
					.ShouldBe(1);

				tb
					.Select(x => new { Coalesced = x.Nullable ?? 10.5m, x.Value })
					.Distinct()
					.Select(x => x.Coalesced % x.Value)
					.Single()
					.ShouldBe(1.5m, DecimalTolerance);
			}
		}

		// As RemainderOfCoalesceKeepsFraction, with a parameter as the second operand of the coalesce.
		[ActiveIssue(6790, Configurations = [TestProvName.AllSQLite, TestProvName.AllFirebird, TestProvName.AllAccess, TestProvName.AllInformix], ErrorMessage = "should be{0}1.5m{1}but was",
			Details = "the remainder of a fractional dividend is computed over integers: SQLite's % casts its operands to INTEGER, Firebird's MOD rounds a fractional argument, Access's MOD rounds its operands, and Informix's MOD returns 1 - as on master. Informix is not measured here.")]
		[ActiveIssue(6820, Configurations = [TestProvName.AllDuckDB, TestProvName.AllSapHana], ErrorMessage = "should be{0}1.5m{1}but was",
			Details = "the conversion of the integer to decimal inside the coalesce is dropped, and DuckDB and SAP HANA type the parameter beside it as an integer, so 10.5 is read as 10 - as on master. SAP HANA is not measured here.")]
		[ActiveIssue(6820, Configuration = TestProvName.AllYdb, ErrorMessage = "uncompatible coalesce types",
			Details = "the conversion of the integer to decimal inside the coalesce is dropped, and YQL refuses a coalesce of an Int32 and a Decimal - as on master.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe,
			Details = "SQL CE takes no remainder of a numeric or floating operand (its documentation: modulo is not supported on real, float, money and numeric), and a coalesce typed int by its first operand is not cast to Int - as on master. Not measured here: no SQL CE on Linux.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfCoalesceWithParameterKeepsFraction([DataSources] string context)
		{
			var rate = 10.5m;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CoalesceOperandTable.Data);

			var result = tb
				.Select(x => (x.Nullable ?? rate) % x.Value)
				.Single();

			result.ShouldBe(1.5m, DecimalTolerance);
		}

		// As RemainderOfCoalesceKeepsFraction, for a double and a float.
		[ActiveIssue(6790, Configurations = [TestProvName.AllSQLite, TestProvName.AllFirebird, TestProvName.AllAccess, TestProvName.AllInformix], ErrorMessage = "should be within{0}1.5d{1}but was",
			Details = "the remainder of a fractional dividend is computed over integers: SQLite's % casts its operands to INTEGER, Firebird's MOD rounds a fractional argument, Access's MOD rounds its operands, and Informix's MOD returns 1 - as on master. Informix is not measured here.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe,
			Details = "SQL CE takes no remainder of a numeric or floating operand (its documentation: modulo is not supported on real, float, money and numeric), and a coalesce typed int by its first operand is not cast to Int - as on master. Not measured here: no SQL CE on Linux.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void FloatingRemainderOfCoalesceKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CoalesceOperandTable.Data);

			var result = tb
				.Select(x => new
				{
					Double = (x.Nullable ?? 10.5) % x.Value,
					Single = (x.Nullable ?? 10.5f) % x.Value,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Double.ShouldBe(1.5, 1e-9);
				result.Single.ShouldBe(1.5f, 1e-6f);
			}
		}

		[ActiveIssue(6384, Configuration = TestProvName.AllDB2,
			Details = "DB2 writes MOD(INT(left), right), and 10000000000 overflows the 32-bit INT - as on master. Not measured here.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe,
			Details = "SQL CE casts a dividend that is not an integer to Int, which 10000000000 overflows - as on master. Not measured here: no SQL CE on Linux.")]
		// A coalesce is typed by its first operand, an int here, while its value is the long second one: the remainder by it
		// is not an int. A column of a subquery over the coalesce has the same type in SQL, and only its C# type is long.
		// Access's MOD works on 32-bit integers, which 10000000000 overflows, on master too.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderByCoalesceOfLongKeepsItsValue([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CoalesceOperandTable.Data);

			var result = tb
				.Select(x => 10_000_000_000m % (x.Nullable ?? 7_000_000_000L))
				.Single();

			var column = tb
				.Select(x => new { Divisor = x.Nullable ?? 7_000_000_000L })
				.Distinct()
				.Select(x => 10_000_000_000m % x.Divisor)
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.ShouldBe(3_000_000_000m);
				column.ShouldBe(3_000_000_000m);
			}
		}

		// As RemainderByCoalesceOfLongKeepsItsValue, for a double dividend.
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Arithmetic overflow error converting expression to data type int",
			Details = "SQL Server has no floating remainder, and a double dividend is converted to an int, which 10000000000 overflows - as on master.")]
		[ActiveIssue(6384, Configuration = TestProvName.AllDB2,
			Details = "DB2 writes MOD(INT(left), right), and 10000000000 overflows the 32-bit INT - as on master. Not measured here.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe,
			Details = "SQL CE casts a dividend that is not an integer to Int, which 10000000000 overflows - as on master. Not measured here: no SQL CE on Linux.")]
		// Access's MOD works on 32-bit integers, which 10000000000 overflows, on master too.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DoubleRemainderByCoalesceOfLongKeepsItsValue([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CoalesceOperandTable.Data);

			var result = tb
				.Select(x => 1e10 % (x.Nullable ?? 7_000_000_000L))
				.Single();

			var column = tb
				.Select(x => new { Divisor = x.Nullable ?? 7_000_000_000L })
				.Distinct()
				.Select(x => 1e10 % x.Divisor)
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.ShouldBe(3e9);
				column.ShouldBe(3e9);
			}
		}

		// YQL takes an integer beside a Decimal for *, on the right of one for / and %, and arithmetic over two Decimal types
		// only when they are the same: elsewhere an integer beside a Decimal column is cast to the column's type.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void IntegerBesideDecimalColumnOfDefaultPrecision([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalColumnTable.Data);

			var result = tb
				.Select(x => new
				{
					Divide    = x.Int / x.Wide,
					Subtract  = x.Int - x.Wide,
					Add       = x.Int + x.Wide,
					Remainder = x.Int % x.Wide,
					Nullable  = x.Nullable - x.Wide,
					Long      = (decimal)x.Long - x.Wide,
					Sum       = (x.Int + 1) - x.Wide,
					Minus     = x.Wide - x.Int,
					Plus      = x.Wide + x.Long,
					Default   = x.Default + x.Int,
					Widened   = (decimal)x.Int - (decimal)x.Long,
					Multiply  = x.Wide * x.Int,
					Quotient  = x.Wide / x.Int,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Divide.ShouldBe(1.2m);
				result.Subtract.ShouldBe(0.5m);
				result.Add.ShouldBe(5.5m);
				result.Remainder.ShouldBe(0.5m);
				result.Nullable!.Value.ShouldBe(0.5m);
				result.Long.ShouldBe(0.5m);
				result.Sum.ShouldBe(1.5m);
				result.Minus.ShouldBe(-0.5m);
				result.Plus.ShouldBe(5.5m);
				result.Default.ShouldBe(5.5m);
				result.Widened.ShouldBe(0m);
				result.Multiply.ShouldBe(7.5m);
				result.Quotient.ShouldBe(2.5m / 3, DecimalTolerance);
			}
		}

		// As IntegerBesideDecimalColumnOfDefaultPrecision, beside a column narrower than the default Decimal(22, 9).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void IntegerBesideNarrowerDecimalColumn([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(DecimalColumnTable.Data);

			var result = tb
				.Select(x => new
				{
					Subtract = x.Int - x.Narrow,
					Add      = x.Int + x.Narrow,
					Divide   = x.Int / x.Narrow,
					Minus    = x.Narrow - x.Long,
					Plus     = x.Narrow + x.Nullable,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Subtract.ShouldBe(0.5m);
				result.Add.ShouldBe(5.5m);
				result.Divide.ShouldBe(1.2m);
				result.Minus.ShouldBe(-0.5m);
				result.Plus!.Value.ShouldBe(5.5m);
			}
		}

		[ActiveIssue(5611, Configurations = [TestProvName.AllSQLite], ErrorMessage = "should be{0}0.25m{1}but was",
			Details = "the decimal division loses its scale on SQLite: a CAST to Decimal keeps an integer value an integer.")]
		[ActiveIssue(6789, Configuration = TestProvName.AllFirebird, ErrorMessage = "should be{0}0.25m{1}but was",
			Details = "Firebird gives a decimal division the sum of its operands' scales, so CAST(MOD(10, x) AS Decimal(10, 0)) / 4 has scale 0 - as on master, where the remainder was not cast at all.")]
		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfDecimalRemainderKeepsFraction([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			var result = tb
				.Select(x => new
				{
					Int      = (10m % x.Value) / 4,
					Long     = (10m % x.Big) / 4,
					Nullable = (10m % x.Nullable) / 4,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Int.ShouldBe(0.25m, DecimalTolerance);
				result.Long.ShouldBe(0.25m, DecimalTolerance);
				result.Nullable!.Value.ShouldBe(0.25m, DecimalTolerance);
			}
		}

		// As DivisionOfDecimalRemainderKeepsFraction, over a decimal coalesce or condition whose operands are all integers or
		// whole literals: its remainder is taken over integers too, and must be a decimal again before it is divided.
		[ActiveIssue(5611, Configurations = [TestProvName.AllSQLite], ErrorMessage = "should be{0}0.25m{1}but was",
			Details = "the decimal division loses its scale on SQLite: a CAST to Decimal keeps an integer value an integer.")]
		[ActiveIssue(6789, Configuration = TestProvName.AllFirebird, ErrorMessage = "should be{0}0.25m{1}but was",
			Details = "Firebird gives a decimal division the sum of its operands' scales, so CAST(MOD(COALESCE(x, 10), 4) AS Decimal(10, 0)) / 8 has scale 0 - as on master, where the remainder was not cast at all.")]
		[ActiveIssue(6820, Configuration = TestProvName.AllYdb, ErrorMessage = "uncompatible coalesce types",
			Details = "the conversion of the integer to decimal inside the coalesce is dropped, and YQL refuses a coalesce of an Int32 and a Decimal; the integer remainder of the second column is not cast either, and YQL refuses to divide it by a Decimal - as on master.")]
		[ActiveIssue(6384, Configuration = TestProvName.AllDB2, ErrorMessage = "should be{0}0.25m{1}but was",
			Details = "DB2 keeps the conversion of the ELSE branch, so the condition is a decimal and its remainder is not cast, while DB2 writes MOD(INT(left), right) and divides that integer by 8 - as on master. Not measured here.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe, ErrorMessage = "should be{0}0.25m{1}but was",
			Details = "SQL CE keeps the conversion of the ELSE branch, so the condition is a decimal and its remainder is not cast, while SQL CE casts that dividend to Int and divides the integer remainder by 8 - as on master. Not measured here: no SQL CE on Linux.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfRemainderOfWholeCoalesceKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CoalesceOperandTable.Data);

			var result = tb
				.Select(x => new
				{
					Literal   = (x.Nullable ?? 10m) % 4m / 8,
					Column    = (x.Nullable ?? (decimal)x.Value) % 2m / 4,
					Condition = (x.Value > 0 ? 10m : x.Value) % 4m / 8,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Literal.ShouldBe(0.25m, DecimalTolerance);
				result.Column.ShouldBe(0.25m, DecimalTolerance);
				result.Condition.ShouldBe(0.25m, DecimalTolerance);
			}
		}

		// A product of a decimal remainder has the room the integer remainder had: on Firebird before 4 a numeric(18, s) is a
		// 64-bit integer, and every digit of scale the remainder is cast with would take one from the product.
		// Access writes no numeric cast, so the product of the 32-bit remainder stays a 32-bit integer: the ODBC driver reads
		// it as one and refuses 199999995000, and LibRed overflows - the same SQL as without the cast.
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Numeric value out of range")]
		[ThrowsForProvider(typeof(OverflowException), TestProvName.AllAccessLibRed)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Multiple-step OLE DB operation generated errors")]
		// ClickHouse gives the product the sum of its operands' scales, 20, and ClickHouse.Driver cannot read 199999995000 with
		// 20 digits of scale into a System.Decimal; Octonica reads it.
		[ThrowsForProvider(typeof(OverflowException), ProviderName.ClickHouseDriver, ErrorMessage = "Value cannot be represented as System.Decimal")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DecimalRemainderTimesFactorDoesNotOverflow([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 3)
				.Select(x => (999_999_999m % x.Value) * 1000m)
				.Single();

			result.ShouldBe(199_999_995_000m);
		}

		[ActiveIssue(Configuration = TestProvName.AllYdb, ErrorMessage = "Type annotation",
			Details = "no-issue: YQL refuses arithmetic over two different Decimal types, here the remainder's Decimal(22, 9) and the column's Decimal(18, 2), as on master.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DecimalRemainderTimesDecimalColumnDoesNotOverflow([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeFactorTable.Data);

			var result = tb
				.Select(x => (10m % x.Value) * x.Price)
				.Single();

			result.ShouldBe(1_000_000_000m);
		}

		// ClickHouse gives a decimal quotient the scale of its dividend, so the remainder keeps the scale a decimal literal is
		// written with there; PostgreSQL computes the remainder in integers and gives the quotient a scale of its own. Elsewhere a
		// decimal quotient can keep fewer digits whatever its operands: SQL Server keeps max(6, s1 + p2 + 1), 8 here.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfDecimalRemainderKeepsDigits([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => (10m % x.Value) / 3_000_000)
				.Single();

			result.ShouldBe(1m / 3_000_000, 0.0000000001m);
		}

		[ActiveIssue(6384, Configuration = TestProvName.AllDB2,
			Details = "DB2 writes MOD(INT(left), right), and 4000000000 overflows the 32-bit INT - as on master. Not measured here.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe,
			Details = "SQL CE casts a dividend that is not an integer to Int, which 4000000000 overflows - as on master. Not measured here: no SQL CE on Linux.")]
		// A uint holds values above int.MaxValue, so a remainder by one is typed long, not int.
		// Access writes a uint as a 32-bit integer, so uint.MaxValue does not reach the database.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DecimalRemainderByLargeUnsignedIntegerKeepsItsValue([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(UnsignedOperandTable.Data);

			var result = tb
				.Select(x => 4_000_000_000m % x.UInt)
				.Single();

			result.ShouldBe(4_000_000_000m);
		}

		[ActiveIssue(6790, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Arithmetic overflow error converting expression to data type int",
			Details = "SQL Server has no floating remainder, and a double dividend is converted to an int, which 4000000000 overflows - as on master.")]
		[ActiveIssue(6384, Configuration = TestProvName.AllDB2,
			Details = "DB2 writes MOD(INT(left), right), and 4000000000 overflows the 32-bit INT - as on master. Not measured here.")]
		[ActiveIssue(6790, Configuration = TestProvName.AllSqlCe,
			Details = "SQL CE casts a dividend that is not an integer to Int, which 4000000000 overflows - as on master. Not measured here: no SQL CE on Linux.")]
		// Access writes a uint as a 32-bit integer, so uint.MaxValue does not reach the database.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DoubleRemainderByLargeUnsignedIntegerKeepsItsValue([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(UnsignedOperandTable.Data);

			var result = tb
				.Select(x => 4e9 % x.UInt)
				.Single();

			result.ShouldBe(4e9);
		}

		// A decimal mapped by its type name: the widening cast must hold every value of the integer, whatever the name says.
		// ClickHouse writes a decimal only as one of its sized Decimal types.
		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void WideningToDecimalMappedByNameDoesNotOverflow([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			var dataType = context.IsAnyOf(TestProvName.AllClickHouse) ? DataType.Decimal128 : DataType.Decimal;
			var ms       = new MappingSchema();

			ms.SetDataType(typeof(decimal), new SqlDataType(new DbDataType(typeof(decimal), dataType, "Decimal(18, 10)")));

			using var db = GetDataContext(context, ms);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			var result = tb
				.Select(x => 1m * (x.Value + 199_999_997))
				.Single();

			result.ShouldBe(200_000_000m);
		}

		// A whole floating literal is written without an exponent, so as an integer, up to 1e9 for a float (G9) and 1e17 for a
		// double (G17).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfLargeWholeLiteralByIntegerKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 3)
				.Select(x => new
				{
					Single = 5e8f / x.Value,
					Double = 1e16 / x.Value,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Single.ShouldBe(2.5f, 1e-3f);
				result.Double.ShouldBe(49_999_999.75, 1e-3);
			}
		}

		// A fractional literal is not an integer, so nothing is widened beside it, while Access types it as a decimal of the
		// scale it is written with, and a division keeps that scale.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfFractionalLiteralByIntegerKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => new
				{
					Single = 0.5f / x.Value,
					Double = 0.5 / x.Value,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Single.ShouldBe(0.5f / 3, 1e-3f);
				result.Double.ShouldBe(0.5 / 3, 1e-3);
			}
		}

		// A condition whose operands are all whole literals is an integer for the database (1.0 is written as 1), so the
		// widening of the integer beside it is kept.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfConditionOfWholeLiteralsByIntegerKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => (x.Id == 1 ? 1.0 : 2.0) / x.Value)
				.Single();

			result.ShouldBe(1.0 / 3, 1e-3);
		}

		// As DivisionOfConditionOfWholeLiteralsByIntegerKeepsFraction, with a NULL in either branch: the database does not take
		// the type of the condition from the NULL, so it is still an integer.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfConditionOfWholeLiteralAndNullByIntegerKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			var result = tb
				.Where(x => x.Id == 1)
				.Select(x => new
				{
					NullElse = (x.Id == 1 ? 1.0 : (double?)null) / x.Value,
					NullThen = (x.Id != 1 ? (double?)null : 1.0) / x.Value,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.NullElse!.Value.ShouldBe(1.0 / 3, 1e-3);
				result.NullThen!.Value.ShouldBe(1.0 / 3, 1e-3);
			}
		}

		// As DivisionOfConditionOfWholeLiteralsByIntegerKeepsFraction, through a column of a subquery: the column is the
		// integer the database computes for the condition.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfColumnOverConditionOfWholeLiteralsByIntegerKeepsFraction([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			tb
				.Select(x => new { x.Id, D = x.Id == 1 ? 1.0 : 2.0, x.Value })
				.Distinct()
				.Where(y => y.Id == 1)
				.Select(y => y.D / y.Value)
				.Single()
				.ShouldBe(1.0 / 3, 1e-3);
		}

		// As DivisionOfColumnOverConditionOfWholeLiteralsByIntegerKeepsFraction, through a column of a CTE.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void DivisionOfCteColumnOverConditionOfWholeLiteralsByIntegerKeepsFraction([CteContextSource] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeOperandTable.Data);

			tb
				.Select(x => new { x.Id, D = x.Id == 1 ? 1.0 : 2.0, x.Value })
				.AsCte()
				.Where(y => y.Id == 1)
				.Select(y => y.D / y.Value)
				.Single()
				.ShouldBe(1.0 / 3, 1e-3);
		}

		// A whole literal beside a floating operand does not make a coalesce or a condition an integer: the database types it
		// from all of its operands, real here. PostgreSQL computes real * integer in double precision but real * real in real,
		// so there a cast of the integer to real would make the sum add up in real and lose the last 2 of 16777218.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void SumOfCoalesceOfFloatTimesIntegerKeepsPrecision([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(FloatOperandTable.Data);

			using (Assert.EnterMultipleScope())
			{
				tb
					.Sum(x => (x.Single ?? 0f) * x.Value)
					.ShouldBe(16_777_218f);

				tb
					.Sum(x => (x.Id > 0 ? x.Single!.Value : 0f) * x.Value)
					.ShouldBe(16_777_218f);
			}
		}

		// As SumOfCoalesceOfFloatTimesIntegerKeepsPrecision, through a column of a subquery, a CTE and a join over a coalesce
		// of an integer and a real column: the column is typed by the integer, while its value is real.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void SumOfColumnOverCoalesceOfFloatTimesIntegerKeepsPrecision([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(FloatCoalesceTable.Data);

			var subquery = tb.Select(x => new { x.Id, D = x.Nullable ?? x.Single, x.Value });

			using (Assert.EnterMultipleScope())
			{
				subquery
					.Distinct()
					.Sum(y => y.D * y.Value)
					.ShouldBe(16_777_218f);

				subquery
					.AsCte()
					.Sum(y => y.D * y.Value)
					.ShouldBe(16_777_218f);

				(
					from x in tb
					join y in subquery.Distinct() on x.Id equals y.Id
					select y.D * y.Value
				)
					.Sum()
					.ShouldBe(16_777_218f);
			}
		}

		// The remainder of whole decimals is taken over integers. ClickHouse has no remainder of a Decimal by an integer, and a
		// round trip through Float64 loses the last digits of a whole decimal with scale 10 above 2^63 / 10^10.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfLargeWholeDecimalIsExact([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeRemainderTable.Data);

			var result = tb
				.Select(x => 987_654_321m % x.Value)
				.Single();

			result.ShouldBe(1m);
		}

		// As RemainderOfLargeWholeDecimalIsExact, over a decimal coalesce of an integer column and a whole literal.
		[ActiveIssue(6820, Configuration = TestProvName.AllYdb, ErrorMessage = "uncompatible coalesce types",
			Details = "the conversion of the integer to decimal inside the coalesce is dropped, and YQL refuses a coalesce of an Int32 and a Decimal - as on master.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfLargeWholeCoalesceIsExact([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeRemainderTable.Data);

			var result = tb
				.Select(x => new
				{
					Sum      = ((x.Nullable ?? 10m) + 1m) % 4m,
					Coalesce = (x.Nullable ?? 0m) % 1000m,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Sum.ShouldBe(2m);
				result.Coalesce.ShouldBe(1m);
			}
		}

		// A sum or a product computed in decimal can be larger than the integers it is made of, so the remainder over it is
		// as wide as its divisor. Elsewhere the coalesce is typed by its integer column, and the calculation overflows it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfDecimalCalculationOverIntegerKeepsItsValue([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(LargeRemainderTable.Data);

			var result = tb
				.Select(x => new
				{
					Product = ((x.Nullable ?? 0m) * 1000m) % 1_000_000_000_000_000m,
					Sum     = ((x.Nullable ?? 0m) + 500_000_000m) % 10_000_000_000m,
				})
				.Single();

			using (Assert.EnterMultipleScope())
			{
				result.Product.ShouldBe(2_000_000_001_000m);
				result.Sum.ShouldBe(2_500_000_001m);
			}
		}

		// ClickHouse computes a remainder typed as an integer over Int128 and casts its decimal operands to it, a decimal
		// literal beside an integer column included: an Int128 beside a Decimal overflows the Decimal.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void RemainderOfCoalesceWithLargeDecimalLiteralKeepsItsValue([IncludeDataSources(true, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(CoalesceOperandTable.Data);

			var result = tb
				.Select(x => (x.Nullable ?? 7_000_000_001m) % 4m)
				.Single();

			result.ShouldBe(1m);
		}

		// Access through Microsoft's drivers rejects the BigInt column of WideningOperandTable in CREATE TABLE, and LibRed cannot
		// store it in an MDB file. An ACCDB stores it, but Access writes no numeric cast, so the product stays a 32-bit integer
		// and overflows - the same SQL as without the widening.
		[ThrowsForProvider(typeof(OverflowException), TestProvName.AccessLibRedAccdb)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6505")]
		public void MultiplicationByInlinedLongParameterDoesNotOverflow([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			long factor = int.MaxValue;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(WideningOperandTable.Data);

			db.InlineParameters = true;

			var result = tb
				.Select(x => factor * x.Value)
				.Single();

			result.ShouldBe(int.MaxValue * 3L);
		}

		[Table]
		sealed class LargeOperandTable
		{
			[PrimaryKey]                        public int     Id       { get; set; }
			[Column]                            public int     Value    { get; set; }
			[Column]                            public int?    Nullable { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal Price    { get; set; }

			public static readonly LargeOperandTable[] Data =
			[
				new LargeOperandTable() { Id = 1, Value = 3,           Nullable = 3, Price = 2.50m },
				new LargeOperandTable() { Id = 2, Value = 200_000_000, Nullable = 3, Price = 2.50m },
				new LargeOperandTable() { Id = 3, Value = 200_000_001, Nullable = 3, Price = 2.50m },
			];
		}

		[Table]
		sealed class LargeFactorTable
		{
			[PrimaryKey]                        public int     Id    { get; set; }
			[Column]                            public int     Value { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal Price { get; set; }

			public static readonly LargeFactorTable[] Data =
			[
				new LargeFactorTable() { Id = 1, Value = 3, Price = 1_000_000_000m },
			];
		}

		[Table]
		sealed class CoalesceOperandTable
		{
			[PrimaryKey]                        public int     Id       { get; set; }
			[Column]                            public int     Value    { get; set; }
			[Column]                            public int?    Nullable { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal Price    { get; set; }

			public static readonly CoalesceOperandTable[] Data =
			[
				new CoalesceOperandTable() { Id = 1, Value = 3, Nullable = null, Price = 10.5m },
			];
		}

		[Table]
		sealed class DecimalColumnTable
		{
			[PrimaryKey]                        public int     Id       { get; set; }
			[Column]                            public int     Int      { get; set; }
			[Column]                            public int?    Nullable { get; set; }
			[Column]                            public long    Long     { get; set; }
			[Column(Precision = 22, Scale = 9)] public decimal Wide     { get; set; }
			[Column(Precision = 18, Scale = 2)] public decimal Narrow   { get; set; }
			[Column]                            public decimal Default  { get; set; }

			public static readonly DecimalColumnTable[] Data =
			[
				new DecimalColumnTable() { Id = 1, Int = 3, Nullable = 3, Long = 3, Wide = 2.5m, Narrow = 2.5m, Default = 2.5m },
			];
		}

		[Table]
		sealed class FloatOperandTable
		{
			[PrimaryKey] public int    Id     { get; set; }
			[Column]     public int    Value  { get; set; }
			[Column]     public float? Single { get; set; }

			public static readonly FloatOperandTable[] Data =
			[
				new FloatOperandTable() { Id = 1, Value = 16_777_216, Single = 1f },
				new FloatOperandTable() { Id = 2, Value = 1,          Single = 1f },
				new FloatOperandTable() { Id = 3, Value = 1,          Single = 1f },
			];
		}

		[Table]
		sealed class FloatCoalesceTable
		{
			[PrimaryKey] public int   Id       { get; set; }
			[Column]     public int   Value    { get; set; }
			[Column]     public int?  Nullable { get; set; }
			[Column]     public float Single   { get; set; }

			public static readonly FloatCoalesceTable[] Data =
			[
				new FloatCoalesceTable() { Id = 1, Value = 16_777_216, Single = 1f },
				new FloatCoalesceTable() { Id = 2, Value = 1,          Single = 1f },
				new FloatCoalesceTable() { Id = 3, Value = 1,          Single = 1f },
			];
		}

		[Table]
		sealed class LargeRemainderTable
		{
			[PrimaryKey] public int  Id       { get; set; }
			[Column]     public int  Value    { get; set; }
			[Column]     public int? Nullable { get; set; }

			public static readonly LargeRemainderTable[] Data =
			[
				new LargeRemainderTable() { Id = 1, Value = 4, Nullable = 2_000_000_001 },
			];
		}

		[Table]
		sealed class UnsignedOperandTable
		{
			[PrimaryKey] public int  Id   { get; set; }
			[Column]     public uint UInt { get; set; }

			public static readonly UnsignedOperandTable[] Data =
			[
				new UnsignedOperandTable() { Id = 1, UInt = uint.MaxValue },
			];
		}

		// Access through Microsoft's drivers (Jet and ACE, OLE DB and ODBC) rejects a BigInt column in CREATE TABLE ("Syntax error
		// in field definition"), and LibRed cannot store one in an MDB file, so the tests over this table skip them.
		[Table]
		sealed class WideningOperandTable
		{
			[PrimaryKey] public int    Id       { get; set; }
			[Column]     public int    Value    { get; set; }
			[Column]     public long   Big      { get; set; }
			[Column]     public int?   Nullable { get; set; }

			public static readonly WideningOperandTable[] Data =
			[
				new WideningOperandTable() { Id = 1, Value = 3, Big = 3, Nullable = 3 },
			];
		}

		sealed class NumericDivisionTable
		{
			[PrimaryKey] public int Integer { get; set; }
			[Column(Precision = 10, Scale = 5)] public decimal Decimal { get; set; }
			public double Double { get; set; }

			public static readonly NumericDivisionTable[] Data =
			[
				new NumericDivisionTable() { Integer = 100, Decimal = 100m, Double = 100.0 },
			];
		}

		[Table]
		public class DecimalDefaultsRow
		{
			[Column]                            public int      Id       { get; set; }
			[Column(Precision = 10, Scale = 4)] public decimal  Decimal1 { get; set; }
			[Column(Precision = 10, Scale = 4)] public decimal? Decimal2 { get; set; }
			[Column(Precision = 10, Scale = 4)] public decimal? Decimal3 { get; set; }
			[Column]                            public int?     Int1     { get; set; }
			[Column]                            public int?     Int2     { get; set; }

			public static readonly DecimalDefaultsRow[] Data = new[]
			{
				new DecimalDefaultsRow() { Id = 1, Decimal1 = 123.456m },
				new DecimalDefaultsRow() { Id = 2, Decimal1 = -123.456m, Decimal2 = 678.903m, Decimal3 = 3523.2352m, Int1 = -123, Int2 = 345 },
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2032")]
		public void NullableDecimalAndIntDefaultsInProjection([IncludeDataSources(TestProvName.AllOracle, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(DecimalDefaultsRow.Data);
			var data = table
					.OrderBy(r => r.Id)
					.Select(r => new
					{
						r.Id,
						r.Decimal1,
						Decimal2 = r.Decimal2.GetValueOrDefault(),
						Decimal3 = r.Decimal3 ?? 0.1m,
						Int1     = r.Int1.GetValueOrDefault(),
						Int2     = r.Int2 ?? 22
					})
					.ToArray();

			Assert.That(data, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(data[0].Id, Is.EqualTo(1));
				Assert.That(data[0].Decimal1, Is.EqualTo(123.456m));
				Assert.That(data[0].Decimal2, Is.Zero);
				Assert.That(data[0].Decimal3, Is.EqualTo(0.1m));
				Assert.That(data[0].Int1, Is.Zero);
				Assert.That(data[0].Int2, Is.EqualTo(22));
				Assert.That(data[1].Id, Is.EqualTo(2));
				Assert.That(data[1].Decimal1, Is.EqualTo(-123.456m));
				Assert.That(data[1].Decimal2, Is.EqualTo(678.903m));
				Assert.That(data[1].Decimal3, Is.EqualTo(3523.2352m));
				Assert.That(data[1].Int1, Is.EqualTo(-123));
				Assert.That(data[1].Int2, Is.EqualTo(345));
			}
		}

		[Table("BinaryValuesTable")]
		sealed class BinaryValuesEntity
		{
			[PrimaryKey]
			public int Id { get; set; }
			[Column]
			public byte[]? Data { get; set; }
			[Column]
			public Binary? DataB { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2691")]
		public void BinaryAndByteArrayLengthTranslation([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable<BinaryValuesEntity>();
			db.Insert(new BinaryValuesEntity()
			{
				Id = 99,
				Data = new byte[] { 1, 2, 3, 4, 5 },
				DataB = new Binary(new byte[] { 1, 2, 3, 4, 5, 6 })
			});

			var qry1 = table.Select(x => Sql.Length(x.Data)).ToList();
			Assert.That(db.LastQuery!.ToLowerInvariant(), Does.Contain("length("));

			var qry2 = table.Select(x => x.Data!.Length).ToList();
			Assert.That(db.LastQuery!.ToLowerInvariant(), Does.Contain("length("));

			var qry3 = db.GetTable<BinaryValuesEntity>().Select(x => Sql.Length(x.DataB)).ToList();
			Assert.That(db.LastQuery!.ToLowerInvariant(), Does.Contain("length("));

			var qry4 = db.GetTable<BinaryValuesEntity>().Select(x => x.DataB!.Length).ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(db.LastQuery!.ToLowerInvariant(), Does.Contain("length("));

				Assert.That(qry1[0], Is.EqualTo(5));
				Assert.That(qry2[0], Is.EqualTo(5));
				Assert.That(qry3[0], Is.EqualTo(6));
				Assert.That(qry4[0], Is.EqualTo(6));
			}
		}

		// A value written beside an integer column that C# converts to another number type is of that other type: the
		// column's type is not given to it. Otherwise a provider that types a literal or a parameter from the column
		// (ClickHouse) writes 0.5 as 0, cuts 1.5m to 1 or refuses a double it cannot map to the column's type.

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6526")]
		public void FractionalValueBesideWidenedIntegerKeepsItsType([DataSources] string context)
		{
			var half = 0.5;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumberWideningTable.Data);

			using (Assert.EnterMultipleScope())
			{
				tb
					.Select(x => x.Value * half)
					.Single()
					.ShouldBe(1.5, 1e-9);
				tb
					.Select(x => x.Value * 0.5)
					.Single()
					.ShouldBe(1.5, 1e-9);
				tb
					.Select(x => x.Nullable * half)
					.Single()!
					.Value
					.ShouldBe(1.5, 1e-9);
				tb
					.Select(x => x.Small * 1.5)
					.Single()
					.ShouldBe(4.5, 1e-9);
				tb
					.Select(x => x.Value - half)
					.Single()
					.ShouldBe(2.5, 1e-9);
			}
		}

		// The Jet/ACE drivers and the LibRed MDB format have no 64-bit integer type: CREATE TABLE fails with "Syntax error in field definition".
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6526")]
		public void FractionalValueBesideWidenedLongKeepsItsType([DataSources(TestProvName.AllNativeAccess, TestProvName.AccessLibRedMdb)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumberWideningLongTable.Data);

			tb
				.Select(x => x.Big * 0.5)
				.Single()
				.ShouldBe(1.5, 1e-9);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6526")]
		public void DecimalBesideWidenedIntegerKeepsItsFraction([DataSources] string context)
		{
			var factor = 1.5m;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumberWideningTable.Data);

			// rounded: AseClient on .NET 11 reads 4.5 as 4.5000000000000002498001805395 (AseClient#240)
			using (Assert.EnterMultipleScope())
			{
				Math
					.Round(tb.Select(x => x.Value * factor).Single(), 10)
					.ShouldBe(4.5m);
				Math
					.Round(tb.Select(x => x.Value * 1.5m).Single(), 10)
					.ShouldBe(4.5m);
				Math
					.Round(tb.Select(x => x.Value + 0.25m).Single(), 10)
					.ShouldBe(3.25m);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6526")]
		public void FractionalValueComparedWithWidenedIntegerKeepsItsType([DataSources] string context)
		{
			var limit = 3.5;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumberWideningTable.Data);

			using (Assert.EnterMultipleScope())
			{
				tb
					.Count(x => x.Value < limit)
					.ShouldBe(1);
				tb
					.Count(x => x.Value < 3.5)
					.ShouldBe(1);
				tb
					.Count(x => x.Value < 3.5m)
					.ShouldBe(1);
				tb
					.Count(x => limit > x.Value)
					.ShouldBe(1);
				tb
					.Count(x => 3.5 > x.Value)
					.ShouldBe(1);
				tb
					.Count(x => x.Value == 3.5)
					.ShouldBe(0);
			}
		}

		// The Access ODBC provider narrows a 64-bit parameter to 32 bits with a checked cast, so 5_000_000_000L throws.
		[ActiveIssue(5748, Configuration = TestProvName.AllAccessOdbc,
			ErrorTypeName = "System.OverflowException", ErrorMessage = "Arithmetic operation resulted in an overflow.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6526")]
		public void FractionalValueComparedWithWidenedNullableIntegerKeepsItsType([DataSources] string context)
		{
			var limit  = 3.5;
			var dlimit = 3.5m;
			var big    = 5_000_000_000L;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumberWideningTable.Data);

			using (Assert.EnterMultipleScope())
			{
				tb
					.Count(x => x.Nullable < limit)
					.ShouldBe(1);
				tb
					.Count(x => x.Nullable < dlimit)
					.ShouldBe(1);
				tb
					.Count(x => x.Nullable < big)
					.ShouldBe(1);
				tb
					.Count(x => limit > x.Nullable)
					.ShouldBe(1);
				tb
					.Count(x => dlimit > x.Nullable)
					.ShouldBe(1);
				tb
					.Count(x => big > x.Nullable)
					.ShouldBe(1);
			}
		}

		// The Access ODBC provider narrows a 64-bit parameter to 32 bits with a checked cast, so 5_000_000_000L throws.
		[ActiveIssue(5748, Configuration = TestProvName.AllAccessOdbc,
			ErrorTypeName = "System.OverflowException", ErrorMessage = "Arithmetic operation resulted in an overflow.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6526")]
		public void LongValueBesideWidenedIntegerKeepsItsType([DataSources] string context)
		{
			var big = 5_000_000_000L;

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(NumberWideningTable.Data);

			using (Assert.EnterMultipleScope())
			{
				tb
					.Select(x => x.Value + big)
					.Single()
					.ShouldBe(5_000_000_003L);
				tb
					.Count(x => x.Value < big)
					.ShouldBe(1);
			}
		}

		[Table]
		sealed class NumberWideningTable
		{
			[PrimaryKey] public int   Id       { get; set; }
			[Column]     public int   Value    { get; set; }
			[Column]     public int?  Nullable { get; set; }
			[Column]     public short Small    { get; set; }

			public static readonly NumberWideningTable[] Data =
			[
				new() { Id = 1, Value = 3, Nullable = 3, Small = 3 },
			];
		}

		[Table]
		sealed class NumberWideningLongTable
		{
			[PrimaryKey] public int  Id  { get; set; }
			[Column]     public long Big { get; set; }

			public static readonly NumberWideningLongTable[] Data =
			[
				new() { Id = 1, Big = 3 },
			];
		}
	}
}
