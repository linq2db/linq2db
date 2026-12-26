using System;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Interceptors;

namespace DocsSamples.Snippets.Interceptors
{
	// <command>
	/// <summary>Adds a comment to every command, to find it in the logs of the server.</summary>
	public class CommentInterceptor(string comment) : CommandInterceptor
	{
		public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
		{
			command.CommandText = $"/* {comment} */ {command.CommandText}";
			return command;
		}
	}
	// </command>

	// <connection>
	/// <summary>Sets the tenant of a PostgreSQL session, for its row-level security.</summary>
	public class TenantInterceptor(int tenantId) : ConnectionInterceptor
	{
		public override void ConnectionOpened(ConnectionEventData eventData, DbConnection connection)
		{
			using var command = CreateCommand(connection);
			command.ExecuteNonQuery();
		}

		public override async Task ConnectionOpenedAsync(ConnectionEventData eventData, DbConnection connection, CancellationToken cancellationToken)
		{
			await using var command = CreateCommand(connection);
			await command.ExecuteNonQueryAsync(cancellationToken);
		}

		DbCommand CreateCommand(DbConnection connection)
		{
			var command   = connection.CreateCommand();
			var parameter = command.CreateParameter();

			parameter.ParameterName = "tenant";
			parameter.Value         = tenantId.ToString(CultureInfo.InvariantCulture);

			command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
			command.Parameters.Add(parameter);

			return command;
		}
	}
	// </connection>

	// <entity>
	public interface ILoaded
	{
		DateTime LoadedAt { get; set; }
	}

	/// <summary>Sets a property of each object that a query creates.</summary>
	public class LoadedInterceptor : EntityServiceInterceptor
	{
		public override object EntityCreated(EntityCreatedEventData eventData, object entity)
		{
			if (entity is ILoaded loaded)
				loaded.LoadedAt = DateTime.UtcNow;

			return entity;
		}
	}
	// </entity>

	// <exception>
	public class DuplicateException(Exception inner) : Exception("The row already exists.", inner);

	/// <summary>Replaces an exception of SQL Server with one of the application.</summary>
	public class DuplicateInterceptor : ExceptionInterceptor
	{
		public override void ProcessException(ExceptionEventData eventData, Exception exception)
		{
			if (exception is DbException && exception.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
				throw new DuplicateException(exception);
		}
	}
	// </exception>

	static class Use
	{
		static DataOptions Register(string connectionString)
		{
			// <options>
			var options = new DataOptions()
				.UseSqlServer(connectionString)
				.UseInterceptors(
					new CommentInterceptor("shop"),
					new DuplicateInterceptor());
			// </options>

			return options;
		}

		static void Context(ShopDb db)
		{
			// <context>
			var interceptor = new CommentInterceptor("report");

			db.AddInterceptor(interceptor);

			var orders = db.Orders
				.Where(o => o.Status == OrderStatus.New)
				.ToList();

			db.RemoveInterceptor(interceptor);
			// </context>

			_ = orders;
		}

		static void Next(ShopDb db)
		{
			// <next>
			db.OnNextCommandInitialized((_, command) =>
			{
				command.CommandTimeout = 300;
				return command;
			});
			// </next>
		}
	}
}
