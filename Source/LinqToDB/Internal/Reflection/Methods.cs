using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Expressions;
using LinqToDB.Internal.DataProvider.SqlServer;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq;

namespace LinqToDB.Internal.Reflection
{
	/// <summary>
	/// This API supports the LinqToDB infrastructure and is not intended to be used  directly from your code.
	/// This API may change or be removed in future releases.
	/// </summary>
	public static class Methods
	{
		public static class ADONet
		{
			public static readonly MethodInfo   IsDBNull         = typeof(DbDataReader).GetMethodEx(nameof(DbDataReader.IsDBNull), BindingFlags.Public | BindingFlags.Instance, typeof(int))!;
			public static readonly MethodInfo   IsDBNullAsync    = typeof(DbDataReader).GetMethodEx(nameof(DbDataReader.IsDBNullAsync), BindingFlags.Public | BindingFlags.Instance, typeof(int))!;
			public static readonly PropertyInfo ConnectionString = typeof(DbConnection).GetProperty(nameof(DbConnection.ConnectionString))!;
		}

		public static class System
		{
#pragma warning disable MA0107
			public static readonly MethodInfo Object_ToString        = MemberHelper.MethodOf<object>(o => o.ToString());
#pragma warning restore MA0107
			public static readonly MethodInfo Guid_NewGuid           = MemberHelper.MethodOf(     () => Guid.NewGuid());
			public static readonly MethodInfo Guid_ToString          = MemberHelper.MethodOf<Guid>(g => g.ToString());
			public static readonly MethodInfo Guid_ToByteArray       = MemberHelper.MethodOf<Guid>(g => g.ToByteArray());
			public static readonly MethodInfo String_ObjectsConcat   = MemberHelper.MethodOf(() => string.Concat((object?)null, (object?)null));
			public static readonly MethodInfo Convert_ObjectToString = MemberHelper.MethodOf(() => Convert.ToString((object?)null, (IFormatProvider?)null));

			internal static readonly MethodInfo FormattableStringFactory_Create = MemberHelper.MethodOf(() => global::System.Runtime.CompilerServices.FormattableStringFactory.Create(null!, null!));
			internal static readonly MethodInfo FormattableString_GetArguments  = MemberHelper.MethodOf<FormattableString>(fs => fs.GetArguments());

		}

		public static class Enumerable
		{
			public static readonly MethodInfo ToArray      = new Func<IEnumerable<int>, int[]>(global::System.Linq.Enumerable.ToArray).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ToList       = new Func<IEnumerable<int>, List<int>>(global::System.Linq.Enumerable.ToList).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo AsEnumerable = new Func<IEnumerable<int>, IEnumerable<int>>(global::System.Linq.Enumerable.AsEnumerable).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Select      = new Func<IEnumerable<int>, Func<int, int>, IEnumerable<int>>(global::System.Linq.Enumerable.Select).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Where       = new Func<IEnumerable<int>, Func<int, bool>, IEnumerable<int>>(global::System.Linq.Enumerable.Where).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Take        = new Func<IEnumerable<int>, int, IEnumerable<int>>(global::System.Linq.Enumerable.Take).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Skip        = new Func<IEnumerable<int>, int, IEnumerable<int>>(global::System.Linq.Enumerable.Skip).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Contains    = new Func<IEnumerable<int>, int, bool>(global::System.Linq.Enumerable.Contains).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo First                    = new Func<IEnumerable<int>, int>(global::System.Linq.Enumerable.First).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo FirstOrDefault           = new Func<IEnumerable<int>, int>(global::System.Linq.Enumerable.FirstOrDefault).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo FirstOrDefaultCondition  = new Func<IEnumerable<int>, Func<int, bool>, int>(global::System.Linq.Enumerable.FirstOrDefault).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Single                   = new Func<IEnumerable<int>, int>(global::System.Linq.Enumerable.Single).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SingleOrDefault          = new Func<IEnumerable<int>, int>(global::System.Linq.Enumerable.SingleOrDefault).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SingleOrDefaultCondition = new Func<IEnumerable<int>, Func<int, bool>, int>(global::System.Linq.Enumerable.SingleOrDefault).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo ElementAt               = new Func<IEnumerable<int>, int, int>(global::System.Linq.Enumerable.ElementAt).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ElementAtOrDefault      = new Func<IEnumerable<int>, int, int>(global::System.Linq.Enumerable.ElementAtOrDefault).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo DefaultIfEmpty       = new Func<IEnumerable<int>, IEnumerable<int>>(global::System.Linq.Enumerable.DefaultIfEmpty).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo DefaultIfEmptyValue  = new Func<IEnumerable<int>, int, IEnumerable<int>>(global::System.Linq.Enumerable.DefaultIfEmpty).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo OfType               = new Func<global::System.Collections.IEnumerable, IEnumerable<int>>(global::System.Linq.Enumerable.OfType<int>).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo SelectManySimple     = new Func<IEnumerable<int>, Func<int, IEnumerable<int>>, IEnumerable<int>>(global::System.Linq.Enumerable.SelectMany).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SelectManyProjection = new Func<IEnumerable<int>, Func<int, IEnumerable<int>>, Func<int, int, int>, IEnumerable<int>>(global::System.Linq.Enumerable.SelectMany).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Join      = new Func<IEnumerable<LW1>, IEnumerable<LW2>, Func<LW1, int>, Func<LW2, int>, Func<LW1, LW2, LW2>, IEnumerable<LW2>>(global::System.Linq.Enumerable.Join).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo GroupJoin = new Func<IEnumerable<LW1>, IEnumerable<LW2>, Func<LW1, int>, Func<LW2, int>, Func<LW1, IEnumerable<LW2>, IEnumerable<LW2>>, IEnumerable<IEnumerable<LW2>>>(global::System.Linq.Enumerable.GroupJoin).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Count       = new Func<IEnumerable<int>, int>(global::System.Linq.Enumerable.Count).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Distinct    = new Func<IEnumerable<int>, IEnumerable<int>>(global::System.Linq.Enumerable.Distinct).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Union       = new Func<IEnumerable<int>, IEnumerable<int>, IEnumerable<int>>(global::System.Linq.Enumerable.Union).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Except      = new Func<IEnumerable<int>, IEnumerable<int>, IEnumerable<int>>(global::System.Linq.Enumerable.Except).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Intersect   = new Func<IEnumerable<int>, IEnumerable<int>, IEnumerable<int>>(global::System.Linq.Enumerable.Intersect).Method.GetGenericMethodDefinition();

#if NET8_0_OR_GREATER
			public static readonly MethodInfo DistinctBy  = new Func<IEnumerable<int>, Func<int, int>, IEnumerable<int>>(global::System.Linq.Enumerable.DistinctBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo MinBy       = new Func<IEnumerable<int>, Func<int, int>, int>(global::System.Linq.Enumerable.MinBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo MaxBy       = new Func<IEnumerable<int>, Func<int, int>, int>(global::System.Linq.Enumerable.MaxBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo UnionBy     = new Func<IEnumerable<int>, IEnumerable<int>, Func<int, int>, IEnumerable<int>>(global::System.Linq.Enumerable.UnionBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ExceptBy    = new Func<IEnumerable<int>, IEnumerable<int>, Func<int, int>, IEnumerable<int>>(global::System.Linq.Enumerable.ExceptBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo IntersectBy = new Func<IEnumerable<int>, IEnumerable<int>, Func<int, int>, IEnumerable<int>>(global::System.Linq.Enumerable.IntersectBy).Method.GetGenericMethodDefinition();
#endif

#if NET9_0_OR_GREATER
			public static readonly MethodInfo Index   = new Func<IEnumerable<int>, IEnumerable<(int Index, int Item)>>(global::System.Linq.Enumerable.Index).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo CountBy = new Func<IEnumerable<int>, Func<int, int>, IEqualityComparer<int>?, IEnumerable<KeyValuePair<int, int>>>(global::System.Linq.Enumerable.CountBy).Method.GetGenericMethodDefinition();
#endif

#if NET10_0_OR_GREATER
			public static readonly MethodInfo LeftJoin    = new Func<IEnumerable<LW1>, IEnumerable<LW2>, Func<LW1, int>, Func<LW2, int>, Func<LW1, LW2?, LW2>, IEnumerable<LW2>>(global::System.Linq.Enumerable.LeftJoin).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo RightJoin   = new Func<IEnumerable<LW1>, IEnumerable<LW2>, Func<LW1, int>, Func<LW2, int>, Func<LW1?, LW2, LW2>, IEnumerable<LW2>>(global::System.Linq.Enumerable.RightJoin).Method.GetGenericMethodDefinition();
#endif
		}

		public static class Queryable
		{
			public static readonly MethodInfo ToArray      = new Func<IEnumerable<int>, int[]>(global::System.Linq.Enumerable.ToArray).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ToList       = new Func<IEnumerable<int>, List<int>>(global::System.Linq.Enumerable.ToList).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo AsQueryable  = new Func<IEnumerable<int>, IQueryable<int>>(global::System.Linq.Queryable.AsQueryable).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Select   = new Func<IQueryable<int>, Expression<Func<int, int>>, IQueryable<int>>(global::System.Linq.Queryable.Select).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Where    = new Func<IQueryable<int>, Expression<Func<int, bool>>, IQueryable<int>>(global::System.Linq.Queryable.Where).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Take     = new Func<IQueryable<int>, int, IQueryable<int>>(global::System.Linq.Queryable.Take).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Skip     = new Func<IQueryable<int>, int, IQueryable<int>>(global::System.Linq.Queryable.Skip).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Contains = new Func<IQueryable<int>, int, bool>(global::System.Linq.Queryable.Contains).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo First                   = new Func<IQueryable<int>, int>(global::System.Linq.Queryable.First).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo FirstOrDefault          = new Func<IQueryable<int>, int>(global::System.Linq.Queryable.FirstOrDefault).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo FirstOrDefaultCondition = new Func<IQueryable<int>, Expression<Func<int, bool>>, int>(global::System.Linq.Queryable.FirstOrDefault).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Single                   = new Func<IQueryable<int>, int>(global::System.Linq.Queryable.Single).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SingleOrDefault          = new Func<IQueryable<int>, int>(global::System.Linq.Queryable.SingleOrDefault).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SingleOrDefaultCondition = new Func<IQueryable<int>, Expression<Func<int, bool>>, int>(global::System.Linq.Queryable.SingleOrDefault).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo ElementAt               = new Func<IQueryable<int>, int, int>(global::System.Linq.Queryable.ElementAt).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ElementAtOrDefault      = new Func<IQueryable<int>, int, int>(global::System.Linq.Queryable.ElementAtOrDefault).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ElementAtAsync          = new Func<IQueryable<int>, Expression<Func<int>>, CancellationToken, Task<int>>(LinqExtensions.ElementAtAsync).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ElementAtOrDefaultAsync = new Func<IQueryable<int>, Expression<Func<int>>, CancellationToken, Task<int>>(LinqExtensions.ElementAtOrDefaultAsync).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo DefaultIfEmpty      = new Func<IQueryable<int>, IQueryable<int>>(global::System.Linq.Queryable.DefaultIfEmpty).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo DefaultIfEmptyValue = new Func<IQueryable<int>, int, IQueryable<int>>(global::System.Linq.Queryable.DefaultIfEmpty).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo OfType               = new Func<IQueryable, IQueryable<double>>(global::System.Linq.Queryable.OfType<double>).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo SelectManySimple     = new Func<IQueryable<int>, Expression<Func<int, IEnumerable<int>>>, IQueryable<int>>(global::System.Linq.Queryable.SelectMany).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SelectManyProjection = new Func<IQueryable<int>, Expression<Func<int, IEnumerable<int>>>, Expression<Func<int, int, int>>, IQueryable<int>>(global::System.Linq.Queryable.SelectMany).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Join      = new Func<IQueryable<LW1>, IEnumerable<LW2>, Expression<Func<LW1, int>>, Expression<Func<LW2, int>>, Expression<Func<LW1, LW2, LW2>>, IQueryable<LW2>>(global::System.Linq.Queryable.Join).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo GroupJoin = new Func<IQueryable<LW1>, IEnumerable<LW2>, Expression<Func<LW1, int>>, Expression<Func<LW2, int>>, Expression<Func<LW1, IEnumerable<LW2>, IEnumerable<LW2>>>, IQueryable<IEnumerable<LW2>>>(global::System.Linq.Queryable.GroupJoin).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Distinct    = new Func<IQueryable<int>, IQueryable<int>>(global::System.Linq.Queryable.Distinct).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Union       = new Func<IQueryable<int>, IEnumerable<int>, IQueryable<int>>(global::System.Linq.Queryable.Union).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Concat      = new Func<IQueryable<int>, IEnumerable<int>, IQueryable<int>>(global::System.Linq.Queryable.Concat).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Except      = new Func<IQueryable<int>, IEnumerable<int>, IQueryable<int>>(global::System.Linq.Queryable.Except).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo Intersect   = new Func<IQueryable<int>, IEnumerable<int>, IQueryable<int>>(global::System.Linq.Queryable.Intersect).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo OrderBy            = new Func<IQueryable<int>, Expression<Func<int, int>>, IOrderedQueryable<int>>(global::System.Linq.Queryable.OrderBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo OrderByDescending  = new Func<IQueryable<int>, Expression<Func<int, int>>, IOrderedQueryable<int>>(global::System.Linq.Queryable.OrderByDescending).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ThenBy             = new Func<IOrderedQueryable<int>, Expression<Func<int, int>>, IOrderedQueryable<int>>(global::System.Linq.Queryable.ThenBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ThenByDescending   = new Func<IOrderedQueryable<int>, Expression<Func<int, int>>, IOrderedQueryable<int>>(global::System.Linq.Queryable.ThenByDescending).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo GroupBy            = new Func<IQueryable<int>, Expression<Func<int, int>>, IQueryable<IGrouping<int, int>>>(global::System.Linq.Queryable.GroupBy).Method.GetGenericMethodDefinition();

#if NET8_0_OR_GREATER
			public static readonly MethodInfo DistinctBy  = new Func<IQueryable<int>, Expression<Func<int, int>>, IQueryable<int>>(global::System.Linq.Queryable.DistinctBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo MinBy       = new Func<IQueryable<int>, Expression<Func<int, int>>, int>(global::System.Linq.Queryable.MinBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo MaxBy       = new Func<IQueryable<int>, Expression<Func<int, int>>, int>(global::System.Linq.Queryable.MaxBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo UnionBy     = new Func<IQueryable<int>, IEnumerable<int>, Expression<Func<int, int>>, IQueryable<int>>(global::System.Linq.Queryable.UnionBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ExceptBy    = new Func<IQueryable<int>, IEnumerable<int>, Expression<Func<int, int>>, IQueryable<int>>(global::System.Linq.Queryable.ExceptBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo IntersectBy = new Func<IQueryable<int>, IEnumerable<int>, Expression<Func<int, int>>, IQueryable<int>>(global::System.Linq.Queryable.IntersectBy).Method.GetGenericMethodDefinition();
#endif

#if NET9_0_OR_GREATER
			public static readonly MethodInfo Index   = new Func<IQueryable<int>, IQueryable<(int Index, int Item)>>(global::System.Linq.Queryable.Index).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo CountBy = new Func<IQueryable<int>, Expression<Func<int, int>>, IEqualityComparer<int>?, IQueryable<KeyValuePair<int, int>>>(global::System.Linq.Queryable.CountBy).Method.GetGenericMethodDefinition();
#endif

#if NET10_0_OR_GREATER
			public static readonly MethodInfo LeftJoin    = new Func<IQueryable<LW1>, IEnumerable<LW2>, Expression<Func<LW1, int>>, Expression<Func<LW2, int>>, Expression<Func<LW1, LW2?, LW2>>, IQueryable<LW2>>(global::System.Linq.Queryable.LeftJoin).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo RightJoin   = new Func<IQueryable<LW1>, IEnumerable<LW2>, Expression<Func<LW1, int>>, Expression<Func<LW2, int>>, Expression<Func<LW1?, LW2, LW2>>, IQueryable<LW2>>(global::System.Linq.Queryable.RightJoin).Method.GetGenericMethodDefinition();
#endif
		}

		public static class LinqToDB
		{
			internal static readonly MethodInfo EvaluateExpression = new Func<Expression?, object?>(ExpressionEvaluator.EvaluateExpression).Method;

			public static readonly MethodInfo GetTable = new Func<IDataContext, ITable<object>>(DataExtensions.GetTable<object>).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo LoadWithAsTable = new Func<ITable<LW1>, Expression<Func<LW1, object?>>, ITable<LW1>>(LinqExtensions.LoadWithAsTable).Method.GetGenericMethodDefinition();

			internal static readonly MethodInfo DisableFilterInternal = new Func<IQueryable<object>, IQueryable<object>>(LinqInternalExtensions.DisableFilterInternal).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo ApplyModifierInternal = new Func<IQueryable<object>, TranslationModifier, IQueryable<object>>(LinqInternalExtensions.ApplyModifierInternal).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo LoadWith              = new Func<IQueryable<LW1>, Expression<Func<LW1, LW2?>>, ILoadWithQueryable<LW1, LW2>>(LinqExtensions.LoadWith).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo LoadWithSingleFilter  = new Func<IQueryable<LW1>, Expression<Func<LW1, LW2?>>, Expression<Func<IQueryable<LW2>, IQueryable<LW2>>>, ILoadWithQueryable<LW1, LW2>>(LinqExtensions.LoadWith).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo LoadWithManyFilter    = new Func<IQueryable<LW1>, Expression<Func<LW1, IEnumerable<LW2>?>>, Expression<Func<IQueryable<LW2>, IQueryable<LW2>>>, ILoadWithQueryable<LW1, LW2>>(LinqExtensions.LoadWith).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo WithUnionLoadStrategyQueryable     = new Func<IQueryable<LW1>, IQueryable<LW1>>(LinqExtensions.WithUnionLoadStrategy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo WithSeparateLoadStrategyQueryable  = new Func<IQueryable<LW1>, IQueryable<LW1>>(LinqExtensions.WithSeparateLoadStrategy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo WithKeyedLoadStrategyQueryable     = new Func<IQueryable<LW1>, IQueryable<LW1>>(LinqExtensions.WithKeyedLoadStrategy).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo ThenLoadFromSingle             = new Func<ILoadWithQueryable<LW1, LW2>, Expression<Func<LW2, LW3?>>, ILoadWithQueryable<LW1, LW3>>(LinqExtensions.ThenLoad).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ThenLoadFromMany               = new Func<ILoadWithQueryable<LW1, IEnumerable<LW2>>, Expression<Func<LW2, LW3?>>, ILoadWithQueryable<LW1, LW3>>(LinqExtensions.ThenLoad).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo ThenLoadFromSingleSingleFilter = new Func<ILoadWithQueryable<LW1, LW2>, Expression<Func<LW2, LW3?>>, Expression<Func<IQueryable<LW3>, IQueryable<LW3>>>, ILoadWithQueryable<LW1, LW3>>(LinqExtensions.ThenLoad).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ThenLoadFromSingleManyFilter   = new Func<ILoadWithQueryable<LW1, LW2>, Expression<Func<LW2, IEnumerable<LW3>?>>, Expression<Func<IQueryable<LW3>, IQueryable<LW3>>>, ILoadWithQueryable<LW1, LW3>>(LinqExtensions.ThenLoad).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ThenLoadFromManySingleFilter   = new Func<ILoadWithQueryable<LW1, IEnumerable<LW2>>, Expression<Func<LW2, LW3?>>, Expression<Func<IQueryable<LW3>, IQueryable<LW3>>>, ILoadWithQueryable<LW1, LW3>>(LinqExtensions.ThenLoad).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo ThenLoadFromManyManyFilter     = new Func<ILoadWithQueryable<LW1, IEnumerable<LW2>>, Expression<Func<LW2, IEnumerable<LW3>>>, Expression<Func<IQueryable<LW3>, IQueryable<LW3>>>, ILoadWithQueryable<LW1, LW3>>(LinqExtensions.ThenLoad).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo ElementAtLambda = new Func<IQueryable<LW1>, Expression<Func<int>>, LW1>(LinqExtensions.ElementAt).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SkipLambda      = new Func<IQueryable<LW1>, Expression<Func<int>>, IQueryable<LW1>>(LinqExtensions.Skip).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo RemoveOrderBy             = new Func<IQueryable<object>, IQueryable<object>>(LinqExtensions.RemoveOrderBy).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo IgnoreFilters             = new Func<IQueryable<object>, Type[], IQueryable<object>>(LinqExtensions.IgnoreFilters).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo IgnoreFiltersByKey        = new Func<IQueryable<object>, IEnumerable<string>, Type[], IQueryable<object>>(LinqExtensions.IgnoreFilters).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo DisableGuard              = new Func<IQueryable<IGrouping<int, object>>, IQueryable<IGrouping<int, object>>>(LinqExtensions.DisableGuard).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo InlineParameters          = new Func<IQueryable<object>, IQueryable<object>>(LinqExtensions.InlineParameters).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo Select     = new Func<IDataContext, Expression<Func<int>>, int>(LinqExtensions.Select).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo QueryBatch = new Func<IDataContext, Expression<Func<int>>, int>(LinqExtensions.QueryBatch).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo AsQueryable           = new Func<IEnumerable<object>, IDataContext, IQueryable<object>>(LinqExtensions.AsQueryable).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo AsQueryableConfigured = new Func<IEnumerable<object>, IDataContext, Expression<Func<IAsQueryableBuilder<object>, IAsQueryableExceptBuilder<object>>>, IQueryable<object>>(LinqExtensions.AsQueryable).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo AsSubQuery            = new Func<IQueryable<object>, IQueryable<object>>(LinqExtensions.AsSubQuery).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo TagQuery = new Func<IQueryable<object>, string, IQueryable<object>>(LinqExtensions.TagQuery).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo JoinTypePredicateSelector = new Func<IQueryable<object>, IQueryable<object>, SqlJoinType, Expression<Func<object, object, bool>>, Expression<Func<object, object, object>>, IQueryable<object>>(LinqExtensions.Join).Method.GetGenericMethodDefinition();

			public static readonly MethodInfo SqlParameter = new Func<int, int>(global::LinqToDB.Sql.Parameter).Method.GetGenericMethodDefinition();
			public static readonly MethodInfo SqlConstant  = new Func<int, int>(global::LinqToDB.Sql.Constant).Method.GetGenericMethodDefinition();

			#region Internal methods

			internal static readonly MethodInfo LoadWithInternal          = new Func<IQueryable<object>, LoadWithEntity, IQueryable<object>>(LinqInternalExtensions.LoadWithInternal).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo AssociationRecord         = new Func<IQueryable<int>, int>(LinqInternalExtensions.AssociationRecord).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo AssociationOptionalRecord = new Func<IQueryable<int>, int>(LinqInternalExtensions.AssociationOptionalRecord).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo SelectDistinct            = new Func<IQueryable<int>, IQueryable<int>>(LinqInternalExtensions.SelectDistinct).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo AggregateExecute          = new Func<IQueryable<object>, Expression<Func<IEnumerable<object>, int>>, int>(LinqExtensions.AggregateExecute).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo AsCte                     = new Func<IQueryable<int>, IQueryable<int>>(LinqExtensions.AsCte).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo FromSqlFormattable        = new Func<IDataContext, FormattableString, IQueryable<int>>(DataExtensions.FromSql<int>).Method.GetGenericMethodDefinition();
			internal static readonly MethodInfo FromSqlRaw                = new Func<IDataContext, RawSqlString, object?[], IQueryable<int>>(DataExtensions.FromSql<int>).Method.GetGenericMethodDefinition();

			#endregion

			public static class Table
			{
				public static readonly MethodInfo TableID      = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.TableID     (null!));
				public static readonly MethodInfo TableName    = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.TableName   (null!));
				public static readonly MethodInfo SchemaName   = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.SchemaName  (null!));
				public static readonly MethodInfo DatabaseName = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.DatabaseName(null!));
				public static readonly MethodInfo ServerName   = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.ServerName  (null!));
				public static readonly MethodInfo TableOptions = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.TableOptions(global::LinqToDB.TableOptions.NotSet));

				public static readonly MethodInfo With                = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.With(""));
				public static readonly MethodInfo WithTableExpression = MemberHelper.MethodOfGeneric<ITable<int>>(t => t.WithTableExpression(""));

				internal static readonly MethodInfo UseTableDescriptor = MemberHelper.MethodOfGeneric<ITable<object>>(t => t.UseTableDescriptor(null!));
			}

			public static class GroupBy
			{
				public static readonly MethodInfo Rollup       = MemberHelper.MethodOfGeneric<global::LinqToDB.Sql.IGroupBy>(g => g.Rollup<object>(null!));
				public static readonly MethodInfo Cube         = MemberHelper.MethodOfGeneric<global::LinqToDB.Sql.IGroupBy>(g => g.Cube<object>(null!));
				public static readonly MethodInfo GroupingSets = MemberHelper.MethodOfGeneric<global::LinqToDB.Sql.IGroupBy>(g => g.GroupingSets<object>(null!));

				public static readonly MethodInfo Grouping     = MemberHelper.MethodOf(() => global::LinqToDB.Sql.Grouping(null!));
			}

			public static class SqlExt
			{
				public static readonly MethodInfo ToNotNull        = new Func<int?, int>(global::LinqToDB.Sql.ToNotNull).Method.GetGenericMethodDefinition();
				public static readonly MethodInfo ToNotNullable    = new Func<int?, int>(global::LinqToDB.Sql.ToNotNullable).Method.GetGenericMethodDefinition();
				public static readonly MethodInfo Alias            = new Func<int?, string, int?>(global::LinqToDB.Sql.Alias).Method.GetGenericMethodDefinition();
				// don't use MethodOfGeneric here (Sql.Property treatened in special way by it)
				public static readonly MethodInfo Property         = typeof(global::LinqToDB.Sql).GetMethodEx(nameof(global::LinqToDB.Sql.Property))!.GetGenericMethodDefinition();

				internal static readonly MethodInfo ExprFormattable = new Func<FormattableString, int>(global::LinqToDB.Sql.Expr<int>).Method.GetGenericMethodDefinition();
				internal static readonly MethodInfo ExprRaw         = new Func<RawSqlString, object[], int>(global::LinqToDB.Sql.Expr<int>).Method.GetGenericMethodDefinition();
			}

			internal static class PivotCells
			{
				public static readonly MethodInfo Get     = MemberHelper.MethodOfGeneric<global::LinqToDB.PivotCells>(c => c.Get<int>(""));
				public static readonly MethodInfo Indexer = MemberHelper.MethodOf       <global::LinqToDB.PivotCells>(c => c[""]);
			}

			public static class Update
			{
				public static readonly MethodInfo UpdateUpdatable             = MemberHelper.MethodOfGeneric<IUpdatable<LW1>>(u => u.Update());
				public static readonly MethodInfo UpdateUpdatableAsync        = MemberHelper.MethodOfGeneric<IUpdatable<LW1>>(u => u.UpdateAsync(default));

				public static readonly MethodInfo UpdateSetter                = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, LW1>> s) => q.Update(s));
				public static readonly MethodInfo UpdateSetterAsync           = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, LW1>> s) => q.UpdateAsync(s, default));
				public static readonly MethodInfo UpdatePredicateSetter       = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, bool>> p, Expression<Func<LW1, LW1>> s) => q.Update(p, s));
				public static readonly MethodInfo UpdatePredicateSetterAsync  = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, bool>> p, Expression<Func<LW1, LW1>> s) => q.UpdateAsync(p, s, default));
				// TODO: Remove in v7
				[Obsolete("Use overload with lambda argument for target parameter. API will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
				public static readonly MethodInfo UpdateTarget                = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.Update(t, s));
				// TODO: Remove in v7
				[Obsolete("Use overload with lambda argument for target parameter. API will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
				public static readonly MethodInfo UpdateTargetAsync           = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.UpdateAsync(t, s, default));
				public static readonly MethodInfo UpdateTargetFuncSetter      = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, LW2>> t, Expression<Func<LW1, LW2>> s) => q.Update(t, s));
				public static readonly MethodInfo UpdateTargetFuncSetterAsync = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, LW2>> t, Expression<Func<LW1, LW2>> s) => q.UpdateAsync(t, s, default));

				public static readonly MethodInfo AsUpdatable            = MemberHelper.MethodOfGeneric<IQueryable<int>>(q => q.AsUpdatable());
				public static readonly MethodInfo SetQueryableSetCustom  = MemberHelper.MethodOfGeneric<IQueryable<LW1>>(q => q.Set(e => string.Empty));
				public static readonly MethodInfo SetQueryableExpression = MemberHelper.MethodOfGeneric<IQueryable<LW1>>(q => q.Set(e => e.Value1, () => 1));
				public static readonly MethodInfo SetQueryablePrev       = MemberHelper.MethodOfGeneric<IQueryable<LW1>>(q => q.Set(e => e.Value1, prev => 1));
				public static readonly MethodInfo SetQueryableValue      = MemberHelper.MethodOfGeneric<IQueryable<LW1>>(q => q.Set(e => e.Value1, 1));
				public static readonly MethodInfo SetUpdatableSetCustom  = MemberHelper.MethodOfGeneric<IUpdatable<LW1>>(q => q.Set(e => string.Empty));
				public static readonly MethodInfo SetUpdatableExpression = MemberHelper.MethodOfGeneric<IUpdatable<LW1>>(q => q.Set(e => e.Value1, () => 1));
				public static readonly MethodInfo SetUpdatablePrev       = MemberHelper.MethodOfGeneric<IUpdatable<LW1>>(q => q.Set(e => e.Value1, prev => 1));
				public static readonly MethodInfo SetUpdatableValue      = MemberHelper.MethodOfGeneric<IUpdatable<LW1>>(q => q.Set(e => e.Value1, 1));
			}

			public static class Insert
			{
				public static class FromQuery
				{
					public static readonly MethodInfo Into        = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t) => q.Into(t));

					public static readonly MethodInfo Insert      = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.Insert(t, s));
					public static readonly MethodInfo InsertAsync = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertAsync(t, s, default));

					public static readonly MethodInfo InsertWithIdentity             = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithIdentity(t, s));
					public static readonly MethodInfo InsertWithIdentityAsync        = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithIdentityAsync(t, s, default));
					public static readonly MethodInfo InsertWithInt32Identity        = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithInt32Identity(t, s));
					public static readonly MethodInfo InsertWithInt32IdentityAsync   = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithInt32IdentityAsync(t, s, default));
					public static readonly MethodInfo InsertWithInt64Identity        = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithInt64Identity(t, s));
					public static readonly MethodInfo InsertWithInt64IdentityAsync   = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithInt64IdentityAsync(t, s, default));
					public static readonly MethodInfo InsertWithDecimalIdentity      = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithDecimalIdentity(t, s));
					public static readonly MethodInfo InsertWithDecimalIdentityAsync = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t, Expression<Func<LW1, LW2>> s) => q.InsertWithDecimalIdentityAsync(t, s, default));
				}

				public static class FromDataContext
				{
					public static readonly MethodInfo Into        = MemberHelper.MethodOfGeneric((IDataContext dc, ITable<LW1> t) => dc.Into(t));

					public static readonly MethodInfo Insert      = MemberHelper.MethodOfGeneric((IDataContext dc, LW1 o) => dc.Insert     (o, "tn", "db", "sch", "srv", TableOptions.NotSet));
					public static readonly MethodInfo InsertAsync = MemberHelper.MethodOfGeneric((IDataContext dc, LW1 o) => dc.InsertAsync(o, "tn", "db", "sch", "srv", TableOptions.NotSet, default));
				}

				public static class FromTable
				{
					public static readonly MethodInfo AsValueInsertable = MemberHelper.MethodOfGeneric<ITable<LW1>>(q => q.AsValueInsertable());

					public static readonly MethodInfo Value             = MemberHelper.MethodOfGeneric<ITable<LW1>>(q => q.Value(e => e.Value1, 1));
					public static readonly MethodInfo ValueExpression   = MemberHelper.MethodOfGeneric<ITable<LW1>>(q => q.Value(e => e.Value1, () => 1));

					public static readonly MethodInfo Insert      = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.Insert(s));
					public static readonly MethodInfo InsertAsync = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertAsync(s, default));

					public static readonly MethodInfo InsertWithIdentity             = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithIdentity(s));
					public static readonly MethodInfo InsertWithIdentityAsync        = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithIdentityAsync(s, default));
					public static readonly MethodInfo InsertWithInt32Identity        = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithInt32Identity(s));
					public static readonly MethodInfo InsertWithInt32IdentityAsync   = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithInt32IdentityAsync(s, default));
					public static readonly MethodInfo InsertWithInt64Identity        = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithInt64Identity(s));
					public static readonly MethodInfo InsertWithInt64IdentityAsync   = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithInt64IdentityAsync(s, default));
					public static readonly MethodInfo InsertWithDecimalIdentity      = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithDecimalIdentity(s));
					public static readonly MethodInfo InsertWithDecimalIdentityAsync = MemberHelper.MethodOfGeneric((ITable<LW1> t, Expression<Func<LW1>> s) => t.InsertWithDecimalIdentityAsync(s, default));
				}

				public static class FromValueInsertable
				{
					public static readonly MethodInfo Value           = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(q => q.Value(e => e.Value1, 1));
					public static readonly MethodInfo ValueExpression = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(q => q.Value(e => e.Value1, () => 1));

					public static readonly MethodInfo Insert          = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.Insert());
					public static readonly MethodInfo InsertAsync     = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertAsync(default));

					public static readonly MethodInfo InsertWithIdentity             = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithIdentity());
					public static readonly MethodInfo InsertWithIdentityAsync        = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithIdentityAsync(default));
					public static readonly MethodInfo InsertWithInt32Identity        = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithInt32Identity());
					public static readonly MethodInfo InsertWithInt32IdentityAsync   = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithInt32IdentityAsync(default));
					public static readonly MethodInfo InsertWithInt64Identity        = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithInt64Identity());
					public static readonly MethodInfo InsertWithInt64IdentityAsync   = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithInt64IdentityAsync(default));
					public static readonly MethodInfo InsertWithDecimalIdentity      = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithDecimalIdentity());
					public static readonly MethodInfo InsertWithDecimalIdentityAsync = MemberHelper.MethodOfGeneric<IValueInsertable<LW1>>(i => i.InsertWithDecimalIdentityAsync(default));
				}

				public static class FromSelectInsertable
				{
					public static readonly MethodInfo Value                 = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(q => q.Value(e => e.Value2, 1));
					public static readonly MethodInfo ValueExpression       = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(q => q.Value(e => e.Value2, () => 1));
					public static readonly MethodInfo ValueSourceExpression = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(q => q.Value(t => t.Value2, s => s.Value1));

					public static readonly MethodInfo Insert      = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(q => q.Insert());
					public static readonly MethodInfo InsertAsync = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(q => q.InsertAsync(default));

					public static readonly MethodInfo InsertWithIdentity             = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithIdentity());
					public static readonly MethodInfo InsertWithIdentityAsync        = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithIdentityAsync(default));
					public static readonly MethodInfo InsertWithInt32Identity        = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithInt32Identity());
					public static readonly MethodInfo InsertWithInt32IdentityAsync   = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithInt32IdentityAsync(default));
					public static readonly MethodInfo InsertWithInt64Identity        = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithInt64Identity());
					public static readonly MethodInfo InsertWithInt64IdentityAsync   = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithInt64IdentityAsync(default));
					public static readonly MethodInfo InsertWithDecimalIdentity      = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithDecimalIdentity());
					public static readonly MethodInfo InsertWithDecimalIdentityAsync = MemberHelper.MethodOfGeneric<ISelectInsertable<LW1, LW2>>(i => i.InsertWithDecimalIdentityAsync(default));
				}
			}

			public static class Delete
			{
				public static readonly MethodInfo DeleteQueryable               = MemberHelper.MethodOfGeneric<IQueryable<LW1>>(q => q.Delete());
				public static readonly MethodInfo DeleteQueryableAsync          = MemberHelper.MethodOfGeneric<IQueryable<LW1>>(dc => dc.DeleteAsync(default));
				public static readonly MethodInfo DeleteQueryablePredicate      = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, bool>> p) => q.Delete(p));
				public static readonly MethodInfo DeleteQueryablePredicateAsync = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, Expression<Func<LW1, bool>> p) => q.DeleteAsync(p, default));
			}

			public static class Merge
			{
				public static readonly MethodInfo MergeMethodInfo1                          = MemberHelper.MethodOfGeneric<ITable<LW1>>(q => q.Merge(string.Empty));
				public static readonly MethodInfo MergeMethodInfo2                          = MemberHelper.MethodOfGeneric<IQueryable<LW1>>(q => q.Merge());
				public static readonly MethodInfo MergeIntoMethodInfo1                      = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, ITable<LW2> t) => q.MergeInto(t, string.Empty));
				public static readonly MethodInfo MergeIntoMethodInfo2                      = MemberHelper.MethodOfGeneric((IQueryable<LW1> q, IQueryable<LW2> t) => q.MergeInto(t));
				public static readonly MethodInfo UsingMethodInfo1                          = MemberHelper.MethodOfGeneric((IMergeableUsing<LW1> q, IQueryable<LW2> t) => q.Using(t));
				public static readonly MethodInfo UsingMethodInfo2                          = MemberHelper.MethodOfGeneric((IMergeableUsing<LW1> q, IEnumerable<LW2> t) => q.Using(t));
				public static readonly MethodInfo UsingTargetMethodInfo                     = MemberHelper.MethodOfGeneric<IMergeableUsing<LW1>>(q => q.UsingTarget());
				public static readonly MethodInfo OnMethodInfo1                             = MemberHelper.MethodOfGeneric((IMergeableOn<LW1, LW2> q, Expression<Func<LW1, int>> p, Expression<Func<LW2, int>> s) => q.On(p, s));
				public static readonly MethodInfo OnMethodInfo2                             = MemberHelper.MethodOfGeneric((IMergeableOn<LW1, LW2> q, Expression<Func<LW1, LW2, bool>> p) => q.On(p));
				public static readonly MethodInfo OnTargetKeyMethodInfo                     = MemberHelper.MethodOfGeneric<IMergeableOn<LW1, LW1>>(q => q.OnTargetKey());
				public static readonly MethodInfo InsertWhenNotMatchedAndMethodInfo         = MemberHelper.MethodOfGeneric((IMergeable<LW1, LW2> q, Expression<Func<LW2, bool>> p, Expression<Func<LW2, LW1>> s) => q.InsertWhenNotMatchedAnd(p, s));
				public static readonly MethodInfo UpdateWhenMatchedAndMethodInfo            = MemberHelper.MethodOfGeneric((IMergeable<LW1, LW2> q, Expression<Func<LW1, LW2, bool>> p, Expression<Func<LW1, LW2, LW1>> s) => q.UpdateWhenMatchedAnd(p, s));
				public static readonly MethodInfo UpdateWhenMatchedAndThenDeleteMethodInfo  = MemberHelper.MethodOfGeneric((IMergeable<LW1, LW2> q, Expression<Func<LW1, LW2, bool>> p, Expression<Func<LW1, LW2, LW1>> s, Expression<Func<LW1, LW2, bool>> d) => q.UpdateWhenMatchedAndThenDelete(p, s, d));
				public static readonly MethodInfo DeleteWhenMatchedAndMethodInfo            = MemberHelper.MethodOfGeneric((IMergeable<LW1, LW2> q, Expression<Func<LW1, LW2, bool>> p) => q.DeleteWhenMatchedAnd(p));
				public static readonly MethodInfo UpdateWhenNotMatchedBySourceAndMethodInfo = MemberHelper.MethodOfGeneric((IMergeable<LW1, LW2> q, Expression<Func<LW1, bool>> p, Expression<Func<LW1, LW1>> s) => q.UpdateWhenNotMatchedBySourceAnd(p, s));
				public static readonly MethodInfo DeleteWhenNotMatchedBySourceAndMethodInfo = MemberHelper.MethodOfGeneric((IMergeable<LW1, LW2> q, Expression<Func<LW1, bool>> p) => q.DeleteWhenNotMatchedBySourceAnd(p));

				public static readonly MethodInfo ExecuteMergeMethodInfo    = MemberHelper.MethodOfGeneric<IMergeable<LW1, LW2>>(q => q.Merge());
				public static readonly MethodInfo MergeWithOutput           = MemberHelper.MethodOfGeneric<IMergeable<LW1, LW2>>(q => q.MergeWithOutput((_, _, _) => 0));
				public static readonly MethodInfo MergeWithOutputSource     = MemberHelper.MethodOfGeneric<IMergeable<LW1, LW2>>(q => q.MergeWithOutput((_, _, _, _) => 0));
				public static readonly MethodInfo MergeWithOutputInto       = MemberHelper.MethodOfGeneric<IMergeable<LW1, LW2>>(q => q.MergeWithOutputInto(null!, (_, _, _) => 0));
				public static readonly MethodInfo MergeWithOutputIntoSource = MemberHelper.MethodOfGeneric<IMergeable<LW1, LW2>>(q => q.MergeWithOutputInto(null!, (_, _, _,_) => 0));
			}

			public static class MultiInsert
			{
				// Sadly member names must be different from their englobing type, this actually is `.MultiInsert()`
				public static readonly MethodInfo Begin       = typeof(MultiInsertExtensions).GetMethod(nameof(MultiInsertExtensions.MultiInsert))!;
				public static readonly MethodInfo Into        = typeof(MultiInsertExtensions).GetMethod(nameof(MultiInsertExtensions.Into))!;
				public static readonly MethodInfo When        = typeof(MultiInsertExtensions).GetMethod(nameof(MultiInsertExtensions.When))!;
				public static readonly MethodInfo Else        = typeof(MultiInsertExtensions).GetMethod(nameof(MultiInsertExtensions.Else))!;
				public static readonly MethodInfo Insert      = typeof(MultiInsertExtensions).GetMethod(nameof(MultiInsertExtensions.Insert))!;
				public static readonly MethodInfo InsertAll   = typeof(MultiInsertExtensions).GetMethod(nameof(MultiInsertExtensions.InsertAll))!;
				public static readonly MethodInfo InsertFirst = typeof(MultiInsertExtensions).GetMethod(nameof(MultiInsertExtensions.InsertFirst))!;
			}

			public static class Tools
			{
				public static readonly MethodInfo CreateEmptyQuery  = MemberHelper.MethodOfGeneric(() => Common.Tools.CreateEmptyQuery<int>());
			}

			public static class ColumnReader
			{
				public static readonly MethodInfo GetValue              = MemberHelper.MethodOf<ConvertFromDataReaderExpression.ColumnReader>(cr => cr.GetValue(null!, null!));
				public static readonly MethodInfo GetValueSequential    = MemberHelper.MethodOf<ConvertFromDataReaderExpression.ColumnReader>(cr => cr.GetValueSequential(null!, null!, false, null));
				public static readonly MethodInfo GetRawValueSequential = MemberHelper.MethodOf<ConvertFromDataReaderExpression.ColumnReader>(cr => cr.GetRawValueSequential(null!, null!, null!));
				public static readonly MethodInfo RawValuePlaceholder   = MemberHelper.MethodOf(() => ConvertFromDataReaderExpression.ColumnReader.RawValuePlaceholder());
			}

			public static class DataParameter
			{
				public static readonly PropertyInfo DbDataType = MemberHelper.PropertyOf<Data.DataParameter>(dp => dp.DbDataType);
				public static readonly PropertyInfo Value      = MemberHelper.PropertyOf<Data.DataParameter>(dp => dp.Value);
				public static readonly PropertyInfo Name       = MemberHelper.PropertyOf<Data.DataParameter>(dp => dp.Name);

				internal static readonly MethodInfo ClearValue = MemberHelper.MethodOf<Data.DataParameter>(dp => dp.ClearValue(false));
				internal static readonly MethodInfo SetType    = MemberHelper.MethodOf<Data.DataParameter>(dp => dp.SetType(default));
			}

			internal static class Exceptions
			{
				public static readonly MethodInfo DefaultInheritanceMappingException = MemberHelper.MethodOf(() => Linq.Exceptions.DefaultInheritanceMappingException(null!, null!));
			}

			internal static class Sql
			{
				public static readonly ConstructorInfo SqlParameterConstructor = MemberHelper.ConstructorOf(() => new SqlParameter(default(DbDataType), default(string), null));
				public static readonly ConstructorInfo SqlValueConstructor     = MemberHelper.ConstructorOf(() => new SqlValue    (default(DbDataType), null));
			}
		}

		internal sealed class SqlServer
		{
			public static readonly MethodInfo ConvertStringToSql = typeof(SqlServerMappingSchema).GetMethod(nameof(SqlServerMappingSchema.ConvertStringToSql), BindingFlags.Static | BindingFlags.NonPublic)!;
		}

		#region Method definition helper classes

		#pragma warning disable 649

		abstract class LW1
		{
			public int   Value1;

			public LW2   Single2 = null!;
			public LW2[] Many2   = null!;
		}

		abstract class LW2
		{
			public int   Value2;

			public LW3   Single3 = null!;
			public LW3[] Many3   = null!;

		}

		abstract class LW3
		{
			public int Value3;
		}

		#pragma warning restore 649

		#endregion

	}
}
