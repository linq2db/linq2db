using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;

namespace LinqToDB.Internal.DataProvider
{
	static class SqlProviderHelper
	{
		internal static readonly ObjectPool<SqlQueryValidatorVisitor> ValidationVisitorPool = new(() => new SqlQueryValidatorVisitor(), v => v.Cleanup(), 100);

		public static bool IsValidQuery(IQueryElement element, SelectQuery? parentQuery, SqlJoinedTable? fakeJoin, int? columnSubqueryLevel, SqlProviderFlags providerFlags, out string? errorMessage)
		{
			using var visitor = ValidationVisitorPool.Allocate();

			return visitor.Value.IsValidQuery(element, parentQuery, fakeJoin, columnSubqueryLevel, providerFlags, out errorMessage);
		}

		public static bool IsValidUpdateSetter(SelectQuery setterQuery, SelectQuery updateQuery, SqlProviderFlags providerFlags)
		{
			using var visitor = ValidationVisitorPool.Allocate();

			return visitor.Value.IsValidUpdateSetter(setterQuery, updateQuery, providerFlags);
		}

		public static string? GetUnsupportedRowSetterError(SqlSetExpression setter, SqlProviderFlags providerFlags)
		{
			if (setter.Column is not SqlRowExpression)
				return null;

			var supportsUpdate        = providerFlags.RowConstructorSupport.HasFlag(RowFeature.Update);
			var supportsUpdateLiteral = providerFlags.RowConstructorSupport.HasFlag(RowFeature.UpdateLiteral);

			if (!supportsUpdate && (!supportsUpdateLiteral || setter.Expression is SelectQuery))
				return ErrorHelper.Error_SqlRow_in_Update;
			if (!supportsUpdateLiteral && setter.Expression is not SelectQuery)
				return ErrorHelper.Error_SqlRow_in_Update_Value;

			return null;
		}
	}
}
