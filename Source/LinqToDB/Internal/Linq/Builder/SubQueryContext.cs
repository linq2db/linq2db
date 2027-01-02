using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	[DebuggerDisplay("{BuildContextDebuggingHelper.GetContextInfo(this)}")]
	class SubQueryContext : BuildContextBase
	{
		public SubQueryContext(IBuildContext subQuery, SelectQuery selectQuery, bool addToSql)
			: base(subQuery.TranslationModifier, subQuery.Builder, subQuery.ElementType, selectQuery)
		{
			if (selectQuery == subQuery.SelectQuery)
				throw new ArgumentException("Wrong subQuery argument.", nameof(subQuery));

			SubQuery        = subQuery;
			SubQuery.Parent = this;

			if (addToSql)
				selectQuery.From.Table(SubQuery.SelectQuery);
		}

#pragma warning disable RS0060 // API with optional parameter(s) should have the most parameters amongst its public overloads
		public SubQueryContext(IBuildContext subQuery, bool addToSql = true)
#pragma warning restore RS0060 // API with optional parameter(s) should have the most parameters amongst its public overloads
			: this(subQuery, new SelectQuery(), addToSql)
		{
		}

		public          IBuildContext SubQuery      { get; }
		public override MappingSchema MappingSchema => SubQuery.MappingSchema;

		public bool IsSelectWrapper { get; set; }

		/// <summary>
		/// The select list of this subquery defines its rows: a plain DISTINCT. The ON list of a DISTINCT ON defines its
		/// rows instead, so it is not one.
		/// </summary>
		public bool IsDistinctBoundary => SelectQuery.Select is { IsDistinct: true, IsDistinctOn: false };

		public override void SetAlias(string? alias)
		{
			if (alias == null)
				return;

			SubQuery.SetAlias(alias);

			if (alias.Contains('<', StringComparison.Ordinal))
				return;

			var table = SelectQuery.From.Tables.FirstOrDefault();

			if (table is { Alias: null })
				table.Alias = alias;
		}

		public override IBuildContext? GetContext(Expression expression, BuildInfo buildInfo)
		{
			expression = SequenceHelper.CorrectExpression(expression, this, SubQuery);
			return SubQuery.GetContext(expression, buildInfo);
		}

		public override SqlStatement GetResultStatement()
		{
			return new SqlSelectStatement(SelectQuery);
		}

		public override void SetRunQuery<T>(Query<T> query, Expression expr)
		{
			SubQuery.SetRunQuery(query, expr);
		}

		public override IBuildContext Clone(CloningContext context)
		{
			var selectQuery = context.CloneElement(SelectQuery);

			return new SubQueryContext(context.CloneContext(SubQuery), selectQuery, false) { IsSelectWrapper = IsSelectWrapper };
		}

		public override Expression MakeExpression(Expression path, ProjectFlags flags)
		{
			if (flags.IsRoot() && SequenceHelper.IsSameContext(path, this))
				return path;

			var corrected          = SequenceHelper.CorrectExpression(path, this, SubQuery);
			var isDistinctBoundary = IsDistinctBoundary;

			// Expand hands a member's defining expression to the caller, and a value bound to this subquery's row set
			// is then evaluated at the caller's level - a window function referenced from the parent lands inside
			// whatever the parent computes. Materialize such a value as a column instead. Everything else keeps
			// expanding below: a member arriving as a placeholder rather than as its own expression is not what the
			// other Expand callers read - the keyed eager-load strategy stops recognizing its dependencies (#5867).
			if (flags.IsExpand()
				&& Builder.BuildSqlExpression(SubQuery, corrected) is SqlPlaceholderExpression sqlValue
				&& QueryHelper.ContainsAggregationOrWindowFunction(sqlValue.Sql))
			{
				// Identified as every other computed value of a DISTINCT row, so that a later reader by its member reads
				// the same column.
				if (isDistinctBoundary)
				{
					sqlValue = ReadComputedValue(sqlValue, IdentifyComputedValue(sqlValue, path is ContextRefExpression ? SequenceHelper.CreateRef(this) : path));
				}

				return Builder.UpdateNesting(this, sqlValue);
			}

			// The list of a DISTINCT defines its rows: an operand pulled up through it becomes one more column and changes
			// which rows it keeps (#6541). So a value of a DISTINCT row is read from its column, and its identity is the row.
			// The root of a member chain is the DISTINCT row too: a member of a joined row read from the row's own context
			// below would be computed there from its operands.
			if (isDistinctBoundary && (flags.IsTraverse() || IsRootOfMemberChain(path, flags)))
			{
				// A scalar member is a value of the row: a member of it (the Length of a listed string) comes back here as a
				// whole and is computed over the value's column (below). Answered as its value, or expanded to the row's values
				// or to the value's operand below, the member would be computed wherever the caller translates it: once more
				// for each caller, or inside this DISTINCT.
				return path;
			}

			// A member of a value of the DISTINCT row (the Length of a listed string, the Year of a listed date) is computed
			// over the value's column above the DISTINCT. Built below it, it is one more column of the list, which compares
			// rows by a value the database may tell apart where the list's own value is equal (trailing spaces on SQL Server).
			// The DISTINCT of an eager-load strategy's keys lists what is read from it, not a row: a member read there is
			// one of its keys, and computed above it, the value under the member would be listed instead.
			if (isDistinctBoundary
				&& !SelectQuery.Select.OptimizeDistinct
				&& !IsStructuralRequest(flags)
				&& FindRowValue(path) is { } valuePath
				&& !(flags.IsExpand() && IsNullableValueTest(path, valuePath)))
			{
				if (ReadMemberOverListedOperands(path, valuePath) is { } overOperands)
				{
					return overOperands;
				}

				var value = Builder.BuildSqlExpression(this, valuePath);

				if (value is SqlPlaceholderExpression placeholder)
				{
					return ReadValueMember(path, valuePath, placeholder);
				}
			}

			var result     = Builder.BuildExpression(SubQuery, corrected);
			var unexpanded = ExpressionEqualityComparer.Instance.Equals(corrected, result);

			// Extract hands the defining expressions of the members upward and lifts only what is already SQL.
			// A window function or an aggregate call is not SQL yet, so it would cross this boundary as a call over
			// lifted columns and be computed over this query's row set: after its WHERE, where the condition of a join
			// goes. Translate it in the subquery instead, so it crosses the boundary as a column.
			if (flags.IsForJoinedProjection())
				result = new RowSetBoundCallMaterializer(this).Visit(result);

			// A computed value in an answer that carries values becomes its DISTINCT column, unless it reads only values
			// the list already holds. A plain column is left as it is: its operand is the value itself, and the keyed
			// eager-load strategy reads it as a member.
			if (isDistinctBoundary && !IsStructuralRequest(flags))
			{
				result = new ComputedDistinctValueVisitor(this, result, path).Visit(result)!;
			}

			// A value of the DISTINCT row that its source has no expression for (a set operation reads its values from its
			// columns) is the column the row's readers read: read for an expansion as a computed value of its own, it would
			// be one more column of the same value.
			if (isDistinctBoundary && flags.IsExpand() && unexpanded && path is MemberExpression && result is SqlPlaceholderExpression)
			{
				return Builder.BuildSqlExpression(this, path);
			}

			if (IsStructuralRequest(flags))
			{
				return result;
			}

			if (ExpressionEqualityComparer.Instance.Equals(corrected, result))
			{
				return path;
			}

			result = SequenceHelper.CorrectTrackingPath(Builder, result, path);

			// A computed DISTINCT value is identified by its member here, not by its path below: a caller that builds
			// the value again from the path (a CTE field) then reads the column too. The value of a scalar DISTINCT row
			// is identified by the row itself, whatever type the caller's reference to the row has (an aggregate reads
			// the row as a sequence).
			if (isDistinctBoundary)
			{
				if (result is SqlPlaceholderExpression { TrackingPath: ContextRefExpression } rowValue
					&& rowValue.Path is not SqlPathExpression
					&& IsComputedDistinctValue(rowValue.Sql))
				{
					result = ReadComputedValue(rowValue, IdentifyComputedValue(rowValue, SequenceHelper.CreateRef(this)));
				}

				// The members are identified first, so that a placeholder of the same value without a member of its own
				// (a not-null test) gets the member's path below. A value the client computes (an error node) holds no
				// placeholder, and throws when walked into.
				result.Visit(this, static (owner, e) =>
				{
					if (e is SqlErrorExpression)
					{
						return false;
					}

					if (e is SqlPlaceholderExpression { TrackingPath: MemberExpression trackingPath } placeholder
						&& placeholder.Path is not SqlPathExpression
						&& owner.IsComputedDistinctValue(placeholder.Sql))
					{
						owner.IdentifyComputedValue(placeholder, trackingPath);
					}

					return true;
				});

				// A placeholder that shares the path of an identified value is the same value: the not-null test of an
				// outer-joined row reads the value it tests by that path, and a later reader of a value reads its column.
				if (_computedValuePaths != null)
				{
					result = result.Transform(this, static (owner, e) =>
					{
						if (e is SqlPlaceholderExpression placeholder && owner._computedValuePaths!.TryGetValue(placeholder.Path, out var valuePath))
						{
							return owner.ReadComputedValue(placeholder, valuePath);
						}

						return e;
					});
				}
			}

			// correct all placeholders, they should target to appropriate SubQuery.SelectQuery
			//
			result = Builder.UpdateNesting(this, result);
			result = SequenceHelper.CorrectSelectQuery(result, SelectQuery);

			// remap back, especially for Recursive CTE. AssociationRoot already returned above, so the guard
			// this used to carry could never be false.
			result = SequenceHelper.ReplaceContext(result, SubQuery, this);

			return result;
		}

		// A request for the root of a member chain over this row: a member of the row, or the row itself when it is
		// expanded. The root of a scalar row is the row's value, not a row of members.
		bool IsRootOfMemberChain(Expression path, ProjectFlags flags)
		{
			if (path is MemberExpression)
			{
				return flags.IsRoot() || flags.IsMemberRoot();
			}

			return flags.IsExpand() && flags.IsMemberRoot() && path is ContextRefExpression && !MappingSchema.IsScalarType(path.Type);
		}

		// The first scalar member on a member chain over this row, when the chain goes on past it.
		Expression? FindRowValue(Expression path)
		{
			Expression? value = null;

			for (var current = path; current is MemberExpression { Expression: { } inner } member; current = inner)
			{
				if (MappingSchema.IsScalarType(member.Type))
				{
					value = member;
				}

				if (inner is ContextRefExpression)
				{
					return SequenceHelper.IsSameContext(inner, this) && value != null && !ReferenceEquals(value, path) ? value : null;
				}
			}

			return null;
		}

		// HasValue and Value of a nullable value are not members of their own to an expansion: they are the value and a
		// test of it, which the reader takes, as it does over a value read anywhere else. Expanded as a value, HasValue
		// would be one more key of an eager-load strategy, read beside the value it tests.
		static bool IsNullableValueTest(Expression path, Expression valuePath)
		{
			return path is MemberExpression { Expression: var owner, Member: var member }
				&& ReferenceEquals(owner, valuePath)
				&& (member.IsNullableHasValueMember() || member.IsNullableValueMember());
		}

		// The member is computed in the query that reads this DISTINCT, over the value's column, and handed out as that one
		// value: whoever asked (the subquery above, a detail query, a CTE field, a key the keyed eager-load strategy
		// passes on) reads it as any other value, and nobody translates it in this subquery, where it would be one more
		// column of the list. It is built as SQL whatever the request's flags: it becomes a column only where the caller
		// nests it, as any other value it is handed.
		// The DISTINCT has no reader when it is the query a member is read in: an emulated EXCEPT or INTERSECT read
		// directly by a Where, an OrderBy, a GroupBy or an aggregate (a Select wraps it in a query of its own). There, and
		// for a member SQL has no translation of, the member is left over the value for the caller.
		Expression ReadValueMember(Expression path, Expression valuePath, SqlPlaceholderExpression value)
		{
			if (Parent is { } reader
				&& reader.SelectQuery != SelectQuery
				&& reader.SelectQuery.From.Tables.Exists(t => t.Source == SelectQuery))
			{
				var member = Builder.BuildSqlExpression(reader, path.Replace(valuePath, Builder.UpdateNesting(reader, value)));

				if (member is SqlPlaceholderExpression placeholder)
				{
					return placeholder.WithPath(path).WithTrackingPath(path);
				}
			}

			return path.Replace(valuePath, value);
		}

		// A member of a computed value that is a pure function of columns of the DISTINCT row which compare exactly
		// (integers and booleans) is computed above the DISTINCT from those columns: each distinct row has one value of
		// it, so the value itself need not be listed. Any other operand (a string, a decimal, a date, a float, an enum, a
		// Guid, a char) can be equal to another for the DISTINCT and differ for the member (trailing spaces on SQL
		// Server), so there the member is computed over the value's own column. So is a value that is not a function of
		// the row's columns: one that reads none, a subquery, an aggregate, a window, or a function that is not pure
		// (computed again, it would not be the row's value).
		Expression? ReadMemberOverListedOperands(Expression path, Expression valuePath)
		{
			if (Parent is not { } reader
				|| reader.SelectQuery == SelectQuery
				|| !reader.SelectQuery.From.Tables.Exists(t => t.Source == SelectQuery)
				|| Builder.BuildSqlExpression(SubQuery, SequenceHelper.CorrectExpression(valuePath, this, SubQuery)) is not SqlPlaceholderExpression value
				|| !IsComputedDistinctValue(value.Sql)
				|| QueryHelper.ContainsAggregationOrWindowFunction(value.Sql))
			{
				return null;
			}

			// The listed operands, by what the row reads them from.
			var listedColumns = new Dictionary<ISqlExpression, ISqlExpression>(Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);

			foreach (var column in SelectQuery.Select.Columns)
			{
				if (QueryHelper.UnwrapNullablity(column.Expression) is SqlColumn source
					&& source.Parent == SubQuery.SelectQuery
					&& IsPlainValue(source))
				{
					listedColumns.TryAdd(QueryHelper.UnwrapNullablity(source.Expression), column);
				}
			}

			var readsListedExactValues = true;
			var readsColumn            = false;

			value.Sql.VisitParentFirst(e =>
			{
				if (e is SqlField or SqlColumn)
				{
					var operand = (ISqlExpression)e;

					readsColumn = true;

					readsListedExactValues &= listedColumns.ContainsKey(operand)
						&& SqlQueryColumnOptimizerVisitor.IsEqualOnlyToItself(QueryHelper.GetDbDataType(operand, MappingSchema).SystemType);

					return false;
				}

				if (e.ElementType == QueryElementType.SqlQuery || e is SqlParameterizedExpressionBase { IsPure: false })
				{
					readsListedExactValues = false;
				}

				return readsListedExactValues;
			});

			if (!readsColumn || !readsListedExactValues)
			{
				return null;
			}

			var overColumns = value.Sql.Convert(listedColumns, static (visitor, e) =>
			{
				return e is ISqlExpression operand && visitor.Context.TryGetValue(operand, out var column) ? column : e;
			});

			var member = Builder.BuildSqlExpression(reader, path.Replace(valuePath, ExpressionBuilder.CreatePlaceholder(reader.SelectQuery, overColumns, valuePath)));

			return member is SqlPlaceholderExpression placeholder ? placeholder.WithPath(path).WithTrackingPath(path) : null;
		}

		static bool IsStructuralRequest(ProjectFlags flags)
		{
			return flags.IsTraverse() || flags.IsAggregationRoot() || flags.IsTable() || flags.IsAssociationRoot() || flags.IsRoot() || flags.IsSubquery();
		}

		bool IsComputedDistinctValue(ISqlExpression sql)
		{
			return IsDistinctBoundary && !QueryHelper.IsConstantFast(sql) && !IsPlainValue(sql);
		}

		// The plain values (fields) the DISTINCT list holds: those it has columns for, and those the answer being built
		// carries as values of its own. A value inside a lambda of the answer (a detail query) is not one of them, nor is
		// one the client computes (an error node: it holds the expression, not the values, and throws when walked into).
		// While the DISTINCT builds its list (no column yet), every plain value it reads is one: the list is the row.
		HashSet<ISqlExpression>? CollectListedValues(Expression answer)
		{
			if (SelectQuery.Select.Columns.Count == 0)
			{
				return null;
			}

			var listed = new HashSet<ISqlExpression>(Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default);

			foreach (var column in SelectQuery.Select.Columns)
			{
				if (QueryHelper.UnwrapNullablity(column.Expression) is SqlColumn source && source.Parent == SubQuery.SelectQuery)
				{
					listed.Add(QueryHelper.UnwrapNullablity(source.Expression));
				}
			}

			answer.Visit((owner: this, listed), static (ctx, e) =>
			{
				if (e is LambdaExpression or SqlErrorExpression)
				{
					return false;
				}

				if (e is SqlPlaceholderExpression placeholder)
				{
					if (placeholder.SelectQuery == ctx.owner.SubQuery.SelectQuery && ctx.owner.IsPlainValue(placeholder.Sql))
					{
						ctx.listed.Add(QueryHelper.UnwrapNullablity(placeholder.Sql));
					}

					return false;
				}

				return true;
			});

			return listed;
		}

		// A value computed only from plain values that the DISTINCT list holds (the not-null test of an entity it lists)
		// is a value of the DISTINCT row already: computing it above the DISTINCT adds nothing to the list.
		bool ReadsOnlyListedValues(ISqlExpression sql, HashSet<ISqlExpression>? listed)
		{
			var readsOnlyListed = true;

			sql.VisitParentFirst(e =>
			{
				if (e is SqlField or SqlColumn)
				{
					// A column computed in a nested query is computed again from its operands above the DISTINCT.
					readsOnlyListed &= IsPlainValue((ISqlExpression)e) && listed?.Contains((ISqlExpression)e) != false;
					return false;
				}

				// A subquery reads more than the values it is correlated by.
				if (e.ElementType == QueryElementType.SqlQuery)
				{
					readsOnlyListed = false;
				}

				return readsOnlyListed;
			});

			return readsOnlyListed;
		}

		// A field, or a column of a query in the FROM of this subquery's source that shows a field as it is. A subquery
		// expression (a FirstOrDefault, joined as an APPLY until it moves into the select list) computes its value even
		// when it selects a field: read above the DISTINCT, it is computed again from the values it is correlated by.
		bool IsPlainValue(ISqlExpression sql)
		{
			var current = QueryHelper.UnwrapNullablity(sql);

			if (current is not SqlColumn)
			{
				return current is SqlField;
			}

			var tableSources = QueryHelper.EnumerateAccessibleTableSources(SubQuery.SelectQuery).ToList();

			var sources = new HashSet<ISqlTableSource>(Utils.ObjectReferenceEqualityComparer<ISqlTableSource>.Default) { SubQuery.SelectQuery };

			foreach (var tableSource in tableSources)
			{
				if (tableSource.Source is SelectQuery)
				{
					sources.Add(tableSource.Source);
				}
			}

			foreach (var tableSource in tableSources)
			{
				foreach (var join in tableSource.Joins)
				{
					if (join.IsSubqueryExpression)
					{
						sources.Remove(join.Table.Source);
					}
				}
			}

			while (current is SqlColumn column)
			{
				// Each query is left once: a column chain that comes back to a query it has left is not a plain value.
				if (column.Parent is not { HasSetOperators: false } parent || !sources.Remove(parent))
				{
					return false;
				}

				current = QueryHelper.UnwrapNullablity(column.Expression);
			}

			return current is SqlField;
		}

		// The path each computed value of the DISTINCT row is identified by, keyed by the path it is built with below.
		Dictionary<Expression, Expression>? _computedValuePaths;

		// Every computed value this subquery hands up is identified here. A column is cached by the path of its value, and
		// two members (or a member and the not-null test of its row) with the same value are built with the same path
		// below: the first member that identifies the value identifies it for every later reader, so all of them read
		// the one column, as they do below.
		Expression IdentifyComputedValue(SqlPlaceholderExpression value, Expression identity)
		{
			_computedValuePaths ??= new(ExpressionEqualityComparer.Instance);

			if (!_computedValuePaths.TryGetValue(value.Path, out var valuePath))
			{
				valuePath = identity;
				_computedValuePaths.Add(value.Path, valuePath);
			}

			return valuePath;
		}

		// The identity holds from the source of this subquery up. Below it the value keeps the path it is built with,
		// the path its other readers there use: a member of a joined row read inside another member of the row is
		// computed once in the joined query.
		SqlPlaceholderExpression ReadComputedValue(SqlPlaceholderExpression value, Expression valuePath)
		{
			if (value.SelectQuery != SubQuery.SelectQuery)
			{
				value = Builder.UpdateNesting(SubQuery, value);
			}

			return value.WithPath(valuePath);
		}

		// A scalar sub-expression over this subquery's source (it references a context) whose value is computed rather
		// than a plain column. A query parameter or a lambda of its own (a correlated aggregate) belongs to the value
		// too: it is translated with it, at the level of the DISTINCT list.
		bool TryBuildComputedDistinctValue(Expression expression, Expression? memberPath, HashSet<ISqlExpression>? listed, out SqlPlaceholderExpression placeholder)
		{
			placeholder = null!;

			if (expression is ContextRefExpression or SqlPlaceholderExpression or LambdaExpression
				|| !MappingSchema.IsScalarType(expression.Type))
			{
				return false;
			}

			if (expression.Find(static e => e is ContextRefExpression or SqlPlaceholderExpression) == null)
			{
				return false;
			}

			// A dropped trial translation restores the build cache, so the caller does not get SQL for a value it reads as
			// an expression.
			using var snapshot = Builder.CreateSnapshot();

			var translated = Builder.BuildSqlExpression(SubQuery, expression);

			// The operands can come back translated one by one around a calculation that is left as it was (a division
			// by a query parameter): the calculation over the translated operands is translated as a whole then.
			if (translated is not SqlPlaceholderExpression
				&& !ReferenceEquals(translated, expression)
				&& translated.Find(static e => e is ContextRefExpression or SqlErrorExpression) == null
				&& translated.Find(static e => e is SqlPlaceholderExpression) != null)
			{
				translated = Builder.BuildSqlExpression(SubQuery, translated);
			}

			if (translated is not SqlPlaceholderExpression sqlValue
				|| !IsComputedDistinctValue(sqlValue.Sql)
				|| ReadsOnlyListedValues(sqlValue.Sql, listed))
			{
				return false;
			}

			snapshot.Accept();

			// The whole value of a member of the DISTINCT row is identified by that member, as the DISTINCT list
			// identified it when it was built, so it is read from the column that is already there. A value that has no
			// member of its own here gets a path anchored at this subquery, so that whoever rebuilds it from the path
			// reads the column too.
			placeholder = ReadComputedValue(sqlValue, IdentifyComputedValue(sqlValue, memberPath ?? new SqlPathExpression([SequenceHelper.CreateRef(this), expression], expression.Type)));

			return true;
		}

		sealed class ComputedDistinctValueVisitor : ExpressionVisitorBase
		{
			readonly SubQueryContext                    _owner;
			readonly HashSet<ISqlExpression>?           _listed;
			readonly Dictionary<Expression, Expression> _memberPaths = new(Utils.ObjectReferenceEqualityComparer<Expression>.Default);

			public ComputedDistinctValueVisitor(SubQueryContext owner, Expression answer, Expression path)
			{
				_owner  = owner;
				_listed = owner.CollectListedValues(answer);

				if (path.UnwrapConvert() is ContextRefExpression or MemberExpression)
				{
					CollectMemberPaths(answer, path);
				}
			}

			// Which parts of the answer are the whole value of a member of the DISTINCT row, and the path of that member.
			void CollectMemberPaths(Expression node, Expression path)
			{
				_memberPaths[node] = path;

				switch (node)
				{
					case SqlGenericConstructorExpression generic:
					{
						foreach (var assignment in generic.Assignments)
						{
							if (assignment.MemberInfo.DeclaringType?.IsAssignableFrom(path.Type) != false)
							{
								CollectMemberPaths(assignment.Expression, SequenceHelper.MemberPath(path, assignment.MemberInfo));
							}
						}

						foreach (var parameter in generic.Parameters)
						{
							if (parameter.MemberInfo is PropertyInfo or FieldInfo && parameter.MemberInfo.DeclaringType?.IsAssignableFrom(path.Type) != false)
							{
								CollectMemberPaths(parameter.Expression, SequenceHelper.MemberPath(path, parameter.MemberInfo));
							}
						}

						break;
					}

					case NewExpression { Members: { } members } newExpression:
					{
						for (var i = 0; i < members.Count; i++)
						{
							if (members[i] is PropertyInfo or FieldInfo && members[i].DeclaringType?.IsAssignableFrom(path.Type) != false)
							{
								CollectMemberPaths(newExpression.Arguments[i], SequenceHelper.MemberPath(path, members[i]));
							}
						}

						break;
					}

					case MemberInitExpression memberInit:
					{
						CollectMemberPaths(memberInit.NewExpression, path);

						foreach (var binding in memberInit.Bindings)
						{
							if (binding is MemberAssignment assignment && assignment.Member.DeclaringType?.IsAssignableFrom(path.Type) != false)
							{
								CollectMemberPaths(assignment.Expression, SequenceHelper.MemberPath(path, assignment.Member));
							}
						}

						break;
					}
				}
			}

			// The not-null tests of an outer-joined row say whether there is a row, they are not one of its values: a trial
			// translation of one adds a marker column to the source, and the marker would become one more DISTINCT column.
			public override Expression VisitSqlDefaultIfEmptyExpression(SqlDefaultIfEmptyExpression node)
			{
				return node.Update(Visit(node.InnerExpression)!, node.NotNullExpressions);
			}

			// A detail query is built as a query of its own, not as a value of this row.
			internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node)
			{
				return node;
			}

			public override Expression? Visit(Expression? node)
			{
				if (node != null)
				{
					_memberPaths.TryGetValue(node, out var memberPath);

					if (_owner.TryBuildComputedDistinctValue(node, memberPath, _listed, out var placeholder))
					{
						return placeholder;
					}
				}

				return base.Visit(node);
			}
		}

		// Walks an extracted projection innermost call first. A call whose SQL holds a window function or an aggregate
		// at this level becomes a placeholder, and whatever wraps it stays an expression over that placeholder, so a
		// client method or a ToString() around it still runs on the client. Any other translation is dropped and the build
		// cache restored, so it does not hand the caller SQL for a call it would have left on the client. The snapshot
		// covers the cache only: a column or an APPLY that the dropped translation added to the query stays there.
		sealed class RowSetBoundCallMaterializer : ExpressionVisitorBase
		{
			readonly SubQueryContext _context;

			public RowSetBoundCallMaterializer(SubQueryContext context)
			{
				_context = context;
			}

			protected override Expression VisitLambda<T>(Expression<T> node) => node;

			internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node) => node;

			protected override Expression VisitMethodCall(MethodCallExpression node)
			{
				var visited = base.VisitMethodCall(node);

				if (!ReferenceEquals(visited, node) || !_context.MappingSchema.IsScalarType(node.Type))
					return visited;

				using var snapshot = _context.Builder.CreateSnapshot();

				if (_context.Builder.BuildSqlExpression(_context.SubQuery, node) is SqlPlaceholderExpression placeholder
					&& QueryHelper.ContainsAggregationOrWindowFunction(placeholder.Sql))
				{
					snapshot.Accept();

					return placeholder.WithType(node.Type);
				}

				return node;
			}
		}

		public virtual  bool NeedsSubqueryForComparison => false;
		public override bool IsOptional                 => SubQuery.IsOptional;
	}
}
