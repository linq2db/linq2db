using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.DataProvider.Types
{
	[TestFixture]
	public class PostgreSQLFloatPrecisionTests : TestBase
	{
		const double HighPrecisionValue = 1.23456789012345;

		[Table]
		sealed class FloatPrecisionRow
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DbType = "float(24)")]
			public double Float24 { get; set; }

			[Column(DbType = "float(25)")]
			public double Float25 { get; set; }

			[Column(DbType = "float(53)")]
			public double Float53 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6710")]
		public void Float25AndFloat53KeepDoublePrecision([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<FloatPrecisionRow>();

			db.Insert(new FloatPrecisionRow
			{
				Id      = 1,
				Float24 = HighPrecisionValue,
				Float25 = HighPrecisionValue,
				Float53 = HighPrecisionValue,
			});

			var stored = table
				.Where(r => r.Id == 1)
				.Single();

			stored.Float53.ShouldBe(HighPrecisionValue);
			stored.Float25.ShouldBe(HighPrecisionValue);
			stored.Float24.ShouldNotBe(HighPrecisionValue);

			table
				.Where(r => r.Float53 == HighPrecisionValue)
				.Select(r => r.Id)
				.Single()
				.ShouldBe(1);

			table
				.Where(r => r.Float25 == HighPrecisionValue)
				.Select(r => r.Id)
				.Single()
				.ShouldBe(1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6710")]
		public void ProviderSpecificBulkCopyWritesFloat25AndFloat53([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable<FloatPrecisionRow>();

			db.BulkCopy(
				new BulkCopyOptions { BulkCopyType = BulkCopyType.ProviderSpecific },
				new[]
				{
					new FloatPrecisionRow
					{
						Id      = 1,
						Float24 = HighPrecisionValue,
						Float25 = HighPrecisionValue,
						Float53 = HighPrecisionValue,
					},
				});

			var stored = table
				.Where(r => r.Id == 1)
				.Single();

			stored.Float53.ShouldBe(HighPrecisionValue);
			stored.Float25.ShouldBe(HighPrecisionValue);
			stored.Float24.ShouldNotBe(HighPrecisionValue);
		}
	}
}
