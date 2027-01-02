#if NET10_0_OR_GREATER
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class RightJoinMethodTests : TestBase
	{
		[Test]
		public void RightJoinSimple([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				db.Parent.RightJoin(db.Child, p => p.ParentID, c => c.ParentID, (p, c) => new { ParentID = (int?)p!.ParentID, ChildID = (int?)c!.ChildID });

			AssertQuery(query);
		}

		[Test]
		public void RightJoinWithFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				db.Parent
					.Where(p => p.ParentID >= 4)
					.RightJoin(db.Child, p => p.ParentID, c => c.ParentID, (p, c) => new { p, c });

			AssertQuery(query);
		}

		[Test]
		public void RightJoinWithNullableKey([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));

			var query =
				db.Parent.RightJoin(
					db.Parent,
					p1 => new { p1.ParentID, p1.Value1 },
					p2 => new { p2.ParentID, p2.Value1 },
					(p1, p2) => p2);

			AssertQuery(query);
		}

		[Test]
		public void RightJoinWithSubquery([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				db.Parent
					.Where(p => p.ParentID > 0)
					.Take(10)
					.RightJoin(
						db.Child,
						p => p.ParentID,
						c => c.ParentID,
						(p, c) => new { ParentID = (int?)p!.ParentID, ChildID = (int?)c!.ChildID });

			AssertQuery(query);
		}

		[Test]
		public void RightJoinWithCompositeKey([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));

			var query =
				db.Parent.RightJoin(
					db.Child,
					p => new { p.ParentID, ID2 = p.Value1 ?? 0 },
					c => new { c.ParentID, ID2 = c.ParentID },
					(p, c) => new { p, c });

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6310")]
		public void RightJoinWithNullComparer([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				db.Parent.RightJoin(db.Child, p => p.ParentID, c => c.ParentID, (p, c) => new { ParentID = (int?)p!.ParentID, ChildID = (int?)c!.ChildID }, null);

			AssertQuery(query);
		}

		[Table("RightJoinedParent")]
		sealed class JoinedParent
		{
			[Column, PrimaryKey] public int Id { get; set; }

			public static readonly JoinedParent[] Data =
			[
				new() { Id = 1 },
				new() { Id = 2 },
				new() { Id = 3 },
			];
		}

		[Table("RightJoinedChild")]
		sealed class JoinedChild
		{
			[Column, PrimaryKey] public int  Id       { get; set; }
			[Column]             public int  ParentId { get; set; }
			[Column]             public int? N        { get; set; }

			public static readonly JoinedChild[] Data =
			[
				new() { Id = 11, ParentId = 1, N = 1    },
				new() { Id = 12, ParentId = 1, N = null },
				new() { Id = 21, ParentId = 2, N = 5    },
			];
		}

		[ActiveIssue(6944, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 1, ChildId =  }, { Id = 3, ChildId =  }]",
			Details = "The rows without a match (1 and 3) are lost when a filtered RightJoin is joined again with InnerJoin; measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6944")]
		public void FilterStaysOnOptionalSideOfJoinedRightJoin([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var right = children
				.Where(c => c.N == 5)
				.RightJoin(parents, (c, q) => c.ParentId == q.Id, (c, q) => new { q.Id, ChildId = (int?)c.Id });

			var query =
				from p in parents
				from x in right.InnerJoin(x => x.Id == p.Id)
				select new { p.Id, x.ChildId };

			var expected = new[]
			{
				new { Id = 1, ChildId = (int?)null },
				new { Id = 2, ChildId = (int?)21 },
				new { Id = 3, ChildId = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		[ActiveIssue(6944, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 1, ChildId =  }, { Id = 3, ChildId =  }]",
			Details = "The rows without a match (1 and 3) are lost when a filtered RightJoin is joined again with Join; measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6944")]
		public void FilterStaysOnOptionalSideOfRightJoinInMethodJoin([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var right = children
				.Where(c => c.N == 5)
				.RightJoin(parents, (c, q) => c.ParentId == q.Id, (c, q) => new { q.Id, ChildId = (int?)c.Id });

			var query = parents.Join(right, p => p.Id, x => x.Id, (p, x) => new { p.Id, x.ChildId });

			var expected = new[]
			{
				new { Id = 1, ChildId = (int?)null },
				new { Id = 2, ChildId = (int?)21 },
				new { Id = 3, ChildId = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		// YDB is not gated: it returns the nine rows.
		[ActiveIssue(6944,
			Configurations =
			[
				TestProvName.AllAccess,
				TestProvName.AllClickHouse,
				TestProvName.AllDB2,
				TestProvName.AllDuckDB,
				TestProvName.AllFirebird,
				TestProvName.AllInformix,
				TestProvName.AllMySql,
				TestProvName.AllOracle,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSapHana,
				ProviderName.SqlCe,
				TestProvName.AllSQLite,
				TestProvName.AllSqlServer,
				TestProvName.AllSybase,
			],
			ErrorTypeName = "Shouldly.ShouldAssertException",
			ErrorMessage = "is missing{0}[{ Id = 1, ChildId =  }, { Id = 1, ChildId =  }, { Id = 2, ChildId =  }, { Id = 2, ChildId =  }, { Id = 3, ChildId =  }, { Id = 3, ChildId =  }]",
			Details = "A filtered RightJoin in a cross join returns 3 rows instead of 9. Measured on Access ACE (OLE DB and ODBC), Access.LibRed.Accdb, ClickHouse (three clients), DB2, DuckDB, Firebird 2.5, 3 and 5, Informix.DB2, MySqlConnector 5.7 and 8.0, MariaDB 11, Oracle 11 to 23 (managed), PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SapHana.Native, SqlCe, SQLite.Classic, SQLite.MS, SQL Server 2017, 2022 and 2025 (MS client) and Sybase.Managed; the other versions and clients of these families were not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6944")]
		public void FilterStaysOnOptionalSideOfCrossJoinedRightJoin([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var right = children
				.Where(c => c.N == 5)
				.RightJoin(parents, (c, q) => c.ParentId == q.Id, (c, q) => new { q.Id, ChildId = (int?)c.Id });

			var query =
				from p in parents
				from x in right
				select new { p.Id, x.ChildId };

			var expected = new[]
			{
				new { Id = 1, ChildId = (int?)null },
				new { Id = 1, ChildId = (int?)21 },
				new { Id = 1, ChildId = (int?)null },
				new { Id = 2, ChildId = (int?)null },
				new { Id = 2, ChildId = (int?)21 },
				new { Id = 2, ChildId = (int?)null },
				new { Id = 3, ChildId = (int?)null },
				new { Id = 3, ChildId = (int?)21 },
				new { Id = 3, ChildId = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		// Native Access, SQL CE, MySQL and Sybase are left out as in FullJoinMethodTests.FullJoinSimple: no FULL OUTER JOIN there.
		[ActiveIssue(6944, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 1, ChildId =  }, { Id = 3, ChildId =  }]",
			Details = "The rows without a match (1 and 3) are lost when a filtered FullJoin is joined again with InnerJoin; measured on every local provider of this test, the other versions and clients were not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6944")]
		public void FilterStaysOnOptionalSideOfJoinedFullJoin(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllMySql, TestProvName.AllSybase)] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var right = children
				.Where(c => c.N == 5)
				.FullJoin(parents, (c, q) => c.ParentId == q.Id, (c, q) => new { q.Id, ChildId = (int?)c.Id });

			var query =
				from p in parents
				from x in right.InnerJoin(x => x.Id == p.Id)
				select new { p.Id, x.ChildId };

			var expected = new[]
			{
				new { Id = 1, ChildId = (int?)null },
				new { Id = 2, ChildId = (int?)21 },
				new { Id = 3, ChildId = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		[ActiveIssue(6944, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 1, RightId = 1, ChildId =  }, { Id = 3, RightId = 3, ChildId =  }]",
			Details = "x.Id reads NULL for the rows without a match (1 and 3) when a filtered RightJoin is joined again with LeftJoin; measured on every local provider of this test but YDB")]
		[ActiveIssue(6944, Configuration = TestProvName.AllYdb, ErrorMessage = "each equality predicate argument must depend on exactly one JOIN input",
			Details = "YDB refuses the query, where the filter of the RightJoin is in the ON of the LEFT JOIN; measured on YDB, direct and remote")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6944")]
		public void FilterStaysOnOptionalSideOfLeftJoinedRightJoin([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(JoinedParent.Data);
			using var children = db.CreateLocalTable(JoinedChild.Data);

			var right = children
				.Where(c => c.N == 5)
				.RightJoin(parents, (c, q) => c.ParentId == q.Id, (c, q) => new { q.Id, ChildId = (int?)c.Id });

			var query =
				from p in parents
				from x in right.LeftJoin(x => x.Id == p.Id)
				select new { p.Id, RightId = (int?)x.Id, x.ChildId };

			var expected = new[]
			{
				new { Id = 1, RightId = (int?)1, ChildId = (int?)null },
				new { Id = 2, RightId = (int?)2, ChildId = (int?)21 },
				new { Id = 3, RightId = (int?)3, ChildId = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		[Table("RightJoinedGrandChild")]
		sealed class JoinedGrandChild
		{
			[Column, PrimaryKey] public int  Id       { get; set; }
			[Column]             public int? ParentId { get; set; }

			public static readonly JoinedGrandChild[] Data =
			[
				new() { Id = 111, ParentId = 1 },
				new() { Id = 221, ParentId = 2 },
			];
		}

		// Native Access and Oracle 11 are left out: they return a joined constant for a missing row also from a derived table (#6534).
		[ActiveIssue(6979, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 3, Value = 3 }]{1}unfiltered source",
			Details = "The constant of the unfiltered source is 3 instead of NULL for the parent without a grandchild. Measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6979")]
		public void RightJoinConstantOfOptionalSideIsNullOnMissingRow([DataSources(TestProvName.AllNativeAccess, TestProvName.AllOracle11)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(JoinedParent.Data);
			using var grandChildren = db.CreateLocalTable(JoinedGrandChild.Data);

			var expected = new[]
			{
				new { Id = 1, Value = (int?)3    },
				new { Id = 2, Value = (int?)3    },
				new { Id = 3, Value = (int?)null },
			};

			// control: the report has the right rows for a filtered source
			var control = grandChildren
				.Where(g => g.Id > 0)
				.Select(g => new { g.ParentId, Value = (int?)3 })
				.RightJoin(parents, (v, p) => v.ParentId == p.Id, (v, p) => new { p.Id, v.Value });

			control
				.ToList()
				.ShouldBe(expected, ignoreOrder: true, "filtered source");

			var query = grandChildren
				.Select(g => new { g.ParentId, Value = (int?)3 })
				.RightJoin(parents, (v, p) => v.ParentId == p.Id, (v, p) => new { p.Id, v.Value });

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true, "unfiltered source");
		}

		// Native Access, SQL CE, MySQL and Sybase are left out as in FullJoinMethodTests.FullJoinSimple: no FULL OUTER JOIN there.
		// Oracle 11 is left out: it returns a joined constant for a missing row also from a derived table (#6534).
		[ActiveIssue(6979, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 3, Value = 3 }]",
			Details = "The constant is 3 instead of NULL for the parent without a grandchild. Measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6979")]
		public void FullJoinConstantOfOptionalSideIsNullOnMissingRow(
			[DataSources(TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllMySql, TestProvName.AllSybase, TestProvName.AllOracle11)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(JoinedParent.Data);
			using var grandChildren = db.CreateLocalTable(JoinedGrandChild.Data);

			var query = grandChildren
				.Select(g => new { g.ParentId, Value = (int?)3 })
				.FullJoin(parents, (v, p) => v.ParentId == p.Id, (v, p) => new { p.Id, v.Value });

			var expected = new[]
			{
				new { Id = 1, Value = (int?)3    },
				new { Id = 2, Value = (int?)3    },
				new { Id = 3, Value = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		// Native Access and Oracle 11 are left out: they return a joined constant for a missing row also from a derived table (#6534).
		[ActiveIssue(6979, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[{ Id = 3, Value =  }]{1}is missing{2}[{ Id = 3, Value =  }]",
			Details = "The parent without a grandchild is not returned. Measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6979")]
		public void RightJoinConstantOfOptionalSideMatchesNullFilter([DataSources(TestProvName.AllNativeAccess, TestProvName.AllOracle11)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(JoinedParent.Data);
			using var grandChildren = db.CreateLocalTable(JoinedGrandChild.Data);

			var query = grandChildren
				.Select(g => new { g.ParentId, Value = (int?)3 })
				.RightJoin(parents, (v, p) => v.ParentId == p.Id, (v, p) => new { p.Id, v.Value })
				.Where(x => x.Value == null);

			var expected = new[]
			{
				new { Id = 3, Value = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		// Native Access and Oracle 11 are left out: they return a joined constant for a missing row also from a derived table (#6534).
		[ActiveIssue(6979, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 3, Value = 3 }]",
			Details = "The constant of the grouped source is 3 instead of NULL for the parent without a grandchild. Measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6979")]
		public void RightJoinConstantOfGroupedSourceIsNullOnMissingRow([DataSources(TestProvName.AllNativeAccess, TestProvName.AllOracle11)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(JoinedParent.Data);
			using var grandChildren = db.CreateLocalTable(JoinedGrandChild.Data);

			var query = grandChildren
				.GroupBy(g => g.ParentId)
				.Select(g => new { ParentId = g.Key, Value = (int?)3 })
				.RightJoin(parents, (v, p) => v.ParentId == p.Id, (v, p) => new { p.Id, v.Value });

			var expected = new[]
			{
				new { Id = 1, Value = (int?)3    },
				new { Id = 2, Value = (int?)3    },
				new { Id = 3, Value = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

		// Native Access and Oracle 11 are left out: they can return a value computed in a joined derived table for a missing row (#6534).
		[ActiveIssue(6979, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "is missing{0}[{ Id = 3, Value = 5 }]",
			Details = "The value is 5 instead of NULL for the parent without a grandchild. Measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6979")]
		public void RightJoinCoalesceOfOptionalSideIsNullOnMissingRow([DataSources(TestProvName.AllNativeAccess, TestProvName.AllOracle11)] string context)
		{
			using var db            = GetDataContext(context);
			using var parents       = db.CreateLocalTable(JoinedParent.Data);
			using var grandChildren = db.CreateLocalTable(JoinedGrandChild.Data);

			var query = grandChildren
				.Select(g => new { g.ParentId, Value = (int?)(g.ParentId ?? 5) })
				.RightJoin(parents, (v, p) => v.ParentId == p.Id, (v, p) => new { p.Id, v.Value });

			var expected = new[]
			{
				new { Id = 1, Value = (int?)1    },
				new { Id = 2, Value = (int?)2    },
				new { Id = 3, Value = (int?)null },
			};

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

#if NET11_0_OR_GREATER
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void RightJoinTupleOverload([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent.RightJoin(db.Child, p => p.ParentID, c => c.ParentID);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void RightJoinTupleOverloadComposed([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => p.ParentID >= 4)
				.RightJoin(db.Child, p => p.ParentID, c => c.ParentID)
				.Select(t => new { ParentID = (int?)t.Outer!.ParentID, t.Inner.ChildID });

			AssertQuery(query);
		}
#endif
	}
}
#endif
