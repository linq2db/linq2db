using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

using LinqToDB.Common;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.SqlQuery
{
	public class SqlExtendedFunction : SqlExpressionBase
	{
		public SqlExtendedFunction(DbDataType dbDataType,
			string                            functionName,
			IEnumerable<SqlFunctionArgument>  arguments,
			bool[]                            argumentsNullability,
			bool?                             canBeNull                   = null,
			bool                              canBeNullInAggregationQuery = true,
			IEnumerable<SqlWindowOrderItem>?  withinGroup                 = null,
			IEnumerable<ISqlExpression>?      partitionBy                 = null,
			IEnumerable<SqlWindowOrderItem>?  orderBy                     = null,
			SqlSearchCondition?               filter                      = null,
			SqlFrameClause?                   frameClause                 = null,
			bool                              isAggregate                 = false,
			bool                              canBeAffectedByOrderBy      = false,
			SqlKeepClause?                    keepClause                  = null,
			Sql.Nulls                         nullTreatment               = Sql.Nulls.None,
			Sql.From                          fromPosition                = Sql.From.None,
			bool                              isWindowFunction            = false,
			SqlArgumentDomain                 argumentDomain              = SqlArgumentDomain.None)
		{
			Type                        = dbDataType;
			FunctionName                = functionName;
			ArgumentsNullability        = argumentsNullability;
			CanBeNull                   = canBeNull;
			CanBeNullInAggregationQuery = canBeNullInAggregationQuery;
			Arguments                   = arguments.ToList();
			WithinGroup                 = withinGroup?.ToList();
			PartitionBy                 = partitionBy?.ToList();
			OrderBy                     = orderBy?.ToList();
			FrameClause                 = frameClause;
			Filter                      = filter;
			IsAggregate                 = isAggregate;
			CanBeAffectedByOrderBy      = canBeAffectedByOrderBy;
			KeepClause                  = keepClause;
			NullTreatment               = nullTreatment;
			FromPosition                = fromPosition;
			_isWindowFunction           = isWindowFunction;
			ArgumentDomain              = argumentDomain;
		}

		public DbDataType                Type                        { get; }
		public string                    FunctionName                { get; }
		public bool[]                    ArgumentsNullability        { get; }
		public bool?                     CanBeNull                   { get; }
		public bool                      CanBeNullInAggregationQuery { get; }
		public List<SqlFunctionArgument> Arguments                   { get; private set; }
		public List<SqlWindowOrderItem>? WithinGroup                 { get; private set; }
		public List<ISqlExpression>?     PartitionBy                 { get; private set; }
		public List<SqlWindowOrderItem>? OrderBy                     { get; private set; }
		public SqlFrameClause?           FrameClause                 { get; private set; }
		public SqlSearchCondition?       Filter                      { get; private set; }
		public bool                      IsAggregate                 { get; }
		public bool                      CanBeAffectedByOrderBy      { get; }
		public SqlKeepClause?            KeepClause                  { get; private set; }
		public Sql.Nulls                 NullTreatment               { get; }
		public Sql.From                  FromPosition                { get; }

		/// <summary>
		/// How this function's result relates to the domain of its argument.
		/// </summary>
		/// <remarks>
		/// Set by whoever builds the node, where the function's meaning is known, and read where a column descriptor
		/// is recovered from an expression: while it holds, the argument's column still describes the result, and the
		/// value converter that column carries still applies to it.
		/// <para>
		/// Carried on the node so it survives renaming: <see cref="WithFunctionName"/> keeps it, and a provider is
		/// free to spell the same function its own way.
		/// </para>
		/// </remarks>
		public SqlArgumentDomain         ArgumentDomain              { get; }

		public void Modify(List<SqlFunctionArgument> arguments,
			List<SqlWindowOrderItem>?                withinGroup,
			List<ISqlExpression>?                    partitionBy,
			List<SqlWindowOrderItem>?                orderBy,
			SqlSearchCondition?                      filter,
			SqlFrameClause?                          frameClause,
			SqlKeepClause?                           keepClause)
		{
			Arguments   = arguments;
			WithinGroup = withinGroup;
			PartitionBy = partitionBy;
			OrderBy     = orderBy;
			Filter      = filter;
			FrameClause = frameClause;
			KeepClause  = keepClause;
		}

		public SqlExtendedFunction WithType(DbDataType dbDataType)
		{
			return new SqlExtendedFunction(
				dbDataType,
				FunctionName,
				Arguments,
				ArgumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				PartitionBy,
				OrderBy,
				Filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		/// <summary>
		/// Returns a copy of this function with another <see cref="CanBeNull"/>.
		/// </summary>
		public SqlExtendedFunction WithCanBeNull(bool? canBeNull)
		{
			return new SqlExtendedFunction(
				Type,
				FunctionName,
				Arguments,
				ArgumentsNullability,
				canBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				PartitionBy,
				OrderBy,
				Filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		public SqlExtendedFunction WithFunctionName(string functionName)
		{
			return new SqlExtendedFunction(
				Type,
				functionName,
				Arguments,
				ArgumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				PartitionBy,
				OrderBy,
				Filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		public SqlExtendedFunction WithArguments(IEnumerable<SqlFunctionArgument> arguments, bool[] argumentsNullability)
		{
			return new SqlExtendedFunction(
				Type,
				FunctionName,
				arguments,
				argumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				PartitionBy,
				OrderBy,
				Filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		public SqlExtendedFunction WithPartitionBy(IEnumerable<ISqlExpression>? partitionBy)
		{
			return new SqlExtendedFunction(
				Type,
				FunctionName,
				Arguments,
				ArgumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				partitionBy,
				OrderBy,
				Filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		public SqlExtendedFunction WithOrderBy(IEnumerable<SqlWindowOrderItem>? orderBy)
		{
			return new SqlExtendedFunction(
				Type,
				FunctionName,
				Arguments,
				ArgumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				PartitionBy,
				orderBy,
				Filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		public SqlExtendedFunction WithFrameClause(SqlFrameClause? frameClause)
		{
			return new SqlExtendedFunction(
				Type,
				FunctionName,
				Arguments,
				ArgumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				PartitionBy,
				OrderBy,
				Filter,
				frameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		public SqlExtendedFunction WithFilter(SqlSearchCondition? filter)
		{
			return new SqlExtendedFunction(
				Type,
				FunctionName,
				Arguments,
				ArgumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				WithinGroup,
				PartitionBy,
				OrderBy,
				filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		public SqlExtendedFunction WithWithinGroup(IEnumerable<SqlWindowOrderItem>? withinGroup)
		{
			return new SqlExtendedFunction(
				Type,
				FunctionName,
				Arguments,
				ArgumentsNullability,
				CanBeNull,
				CanBeNullInAggregationQuery,
				withinGroup,
				PartitionBy,
				OrderBy,
				Filter,
				FrameClause,
				IsAggregate,
				CanBeAffectedByOrderBy,
				keepClause: KeepClause,
				nullTreatment: NullTreatment,
				fromPosition: FromPosition,
				isWindowFunction: IsWindowFunction,
				argumentDomain: ArgumentDomain);
		}

		static bool CheckNulls(object? expr1, object? expr2)
		{
			return (expr1 == null && expr2 == null) || (expr1 != null && expr2 != null);
		}

		public override bool Equals(ISqlExpression other, Func<ISqlExpression, ISqlExpression, bool> comparer)
		{
			if (other is not SqlExtendedFunction otherFunction)
				return false;

			if (!string.Equals(FunctionName, otherFunction.FunctionName, StringComparison.Ordinal))
				return false;

			if (Type != otherFunction.Type)
				return false;

			if (IsAggregate != otherFunction.IsAggregate)
				return false;

			// Compared although it is currently decided by the name above, which is compared too. That makes this
			// redundant only for as long as the mapping stays one-to-one, and the cost of it not being compared is
			// paid silently: two nodes alike in everything else would be interchangeable under hash-keyed reuse,
			// and one call site would take the other's answer about what its argument describes.
			if (ArgumentDomain != otherFunction.ArgumentDomain)
				return false;

			if (Arguments.Count != otherFunction.Arguments.Count)
				return false;

			if (!CheckNulls(FrameClause, otherFunction.FrameClause))
				return false;

			if (FrameClause != null && !FrameClause.Equals(otherFunction.FrameClause!, comparer))
				return false;

			if (!CheckNulls(KeepClause, otherFunction.KeepClause))
				return false;

			if (KeepClause != null && !KeepClause.Equals(otherFunction.KeepClause!, comparer))
				return false;

			if (!CheckNulls(Filter, otherFunction.Filter))
				return false;

			if (Filter != null && !Filter.Equals(otherFunction.Filter!, comparer))
				return false;

			if (CanBeAffectedByOrderBy != otherFunction.CanBeAffectedByOrderBy)
				return false;

			if (CanBeNull != otherFunction.CanBeNull)
				return false;

			if (CanBeNullInAggregationQuery != otherFunction.CanBeNullInAggregationQuery)
				return false;

			if (NullTreatment != otherFunction.NullTreatment)
				return false;

			if (FromPosition != otherFunction.FromPosition)
				return false;

			if (IsWindowFunction != otherFunction.IsWindowFunction)
				return false;

			for (var i = 0; i < Arguments.Count; i++)
			{
				var argument = Arguments[i];
				var otherArg = otherFunction.Arguments[i];
				if (argument.Modifier != otherArg.Modifier || !argument.Expression.Equals(otherArg.Expression, comparer) || !argument.Suffix.AreEqual(otherArg.Suffix, comparer))
					return false;
			}

			if (!ArgumentsNullability.SequenceEqual(otherFunction.ArgumentsNullability))
				return false;

			if (!CheckNulls(PartitionBy, otherFunction.PartitionBy))
				return false;

			if (PartitionBy != null && PartitionBy.Count != otherFunction.PartitionBy!.Count)
				return false;

			if (PartitionBy != null)
			{
				for (var i = 0; i < PartitionBy.Count; i++)
				{
					if (!PartitionBy[i].Equals(otherFunction.PartitionBy![i], comparer))
						return false;
				}
			}

			if (!CheckNulls(OrderBy, otherFunction.OrderBy))
				return false;

			if (OrderBy != null && OrderBy.Count != otherFunction.OrderBy!.Count)
				return false;

			if (OrderBy != null)
			{
				for (var i = 0; i < OrderBy.Count; i++)
				{
					if (OrderBy[i].IsDescending != otherFunction.OrderBy![i].IsDescending || OrderBy[i].NullsPosition != otherFunction.OrderBy![i].NullsPosition || !OrderBy[i].Expression.Equals(otherFunction.OrderBy![i].Expression, comparer))
						return false;
				}
			}

			if (!CheckNulls(WithinGroup, otherFunction.WithinGroup))
				return false;

			if (WithinGroup != null && WithinGroup.Count != otherFunction.WithinGroup!.Count)
				return false;

			if (WithinGroup != null)
			{
				for (var i = 0; i < WithinGroup.Count; i++)
				{
					if (WithinGroup[i].IsDescending != otherFunction.WithinGroup![i].IsDescending || WithinGroup[i].NullsPosition != otherFunction.WithinGroup![i].NullsPosition || !WithinGroup[i].Expression.Equals(otherFunction.WithinGroup![i].Expression, comparer))
						return false;
				}
			}

			return true;
		}

		public override bool CanBeNullable(NullabilityContext nullability)
		{
			if (CanBeNull.HasValue)
				return CanBeNull.Value;

			for (var i = 0; i < Arguments.Count; i++)
			{
				if (ArgumentsNullability.Length > i && !ArgumentsNullability[i])
					continue;

				if (Arguments[i].Expression.CanBeNullable(nullability))
					return true;
			}

			return false;
		}

		public override int Precedence => LinqToDB.SqlQuery.Precedence.Primary;

		public override Type SystemType => Type.SystemType;

		public override QueryElementType ElementType => QueryElementType.SqlExtendedFunction;

		// Stored marker: set when the function originates from an explicit OVER/window context (e.g. legacy
		// Sql.Ext.*().Over() or Sql.Window.*). Lets an empty window (no PARTITION/ORDER/frame) still emit OVER (),
		// which the clause-derived check below can't detect.
		// LinqServiceSerializer persists the *derived* IsWindowFunction value and restores it into this field on
		// read. That is safe as long as every term in the derivation below is itself serialized (they are): a
		// function derived-true via its clauses restores true either way, and the empty-OVER case relies on this
		// stored bit, which is round-tripped faithfully. Keep that invariant if the derivation gains a new term.
		readonly bool _isWindowFunction;

		public bool IsWindowFunction => _isWindowFunction || OrderBy?.Count > 0 || PartitionBy?.Count > 0 || FrameClause != null || KeepClause != null;

		public override QueryElementTextWriter ToString(QueryElementTextWriter writer)
		{
			writer
				//.DebugAppendUniqueId(this)
				.Append(FunctionName)
				.Append('(');

			for (var i = 0; i < Arguments.Count; i++)
			{
				if (i > 0)
					writer.Append(", ");
				writer.AppendElement(Arguments[i]);
			}

			writer.Append(')');

			if (FromPosition != Sql.From.None)
				writer.Append(FromPosition == Sql.From.Last ? " FROM LAST" : " FROM FIRST");

			if (NullTreatment != Sql.Nulls.None)
				writer.Append(NullTreatment == Sql.Nulls.Ignore ? " IGNORE NULLS" : " RESPECT NULLS");

			if (WithinGroup != null && WithinGroup.Count > 0)
			{
				writer.Append(" WITHIN GROUP (ORDER BY ");
				for (var i = 0; i < WithinGroup.Count; i++)
				{
					if (i > 0)
						writer.Append(", ");
					writer.AppendElement(WithinGroup[i]);
				}

				writer.Append(')');
			}

			if (Filter != null)
			{
				writer.Append(" FILTER (WHERE ");
				writer.AppendElement(Filter);
				writer.Append(')');
			}

			if (KeepClause != null)
			{
				writer.Append(' ');
				writer.AppendElement(KeepClause);
			}

			if (PartitionBy is { Count: > 0 } || OrderBy is { Count: > 0 } || FrameClause != null)
			{
				writer.Append(" OVER (");

				if (PartitionBy != null && PartitionBy.Count > 0)
				{
					writer.Append("PARTITION BY ");
					for (var i = 0; i < PartitionBy.Count; i++)
					{
						if (i > 0)
							writer.Append(", ");
						writer.AppendElement(PartitionBy[i]);
					}
				}

				if (OrderBy != null && OrderBy.Count > 0)
				{
					if (PartitionBy != null && PartitionBy.Count > 0)
						writer.Append(' ');

					writer.Append("ORDER BY ");
					for (var i = 0; i < OrderBy.Count; i++)
					{
						if (i > 0)
							writer.Append(", ");
						writer.AppendElement(OrderBy[i]);
					}
				}

				if (FrameClause != null)
				{
					writer.Append(' ');
					writer.AppendElement(FrameClause);
				}

				writer.Append(')');
			}

			return writer;
		}

		public override int GetElementHashCode()
		{
			var hash = new HashCode();

			hash.Add(ElementType);
			hash.Add(FunctionName);
			hash.Add(Type);

			if (WithinGroup != null)
			{
				foreach (var item in WithinGroup)
				{
					hash.Add(item.GetElementHashCode());
				}
			}

			if (PartitionBy != null)
			{
				foreach (var item in PartitionBy)
				{
					hash.Add(item.GetElementHashCode());
				}
			}

			if (OrderBy != null)
			{
				foreach (var item in OrderBy)
				{
					hash.Add(item.GetElementHashCode());
				}
			}

			hash.Add(FrameClause?.GetElementHashCode());
			hash.Add(Filter?.GetElementHashCode());
			hash.Add(IsAggregate);
			hash.Add(ArgumentDomain);
			hash.Add(CanBeAffectedByOrderBy);
			hash.Add(KeepClause?.GetElementHashCode());
			hash.Add(NullTreatment);
			hash.Add(FromPosition);
			hash.Add(IsWindowFunction);
			hash.Add(CanBeNull);
			hash.Add(CanBeNullInAggregationQuery);

			foreach (var t in Arguments)
			{
				hash.Add(t.GetElementHashCode());
			}

			foreach (var t in ArgumentsNullability)
			{
				hash.Add(t);
			}

			return hash.ToHashCode();
		}

		[DebuggerStepThrough]
		public override IQueryElement Accept(QueryElementVisitor visitor) => visitor.VisitSqlExtendedFunction(this);
	}
}
