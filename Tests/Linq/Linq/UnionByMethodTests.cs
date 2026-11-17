#if !NETFRAMEWORK

using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;
using LinqToDB.Remote;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class UnionByMethodTests : TestBase
	{
		[Table]
		public class UnionByTable
		{
			[PrimaryKey] public int    Id       { get; set; }
			[Column]     public int    Key      { get; set; }
			[Column]     public string Value    { get; set; } = null!;
			[Column]     public int?   Priority { get; set; }
		}

		[Test]
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName)]
		public void UnionByDefaultNullsPosition([DataSources] string context)
		{
			var left = new[]
			{
				new UnionByTable { Id = 1, Key = 10, Value = "a", Priority = null },
				new UnionByTable { Id = 2, Key = 20, Value = "b", Priority = 5    },
			};

			var right = new[]
			{
				new UnionByTable { Id = 3, Key = 10, Value = "c", Priority = 3    },
				new UnionByTable { Id = 4, Key = 20, Value = "d", Priority = null },
			};

			// The OrderBy preceding UnionBy is extracted for the dedup ROW_NUMBER and bypasses OrderByBuilder,
			// so the configured default NULLS position must still be applied — same survivor per key as explicit.
			using var db         = GetDataContext(context, o => o.UseDefaultNullsPosition(Sql.NullsPosition.Last));
			using var leftTable  = db.CreateLocalTable("UnionByLeft",  left);
			using var rightTable = db.CreateLocalTable("UnionByRight", right);

			var byDefault = leftTable
				.OrderBy(x => x.Priority)
				.UnionBy(rightTable, x => x.Key)
				.OrderBy(x => x.Key).Select(x => x.Id).ToList();

			var byExplicit = leftTable
				.OrderBy(x => x.Priority, Sql.NullsPosition.Last)
				.UnionBy(rightTable, x => x.Key)
				.OrderBy(x => x.Key).Select(x => x.Id).ToList();

			byDefault.ShouldBe(byExplicit);
		}

		[Test]
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName)]
		public void UnionByBasic([DataSources] string context)
		{
			var left = new[]
			{
				new UnionByTable { Id = 1, Key = 10, Value = "a" },
				new UnionByTable { Id = 2, Key = 20, Value = "b" },
				new UnionByTable { Id = 3, Key = 30, Value = "c" },
			};

			var right = new[]
			{
				new UnionByTable { Id = 4, Key = 20, Value = "d" },
				new UnionByTable { Id = 5, Key = 30, Value = "e" },
				new UnionByTable { Id = 6, Key = 40, Value = "f" },
			};

			using var db         = GetDataContext(context);
			using var leftTable  = db.CreateLocalTable("UnionByLeft",  left);
			using var rightTable = db.CreateLocalTable("UnionByRight", right);

			var query = leftTable
				.UnionBy(rightTable, x => x.Key)
				.OrderBy(x => x.Key);

			AssertQuery(query);
		}

		[Test]
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[RejectedWhenUntrusted(RemoteRejectionReason.TextNotInCatalog, SqlTextKind.TableName)]
		public void UnionByWithFilter([DataSources] string context)
		{
			var left = new[]
			{
				new UnionByTable { Id = 1, Key = 10, Value = "a" },
				new UnionByTable { Id = 2, Key = 20, Value = "b" },
				new UnionByTable { Id = 3, Key = 30, Value = "c" },
			};

			var right = new[]
			{
				new UnionByTable { Id = 4, Key = 20, Value = "d" },
				new UnionByTable { Id = 5, Key = 30, Value = "e" },
				new UnionByTable { Id = 6, Key = 40, Value = "f" },
			};

			using var db         = GetDataContext(context);
			using var leftTable  = db.CreateLocalTable("UnionByLeft",  left);
			using var rightTable = db.CreateLocalTable("UnionByRight", right);

			var query = leftTable
				.UnionBy(rightTable.Where(x => x.Key >= 30), x => x.Key)
				.OrderBy(x => x.Key);

			AssertQuery(query);
		}

		[Test]
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		public void UnionBySameTable([DataSources] string context)
		{
			var data = new[]
			{
				new UnionByTable { Id = 1, Key = 10, Value = "a" },
				new UnionByTable { Id = 2, Key = 10, Value = "b" },
				new UnionByTable { Id = 3, Key = 20, Value = "c" },
				new UnionByTable { Id = 4, Key = 20, Value = "d" },
				new UnionByTable { Id = 5, Key = 30, Value = "e" },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = table
				.OrderBy(x => x.Id)
				.UnionBy(table, x => x.Key)
				.OrderBy(x => x.Id);

			AssertQuery(query);
		}

		[Test]
		[ThrowsCannotBeConverted]
		public void UnionByWithComparerShouldFail([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var left = new[]
			{
				new UnionByTable { Id = 1, Key = 10, Value = "a" },
				new UnionByTable { Id = 2, Key = 20, Value = "b" },
			};

			var right = new[]
			{
				new UnionByTable { Id = 3, Key = 20, Value = "c" },
				new UnionByTable { Id = 4, Key = 30, Value = "d" },
			};

			using var db         = GetDataContext(context);
			using var leftTable  = db.CreateLocalTable("UnionByLeft",  left);
			using var rightTable = db.CreateLocalTable("UnionByRight", right);

			var comparer = EqualityComparer<int>.Default;

			_= leftTable
				.UnionBy(rightTable, x => x.Key, comparer)
				.OrderBy(x => x.Key)
				.ToList();
		}
	}
}

#endif
