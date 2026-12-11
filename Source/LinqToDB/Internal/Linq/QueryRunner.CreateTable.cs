using System;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.Metrics;

namespace LinqToDB.Internal.Linq
{
	static partial class QueryRunner
	{
		static readonly IQueryExpressions EmptyQueryExpressions  = new RuntimeExpressionsContainer(ExpressionInstances.UntypedNull);

		public static class CreateTable<T>
			where T : notnull
		{
			public static ITable<T> Query(
				IDataContext       dataContext,
				EntityDescriptor?  tableDescriptor,
				CreateTableOptions createOptions)
			{
				using var m = ActivityService.Start(ActivityID.CreateTable);

				var sqlTable    = tableDescriptor != null ? new SqlTable(tableDescriptor) : SqlTable.Create<T>(dataContext);
				var createTable = new SqlCreateTableStatement(sqlTable);

				if (createOptions.TableName != null || createOptions.SchemaName != null || createOptions.DatabaseName != null || createOptions.ServerName != null)
				{
					sqlTable.TableName = new(
								  createOptions.TableName    ?? sqlTable.TableName.Name,
						Server  : createOptions.ServerName   ?? sqlTable.TableName.Server,
						Database: createOptions.DatabaseName ?? sqlTable.TableName.Database,
						Schema  : createOptions.SchemaName   ?? sqlTable.TableName.Schema);
				}

				if (createOptions.TableOptions.IsSet()) sqlTable.TableOptions = createOptions.TableOptions;

				createTable.StatementHeader = createOptions.StatementHeader;
				createTable.StatementFooter = createOptions.StatementFooter;
				createTable.DefaultNullable = createOptions.DefaultNullable;

				var query = new Query<int>(dataContext)
				{
					QueryInfo = new QueryInfo { Statement = createTable, },
				};

				SetNonQueryQuery(query);

				query.GetElement(dataContext, EmptyQueryExpressions, null);

				ITable<T> table = new Table<T>(dataContext, tableDescriptor);

				if (sqlTable.TableName.Name     != null) table = table.TableName   (sqlTable.TableName.Name);
				// also a name part that was removed: the table must not go back to the mapped one
				if (!string.Equals(sqlTable.TableName.Server  , table.ServerName  , StringComparison.Ordinal)) table = table.ServerName  (sqlTable.TableName.Server);
				if (!string.Equals(sqlTable.TableName.Database, table.DatabaseName, StringComparison.Ordinal)) table = table.DatabaseName(sqlTable.TableName.Database);
				if (!string.Equals(sqlTable.TableName.Schema  , table.SchemaName  , StringComparison.Ordinal)) table = table.SchemaName  (sqlTable.TableName.Schema);
				if (sqlTable.TableOptions.IsSet()) table = table.TableOptions(sqlTable.TableOptions);

				return table;
			}

			public static async Task<ITable<T>> QueryAsync(
				IDataContext         dataContext,
				TempTableDescriptor? tableDescriptor,
				CreateTableOptions   createOptions,
				CancellationToken    token)
			{
				await using (ActivityService.StartAndConfigureAwait(ActivityID.CreateTableAsync))
				{
					var sqlTable    = tableDescriptor != null ? new SqlTable(tableDescriptor.EntityDescriptor) : SqlTable.Create<T>(dataContext);
					var createTable = new SqlCreateTableStatement(sqlTable);

					if (createOptions.TableName != null || createOptions.SchemaName != null || createOptions.DatabaseName != null || createOptions.ServerName != null)
					{
						sqlTable.TableName = new(
							createOptions.TableName              ?? sqlTable.TableName.Name,
							Server  : createOptions.ServerName   ?? sqlTable.TableName.Server,
							Database: createOptions.DatabaseName ?? sqlTable.TableName.Database,
							Schema  : createOptions.SchemaName   ?? sqlTable.TableName.Schema);
					}

					if (createOptions.TableOptions.IsSet()) sqlTable.TableOptions = createOptions.TableOptions;

					createTable.StatementHeader = createOptions.StatementHeader;
					createTable.StatementFooter = createOptions.StatementFooter;
					createTable.DefaultNullable = createOptions.DefaultNullable;

					var query = new Query<int>(dataContext)
					{
						QueryInfo = new QueryInfo { Statement = createTable, },
					};

					SetNonQueryQuery(query);

					await query.GetElementAsync(dataContext, EmptyQueryExpressions, null, token).ConfigureAwait(false);

					ITable<T> table = new Table<T>(dataContext, tableDescriptor?.EntityDescriptor);

					if (sqlTable.TableName.Name     != null) table = table.TableName   (sqlTable.TableName.Name);
					// also a name part that was removed: the table must not go back to the mapped one
					if (!string.Equals(sqlTable.TableName.Server  , table.ServerName  , StringComparison.Ordinal)) table = table.ServerName  (sqlTable.TableName.Server);
					if (!string.Equals(sqlTable.TableName.Database, table.DatabaseName, StringComparison.Ordinal)) table = table.DatabaseName(sqlTable.TableName.Database);
					if (!string.Equals(sqlTable.TableName.Schema  , table.SchemaName  , StringComparison.Ordinal)) table = table.SchemaName  (sqlTable.TableName.Schema);
					if (sqlTable.TableOptions.IsSet()) table       = table.TableOptions(sqlTable.TableOptions);

					return table;
				}
			}
		}
	}
}
