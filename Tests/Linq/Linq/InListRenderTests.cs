using System;
using System.Diagnostics;
using System.Linq;
using System.Text;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	/// <summary>
	/// IN lists over a collection parameter, rendered offline from a hand-built statement: the cost of a list is
	/// linear in its items however large the tested expression is.
	/// </summary>
	[TestFixture]
	public class InListRenderTests : TestBase
	{
		sealed class InListRow
		{
			[Column] public decimal Amount { get; set; }
			[Column] public int?    Value  { get; set; }
		}

		static DataConnection Offline(string provider) => provider switch
		{
			"SQLite" => new DataConnection(new DataOptions().UseSQLite("Data Source=offline")),
			"Ydb"    => new DataConnection(new DataOptions().UseYdb("Endpoint=grpc://offline:2136;Database=/local")),
			_        => throw new ArgumentOutOfRangeException(nameof(provider)),
		};

		static string Render(IDataProvider provider, DataOptions options, SelectQuery query)
		{
			var stringBuilder = new StringBuilder();
			var sqlOptimizer  = provider.GetSqlOptimizer(options);

			var optimizationContext = new OptimizationContext(
				new EvaluationContext(),
				options,
				provider.SqlProviderFlags,
				provider.MappingSchema,
				new SqlExpressionOptimizerVisitor(false),
				sqlOptimizer.CreateConvertVisitor(false),
				sqlOptimizer.CreateSqlExpressionFactory(provider.MappingSchema, options),
				false,
				static () => NoopQueryParametersNormalizer.Instance);

			provider.CreateSqlBuilder(provider.MappingSchema, options)
				.BuildSql(new SqlSelectStatement(query), stringBuilder, optimizationContext, new AliasesContext(), null, 0);

			return stringBuilder.ToString();
		}

		// a balanced decimal sum of `leaves` RANDOM() calls: no column descriptor anywhere, and nothing to fold
		static ISqlExpression DecimalTree(int leaves)
		{
			if (leaves == 1)
				return new SqlFunction(new DbDataType(typeof(decimal)), "RANDOM");

			var left = leaves / 2;

			return new SqlBinaryExpression(typeof(decimal), DecimalTree(left), "+", DecimalTree(leaves - left), Precedence.Additive);
		}

		static SelectQuery InListQuery(Func<SqlTable, ISqlExpression> tested, object values)
		{
			var table = new SqlTable(new MappingSchema().GetEntityDescriptor(typeof(InListRow)));
			var query = new SelectQuery();

			query.From.Table(table);
			query.Select.Add(table.FindFieldByMemberName(nameof(InListRow.Value))!);
			query.Where.SearchCondition.Predicates.Add(
				new SqlPredicate.InList(tested(table), null, false, new SqlParameter(new DbDataType(values.GetType()), "list", values)));

			return query;
		}

		static ISqlExpression ValueColumn(SqlTable table) => table.FindFieldByMemberName(nameof(InListRow.Value))!;

		static TimeSpan TimeRender(string providerName, SelectQuery query)
		{
			using var db = Offline(providerName);

			// the first render pays for setup, which is not what is timed
			Render(db.DataProvider, db.Options, InListQuery(_ => DecimalTree(1), new[] { 1m }));

			var stopwatch = Stopwatch.StartNew();

			Render(db.DataProvider, db.Options, query);

			return stopwatch.Elapsed;
		}

		// the fastest of three renders, each on a collected heap: the machine's other load only ever adds time, and a heap
		// left large by the tests before (measured: the ratio rose from 3.7 alone to 14 after the remote validator tests)
		// adds collections to the larger render
		static TimeSpan FastestRender(string providerName, Func<SelectQuery> query)
		{
			var fastest = TimeSpan.MaxValue;

			for (var i = 0; i < 3; i++)
			{
				var built = query();

				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				var elapsed = TimeRender(providerName, built);

				if (elapsed < fastest)
					fastest = elapsed;
			}

			return fastest;
		}

		// The tested expression is checked for a stored column once per predicate, not once per item.
		[TestCase("SQLite"), SkipCI, Performance]
#if !NETFRAMEWORK
		[TestCase("Ydb")]
#endif
		public void LargeTestedExpressionOverLargeListRendersInLinearTime(string providerName)
		{
			var values = Enumerable.Range(1, 4000).Select(i => (decimal)i).ToArray();

			TimeRender(providerName, InListQuery(_ => DecimalTree(4000), values))
				.ShouldBeLessThan(TimeSpan.FromSeconds(1));
		}

		// YDB strips NULL items from the list before rendering it, in one pass: eight times the items measured 3.7 times
		// the time, a RemoveAt per NULL 32 times. Compared as a ratio of the fastest of three renders at each size, so the
		// machine's load, which stretches both, mostly cancels out.
		// YDB has no .NET Framework client
#if !NETFRAMEWORK
		[Test, NonParallelizable, SkipCI, Performance]
		public void AlternatingNullListRendersInLinearTimeOnYdb()
		{
			static SelectQuery AlternatingNulls(int count) =>
				InListQuery(ValueColumn, Enumerable.Range(0, count).Select(static i => i % 2 == 0 ? (int?)null : i).ToArray());

			var small = FastestRender("Ydb", () => AlternatingNulls(50_000));
			var large = FastestRender("Ydb", () => AlternatingNulls(400_000));

			(large.Ticks / (double)small.Ticks).ShouldBeLessThan(12);
		}

		[Test]
		public void NullItemsAreStrippedOnYdb()
		{
			using var db = Offline("Ydb");

			var sql = Render(db.DataProvider, db.Options, InListQuery(ValueColumn, new int?[] { null, 1, null, 2, 3, null }));

			// three non-null items survive, in order, as Ids0_1..Ids0_3
			sql.ShouldContain("Ids0_3");
			sql.ShouldNotContain("Ids0_4");
		}
#endif
	}
}
