using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Async;
using LinqToDB.Internal.Async;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall(
		nameof(Queryable.First),
		nameof(Queryable.FirstOrDefault),
		nameof(Queryable.Single),
		nameof(Queryable.SingleOrDefault),
		nameof(LinqInternalExtensions.AssociationRecord),
		nameof(LinqInternalExtensions.AssociationOptionalRecord))]
	[BuildsMethodCall(
		nameof(AsyncExtensions.FirstAsync),
		nameof(AsyncExtensions.FirstOrDefaultAsync),
		nameof(AsyncExtensions.SingleAsync),
		nameof(AsyncExtensions.SingleOrDefaultAsync),
		CanBuildName = nameof(CanBuildAsyncMethod))]
	sealed class FirstSingleBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call)
			=> call is { IsQueryable: true, Arguments.Count: <= 2 };

		public static bool CanBuildAsyncMethod(MethodCallExpression call)
			=> call is { IsAsyncExtension: true, Arguments.Count: <= 3 };

		public enum MethodKind
		{
			First,
			FirstOrDefault,
			Single,
			SingleOrDefault,
			AssociationRecord,
			AssociationOptionalRecord,
		}

		static MethodKind GetMethodKind(string methodName)
		{
			return methodName switch
			{
				nameof(Queryable.First)                                  => MethodKind.First,
				nameof(AsyncExtensions.FirstAsync)                       => MethodKind.First,
				nameof(Queryable.FirstOrDefault)                         => MethodKind.FirstOrDefault,
				nameof(AsyncExtensions.FirstOrDefaultAsync)              => MethodKind.FirstOrDefault,
				nameof(Queryable.Single)                                 => MethodKind.Single,
				nameof(AsyncExtensions.SingleAsync)                      => MethodKind.Single,
				nameof(Queryable.SingleOrDefault)                        => MethodKind.SingleOrDefault,
				nameof(AsyncExtensions.SingleOrDefaultAsync)             => MethodKind.SingleOrDefault,
				nameof(LinqInternalExtensions.AssociationRecord)         => MethodKind.AssociationRecord,
				nameof(LinqInternalExtensions.AssociationOptionalRecord) => MethodKind.AssociationOptionalRecord,
				_ => throw new ArgumentOutOfRangeException(nameof(methodName), methodName, "Not supported method."),
			};
		}

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var argument = methodCall.Arguments[0];
			var argumentCount = methodCall.Arguments.Count;

			if (methodCall.IsAsyncExtension)
				--argumentCount;

			var cardinality = buildInfo.SourceCardinality;

			if (buildInfo.SourceCardinality != SourceCardinality.Unknown)
			{
				cardinality &= ~SourceCardinality.Many;
			}

			cardinality |= SourceCardinality.One;
			var methodKind = GetMethodKind(methodCall.Method.Name);

			switch (methodKind)
			{
				case MethodKind.AssociationRecord:
				case MethodKind.First:
				case MethodKind.Single:
					break;

				case MethodKind.FirstOrDefault:
				case MethodKind.SingleOrDefault:
				case MethodKind.AssociationOptionalRecord:
				{
					cardinality |= SourceCardinality.Zero;
					break;
				}
			}

			// A strict read may need a marker of its row, which only an outer join leaves when the source is empty. An entity
			// part of the batch row needs none: finding nothing empties the row, which the batch's own Single refuses.
			if (buildInfo.Parent != null
				&& methodKind is MethodKind.First or MethodKind.Single
				&& builder.GetTranslationModifier().StrictElementOperators
				&& ((ExpressionBuilder.TryGetRootMappingSchema(argument) ?? builder.MappingSchema).IsScalarType(methodCall.Type)
					|| buildInfo.Parent is not ScalarSelectBuilder.ScalarSelectContext { IsQueryBatch: true }))
			{
				cardinality |= SourceCardinality.Zero;
			}

			// A strict Single finds a second row by the row it multiplies. Claiming one row would let the optimizer fold the
			// join into scalar subqueries that read the first row (YDB), so such a join stays one or is refused.
			if (buildInfo.Parent != null
				&& methodKind is MethodKind.Single or MethodKind.SingleOrDefault
				&& builder.GetTranslationModifier().StrictElementOperators)
			{
				cardinality = (cardinality | SourceCardinality.Many) & ~SourceCardinality.One;
			}

			var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, argument)
			{
				SourceCardinality = cardinality,
			});

			if (buildResult.BuildContext == null)
				return buildResult;

			var sequence = buildResult.BuildContext;

			if (argumentCount > 1)
			{
				var filterLambda = methodCall.Arguments[1].UnwrapLambda();
				sequence = builder.BuildWhere(sequence, filterLambda, enforceHaving: false, out var error);

				if (sequence == null)
					return BuildSequenceResult.Error(error ?? methodCall);
			}

			sequence = new SubQueryContext(sequence);

			var take = 0;

			switch (methodKind)
			{
				case MethodKind.First          :
				{
					take        = 1;
					break;
				}
				case MethodKind.FirstOrDefault :
				{
					take        = 1;
					break;
				}
				case MethodKind.Single          :
				case MethodKind.SingleOrDefault :
				{
					if (!buildInfo.IsSubQuery)
					{
						if (buildInfo.SelectQuery.Select.TakeValue is null or SqlValue { Value: >= 2 })
						{
							take = 2;
						}
					}

					break;
				}
			}

			if (take != 0)
			{
				var takeExpression = new SqlValue(sequence.MappingSchema.GetDbDataType(typeof(int)), take);
				builder.BuildTake(sequence, takeExpression, null);
			}

			var canBeWeak = false;

			if (buildInfo.Parent != null && cardinality.HasFlag(SourceCardinality.Zero))
			{
				sequence = new DefaultIfEmptyBuilder.DefaultIfEmptyContext(
					buildInfo.Parent,
					sequence,
					sequence,
					defaultValue: null,
					isNullValidationDisabled: false);

				canBeWeak = true;
			}

			var isSubqueryExpression = buildInfo.IsSubqueryExpression && methodKind is not MethodKind.AssociationRecord;

			var firstSingleContext = new FirstSingleContext(buildInfo.Parent, sequence, methodKind, 
				isSubQuery: buildInfo.IsSubQuery, 
				isAssociation: buildInfo.IsAssociation,
				isSubqueryExpression: isSubqueryExpression,
				canBeWeak: canBeWeak, cardinality);
			
			return BuildSequenceResult.FromContext(firstSingleContext);
		}

		public sealed class FirstSingleContext : SequenceContextBase
		{
			public FirstSingleContext(IBuildContext? parent, IBuildContext sequence, MethodKind methodKind,
				bool isSubQuery, bool isAssociation, bool isSubqueryExpression, bool canBeWeak, SourceCardinality cardinality)
				: base(parent, sequence, null)
			{
				_methodKind          = methodKind;
				IsSubqueryExpression = isSubqueryExpression;
				IsSubQuery           = isSubQuery;
				IsAssociation        = isAssociation;
				CanBeWeak            = canBeWeak;
				Cardinality          = cardinality;
			}

			readonly MethodKind       _methodKind;

			public bool              IsSubQuery           { get; }
			public bool              IsSubqueryExpression { get; }
			public bool              IsAssociation        { get; }
			public bool              CanBeWeak            { get; }
			public SourceCardinality Cardinality          { get; set; }

			public override bool IsOptional => Cardinality.HasFlag(SourceCardinality.Zero) || Cardinality == SourceCardinality.Unknown;

			public override void SetRunQuery<T>(Query<T> query, Expression expr)
			{
				var mapper = Builder.BuildMapper<T>(SelectQuery, expr);

				QueryRunner.SetRunQuery(query, mapper);

				SetElementSelection(query);
			}

			public override void SetElementSelection<T>(Query<T> query)
			{
				switch (_methodKind)
				{
					case MethodKind.First           : GetFirstElement          (query); break;
					case MethodKind.FirstOrDefault  : GetFirstOrDefaultElement (query); break;
					case MethodKind.Single          : GetSingleElement         (query); break;
					case MethodKind.SingleOrDefault : GetSingleOrDefaultElement(query); break;
				}
			}

			// Each element selector sets BOTH: GetElement (legacy sequential path, kept for callers that pre-init
			// harvesters, e.g. compiled queries) and GetEagerElement (routes through GetEagerEnumerable so the
			// element query batches its eager children into the combined multi-result-set command when eligible).
			// The ExpressionQuery element execution paths prefer GetEagerElement.

			static void GetFirstElement<T>(Query<T> query)
			{
				query.GetElement = (db, expr, preambles) =>
					query.GetResultEnumerable(db, expr, preambles).First();

				query.GetElementAsync = async (db, expr, preambles, token) =>
					await query.GetResultEnumerable(db, expr, preambles).FirstAsync(token).ConfigureAwait(false);

				query.GetEagerElement = (db, expr, ps) =>
					query.GetEagerEnumerable(db, expr, ps).Enumerable.First();

				query.GetEagerElementAsync = async (db, expr, ps, token) =>
				{
					var (enumerable, _, _) = await query.GetEagerEnumerableAsync(db, expr, ps, token).ConfigureAwait(false);
					return await enumerable.FirstAsync(token).ConfigureAwait(false);
				};
			}

			static void GetFirstOrDefaultElement<T>(Query<T> query)
			{
				query.GetElement = (db, expr, preambles) =>
					query.GetResultEnumerable(db, expr, preambles).FirstOrDefault();

				query.GetElementAsync = async (db, expr, preambles, token) =>
					await query.GetResultEnumerable(db, expr, preambles).FirstOrDefaultAsync(token).ConfigureAwait(false);

				query.GetEagerElement = (db, expr, ps) =>
					query.GetEagerEnumerable(db, expr, ps).Enumerable.FirstOrDefault();

				query.GetEagerElementAsync = async (db, expr, ps, token) =>
				{
					var (enumerable, _, _) = await query.GetEagerEnumerableAsync(db, expr, ps, token).ConfigureAwait(false);
					return await enumerable.FirstOrDefaultAsync(token).ConfigureAwait(false);
				};
			}

			static void GetSingleElement<T>(Query<T> query)
			{
				query.GetElement = (db, expr, preambles) =>
					query.GetResultEnumerable(db, expr, preambles).Single();

				query.GetElementAsync = async (db, expr, preambles, token) =>
					await query.GetResultEnumerable(db, expr, preambles).SingleAsync(token).ConfigureAwait(false);

				query.GetEagerElement = (db, expr, ps) =>
					query.GetEagerEnumerable(db, expr, ps).Enumerable.Single();

				query.GetEagerElementAsync = async (db, expr, ps, token) =>
				{
					var (enumerable, _, _) = await query.GetEagerEnumerableAsync(db, expr, ps, token).ConfigureAwait(false);
					return await enumerable.SingleAsync(token).ConfigureAwait(false);
				};
			}

			static void GetSingleOrDefaultElement<T>(Query<T> query)
			{
				query.GetElement = (db, expr, preambles) =>
					query.GetResultEnumerable(db, expr, preambles).SingleOrDefault();

				query.GetElementAsync = async (db, expr, preambles, token) =>
					await query.GetResultEnumerable(db, expr, preambles).SingleOrDefaultAsync(token).ConfigureAwait(false);

				query.GetEagerElement = (db, expr, ps) =>
					query.GetEagerEnumerable(db, expr, ps).Enumerable.SingleOrDefault();

				query.GetEagerElementAsync = async (db, expr, ps, token) =>
				{
					var (enumerable, _, _) = await query.GetEagerEnumerableAsync(db, expr, ps, token).ConfigureAwait(false);
					return await enumerable.SingleOrDefaultAsync(token).ConfigureAwait(false);
				};
			}

			bool _isJoinCreated;

			public void CreateJoin()
			{
				if (_isJoinCreated)
					return;

				if (Parent == null)
					return;

				SqlTableSource tableSource;

				if (Parent.SelectQuery.From.Tables.Count == 0)
				{
					tableSource = new SqlTableSource(new SelectQuery(), null);
					Parent.SelectQuery.From.Tables.Add(tableSource);
				}
				else
				{
					tableSource = Parent.SelectQuery.From.Tables[0];
				}

				var join = CanBeWeak ? SelectQuery.OuterApply() : SelectQuery.CrossApply();
				join.JoinedTable.IsWeak               = Cardinality.HasFlag(SourceCardinality.Zero);
				join.JoinedTable.Cardinality          = Cardinality;
				join.JoinedTable.IsSubqueryExpression = IsSubqueryExpression;

				tableSource.Joins.Add(join.JoinedTable);

				_isJoinCreated = true;

			}

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if ((flags.IsAssociationRoot() || flags.IsRoot()) && SequenceHelper.IsSameContext(path, this))
				{
					return path;
				}

				if (IsSubQuery)
				{
					CreateJoin();
				}

				var projected = base.MakeExpression(path, flags);

				// SQL reads a subquery that finds no row as NULL. A NOT NULL column read as is has no other NULL, so its value
				// shows the row; any other value can be NULL by itself or pass a converter, so a marker beside it shows the row.
				// A Single reads the marker too: the join behind it makes a second row a second batch row, which the batch's own
				// Single refuses, where a scalar subquery leaves that to the server.
				// A value that is no column of the row - a constant, a client computation - shows nothing of the row at all.
				// A value slot is read as nullable, as the Min / Max check reads it, so a strategy that rebuilds the reader keeps
				// the NULL.
				if (TranslationModifier.StrictElementOperators
					&& _methodKind is MethodKind.First or MethodKind.Single
					&& flags.IsExpression()
					&& !flags.IsForSetProjection())
				{
					var placeholder = projected as SqlPlaceholderExpression;

					if (placeholder != null && _methodKind == MethodKind.First && IsNotNullColumn(placeholder))
					{
						return Expression.Call(
							typeof(FirstSingleContext),
							nameof(ThrowIfEmpty),
							[placeholder.Type],
							placeholder.WithType(placeholder.Type.AsNullable()));
					}

					if (Sequence is DefaultIfEmptyBuilder.DefaultIfEmptyContext defaultIfEmpty
						&& (placeholder != null || SequenceHelper.IsSameContext(path, this)))
					{
						var markerPath = SequenceHelper.CreateSpecialProperty(
							new ContextRefExpression(defaultIfEmpty.ElementType, defaultIfEmpty),
							typeof(int?),
							DefaultIfEmptyBuilder.DefaultIfEmptyContext.NotNullPropName);

						var marker = Builder.BuildExpression(defaultIfEmpty, markerPath);

						return placeholder != null && !placeholder.Type.IsNullableOrReferenceType
							? Expression.Call(
								typeof(FirstSingleContext),
								nameof(ThrowIfNoRowValue),
								[placeholder.Type],
								marker,
								placeholder.WithType(placeholder.Type.AsNullable()))
							: Expression.Call(
								typeof(FirstSingleContext),
								nameof(ThrowIfNoRow),
								[projected.Type],
								marker,
								projected);
					}
				}

				return projected;
			}

			static bool IsNotNullColumn(SqlPlaceholderExpression placeholder)
			{
				return !placeholder.Type.IsNullableOrReferenceType
					&& QueryHelper.GetUnderlyingExpression(placeholder.Sql) is SqlField field
					&& field.ColumnDescriptor?.ValueConverter == null
					&& !placeholder.Sql.CanBeNullable(NullabilityContext.GetContext(placeholder.SelectQuery));
			}

			static TValue ThrowIfEmpty<TValue>(TValue? value)
				where TValue : struct
			{
				if (value is null)
					throw new InvalidOperationException("Sequence contains no elements");

				return value.Value;
			}

			static TValue ThrowIfNoRowValue<TValue>(int? marker, TValue? value)
				where TValue : struct
			{
				if (marker is null)
					throw new InvalidOperationException("Sequence contains no elements");

				return value.GetValueOrDefault();
			}

			static TValue ThrowIfNoRow<TValue>(int? marker, TValue value)
			{
				if (marker is null)
					throw new InvalidOperationException("Sequence contains no elements");

				return value;
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new FirstSingleContext(null, context.CloneContext(Sequence),
					_methodKind, IsSubQuery, IsAssociation, IsSubqueryExpression, CanBeWeak, Cardinality)
				{
					_isJoinCreated = _isJoinCreated,
				};
			}

			public override void Detach()
			{
				if (_isJoinCreated)
				{
					var joins = Parent!.SelectQuery.From.Tables[0].Joins;
					var found = joins.Find(j => j.Table.Source == SelectQuery);
					if (found != null)
					{
						joins.Remove(found);
					}
				}
			}

			public override bool IsSingleElement => true;
		}
	}
}
