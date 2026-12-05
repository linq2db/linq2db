using System;
using System.Diagnostics;
using System.Threading;

using LinqToDB;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Infrastructure
{
	[TestFixture]
	public class ParameterDependenceTests : TestBase
	{
		sealed class ChainRow
		{
			[Column] public int Id { get; set; }
		}

		// t.Id + 1 + 1 + ... + 1, left-nested, as a sum built in a loop produces
		static SqlSelectStatement LeftNestedSum(int depth)
		{
			var table = new SqlTable(new MappingSchema().GetEntityDescriptor(typeof(ChainRow)));

			ISqlExpression sum = table.FindFieldByMemberName(nameof(ChainRow.Id))!;

			for (var i = 0; i < depth; i++)
				sum = new SqlBinaryExpression(typeof(int), sum, "+", new SqlValue(1), Precedence.Additive);

			var query = new SelectQuery();

			query.From.Table(table);
			query.Select.Add(sum);

			return new SqlSelectStatement(query);
		}

		// Measures cost only: the chain is deeper than the default thread stack takes through the evaluator, which is a
		// separate limit, so the walk runs on a large-stack thread. The check stays quadratic (one evaluation context per
		// IsMutable call); the bounds separate that from the cubic cost of a fresh context per operand.
		[SkipCI, Performance]
		[TestCase(300,  1)]
		[TestCase(1200, 30)]
		public void LeftNestedConstantSumIsCheckedQuickly(int depth, int seconds)
		{
			var (dependent, elapsed) = CheckLeftNestedSum(depth);

			dependent.ShouldBeFalse();
			elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(seconds));
		}

		[Test]
		public void LeftNestedConstantSumIsNotParameterDependent()
		{
			CheckLeftNestedSum(300).Dependent
				.ShouldBeFalse();
		}

		static (bool Dependent, TimeSpan Elapsed) CheckLeftNestedSum(int depth)
		{
			var provider  = SQLiteTools.GetDataProvider(SQLiteProvider.System);
			var options   = new DataOptions();
			var optimizer = (BasicSqlOptimizer)provider.GetSqlOptimizer(options);
			var statement = LeftNestedSum(depth);

			var        dependent = true;
			var        elapsed   = TimeSpan.Zero;
			Exception? error     = null;

			var thread = new Thread(() =>
			{
				try
				{
					// the first call pays for setup, which is not what is timed
					optimizer.IsParameterDependent(NullabilityContext.NonQuery, provider.MappingSchema, LeftNestedSum(1), options);

					var stopwatch = Stopwatch.StartNew();

					dependent = optimizer.IsParameterDependent(NullabilityContext.NonQuery, provider.MappingSchema, statement, options);

					elapsed = stopwatch.Elapsed;
				}
				catch (Exception ex)
				{
					error = ex;
				}
			}, 64 * 1024 * 1024);

			thread.Start();
			thread.Join();

			error.ShouldBeNull();

			return (dependent, elapsed);
		}
	}
}
