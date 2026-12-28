using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB.Data;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.EntityFrameworkCore.Tests.Models.IssueModel;
using LinqToDB.EntityFrameworkCore.Tests.PostgreSQL.Models.IssueModel;
using LinqToDB.EntityFrameworkCore.Tests.SqlServer.Models.IssueModel;
using LinqToDB.Mapping;

using Microsoft.EntityFrameworkCore;

using NUnit.Framework;

using Shouldly;

using Tests;

namespace LinqToDB.EntityFrameworkCore.Tests
{
	[TestFixture]
	public class IssueTests : ContextTestBase<IssueContextBase>
	{
		protected override IssueContextBase CreateProviderContext(string provider, DbContextOptions<IssueContextBase> options)
		{
			return provider switch
			{
				_ when provider.IsAnyOf(TestProvName.AllPostgreSQL) => new PostgreSQL.Models.IssueModel.IssueContext(options),
				_ when provider.IsAnyOf(TestProvName.AllMySql) => new MySql.Models.IssueModel.IssueContext(options),
				_ when provider.IsAnyOf(TestProvName.AllSQLite) => new SQLite.Models.IssueModel.IssueContext(options),
				_ when provider.IsAnyOf(TestProvName.AllSqlServer) => new SqlServer.Models.IssueModel.IssueContext(options),
				_ => throw new InvalidOperationException($"{nameof(CreateProviderContext)} is not implemented for provider {provider}")
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/73")]
		public void SelfReferencedParentNameProjectionMatchesEf([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var q = ctx.Issue73Entities
				.Where(x => x.Name == "Name1_3")
				.Select(x => x.Parent!.Name + ">" + x.Name);

			var efItems = q.ToList();
			var linq2dbItems = q.ToLinqToDB().ToList();

			AreEqual(efItems, linq2dbItems);
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/117")]
		public void OptionalNavigationIncludeUsesNoInnerJoin([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var userId = 1;

			var query =
				from p in ctx.Patents.Include(p => p.Assessment)
				where p.Assessment == null || (p.Assessment.TechnicalReviewerId != userId)
				select new { PatentId = p.Id, UserId = userId };

			var resultEF = query.ToArray();

			using var db = ctx.CreateLinqToDBConnection();

			_ = query.ToLinqToDB(db).ToArray();

			Assert.That(db.LastQuery, Does.Not.Contain("INNER"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/321")]
		public void AsSqlServerThenToLinqToDB([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var _ = ctx.Patents.AsSqlServer().ToLinqToDB().ToArray();
		}

#if !NETFRAMEWORK
		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/345")]
		public void AsNoTrackingWithIdentityResolutionHandling([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			_ = ctx.Patents.AsNoTrackingWithIdentityResolution().ToLinqToDB().ToArray();
		}
#endif

		[ActiveIssue(4603, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Unexpected expression type")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4603")]
		public async ValueTask RecursiveCteWithThenInclude([EFDataSources(TestProvName.AllMySql57)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var linq2DbCtx = ctx.CreateLinqToDBContext();

			var cte = linq2DbCtx.GetCte<Parent>(
				hierarchy =>
				{
					return (ctx.Parents
					.Include(x=> x.Children)
					.ThenInclude(x => x.GrandChildren)
					.Select(@t => @t)).Concat(ctx.Parents.Join(hierarchy, o => o.ParentId, c => c.Id, (d, c) => d));
				});

			var cteResult = await cte.ToListAsyncLinqToDB();

			Assert.That(cteResult, Has.Count.EqualTo(2));

			var p = cteResult.FirstOrDefault(r => r.Id == 1);
			Assert.That(p, Is.Not.Null);
			Assert.That(p.Children, Has.Count.EqualTo(1));
			var c = p.Children.FirstOrDefault(r => r.Id == 11);
			Assert.That(c, Is.Not.Null);
			Assert.That(c.GrandChildren, Has.Count.EqualTo(1));
			var gc = p.Children.FirstOrDefault(r => r.Id == 21);
			Assert.That(gc, Is.Not.Null);

			p = cteResult.FirstOrDefault(r => r.Id == 2);
			Assert.That(p, Is.Not.Null);
			Assert.That(p.Children, Has.Count.EqualTo(1));
			c = p.Children.FirstOrDefault(r => r.Id == 12);
			Assert.That(c, Is.Not.Null);
			Assert.That(c.GrandChildren, Has.Count.EqualTo(1));
			gc = p.Children.FirstOrDefault(r => r.Id == 22);
			Assert.That(gc, Is.Not.Null);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4570")]
		public void ConstantPredicatesCombinedWithAnySubquery([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var result = (from ua in ctx.Parents
						  where ua.ParentId == 55377
						  && true && ( true || false)
						  && ctx.Parents.Any()
						  select 1).ToLinqToDB();
			result.ToArray();
		}

		[ActiveIssue(3174, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "42703: column p.IsDeleted does not exist")]
		[ActiveIssue(3174, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Microsoft.Data.Sqlite.SqliteException", ErrorMessage = "no such column: p.IsDeleted")]
		[ActiveIssue(3174, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Microsoft.Data.SqlClient.SqlException", ErrorMessage = "Invalid column name 'IsDeleted'.")]
		// No ErrorTypeName for the MySQL family: MySqlConnector.MySqlException on net8.0+, MySql.Data.MySqlClient.MySqlException on net462.
		[ActiveIssue(3174, Configuration = TestProvName.AllMySqlServer, ErrorMessage = "Can't reopen table: 'ShadowTable'")]
		[ActiveIssue(3174, Configuration = TestProvName.AllMariaDB, ErrorMessage = "Unknown column 'p.IsDeleted' in 'WHERE'")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3174")]
		public async ValueTask TempTableFromQueryOverShadowProperty([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBContext();

			var queryable = db.GetTable<ShadowTable>().OrderBy(p => p.Id).Skip(1).Take(2);
			var linqUsers = await queryable.ToListAsyncLinqToDB();
			using var tempUsers = await db.CreateTempTableAsync(queryable);
			var result = tempUsers.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3491")]
		public void UpdateSqlRowFromSubqueryWithServerFunction([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBContext();

			db
				.GetTable<PostgreTable>()
				.Where(x => x.Id == 1)
				.Set(
					d => Sql.Row(d.Title, d.SearchVector),
					t => (from x in db.GetTable<PostgreTable>()
						  where t.Id == x.Id
						  select Sql.Row(t.Title, EF.Functions.ToTsVector("test")))
						  .Single())
				.Update();
		}

		[ActiveIssue(4012, ErrorMessage = "Assert.That(p.Children, Is.Not.Null)")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4012")]
		public void LoadWithOnUnionOfRecursiveCtes([EFDataSources(TestProvName.AllMySql57)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBContext();

			var commentsHierarchyCteAns = db.GetCte<Parent>(commentHierarchy =>
			{
				return db.GetTable<Parent>()
				.Concat
				(
					from c in db.GetTable<Parent>()
					from c2 in commentHierarchy.InnerJoin(eh => c.Id == eh.ParentId)
					select c
				);
			});
			var commentsHierarchyCteDes = db.GetCte<Parent>(commentHierarchy =>
			{
				return db.GetTable<Parent>()
				.Concat
				(
					from c in db.GetTable<Parent>()
					from c2 in commentHierarchy.InnerJoin(eh => c.ParentId == eh.Id)
					select c
				);
			});

			var query = commentsHierarchyCteAns.Union(commentsHierarchyCteDes);

			var result = query.LoadWith(c => c.Children).ToList();

			Assert.That(result, Has.Count.EqualTo(2));

			var p = result.FirstOrDefault(r => r.Id == 1);
			Assert.That(p, Is.Not.Null);
			Assert.That(p.Children, Is.Not.Null);
			Assert.That(p.Children, Has.Count.EqualTo(1));
			var c = p.Children.FirstOrDefault(r => r.Id == 11);
			Assert.That(c, Is.Not.Null);
			Assert.That(c.GrandChildren, Has.Count.EqualTo(1));
			var gc = p.Children.FirstOrDefault(r => r.Id == 21);
			Assert.That(gc, Is.Not.Null);

			p = result.FirstOrDefault(r => r.Id == 2);
			Assert.That(p, Is.Not.Null);
			Assert.That(p.Children, Is.Not.Null);
			Assert.That(p.Children, Has.Count.EqualTo(1));
			c = p.Children.FirstOrDefault(r => r.Id == 12);
			Assert.That(c, Is.Not.Null);
			Assert.That(c.GrandChildren, Has.Count.EqualTo(1));
			gc = p.Children.FirstOrDefault(r => r.Id == 22);
			Assert.That(gc, Is.Not.Null);
		}

		// Previously annotated with a positional TestProvName.AllPostgreSQL, which binds the (string issue) ctor
		// rather than the Configuration property - so the gate applied to
		// every provider. The sweep shows it fails on PostgreSQL only, which is what the annotation always meant.
		[ActiveIssue(4333, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "23502: null value in column \"Id\" of relation \"Identities\" violates not-null constraint")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4333")]
		public void TempTableGeneratesIdentityColumnValues([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBContext();

			var data = new[]
			{
				new IdentityTable() { Name = "Bar" },
				new IdentityTable() { Name = "Baz" },
			};

			using var table = db.CreateTempTable(data);

			var result = table.OrderBy(e => e.Id).ToArray();

			Assert.That(result, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(1));
				Assert.That(result[0].Name, Is.EqualTo("Bar"));
				Assert.That(result[1].Id, Is.EqualTo(2));
				Assert.That(result[1].Name, Is.EqualTo("Baz"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4624")]
		public void GroupByNavigationWithNestedAggregatesAndCollections([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var item = new Issue4624Item
			{
				Name           = "Issue4624",
				Entries        =
				{
					new Issue4624Entry { EntriesCount = 3 },
					new Issue4624Entry { EntriesCount = 4 },
				},
				ItemTicketDates =
				{
					new Issue4624ItemTicketDate { EntryCount = 5 },
					new Issue4624ItemTicketDate { EntryCount = 6 },
				},
			};

			ctx.Issue4624Items.Add(item);
			ctx.SaveChanges();

			var query = ctx.Issue4624ItemTicketDates.ToLinqToDB()
				.Where(p => p.Id < 1000)
				.GroupBy(p => p.Item)
				.Select(p => new
				{
					AclItemId = p.Key.Id,
					AclItemName = p.Key.Name,
					TotalEntryCount = p.Key.Entries.Sum(ec => ec.EntriesCount),
					TotalEntryAllowed = p.Key.ItemTicketDates.Select(at => new
					{
						EntryCount = at.EntryCount
					}).ToList()
				});

			var result = query.ToList();

			var row = result.Single(r => r.AclItemId == item.Id);

			row.AclItemName.ShouldBe("Issue4624");
			row.TotalEntryCount.ShouldBe(7);
			row.TotalEntryAllowed.Select(x => x.EntryCount).OrderBy(x => x).ToArray().ShouldBe(new[] { 5, 6 });
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/66")]
		public void IncludedEntitiesWithNoTracking([EFDataSources] string provider, [Values] bool efFirst)
		{
			using var ctx = CreateContext(provider);

			var result = efFirst
				? ctx.Details.Include(d => d.Master).AsNoTracking().ToLinqToDB().ToArray()
				: ctx.Details.Include(d => d.Master).ToLinqToDB().AsNoTracking().ToArray();

			Assert.That(result, Has.Length.EqualTo(2));
			if (efFirst)
			{
				Assert.That(result[0].Master, Is.Not.EqualTo(result[1].Master));
			}
			else
			{
				Assert.That(result[0].Master, Is.EqualTo(result[1].Master));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/66")]
		public void IncludedEntitiesWithTracking([EFDataSources] string provider, [Values] bool efFirst)
		{
			using var ctx = CreateContext(provider);

			var result = efFirst
				? ctx.Details.Include(d => d.Master).AsTracking().ToLinqToDB().ToArray()
				: ctx.Details.Include(d => d.Master).ToLinqToDB().AsTracking().ToArray();

			Assert.That(result, Has.Length.EqualTo(2));
			Assert.That(result[0].Master, Is.EqualTo(result[1].Master));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4625")]
		public void UpdateDateTimeOffsetColumnsDefault([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var result = ctx.Types
				.ToLinqToDB()
				.Where(x => x.Id == 2)
				.Set(x => x.DateTimeOffset, TestData.DateTime)
				.Set(x => x.DateTimeOffsetN, TestData.DateTime)
				.Update();

			Assert.That(result, Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4625")]
		public void UpdateDateTimeOffsetColumnsWithConverter([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var result = ctx.Types
				.ToLinqToDB()
				.Where(x => x.Id == 2)
				.Set(x => x.DateTimeOffsetWithConverter, TestData.DateTime)
				.Set(x => x.DateTimeOffsetNWithConverter, TestData.DateTime)
				.Update();

			Assert.That(result, Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4626")]
		public void AnyValueAggregateInNestedGroupedSubquery([EFDataSources(TestProvName.AllSQLite, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL15Minus)] string provider)
		{
			using var ctx = CreateContext(provider);

			_ = (from c in ctx.Parents
				 select new
				 {
					 Key = c.Id,
					 Subquery = (
					 from p in c.Children
					 group p by p.ParentId into g
					 select new
					 {
						 Tag = g.Key,
						 Sum = g.Sum(p => p.Id),
						 Des = g.AnyValue(p => p.Name)
					 }).ToArray()
				 })
					  .ToLinqToDB()
					  .ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4626")]
		public void StringAggregateInNestedGroupedSubquery([EFDataSources(TestProvName.AllSQLite, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllSqlServer2016Minus)] string provider)
		{
			using var ctx = CreateContext(provider);

			_ = (from c in ctx.Parents
				 select new
				 {
					 Key = c.Id,
					 Subquery = (
					 from p in c.Children
					 group p by p.ParentId into g
					 select new
					 {
						 Tag = g.Key,
						 Sum = g.Sum(p => p.Id),
						 Des = g.StringAggregate(", ", p => p.Name).ToValue()
					 }).ToArray()
				 })
					  .ToLinqToDB()
					  .ToArray();
		}

		[ActiveIssue(4627, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "Association key 'Issue4627ContainerId' not found for type")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4627")]
		public void AssociationKeyThroughParentOfChildCollection([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			_ = ctx.Containers
				.Select(c => new
				{
					ChildItems = c.ChildItems.Select(ch => new
					{
						ContainerId = ch.Parent.ContainerId,
					}),
				})
				.ToLinqToDB()
				.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/129")]
		public void ValueGeneratedOnAddComputedColumnIsNotIdentity([EFIncludeDataSources(TestProvName.AllSqlServer)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBContext();

			var keyColumn = db.MappingSchema.GetEntityDescriptor(typeof(Issue129Table)).Columns.Single(c => c.ColumnName == nameof(Issue129Table.Key));

			Assert.That(keyColumn.IsIdentity, Is.False);

			using var t = db.CreateTempTable<Issue129Table>();
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/155")]
		public void ExpressionMethodColumnWithArrayAggregateOverLinkedIds([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBConnection();

			var fm = new FluentMappingBuilder();
			fm.Entity<Issue155Table>()
				.Property(e => e.LinkedFrom)
				.HasAttribute(new ExpressionMethodAttribute((IDataContext db, Issue155Table e) => db.GetTable<Issue155Table>().Where(r => Sql.Ext.PostgreSQL().ValueIsEqualToAny(e.Id, r.Linked)).ArrayAggregate(r => r.Id, Sql.AggregateModifier.Distinct).ToValue()) { IsColumn = true });
			db.AddMappingSchema(fm.Build().MappingSchema);

			var result = db.GetTable<Issue155Table>().Where(e => e.Id == 1).Single();
			Assert.That(result.Linked, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.Linked[0], Is.EqualTo(2));
				Assert.That(result.LinkedFrom, Has.Length.EqualTo(2));
				Assert.That(result.LinkedFrom, Does.Contain(2));
				Assert.That(result.LinkedFrom, Does.Contain(3));
			}
		}

#if !NETFRAMEWORK // Npgsql for EF Core 3.1 does not translate string.Join
		// PostgreSQL only: it is the provider with array columns, and EF Core translates string.Join over them to array_to_string.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6345")]
		public void StringJoinOverArrayColumn([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db  = ctx.CreateLinqToDBConnection();

			var ids = db
				.GetTable<Issue155Table>()
				.Where(e => string.Join(",", e.Linked) == "1,3")
				.Select(e => e.Id)
				.ToArray();

			ids.ShouldBe([2]);
		}
#endif

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6345")]
		public void MappedDbFunctionWithConstantInTranslation([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var name = "Name1_2";

			var byColumn = ctx.Issue73Entities
				.Where(e => IssueContextBase.ReplaceOneWithNine(e.Name) == "Name9_3")
				.OrderBy(e => e.Id)
				.Select(e => e.Id);

			var byClientValue = ctx.Issue73Entities
				.Where(e => IssueContextBase.ReplaceOneWithNine(name) == "Name9_2")
				.OrderBy(e => e.Id)
				.Select(e => e.Id);

			byColumn
				.ToLinqToDB()
				.ToArray()
				.ShouldBe([3]);

			// the function has no client implementation, so the call must stay on the server
			byClientValue
				.ToLinqToDB()
				.ToArray()
				.ShouldBe([2, 3]);

			byColumn
				.ToArray()
				.ShouldBe([3], "EF Core result");

			byClientValue
				.ToArray()
				.ShouldBe([2, 3], "EF Core result");
		}

		[ActiveIssue(4628, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "Inheritance Discriminator is not defined for the")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4628")]
		public async ValueTask IncludeOfCollectionWithInheritedItems([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var res = await ctx.Issue4628Others
				.Include(o => o.Values)
				.ToArrayAsyncLinqToDB();

			Assert.That(res, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Values, Has.Count.EqualTo(1));
			}

			var value = res[0].Values.Single();
			Assert.That(value, Is.TypeOf<Issue4628Inherited>());
			var typedValue = (Issue4628Inherited)value;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(typedValue.Id, Is.EqualTo(11));
				Assert.That(typedValue.OtherId, Is.EqualTo(1));
				Assert.That(typedValue.SomeValue, Is.EqualTo("Value 11"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4629")]
		public void OrderByKeptWithNestedFilterAndWindowCount([EFDataSources(TestProvName.AllMySql57)] string provider)
		{
			using var ctx = CreateContext(provider);

			var posts = ctx.Issue4629Posts.AsQueryable()
				.OrderBy(p => p.Tags.Sum(t => t.Weight))
				.Where(p => p.Tags.Where(t => t.Weight > 1) // this line remove ORDER BY
					.Sum(t => t.Weight) > 5)
				.Take(10)
				.Select(id => new
				{
					Count = Sql.Ext.Count().Over().ToValue(),
					Id = id,
				})
				.ToLinqToDB().ToArray().OrderBy(r => r.Id.Id).ToArray();

			Assert.That(posts, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(posts[0].Id.Id, Is.EqualTo(1));
				Assert.That(posts[0].Count, Is.EqualTo(2));
				Assert.That(posts[1].Id.Id, Is.EqualTo(2));
				Assert.That(posts[1].Count, Is.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/201")]
		public void FirstOrDefaultOfChildrenInPredicate([EFDataSources(TestProvName.AllMySql57)] string provider)
		{
			using var ctx = CreateContext(provider);

			var res = ctx.Parents
				.Where(x => x.Children.Select(y => y.IsActive).FirstOrDefault() == false)
				.ToLinqToDB()
				.Count();

			Assert.That(res, Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/201")]
		public void NotAnyOfChildrenInPredicate([EFDataSources(TestProvName.AllMySql57)] string provider)
		{
			using var ctx = CreateContext(provider);

			var res = ctx.Parents
				.Where(x => !x.Children.Any(y => y.IsActive))
				.ToLinqToDB()
				.Count();

			Assert.That(res, Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4630")]
		public void RowNumberOverSubqueryThenFilter([EFDataSources(TestProvName.AllMySql57)] string provider)
		{
			using var ctx = CreateContext(provider);

			var id = 2;

			var res = ctx.Parents
					.Select(x => new { Index = Sql.Ext.RowNumber().Over().OrderBy(x.Id).ToValue(), Id = x.Id })
					.ToLinqToDB()
					.Where(pb => pb.Id == id)
					.Select(pb => pb.Index)
					.FirstOrDefault();

			Assert.That(res, Is.EqualTo(2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4638")]
		public void GroupByWithOrderedNestedProjection([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var query = ctx.Issue4624Items
				.GroupBy(p => p.AclNameId)
				.Select(p => new
				{
					Id = p.Key,
					Items = p.Select(tx => new
					{
						tx.CfAllowValue,
						tx.DateFrom
					}).OrderBy(tx => tx.DateFrom).ToList()
				});

			var result = query.ToLinqToDB().FirstOrDefault();
		}

		[Test(Description = "https://github.com/linq2db/linq2db.EntityFrameworkCore/issues/340")]
		public void ProjectionFilteredByNullableBoolColumn([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var query = ctx.Issue340Entities.Where(x => x.IsActive == true)
				.Select(x => new
				{
					Id = x.Id
				});

			_ = query.ToLinqToDB().ToList();
		}

		[ActiveIssue(4640, ErrorMessage = "Assert.That(record.Items[1].Name, Is.EqualTo(\"record 3\"))")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4640")]
		public void MergeOfJsonCollectionColumn([EFDataSources(TestProvName.AllMySql, TestProvName.AllSQLite, TestProvName.AllPostgreSQL14Minus)] string provider)
		{
			using var ctx = CreateContext(provider);

			var items = new Issue4640Table[]
			{
				new Issue4640Table()
				{
					Id = 1,
					Items =
					[
						new Issue4640Items() { Name = "record 1", Offset = -1 },
						new Issue4640Items() { Name = "record 2", Offset = 20 },
					]
				}
			};

			ctx.Issue4640.ToLinqToDB()
				.Merge()
				.Using(items)
				.On((t, s) => s.Id == t.Id)
				.InsertWhenNotMatched(s => new Issue4640Table()
				{
					Id = s.Id,
					Items = s.Items
				})
				.UpdateWhenMatched((t, s) => new Issue4640Table()
				{
					Items = s.Items,
				}).Merge();

			var record = ctx.Issue4640.ToLinqToDB().Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.Id, Is.EqualTo(1));
				Assert.That(record.Items, Is.Not.Null);
			}

			Assert.That(record.Items, Has.Count.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.Items[0].Name, Is.EqualTo("record 1"));
				Assert.That(record.Items[0].Offset, Is.EqualTo(-1));
				Assert.That(record.Items[1].Name, Is.EqualTo("record 2"));
				Assert.That(record.Items[1].Offset, Is.EqualTo(20));
			}

			items[0].Items![1] = new Issue4640Items() { Name = "record 3", Offset = 4 };

			ctx.Issue4640.ToLinqToDB()
				.Merge()
				.Using(items)
				.On((t, s) => s.Id == t.Id)
				.InsertWhenNotMatched(s => new Issue4640Table()
				{
					Id = s.Id,
					Items = s.Items
				})
				.UpdateWhenMatched((t, s) => new Issue4640Table()
				{
					Items = s.Items,
				}).Merge();

			record = ctx.Issue4640.ToLinqToDB().Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.Id, Is.EqualTo(1));
				Assert.That(record.Items, Is.Not.Null);
			}

			Assert.That(record.Items, Has.Count.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(record.Items[0].Name, Is.EqualTo("record 1"));
				Assert.That(record.Items[0].Offset, Is.EqualTo(-1));
				Assert.That(record.Items[1].Name, Is.EqualTo("record 3"));
				Assert.That(record.Items[1].Offset, Is.EqualTo(4));
			}
		}

		[ActiveIssue(4641, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "23505: duplicate key value violates unique constraint \"PK_Issue4641Table\"")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4641")]
		public void BulkCopyOfEntitiesWithIdentityKey([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var ctx = CreateContext(provider);

			var items = new Issue4641Table[] { new Issue4641Table(),new Issue4641Table() };

			ctx.BulkCopy(items);

			var result = ((LinqToDB.EntityFrameworkCore.Tests.PostgreSQL.Models.IssueModel.IssueContext)ctx).Issue4641Table.OrderBy(r => r.Id).ToArray();

			Assert.That(result, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(1));
				Assert.That(result[1].Id, Is.EqualTo(2));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4642")]
		public async Task MergeWithOutputOnTargetKeyOverJoinedSource([EFDataSources(TestProvName.AllMySql, TestProvName.AllSQLite, TestProvName.AllPostgreSQL16Minus)] string provider)
		{
			using var ctx = CreateContext(provider);

			var id = 1;
			var systemId = "system";
			var ids = new List<int>() { id };

			var resultEnum = ctx.Issue4642Table1
				.Where(x => ids.Contains(x.Id))
				.Join(ctx.Issue4642Table2.Where(x => x.SystemId == systemId), x => x.Id, x => x.Id, (x, y) => y)
				.ToLinqToDB()
				.MergeInto(ctx.Issue4642Table2)
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.MergeWithOutputAsync((s, x, y) => new { action = s, y.Id });

			await foreach (var item in resultEnum)
			{
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4643")]
		public void InsertAndReadArrayOfEnums([EFIncludeDataSources(TestProvName.AllPostgreSQL14Minus)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBConnection();

			var item = new Issue4643Table()
			{
				Value = [DayOfWeek.Friday, DayOfWeek.Saturday]
			};
			db.Insert(item);

			var result = ctx.Set<Issue4643Table>().ToLinqToDB().Single();

			Assert.That(result.Value, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result.Value[0], Is.EqualTo(DayOfWeek.Friday));
				Assert.That(result.Value[1], Is.EqualTo(DayOfWeek.Saturday));
			}
		}

		// EF Core 3.1 fails earlier, on the model rather than the query, so the expected failure differs by TFM
		// rather than by provider - which the attribute targets. Hence the guard.
#if NETFRAMEWORK
		[ActiveIssue(4644, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "Inheritance Discriminator is not defined for the")]
#else
		[ActiveIssue(4644, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "42703: column t1.CreateDate does not exist")]
		[ActiveIssue(4644, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Microsoft.Data.Sqlite.SqliteException", ErrorMessage = "no such column: t1.CreateDate")]
		[ActiveIssue(4644, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Microsoft.Data.SqlClient.SqlException", ErrorMessage = "Invalid column name 'CreateDate'.")]
		[ActiveIssue(4644, Configuration = TestProvName.AllMySqlServer, ErrorMessage = "Unknown column 't1.CreateDate' in 'field list'")]
		[ActiveIssue(4644, Configuration = TestProvName.AllMariaDB, ErrorMessage = "Unknown column 't1.CreateDate' in 'SELECT'")]
#endif
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4644")]
		public void SelectDerivedEntityOmitsUnneededInheritedColumns([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.Issue4644Priced.ToLinqToDB().ToList();
		}

		[ActiveIssue(4649, ErrorMessage = "Assert.That(readByLinqToDB[0].Name, Is.EqualTo(\"new name\"))")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4649")]
		public void SetUpdateOfEntityReadBackThroughEf([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBConnection();

			var record = new Issue4649Table()
			{
				Id = -1,
				Name = "initial name"
			};

			var id = db.InsertWithInt32Identity(record);

			var inserted = ctx.Issue4649.Where(p => p.Id == id).Single();

			Assert.That(inserted.Name, Is.EqualTo("initial name"));

			var cnt = ctx.Issue4649.Where(d => d.Id == id).ToLinqToDB().Set(d => d.Name, "new name").Update();

			Assert.That(cnt, Is.EqualTo(1));

			var readByLinqToDB = ctx.Issue4649.Where(d => d.Id == id).ToLinqToDB().ToArray();

			Assert.That(readByLinqToDB, Has.Length.EqualTo(1));

			Assert.That(readByLinqToDB[0].Name, Is.EqualTo("new name"));

			var updated = ctx.Issue4649.Where(p => p.Id == id).Single();

			Assert.That(updated.Name, Is.EqualTo("new name"));
		}

		[ActiveIssue(4653, Configuration = TestProvName.AllMySql, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "The transaction associated with this command is not the connection's active transaction")]
		[ActiveIssue(4653, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "ExecuteReader requires the command to have a transaction")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4653")]
		public void QueryCreatedBeforeTransactionStarted([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var query = ctx.Masters.ToLinqToDB();

			using var tr = ctx.Database.BeginTransaction();

			query.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4662")]
		public void EnumColumnWithStringConversion([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.Issue4662.Add(new Issue4662Table()
			{
				Value = DayOfWeek.Wednesday
			});
			ctx.SaveChanges();
			ctx.Issue4662.ToLinqToDBTable().ToArray();
		}

#if NET8_0_OR_GREATER
		[ActiveIssue(4663, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "42601: syntax error at or near \")\"")]
		[ActiveIssue(4663, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Microsoft.Data.Sqlite.SqliteException", ErrorMessage = "near \")\": syntax error")]
		[ActiveIssue(4663, Configuration = TestProvName.AllMySqlServer, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "right syntax to use near ')")]
		[ActiveIssue(4663, Configuration = TestProvName.AllMariaDB, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "right syntax to use near ')")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4663")]
		public void BulkCopyOfEntityWithComplexProperty([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.BulkCopy(
				[new Issue4663Entity()
				{
					Id = 1,
					Value = new Issue4663Entity.MyComplexType("SomeValue")
				}]
			);
		}
#endif

		[ActiveIssue(4666, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Member 'System.String Type1EntityProp' not found in type")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4666")]
		public void MergeIntoTphTableFromTempTable([EFDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL14Minus, TestProvName.AllMySql)] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBConnection();

			using var tempTable = db.CreateTempTable(
			[
				new Issue4666Type1Entity() { Id = 1, Description = "Test1", Type1EntityProp = "Prop1" },
				new Issue4666Type1Entity() { Id = 2, Description = "Test2", Type1EntityProp = "Prop2" }
			], tableName: "TphMergeTemp");

			var destinationTable = db.GetTable<Issue4666Type1Entity>();

			destinationTable
				.Merge()
				.Using(tempTable)
				.On((target, source) => target.Id == source.Id)
				.InsertWhenNotMatched()
				.UpdateWhenMatched()
				.DeleteWhenNotMatchedBySourceAnd(i => i.Type == Issue4666EntityType.Type1)
				.Merge();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4667")]
		public void MergeOfPostgreSqlJsonColumns([EFIncludeDataSources(TestProvName.AllPostgreSQL15Plus)] string provider)
		{
			using var ctx = CreateContext(provider);

			var entities = new Issue4667Table[]
			{
				new Issue4667Table() { Id = 1, Payload = /*lang=json,strict*/ "{\"test\" : 1}", Headers = { { "property", "value" } } }
			};

			ctx.Set<Issue4667Table>()
				.ToLinqToDBTable()
				.Merge()
				.Using(entities)
				.OnTargetKey()
				.InsertWhenNotMatched()
				.Merge();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4668")]
		public void SelectDerivedClassDetachedFromEfHierarchy([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.Issue4668.ToLinqToDB().ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4669")]
		public async Task EfQueryAfterLinqToDbQuery([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var query = ctx.Children
				.Where(x => x.Name!.Contains("Test"))
				.OrderBy(x => x.Name);

			await query.ToListAsyncLinqToDB();

			await ctx.Children
				.Where(p => p.Name!.StartsWith("Test"))
				.ToListAsyncEF();
		}

		[ActiveIssue(4671, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "23502: null value in column \"Id\" of relation \"Issue4671Entity1\" violates not-null constraint")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4671")]
		public void IdentityColumnOfRegisteredEntityInLocalAndTempTable([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBConnection();

			var ed = db.MappingSchema.GetEntityDescriptor(typeof(Issue4671Entity1));
			var column = ed.Columns.Single(c => c.ColumnName == nameof(Issue4671Entity1.Id));

			Assert.That(column.IsIdentity);

			using var t1 = db.CreateLocalTable<Issue4671Entity1>();
			using var t2 = db.CreateTempTable<Issue4671Entity1>($"{nameof(Issue4671Entity1)}TMP");

			t1.Insert(() => new Issue4671Entity1() { Value = 1 });
			t2.Insert(() => new Issue4671Entity1() { Value = 2 });

			var res1 = t1.Single();
			var res2 = t2.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res1.Id, Is.EqualTo(1));
				Assert.That(res2.Id, Is.EqualTo(1));
			}
		}

		[ActiveIssue(4671, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Sequence contains no matching")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4671")]
		public void IdentityColumnOfEntityNotInModelInLocalAndTempTable([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);
			using var db = ctx.CreateLinqToDBConnection();

			var ed = db.MappingSchema.GetEntityDescriptor(typeof(Issue4671Entity2));
			var column = ed.Columns.Single(c => c.ColumnName == nameof(Issue4671Entity2.Id));

			Assert.That(column.IsIdentity);

			using var t1 = db.CreateLocalTable<Issue4671Entity2>();
			using var t2 = db.CreateTempTable<Issue4671Entity2>($"{nameof(Issue4671Entity2)}TMP");

			t1.Insert(() => new Issue4671Entity2() { Value = 1 });
			t2.Insert(() => new Issue4671Entity2() { Value = 2 });

			var res1 = t1.Single();
			var res2 = t2.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res1.Id, Is.EqualTo(1));
				Assert.That(res2.Id, Is.EqualTo(1));
			}
		}

		[Test]
		public async Task EnumColumnsToListAsyncLinqToDB([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.IssueEnum.AddRange(new IssueEnumTable[]
				{
					new IssueEnumTable
					{
						Value = StatusEnum.Completed
					},
					new IssueEnumTable
					{
						Value = StatusEnum.Pending
					},
					new IssueEnumTable
					{
						Value = StatusEnum.Rejected
					},
					new IssueEnumTable
					{
						Value = StatusEnum.Reviewed
					},
					new IssueEnumTable
					{
						Value = StatusEnum.Verified
					},
				});
			ctx.SaveChanges();
			await ctx.IssueEnum.ToListAsyncLinqToDB();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4816")]
		public void StringAggregateOfVarCharAndNVarChar([EFIncludeDataSources(TestProvName.AllSqlServer2017Plus)] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.GetTable<Issue4816Table>()
				.GroupBy(r => r.Id)
				.Select(g => new
				{
					g.Key,
					VarChar = Sql.StringAggregate(g.Select(g => g.ValueVarChar), ",").ToValue(),
					NVarChar = Sql.StringAggregate(g.Select(g => g.ValueNVarChar), ",").ToValue(),
				})
				.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4783")]
		public async ValueTask EnumStorageVariantsBulkCopyRoundTrip([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var entities = new List<Issue4783Record>
			{
				new(0, "EF", Issue4783Status.Open, Issue4783Status.Open, Issue4783Status.Open, Issue4783Status.Open, Issue4783Status.Open, Issue4783Status.Open),
				new(0, "EF", Issue4783Status.Closed, Issue4783Status.Closed, Issue4783Status.Closed, Issue4783Status.Closed, Issue4783Status.Closed, Issue4783Status.Closed),
				new(0, "EF", Issue4783Status.Closed, Issue4783Status.Closed, Issue4783Status.Closed, null, null, null)
			};

			ctx.Issue4783Records.AddRange(entities);
			await ctx.SaveChangesAsync();

			await ctx.BulkCopyAsync(entities.Select(x => x with { Source = "linq2db" }));

			using var db = ctx.CreateLinqToDBConnection();
			var results = await db.GetTable<Issue4783RecordRaw>().OrderBy(r => r.Id).ToArrayAsync();

			using (Assert.EnterMultipleScope())
			{
				for (var i = 0; i < results.Length; i++)
				{
					Assert.That(results[i].StatusRaw,               Is.EqualTo((int)entities[i % entities.Count].StatusRaw),                      $"{results[i].Source}:({results[i].Id})");
					Assert.That(results[i].StatusString,            Is.EqualTo(entities[i % entities.Count].StatusString.ToString()),             $"{results[i].Source}:({results[i].Id})");
					Assert.That(results[i].StatusConverter,         Is.EqualTo(entities[i % entities.Count].StatusConverter.ToString()),          $"{results[i].Source}:({results[i].Id})");
					Assert.That(results[i].NullableStatusRaw,       Is.EqualTo((int?)entities[i % entities.Count].NullableStatusRaw),             $"{results[i].Source}:({results[i].Id})");
					Assert.That(results[i].NullableStatusString,    Is.EqualTo(entities[i % entities.Count].NullableStatusString?.ToString()),    $"{results[i].Source}:({results[i].Id})");
					Assert.That(results[i].NullableStatusConverter, Is.EqualTo(entities[i % entities.Count].NullableStatusConverter?.ToString()), $"{results[i].Source}:({results[i].Id})");
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5177")]
		public void NullableConvertedStructComparedToNull([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.Add(new Issue5177Table() { Id = 1 });
			ctx.SaveChanges();

			var record = ctx.GetTable<Issue5177Table>().Where(r => r.Value == null).SingleOrDefault();

			Assert.That(record, Is.Not.Null);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5225")]
		public void AttachToExistingTransaction([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.Database.BeginTransaction();

			using var db = ctx.CreateLinqToDBConnection();
		}

		public enum ImplicitLeakPath
		{
			ToLinqToDB,
			GetTable,
			ToLinqToDBTable
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5364")]
		[NoBaselines("connection-leak stress: 300 identical commands")]
		public void TestImplicitConnectionManagement([EFDataSources] string provider, [Values] ImplicitLeakPath path)
		{
			// Reproduces #5364 for every implicit ToLinqToDB() entry point that creates a linq2db
			// DataConnection and abandons it (never disposed): the connection stays checked out of the
			// pool. Contexts are held alive so GC/finalization can't mask the leak; past Max Pool Size
			// (default 100) the next command throws. After the fix each path sets CloseAfterUse, so the
			// connection is released per command.
			// Baseline capture is disabled: the loop emits 300 identical statements with no diagnostic value.

			var contexts = new List<IssueContextBase>();

			try
			{
				for (var i = 0; i < 300; i++)
				{
					var ctx = CreateContext(provider);
					contexts.Add(ctx);

					switch (path)
					{
						case ImplicitLeakPath.ToLinqToDB     : _ = ctx.Masters.ToLinqToDB().ToList();      break;
						case ImplicitLeakPath.GetTable       : _ = ctx.GetTable<Master>().ToList();        break;
						case ImplicitLeakPath.ToLinqToDBTable: _ = ctx.Masters.ToLinqToDBTable().ToList(); break;
					}
				}
			}
			finally
			{
				foreach (var ctx in contexts)
					ctx.Dispose();
			}
		}

		// PostgreSQL identity-column temp tables are a separate known limitation (#4333), same as TempTableGeneratesIdentityColumnValues above.
		[ActiveIssue(4333, Details = "PostgreSQL identity-column temp tables", Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "23502: null value in column \"Id\" of relation \"Identities\" violates not-null constraint")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5364")]
		public void TempTableSurvivesAcrossCommands([EFDataSources] string provider)
		{
			// #5364 fix-scope guard: the explicit CreateLinqToDBContext() must keep its connection
			// open across commands (SQL temp tables are connection-scoped), even after the implicit
			// ToLinqToDB() path is changed to release the connection per query.
			using var ctx = CreateContext(provider);
			using var db  = ctx.CreateLinqToDBContext();

			var data = new[]
			{
				new IdentityTable() { Name = "Bar" },
				new IdentityTable() { Name = "Baz" },
			};

			using var table = db.CreateTempTable(data);          // command 1: create + populate

			table.Count().ShouldBe(2);                           // command 2: separate query on the same connection

			table.OrderBy(e => e.Id).Select(e => e.Name).ToArray()
				.ShouldBe(new[] { "Bar", "Baz" });               // command 3
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5355")]
		public void ContainsViaIEnumerableInGenericMethod([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			IEnumerable<string> licenseFilter = new[] { "12345" };

			var result = ctx.Issue5355Customers
				.ToLinqToDBTable()
				.FilterByLicense(licenseFilter)
				.OrderBy(x => x.Id)
				.ToList();

			result.Count.ShouldBe(2);
			result[0].Id.ShouldBe(1);
			result[1].Id.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5355")]
		public void ContainsViaArrayInGenericMethod([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			string[] licenseFilter = ["12345"];

			var result = ctx.Issue5355Customers
				.ToLinqToDBTable()
				.FilterByLicense(licenseFilter)
				.OrderBy(x => x.Id)
				.ToList();

			result.Count.ShouldBe(2);
			result[0].Id.ShouldBe(1);
			result[1].Id.ShouldBe(2);
		}

		public enum QueryableShape
		{
			Direct,
			SelectProjection,
			WhereThenSelectProjection,
			SelectProjectionThenWhere,
			SelectProjectionDistinct,
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5547")]
		public void ContainsThroughQueryableShapes(
			[EFDataSources] string provider,
			[Values] QueryableShape shape)
		{
			using var ctx = CreateContext(provider);

			string[] licenseFilter = ["12345"];

			IQueryable<Issue5355Customer> source = shape switch
			{
				QueryableShape.Direct                    => ctx.Issue5355Customers,
				QueryableShape.SelectProjection          => ctx.Issue5547CustomerShares.Select(s => s.Customer),
				QueryableShape.WhereThenSelectProjection => ctx.Issue5547CustomerShares.Where(s => s.Id > 0).Select(s => s.Customer),
				QueryableShape.SelectProjectionThenWhere => ctx.Issue5547CustomerShares.Select(s => s.Customer).Where(c => c.Id > 0),
				QueryableShape.SelectProjectionDistinct  => ctx.Issue5547CustomerShares.Select(s => s.Customer).Distinct(),
				_                                                 => throw new InvalidOperationException($"Unknown shape: {shape}"),
			};

			var result = source
				.FilterByLicense(licenseFilter)
				.OrderBy(c => c.Id)
				.Select(c => c.Id)
				.ToLinqToDB()
				.ToList();

			result.ShouldBe(new[] { 1, 2 });
		}

#if !NETFRAMEWORK
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5585")]
		public void ManyToManyDirectAny([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var query = ctx.Issue5585CustomerShares
				.Where(s => s.Users.Any(u => u.Email == "user@mail.com"))
				.OrderBy(s => s.Id)
				.Select(s => s.Id);

			query.ToList().ShouldBe(new[] { 1, 2 });
			query.ToLinqToDB().ToList().ShouldBe(new[] { 1, 2 });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5585")]
		public void ManyToManyNestedAny([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			var query = ctx.Issue5585Customers
				.Where(c => c.CustomerShares.Any(s => s.Users.Any(u => u.Email == "user@mail.com")))
				.OrderBy(c => c.Id)
				.Select(c => c.Id);

			query.ToList().ShouldBe(new[] { 1 });
			query.ToLinqToDB().ToList().ShouldBe(new[] { 1 });
		}
#endif

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5388")]
		public void ConstantAndValueConversion([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.AddRange([
				new Issue5388Task() { IsArchived = false },
				new Issue5388Task() { IsArchived = true }
			]);

			ctx.SaveChanges();

			using var db = ctx.CreateLinqToDBContext();

			var result = db.GetTable<Issue5388Task>()
				.Where(t => t.IsArchived == false)
				.ToList();

			result.Count.ShouldBe(1);
		}

		static readonly DateTime StoredDate = new(2020, 1, 1, 10, 0, 0, DateTimeKind.Utc);

		static void SeedConvertedDateData(IssueContextBase ctx)
		{
			ctx.Issue5975TableTwos.ToLinqToDBTable().Delete();
			ctx.Issue5975TableOnes.ToLinqToDBTable().Delete();

			var one = new Issue5975TableOne { Id = 1, Name = "ONE", FromDate = StoredDate, ToDate = StoredDate.AddDays(2) };

			ctx.AddRange(
				one,
				new Issue5975TableOne { Id = 2, Name = "EMPTY" },
				new Issue5975TableTwo { Id = 1, Code = "TWO", ToDate = StoredDate.AddDays(3), TableOne = one });

			ctx.SaveChanges();
			ResetChangeTracker(ctx);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5975")]
		public void InsertServerSideDateIntoConvertedColumn([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);
			SeedConvertedDateData(ctx);

			ctx.Issue5975TableOnes.ToLinqToDBTable().Insert(() => new Issue5975TableOne
			{
				Id       = 3,
				FromDate = DateTime.UtcNow,
				Name     = "test",
			});

			var row = ctx.Issue5975TableOnes.AsNoTracking().Where(r => r.Id == 3).ToArray().Single();

			row.Name.ShouldBe("test");
			row.FromDate.ShouldNotBeNull();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5975")]
		public void UpdateServerSideDateInConvertedColumn([EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider);
			SeedConvertedDateData(ctx);

			var test = new DateTime(2026, 6, 6, 1, 1, 1, DateTimeKind.Utc);

			ctx.Issue5975TableOnes
				.ToLinqToDB()
				.Update(x => new Issue5975TableOne
				{
					FromDate = x.FromDate.HasValue ? test : DateTime.UtcNow
				});

			var rows = ctx.Issue5975TableOnes.AsNoTracking().OrderBy(r => r.Id).ToArray();

			rows[0].FromDate.ShouldBe(test);
			rows[1].FromDate.ShouldNotBeNull();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5976")]
		public void ConcatOfConvertedDates(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConvertedDateData(ctx);

			var query1 =
				from t2 in ctx.Issue5975TableTwos
				join t1 in ctx.Issue5975TableOnes on t2.TableOneId equals t1.Id into t1j
				from t1 in t1j.DefaultIfEmpty()
				select new
				{
					t2.Code,
					FromDate = t1!.FromDate,
					ToDate   = t1.ToDate,
				};

			var query2 =
				from t2 in ctx.Issue5975TableTwos
				select new
				{
					t2.Code,
					FromDate = t2.FromDate,
					ToDate   = t2.ToDate,
				};

			var results = query1.Concat(query2).ToLinqToDB().ToList();

			results.Select(r => r.ToDate).OrderBy(d => d).ShouldBe([StoredDate.AddDays(2), StoredDate.AddDays(3)]);
			results.Select(r => r.FromDate).OrderBy(d => d).ShouldBe([null, StoredDate]);
		}

		[ActiveIssue(5981)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5981")]
		public void ReadConvertedDateWithNodaTime([EFIncludeDataSources(TestProvName.AllPostgreSQL)] string provider)
		{
			using var ctx = CreateContext(provider);
			SeedConvertedDateData(ctx);

			var rows = ctx.Issue5975TableOnes.ToLinqToDB().OrderBy(r => r.Id).ToList();

			rows[0].FromDate.ShouldBe(StoredDate);
			rows[1].FromDate.ShouldBeNull();
		}

		static void SeedConverterComparisonData(IssueContextBase ctx)
		{
			ctx.Issue6181TableTwos.ToLinqToDBTable().Delete();
			ctx.Issue6181TableOnes.ToLinqToDBTable().Delete();

			var one = new Issue6181TableOne { Id = 1, Name = "ONE", CreatedOn = StoredDate, ChainedOn = StoredDate, FromDate = StoredDate, ToDate = StoredDate.AddDays(2) };

			ctx.AddRange(
				one,
				new Issue6181TableTwo { Id = 1, Code = "TWO", FromDate = StoredDate.AddDays(1),  ToDate = StoredDate.AddDays(3),  OtherDate = StoredDate, ChainedDate = StoredDate.AddDays(1), TableOne = one },
				new Issue6181TableTwo { Id = 2, Code = "OLD", FromDate = StoredDate.AddDays(-1), ToDate = StoredDate.AddDays(-2), TableOne = one });

			ctx.SaveChanges();
			ResetChangeTracker(ctx);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void CompareGroupedDateWithNullableDate(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			var query =
				from t2 in ctx.Issue6181TableTwos
				join t1 in (
					from tt1 in ctx.Issue6181TableOnes
					group tt1 by tt1.Id into g
					select new
					{
						Id           = g.Key,
						MinCreatedOn = g.Min(x => x.CreatedOn),
						ToDate       = g.Max(x => x.ToDate),
					}
				) on t2.TableOneId equals t1.Id into t1j
				from t1 in t1j.DefaultIfEmpty()
				where t2.FromDate >= t1.MinCreatedOn
				select new
				{
					t2.Code,
					FromDate = (DateTime?)t1.MinCreatedOn,
					t1.ToDate,
				};

			var result = query
				.ToLinqToDB()
				.ToList()
				.ShouldHaveSingleItem();

			result.Code.ShouldBe("TWO");
			result.FromDate.ShouldBe(StoredDate);
			result.ToDate.ShouldBe(StoredDate.AddDays(2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void WindowFunctionOrderedByDateComparison(
			[EFDataSources(TestProvName.AllMySql57)] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			var since = StoredDate.AddDays(-1);

			var query =
				from t2 in ctx.Issue6181TableTwos
				join t1 in ctx.Issue6181TableOnes on t2.TableOneId equals t1.Id into t1j
				from t1 in t1j.DefaultIfEmpty()
				where t1.Name == "ONE" && t1.CreatedOn >= since
				select new
				{
					t2.TableOneId,
					t2.Code,
					t1.CreatedOn,
					CalculatedBoolProperty = t1.CreatedOn <= t2.ToDate ? false : true,
				};

			query = query.ToLinqToDB();

			var query2 =
				from q in query
				join t1 in ctx.Issue6181TableOnes on q.TableOneId equals t1.Id into t1j
				from t1 in t1j.DefaultIfEmpty()
				where q.CreatedOn >= t1.CreatedOn
				select new
				{
					q.TableOneId,
					q.Code,
					RowNumValidity = Sql.Ext.RowNumber()
						.Over()
						.PartitionBy(q.Code)
						.OrderBy(t1.Name)
						.ThenBy(q.CalculatedBoolProperty)
						.ThenByDesc(t1.FromDate)
						.ToValue(),
				};

			query2 = query2.ToLinqToDB();

			var finalQuery =
				from q in query2
				where q.RowNumValidity == 1
				group q by new { q.TableOneId, q.Code } into g
				select new
				{
					g.Key.Code,
					Count = g.Count(),
				};

			var results = finalQuery
				.ToLinqToDB()
				.ToList()
				.OrderBy(r => r.Code)
				.ToList();

			results
				.Select(r => r.Code)
				.ShouldBe(["OLD", "TWO"]);

			results
				.Select(r => r.Count)
				.ShouldBe([1, 1]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatingToAnotherConversionIsRefused(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			var query =
				from t2 in ctx.Issue6181TableTwos
				join t1 in ctx.Issue6181TableOnes on t2.TableOneId equals t1.Id
				where t2.OtherDate >= t1.CreatedOn
				select t2.Code;

			var refusal = string.Format(
				CultureInfo.InvariantCulture,
				LinqToDB.Internal.Common.ErrorHelper.Error_ValueConverter_DivergentOperands,
				nameof(Issue6181TableTwo.OtherDate),
				nameof(Issue6181TableOne.CreatedOn));

			var compared = () => query
				.ToLinqToDB()
				.ToList();

			compared
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain(refusal);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatingThroughAnUnsetHolderMaps(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			ctx.Issue6181TableTwos
				.ToLinqToDB()
				.OrderBy(r => r.Id)
				.Select(r => r.Code)
				.ToList()
				.ShouldBe(["TWO", "OLD"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatingToAnOverridingConverterIsRefused(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			var query =
				from t2 in ctx.Issue6181TableTwos
				join t1 in ctx.Issue6181TableOnes on t2.TableOneId equals t1.Id
				where t2.OverriddenDate >= t1.CreatedOn
				select t2.Code;

			var refusal = string.Format(
				CultureInfo.InvariantCulture,
				LinqToDB.Internal.Common.ErrorHelper.Error_ValueConverter_DivergentOperands,
				nameof(Issue6181TableTwo.OverriddenDate),
				nameof(Issue6181TableOne.CreatedOn));

			var compared = () => query
				.ToLinqToDB()
				.ToList();

			compared
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain(refusal);
		}

#if !NETFRAMEWORK
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatingToATypedOverridingConverterIsRefused(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			var query =
				from t2 in ctx.Issue6181TableTwos
				join t1 in ctx.Issue6181TableOnes on t2.TableOneId equals t1.Id
				where t2.TypedOverriddenDate >= t1.CreatedOn
				select t2.Code;

			var refusal = string.Format(
				CultureInfo.InvariantCulture,
				LinqToDB.Internal.Common.ErrorHelper.Error_ValueConverter_DivergentOperands,
				nameof(Issue6181TableTwo.TypedOverriddenDate),
				nameof(Issue6181TableOne.CreatedOn));

			var compared = () => query
				.ToLinqToDB()
				.ToList();

			compared
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain(refusal);
		}
#endif

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void NestedDelegationCompares(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			var query =
				from t2 in ctx.Issue6181TableTwos
				join t1 in ctx.Issue6181TableOnes on t2.TableOneId equals t1.Id
				where t2.ChainedDate >= t1.ChainedOn
				select t2.Code;

			query
				.ToLinqToDB()
				.ToList()
				.ShouldBe(["TWO"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatedArgumentIsEvaluatedOnce(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			ShouldEvaluateArgumentOncePerConversion(() => ctx.Issue6181TableTwos
				.ToLinqToDBTable()
				.Where(r => r.Id == 1)
				.Set(r => r.CountedDate, (DateTime?)StoredDate)
				.Update());

			ctx.Issue6181TableTwos
				.ToLinqToDB()
				.Where(r => r.Id == 1)
				.Select(r => r.CountedDate)
				.Single()
				.ShouldBe(StoredDate);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatedArgumentIsEvaluatedBeforeAConditionalTarget(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			ShouldEvaluateArgumentOncePerConversion(() => ctx.Issue6181TableTwos
				.ToLinqToDBTable()
				.Where(r => r.Id == 1)
				.Set(r => r.GatedDate, (DateTime?)StoredDate)
				.Update());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatedUserDefinedConversionIsEvaluatedOnce(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			ShouldEvaluateArgumentOncePerConversion(() => ctx.Issue6181TableTwos
				.ToLinqToDBTable()
				.Where(r => r.Id == 1)
				.Set(r => r.CastDate, new Issue6181Stamp(StoredDate))
				.Update());

			ctx.Issue6181TableTwos
				.ToLinqToDB()
				.Where(r => r.Id == 1)
				.Select(r => r.CastDate)
				.Single()!
				.Value
				.ShouldBe(StoredDate);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void DelegatedFieldArgumentIsReadBeforeTheTarget(
			[EFDataSources] string provider)
		{
			using var ctx = CreateContext(provider, useNodaTime: false);
			SeedConverterComparisonData(ctx);

			IssueContextBase.Issue6181WithClock(() => ShouldEvaluateArgumentOncePerConversion(() => ctx.Issue6181TableTwos
				.ToLinqToDBTable()
				.Where(r => r.Id == 1)
				.Set(r => r.ClockDate, (DateTime?)StoredDate)
				.Update()));
		}

		static void ShouldEvaluateArgumentOncePerConversion(Action write)
		{
			var counts = new IssueContextBase.Issue6181Counts();

			IssueContextBase.Issue6181Counting.Value = counts;

			try
			{
				write();
			}
			finally
			{
				IssueContextBase.Issue6181Counting.Value = null;
			}

			counts.Conversions.ShouldBeGreaterThan(0);
			counts.Arguments.ShouldBe(counts.Conversions);
		}

#if !NETFRAMEWORK
		[Test(Description = "user-reported")]
		public void BulkCopy_Sequence_AsIdentity([EFIncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllPostgreSQL)] string provider)
		{
			using var ctx = CreateContext(provider);

			ctx.BulkCopy(
				new BulkCopyOptions(),
				[
					new BulkCopyIdentityTable() { Value = 1 },
					new BulkCopyIdentityTable() { Value = 2 },
				]);

			using var db = ctx.CreateLinqToDBContext();
			var res = db.GetTable<BulkCopyIdentityTable>().OrderBy(r => r.Id).ToArray();

			Assert.That(res[0].Id, Is.EqualTo(1));
			Assert.That(res[0].Value, Is.EqualTo(1));
			Assert.That(res[1].Id, Is.EqualTo(2));
			Assert.That(res[1].Value, Is.EqualTo(2));
		}
#endif
	}

	#region Test Extensions
	public static class TestExtensions
	{
		[Sql.Extension("ANY_VALUE({value})", ServerSideOnly = true, IsAggregate = true)]
		public static TItem AnyValue<TSource, TItem>(this IEnumerable<TSource> src, [ExprParameter] Expression<Func<TSource, TItem>> value)
		{
			throw new InvalidOperationException();
		}

		public static IQueryable<T> FilterByLicense<T>(this IQueryable<T> source, IEnumerable<string>? licenseFilter)
			where T : class, IIssue5355Profile
		{
			if (licenseFilter != null)
				return source.Where(x => licenseFilter.Contains(x.Profile.License));

			return source;
		}
	}
	#endregion
}
