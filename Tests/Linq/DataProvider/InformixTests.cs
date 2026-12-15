using System;
using System.Collections.Generic;
using System.Linq;
using System.Data.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.Mapping;

#if NETFRAMEWORK
using IBM.Data.Informix;

#endif
using NUnit.Framework;

using Shouldly;

using Tests.Model;

using LinqToDB.Internal.DataProvider.Informix;

namespace Tests.DataProvider
{
	[TestFixture]
	public class InformixTests : DataProviderTestBase
	{
		const string CurrentProvider = TestProvName.AllInformix;

		protected override string? PassNullSql(DataConnection dc, out int paramCount)
		{
			paramCount = 1;
			return null;
		}
		protected override string  PassValueSql(DataConnection dc) => "SELECT ID FROM {1} WHERE {0} = ?";

		[Test]
		public void TestDataTypes([IncludeDataSources(CurrentProvider)] string context)
		{
			using var conn = GetDataConnection(context);
			// TimeSpan cannot be passed as parameter if it is not IfxTimeSpan
			// for Linq queries we handle it by converting parameters to literals, but Execute uses parameters
			var isIDSProvider = ((InformixDataProvider)conn.DataProvider).Adapter.IsIDSProvider;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(TestType<long?>(conn, "bigintDataType", DataType.Int64), Is.EqualTo(1000000L));
				Assert.That(TestType<long?>(conn, "int8DataType", DataType.Int64), Is.EqualTo(1000001L));
				Assert.That(TestType<int?>(conn, "intDataType", DataType.Int32), Is.EqualTo(7777777));
				Assert.That(TestType<short?>(conn, "smallintDataType", DataType.Int16), Is.EqualTo(100));
				Assert.That(TestType<decimal?>(conn, "decimalDataType", DataType.Decimal), Is.EqualTo(9999999m));
				Assert.That(TestType<decimal?>(conn, "moneyDataType", DataType.Money), Is.EqualTo(8888888m));
				Assert.That(TestType<float?>(conn, "realDataType", DataType.Single), Is.EqualTo(20.31f));
				Assert.That(TestType<double?>(conn, "floatDataType", DataType.Double), Is.EqualTo(16.2d));

				Assert.That(TestType<bool?>(conn, "boolDataType", DataType.Boolean), Is.True);

				Assert.That(TestType<string>(conn, "charDataType", DataType.Char), Is.EqualTo("1"));
				Assert.That(TestType<string>(conn, "varcharDataType", DataType.VarChar), Is.EqualTo("234"));
				Assert.That(TestType<string>(conn, "ncharDataType", DataType.NChar), Is.EqualTo("55645"));
				Assert.That(TestType<string>(conn, "nvarcharDataType", DataType.NVarChar), Is.EqualTo("6687"));
				Assert.That(TestType<string>(conn, "lvarcharDataType", DataType.NVarChar), Is.EqualTo("AAAAA"));

				Assert.That(TestType<DateTime?>(conn, "dateDataType", DataType.Date), Is.EqualTo(new DateTime(2012, 12, 12)));
				Assert.That(TestType<DateTime?>(conn, "datetimeDataType", DataType.DateTime2), Is.EqualTo(new DateTime(2012, 12, 12, 12, 12, 12)));
			}

			if (!isIDSProvider)
				Assert.That(TestType<TimeSpan?>(conn, "intervalDataType", DataType.Time), Is.EqualTo(new TimeSpan(12, 12, 12)));

			using (Assert.EnterMultipleScope())
			{
				Assert.That(TestType<string>(conn, "textDataType", DataType.Text, skipPass: true), Is.EqualTo("BBBBB"));
				Assert.That(TestType<string>(conn, "textDataType", DataType.NText, skipPass: true), Is.EqualTo("BBBBB"));
				Assert.That(TestType<byte[]>(conn, "byteDataType", DataType.Binary, skipPass: true), Is.EqualTo(new byte[] { 1, 2 }));
				Assert.That(TestType<byte[]>(conn, "byteDataType", DataType.VarBinary, skipPass: true), Is.EqualTo(new byte[] { 1, 2 }));
			}

#if NETFRAMEWORK
			if (context == ProviderName.Informix)
			{
				Assert.That(TestType<IfxDateTime?>(conn, "datetimeDataType", DataType.DateTime), Is.EqualTo(new IfxDateTime(new DateTime(2012, 12, 12, 12, 12, 12))));
				if (!isIDSProvider)
				{
					using (Assert.EnterMultipleScope())
					{
						Assert.That(TestType<IfxDecimal?>(conn, "decimalDataType", DataType.Decimal), Is.EqualTo(new IfxDecimal(9999999m)));
						Assert.That(TestType<IfxTimeSpan?>(conn, "intervalDataType", DataType.Time), Is.EqualTo(new IfxTimeSpan(new TimeSpan(12, 12, 12))));
					}
				}
			}
#endif
		}

		[Test]
		public void BulkCopyLinqTypes([IncludeDataSources(CurrentProvider)] string context)
		{
			foreach (var bulkCopyType in new[] { BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific })
			{
				using var db = GetDataContext(context);
				try
				{
					db.BulkCopy(
						new BulkCopyOptions { BulkCopyType = bulkCopyType },
						Enumerable.Range(0, 10).Select(n =>
							new LinqDataTypes
							{
								ID = 4000 + n,
								MoneyValue = 1000m + n,
								DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
								BoolValue = true,
								GuidValue = TestData.SequentialGuid(n),
								SmallIntValue = (short)n
							}
						));
				}
				finally
				{
					db.GetTable<LinqDataTypes>().Delete(p => p.ID >= 4000);
				}
			}
		}

		[Test]
		public async Task BulkCopyLinqTypesAsync([IncludeDataSources(CurrentProvider)] string context)
		{
			foreach (var bulkCopyType in new[] { BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific })
			{
				using var db = GetDataContext(context);
				try
				{
					await db.BulkCopyAsync(
						new BulkCopyOptions { BulkCopyType = bulkCopyType },
						Enumerable.Range(0, 10).Select(n =>
							new LinqDataTypes
							{
								ID = 4000 + n,
								MoneyValue = 1000m + n,
								DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
								BoolValue = true,
								GuidValue = TestData.SequentialGuid(n),
								SmallIntValue = (short)n
							}
						));
				}
				finally
				{
					await db.GetTable<LinqDataTypes>().DeleteAsync(p => p.ID >= 4000);
				}
			}
		}

		#region BulkCopy
		[Table("AllTypes")]
		public partial class AllType
		{
			[PrimaryKey] public int ID { get; set; }

			[Column] public long?     bigintDataType   { get; set; }
			[Column] public long?     int8DataType     { get; set; }
			[Column] public int?      intDataType      { get; set; }
			[Column] public short?    smallintDataType { get; set; }
			[Column] public decimal?  decimalDataType  { get; set; }
			[Column] public decimal?  moneyDataType    { get; set; }
			[Column] public float?    realDataType     { get; set; }
			[Column] public double?   floatDataType    { get; set; }
			[Column] public bool?     boolDataType     { get; set; }
			[Column] public char?     charDataType     { get; set; }
			[Column] public string?   char20DataType   { get; set; }
			[Column] public string?   varcharDataType  { get; set; }
			[Column] public string?   ncharDataType    { get; set; }
			[Column] public string?   nvarcharDataType { get; set; }
			[Column] public string?   lvarcharDataType { get; set; }
			[Column] public string?   textDataType     { get; set; }
			[Column] public DateTime? dateDataType     { get; set; }
			[Column] public DateTime? datetimeDataType { get; set; }
			[Column] public TimeSpan? intervalDataType { get; set; }
			[Column] public byte[]?   byteDataType     { get; set; }
		}

		static readonly AllType[] _allTypeses =
		{
#region data
			new AllType
			{
				ID                       = 700,
				bigintDataType           = 1,
				int8DataType             = 2,
				intDataType              = 1,
				smallintDataType         = 1,
				decimalDataType          = 1.1m,
				moneyDataType            = 1.2m,
				realDataType             = 1.5f,
				floatDataType            = 1.4d,
				boolDataType             = true,
				charDataType             = 'E',
				char20DataType           = "Eboi",
				varcharDataType          = "E",
				ncharDataType            = "Ё",
				nvarcharDataType         = "ы",
				lvarcharDataType         = "Й",
				textDataType             = "E",
				dateDataType             = new DateTime(2014, 12, 17),
				datetimeDataType         = new DateTime(2014, 12, 17, 21, 2, 58),
				intervalDataType         = new TimeSpan(0, 10, 11, 12),
				byteDataType             = new byte[] { 1, 2, 3 },
			},
			new AllType
			{
				ID                       = 701,
			},
#endregion
		};

		[Table("LinqDataTypes")]
		sealed class DataTypes
		{
			[Column] public int       ID;
			[Column] public decimal?  MoneyValue;
			[Column] public DateTime? DateTimeValue;
			[Column] public DateTime? DateTimeValue2;
			[Column] public bool?     BoolValue;
			[Column] public Guid?     GuidValue;
			[Column] public Binary?   BinaryValue;
			[Column] public short?    SmallIntValue;
			[Column] public int?      IntValue;
			[Column] public long?     BigIntValue;
			[Column] public string?   StringValue;
		}

		[Test]
		public void BulkCopyLinqTypesMultipleRows([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.BulkCopy(
					new BulkCopyOptions
					{
						BulkCopyType = BulkCopyType.MultipleRows,
					},
					Enumerable.Range(0, 10).Select(n =>
						new DataTypes
						{
							ID = 4000 + n,
							MoneyValue = 1000m + n,
							DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
							DateTimeValue2 = new DateTime(2001, 1, 10, 1, 11, 21, 100),
							BoolValue = true,
							GuidValue = TestData.SequentialGuid(n),
							BinaryValue = new byte[] { (byte)n },
							SmallIntValue = (short)n,
							IntValue = n,
							BigIntValue = n,
							StringValue = n.ToString(),
						}
					));
			}
			finally
			{
				db.GetTable<DataTypes>().Delete(p => p.ID >= 4000);
			}
		}

		[Test]
		public async Task BulkCopyLinqTypesMultipleRowsAsync([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				await db.BulkCopyAsync(
					new BulkCopyOptions
					{
						BulkCopyType = BulkCopyType.MultipleRows,
					},
					Enumerable.Range(0, 10).Select(n =>
						new DataTypes
						{
							ID = 4000 + n,
							MoneyValue = 1000m + n,
							DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
							DateTimeValue2 = new DateTime(2001, 1, 10, 1, 11, 21, 100),
							BoolValue = true,
							GuidValue = TestData.SequentialGuid(n),
							BinaryValue = new byte[] { (byte)n },
							SmallIntValue = (short)n,
							IntValue = n,
							BigIntValue = n,
							StringValue = n.ToString(),
						}
					));
			}
			finally
			{
				await db.GetTable<DataTypes>().DeleteAsync(p => p.ID >= 4000);
			}
		}

		[Test]
		public void BulkCopyLinqTypesProviderSpecific([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.BulkCopy(
					new BulkCopyOptions
					{
						BulkCopyType = BulkCopyType.ProviderSpecific,
					},
					Enumerable.Range(0, 10).Select(n =>
						new DataTypes
						{
							ID = 4000 + n,
							MoneyValue = 1000m + n,
							DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
							DateTimeValue2 = new DateTime(2001, 1, 10, 1, 11, 21, 100),
							BoolValue = true,
							GuidValue = TestData.SequentialGuid(n),
							BinaryValue = new byte[] { (byte)n },
							SmallIntValue = (short)n,
							IntValue = n,
							BigIntValue = n,
							StringValue = n.ToString(),
						}
					));
			}
			finally
			{
				db.GetTable<DataTypes>().Delete(p => p.ID >= 4000);
			}
		}

		[Test]
		public async Task BulkCopyLinqTypesProviderSpecificAsync([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				await db.BulkCopyAsync(
					new BulkCopyOptions
					{
						BulkCopyType = BulkCopyType.ProviderSpecific,
					},
					Enumerable.Range(0, 10).Select(n =>
						new DataTypes
						{
							ID = 4000 + n,
							MoneyValue = 1000m + n,
							DateTimeValue = new DateTime(2001, 1, 11, 1, 11, 21, 100),
							DateTimeValue2 = new DateTime(2001, 1, 10, 1, 11, 21, 100),
							BoolValue = true,
							GuidValue = TestData.SequentialGuid(n),
							BinaryValue = new byte[] { (byte)n },
							SmallIntValue = (short)n,
							IntValue = n,
							BigIntValue = n,
							StringValue = n.ToString(),
						}
					));
			}
			finally
			{
				await db.GetTable<DataTypes>().DeleteAsync(p => p.ID >= 4000);
			}
		}

		void BulkCopyAllTypes(string context, BulkCopyType bulkCopyType)
		{
			using var db = GetDataConnection(context);
			db.CommandTimeout = 60;

			db.GetTable<AllType>().Delete(p => p.ID >= _allTypeses[0].ID);

			var keepIdentity = bulkCopyType == BulkCopyType.ProviderSpecific
					&& ((InformixDataProvider)db.DataProvider).Adapter.IsIDSProvider;

			try
			{
				db.BulkCopy(
					new BulkCopyOptions
					{
						BulkCopyType = bulkCopyType,
						KeepIdentity = keepIdentity
					},
					_allTypeses);

				var ids = _allTypeses.Select(at => at.ID).ToArray();

				var list = db.GetTable<AllType>().Where(t => ids.Contains(t.ID)).OrderBy(t => t.ID).ToList();

				Assert.That(list, Has.Count.EqualTo(_allTypeses.Length));

				for (var i = 0; i < list.Count; i++)
					CompareObject(db.MappingSchema, list[i], _allTypeses[i]);
			}
			finally
			{
				db.GetTable<AllType>().Delete(p => p.ID >= _allTypeses[0].ID);
			}
		}

		async Task BulkCopyAllTypesAsync(string context, BulkCopyType bulkCopyType)
		{
			using var db = GetDataConnection(context);
			db.CommandTimeout = 60;

			await db.GetTable<AllType>().DeleteAsync(p => p.ID >= _allTypeses[0].ID);

			var keepIdentity = bulkCopyType == BulkCopyType.ProviderSpecific
					&& ((InformixDataProvider)db.DataProvider).Adapter.IsIDSProvider;

			try
			{
				await db.BulkCopyAsync(
					new BulkCopyOptions
					{
						BulkCopyType = bulkCopyType,
						KeepIdentity = keepIdentity
					},
					_allTypeses);

				var ids = _allTypeses.Select(at => at.ID).ToArray();

				var list = await db.GetTable<AllType>().Where(t => ids.Contains(t.ID)).OrderBy(t => t.ID).ToListAsync();

				Assert.That(list, Has.Count.EqualTo(_allTypeses.Length));

				for (var i = 0; i < list.Count; i++)
					CompareObject(db.MappingSchema, list[i], _allTypeses[i]);
			}
			finally
			{
				await db.GetTable<AllType>().DeleteAsync(p => p.ID >= _allTypeses[0].ID);
			}
		}

		void CompareObject<T>(MappingSchema mappingSchema, T actual, T test)
			where T: notnull
		{
			var ed = mappingSchema.GetEntityDescriptor(typeof(T));

			foreach (var column in ed.Columns)
			{
				var actualValue = column.GetProviderValue(actual);
				var testValue   = column.GetProviderValue(test);

				Assert.That(actualValue, Is.EqualTo(testValue),
					actualValue is DateTimeOffset
						? $"Column  : {column.MemberName} {actualValue:yyyy-MM-dd HH:mm:ss.fffffff zzz} {testValue:yyyy-MM-dd HH:mm:ss.fffffff zzz}"
						: $"Column  : {column.MemberName}");
			}
		}

		[ActiveIssue(ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "Code-set conversion function failed due to illegal sequence or invalid value.",
			Details = "no-issue: the Informix image needs locale configuration. Confirmed on CI, where the server reports the same IX000 code-set conversion failure, so this is not local to one machine.")]
		[Test]
		public void BulkCopyAllTypesMultipleRows([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			BulkCopyAllTypes(context, BulkCopyType.MultipleRows);
		}

		// Provider-specific bulk copy fails one step earlier than the MultipleRows pair above: the client refuses the
		// conversion itself rather than the server refusing the code set.
		[ActiveIssue(ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0102E",
			Details = "no-issue: the Informix image needs locale configuration. Locally this presented as silent row loss, which was briefly read as a product defect and withdrawn; CI shows the client reporting an invalid conversion, which is the same root and not a defect of ours.")]
		[Test]
		public void BulkCopyAllTypesProviderSpecific([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			BulkCopyAllTypes(context, BulkCopyType.ProviderSpecific);
		}

		[ActiveIssue(ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "Code-set conversion function failed due to illegal sequence or invalid value.",
			Details = "no-issue: the Informix image needs locale configuration. Confirmed on CI, where the server reports the same IX000 code-set conversion failure, so this is not local to one machine.")]
		[Test]
		public async Task BulkCopyAllTypesMultipleRowsAsync([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			await BulkCopyAllTypesAsync(context, BulkCopyType.MultipleRows);
		}

		[ActiveIssue(ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0102E",
			Details = "no-issue: as BulkCopyAllTypesProviderSpecific - the client refuses the conversion rather than the server refusing the code set.")]
		[Test]
		public async Task BulkCopyAllTypesProviderSpecificAsync([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			await BulkCopyAllTypesAsync(context, BulkCopyType.ProviderSpecific);
		}

		[Test]
		public void CreateAllTypes([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<AllType>()
					.HasTableName("AllTypeCreateTest")
				.Build();

			db.AddMappingSchema(ms);

			try
			{
				db.DropTable<AllType>();
			}
			catch
			{
			}

			var table = db.CreateTable<AllType>();

			table.ToList();

			db.DropTable<AllType>();
		}
		#endregion

		[Table]
		sealed class DateParameterInCaseRow
		{
			[PrimaryKey] public int       Id    { get; set; }
			[Column]     public DateTime  Plain { get; set; }
			[Column]     public DateTime? Date  { get; set; }
		}

		static readonly DateTime DateParameterInCaseStored = new(2020, 1, 1, 10, 0, 0);
		static readonly DateTime DateParameterInCaseValue  = new(2026, 6, 6, 1, 1, 1);

		static DateParameterInCaseRow[] DateParameterInCaseData =>
		[
			new() { Id = 1, Plain = DateParameterInCaseStored, Date = DateParameterInCaseStored },
			new() { Id = 2, Plain = DateParameterInCaseStored },
		];

		[Test]
		public void DateParameterNextToColumnInCaseSelect([IncludeDataSources(true, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(DateParameterInCaseData);

			var value = DateParameterInCaseValue;

			t.OrderBy(x => x.Id).Select(x => x.Date != null ? value : x.Plain).ToArray()
				.ShouldBe([DateParameterInCaseValue, DateParameterInCaseStored]);

			value = DateParameterInCaseValue.AddDays(1);

			t.OrderBy(x => x.Id).Select(x => x.Date != null ? value : x.Plain).ToArray()
				.ShouldBe([DateParameterInCaseValue.AddDays(1), DateParameterInCaseStored]);
		}

		[Test]
		public void DateParameterNextToNonTemporalParameterInCase([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataConnection(context);
			using var t  = db.CreateLocalTable(DateParameterInCaseData);

			var value = DateParameterInCaseValue;
			var text  = "2021-02-03 04:05:06";

			t.OrderBy(x => x.Id).Select(x => x.Date != null ? value : Sql.Convert(Sql.Types.DateTime, text)).ToArray()
				.ShouldBe([DateParameterInCaseValue, new DateTime(2021, 2, 3, 4, 5, 6)]);

			db.LastQuery!.ShouldNotContain(text);
		}

		[Test]
		public void DateParameterInCaseStaysBoundElsewhere([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataConnection(context);
			using var t  = db.CreateLocalTable(DateParameterInCaseData);

			var value = DateParameterInCaseValue;

			t.Where(x => x.Plain != value).OrderBy(x => x.Id).Select(x => x.Date != null ? value : x.Plain).ToArray()
				.ShouldBe([DateParameterInCaseValue, DateParameterInCaseStored]);

			db.LastQuery!.ShouldContain("@value");
		}

		[Test]
		public void DateParameterNextToColumnInCaseUpdate([IncludeDataSources(true, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(DateParameterInCaseData);

			var value = DateParameterInCaseValue;

			t.Update(x => new DateParameterInCaseRow { Date = x.Date != null ? value : Sql.DateAdd(Sql.DateParts.Day, 1, x.Plain) });

			t.OrderBy(x => x.Id).Select(x => x.Date).ToArray()
				.ShouldBe([DateParameterInCaseValue, DateParameterInCaseStored.AddDays(1)]);
		}

		[Table]
		sealed class SuspendableMember
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Table]
		sealed class MemberSuspension
		{
			[Column] public int      MemberId    { get; set; }
			[Column] public bool     IsPermanent { get; set; }
			[Column] public DateTime EndsOn      { get; set; }
		}

		[ActiveIssue(6397, Configuration = TestProvName.AllInformix, SkipForLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[3]{1}but was",
			Details = "A date parameter inside a CASE in a NOT EXISTS predicate returns [1, 3] instead of [3]; measured on CI: Informix.DB2 direct (the remote context passes).")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6397")]
		// Informix: the convert visitor inlines a date parameter in CASE but IsParameterDependedElement does not declare it; SQLite is the control
		public void DateParameterInCaseInsideNotExists([IncludeDataSources(true, TestProvName.AllInformix, TestProvName.AllSQLiteBase)] string context)
		{
			using var db       = GetDataContext(context);
			using var members  = db.CreateLocalTable<SuspendableMember>([new() { Id = 1 }, new() { Id = 2 }, new() { Id = 3 }]);
			using var suspends = db.CreateLocalTable<MemberSuspension>(
			[
				// permanent: suspended regardless of EndsOn
				new() { MemberId = 1, IsPermanent = true,  EndsOn = new DateTime(2000, 1, 1) },
				// temporary, ends in 2030
				new() { MemberId = 2, IsPermanent = false, EndsOn = new DateTime(2030, 1, 1) },
				// temporary, already ended
				new() { MemberId = 3, IsPermanent = false, EndsOn = new DateTime(2000, 1, 1) },
			]);

			var day = new DateTime(2026, 6, 6);

			var query =
				from m in members
				where !suspends.Any(s => s.MemberId == m.Id && (s.IsPermanent ? day : s.EndsOn) >= day)
				orderby m.Id
				select m.Id;

			query
				.ToArray()
				.ShouldBe([3]);

			// same cached query, different parameter value
			day = new DateTime(2031, 1, 1);

			query
				.ToArray()
				.ShouldBe([2, 3]);
		}

		[Table]
		sealed class ConcatUpdateRow
		{
			[PrimaryKey] public int     Id        { get; set; }
			[Column]     public string? FirstName { get; set; }
			[Column]     public string? LastName  { get; set; }
		}

		[ActiveIssue(6645, Configuration = TestProvName.AllInformix, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"SecondTooth!\"{1}but was",
			Details = "The concatenation is stored padded with blanks; measured on Informix.DB2 with the default string length, a column of length 50 is not padded")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6645")]
		// Informix: a concatenation over a nullable column is stored blank-padded by UPDATE; SQLite is the control
		public void ConcatOverNullableColumnIsNotPaddedByUpdate([IncludeDataSources(true, TestProvName.AllInformix, TestProvName.AllSQLiteBase)] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable<ConcatUpdateRow>(
			[
				new() { Id = 1, FirstName = "First",       LastName = "old" },
				new() { Id = 2, FirstName = "SecondTooth", LastName = "old" },
				new() { Id = 3, FirstName = "Third",       LastName = "old" },
			]);

			// the setter is a sub-query on purpose: an UPDATE over the joined query itself stores NULL for the unmatched row
			rows
				.Where(r => r.Id == 1 || r.Id == 3)
				.Set(
					r => r.LastName,
					r => (
						from x in rows
						from a in rows.LeftJoin(a => a.Id == x.Id + 1)
						where x.Id == r.Id
						select a.FirstName + "!"
					)
					.Single())
				.Update();

			var result = rows
				.OrderBy(r => r.Id)
				.Select(r => r.LastName)
				.ToArray();

			result[0].ShouldBe("SecondTooth!");
			result[1].ShouldBe("old");
			result[2].ShouldBe("!");
		}

		[Table]
		sealed class NvlParameterRow
		{
			[PrimaryKey] public int  Id     { get; set; }
			[Column]     public int  UserId { get; set; }
			[Column]     public int? N      { get; set; }
		}

		[ActiveIssue(6397, Configuration = TestProvName.AllInformix, Platforms = TestPlatform.Linux, SkipForLinqService = true, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "A syntax error has occurred",
			Details = "The parameter below Nvl is inlined without its value; a remote context passes; measured on CI: Informix.DB2 on Linux, where the client reports the server text")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6397")]
		// Informix: every parameter below a coalesce is inlined (Nvl) but IsParameterDependedElement does not declare it; SQLite is the control
		public void ParameterBelowNvlInSubquery([IncludeDataSources(true, TestProvName.AllInformix, TestProvName.AllSQLiteBase)] string context)
		{
			using var db   = GetDataContext(context);
			using var rows = db.CreateLocalTable<NvlParameterRow>(
			[
				new() { Id = 1, UserId = 1, N = null },
				new() { Id = 2, UserId = 1, N = 0    },
				new() { Id = 3, UserId = 2, N = null },
				new() { Id = 4, UserId = 1, N = 5    },
				new() { Id = 5, UserId = 2, N = 0    },
			]);

			// the only parameter is a non-nullable int, used twice
			var userId = 1;

			var query =
				from x in rows
				where x.UserId == userId && (x.N ?? rows.Count(y => y.UserId == userId)) == 0
				orderby x.Id
				select x.Id;

			// N = NULL falls back to the user's row count, which is not 0
			query
				.ToArray()
				.ShouldBe([2]);

			// same cached query, different parameter value
			userId = 2;

			query
				.ToArray()
				.ShouldBe([5]);
		}

		sealed class DateTime2FractionRow
		{
			[PrimaryKey]                            public int      Id    { get; set; }
			[Column(DataType = DataType.DateTime2)] public DateTime Value { get; set; }
		}

		/// <summary>
		/// A DateTime2 column and a cast to DateTime2 keep the five fraction digits Informix can hold.
		/// </summary>
		[Test]
		public void DateTime2KeepsFiveFractionDigits([IncludeDataSources(true, TestProvName.AllInformix)] string context)
		{
			var value = new DateTime(2026, 6, 1, 10, 0, 0).AddTicks(1234500);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([new DateTime2FractionRow { Id = 1, Value = value }]);

			var stored = t
				.Select(r => r.Value)
				.Single();

			stored.ShouldBe(value);

			var converted = t
				.Select(r => Sql.AsSql(Sql.Convert(Sql.Types.DateTime2, r.Value)))
				.Single();

			converted.ShouldBe(value);
		}

		sealed class DateTime2NoFractionRow
		{
			[PrimaryKey]                                           public int      Id    { get; set; }
			[Column(DataType = DataType.DateTime2, Precision = 0)] public DateTime Value { get; set; }
		}

		/// <summary>
		/// A DateTime2 column with no fractional seconds is a whole-second datetime, not FRACTION(1).
		/// </summary>
		[Test]
		public void DateTime2WithZeroPrecisionKeepsWholeSeconds([IncludeDataSources(true, TestProvName.AllInformix)] string context)
		{
			var value = new DateTime(2026, 6, 1, 10, 0, 0);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([new DateTime2NoFractionRow { Id = 1, Value = value.AddTicks(1234500) }]);

			var stored = t
				.Select(r => r.Value)
				.Single();

			stored.ShouldBe(value);
		}

		public class DateTimeTestTable
		{
			public DateTime DateTimeField { get; set; }
		}

		public enum DateTimeQuantifiers
		{
			Year,
			Month,
			Day,
			Hour,
			Minute,
			Second,
			Fraction,
			Fraction1,
			Fraction2,
			Fraction3,
			Fraction4,
			Fraction5
		}

		public static IEnumerable<Tuple<DateTimeQuantifiers, DateTimeQuantifiers>> DateTimePairs
		{
			get
			{
#pragma warning disable CA2263 // Prefer generic overload when type is known
				var values = Enum.GetValues(typeof(DateTimeQuantifiers)).Cast<int>().OrderBy(_ => _).Cast<DateTimeQuantifiers>().ToArray();
#pragma warning restore CA2263 // Prefer generic overload when type is known

				for (var i = 0; values[i] != DateTimeQuantifiers.Fraction1; i++)
				{
					for (var j = i; j < values.Length; j++)
					{
						yield return Tuple.Create(values[i], values[j]);
					}
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1307")]
		public void InsertDateTimeWithInformixQualifiers(
			[IncludeDataSources(true, TestProvName.AllInformix)] string context,
			[Values] bool inlineParameters,
			[ValueSource(nameof(DateTimePairs))] Tuple<DateTimeQuantifiers, DateTimeQuantifiers> quantifiers)
		{
			var ms = new MappingSchema();
			new FluentMappingBuilder(ms)
				.Entity<DateTimeTestTable>()
					.Property(t => t.DateTimeField)
						.HasDbType($"datetime {GetQuantifierName(quantifiers.Item1)} to {GetQuantifierName(quantifiers.Item2)}")
				.Build();

			var isIDS = IsIDSProvider(context);

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<DateTimeTestTable>();
			db.InlineParameters = inlineParameters;

			var input    = new DateTime(2134, 5, 21, 13, 45, 43).AddTicks(1234567);
			var expected = GetExpectedDatetime(isIDS, input, quantifiers.Item1, quantifiers.Item2);

			db.GetTable<DateTimeTestTable>().Insert(() => new DateTimeTestTable()
			{
				DateTimeField = input
			});

			var actual = db.GetTable<DateTimeTestTable>().Single().DateTimeField;

			Assert.That(actual, Is.EqualTo(expected));
		}

		private static string GetQuantifierName(DateTimeQuantifiers quantifier)
		{
			return quantifier switch
			{
				DateTimeQuantifiers.Fraction1 => "fraction(1)",
				DateTimeQuantifiers.Fraction2 => "fraction(2)",
				DateTimeQuantifiers.Fraction3 => "fraction(3)",
				DateTimeQuantifiers.Fraction4 => "fraction(4)",
				DateTimeQuantifiers.Fraction5 => "fraction(5)",
				_                             => quantifier.ToString(),
			};
		}

		private DateTime GetExpectedDatetime(bool isIDS, DateTime input, DateTimeQuantifiers largest, DateTimeQuantifiers smallest)
		{
			var year   = 1200;
			var month  = 1;
			var day    = 1;
			var hour   = 0;
			var minute = 0;
			var second = 0;
			var ticks  = 0;

			if (isIDS && largest >= DateTimeQuantifiers.Hour && smallest <= DateTimeQuantifiers.Second)
			{
				// this selectivity for default year doesn't make any sense, but this is how IDS driver behaves
				year = 1;
			}

			if (largest == DateTimeQuantifiers.Year)
			{
				year = input.Year;
			}

			if (largest <= DateTimeQuantifiers.Month && smallest >= DateTimeQuantifiers.Month)
			{
				month = input.Month;
			}

			if (largest <= DateTimeQuantifiers.Day && smallest >= DateTimeQuantifiers.Day)
			{
				day = input.Day;
			}

			if (largest <= DateTimeQuantifiers.Hour && smallest >= DateTimeQuantifiers.Hour)
			{
				hour = input.Hour;
			}

			if (largest <= DateTimeQuantifiers.Minute && smallest >= DateTimeQuantifiers.Minute)
			{
				minute = input.Minute;
			}

			if (largest <= DateTimeQuantifiers.Second && smallest >= DateTimeQuantifiers.Second)
			{
				second = input.Second;
			}

			if (largest <= DateTimeQuantifiers.Fraction5 && smallest >= DateTimeQuantifiers.Fraction)
			{
				var digits = 3;
				if (smallest != DateTimeQuantifiers.Fraction)
				{
					digits = smallest - DateTimeQuantifiers.Fraction;
				}

				ticks = ((int)(input.Ticks % 10000000) / (int)Math.Pow(10, 7 - digits)) * (int)Math.Pow(10, 7 - digits);
			}

			return new DateTime(year, month, day, hour, minute, second).AddTicks(ticks);
		}

		[Table("LocalizedTextRecord")]
		public class LocalizedTextRecord
		{
			[Column(IsPrimaryKey = true, DbType = "serial")]
			public int Id { get; set; }

			[Column(Length = 255, DataType = DataType.VarChar)]
			public string? Content { get; set; }
		}

		// server and client should run with DB_LOCALE=en_us.utf8;CLIENT_LOCALE=en_us.utf8 options
		// and database should be created with same locale
		const string InformixLocale =
			"no-issue: the Informix image needs locale configuration - these four write CJK text, which the server "
			+ "cannot convert. Confirmed on CI, where it reports the same IX000 code-set conversion failure, so it is "
			+ "not local to one machine. The gate is unrelated to the issue linked in the test descriptions.";

		const string InformixLocaleError = "Code-set conversion function failed due to illegal sequence or invalid value.";

		[ActiveIssue(ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = InformixLocaleError, Details = InformixLocale)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1307")]
		public void InsertMultibyteText([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			using var tbl = db.CreateLocalTable<LocalizedTextRecord>();
			var test = new LocalizedTextRecord()
			{
				Content = "中文字中文字中文字"
			};

			db.Insert(test);
		}

		[ActiveIssue(ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = InformixLocaleError, Details = InformixLocale)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1307")]
		public void UpdateMultibyteText([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			using var tbl = db.CreateLocalTable<LocalizedTextRecord>();
			var test = new LocalizedTextRecord()
			{
				Content = "中文字中文字中文字"
			};

			db.Update(test);
		}

		[ActiveIssue(ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = InformixLocaleError, Details = InformixLocale)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1307")]
		public void InsertOrReplaceMultibyteText([IncludeDataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			using var tbl = db.CreateLocalTable<LocalizedTextRecord>();
			var test = new LocalizedTextRecord()
			{
				Content = "中文字中文字中文字"
			};

			db.InsertOrReplace(test);
		}
	}
}
