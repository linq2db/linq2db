using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class ImplicitCollectionLoadingTests : TestBase
	{
		[Test]
		public void Explicit_LoadWith_Allowed([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			var result = db.Parent
				.LoadWith(p => p.Children)
				.OrderBy(p => p.ParentID)
				.ToList();

			result.ShouldNotBeEmpty();
			result.ForEach(p => p.Children.ShouldNotBeNull());
		}

		[Test]
		public void Implicit_Select_Collection_Throws([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			var query = from p in db.Parent
						select new { p.ParentID, p.Children };

			Assert.That(
				() => query.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("LoadWith").IgnoreCase);
		}

		// A collection ending in DefaultIfEmpty is still loaded eagerly: DefaultIfEmpty runs over the loaded list.
		// The guard throws while the query is built, before any provider step, so SQLite runs it without a server.
		[Test]
		public void Implicit_Select_DefaultIfEmptyCollection_Throws([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			var listed =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Ids = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty()
						.ToList(),
				};

			var bare =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Ids = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty(-1),
				};

			Assert.That(
				() => listed.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_ImplicitEagerLoadingNotAllowed));

			Assert.That(
				() => bare.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.EqualTo(ErrorHelper.Error_ImplicitEagerLoadingNotAllowed));
		}

		[Test]
		public void Implicit_OptionOff_NoThrow([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context);

			var query = from p in db.Parent
						select new { p.ParentID, p.Children };

			query.ToList();
		}

		[Test]
		public void Explicit_ThenLoad_Allowed([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			var result = db.Parent
				.LoadWith(p => p.Children)
				.ThenLoad(c => c.GrandChildren)
				.OrderBy(p => p.ParentID)
				.ToList();

			result.ShouldNotBeEmpty();
			foreach (var p in result)
			{
				p.Children.ShouldNotBeNull();
				p.Children.ForEach(c => c.GrandChildren.ShouldNotBeNull());
			}
		}

		[Test]
		public void Explicit_WithLoadStrategyMarkers_Allowed([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			// Exactly the projection Implicit_Select_Collection_Throws rejects — adding a per-query
			// With*LoadStrategy marker opts the whole query into eager loading, so the guard must be skipped.
			var queryUnion = (from p in db.Parent
							  orderby p.ParentID
							  select new { p.ParentID, p.Children })
				.WithUnionLoadStrategy();

			queryUnion.ToList();

			var queryKeyed = (from p in db.Parent
							  orderby p.ParentID
							  select new { p.ParentID, p.Children })
				.WithKeyedLoadStrategy();

			queryKeyed.ToList();

			var querySeparate = (from p in db.Parent
								 orderby p.ParentID
								 select new { p.ParentID, p.Children })
				.WithSeparateLoadStrategy();

			querySeparate.ToList();
		}

		[Test]
		public void Explicit_LoadWith_ComplexSelect_NestedCollection_Allowed([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			// The load-function projects Children into new Child instances that include their GrandChildren
			// association — a nested collection inside the load-function's Select.  The guard must not throw
			// because the entire sub-tree is inside an ExplicitEagerLoad marker placed by LoadWith.
			var result = db.Parent
				.LoadWith(p => p.Children, ch => ch.Select(c => new Child
				{
					ParentID     = c.ParentID,
					ChildID      = c.ChildID,
					GrandChildren = c.GrandChildren,
				}))
				.OrderBy(p => p.ParentID)
				.ToList();

			result.ShouldNotBeEmpty();
			foreach (var p in result)
			{
				p.Children.ShouldNotBeNull();
				p.Children.ForEach(c => c.GrandChildren.ShouldNotBeNull());
			}
		}

		[Test]
		public void GlobalDefaultStrategy_Plus_Option_StillThrows([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = GetDataContext(context, o => o
				.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw)
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			// GlobalDefaultStrategy alone does not satisfy ImplicitCollectionLoading = Throw — an explicit
			// per-query marker (With*LoadStrategy) or LoadWith is still required.
			var query = from p in db.Parent
						select new { p.ParentID, p.Children };

			Assert.That(
				() => query.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("LoadWith").IgnoreCase);
		}
	}
}
