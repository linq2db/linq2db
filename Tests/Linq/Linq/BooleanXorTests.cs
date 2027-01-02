using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

namespace Tests.Linq
{
	[TestFixture]
	public class BooleanXorTests : TestBase
	{
		[Table]
		sealed class BoolXorRow
		{
			[PrimaryKey] public int  Id        { get; set; }
			[Column]     public bool Flag      { get; set; }
			[Column]     public bool OtherFlag { get; set; }
			[Column]     public bool? FlagN    { get; set; }

			public static readonly BoolXorRow[] Data =
			[
				new() { Id = 1, Flag = true,  OtherFlag = true,  FlagN = true  },
				new() { Id = 2, Flag = true,  OtherFlag = false, FlagN = false },
				new() { Id = 3, Flag = false, OtherFlag = true,  FlagN = null  },
				new() { Id = 4, Flag = false, OtherFlag = false, FlagN = true  },
				new() { Id = 5, Flag = false, OtherFlag = true,  FlagN = false },
				new() { Id = 6, Flag = false, OtherFlag = false, FlagN = null  },
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6857")]
		public void BoolXorComparisonInWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(BoolXorRow.Data);

			AssertQuery(
				tb
					.Where(t => t.Flag ^ (t.Id > 1))
					.OrderBy(t => t.Id)
					.Select(t => t.Id));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6857")]
		public void BoolXorComparisonInSelect([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(BoolXorRow.Data);

			AssertQuery(
				tb
					.OrderBy(t => t.Id)
					.Select(t => t.Flag ^ (t.Id > 1)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6857")]
		public void BoolXorColumns([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(BoolXorRow.Data);

			AssertQuery(
				tb
					.Where(t => t.Flag ^ t.OtherFlag)
					.OrderBy(t => t.Id)
					.Select(t => t.Id));

			AssertQuery(
				tb
					.OrderBy(t => t.Id)
					.Select(t => t.Flag ^ t.OtherFlag));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6857")]
		public void NullableBoolXorKeepsNull([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(BoolXorRow.Data);

			AssertQuery(
				tb
					.OrderBy(t => t.Id)
					.Select(t => t.FlagN ^ t.Flag));

			AssertQuery(
				tb
					.Where(t => (t.FlagN ^ (t.Id > 1)) == true)
					.OrderBy(t => t.Id)
					.Select(t => t.Id));
		}
	}
}
