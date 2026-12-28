using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	public static class QueryableAssociationTestsExtensions
	{
		[Association(QueryExpressionMethod = nameof(OtherImpl), CanBeNull = true)]
		public static List<QueryableAssociationTests.SomeOtherEntity> OthersExtension(this QueryableAssociationTests.SomeEntity instance) => instance.Others;

		private static Expression<Func<QueryableAssociationTests.SomeEntity, IDataContext, IQueryable<QueryableAssociationTests.SomeOtherEntity>>> OtherImpl()
		{
			return (e, db) => db.GetTable<QueryableAssociationTests.SomeOtherEntity>().Where(se => se.Id == e.Id)
				.Select(o => new QueryableAssociationTests.SomeOtherEntity { Id = o.Id, StrValue = o.StrValue + "_A" })
				.Take(1);
		}
	}

	[TestFixture]
	public class QueryableAssociationTests : TestBase
	{
		[Table]
		public class SomeEntity
		{
			[Column]
			public int Id { get; set; }

			[Column]
			public string? OwnerStr { get; set; }

			[Association(QueryExpressionMethod = nameof(OtherImpl), CanBeNull = true)]
			public SomeOtherEntity? Other { get; set; }

			[Association(QueryExpressionMethod = nameof(OtherImpl), CanBeNull = true)]
			public List<SomeOtherEntity> Others { get; set; } = new List<SomeOtherEntity>();

			[Association(QueryExpressionMethod = nameof(OtherImpl), CanBeNull = true)]
			public List<SomeOtherEntity> OthersMethod() => Others;

			public SomeOtherEntity?      OtherMapped  { get; set; }
			public List<SomeOtherEntity> OthersMapped { get; set; } = new List<SomeOtherEntity>();

			private static Expression<Func<SomeEntity, IDataContext, IQueryable<SomeOtherEntity>>> OtherImpl()
			{
				return (e, db) => db.GetTable<SomeOtherEntity>().Where(se => se.Id == e.Id)
					.Select(o => new SomeOtherEntity { Id = o.Id, StrValue = o.StrValue + "_A" })
					.Take(1);
			}

			[Association(QueryExpressionMethod = nameof(OthersFromSqlImpl), CanBeNull = true)]
			public List<SomeOtherEntity> OthersFromSql { get; set; } = new List<SomeOtherEntity>();

			private static Expression<Func<SomeEntity, IDataContext, IQueryable<SomeOtherEntity>>> OthersFromSqlImpl()
			{
				return (e, db) => db.FromSql<SomeOtherEntity>($"dbo.fn_SomeFunction({e.Id})");
			}

			[Association(QueryExpressionMethod = nameof(OtherFromSqlImpl), CanBeNull = true)]
			public SomeOtherEntity? OtherFromSql { get; set; }

			private static Expression<Func<SomeEntity, IDataContext, IQueryable<SomeOtherEntity>>> OtherFromSqlImpl()
			{
				return (e, db) => db.FromSql<SomeOtherEntity>($"dbo.fn_SomeFunction({e.Id})").Take(1);
			}

			#region Equality Members

			protected bool Equals(SomeEntity other)
			{
				return Id == other.Id && string.Equals(OwnerStr, other.OwnerStr) && Equals(Other, other.Other);
			}

			public override bool Equals(object? obj)
			{
				if (ReferenceEquals(null, obj)) return false;
				if (ReferenceEquals(this, obj)) return true;
				if (obj.GetType() != GetType()) return false;
				return Equals((SomeEntity)obj);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(
					Id,
					OwnerStr,
					Other
				);
			}

			#endregion
		}

		public class SomeOtherEntity
		{
			[Column]
			public int Id { get; set; }

			[Column]
			public string? StrValue { get; set; }

			protected bool Equals(SomeOtherEntity other)
			{
				return Id == other.Id && string.Equals(StrValue, other.StrValue);
			}

			public override bool Equals(object? obj)
			{
				if (ReferenceEquals(null, obj)) return false;
				if (ReferenceEquals(this, obj)) return true;
				if (obj.GetType() != GetType()) return false;
				return Equals((SomeOtherEntity)obj);
			}

			public override int GetHashCode()
			{
				return HashCode.Combine(Id, StrValue);
			}
		}

		static SomeEntity[] GenerateOwnerEntities()
		{
			return Enumerable.Range(1, 10)
				.Select(i => new SomeEntity
				{
					Id = i,
					OwnerStr = "Own_" + i
				}).ToArray();
		}

		static SomeOtherEntity[] GenerateChildEntities()
		{
			return Enumerable.Range(1, 10)
				.Select(i => new SomeOtherEntity
				{
					Id = i,
					StrValue = "Str_" + i
				}).ToArray();
		}

		static (SomeEntity[], SomeOtherEntity[]) GenerateEntities()
		{
			var entities = GenerateOwnerEntities();
			var others = GenerateChildEntities();

			var pairs = from e in entities
				join o in others on e.Id equals o.Id
				select new { e, o };

			foreach (var pair in pairs)
			{
				var child = new SomeOtherEntity
				{
					Id       = pair.o.Id,
					StrValue = pair.o.StrValue + "_A"
				};

				pair.e.Other       = child;
				pair.e.OtherMapped = child;

				pair.e.Others.Add(child);
				pair.e.OthersMapped.Add(child);

				pair.e.OtherFromSql = pair.o;
				pair.e.OthersFromSql.Add(pair.o);
				pair.e.OthersFromSql.Add(pair.o);
			}

			return (entities, others);
		}

		static MappingSchema GetMapping()
		{
			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<SomeEntity>().Association(e => e.OtherMapped,
				(e, db) => db.GetTable<SomeOtherEntity>().With("NOLOCK").Where(se => se.Id == e.Id));

			builder.Entity<SomeEntity>().Association(e => e.OthersMapped,
				(e, db) => db.GetTable<SomeOtherEntity>().With("NOLOCK").Where(se => se.Id == e.Id));

			builder.Build();

			return builder.MappingSchema;
		}

		[Test]
		public void AssociationProjectionTest([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = from e in db.GetTable<SomeEntity>()
					select new
					{
						V1 = e.Other!.StrValue + "_B",
						V2 = Sql.AsSql(e.Other.StrValue + "_C"),
						e.Other,
						Inner = new
						{
							e.Other.Id,
							e.Other.StrValue
						}
					};

				var expectedQuery = from e in entities
					select new
					{
						V1 = e.Other!.StrValue + "_B",
						V2 = e.Other.StrValue + "_C",
						e.Other,
						Inner = new
						{
							e.Other.Id,
							e.Other.StrValue
						}
					};

				var result = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
			}
		}

		[Test]
		public void AssociationObjectTest([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = from e in db.GetTable<SomeEntity>()
					select new
					{
						e.Other
					};

				var expectedQuery = from e in entities
					select new
					{
						e.Other,
					};

				var result = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
			}
		}

		static void CreateFunction(DataConnection dc, string tableName)
		{
			DropFunction(dc);

			dc.Execute($@"CREATE FUNCTION fn_SomeFunction (@id AS INT)
RETURNS TABLE
AS RETURN
  SELECT * FROM [{tableName}] WHERE Id = @id
  UNION ALL
  SELECT * FROM [{tableName}] WHERE Id = @id
"
			);
		}

		static void DropFunction(DataConnection dc)
		{
			dc.Execute(@"
				IF EXISTS (SELECT * FROM sysobjects WHERE id = object_id(N'fn_SomeFunction') AND xtype IN (N'FN', N'IF', N'TF'))
					DROP FUNCTION fn_SomeFunction");
		}

		[Test]
		public void AssociationObjectTest2([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = (DataConnection)GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable("SomeTable", entities))
			using (db.CreateLocalTable(others))
			{
				CreateFunction(db, "SomeOtherEntity");
				var q1 = db.GetTable<SomeEntity>().TableName("SomeTable").With("NOLOCK").Where(x => x.Id == 123 && x.OthersFromSql.Any()).ToArray();
				var q2 = db.GetTable<SomeEntity>().TableName("SomeTable").With("NOLOCK").LoadWith(t => t.OthersFromSql).ToArray();
				DropFunction(db);
			}
		}

		[Test]
		public void AssociationLoadWithTest([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = db.GetTable<SomeEntity>().LoadWith(e => e.Other).LoadWith(e => e.OtherMapped);

				var result = query.ToArray();
				var expected = entities;

				AreEqual(expected, result);
			}
		}

		[Test]
		public void AssociationOneToManyTest([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = from e in db.GetTable<SomeEntity>()
					from o in e.Others
					select new
					{
						o,
						e.Id
					};

				var expectedQuery = from e in entities
					from o in e.Others
					select new
					{
						o,
						e.Id
					};

				var result = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
			}
		}

		[Test]
		public void AssociationOneToManyViaMethod([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using var db = GetDataContext(context, GetMapping());

			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = from e in db.GetTable<SomeEntity>()
					from o in e.OthersMethod()
					select new
					{
						o,
						e.Id
					};

				var expectedQuery = from e in entities
					from o in e.OthersMethod()
					select new
					{
						o,
						e.Id
					};

				var result   = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
			}
		}

		[Test]
		public void AssociationOneToManyViaExtensionMethod([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using var db = GetDataContext(context, GetMapping());

			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = from e in db.GetTable<SomeEntity>()
					from o in e.OthersExtension()
					select new
					{
						o,
						e.Id
					};

				var expectedQuery = from e in entities
					from o in e.OthersExtension()
					select new
					{
						o,
						e.Id
					};

				var result   = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
			}
		}

		[Test]
		public void AssociationOneToManyTest2([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = from e in db.GetTable<SomeEntity>()
					from o in e.Others
					select o;

				var expectedQuery = from e in entities
					from o in e.Others
					select o;

				var result = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
			}
		}

		[Test]
		public void AssociationOneToManyTest3([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				var query = from e in db.GetTable<SomeEntity>()
					from o in e.Others
					select o.StrValue;

				var expectedQuery = from e in entities
					from o in e.Others
					select o.StrValue;

				var result = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
			}
		}

		[Test]
		public void AssociationOneToManyLazy([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = (DataConnection)GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				CreateFunction(db, "SomeOtherEntity");
				var query = db.GetTable<SomeEntity>().With("NOLOCK")
					.LoadWith(e => e.Other)
					.LoadWith(e => e.Others)
					.LoadWith(e => e.OthersFromSql)
					.Take(2);

				var expectedQuery = entities.Take(2);

				var result = query.ToArray();
				var expected = expectedQuery.ToArray();

				AreEqual(expected, result);
				DropFunction(db);
			}
		}

		[Test]
		public void AssociationOneToManyLazyProjection([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			var (entities, others) = GenerateEntities();

			using (var db = (DataConnection)GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable(entities))
			using (db.CreateLocalTable(others))
			{
				CreateFunction(db, "SomeOtherEntity");
				var query = db.GetTable<SomeEntity>().With("NOLOCK").Take(2).Select(e => new
				{
					e.Id,
					Others        = e.Others.ToArray(),
					Other         = e.Other,
					OthersFromSql = e.OthersFromSql.ToArray(),
					OtherFromSql  = e.OtherFromSql
				});

				var result = query.ToArray();

				var expected = entities.Take(2).Select(e => new
				{
					e.Id,
					Others        = e.Others.ToArray(),
					Other         = e.Other,
					OthersFromSql = e.OthersFromSql.ToArray(),
					OtherFromSql  = e.OtherFromSql
				}).ToArray();

				AreEqualWithComparer(expected, result);
				DropFunction(db);
			}
		}

		public class SomeTableType
		{
			public int LargeNumberEntityId { get; set; }
			public int Value               { get; set; }
		}

		[Table("FewNumberEntity")]
		public class FewNumberEntity
		{
			[Column]
			public int Id { get; set; }
			[Column]
			public int UserId { get; set; }
		}

		[Table("LargeNumberEntity")]
		public class LargeNumberEntity
		{
			[Column]
			public int Id { get; set; }

			[Association(QueryExpressionMethod = nameof(GetSomeValue), CanBeNull = false)]
			public SomeTableType SomeValue { get; set; } = null!;

			private static Expression<Func<LargeNumberEntity, IDataContext, IQueryable<SomeTableType>>> GetSomeValue()
			{
				return (t, db) => db.FromSql<SomeTableType>($@"SELECT 
	COUNT(*) as [Value] 
FROM 
	[dbo].[SomeTable] [st] WITH(NOLOCK) 
WHERE 
	[st].[LargeNumberEntityId]={t.Id}");
			}
		}

		[Test]
		public void AssociationFromSqlTest([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = (DataConnection)GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable<FewNumberEntity>())
			using (db.CreateLocalTable<LargeNumberEntity>())
			using (db.CreateLocalTable<SomeTableType>("SomeTable"))
			{
				var tasksQuery = db.GetTable<LargeNumberEntity>();

				var filtered = db.GetTable<FewNumberEntity>().Where(x => x.UserId == 123);

				var final = filtered.InnerJoin(tasksQuery, (x, y) => x.Id == y.Id, (x, y) => y);

				var q = final.Select(x => new
				{
					x.Id,
					x.SomeValue.Value
				});

				q.ToArray();

				var select = q.GetSelectQuery();

				// Ensure that cross apply inlined in query
				Assert.That(select.Select.From.Tables[0].Joins, Has.Count.EqualTo(2));
			}
		}

		public interface ITreeItem
		{
			int Id { get; set; }
			int? ParentId { get; set; }
			IList<TreeItem> Children { get; set; }
			TreeItem? Parent { get; set; }
		}

		[Table("TreeItem")]
		public class TreeItem : ITreeItem
		{
			[Column]
			public int Id { get; set; }
			[Column]
			public int? ParentId { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ParentId))]
			public IList<TreeItem> Children { get; set; } = null!;

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(Id))]
			public TreeItem? Parent { get; set; }
		}

		[Test]
		public void AssociationFromInterfaceInGenericMethod([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = (DataConnection)GetDataContext(context, GetMapping()))
			using (db.CreateLocalTable<TreeItem>())
			{
				var treeItems = db.GetTable<TreeItem>();

				DoGeneric(treeItems);
			}
		}

		void DoGeneric<T>(ITable<T> treeItems) where T: ITreeItem
		{
			var query1 = treeItems
				.Where(x => x.Children.Any());

			var result1 = query1.ToArray();

			var query2 = from t in treeItems
				where t.Parent!.Id > 0
				select t.Children;

			var result2 = query2.ToArray();
		}

		public class Entity
		{
			[Column]
			public int Id { get; set; }

			[Association(QueryExpressionMethod = nameof(Entity2LanguageExpr), CanBeNull = true)]
			public Entity2Language? Entity2Language { get; set; }

			public static Expression<Func<Entity, IDataContext, IQueryable<Entity2Language>>> Entity2LanguageExpr()
			{
				return (e, db) => db
					.GetTable<Entity2Language>()
					.Where(x => x.EntityId == e.Id)
					.Take(1);
			}
		}

		public class Entity2Language
		{
			[Column]
			public int Id { get; set; }

			[Column]
			public int EntityId { get; set; }

			[Column]
			public int LanguageId { get; set; }

			[Association(ThisKey = nameof(LanguageId), OtherKey = nameof(QueryableAssociationTests.Language.Id), CanBeNull = false)]
			public Language Language { get; set; } = null!;
		}

		[Test]
		public void SelectAssociations([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new Entity {Id = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new Entity2Language {Id = 1, EntityId = 1, LanguageId = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new Language {Id = 1, Name = "English"}
			}))
			{
				var value = db
					.GetTable<Entity>()
					.Select(x => new
					{
						// This works
						EntityId = x.Id,
						x.Entity2Language!.LanguageId,
						// This caused exception
						LanguageName = x.Entity2Language.Language.Name
					})
					.First();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(value.EntityId, Is.EqualTo(1));
					Assert.That(value.LanguageId, Is.EqualTo(1));
					Assert.That(value.LanguageName, Is.EqualTo("English"));
				}
			}
		}

		sealed class EntityWithUser1
		{
			[Column]
			public int UserId { get; set; }

			[ExpressionMethod(nameof(BelongsToCurrentUserExpr))]
			public bool BelongsToCurrentUser { get; set; }

			public static Expression<Func<EntityWithUser1, CustomDataConnection, bool>> BelongsToCurrentUserExpr()
			{
				return (e, db) => e.UserId == db.CurrentUserId;
			}
		}

		sealed class EntityWithUser2
		{
			[Column]
			public int UserId { get; set; }

			[ExpressionMethod(nameof(BelongsToCurrentUserExpr))]
			public bool BelongsToCurrentUser { get; set; }

			public static Expression<Func<EntityWithUser2, CustomDataContext, bool>> BelongsToCurrentUserExpr()
			{
				return (e, db) => e.UserId == db.CurrentUserId;
			}
		}

		sealed class EntityWithUser3
		{
			[Column]
			public int UserId { get; set; }

			[ExpressionMethod(nameof(BelongsToCurrentUserExpr))]
			public bool BelongsToCurrentUser { get; set; }

			public static Expression<Func<EntityWithUser3, ICustomContext, bool>> BelongsToCurrentUserExpr()
			{
				return (e, db) => e.UserId == db.CurrentUserId;
			}
		}

		interface ICustomContext : IDataContext
		{
			int CurrentUserId { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2226")]
		public void TestPropertiesFromDataConnection([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values(1, 2, 3)] int currentUser)
		{
			using (var db = new CustomDataConnection(context))
			using (db.CreateLocalTable(new[]
			{
				new EntityWithUser1 {UserId = 1},
				new EntityWithUser1 {UserId = 2},
				new EntityWithUser1 {UserId = 2},
				new EntityWithUser1 {UserId = 3},
				new EntityWithUser1 {UserId = 3},
				new EntityWithUser1 {UserId = 3},
			}))
			{
				db.CurrentUserId = currentUser;
				var count = db
					.GetTable<EntityWithUser1>()
					.Count(x => x.BelongsToCurrentUser);

				Assert.That(count, Is.EqualTo(currentUser));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2226")]
		public void TestPropertiesFromDataContext([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values(1, 2, 3)] int currentUser)
		{
			using (var db = new CustomDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new EntityWithUser2 {UserId = 1},
				new EntityWithUser2 {UserId = 2},
				new EntityWithUser2 {UserId = 2},
				new EntityWithUser2 {UserId = 3},
				new EntityWithUser2 {UserId = 3},
				new EntityWithUser2 {UserId = 3},
			}))
			{
				db.CurrentUserId = currentUser;
				var count = db
					.GetTable<EntityWithUser2>()
					.Count(x => x.BelongsToCurrentUser);

				Assert.That(count, Is.EqualTo(currentUser));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2226")]
		public void TestPropertiesFromDataConnectionInterface([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values(1, 2, 3)] int currentUser)
		{
			using (var db = new CustomDataConnection(context))
			using (db.CreateLocalTable(new[]
			{
				new EntityWithUser3 {UserId = 1},
				new EntityWithUser3 {UserId = 2},
				new EntityWithUser3 {UserId = 2},
				new EntityWithUser3 {UserId = 3},
				new EntityWithUser3 {UserId = 3},
				new EntityWithUser3 {UserId = 3},
			}))
			{
				db.CurrentUserId = currentUser;
				var count = db
					.GetTable<EntityWithUser3>()
					.Count(x => x.BelongsToCurrentUser);

				Assert.That(count, Is.EqualTo(currentUser));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2226")]
		public void TestPropertiesFromDataContextInterface([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values(1, 2, 3)] int currentUser)
		{
			using (var db = new CustomDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new EntityWithUser3 {UserId = 1},
				new EntityWithUser3 {UserId = 2},
				new EntityWithUser3 {UserId = 2},
				new EntityWithUser3 {UserId = 3},
				new EntityWithUser3 {UserId = 3},
				new EntityWithUser3 {UserId = 3},
			}))
			{
				db.CurrentUserId = currentUser;
				var count = db
					.GetTable<EntityWithUser3>()
					.Count(x => x.BelongsToCurrentUser);

				Assert.That(count, Is.EqualTo(currentUser));
			}
		}

		sealed class CustomDataConnection : DataConnection, ICustomContext
		{
			public CustomDataConnection(string? configurationString) : base(configurationString)
			{
			}

			public int CurrentUserId { get; set; }
		}

		sealed class CustomDataContext : DataContext, ICustomContext
		{

			public CustomDataContext(string? configurationString) : base(configurationString)
			{
			}

			public int CurrentUserId { get; set; }
		}

		public class UserGroup
		{
			[Column]
			public int Id { get; set; }

			[Association(QueryExpressionMethod = nameof(UsersWithLanguageExpression))]
			public IQueryable<User> UsersWithLanguage(IDataContext db, int languageId)
			{
				return (_usersWithLanguageExpression ??= UsersWithLanguageExpression().CompileExpression())(this, db, languageId);
			}

			[ExpressionMethod(nameof(UsersWithLanguageExpression))]
			public IQueryable<User> UsersWithLanguageEM(IDataContext db, int languageId)
			{
				return (_usersWithLanguageExpression ??= UsersWithLanguageExpression().CompileExpression())(this, db, languageId);
			}

			public static Expression<Func<UserGroup, IDataContext, int, IQueryable<User>>> UsersWithLanguageExpression()
			{
				return (p, db, languageId) => db
					.GetTable<User>()
					.Where(x => x.UserGroupId == p.Id && x.LanguageId == languageId);
			}

			[Association(QueryExpressionMethod = nameof(UsersWithLanguageLikeExpression))]
			public IQueryable<User> UsersWithLanguageLike(IDataContext db, string language)
			{
				return (_usersWithLanguageLikeExpression ??= UsersWithLanguageLikeExpression().CompileExpression())(this, db, language);
			}

			public static Expression<Func<UserGroup, IDataContext, string, IQueryable<User>>> UsersWithLanguageLikeExpression()
			{
				return (p, db, language) => db
					.GetTable<User>()
					.Where(x => x.UserGroupId == p.Id &&
					            x.Language!.Name!.Contains(language.Replace("_", string.Empty)));
			}

			private static Func<UserGroup, IDataContext, string, IQueryable<User>>? _usersWithLanguageLikeExpression;

			[Association(QueryExpressionMethod = nameof(FirstUserWithMultipleParametersExpression), CanBeNull = true)]
			public User? FirstUserWithMultipleParameters(IDataContext db, int parameter1, string parameter2, decimal parameter3)
			{
				return (_firstUserWithMultipleParametersExpression ??=
						FirstUserWithMultipleParametersExpression().CompileExpression()
					)(this, db, parameter1, parameter2, parameter3).FirstOrDefault();
			}

			public static Expression<Func<UserGroup, IDataContext, int, string?, decimal,  IQueryable<User>>> FirstUserWithMultipleParametersExpression()
			{
				return (p,db, _, __, ___) => db
					.GetTable<User>()
					.Where(x => x.UserGroupId == p.Id)
					.Take(1);
			}

			private static Func<UserGroup, IDataContext, int, string?, decimal, IQueryable<User>>? _firstUserWithMultipleParametersExpression;

			private static Func<UserGroup, IDataContext, int, IQueryable<User>>? _usersWithLanguageExpression;

			[Association(QueryExpressionMethod = nameof(FirstUserWithLanguageExpression), CanBeNull = true)]
			public User? FirstUsersWithLanguage(IDataContext db, int languageId)
			{
				return (_firstUserWithLanguageExpression ??= FirstUserWithLanguageExpression().CompileExpression())(this, db, languageId).FirstOrDefault();
			}

			public static Expression<Func<UserGroup, IDataContext, int, IQueryable<User>>> FirstUserWithLanguageExpression()
			{
				return (p, db, languageId) => db
					.GetTable<User>()
					.Where(x => x.UserGroupId == p.Id && x.LanguageId == languageId)
					.Take(1);
			}

			private static Func<UserGroup, IDataContext, int, IQueryable<User>>? _firstUserWithLanguageExpression;
		}

		public class User
		{
			[Column]
			public int Id { get; set; }

			[Column]
			public int UserGroupId { get; set; }

			[Association(ThisKey = nameof(UserGroupId), OtherKey = nameof(QueryableAssociationTests.UserGroup.Id), CanBeNull = false)]
			public UserGroup UserGroup { get; set; } = null!;

			[Column]
			public int LanguageId { get; set; }

			[Association(ThisKey = nameof(LanguageId), OtherKey = nameof(QueryableAssociationTests.Language.Id), CanBeNull = true)]
			public Language? Language { get; set; }
		}

		public class Language
		{
			[Column]
			public int Id { get; set; }

			[Column]
			public string? Name { get; set; }
		}

		[Test]
		public void TestOneToOneAssociation([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new UserGroup {Id = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new User {Id = 1, UserGroupId = 1, LanguageId = 1},
				new User {Id = 2, UserGroupId = 1, LanguageId = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new Language {Id = 1, Name = "English"},
				new Language {Id = 2, Name = "French"}
			}))
			{
				var data = db
					.GetTable<UserGroup>()
					.Select(x => new
					{
						x.Id,
						FirstUserId = x.FirstUsersWithLanguage(db, 1)!.Id,
						LanguageName = x.FirstUsersWithLanguage(db, 1)!.Language!.Name
					})
					.First();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(data.FirstUserId, Is.EqualTo(1));
					Assert.That(data.LanguageName, Is.EqualTo("English"));
				}
			}
		}

		[Test]
		public void TestOneToOneAssociationChained([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new UserGroup {Id = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new User {Id = 1, UserGroupId = 1, LanguageId = 1},
				new User {Id = 2, UserGroupId = 1, LanguageId = 1},
				new User {Id = 3, UserGroupId = 1, LanguageId = 2}
			}))
			using (db.CreateLocalTable(new[]
			{
				new Language {Id = 1, Name = "English"},
				new Language {Id = 2, Name = "French"}
			}))
			{
				var data = db
					.GetTable<UserGroup>()
					.Select(x => new
					{
						x.Id,
						FirstUserId  = x
							.FirstUsersWithLanguage(db, 1)!
							.UserGroup
							.FirstUsersWithLanguage(db, 2)!
							.Id
					})
					.First();

				Assert.That(data.FirstUserId, Is.EqualTo(3));
			}
		}

		[Test]
		public void TestOneToOneAssociationTransformParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataConnection(context);
			using var t1 = db.CreateLocalTable(new[]
			{
				new UserGroup {Id = 1}
			});
			using var t2 = db.CreateLocalTable(new[]
			{
				new User {Id = 1, UserGroupId = 1, LanguageId = 1},
				new User {Id = 2, UserGroupId = 1, LanguageId = 1},
				new User {Id = 3, UserGroupId = 1, LanguageId = 2}
			});
			using var t3 = db.CreateLocalTable(new[]
			{
				new Language {Id = 1, Name = "English"},
				new Language {Id = 2, Name = "French"}
			});

			var data = db
				.GetTable<UserGroup>()
				.Select(x => new
				{
					x.Id,
					LanguagesWithEnCount  = x.UsersWithLanguageLike(db, "_En").Count(),
					LanguagesWithLisCount = x.UsersWithLanguageLike(db, "Lis").Count()
				})
				.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(data.LanguagesWithEnCount, Is.EqualTo(IsCaseSensitiveDB(context) ? 2 : 3));
				Assert.That(data.LanguagesWithLisCount, Is.EqualTo(IsCaseSensitiveDB(context) ? 0 : 2));
				Assert.That(db.LastQuery!.ToUpper(), Does.Not.Contain("REPLACE"));
			}
		}

		[Test]
		public void TestOneToOneAssociationMultipleParameters([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new UserGroup {Id = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new User {Id = 1, UserGroupId = 1, LanguageId = 1},
				new User {Id = 2, UserGroupId = 1, LanguageId = 1},
				new User {Id = 3, UserGroupId = 1, LanguageId = 2}
			}))
			using (db.CreateLocalTable(new[]
			{
				new Language {Id = 1, Name = "English"},
				new Language {Id = 2, Name = "French"}
			}))
			{
				var data = db
					.GetTable<UserGroup>()
					.Select(x => new
					{
						x.Id,
						FirstUserId = x.FirstUserWithMultipleParameters(db, default, string.Empty, default)!.Id
					})
					.First();

				Assert.That(data.FirstUserId, Is.EqualTo(1));
			}
		}

		[Test]
		public void TestOneToManyAssociation([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new UserGroup {Id = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new User {Id = 1, UserGroupId = 1, LanguageId = 1},
				new User {Id = 2, UserGroupId = 1, LanguageId = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new Language {Id = 1, Name = "English"},
				new Language {Id = 2, Name = "French"}
			}))
			{
				var data = db
					.GetTable<UserGroup>()
					.Select(x => new
					{
						x.Id,
						EnglishUserCount = x.UsersWithLanguage(db, 1).Count(),
						FrenchhUserCount = x.UsersWithLanguage(db, 2).Count()
					})
					.First();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(data.EnglishUserCount, Is.EqualTo(2));
					Assert.That(data.FrenchhUserCount, Is.Zero);
				}
			}
		}

		[Test]
		public void TestOneToManyAssociationEM([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new[]
			{
				new UserGroup {Id = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new User {Id = 1, UserGroupId = 1, LanguageId = 1},
				new User {Id = 2, UserGroupId = 1, LanguageId = 1}
			}))
			using (db.CreateLocalTable(new[]
			{
				new Language {Id = 1, Name = "English"},
				new Language {Id = 2, Name = "French"}
			}))
			{
				var data = db
					.GetTable<UserGroup>()
					.Select(x => new
					{
						x.Id,
						EnglishUserCount = x.UsersWithLanguageEM(db, 1).Count(),
						FrenchhUserCount = x.UsersWithLanguageEM(db, 2).Count()
					})
					.First();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(data.EnglishUserCount, Is.EqualTo(2));
					Assert.That(data.FrenchhUserCount, Is.Zero);
				}
			}
		}

		[Table]
		public class PropertyHistory
		{
			[Column] public string? DocumentNo { get; set; }

			[Association(QueryExpressionMethod = nameof(CustomerApplicationImpl), CanBeNull = true)]
			public CustomerApplication? CustomerApplication { get; set; }

			static Expression<Func<PropertyHistory, IDataContext, IQueryable<CustomerApplication>>> CustomerApplicationImpl() =>
			  (e, dc) => dc.GetTable<CustomerApplication>().Where(a => a.Id == Sql.Convert(Sql.Types.Int, e.DocumentNo)).Take(1);
		}

		[Table]
		public class CustomerApplication
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3525")]
		public void AssociationQueryExpressionWithSqlConvert([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db           = GetDataContext(context);
			using var history      = db.CreateLocalTable<PropertyHistory>();
			using var applications = db.CreateLocalTable<CustomerApplication>();

			history.Select(i =>
				new
				{
					DocNo         = i.DocumentNo,
					ApplicationId = i.CustomerApplication!.Id,
				})
				.ToList();
		}

		sealed class ConditionalOrderForm
		{
			[PrimaryKey] public int Id { get; set; }
			public char C1 { get; set; }

			[Association(QueryExpressionMethod = nameof(ItemsImpl))]
			public IEnumerable<ConditionalOrderItem> Items { get; set; } = default!;

			internal static Expression<Func<ConditionalOrderForm, IDataContext, IQueryable<ConditionalOrderItem>>> ItemsImpl()
				=> (p, db) => db.GetTable<ConditionalOrderItem>()
				.Where(x => x.FormId == p.Id)
				.OrderBy(x => p.C1 == 'T' ? x.OrderIndex : 0)
				.ThenBy(x => p.C1 != 'T' ? x.Name1 : "")
				.ThenBy(x => p.C1 != 'T' ? x.Name2 : "")
				.ThenBy(x => p.C1 != 'T' ? x.Name3 : "");
		}

		sealed class ConditionalOrderItem
		{
			[PrimaryKey] public int Id { get; set; }
			public int FormId { get; set; }
			public int OrderIndex { get; set; }
			public string? Name1 { get; set; }
			public string? Name2 { get; set; }
			public string? Name3 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4596")]
		public void LoadWithAssociationWithConditionalOrderByOnCharColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<ConditionalOrderForm>();
			using var t2 = db.CreateLocalTable<ConditionalOrderItem>();

			t1.LoadWith(x => x.Items).FirstOrDefault();
		}

		class StringAssociationOwner
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(QueryExpressionMethod = nameof(AssociationImpl), CanBeNull = true)]
			public string? Association { get; set; }

			[ExpressionMethod(nameof(ExpressionMethodImpl), IsColumn = true)]
			public string? ExpressionMethod { get; set; }

			private static Expression<Func<StringAssociationOwner, IDataContext, IQueryable<string?>>> AssociationImpl()
			{
				return (e, db) => db.GetTable<StringAssociationValue>().Where(se => se.Id == e.Id)
					.Select(o => o.Value)
					.Take(1);
			}

			private static Expression<Func<StringAssociationOwner, IDataContext, string?>> ExpressionMethodImpl()
			{
				return (e, db) => db.GetTable<StringAssociationValue>().Where(se => se.Id == e.Id)
					.Select(o => o.Value)
					.FirstOrDefault();
			}

			public static StringAssociationOwner[] TestData =
			[
				new StringAssociationOwner() { Id = 1 }
			];
		}

		class StringAssociationValue
		{
			[PrimaryKey]
			public int Pk { get; set; }
			public int Id { get; set; }
			public string? Value { get; set; }

			public static StringAssociationValue[] TestData =
			[
				new StringAssociationValue() { Pk = 1, Id = 1, Value = "Value 1" },
				new StringAssociationValue() { Pk = 2, Id = 1, Value = "Value 1" }, // same value to simplify assertion
				new StringAssociationValue() { Pk = 3, Id = 2, Value = "Value 2" },
			];
		}

		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4723")]
		public void LoadWithScalarStringAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable(StringAssociationOwner.TestData);
			using var t2 = db.CreateLocalTable(StringAssociationValue.TestData);

			var records = t1.LoadWith(x => x.Association).ToArray();

			Assert.That(records, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].Id, Is.EqualTo(1));
				Assert.That(records[0].Association, Is.EqualTo("Value 1"));
				Assert.That(records[0].ExpressionMethod, Is.EqualTo("Value 1"));
			}
		}

		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4723")]
		public void ScalarStringAssociationNoDuplicateJoins([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable(StringAssociationOwner.TestData);
			using var t2 = db.CreateLocalTable(StringAssociationValue.TestData);

			var query = t1.Where(x => x.Association != null && x.Association != "unknown").Select(x => new { x.Id, x1 = x.Association, x2 = x.Association });

			var records = query.ToArray();

			var select = query.GetSelectQuery();

			Assert.That(select.Select.From.Tables[0].Joins, Has.Count.LessThanOrEqualTo(1));

			using (Assert.EnterMultipleScope())
			{
				Assert.That(records,       Has.Length.EqualTo(1));
				Assert.That(records[0].Id, Is.EqualTo(1));
				Assert.That(records[0].x1, Is.EqualTo("Value 1"));
				Assert.That(records[0].x2, Is.EqualTo("Value 1"));
			}
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4723")]
		public void ScalarStringAssociationWithExpressionMethodColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable(StringAssociationOwner.TestData);
			using var t2 = db.CreateLocalTable(StringAssociationValue.TestData);

			var records = t1.ToArray();

			Assert.That(records, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(records[0].Id, Is.EqualTo(1));
				Assert.That(records[0].Association, Is.Null);
				Assert.That(records[0].ExpressionMethod, Is.EqualTo("Value 1"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1965")]
		public void QueryExpressionAssociationNullComparison([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ChipcardPerson>())
			using (db.CreateLocalTable<Chipcard>())
			{
				var q = db.GetTable<Chipcard>().LoadWith(c => c.PersonData);
	
				var result = q.Where(ka => ka.PersonData != null).ToList();			}
		}

		[Table("ChipcardPerson")]
		public class ChipcardPerson
		{
			[Column]
			public int Id {get; set;}
			[Column]
			public string? Name {get; set;}
			[Column]
			public int Age {get; set;}
		}

		[Table("Chipcard")]
		public class Chipcard
		{
			[Column]
			public int PersonId {get; set;}
			[Column]
			public DateTime ValidationEnd {get; set;}	
	
//			[Association(ThisKey="PersonId", OtherKey="Id", CanBeNull=true, Relationship=Relationship.ManyToOne, KeyName="FK_CHIPCARD")]
//			public Person PersonData {get; set;}
	
			[Association(QueryExpressionMethod = nameof(Chipcard_Person), CanBeNull = true)]
			public ChipcardPerson? PersonData {get; set;}
	
			public static Expression<Func<Chipcard, IDataContext, IQueryable<ChipcardPerson>>> Chipcard_Person()
			{
				return (c, db) => db.GetTable<ChipcardPerson>().Where(p => p.Id == c.PersonId);
			}
		}

		// https://stackoverflow.com/questions/58738542
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1968")]
		public void LoadWithAssociationUsingQueryExpressionOverCollection([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<AssocUniversity>())
			using (db.CreateLocalTable<AssocFaculty>())
			using (db.CreateLocalTable<AssocSubject>())
			{
				db.Insert(new AssocUniversity()
				{
					Id = 1,
					Location = "location",
					Name = "name"
				});

				db.Insert(new AssocFaculty()
				{
					Id = 1,
					Code = "code",
					Contract = 1,
					Direction = "direction",
					FacultyName = "faculty name",
					Grant = 1,
					UniversityId = 1
				});

				db.Insert(new AssocSubject()
				{
					FacultyId = 1,
					FirstSubject = "first",
					SecondSubject = "second",
					SubjectId = 1,
					ThirdSubject = "third"
				});

				var result = db.GetTable<AssocUniversity>()
					.LoadWith(x => x.Faculties)
					.LoadWith(m => m.Subjects).ToList();

				Assert.That(result, Has.Count.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[0].Faculties, Has.Count.EqualTo(1));
					Assert.That(result[0].Subjects, Has.Count.EqualTo(1));
				}
			}
		}

		public class AssocUniversity
		{
			public AssocUniversity()
			{
			}

			[Column] public int Id { get; set; }
			[Column] public string? Name { get; set; }
			[Column] public string? Location { get; set; }

			[Association(ThisKey = "Id", OtherKey = nameof(AssocFaculty.UniversityId), CanBeNull = true)]
			public ICollection<AssocFaculty> Faculties { get; set; } = null!;

			public static Expression<Func<AssocUniversity, IDataContext, IQueryable<AssocSubject>>> Expression()
			{
				return (u, db) => db.GetTable<AssocSubject>()
					.Where(x => u.Faculties.Any(m => m.Id == x.FacultyId));
			}

			[Association(QueryExpressionMethod = nameof(Expression))]
			public ICollection<AssocSubject> Subjects { get; set; } = null!;
		}

		public class AssocFaculty
		{
			[Column] public int Id { get; set; }
			[Column] public string? Code { get; set; }
			[Column] public string? FacultyName { get; set; }
			[Column] public string? Direction { get; set; }
			[Column] public int Grant { get; set; }
			[Column] public int Contract { get; set; }
			[Column] public int? UniversityId { get; set; }

			[Association(ThisKey = "UniversityId", OtherKey = "Id", CanBeNull = true)]
			public AssocUniversity? University { get; set; }

			[Association(ThisKey = "Id", OtherKey = "FacultyId", CanBeNull = true)]
			public AssocSubject? Subject { get; set; }
		}

		public class AssocSubject
		{
			[Column] public int SubjectId { get; set; }
			[Column] public string? FirstSubject { get; set; }
			[Column] public string? SecondSubject { get; set; }
			[Column] public string? ThirdSubject { get; set; }
			[Column] public int? FacultyId { get; set; }

			[Association(ThisKey = "FacultyId", OtherKey = "Id", CanBeNull = false)]
			public AssocFaculty Faculty { get; set; } = null!;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1974")]
		public void LoadWithAssociationsNullWhenNoMatch([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new []
			{
				new AssocNullablePerson{ID = 1, Name = "Person1"}, 
				new AssocNullablePerson{ID = 2, Name = "Person2"} 
			}))
			using (db.CreateLocalTable(new []
			{
				new AssocNullableArticle{ID = "Article", PersonId = 2}, 
			}))
			{
				var items = db.GetTable<AssocNullablePerson>().LoadWith(p => p.Bought).LoadWith(p => p.BoughtQuery).ToArray();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(items[0].Bought, Is.Null);
					Assert.That(items[0].BoughtQuery, Is.Null);

					Assert.That(items[1].Bought!.ID, Is.EqualTo("Article"));
					Assert.That(items[1].BoughtQuery!.ID, Is.EqualTo("Article"));
				}
			}
		}

		public class AssocNullablePerson
		{
			[Column]
			public int ID {get; set;}

			[Column]
			public string? Name {get; set;}

			[Association(QueryExpressionMethod = nameof(ArticleExpr), CanBeNull = true)]
			public AssocNullableArticle? BoughtQuery {get; set; }

			[Association(ThisKey = nameof(ID), OtherKey = nameof(AssocNullableArticle.PersonId), CanBeNull = true)]
			public AssocNullableArticle? Bought {get; set; }

			public static Expression<Func<AssocNullablePerson, IDataContext, IQueryable<AssocNullableArticle>>> ArticleExpr()
			{
				return (p, db) => db.GetTable<AssocNullableArticle>().Where(a => a.PersonId == p.ID);
			}
		}

		public class AssocNullableArticle
		{
			[Column]
			public string? ID {get; set;}

			[Column]
			public int PersonId {get; set;}

			[Column]
			public double Price {get; set;}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1979")]
		public void DerivedTypeFilterViaJoinSubqueryAny([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<TaggingTag>())
			using (db.CreateLocalTable<TaggingBase>())
			using (db.CreateLocalTable<TaggableIssue>())
			{
				var tagFilter = from ti in db.GetTable<TaggingOfIssue>()
								join t in db.GetTable<TaggingTag>() on ti.TagId equals t.Id
								where t.Name == "Visu"
								select ti;

				var query = from i in db.GetTable<TaggableIssue>()
							where tagFilter.Where(t => t.TaggableId == i.Id).Any()
							select i;

				query.ToList();
			}

		}
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1979")]
		public void QueryExpressionAssociationOnDerivedTypeInAnyFilter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<TaggingTag>())
			using (db.CreateLocalTable<TaggingBase>())
			using (db.CreateLocalTable<TaggableIssue>())
			{
				var query = from i in db.GetTable<TaggableIssue>()
							where i.Tagging.Any(x => x.Tag.Name == "Visu")
							select i;

				query.ToList();
			}
		}

		[Table]
		public class TaggableIssue
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(QueryExpressionMethod = nameof(TaggingImpl))]
			public List<TaggingOfIssue> Tagging { get; set; } = null!;

			public static Expression<Func<TaggableIssue, IDataContext, IQueryable<TaggingOfIssue>>> TaggingImpl()
			{
				return (y, db) => db.GetTable<TaggingOfIssue>().Where(_ => y.Id == _.TaggableId);
			}
		}

		[Table]
		[InheritanceMapping(Code = "Issue", Type = typeof(TaggingOfIssue))]
		public class TaggingBase
		{
			[PrimaryKey]                     public long    Id           { get; set; }
			[Column]                         public int     TagId        { get; set; }
			[Column]                         public int     TaggableId   { get; set; }
			[Column(IsDiscriminator = true)] public string? TaggableType { get; set; }

			[Association(QueryExpressionMethod = nameof(TagImpl))]
			public TaggingTag Tag { get; set; } = null!;

			public static Expression<Func<TaggingBase, IDataContext, IQueryable<TaggingTag>>> TagImpl()
			{
				return (y, db) => db.GetTable<TaggingTag>().Where(_ => y.TagId == _.Id).Take(1);
			}
		}

		[Table]
		public class TaggingOfIssue : TaggingBase
		{
			[Association(QueryExpressionMethod = nameof(IssueImpl))]
			public TaggableIssue Issue { get; set; } = null!;

			public static Expression<Func<TaggingOfIssue, IDataContext, IQueryable<TaggableIssue>>> IssueImpl()
			{
				return (y, db) => db.GetTable<TaggableIssue>().Where(_ => y.TaggableId == _.Id).Take(1);
			}
		}

		[Table]
		public class TaggingTag
		{
			[Column] public long    Id   { get; set; }
			[Column] public string? Name { get; set; }
		}

		[Table("Parent")]
		sealed class ParentOfReadableChildren
		{
			public static int Limit { get; set; }

			[Column] public int ParentID { get; set; }

			[Association(QueryExpressionMethod = nameof(ReadableChildrenImpl))]
			public List<Model.Child> ReadableChildren { get; set; } = null!;

			static Expression<Func<ParentOfReadableChildren, IDataContext, IQueryable<Model.Child>>> ReadableChildrenImpl()
			{
				var ids = new List<int>(Enumerable.Range(1, Limit));

				return (p, db) => db
					.GetTable<Model.Child>()
					.Where(c => c.ParentID == p.ParentID && ids.Contains(c.ParentID));
			}
		}

		// One association read from two roots of a query: both take the value its method captures for this execution, not
		// the one it captured when the query was built.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void QueryExpressionMethodCapturedValueFromTwoRoots([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			Query.ClearCaches();

			using var db = GetDataContext(context);

			foreach (var limit in new[] { 2, 3, 2 })
			{
				ParentOfReadableChildren.Limit = limit;

				var query =
					from p in db.GetTable<ParentOfReadableChildren>()
					from o in db.GetTable<ParentOfReadableChildren>()
					where p.ParentID == o.ParentID
						&& p.ReadableChildren.Any()
						&& o.ReadableChildren.Any()
					select p.ParentID;

				query
					.ToArray()
					.OrderBy(id => id)
					.ToArray()
					.ShouldBe(Enumerable.Range(1, limit), $"limit {limit}");
			}
		}
	}
}
