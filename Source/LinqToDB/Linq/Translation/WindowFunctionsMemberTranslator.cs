using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Linq.Translation
{
	public class WindowFunctionsMemberTranslator : MemberTranslatorBase
	{
		// Function support flags — override in provider subclasses
		protected virtual bool IsWindowFunctionsSupported => true;
		protected virtual bool IsPercentRankSupported     => true;
		protected virtual bool IsCumeDistSupported        => true;
		protected virtual bool IsNTileSupported           => true;
		protected virtual bool IsNthValueSupported        => true;
		protected virtual bool IsLeadLagSupported         => true;
		protected virtual bool IsLeadLagDefaultSupported  => true;
		protected virtual bool IsFirstLastValueSupported  => true;
		// Narrower than the flag above: the provider has FIRST_VALUE/LAST_VALUE, but cannot apply them to a boolean
		// value (Informix resolves the frame comparison to a lessthanorequal routine that has no boolean overload).
		protected virtual bool IsFirstLastValueBooleanSupported => true;
		// MIN/MAX over a boolean is rejected by most databases (MAX(bit), max(boolean)), so the flag is folded into 1/0,
		// as the ordinary aggregate does (AggregateFunctionsMemberTranslatorBase.IsMinMaxOverBooleanSupported).
		// A condition written in the call (not a ?: over conditions), and a bool column stored as something other than a
		// boolean, are folded even when this is true.
		protected virtual bool IsMinMaxOverBooleanSupported     => false;
		protected virtual bool IsPercentileContSupported        => true;
		protected virtual bool IsPercentileDiscSupported           => true;
		// PERCENTILE_DISC selects a stored value rather than interpolating, so a boolean sort key is meaningful
		// and accepted almost everywhere. DB2 is the exception: it requires a built-in numeric sort key for both
		// ordered-set aggregates (SQLSTATE 42822), and having a native boolean type it never folds the key.
		protected virtual bool IsPercentileDiscBooleanOrderBySupported => true;
		// Windowed ordered-set form: PERCENTILE_CONT/DISC(f) WITHIN GROUP (ORDER BY k) OVER (PARTITION BY ...). Distinct
		// from the two group flags above — SQL Server and MariaDB support only the windowed form, PostgreSQL only the group form, Oracle both.
		protected virtual bool IsOrderedSetWindowedSupported       => false;
		protected virtual bool IsAggregateWindowFunctionsSupported => true;
		// Statistical aggregate families — default off, enabled per provider; translators emit standard SQL names.
		// IsVarianceSupported gates the explicit STDDEV_POP/STDDEV_SAMP/VAR_POP/VAR_SAMP; IsVarianceBareSupported gates
		// the bare STDDEV/VARIANCE (sample) shorthand, which ClickHouse lacks (it has only the explicit *_POP/*_SAMP).
		protected virtual bool IsVarianceSupported                 => false;
		protected virtual bool IsVarianceBareSupported             => false;
		// IsVarianceSupported gates VAR_POP/VAR_SAMP; IsStdDevSupported gates STDDEV_POP/STDDEV_SAMP and defaults to it, so a
		// provider supporting one family but not the other (Informix: STDDEV_POP/SAMP yes, VAR_POP/SAMP no) overrides just one.
		protected virtual bool IsStdDevSupported                   => IsVarianceSupported;
		protected virtual bool IsCorrelationSupported              => false;
		// IsCovarianceSupported (COVAR_POP/SAMP) defaults to IsCorrelationSupported (CORR); SAP HANA has CORR but no COVAR.
		protected virtual bool IsCovarianceSupported               => IsCorrelationSupported;
		protected virtual bool IsLinearRegressionSupported         => false;
		// MEDIAN(x) OVER (PARTITION BY ...) — native on Oracle/DB2/DuckDB/MariaDB.
		protected virtual bool IsMedianSupported                   => false;
		// Hypothetical-set RANK/DENSE_RANK/PERCENT_RANK/CUME_DIST WITHIN GROUP (ORDER BY ...) — Oracle/PostgreSQL.
		protected virtual bool IsHypotheticalSetSupported          => false;

		// Window clause support flags
		protected virtual bool IsWindowFilterSupported         => false;
		protected virtual bool IsFrameRowsSupported            => true;
		protected virtual bool IsFrameRangeSupported           => true;
		protected virtual bool IsFrameGroupsSupported          => true;
		protected virtual bool IsFrameExclusionSupported       => true;
		protected virtual bool IsKeepSupported                 => false;
		// IGNORE NULLS support is split by function family because some providers (e.g. YDB) support it
		// for FIRST_VALUE/LAST_VALUE/NTH_VALUE but not for LEAD/LAG.
		protected virtual bool IsLeadLagNullTreatmentSupported => false;
		protected virtual bool IsValueNullTreatmentSupported   => false;
		protected virtual bool IsNthValueFromSupported         => false;
		// DISTINCT in a window aggregate (SUM(DISTINCT x) OVER ...) is unsupported by most databases.
		protected virtual bool IsAggregateDistinctSupported    => false;
		// FILTER (WHERE ...) on ordered-set aggregates (PERCENTILE_CONT/DISC WITHIN GROUP). Unlike the OVER-clause
		// FILTER it cannot be CASE-WHEN-emulated (it filters the input set), so it is gated separately. PostgreSQL only.
		protected virtual bool IsOrderedSetFilterSupported     => false;

		public WindowFunctionsMemberTranslator()
		{
			Registration.RegisterMethod(() => Sql.Window.RowNumber(f => f.OrderBy(1)), TranslateRowNumber);
			Registration.RegisterMethod(() => Sql.Window.Rank(f => f.OrderBy(1)), TranslateRank);
			Registration.RegisterMethod(() => Sql.Window.DenseRank(f => f.OrderBy(1)), TranslateDenseRank);
			Registration.RegisterMethod(() => Sql.Window.PercentRank(f => f.OrderBy(1)), TranslatePercentRank);
			Registration.RegisterMethod(() => Sql.Window.CumeDist(f => f.OrderBy(1)), TranslateCumeDist);
			Registration.RegisterMethod(() => Sql.Window.NTile(1, f => f.OrderBy(1)), TranslateNTile);

			Registration.RegisterMethod((IEnumerable<int> g) => g.PercentileCont(0.5, (e, f) => f.OrderBy(e)), TranslatePercentileCont, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.PercentileCont(0.5, (e, f) => f.OrderBy(e)), TranslatePercentileCont, isGenericTypeMatch: true);

			Registration.RegisterMethod((IEnumerable<int> g) => g.PercentileDisc(0.5, (e, f) => f.OrderBy(e)), TranslatePercentileDisc, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.PercentileDisc(0.5, (e, f) => f.OrderBy(e)), TranslatePercentileDisc, isGenericTypeMatch: true);

			// Windowed ordered-set form (PERCENTILE_CONT/DISC(f) WITHIN GROUP (ORDER BY k) OVER (PARTITION BY ...)) — distinct from the group form above.
			Registration.RegisterMethod(() => Sql.Window.PercentileCont(0.5, w => w.OrderBy(1)), TranslatePercentileContWindowed, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.PercentileDisc(0.5, w => w.OrderBy(1)), TranslatePercentileDiscWindowed, isGenericTypeMatch: true);

			Registration.RegisterMethod(() => Sql.Window.Count(f => f.OrderBy(1)), TranslateCount);
			Registration.RegisterMethod(() => Sql.Window.Count(1, f => f.OrderBy(1)), TranslateCount);

			// LongCount is COUNT returning long — same SQL, reuse TranslateCount (it derives the type from methodCall.Type).
			Registration.RegisterMethod(() => Sql.Window.LongCount(f => f.OrderBy(1)), TranslateCount);
			Registration.RegisterMethod(() => Sql.Window.LongCount(1, f => f.OrderBy(1)), TranslateCount);

			Registration.RegisterMethod(() => Sql.Window.Lead(1,    f => f.OrderBy(1)), TranslateLead, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.Lead(1, 1, f => f.OrderBy(1)), TranslateLead, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.Lead(1, 1, 1, f => f.OrderBy(1)), TranslateLead, isGenericTypeMatch: true);

			Registration.RegisterMethod(() => Sql.Window.Lag(1,    f => f.OrderBy(1)), TranslateLag, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.Lag(1, 1, f => f.OrderBy(1)), TranslateLag, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.Lag(1, 1, 1, f => f.OrderBy(1)), TranslateLag, isGenericTypeMatch: true);

			Registration.RegisterMethod(() => Sql.Window.FirstValue(1, f => f.OrderBy(1)), TranslateFirstValue, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.LastValue(1,  f => f.OrderBy(1)), TranslateLastValue, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.NthValue(1, 1L, f => f.OrderBy(1)), TranslateNthValue, isGenericTypeMatch: true);

			RegisterSum();
			RegisterAvg();
			RegisterMin();
			RegisterMax();
			RegisterStatistical();
			RegisterHypotheticalSet();
		}

		void RegisterSum()
		{
			Registration.RegisterMethod(() => Sql.Window.Sum((int)1,        f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((int?)1,       f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((long)1L,      f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((long?)1L,     f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((double)1.0,   f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((double?)1.0,  f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((decimal)1m,   f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((decimal?)1m,  f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((float)1f,     f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((float?)1f,    f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((short)1,      f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((short?)1,     f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((byte)1,       f => f.OrderBy(1)), TranslateSum);
			Registration.RegisterMethod(() => Sql.Window.Sum((byte?)1,      f => f.OrderBy(1)), TranslateSum);
		}

		void RegisterAvg()
		{
			Registration.RegisterMethod(() => Sql.Window.Average((int)1,        f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((int?)1,       f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((long)1L,      f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((long?)1L,     f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((double)1.0,   f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((double?)1.0,  f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((decimal)1m,   f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((decimal?)1m,  f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((float)1f,     f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((float?)1f,    f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((short)1,      f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((short?)1,     f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((byte)1,       f => f.OrderBy(1)), TranslateAverage);
			Registration.RegisterMethod(() => Sql.Window.Average((byte?)1,      f => f.OrderBy(1)), TranslateAverage);
		}

		void RegisterMin()
		{
			Registration.RegisterMethod(() => Sql.Window.Min((int)1,        f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((int?)1,       f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((long)1L,      f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((long?)1L,     f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((double)1.0,   f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((double?)1.0,  f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((decimal)1m,   f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((decimal?)1m,  f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((float)1f,     f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((float?)1f,    f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((short)1,      f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((short?)1,     f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((byte)1,       f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min((byte?)1,      f => f.OrderBy(1)), TranslateMin);
			Registration.RegisterMethod(() => Sql.Window.Min("", f => f.OrderBy(1)), TranslateMin, isGenericTypeMatch: true);
		}

		void RegisterMax()
		{
			Registration.RegisterMethod(() => Sql.Window.Max((int)1,        f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((int?)1,       f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((long)1L,      f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((long?)1L,     f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((double)1.0,   f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((double?)1.0,  f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((decimal)1m,   f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((decimal?)1m,  f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((float)1f,     f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((float?)1f,    f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((short)1,      f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((short?)1,     f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((byte)1,       f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max((byte?)1,      f => f.OrderBy(1)), TranslateMax);
			Registration.RegisterMethod(() => Sql.Window.Max("", f => f.OrderBy(1)), TranslateMax, isGenericTypeMatch: true);
		}

		void RegisterStatistical()
		{
			// Statistical aggregates always return double? regardless of argument type, so a single generic
			// registration each (isGenericTypeMatch) covers every T — no per-type overloads needed.
			Registration.RegisterMethod(() => Sql.Window.StdDev(1.0,     f => f.OrderBy(1)), TranslateStdDev,     isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.StdDevPop(1.0,  f => f.OrderBy(1)), TranslateStdDevPop,  isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.StdDevSamp(1.0, f => f.OrderBy(1)), TranslateStdDevSamp, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.Variance(1.0,   f => f.OrderBy(1)), TranslateVariance,   isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.VarPop(1.0,     f => f.OrderBy(1)), TranslateVarPop,     isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.VarSamp(1.0,    f => f.OrderBy(1)), TranslateVarSamp,    isGenericTypeMatch: true);

			// RATIO_TO_REPORT is not a statistical aggregate; registered here for proximity (native on Oracle/DB2, emulated elsewhere).
			Registration.RegisterMethod(() => Sql.Window.RatioToReport(1.0, f => f.PartitionBy(1)), TranslateRatioToReport, isGenericTypeMatch: true);

			// MEDIAN(x) OVER (PARTITION BY ...) — native on Oracle/DB2/DuckDB/MariaDB; partition-only OVER, no ORDER BY/frame.
			Registration.RegisterMethod(() => Sql.Window.Median(1.0, f => f.PartitionBy(1)), TranslateMedian, isGenericTypeMatch: true);

			Registration.RegisterMethod(() => Sql.Window.CovarPop(1.0, 1.0,      f => f.OrderBy(1)), TranslateCovarPop,      isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.CovarSamp(1.0, 1.0,     f => f.OrderBy(1)), TranslateCovarSamp,     isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.Corr(1.0, 1.0,          f => f.OrderBy(1)), TranslateCorr,          isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrSlope(1.0, 1.0,     f => f.OrderBy(1)), TranslateRegrSlope,     isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrIntercept(1.0, 1.0, f => f.OrderBy(1)), TranslateRegrIntercept, isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrCount(1.0, 1.0,     f => f.OrderBy(1)), TranslateRegrCount,     isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrR2(1.0, 1.0,        f => f.OrderBy(1)), TranslateRegrR2,        isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrAvgX(1.0, 1.0,      f => f.OrderBy(1)), TranslateRegrAvgX,      isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrAvgY(1.0, 1.0,      f => f.OrderBy(1)), TranslateRegrAvgY,      isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrSXX(1.0, 1.0,       f => f.OrderBy(1)), TranslateRegrSXX,       isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrSYY(1.0, 1.0,       f => f.OrderBy(1)), TranslateRegrSYY,       isGenericTypeMatch: true);
			Registration.RegisterMethod(() => Sql.Window.RegrSXY(1.0, 1.0,       f => f.OrderBy(1)), TranslateRegrSXY,       isGenericTypeMatch: true);
		}

		void RegisterHypotheticalSet()
		{
			// Hypothetical-set RANK/DENSE_RANK/PERCENT_RANK/CUME_DIST WITHIN GROUP (ORDER BY ...). Group-form ordered-set
			// aggregates (no OVER); 1-value/1-key and 2-value/2-key arities, IEnumerable + IQueryable, all generic-matched.
			Registration.RegisterMethod((IEnumerable<int> g) => g.Rank(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.Rank(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IEnumerable<int> g) => g.Rank(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.Rank(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalRank, isGenericTypeMatch: true);

			Registration.RegisterMethod((IEnumerable<int> g) => g.DenseRank(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalDenseRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.DenseRank(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalDenseRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IEnumerable<int> g) => g.DenseRank(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalDenseRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.DenseRank(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalDenseRank, isGenericTypeMatch: true);

			Registration.RegisterMethod((IEnumerable<int> g) => g.PercentRank(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalPercentRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.PercentRank(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalPercentRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IEnumerable<int> g) => g.PercentRank(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalPercentRank, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.PercentRank(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalPercentRank, isGenericTypeMatch: true);

			Registration.RegisterMethod((IEnumerable<int> g) => g.CumeDist(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalCumeDist, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.CumeDist(1, (e, f) => f.OrderBy(e)), TranslateHypotheticalCumeDist, isGenericTypeMatch: true);
			Registration.RegisterMethod((IEnumerable<int> g) => g.CumeDist(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalCumeDist, isGenericTypeMatch: true);
			Registration.RegisterMethod((IQueryable<int>  g) => g.CumeDist(1, 1, (e, f) => f.OrderBy(e).ThenBy(e)), TranslateHypotheticalCumeDist, isGenericTypeMatch: true);
		}

		/// <summary>
		/// When <see langword="true"/>, the translated <c>ROW_NUMBER()</c> is wrapped in an explicit <c>CAST</c> to the
		/// result type. Providers whose <c>ROW_NUMBER()</c> does not yield the expected numeric type override this to
		/// opt in (e.g. ClickHouse). Default: <see langword="false"/>.
		/// </summary>
		public virtual bool IsRowNumberNeedsCasting => false;

		public record ArgumentInformation(Expression Expr, Sql.AggregateModifier Modifier);
		public record OrderByInformation(Expression Expr, bool IsDescending, Sql.NullsPosition Nulls);
		public record FrameBoundary(bool IsPreceding, SqlFrameBoundary.FrameBoundaryType BoundaryType, Expression? Offset);

		public class WindowFunctionInformation
		{
			public required ArgumentInformation[]?            Arguments      { get; set; }
			public required Expression[]?                     PartitionBy    { get; set; }
			public required OrderByInformation[]?             OrderBy        { get; set; }
			public required Expression?                       Filter         { get; set; }
			public required SqlFrameClause.FrameTypeKind?     FrameType      { get; set; }
			public required FrameBoundary?                    Start          { get; set; }
			public required FrameBoundary?                    End            { get; set; }
			public required SqlFrameClause.FrameExclusionKind FrameExclusion { get; set; }
			/// <summary>KEEP (DENSE_RANK FIRST/LAST) modifier for the aggregate, or <see langword="null"/> when there is no KEEP clause.</summary>
			public required SqlKeepClause.KeepType?           KeepType       { get; set; }
			/// <summary>ORDER BY keys for the KEEP (DENSE_RANK FIRST/LAST) clause.</summary>
			public required OrderByInformation[]?             KeepOrderBy    { get; set; }
			/// <summary>NULL treatment (RESPECT / IGNORE NULLS) for offset and value functions.</summary>
			public          Sql.Nulls                         NullTreatment  { get; set; }
			/// <summary>FROM FIRST / FROM LAST position for NTH_VALUE.</summary>
			public          Sql.From                          FromPosition   { get; set; }
		}

		static bool TryParseOrderByMethod(MethodCallExpression mc, ref List<OrderByInformation>? list, out Expression? next)
		{
			switch (mc.Method.Name)
			{
				case nameof(WindowFunctionBuilder.IOrderByPart<>.OrderBy):
				case nameof(WindowFunctionBuilder.IOrderByPart<>.OrderByDesc):
				case nameof(WindowFunctionBuilder.IThenOrderPart<>.ThenBy):
				case nameof(WindowFunctionBuilder.IThenOrderPart<>.ThenByDesc):
				{
					var isDesc = mc.Method.Name
						is nameof(WindowFunctionBuilder.IOrderByPart<>.OrderByDesc)
						or nameof(WindowFunctionBuilder.IThenOrderPart<>.ThenByDesc);

					list ??= new();

					// Strip the object-cast the builder's OrderBy(object?) overload introduces (EnsureObject in the
					// legacy converter, or the compiler's boxing on a direct call). A bare column survives either way,
					// but a wrapped scalar subquery — e.g. OrderBy(db.Select(() => "x")) — only translates unwrapped.
					var argument = mc.Arguments[0].UnwrapConvertToObject();
					var nulls    = mc.Arguments.Count == 2
						? (Sql.NullsPosition)mc.Arguments[1].EvaluateExpression()!
						: Sql.NullsPosition.None;

					list.Insert(0, new OrderByInformation(argument, isDesc, nulls));
					next = mc.Object!;
					return true;
				}
			}

			next = null;
			return false;
		}

		protected static bool CollectWindowFunctionInformation(
			ITranslationContext                                 translationContext,
			Type                                                expressionType,
			Expression[]?                                       functionArguments,
			Expression                                          buildBody,
			[NotNullWhen(true)] out  WindowFunctionInformation? functionInfo,
			[NotNullWhen(false)] out SqlErrorExpression?        error)
		{
			functionInfo = null;
			error        = null;

			List<ArgumentInformation>? argumentsList   = null;
			List<Expression>?          partitionByList = null;
			List<OrderByInformation>?  orderByList     = null;
			Expression?                filter          = null;

			SqlFrameClause.FrameTypeKind?     frameType         = null;
			SqlFrameClause.FrameExclusionKind frameExclusion    = SqlFrameClause.FrameExclusionKind.None;
			FrameBoundary?                    endBoundary       = null;
			FrameBoundary?                    startBoundary     = null;
			SqlKeepClause.KeepType?           keepType          = null;
			List<OrderByInformation>?         keepOrderByList   = null;
			Sql.Nulls                         nullTreatment     = Sql.Nulls.None;
			Sql.From                          fromPosition      = Sql.From.None;
			Sql.AggregateModifier             aggregateModifier = Sql.AggregateModifier.None;

			if (functionArguments != null)
			{
				argumentsList ??= new();
				foreach (var argument in functionArguments)
				{
					argumentsList.Add(new(argument, Sql.AggregateModifier.None));
				}
			}

			while (true)
			{
				var current = buildBody;

				if (buildBody is MethodCallExpression mc)
				{
					switch (mc.Method.Name)
					{
						case nameof(WindowFunctionBuilder.IOrderByPart<>.OrderBy):
						case nameof(WindowFunctionBuilder.IOrderByPart<>.OrderByDesc):
						case nameof(WindowFunctionBuilder.IThenOrderPart<>.ThenBy):
						case nameof(WindowFunctionBuilder.IThenOrderPart<>.ThenByDesc):
						{
							_ = TryParseOrderByMethod(mc, ref orderByList, out var next);
							buildBody = next!;
							break;
						}

						case nameof(WindowFunctionBuilder.IPartitionPart<>.PartitionBy):
						{
							partitionByList ??= new();

							if (mc.Arguments[0].NodeType == ExpressionType.NewArrayInit)
							{
								foreach (var argument in ((NewArrayExpression)mc.Arguments[0]).Expressions)
								{
									partitionByList.Add(argument);
								}
							}
							else
							{
								partitionByList.Add(mc.Arguments[0]);
							}

							buildBody = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.IDistinctPart<>.Distinct):
						{
							aggregateModifier = Sql.AggregateModifier.Distinct;
							buildBody = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.IFilterPart<>.Filter):
						{
							filter = mc.Arguments[0];

							buildBody = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.IKeepPart<>.KeepFirst):
						case nameof(WindowFunctionBuilder.IKeepPart<>.KeepLast):
						{
							keepType = string.Equals(mc.Method.Name, nameof(WindowFunctionBuilder.IKeepPart<>.KeepFirst), StringComparison.Ordinal)
								? SqlKeepClause.KeepType.First
								: SqlKeepClause.KeepType.Last;

							// OrderBy collected so far belongs to KEEP, not to the window
							keepOrderByList = orderByList;
							orderByList     = null;

							buildBody = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.INullTreatmentPart<>.IgnoreNulls):
						{
							nullTreatment = Sql.Nulls.Ignore;
							buildBody     = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.INullTreatmentPart<>.RespectNulls):
						{
							nullTreatment = Sql.Nulls.Respect;
							buildBody     = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.IFromPart<>.FromFirst):
						{
							fromPosition = Sql.From.First;
							buildBody    = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.IFromPart<>.FromLast):
						{
							fromPosition = Sql.From.Last;
							buildBody    = mc.Object!;
							break;
						}

						case nameof(WindowFunctionBuilder.IUseWindow<>.UseWindow):
						{
							// Function-level modifiers (Distinct, IgnoreNulls/RespectNulls, FromFirst/FromLast) are chained
							// BEFORE UseWindow and live on mc.Object — apply them here, otherwise switching buildBody to
							// the referenced window definition below would silently drop them.
							var preChain    = mc.Object;
							var keepWalking = true;
							while (keepWalking && preChain is MethodCallExpression preMc)
							{
								switch (preMc.Method.Name)
								{
									case nameof(WindowFunctionBuilder.IDistinctPart<>.Distinct):          aggregateModifier = Sql.AggregateModifier.Distinct; preChain = preMc.Object; break;
									case nameof(WindowFunctionBuilder.INullTreatmentPart<>.IgnoreNulls):  nullTreatment = Sql.Nulls.Ignore;  preChain = preMc.Object; break;
									case nameof(WindowFunctionBuilder.INullTreatmentPart<>.RespectNulls): nullTreatment = Sql.Nulls.Respect; preChain = preMc.Object; break;
									case nameof(WindowFunctionBuilder.IFromPart<>.FromFirst):             fromPosition  = Sql.From.First;    preChain = preMc.Object; break;
									case nameof(WindowFunctionBuilder.IFromPart<>.FromLast):              fromPosition  = Sql.From.Last;     preChain = preMc.Object; break;
									default:                                                              keepWalking   = false;             break;
								}
							}

							buildBody = mc.Arguments[0];
							// A definition written in place, as in a converted Sql.Ext chain, has nothing to expand. Inside a set
							// operation the expansion would not return it.
							var expanded = buildBody is MethodCallExpression { Method.Name: nameof(WindowFunctionBuilder.DefineWindow) }
								? buildBody
								: translationContext.Translate(buildBody, TranslationFlags.Expand);
							if (expanded is MethodCallExpression { Method.Name: nameof(WindowFunctionBuilder.DefineWindow) } mce)
							{
								buildBody = mce.Arguments[1].UnwrapLambda().Body;
							}
							else
							{
								error = translationContext.CreateErrorExpression(buildBody, "Expected window definition", expressionType);
								return false;
							}

							break;
						}

						case nameof(WindowFunctionBuilder.DefineWindow):
						{
							buildBody = mc.Arguments[1];
							break;
						}

						case nameof(WindowFunctionBuilder.IBoundaryPart<>.ValuePreceding):
						case nameof(WindowFunctionBuilder.IBoundaryPart<>.ValueFollowing):
						{
							// Direction is explicit: ValuePreceding => PRECEDING, ValueFollowing => FOLLOWING.
							// Start/end slotting stays positional (first parsed = end, second = start).
							var isPreceding = mc.Method.Name switch
							{
								nameof(WindowFunctionBuilder.IBoundaryPart<>.ValuePreceding) => true,
								_                                                            => false,
							};
							var boundary    = new FrameBoundary(isPreceding, SqlFrameBoundary.FrameBoundaryType.Offset, mc.Arguments[0].UnwrapConvertToObject());
							if (endBoundary == null)
								endBoundary = boundary;
							else
								startBoundary = boundary;

							buildBody = mc.Object ?? buildBody;
							break;
						}

						case nameof(WindowFunctionBuilder.IFramePartFunction.RowsBetweenValues):
						case nameof(WindowFunctionBuilder.IFramePartFunction.RangeBetweenValues):
						case nameof(WindowFunctionBuilder.IFramePartFunction.GroupsBetweenValues):
						{
							// Shortcut: <frame> BETWEEN <preceding> PRECEDING AND <following> FOLLOWING — sets frame type and both boundaries in one call.
							frameType = mc.Method.Name switch
							{
								nameof(WindowFunctionBuilder.IFramePartFunction.GroupsBetweenValues) => SqlFrameClause.FrameTypeKind.Groups,
								nameof(WindowFunctionBuilder.IFramePartFunction.RangeBetweenValues)  => SqlFrameClause.FrameTypeKind.Range,
								_                                                                    => SqlFrameClause.FrameTypeKind.Rows,
							};

							startBoundary = new FrameBoundary(true,  SqlFrameBoundary.FrameBoundaryType.Offset, mc.Arguments[0].UnwrapConvertToObject());
							endBoundary   = new FrameBoundary(false, SqlFrameBoundary.FrameBoundaryType.Offset, mc.Arguments[1].UnwrapConvertToObject());

							buildBody = mc.Object ?? buildBody;
							break;
						}

						case nameof(WindowFunctionBuilder.IDefinedRangeFrameFunction.ExcludeCurrentRow):
						{
							frameExclusion = SqlFrameClause.FrameExclusionKind.CurrentRow;
							buildBody = mc.Object ?? buildBody;
							break;
						}

						case nameof(WindowFunctionBuilder.IDefinedRangeFrameFunction.ExcludeGroup):
						{
							frameExclusion = SqlFrameClause.FrameExclusionKind.Group;
							buildBody = mc.Object ?? buildBody;
							break;
						}

						case nameof(WindowFunctionBuilder.IDefinedRangeFrameFunction.ExcludeTies):
						{
							frameExclusion = SqlFrameClause.FrameExclusionKind.Ties;
							buildBody = mc.Object ?? buildBody;
							break;
						}

					}
				}
				else if (buildBody is MemberExpression me)
				{
					switch (me.Member.Name)
					{
						case nameof(WindowFunctionBuilder.IFramePartFunction.GroupsBetween):
						case nameof(WindowFunctionBuilder.IFramePartFunction.RangeBetween):
						case nameof(WindowFunctionBuilder.IFramePartFunction.RowsBetween):
						{
							switch (me.Member.Name)
							{
								case nameof(WindowFunctionBuilder.IFramePartFunction.GroupsBetween):
									frameType = SqlFrameClause.FrameTypeKind.Groups;
									break;
								case nameof(WindowFunctionBuilder.IFramePartFunction.RangeBetween):
									frameType = SqlFrameClause.FrameTypeKind.Range;
									break;
								case nameof(WindowFunctionBuilder.IFramePartFunction.RowsBetween):
									frameType = SqlFrameClause.FrameTypeKind.Rows;
									break;
								default:
									error = translationContext.CreateErrorExpression(buildBody, $"Unexpected frame type {me.Member.Name}", expressionType);
									return false;
							}

							buildBody = me.Expression ?? buildBody;

							break;
						}

						case nameof(WindowFunctionBuilder.IBoundaryPart<>.CurrentRow):
						{
							var boundary = new FrameBoundary(endBoundary != null, SqlFrameBoundary.FrameBoundaryType.CurrentRow, null);
							if (endBoundary == null)
								endBoundary = boundary;
							else
								startBoundary = boundary;

							buildBody = me.Expression ?? buildBody;
							break;
						}

						case nameof(WindowFunctionBuilder.IBoundaryPart<>.Unbounded):
						{
							var boundary = new FrameBoundary(endBoundary != null, SqlFrameBoundary.FrameBoundaryType.Unbounded, null);
							if (endBoundary == null)
								endBoundary = boundary;
							else
								startBoundary = boundary;

							buildBody = me.Expression ?? buildBody;
							break;
						}

						case nameof(WindowFunctionBuilder.IRangePrecedingPartFunction.And):
						{
							buildBody = me.Expression ?? buildBody;
							break;	
						}
					}
				}

				if (buildBody == current)
				{
					if (current is not ParameterExpression)
					{
						error = translationContext.CreateErrorExpression(buildBody, "Unexpected member.", expressionType);
						return false;
					}

					break;
				}
			}

			if (frameType != null && (startBoundary == null || endBoundary == null))
			{
				error = translationContext.CreateErrorExpression(buildBody, "Expected both start and end boundaries", expressionType);
				return false;
			}

			// .Distinct() applies the DISTINCT modifier to the aggregated argument(s).
			if (aggregateModifier != Sql.AggregateModifier.None && argumentsList != null)
			{
				for (var i = 0; i < argumentsList.Count; i++)
					argumentsList[i] = argumentsList[i] with { Modifier = aggregateModifier };
			}

			functionInfo = new WindowFunctionInformation
			{
				Arguments      = argumentsList?.ToArray(),
				PartitionBy    = partitionByList?.ToArray(),
				OrderBy        = orderByList?.ToArray(),
				Filter         = filter,
				FrameType      = frameType,
				Start          = startBoundary,
				End            = endBoundary,
				FrameExclusion = frameExclusion,
				KeepType       = keepType,
				KeepOrderBy    = keepOrderByList?.ToArray(),
				NullTreatment  = nullTreatment,
				FromPosition   = fromPosition,
			};

			return true;
		}

		protected bool TranslateOrderItems(ISqlExpressionTranslator translator, NullsDefaultOrdering defaultNullsOrdering, bool isNullsOrderingSupported, Type errorType, IEnumerable<OrderByInformation> orderBy, List<SqlWindowOrderItem> orderItems, [NotNullWhen(false)] out SqlErrorExpression? error)
		{
			error = null;
			foreach (var orderItem in orderBy)
			{
				if (!translator.TranslateExpression(orderItem.Expr, out var sql, out error))
				{
					error = error!.WithType(errorType);
					return false;
				}

				// On a provider without native window NULLS ordering, decide whether a CASE emulation key is needed.
				// It is unnecessary — and for a non-nullable key folds to a bare constant (invalid as a window ORDER BY
				// key on SQL Server) — when the key can't be null, or when the requested position already matches the
				// provider's natural NULL placement. NullabilityContext.NonQuery reflects the expression's intrinsic
				// nullability (the query nullability context is not available at translation time).
				if (orderItem.Nulls != Sql.NullsPosition.None && !isNullsOrderingSupported)
				{
					var needsEmulation =
						sql.CanBeNullable(NullabilityContext.NonQuery)
						&& !QueryHelper.MatchesNaturalNullsPosition(defaultNullsOrdering, orderItem.Nulls, orderItem.IsDescending);

					if (needsEmulation)
					{
						// ORDER BY CASE WHEN expr IS NULL THEN 0/1 ELSE 1/0 END, expr
						var nullFirst   = orderItem.Nulls == Sql.NullsPosition.First;
						var isNull      = new SqlSearchCondition().Add(new SqlPredicate.IsNull(sql, false));
						var nullSortVal = new SqlConditionExpression(isNull,
							new SqlValue(nullFirst ? 0 : 1),
							new SqlValue(nullFirst ? 1 : 0));

						orderItems.Add(new SqlWindowOrderItem(nullSortVal, false, Sql.NullsPosition.None));
						orderItems.Add(new SqlWindowOrderItem(sql, orderItem.IsDescending, Sql.NullsPosition.None));
					}
					else
					{
						// Natural ordering already yields the requested position (or the key can't be null) — drop it.
						orderItems.Add(new SqlWindowOrderItem(sql, orderItem.IsDescending, Sql.NullsPosition.None));
					}
				}
				else
				{
					orderItems.Add(new SqlWindowOrderItem(sql, orderItem.IsDescending, orderItem.Nulls));
				}
			}

			return true;
		}

		protected bool TranslatePartitionBy(ISqlExpressionTranslator translator, Type errorType, IEnumerable<Expression> partitionBy, List<ISqlExpression> partitionByItems, [NotNullWhen(false)] out SqlErrorExpression? error)
		{
			error = null;
			foreach (var partition in partitionBy)
			{
				if (!translator.TranslateExpression(partition, out var sql, out error))
				{
					error = error!.WithType(errorType);
					return false;
				}

				partitionByItems.Add(sql);
			}

			return true;
		}

		protected Expression TranslateWindowFunction(
			ITranslationContext                      translationContext,
			MethodCallExpression                     methodCall,
			int?                                     argumentIndex,
			int                                      windowArgument,
			DbDataType                               dbDataType,
			string                                   functionName,
			Action<List<SqlFunctionArgument>, bool>? adjustArguments = null,
			Func<ISqlExpression, ISqlExpression>?    transform       = null)
			=> TranslateWindowFunctionCore(
				translationContext, methodCall,
				argumentIndex == null ? null : [methodCall.Arguments[argumentIndex.Value]],
				windowArgument, dbDataType, functionName, adjustArguments, transform);

		// Shared implementation for single- and multi-argument window functions (was ~120 duplicated lines
		// across TranslateWindowFunction / TranslateWindowFunctionMultiArg).
		Expression TranslateWindowFunctionCore(
			ITranslationContext                      translationContext,
			MethodCallExpression                     methodCall,
			Expression[]?                            functionArguments,
			int                                      windowArgument,
			DbDataType                               dbDataType,
			string                                   functionName,
			Action<List<SqlFunctionArgument>, bool>? adjustArguments,
			Func<ISqlExpression, ISqlExpression>?    transform)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);

			if (!CollectWindowFunctionInformation(
				    translationContext,
				    methodCall.Type,
				    functionArguments,
				    methodCall.Arguments[windowArgument].UnwrapLambda().Body,
				    out var information,
				    out var error))
				return error;

			// Aggregate window functions: providers that don't fully support them (pre-2012 SQL Server) still allow
			// the bare OVER () / OVER (PARTITION BY ...) forms — only ORDER BY / frames inside OVER for an aggregate
			// need 2012+. Reject just the ordered/framed case so COUNT(*) OVER () / SUM(x) OVER (PARTITION BY ...) work.
			if (!IsAggregateWindowFunctionsSupported
				&& functionName is "SUM" or "AVG" or "MIN" or "MAX" or "COUNT"
				&& (information.OrderBy != null || information.FrameType != null))
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_AggregateWindowFunctions, methodCall.Type);

			var                       arguments   = new List<SqlFunctionArgument>();
			List<ISqlExpression>?     partitionBy = null;
			List<SqlWindowOrderItem>? orderItems  = null;
			SqlSearchCondition?       filter      = null;
			SqlFrameClause?           frame       = null;

			if (information.Arguments != null)
			{
				foreach (var argument in information.Arguments)
				{
					// LAG / LEAD answer their default in place of the first argument's value, which is read back through
					// that argument's column, so the default is written in the column's terms.
					using var defaultScope = arguments.Count == 2 && functionName is "LAG" or "LEAD"
						? translationContext.UsingColumnDescriptor(QueryHelper.GetColumnDescriptor(arguments[0].Expression))
						: null;

					var translated = translationContext.Translate(argument.Expr);
					if (translated is not SqlPlaceholderExpression placeholder)
						return SqlErrorExpression.EnsureError(translated, methodCall.Type);
					arguments.Add(new SqlFunctionArgument(placeholder.Sql, argument.Modifier));
				}
			}

			adjustArguments?.Invoke(arguments, information.Filter != null);

			if (information.PartitionBy != null)
			{
				partitionBy ??= new();
				if (!TranslatePartitionBy(translationContext, methodCall.Type, information.PartitionBy, partitionBy, out var partitionError))
					return partitionError;
			}

			if (information.OrderBy != null)
			{
				orderItems ??= new();
				if (!TranslateOrderItems(translationContext, translationContext.ProviderFlags.DefaultNullsOrdering, translationContext.ProviderFlags.IsNullsOrderingSupported, methodCall.Type, information.OrderBy, orderItems, out var orderError))
					return orderError;
			}

			if (information.Filter != null)
			{
				var translated = translationContext.Translate(information.Filter);
				if (translated is not SqlPlaceholderExpression placeholder || placeholder.Sql is not SqlSearchCondition sc)
					return SqlErrorExpression.EnsureError(translated, methodCall.Type);

				if (IsWindowFilterSupported)
				{
					filter = sc;
				}
				else
				{
					// Emulate FILTER (WHERE cond) with CASE WHEN cond THEN arg ELSE NULL END
					var factory = translationContext.ExpressionFactory;
					for (var i = 0; i < arguments.Count; i++)
					{
						var arg      = arguments[i];
						var argType  = QueryHelper.GetDbDataTypeWithoutSchema(arg.Expression);
						var caseExpr = factory.Condition(sc, arg.Expression, factory.Null(argType));
						arguments[i] = new SqlFunctionArgument(caseExpr, arg.Modifier);
					}
				}
			}

			if (information.FrameType != null)
			{
				var frameType = information.FrameType.Value;

				if (frameType == SqlFrameClause.FrameTypeKind.Rows && !IsFrameRowsSupported)
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FrameRows, methodCall.Type);

				if (frameType == SqlFrameClause.FrameTypeKind.Range && !IsFrameRangeSupported)
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FrameRange, methodCall.Type);

				if (frameType == SqlFrameClause.FrameTypeKind.Groups && !IsFrameGroupsSupported)
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FrameGroups, methodCall.Type);

				if (information.FrameExclusion != SqlFrameClause.FrameExclusionKind.None && !IsFrameExclusionSupported)
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FrameExclude, methodCall.Type);

				var start = information.Start;
				var end   = information.End;

				if (start == null || end == null)
					throw new InvalidOperationException("Expected both start and end boundaries");

				var hasValueOffset = start.BoundaryType == SqlFrameBoundary.FrameBoundaryType.Offset || end.BoundaryType == SqlFrameBoundary.FrameBoundaryType.Offset;

				// A RANGE value offset is a distance in the value of the sort key, so the SQL standard requires exactly
				// one ORDER BY expression. Fail at translate time rather than sending SQL the database will reject.
				if (frameType == SqlFrameClause.FrameTypeKind.Range && hasValueOffset && (orderItems == null || orderItems.Count != 1))
				{
					// A single logical ORDER BY key can still yield more than one physical sort key: on a provider
					// without native NULLS ordering, a nullable key with an explicit NULLS position is emulated with
					// a leading CASE key. Point at that specific conflict rather than the generic "one key" message.
					var singleLogicalKey = information.OrderBy?.Length == 1 && orderItems is { Count: > 1 };
					return translationContext.CreateErrorExpression(
						methodCall,
						singleLogicalKey
							? ErrorHelper.Error_WindowFunction_FrameRangeGroupsNullsEmulation
							: ErrorHelper.Error_WindowFunction_FrameRangeGroupsOrderBy,
						methodCall.Type);
				}

				// A GROUPS value offset counts peer groups, which every sort key takes part in, so any number of keys
				// works. Without one, the stand-in ordering added later would make all rows a single peer group and
				// the offset would be ignored.
				if (frameType == SqlFrameClause.FrameTypeKind.Groups && hasValueOffset && orderItems is not { Count: > 0 })
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FrameRangeGroupsOrderBy, methodCall.Type);

				ISqlExpression? startOffset = null;
				ISqlExpression? endOffset   = null;

				if (start.Offset != null)
				{
					var translated = translationContext.Translate(start.Offset);
					if (translated is not SqlPlaceholderExpression placeholder)
						return SqlErrorExpression.EnsureError(translated, methodCall.Type);
					startOffset = placeholder.Sql;
				}

				if (end.Offset != null)
				{
					var translated = translationContext.Translate(end.Offset);
					if (translated is not SqlPlaceholderExpression placeholder)
						return SqlErrorExpression.EnsureError(translated, methodCall.Type);
					endOffset = placeholder.Sql;
				}

				var startBoundary = new SqlFrameBoundary(start.IsPreceding, start.BoundaryType, startOffset);
				var endBoundary   = new SqlFrameBoundary(end.IsPreceding, end.BoundaryType, endOffset);
				frame = new SqlFrameClause(frameType, startBoundary, endBoundary, information.FrameExclusion);
			}

			SqlKeepClause? keepClause = null;

			if (information.KeepType != null)
			{
				if (!IsKeepSupported)
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_Keep, methodCall.Type);

				if (information.KeepOrderBy != null)
				{
					var keepOrderItems = new List<SqlWindowOrderItem>();
					if (!TranslateOrderItems(translationContext, translationContext.ProviderFlags.DefaultNullsOrdering, translationContext.ProviderFlags.IsNullsOrderingSupported, methodCall.Type, information.KeepOrderBy, keepOrderItems, out var keepOrderError))
						return keepOrderError;

					keepClause = new SqlKeepClause(information.KeepType.Value, keepOrderItems);
				}
				else
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_KeepOrderBy, methodCall.Type);
			}

			if (information.NullTreatment == Sql.Nulls.Ignore)
			{
				var nullTreatmentSupported = functionName is "LEAD" or "LAG"
					? IsLeadLagNullTreatmentSupported
					: IsValueNullTreatmentSupported;

				if (!nullTreatmentSupported)
					return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NullTreatment, methodCall.Type);
			}

			if (information.FromPosition == Sql.From.Last && !IsNthValueFromSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NthValueFrom, methodCall.Type);

			if (!IsAggregateDistinctSupported && information.Arguments != null
				&& Array.Exists(information.Arguments, a => a.Modifier == Sql.AggregateModifier.Distinct))
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_AggregateDistinct, methodCall.Type);

			var function = translationContext.ExpressionFactory.Function(dbDataType, functionName,
				arguments.ToArray(),
				arguments.Select(a => true).ToArray(),
				partitionBy     : partitionBy,
				orderBy         : orderItems,
				filter          : filter,
				frameClause     : frame,
				keepClause      : keepClause,
				nullTreatment   : information.NullTreatment,
				fromPosition    : information.FromPosition,
				isWindowFunction: true,
				// MIN, MAX and SUM answer about their argument the same way an ordinary aggregate does, since a name
				// carrying two domains would make two otherwise identical nodes stop comparing equal. The value
				// functions (LAG, FIRST_VALUE, ...) return the argument's own values.
				argumentDomain  : SqlArgumentDomains.ForAggregate(functionName)
			);

			var finalExpression = transform != null ? transform(function) : function;

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, finalExpression, methodCall);
		}

		static LambdaExpression SimplifyEntityLambda(LambdaExpression lambda, int parameterIndex, Expression contextExpression)
		{
			var paramToReplace = lambda.Parameters[parameterIndex];
			var newBody = lambda.Body.Transform(e =>
			{
				if (e == paramToReplace)
				{
					if (contextExpression is ContextRefExpression contextRefExpression)
					{
						var contextTyped = contextRefExpression.WithType(e.Type);
						return contextTyped;
					}
				}

				return e;
			});

			var newParameters = lambda.Parameters.ToList();
			newParameters.RemoveAt(parameterIndex);

			return Expression.Lambda(newBody, newParameters);
		}

		public virtual Expression? TranslateRowNumber(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, null, 1, dbDataType, "ROW_NUMBER", transform: f => IsRowNumberNeedsCasting ? factory.Cast(f, dbDataType, true) : f);
		}

		public virtual Expression? TranslateRank(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, null, 1, dbDataType, "RANK");
		}

		public virtual Expression? TranslateDenseRank(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var factory = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, null, 1, dbDataType, "DENSE_RANK");
		}

		public virtual Expression? TranslatePercentRank(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsPercentRankSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_PercentRank, methodCall.Type);

			var factory    = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, null, 1, dbDataType, "PERCENT_RANK");
		}

		public virtual Expression? TranslateCumeDist(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsCumeDistSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_CumeDist, methodCall.Type);

			var factory    = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, null, 1, dbDataType, "CUME_DIST");
		}

		public virtual Expression? TranslateNTile(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsNTileSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NTile, methodCall.Type);

			var factory    = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "NTILE");
		}

		public virtual Expression? TranslatePercentileCont(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsPercentileContSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_PercentileCont, methodCall.Type);

			return TranslatePercentileFunction(translationContext, methodCall, "PERCENTILE_CONT", requireSingleOrderBy: true, booleanOrderByError: ErrorHelper.Error_WindowFunction_PercentileContBooleanOrderBy);
		}

		public virtual Expression? TranslatePercentileDisc(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsPercentileDiscSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_PercentileDisc, methodCall.Type);

			return TranslatePercentileFunction(translationContext, methodCall, "PERCENTILE_DISC", requireSingleOrderBy: false, booleanOrderByError: IsPercentileDiscBooleanOrderBySupported ? null : ErrorHelper.Error_WindowFunction_PercentileDiscBooleanOrderBy);
		}

		Expression? TranslatePercentileFunction(ITranslationContext translationContext, MethodCallExpression methodCall, string functionName, bool requireSingleOrderBy, string? booleanOrderByError = null)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);

			var result = new AggregateFunctionBuilder()
				.ConfigureAggregate(c => c
					.HasSequenceIndex(0)
					.HasValue(false)
					.OnBuildFunction(composer =>
					{
						var argumentExpr = methodCall.Arguments[1];
						if (!composer.AggregationContext.TranslateExpression(argumentExpr, out var argumentSql, out var argError))
						{
							composer.SetError(argError);
							return;
						}

						var builderLambda = methodCall.Arguments[2].UnwrapLambda();
						builderLambda = composer.AggregationContext.SimplifyEntityLambda(builderLambda, 0);

						if (!CollectWindowFunctionInformation(
							    translationContext,
							    methodCall.Type,
							    null,
							    builderLambda.Body,
							    out var wfInfo,
							    out var error))
						{
							composer.SetError(error);
							return;
						}

						if (wfInfo.OrderBy == null || (requireSingleOrderBy && wfInfo.OrderBy.Length != 1))
						{
							composer.SetError(translationContext.CreateErrorExpression(
								methodCall.Arguments[2],
								requireSingleOrderBy ? "Expected single order by expression" : "Expected order by expression",
								methodCall.Type));
							return;
						}

						List<SqlWindowOrderItem> withinGroupOrder = new();
						if (!TranslateOrderItems(composer.AggregationContext, translationContext.ProviderFlags.DefaultNullsOrdering, translationContext.ProviderFlags.IsNullsOrderingSupported, methodCall.Type, wfInfo.OrderBy, withinGroupOrder, out var orderError))
						{
							composer.SetError(orderError);
							return;
						}

						if (booleanOrderByError != null && HasBooleanOrderKey(withinGroupOrder))
						{
							composer.SetError(translationContext.CreateErrorExpression(methodCall, booleanOrderByError, methodCall.Type));
							return;
						}

						List<ISqlExpression>? partitionBy = null;
						if (wfInfo.PartitionBy != null)
						{
							partitionBy = new();
							if (!TranslatePartitionBy(composer.AggregationContext, methodCall.Type, wfInfo.PartitionBy, partitionBy, out var partitionError))
							{
								composer.SetError(partitionError);
								return;
							}
						}

						SqlSearchCondition? filter = null;
						if (wfInfo.Filter != null)
						{
							// FILTER (WHERE ...) on an ordered-set aggregate filters the input set, so it cannot be
							// CASE-WHEN-emulated like the OVER-clause FILTER — gate it on a dedicated capability.
							if (!IsOrderedSetFilterSupported)
							{
								composer.SetError(translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_OrderedSetFilter, methodCall.Type));
								return;
							}

							if (!composer.AggregationContext.TranslateExpression(wfInfo.Filter, out var filterSql, out var filterError))
							{
								composer.SetError(filterError);
								return;
							}

							if (filterSql is not SqlSearchCondition filterSc)
							{
								composer.SetError(translationContext.CreateErrorExpression(methodCall.Arguments[2], "Expected a boolean FILTER predicate", methodCall.Type));
								return;
							}

							filter = filterSc;
						}

						var functionType = translationContext.GetDbDataType(withinGroupOrder[0].Expression);

						var windowFunction = translationContext.ExpressionFactory.Function(
							functionType,
							functionName,
							[new SqlFunctionArgument(argumentSql, Sql.AggregateModifier.None)],
							[true],
							withinGroup : withinGroupOrder,
							partitionBy : partitionBy,
							filter      : filter,
							isAggregate : true
						);

						composer.SetResult(windowFunction);
					}))
				.Build(translationContext, methodCall);

			if (result == null)
				return translationContext.CreateErrorExpression(methodCall, $"Failed to build aggregation function for {functionName}.", methodCall.Type);

			return result;
		}

		public virtual Expression? TranslatePercentileContWindowed(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsOrderedSetWindowedSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_PercentileCont, methodCall.Type);

			return TranslatePercentileWindowed(translationContext, methodCall, "PERCENTILE_CONT", requireSingleOrderBy: true, booleanOrderByError: ErrorHelper.Error_WindowFunction_PercentileContBooleanOrderBy);
		}

		public virtual Expression? TranslatePercentileDiscWindowed(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsOrderedSetWindowedSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_PercentileDisc, methodCall.Type);

			return TranslatePercentileWindowed(translationContext, methodCall, "PERCENTILE_DISC", requireSingleOrderBy: false, booleanOrderByError: IsPercentileDiscBooleanOrderBySupported ? null : ErrorHelper.Error_WindowFunction_PercentileDiscBooleanOrderBy);
		}

		// True when any WITHIN GROUP sort key is a predicate or a boolean-typed expression. PERCENTILE_CONT
		// interpolates between the two rows adjacent to the percentile, so a boolean key is meaningless on every
		// provider, not just the ones that reject it: a partition split evenly interpolates to 0.5, which then
		// reads back as true whichever side holds the majority. Providers with a native boolean type refuse it
		// outright (percentile_cont(numeric, boolean) does not exist); the ones that fold the key to 1/0 would
		// otherwise answer with that interpolated value, so PERCENTILE_CONT refuses it unconditionally.
		// PERCENTILE_DISC is unaffected: it selects a stored value and accepts any sortable type.
		static bool HasBooleanOrderKey(List<SqlWindowOrderItem> orderItems)
			=> orderItems.Exists(o => o.Expression.IsPredicate() || o.Expression.SystemType?.ToUnderlying() == typeof(bool));

		// Windowed ordered-set aggregate: PERCENTILE_CONT/DISC(fraction) WITHIN GROUP (ORDER BY key) OVER (PARTITION BY ...).
		// The builder lambda's OrderBy maps to WITHIN GROUP (not the OVER ORDER BY) and PartitionBy maps to OVER; the form
		// exposes neither FILTER nor a frame. Distinct from the group-source TranslatePercentileFunction (no group-element composer).
		Expression? TranslatePercentileWindowed(ITranslationContext translationContext, MethodCallExpression methodCall, string functionName, bool requireSingleOrderBy, string? booleanOrderByError = null)
		{
			var fraction = translationContext.Translate(methodCall.Arguments[1]);
			if (fraction is not SqlPlaceholderExpression fractionPlaceholder)
				return SqlErrorExpression.EnsureError(fraction, methodCall.Type);

			if (!CollectWindowFunctionInformation(
				    translationContext,
				    methodCall.Type,
				    null,
				    methodCall.Arguments[2].UnwrapLambda().Body,
				    out var information,
				    out var error))
				return error;

			if (information.OrderBy == null || (requireSingleOrderBy && information.OrderBy.Length != 1))
				return translationContext.CreateErrorExpression(
					methodCall.Arguments[2],
					requireSingleOrderBy ? "Expected single order by expression" : "Expected order by expression",
					methodCall.Type);

			var withinGroupOrder = new List<SqlWindowOrderItem>();
			if (!TranslateOrderItems(translationContext, translationContext.ProviderFlags.DefaultNullsOrdering, translationContext.ProviderFlags.IsNullsOrderingSupported, methodCall.Type, information.OrderBy, withinGroupOrder, out var orderError))
				return orderError;

			if (booleanOrderByError != null && HasBooleanOrderKey(withinGroupOrder))
				return translationContext.CreateErrorExpression(methodCall, booleanOrderByError, methodCall.Type);

			List<ISqlExpression>? partitionBy = null;
			if (information.PartitionBy != null)
			{
				partitionBy = new();
				if (!TranslatePartitionBy(translationContext, methodCall.Type, information.PartitionBy, partitionBy, out var partitionError))
					return partitionError;
			}

			var functionType = translationContext.GetDbDataType(withinGroupOrder[0].Expression);

			var function = translationContext.ExpressionFactory.Function(
				functionType,
				functionName,
				[new SqlFunctionArgument(fractionPlaceholder.Sql, Sql.AggregateModifier.None)],
				[true],
				withinGroup     : withinGroupOrder,
				partitionBy     : partitionBy,
				isWindowFunction: true
			);

			return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, function, methodCall);
		}

		public virtual Expression? TranslateHypotheticalRank(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateHypotheticalSet(translationContext, methodCall, "RANK");

		public virtual Expression? TranslateHypotheticalDenseRank(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateHypotheticalSet(translationContext, methodCall, "DENSE_RANK");

		public virtual Expression? TranslateHypotheticalPercentRank(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateHypotheticalSet(translationContext, methodCall, "PERCENT_RANK");

		public virtual Expression? TranslateHypotheticalCumeDist(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateHypotheticalSet(translationContext, methodCall, "CUME_DIST");

		// Hypothetical-set ordered-set aggregate: FUNC(value...) WITHIN GROUP (ORDER BY key...). The values are the leading
		// method arguments (positional, matched to the order keys by the database) and the order lambda is the last argument;
		// no OVER clause is emitted. Gated by IsHypotheticalSetSupported (Oracle/PostgreSQL).
		Expression? TranslateHypotheticalSet(ITranslationContext translationContext, MethodCallExpression methodCall, string functionName)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsHypotheticalSetSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_HypotheticalSet, methodCall.Type);

			// Arguments: [source, value1, (value2,) builderLambda] — the leading args are the hypothetical values, the last is the order lambda.
			var valueCount  = methodCall.Arguments.Count - 2;
			var lambdaIndex = methodCall.Arguments.Count - 1;

			var result = new AggregateFunctionBuilder()
				.ConfigureAggregate(c => c
					.HasSequenceIndex(0)
					.HasValue(false)
					.OnBuildFunction(composer =>
					{
						var arguments = new List<SqlFunctionArgument>();
						for (var i = 1; i <= valueCount; i++)
						{
							if (!composer.AggregationContext.TranslateExpression(methodCall.Arguments[i], out var valueSql, out var valueError))
							{
								composer.SetError(valueError);
								return;
							}

							arguments.Add(new SqlFunctionArgument(valueSql, Sql.AggregateModifier.None));
						}

						var builderLambda = methodCall.Arguments[lambdaIndex].UnwrapLambda();
						builderLambda = composer.AggregationContext.SimplifyEntityLambda(builderLambda, 0);

						if (!CollectWindowFunctionInformation(
							    translationContext,
							    methodCall.Type,
							    null,
							    builderLambda.Body,
							    out var wfInfo,
							    out var error))
						{
							composer.SetError(error);
							return;
						}

						if (wfInfo.OrderBy == null)
						{
							composer.SetError(translationContext.CreateErrorExpression(methodCall.Arguments[lambdaIndex], "Expected order by expression", methodCall.Type));
							return;
						}

						List<SqlWindowOrderItem> withinGroupOrder = new();
						if (!TranslateOrderItems(composer.AggregationContext, translationContext.ProviderFlags.DefaultNullsOrdering, translationContext.ProviderFlags.IsNullsOrderingSupported, methodCall.Type, wfInfo.OrderBy, withinGroupOrder, out var orderError))
						{
							composer.SetError(orderError);
							return;
						}

						SqlSearchCondition? filter = null;
						if (wfInfo.Filter != null)
						{
							// FILTER (WHERE ...) on an ordered-set aggregate filters the input set; gate it like the percentile group form.
							if (!IsOrderedSetFilterSupported)
							{
								composer.SetError(translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_OrderedSetFilter, methodCall.Type));
								return;
							}

							if (!composer.AggregationContext.TranslateExpression(wfInfo.Filter, out var filterSql, out var filterError))
							{
								composer.SetError(filterError);
								return;
							}

							if (filterSql is not SqlSearchCondition filterSc)
							{
								composer.SetError(translationContext.CreateErrorExpression(methodCall.Arguments[lambdaIndex], "Expected a boolean FILTER predicate", methodCall.Type));
								return;
							}

							filter = filterSc;
						}

						var functionType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

						var windowFunction = translationContext.ExpressionFactory.Function(
							functionType,
							functionName,
							arguments.ToArray(),
							arguments.Select(_ => true).ToArray(),
							withinGroup : withinGroupOrder,
							filter      : filter,
							isAggregate : true
						);

						composer.SetResult(windowFunction);
					}))
				.Build(translationContext, methodCall);

			if (result == null)
				return translationContext.CreateErrorExpression(methodCall, $"Failed to build aggregation function for {functionName}.", methodCall.Type);

			return result;
		}

		public virtual Expression? TranslateSum(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "SUM");
		}

		public virtual Expression? TranslateAverage(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "AVG");
		}

		public virtual Expression? TranslateMin(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			return TranslateMinMax(translationContext, methodCall, "MIN");
		}

		public virtual Expression? TranslateMax(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			return TranslateMinMax(translationContext, methodCall, "MAX");
		}

		Expression TranslateMinMax(ITranslationContext translationContext, MethodCallExpression methodCall, string functionName)
		{
			var factory    = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			if (methodCall.Type.ToUnderlying() != typeof(bool) || IsMinMaxOverBooleanSupported && !IsFoldRequired(translationContext, methodCall.Arguments[1]))
				return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, functionName);

			// Fold the flag into 1/0 and type the function as int, as the ordinary aggregate does. NULL stays NULL (a bool?,
			// or a bool column of an unmatched outer-joined row), so the function skips it and a partition of NULLs still
			// answers NULL. Done before the FILTER emulation, which wraps the folded value and keeps NULL for the
			// filtered-out rows.
			var isNullable = methodCall.Type.IsNullableType;
			var intType    = factory.GetDbDataType(isNullable ? typeof(int?) : typeof(int));

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, intType, functionName,
				adjustArguments: (arguments, _) =>
				{
					var argument  = arguments[0].Expression;
					var predicate = argument as ISqlPredicate ?? ConvertedIsTrue(translationContext, argument) ?? new SqlPredicate.Expr(argument);
					var folded    = factory.Condition(predicate, factory.Value(intType, 1), factory.Value(intType, 0));

					if (argument is not ISqlPredicate argumentPredicate)
					{
						// a CTE field counts as NOT NULL even when an outer join inside the CTE makes it NULL
						var isNull = factory.IsNull(IsCteField(argument) ? SqlNullabilityExpression.ApplyNullability(argument, true) : argument);

						folded = factory.Condition(isNull, factory.Null(intType), folded);
					}
					// A condition is not a value everywhere (SQL Server, Oracle before 23, Informix), so it can't be tested with
					// IS NULL. One that is UNKNOWN in SQL but never NULL in C# (a LikeClr comparison) keeps the two-valued fold.
					else if (isNullable && !IsUnknownErased(translationContext, argumentPredicate))
						// each item needs its own copy: reducing one changes it in place
						folded = new SqlCaseExpression(
							intType,
							[
								new(argumentPredicate, factory.Value(intType, 1)),
								new(SqlExpressionConvertVisitor.NegateForFold(SqlExpressionConvertVisitor.CopyForFold(argumentPredicate)), factory.Value(intType, 0)),
							],
							factory.Null(intType));

					arguments[0] = new SqlFunctionArgument(folded, arguments[0].Modifier);
				},
				// The result is turned back into a boolean value in SQL, not by the reader: it can be used as a predicate
				// in an outer query, and NULL (bool? over NULLs; no rows in the frame or after FILTER) needs no
				// int to boolean conversion of NULL in the reader. For bool, NULL reads as false, the default value.
				transform: f =>
				{
					var isTrue     = factory.Equal(f, factory.Value(intType, 1));
					var trueValue  = factory.Value(dbDataType, true);
					var falseValue = factory.Value(dbDataType, false);

					if (!isNullable)
						return factory.Condition(isTrue, trueValue, falseValue);

					// NULL is what is neither 1 nor 0, even over a NOT NULL argument (no rows may reach the function). It is not
					// tested with IS NULL: MySQL answers true for MAX(...) OVER (...) IS NULL over a single row, whatever the value.
					return new SqlCaseExpression(
						dbDataType,
						[
							new(isTrue, trueValue),
							new(factory.Equal(f, factory.Value(intType, 0)), falseValue),
						],
						factory.Null(dbDataType));
				});
		}

		static bool IsCteField(ISqlExpression expression)
		{
			if (expression is not SqlColumn column)
				return expression is SqlCteTableField;

			if (IsCteField(column.Expression))
				return true;

			// the CTE can be any operand of a set operation
			if (column.Parent is not { HasSetOperators: true } parent)
				return false;

			var index = parent.Select.Columns.IndexOf(column);

			return index >= 0
				&& parent.SetOperators.Exists(o => index < o.SelectQuery.Select.Columns.Count && IsCteField(o.SelectQuery.Select.Columns[index]));
		}

		static bool IsUnknownErased(ITranslationContext translationContext, ISqlPredicate predicate)
		{
			var nullability = NullabilityContext.GetContext(translationContext.CurrentSelectQuery);

			return predicate.CanBeUnknown(nullability, withoutUnknownErased: true)
				&& !predicate.CanBeUnknown(nullability, withoutUnknownErased: false);
		}

		// MIN/MAX skips a condition that is NULL in SQL, where C# answers true or false. Over a raw converted column it
		// compares the stored values, whose order need not be false < true ('J' < 'N').
		static bool IsFoldRequired(ITranslationContext translationContext, Expression argument)
		{
			return translationContext.Translate(argument) is SqlPlaceholderExpression placeholder
				&& (placeholder.Sql is ISqlPredicate || QueryHelper.GetColumnDescriptor(placeholder.Sql) is { } descriptor && !IsStoredAsBoolean(descriptor));
		}

		static bool IsStoredAsBoolean(ColumnDescriptor descriptor)
			=> descriptor.ValueConverter == null && descriptor.GetDbDataType(true).DataType is DataType.Boolean;

		// A bool column stored as something other than a boolean ('Y'/'N' through a value converter, or a Char column with
		// mapping-schema conversions) is compared with the true and false values written in the column's terms, as
		// ExpressionBuildVisitor.ConvertExpressionToPredicate does, rather than used as a bare predicate.
		static ISqlPredicate? ConvertedIsTrue(ITranslationContext translationContext, ISqlExpression argument)
		{
			var descriptor = QueryHelper.GetColumnDescriptor(argument);
			if (descriptor == null || IsStoredAsBoolean(descriptor))
				return null;

			using var descriptorScope = translationContext.UsingColumnDescriptor(descriptor);

			if (translationContext.Translate(ExpressionInstances.True)  is not SqlPlaceholderExpression trueValue
			 || translationContext.Translate(ExpressionInstances.False) is not SqlPlaceholderExpression falseValue)
				return null;

			return new SqlPredicate.IsTrue(argument, trueValue.Sql, falseValue.Sql, null, false);
		}

		// Sample standard deviation. STDDEV on Oracle/DuckDB/PostgreSQL; STDEV on SQL Server / Sybase. Override per provider.
		protected virtual string StdDevFunctionName     => "STDDEV";
		// Per-function name overrides for the explicit STDDEV_*/VAR_* forms and bare VARIANCE. Providers that spell them
		// differently (SQL Server STDEVP/STDEV/VAR/VARP; SAP HANA VAR for sample variance) override these.
		protected virtual string StdDevPopFunctionName  => "STDDEV_POP";
		protected virtual string StdDevSampFunctionName => "STDDEV_SAMP";
		protected virtual string VarianceFunctionName   => "VARIANCE";
		protected virtual string VarPopFunctionName     => "VAR_POP";
		protected virtual string VarSampFunctionName    => "VAR_SAMP";

		// RATIO_TO_REPORT(expr) OVER (w). Base implementation emulates it as expr / SUM(expr) OVER (w); providers with a
		// native function (Oracle, DB2) override this to emit RATIO_TO_REPORT directly.
		public virtual Expression? TranslateRatioToReport(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);

			var emulation = WindowFunctionHelpers.BuildRatioToReportEmulation(methodCall.Arguments[1], methodCall.Arguments[2]);
			if (emulation == null)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);

			return translationContext.Translate(emulation);
		}

		// MEDIAN(x) OVER (PARTITION BY ...). Gated by IsMedianSupported (Oracle/DB2/DuckDB/MariaDB); the OVER clause carries PARTITION BY
		// only — no ORDER BY / frame.
		public virtual Expression? TranslateMedian(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);

			if (!IsMedianSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_Median, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "MEDIAN");
		}

		// Native RATIO_TO_REPORT emission (Oracle/DB2). Shared so provider translators can opt in by calling it.
		protected Expression? TranslateRatioToReportNative(ITranslationContext translationContext, MethodCallExpression methodCall)
		{
			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "RATIO_TO_REPORT");
		}

		public virtual Expression? TranslateStdDev(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateVarianceFunction(translationContext, methodCall, StdDevFunctionName, IsVarianceBareSupported);

		public virtual Expression? TranslateStdDevPop(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateVarianceFunction(translationContext, methodCall, StdDevPopFunctionName, IsStdDevSupported);

		public virtual Expression? TranslateStdDevSamp(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateVarianceFunction(translationContext, methodCall, StdDevSampFunctionName, IsStdDevSupported);

		public virtual Expression? TranslateVariance(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateVarianceFunction(translationContext, methodCall, VarianceFunctionName, IsVarianceBareSupported);

		public virtual Expression? TranslateVarPop(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateVarianceFunction(translationContext, methodCall, VarPopFunctionName, IsVarianceSupported);

		public virtual Expression? TranslateVarSamp(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateVarianceFunction(translationContext, methodCall, VarSampFunctionName, IsVarianceSupported);

		// Univariate statistical aggregates (STDDEV/VARIANCE family). The bare STDDEV/VARIANCE are gated by
		// IsVarianceBareSupported and the explicit *_POP/*_SAMP by IsVarianceSupported, since ClickHouse has the latter
		// but not the former. Providers using non-standard names (e.g. SQL Server STDEV/VAR) stay off until name-mapped.
		Expression? TranslateVarianceFunction(ITranslationContext translationContext, MethodCallExpression methodCall, string functionName, bool isSupported)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);

			if (!isSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_Variance, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, functionName);
		}

		// Two-value-argument statistical aggregates (COVAR_POP(x, y) etc.). The window-builder lambda is the 4th
		// argument (this, expr1, expr2, func), and TranslateWindowFunctionCore already loops over the argument array.
		public virtual Expression? TranslateCovarPop(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "COVAR_POP", IsCovarianceSupported, ErrorHelper.Error_WindowFunction_Correlation);

		public virtual Expression? TranslateCovarSamp(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "COVAR_SAMP", IsCovarianceSupported, ErrorHelper.Error_WindowFunction_Correlation);

		public virtual Expression? TranslateCorr(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "CORR", IsCorrelationSupported, ErrorHelper.Error_WindowFunction_Correlation);

		public virtual Expression? TranslateRegrSlope(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_SLOPE", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrIntercept(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_INTERCEPT", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrCount(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_COUNT", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrR2(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_R2", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrAvgX(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_AVGX", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrAvgY(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_AVGY", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrSXX(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_SXX", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrSYY(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_SYY", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		public virtual Expression? TranslateRegrSXY(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			=> TranslateBivariate(translationContext, methodCall, "REGR_SXY", IsLinearRegressionSupported, ErrorHelper.Error_WindowFunction_LinearRegression);

		// Shared dispatch for the two-value-argument statistical aggregates: the window-builder lambda is the 4th
		// argument (this, expr1, expr2, func); TranslateWindowFunctionCore emits both arguments. Each caller passes its
		// family capability flag + error so unsupported providers throw a clean error instead of emitting bad SQL.
		Expression? TranslateBivariate(ITranslationContext translationContext, MethodCallExpression methodCall, string functionName, bool isSupported, string errorMessage)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);

			if (!isSupported)
				return translationContext.CreateErrorExpression(methodCall, errorMessage, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunctionCore(translationContext, methodCall, [methodCall.Arguments[1], methodCall.Arguments[2]], 3, dbDataType, functionName, null, null);
		}

		public virtual Expression? TranslateCount(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			var factory    = translationContext.ExpressionFactory;
			var dbDataType = factory.GetDbDataType(methodCall.Type);

			// Count(expr, func) — args [window, expr, func]: argument=1, window=2 → COUNT(expr) / COUNT(DISTINCT expr).
			if (methodCall.Arguments.Count == 3)
				return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "COUNT");

			// Count(func) — args [window, func] → COUNT(*).
			return TranslateWindowFunction(translationContext, methodCall, null, 1, dbDataType, "COUNT",
				(arguments, hasFilter) =>
				{
					// COUNT(*):
					// - with native FILTER or no filter: COUNT(*)
					// - with emulated FILTER: COUNT(CASE WHEN cond THEN 1 ELSE NULL END)
					if (arguments.Count == 0)
					{
						if (hasFilter && !IsWindowFilterSupported)
							arguments.Add(new SqlFunctionArgument(factory.Value(dbDataType, 1), Sql.AggregateModifier.None));
						else
							arguments.Add(new SqlFunctionArgument(factory.Fragment("*"), Sql.AggregateModifier.None));
					}
				});
		}

		public virtual Expression? TranslateLead(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsLeadLagSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_LeadLag, methodCall.Type);
			// The default-value argument (LEAD/LAG with value, offset and default) is rejected by some engines (e.g. YDB).
			if (!IsLeadLagDefaultSupported && methodCall.Arguments.Count == 5)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_LeadLagDefault, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			// Lead(expr, func) — 2 args: expr=1, window=last
			// Lead(expr, offset, func) — 3 args: expr=1, offset=2, window=last
			// Lead(expr, offset, default, func) — 4 args: expr=1, offset=2, default=3, window=last
			var argCount     = methodCall.Arguments.Count;
			var windowArgIdx = argCount - 1;

			return argCount switch
			{
				3 => TranslateWindowFunction(translationContext, methodCall, 1, windowArgIdx, dbDataType, "LEAD"),
				4 => TranslateWindowFunctionMultiArg(translationContext, methodCall, [1, 2], windowArgIdx, dbDataType, "LEAD"),
				5 => TranslateWindowFunctionMultiArg(translationContext, methodCall, [1, 2, 3], windowArgIdx, dbDataType, "LEAD"),
				_ => translationContext.CreateErrorExpression(methodCall, "Unexpected argument count for LEAD", methodCall.Type),
			};
		}

		public virtual Expression? TranslateLag(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsLeadLagSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_LeadLag, methodCall.Type);
			// The default-value argument (LEAD/LAG with value, offset and default) is rejected by some engines (e.g. YDB).
			if (!IsLeadLagDefaultSupported && methodCall.Arguments.Count == 5)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_LeadLagDefault, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			var argCount     = methodCall.Arguments.Count;
			var windowArgIdx = argCount - 1;

			return argCount switch
			{
				3 => TranslateWindowFunction(translationContext, methodCall, 1, windowArgIdx, dbDataType, "LAG"),
				4 => TranslateWindowFunctionMultiArg(translationContext, methodCall, [1, 2], windowArgIdx, dbDataType, "LAG"),
				5 => TranslateWindowFunctionMultiArg(translationContext, methodCall, [1, 2, 3], windowArgIdx, dbDataType, "LAG"),
				_ => translationContext.CreateErrorExpression(methodCall, "Unexpected argument count for LAG", methodCall.Type),
			};
		}

		public virtual Expression? TranslateFirstValue(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsFirstLastValueSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FirstLastValue, methodCall.Type);
			if (!IsFirstLastValueBooleanSupported && methodCall.Type.ToUnderlying() == typeof(bool))
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FirstLastValueBoolean, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "FIRST_VALUE");
		}

		public virtual Expression? TranslateLastValue(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsFirstLastValueSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FirstLastValue, methodCall.Type);
			if (!IsFirstLastValueBooleanSupported && methodCall.Type.ToUnderlying() == typeof(bool))
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_FirstLastValueBoolean, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunction(translationContext, methodCall, 1, 2, dbDataType, "LAST_VALUE");
		}

		public virtual Expression? TranslateNthValue(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
		{
			if (!IsWindowFunctionsSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NotSupported, methodCall.Type);
			if (!IsNthValueSupported)
				return translationContext.CreateErrorExpression(methodCall, ErrorHelper.Error_WindowFunction_NthValue, methodCall.Type);

			var dbDataType = translationContext.ExpressionFactory.GetDbDataType(methodCall.Type);

			return TranslateWindowFunctionMultiArg(translationContext, methodCall, [1, 2], 3, dbDataType, "NTH_VALUE");
		}

		protected Expression TranslateWindowFunctionMultiArg(
			ITranslationContext  translationContext,
			MethodCallExpression methodCall,
			int[]                argumentIndexes,
			int                  windowArgument,
			DbDataType           dbDataType,
			string               functionName)
		{
			var functionArgs = new Expression[argumentIndexes.Length];
			for (var i = 0; i < argumentIndexes.Length; i++)
				functionArgs[i] = methodCall.Arguments[argumentIndexes[i]];

			return TranslateWindowFunctionCore(translationContext, methodCall, functionArgs, windowArgument, dbDataType, functionName, null, null);
		}
	}
}
