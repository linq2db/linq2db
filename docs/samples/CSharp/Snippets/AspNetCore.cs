using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.Extensions.DependencyInjection;
using LinqToDB.Extensions.Logging;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DocsSamples.Snippets.AspNetCore
{
	static class Program
	{
		static void Run(string[] args)
		{
			// <program>
			var builder          = WebApplication.CreateBuilder(args);
			var connectionString = builder.Configuration.GetConnectionString("Shop")!;

			builder.Services.AddLinqToDBContext<ShopDb>((services, options) => options
				.UseSQLite(connectionString)
				.UseDefaultLogging(services));

			var app = builder.Build();
			// </program>

			// <create>
			// create the table when it doesn't exist yet; a real application uses a migration tool
			using (var scope = app.Services.CreateScope())
			{
				var db = scope.ServiceProvider.GetRequiredService<ShopDb>();

				db.CreateTable<Customer>(tableOptions: TableOptions.CheckExistence);
			}
			// </create>

			// <endpoints>
			app.MapGet("/customers", (ShopDb db)
				=> db.Customers.OrderBy(c => c.Name).ToListAsync());

			app.MapGet("/customers/{id}", async (int id, ShopDb db)
				=> await db.Customers.FirstOrDefaultAsync(c => c.Id == id) is { } customer
					? Results.Ok(customer)
					: Results.NotFound());

			app.MapPost("/customers", async (Customer customer, ShopDb db) =>
			{
				customer.Id = await db.InsertWithInt32IdentityAsync(customer);

				return Results.Created($"/customers/{customer.Id}", customer);
			});

			app.MapPut("/customers/{id}/city", async (int id, string city, ShopDb db) =>
			{
				var count = await db.Customers
					.Where(c => c.Id == id)
					.Set(c => c.City, city)
					.UpdateAsync();

				return count == 0 ? Results.NotFound() : Results.NoContent();
			});

			app.MapDelete("/customers/{id}", (int id, ShopDb db)
				=> db.Customers.Where(c => c.Id == id).DeleteAsync());

			app.Run();
			// </endpoints>
		}
	}

	// <context>
	public class ArchiveDb(DataOptions<ArchiveDb> options) : DataConnection(options.Options)
	{
		public ITable<Order> Orders => this.GetTable<Order>();
	}
	// </context>

	// <service>
	public class Cleanup(IServiceScopeFactory scopes) : BackgroundService
	{
		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
			await using var scope = scopes.CreateAsyncScope();

			var db = scope.ServiceProvider.GetRequiredService<ShopDb>();

			await db.Orders
				.Where(o => o.Status == OrderStatus.Cancelled)
				.DeleteAsync(stoppingToken);
		}
	}
	// </service>
}
