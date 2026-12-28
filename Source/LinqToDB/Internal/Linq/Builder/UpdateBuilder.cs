using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall(
		nameof(LinqExtensions.Update),
		nameof(LinqExtensions.UpdateWithOutput),
		nameof(LinqExtensions.UpdateWithOutputInto))]
	sealed class UpdateBuilder : MethodCallBuilder
	{
		#region Update

		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsQueryable && !EntityUpdateBuilder.IsEntityUpdateShape(call);

		static void ExtractSequence(BuildInfo buildInfo, ref IBuildContext sequence, out UpdateContext updateContext)
		{
			if (sequence is UpdateContext current)
			{
				sequence      = current.QuerySequence;
				updateContext = current;
			}
			else
			{
				updateContext = new UpdateContext(sequence, UpdateTypeEnum.Update, new SqlUpdateStatement(sequence.SelectQuery));
			}

			updateContext.LastBuildInfo = buildInfo;
		}

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var updateType = methodCall.Method.Name switch
			{
				nameof(LinqExtensions.UpdateWithOutput)     => UpdateTypeEnum.UpdateOutput,
				nameof(LinqExtensions.UpdateWithOutputInto) => UpdateTypeEnum.UpdateOutputInto,
				_                                           => UpdateTypeEnum.Update,
			};

			var sequence = builder.BuildSequence(new (buildInfo, methodCall.Arguments[0]));

			ExtractSequence(buildInfo, ref sequence, out var updateContext);
			updateContext.UpdateType = updateType;

			var updateStatement  = updateContext.UpdateStatement;
			var genericArguments = methodCall.Method.GetGenericArguments();
			var outputExpression = (LambdaExpression?)methodCall.GetArgumentByName("outputExpression")?.Unwrap();

			Type? objectType;

			static LambdaExpression? RewriteOutputExpression(LambdaExpression? expr)
			{
				if (expr == default) return default;

				var outputType = expr.Parameters[0].Type;
				var param1     = Expression.Parameter(outputType, "source");

				return Expression.Lambda(
					// (source, deleted, inserted) => expr(deleted, inserted)
					expr.Body,
					param1, expr.Parameters[0], expr.Parameters[1]);
			}

			switch (GetOutputMethod(methodCall))
			{
				case OutputMethod.IUpdatable:
				{
					// int Update<T>(this IUpdateable<T> source)

					objectType                = genericArguments[0];
					outputExpression          = RewriteOutputExpression(outputExpression);

					if (updateContext.TargetTable == null)
					{
						var tableContext = SequenceHelper.GetTableOrCteContext(sequence);
						if (tableContext == null)
							throw new LinqToDBException("Cannot find target table for UPDATE statement");

						updateContext.TargetTable = tableContext;
					}

					break;
				}

				case OutputMethod.QueryableSetter:
				{
					// int Update<T>(this IQueryable<T> source, Expression<Func<T,T>> setter)
					// int Update<T>(this IQueryable<T> source, Expression<Func<T,bool>> predicate, Expression<Func<T,T>> setter)
					//

					if (updateContext.TargetTable == null)
					{
						var tableContext = SequenceHelper.GetTableOrCteContext(sequence);
						if (tableContext == null)
							throw new LinqToDBException("Cannot find target table for UPDATE statement");

						updateContext.TargetTable = tableContext;
					}

					var setterExpr = methodCall.Arguments[1].Unwrap();
					if (setterExpr is LambdaExpression && methodCall.Arguments.Count == 3 && updateType == UpdateTypeEnum.Update)
					{
						sequence = builder.BuildWhere(
							sequence,
							condition: methodCall.Arguments[1].UnwrapLambda(),
							enforceHaving: false,
							out var error
						);

						if (sequence == null)
							return BuildSequenceResult.Error(error ?? methodCall);

						setterExpr = methodCall.Arguments[2].Unwrap();
					}

					if (sequence.SelectQuery.Select.SkipValue != null || !sequence.SelectQuery.Select.OrderBy.IsEmpty)
						sequence = new SubQueryContext(sequence);

					if (setterExpr is LambdaExpression lambda)
					{
						setterExpr = SequenceHelper.PrepareBody(lambda, sequence);
					}

					updateContext.QuerySequence = sequence;
					updateStatement.SelectQuery = sequence.SelectQuery;
					objectType                  = genericArguments[0];

					var targetRef = new ContextRefExpression(objectType, updateContext.TargetTable);
					var sourceRef = SequenceHelper.CreateRef(sequence);

					ParseSetter(builder, targetRef, sourceRef, setterExpr, updateContext.SetExpressions);

					outputExpression = RewriteOutputExpression(outputExpression);

					break;
				}

				case OutputMethod.QueryableTarget:
				{
					// int Update<TSource,TTarget>(this IQueryable<TSource> source, ITable<TTarget> target, Expression<Func<TSource,TTarget>> setter)
					// int Update<TSource,TTarget>(this IQueryable<TSource> source, Expression<Func<TSource,TTarget>> target, Expression<Func<TSource,TTarget>> setter)
					//

					objectType = genericArguments[1];
					var expr = methodCall.Arguments[1].Unwrap();
					IBuildContext into;

					var setter     = methodCall.Arguments[2].UnwrapLambda();
					var setterExpr = SequenceHelper.PrepareBody(setter, sequence);

					if (expr is LambdaExpression lambda)
					{
						var body = SequenceHelper.PrepareBody(lambda, sequence);

						var tableContext = SequenceHelper.GetTableOrCteContext(builder, body);

						if (tableContext == null)
						{
							throw new LinqToDBException("Cannot retrieve Table for update.");
						}

						updateContext.TablePath = body;
						updateContext.TargetTable   = tableContext;
					}
					else
					{
						into = builder.BuildSequence(new BuildInfo(buildInfo, expr, new SelectQuery()));
						var sequenceTableContext = SequenceHelper.GetTableOrCteContext(sequence);
						var intoTableContext     = SequenceHelper.GetTableContext(into);

						if (intoTableContext == null)
						{
							throw new LinqToDBException("Cannot retrieve Table for update.");
						}

						if (intoTableContext.SqlTable.SqlQueryExtensions?.Count > 0)
							throw new LinqToDBException("Could not update table which has Query extensions.");

						if (sequenceTableContext == null)
						{
							// trying to detect join table in projection
							//

							var sequenceRefExpression = new ContextRefExpression(sequence.ElementType, sequence);
							var projection            = builder.BuildExtractExpression(sequence, sequenceRefExpression);

							var collectedTables = CollectTables(builder, projection, sequenceRefExpression, intoTableContext.ObjectType);

							if (collectedTables.Count == 0)
								throw new LinqToDBException("Could not find join table for update query.");

							if (collectedTables.Count > 1)
								throw new LinqToDBException("Could not find join table for update query. Ambiguous tables.");

							var kvp = collectedTables.First();

							updateContext.TablePath = kvp.Value;
							sequenceTableContext    = kvp.Key;
						}

						if (sequenceTableContext is TableBuilder.TableContext stctx && QueryHelper.IsEqualTables(stctx.SqlTable, intoTableContext.SqlTable, false))
						{
							intoTableContext = stctx;
						}
						else
						{
							// create join between tables
							//

							var sequenceRef = new ContextRefExpression(sequenceTableContext.ObjectType, sequenceTableContext);
							var intoRef     = new ContextRefExpression(sequenceTableContext.ObjectType, into);

							var compareSearchCondition = builder.GenerateComparison(sequenceTableContext, sequenceRef, intoRef, BuildPurpose.Sql);
							sequenceTableContext.SelectQuery.Where.ConcatSearchCondition(compareSearchCondition);
							updateStatement.Update.HasComparison = true;
						}

						updateContext.TargetTable = intoTableContext;
					}

					var targetRef = new ContextRefExpression(objectType, updateContext.TargetTable);
					var sourceRef = SequenceHelper.CreateRef(sequence);

					ParseSetter(builder, targetRef, sourceRef, setterExpr, updateContext.SetExpressions);

					break;
				}

				default:
					throw new InvalidOperationException("Unknown Output Method");
			}

			if (updateContext.SetExpressions.Count == 0)
				throw new LinqToDBException("Update query has no setters defined.");

			if (updateType == UpdateTypeEnum.Update)
				return BuildSequenceResult.FromContext(updateContext);

			if (updateContext.TargetTable == null)
				throw new InvalidOperationException();

			var (deletedContext, insertedContext) = CreateDeletedInsertedContexts(builder, updateContext.TargetTable, out _);

			updateStatement.Output = new SqlOutputClause();

			if (updateType == UpdateTypeEnum.UpdateOutput)
			{
				updateContext.OutputExpression = outputExpression;

				return BuildSequenceResult.FromContext(updateContext);
			}
			else // updateType == UpdateType.UpdateOutputInto
			{
				static LambdaExpression BuildDefaultOutputExpression(Type outputType)
				{
					var param1 = Expression.Parameter(outputType, "source");
					var param2 = Expression.Parameter(outputType, "deleted");
					var param3 = Expression.Parameter(outputType, "inserted");

					return Expression.Lambda(
						// (source, deleted, inserted) => inserted
						param3,
						param1, param2, param3);
				}

				var outputTable = methodCall.GetArgumentByName("outputTable")!;
				var destination = builder.BuildSequence(new BuildInfo(buildInfo, outputTable, new SelectQuery()));

				var destinationContext = SequenceHelper.GetTableContext(destination);
				if (destinationContext == null)
					throw new InvalidOperationException();

				var destinationRef = new ContextRefExpression(destinationContext.ObjectType, destinationContext);

				outputExpression ??= BuildDefaultOutputExpression(objectType);

				var outputBody = SequenceHelper.PrepareBody(outputExpression, sequence, deletedContext, insertedContext);

				var sourceRef         = SequenceHelper.CreateRef(sequence);
				var outputExpressions = new List<SetExpressionEnvelope>();
				ParseSetter(builder, destinationRef, sourceRef, outputBody, outputExpressions);

				InitializeSetExpressions(builder, destinationContext, sequence, outputExpressions, updateStatement.Output.OutputItems, false);

				updateStatement.Output.OutputTable = destinationContext.SqlTable;

				return BuildSequenceResult.FromContext(updateContext);
			}
		}

		Dictionary<ITableContext, Expression> CollectTables(ExpressionBuilder builder, Expression expr, Expression rooExpr, Type objectType)
		{
			var result = new Dictionary<ITableContext, Expression>();

			Expression Combine(Expression current, List<MemberInfo> path)
			{
				return path.Aggregate(current, Expression.MakeMemberAccess);
			}

			void Collect(Expression current, List<MemberInfo> path)
			{
				if (current is ContextRefExpression or MemberExpression)
				{
					var tableCtx = SequenceHelper.GetTableOrCteContext(builder, current);
					if (tableCtx != null && tableCtx.ObjectType == objectType && !result.ContainsKey(tableCtx))
					{
						result.Add(tableCtx, Combine(rooExpr, path));
					}
				}
				else if (current is SqlGenericConstructorExpression constructor)
				{
					foreach (var assignment in constructor.Assignments)
					{
						path.Add(assignment.MemberInfo);
						Collect(assignment.Expression, path);
						path.RemoveAt(path.Count - 1);
					}
				}
				else
				{
					var parsed = builder.ParseGenericConstructor(current, ProjectFlags.SQL, null);
					if (!ReferenceEquals(parsed, current))
					{
						Collect(parsed, path);
					}
				}
			}

			Collect(expr, new List<MemberInfo>());

			return result;
		}

		public static (IBuildContext deleted, IBuildContext inserted) CreateDeletedInsertedContexts(ExpressionBuilder builder, ITableContext targetTableContext, out IBuildContext outputContext)
		{
			// create separate query for output
			var outputSelectQuery = new SelectQuery();

			IBuildContext deletedContext;
			IBuildContext insertedContext;
			if (targetTableContext is CteTableContext cteTable)
			{
				insertedContext = new CteTableContext(builder.GetTranslationModifier(), builder, null,
					cteTable.ObjectType, outputSelectQuery, cteTable.CteContext);
				deletedContext = new CteTableContext(builder.GetTranslationModifier(), builder, null,
					cteTable.ObjectType, outputSelectQuery, cteTable.CteContext);
			}
			else if (targetTableContext is TableBuilder.TableContext tableContext)
			{
				insertedContext = new TableBuilder.TableContext(builder.GetTranslationModifier(), builder, targetTableContext.MappingSchema, outputSelectQuery, tableContext.SqlTable, false);
				deletedContext  = new TableBuilder.TableContext(builder.GetTranslationModifier(), builder, targetTableContext.MappingSchema, outputSelectQuery, tableContext.SqlTable, false);
			}
			else
			{
				throw new InvalidOperationException("Unexpected table context type: " + targetTableContext.GetType().Name);
			}

			outputContext = deletedContext;

			outputSelectQuery.From.Tables.Clear();

			insertedContext = new AnchorContext(null, insertedContext, SqlAnchor.AnchorKindEnum.Inserted);
			deletedContext  = new AnchorContext(null, deletedContext, SqlAnchor.AnchorKindEnum.Deleted);

			return (deletedContext, insertedContext);
		}

		public enum UpdateTypeEnum
		{
			Update,
			UpdateOutput,
			UpdateOutputInto,
		}

		enum OutputMethod
		{
			IUpdatable,
			QueryableSetter,
			QueryableTarget,
		}

		static OutputMethod GetOutputMethod(MethodCallExpression methodCall)
		{
			if (typeof(IUpdatable<>).IsSameOrParentOf(methodCall.Arguments[0].Type))
				return OutputMethod.IUpdatable;

			var parameters = methodCall.Method.GetParameters()!;
			return parameters[1].Name switch
			{
				"predicate" => OutputMethod.QueryableSetter,
				"setter"    => OutputMethod.QueryableSetter,
				_           => OutputMethod.QueryableTarget,
			};
		}

		#endregion

		#region Helpers

		internal static void InitializeSetExpressions(
			ExpressionBuilder           builder,
			IBuildContext               fieldsContext,
			IBuildContext               valuesContext,
			List<SetExpressionEnvelope> envelopes,
			List<SqlSetExpression>      items,
			bool                        createColumns
			)
		{
			ISqlExpression GetFieldExpression(Expression fieldExpr, bool isPureExpression)
			{
				var sql = builder.ConvertToSql(fieldsContext, fieldExpr, isPureExpression : isPureExpression);
				return sql;
			}

			// A setter's value is written, not read into .NET.
			using var outside = builder.UsingOutsideProjectionValue();

			SqlSetExpression  setExpression;
			ColumnDescriptor? columnDescriptor = null;

			foreach (var envelope in envelopes)
			{
				var fieldExpression = envelope.FieldExpression;
				var valueExpression = envelope.ValueExpression;

				var column = GetFieldExpression(fieldExpression, valueExpression == null);
				columnDescriptor = QueryHelper.GetColumnDescriptor(column);
				setExpression    = new SqlSetExpression(column, null);

				if (valueExpression != null)
				{
					if (valueExpression.Unwrap() is LambdaExpression lambda)
					{
						valueExpression = lambda.Body;
					}
					else
					{
						valueExpression = ResolveBoxedValueConversion(builder, ConvertSetterValue(valueExpression, fieldExpression.Type));
					}

					var sql = ApplyConversions(column, valueExpression, envelope.ForceParameter);

					sql = createColumns
						? valuesContext.SelectQuery.Select.AddNewColumn(sql)
						: sql;

					setExpression.Expression = sql;
				}

				items.Add(setExpression);
			}

			// local functions

			ISqlExpression ApplyConversions(ISqlExpression field, Expression value, bool forceParameter)
			{
				var descriptor = QueryHelper.GetColumnDescriptor(field);

				using var savedDescriptor = builder.UsingColumnDescriptor(descriptor);

				var buildFlags = BuildFlags.ForceOuter;
				if (forceParameter)
					buildFlags |= BuildFlags.ForceParameter;

				Expression? sqlExpr = null;

				if (field is SqlRowExpression row)
				{
					for (int i = 0; i < row.Values.Length; i++)
					{
						var rowField = row.Values[i];
						var rowDescriptor = QueryHelper.GetColumnDescriptor(rowField);
						if (rowDescriptor?.ValueConverter != null)
						{
							var throwConversionError = true;
							sqlExpr ??= builder.BuildSqlExpression(valuesContext, value, BuildPurpose.Sql, buildFlags);

							// validate that value for row expression is from table
							if (sqlExpr is SqlPlaceholderExpression placeholderUpdate)
							{
								if (QueryHelper.GetUnderlyingExpression(placeholderUpdate.Sql) is SqlRowExpression valuesRow && valuesRow.Values.Length > i)
								{
									// SqlParameter and SqlValue should have the value they hold be converted
									// but this is unsupported because when the SqlParameter was built the
									// column context was not available because of Sql.Row.
									//
									// Setting a direct value doesn't need to be in a Row(..),
									// as Row and scalar setters can be mixed, so this isn't a strong limitation.
									if (valuesRow.Values[i] is not (SqlParameter or SqlValue))
										throwConversionError = false;
								}
							}

							if (throwConversionError)
								throw new LinqToDBException($"Value converters on row expression elements are only supported when the corresponding value is a direct SQL field/source expression. Column '{rowField}' has a value converter defined, but the assignment value cannot be mapped directly.");
						}
					}
				}

				sqlExpr ??= builder.BuildSqlExpression(valuesContext, value, BuildPurpose.Sql, buildFlags);

				var valueConverter = columnDescriptor?.ValueConverter;
				if (valueConverter != null)
				{
					if (sqlExpr is SqlPlaceholderExpression placeholderUpdate)
					{
						if (NeedsConversion(placeholderUpdate.Sql, columnDescriptor))
						{
							if (valueConverter.ToProviderExpression.Parameters.Count != 1)
								throw new InvalidOperationException("ToProviderExpression should have exactly one parameter.");

							var converted = valueConverter.ToProviderExpression.GetBody(value);
							converted = builder.BuildSqlExpression(valuesContext, converted, BuildPurpose.Sql, buildFlags);

							// a conversion SQL cannot express leaves a server-side value unconverted
							if (converted is SqlPlaceholderExpression)
								sqlExpr = converted;
						}
					}
				}

				if (sqlExpr is not SqlPlaceholderExpression placeholder)
				{
					if (sqlExpr is SqlErrorExpression errorExpr)
						throw errorExpr.CreateException();

					throw SqlErrorExpression.CreateException(sqlExpr, null);
				}

				return placeholder.Sql;
			}

			static bool NeedsConversion(ISqlExpression sqlExpression, ColumnDescriptor? targetDescriptor)
			{
				if (sqlExpression is SqlParameter or SqlValue or SqlColumn or SqlFieldBase)
					return false;

				if (sqlExpression is SqlAnchor anchor)
					return NeedsConversion(anchor.SqlExpression, targetDescriptor);

				// A SqlExpression / SqlFunction whose argument tree references the target column
				// is assumed to be a server-side operation that transforms the stored value while
				// preserving its storage format (e.g. jsonb_set("Data", ARRAY[...], ...) — both
				// the input and the output are jsonb). When the function does not reference the
				// target column, its return type is whatever the user's CLR signature declares,
				// and the column's value converter must still wrap the result — otherwise a
				// [Sql.Expression]/[Sql.Function] returning a CLR value (e.g. bool over an
				// unrelated column) is assigned directly to a column whose storage type differs
				// (e.g. CHAR(1)), producing invalid SQL.
				if (sqlExpression is SqlParameterizedExpressionBase parameterized and (SqlExpression or SqlFunction))
				{
					if (targetDescriptor == null)
						return true;

					foreach (var p in parameterized.Parameters)
					{
						var found = p.Find(targetDescriptor, static (target, e) =>
							e is ISqlExpression sub
								&& ReferenceEquals(QueryHelper.GetColumnDescriptor(sub), target));
						if (found != null)
							return false;
					}

					return true;
				}

				return true;
			}
		}

		static readonly MethodInfo _convertBoxedValueMethodInfo = MemberHelper.MethodOfGeneric(() => ConvertBoxedValue<int>(null));

		/// <summary>
		/// Converts a setter's value to <paramref name="type"/>. A boxed value converts from the type it holds; a plain
		/// conversion would only unbox that exact type.
		/// </summary>
		internal static Expression ConvertSetterValue(Expression value, Type type)
		{
			if (value.Type == type)
				return value;

			if (value.Type == typeof(object))
			{
				// Boxed from the column's own type: built like the unboxed value, so SQL can compute DateTime.Now.
				// A nullable value of a non-nullable column keeps the conversion, which throws for null.
				if (value is UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Operand: var boxed }
					&& (boxed.Type == type || boxed.Type == type.UnwrapNullableType()))
				{
					return boxed.Type == type ? boxed : Expression.Convert(boxed, type);
				}

				return Expression.Convert(value, type, _convertBoxedValueMethodInfo.MakeGenericMethod(type));
			}

			// Expression.Convert has no conversion between decimal and an enum.
			var from     = value.Type.UnwrappedNullableType;
			var to       = type.UnwrappedNullableType;
			var enumType = from == typeof(decimal) && to.IsEnum ? to : to == typeof(decimal) && from.IsEnum ? from : null;

			if (enumType != null)
			{
				var number = Enum.GetUnderlyingType(enumType);
				value = Expression.Convert(value, value.Type.IsNullableType ? number.AsNullable() : number);
			}

			return Expression.Convert(value, type);
		}

		/// <summary>
		/// Gives a boxed value that SQL computes the plain conversion back, and converts one that is written as a constant.
		/// Needs the setter's parameters bound: until then an entity builder's value over its source item does not look
		/// computable on the client.
		/// </summary>
		static Expression ResolveBoxedValueConversion(ExpressionBuilder builder, Expression value)
		{
			if (value is not UnaryExpression { Method: { IsGenericMethod: true } method } convert
				|| method.GetGenericMethodDefinition() != _convertBoxedValueMethodInfo)
			{
				return value;
			}

			if (!builder.CanBeEvaluatedOnClient(convert.Operand))
				return Expression.Convert(convert.Operand, convert.Type);

			// BuildConstant would write the value without the conversion around it. A bare constant is the argument of
			// .Set(selector, value), which becomes a parameter.
			if (convert.Operand is ConstantExpression || !builder.CanBeConstant(value))
				return value;

			var converted = builder.EvaluateExpression(value);

			// (object)DateTime.Now.Second counts as a constant too: the query cache has to compare it on each run.
			builder.ParametersContext.MarkAsValue(value, converted);

			return Expression.Constant(converted, value.Type);
		}

		static T? ConvertBoxedValue<T>(object? value)
		{
			if (value is T typed)
				return typed;

			if (value.IsNullValue)
			{
				if (!typeof(T).IsNullableOrReferenceType)
					throw new LinqToDBConvertException($"Cannot convert null to type '{typeof(T).FullName}'.");

				return default;
			}

			var type     = typeof(T).UnwrapNullableType();
			var fromType = value.GetType();
			var toEnum   = type.IsEnum && fromType.IsNumberType;
			var target   = toEnum ? Enum.GetUnderlyingType(type) : type;

			// Enums convert through their numbers: the converters would take a number for a [MapValue] one.
			if (value is Enum && target.IsNumberType)
				value = Convert.ChangeType(value, Enum.GetUnderlyingType(fromType), CultureInfo.InvariantCulture);

			var converted = IsConversionLossy(value, target) ? null : Converter.ChangeType(value, target);

			var overflow  = converted is float single
				&& (FloatingPointHelper.IsPositiveInfinity(single) || FloatingPointHelper.IsNegativeInfinity(single))
				&& !(value is double number && (FloatingPointHelper.IsPositiveInfinity(number) || FloatingPointHelper.IsNegativeInfinity(number)));

			if (converted == null || overflow)
				throw new LinqToDBConvertException($"Cannot convert value '{value}' of type '{fromType.FullName}' to type '{typeof(T).FullName}'.");

			return (T)(toEnum ? Enum.ToObject(type, converted) : converted);

			// The converters truncate fractions and longer strings, skip ',' in numbers and read numbers as ticks.
			static bool IsConversionLossy(object value, Type target)
			{
				return value switch
				{
					decimal m when target.IsIntegerType => m % 1 != 0,
					double d  when target.IsIntegerType => d % 1 != 0,
					float f   when target.IsIntegerType => f % 1 != 0,
					string s  when target.IsNumberType  => s.Contains(',', StringComparison.Ordinal),
					string s  when target == typeof(char) => s.Length != 1,
					_ => value.GetType().IsNumberType && !target.IsNumberType && target != typeof(string),
				};
			}
		}

		static void ParseSet(
			ExpressionBuilder           builder,
			IBuildContext               buildContext,
			Expression                  fieldExpression,
			Expression                  valueExpression,
			List<SetExpressionEnvelope> envelopes,
			bool                        forceParameters)
		{
			var field = fieldExpression;
			while (EntityBuilderParser.TryUnwrapFieldSelector(field, out var operand))
				field = operand;

			// The value converts straight to the column's type: through the selector's own types,
			// .Set(x => Sql.Property<int>(x, "Usd"), 1.5) would write 1. The outer type can be the column's own:
			// a decimal value makes that selector (decimal)Sql.Property<int>(x, "Usd").
			if (!ReferenceEquals(fieldExpression, field)
				&& (fieldExpression.Type == typeof(object) || (IsNumber(fieldExpression.Type) && IsNumber(field.Type))))
			{
				valueExpression = ConvertSetterValue(valueExpression, field.Type);
				fieldExpression = field;
			}

			// Other pairs can lack a direct conversion (decimal to an enum), so the value goes back through the selector's types.
			while (EntityBuilderParser.TryUnwrapFieldSelector(fieldExpression, out var inner))
			{
				if (inner.Type != fieldExpression.Type)
					valueExpression = ConvertSetterValue(valueExpression, inner.Type);

				fieldExpression = inner;
			}

			var correctedField = builder.BuildSqlExpression(buildContext, fieldExpression);

			if (correctedField is SqlGenericConstructorExpression fieldGeneric)
			{
				var correctedValue = builder.BuildSqlExpression(buildContext, valueExpression);

				if (correctedValue is not SqlGenericConstructorExpression valueGeneric)
					throw SqlErrorExpression.CreateException(valueExpression, null);

				var pairs =
					from f in fieldGeneric.Assignments
					join v in valueGeneric.Assignments on f.MemberInfo equals v.MemberInfo
					select (f, v);

				foreach (var (f, v) in pairs)
				{
					ParseSet(builder, buildContext, f.Expression, v.Expression, envelopes, false);
				}
			}
			else
			{
				envelopes.Add(new SetExpressionEnvelope(correctedField.UnwrapConvert(), valueExpression, forceParameters));
			}

			static bool IsNumber(Type type)
			{
				return type.IsNumberType && !type.UnwrappedNullableType.IsEnum;
			}
		}

		internal static void ParseSet(
			ContextRefExpression        targetRef,
			Expression                  fieldExpression,
			Expression                  valueExpression,
			List<SetExpressionEnvelope> envelopes,
			bool                        forceParameters)
		{
			ParseSet(targetRef.BuildContext.Builder, targetRef.BuildContext, fieldExpression, valueExpression, envelopes, forceParameters);
		}

		/// <summary>
		/// Retypes <paramref name="target"/> to <paramref name="memberInfo"/>'s declaring type when the
		/// member is declared on a subtype of what the target currently carries.
		/// </summary>
		/// <remarks>
		/// A setter may construct a type derived from the table's entity type, as in
		/// <c>GetTable&lt;Base&gt;().Insert(() =&gt; new Derived { ... })</c>; an output projection over an
		/// inheritance root carries the subtypes' columns for the same reason. Either way the member is
		/// declared on a subtype while the target carries the table's type, a pairing
		/// <see cref="Expression.MakeMemberAccess(Expression, MemberInfo)"/> rejects. Retyping is enough for
		/// the column to resolve in the reported shape: the subtype's <see cref="ColumnDescriptor"/> is
		/// merged into the base entity descriptor unless its member name collides with an already-merged
		/// one, and the field lookup compares members by name and declaring-type relationship rather than
		/// by the target's type. Requiring a same-or-parent relation rather than plain name equality is
		/// also what keeps two sibling-declared members of the same name from matching each other.
		/// </remarks>
		static Expression EnsureDeclaringType(Expression target, MemberInfo memberInfo)
			=> memberInfo.DeclaringType?.IsAssignableFrom(target.Type) == false
				? SequenceHelper.EnsureType(target, memberInfo.DeclaringType)
				: target;

		internal static void ParseSetter(
			ExpressionBuilder           builder,
			ContextRefExpression        targetRef,
			ContextRefExpression        sourceRef,
			Expression                  setterExpression,
			List<SetExpressionEnvelope> envelopes)
		{
			var correctedSetter = builder.ParseGenericConstructor(setterExpression, ProjectFlags.SQL, null);

			if (correctedSetter is not SqlGenericConstructorExpression)
			{
				correctedSetter = builder.BuildSqlExpression(sourceRef.BuildContext, correctedSetter);
			}

			switch (correctedSetter)
			{
				case SqlGenericConstructorExpression generic:
				{
					foreach (var assignment in generic.Assignments)
					{
						var memberAccess = Expression.MakeMemberAccess(EnsureDeclaringType(targetRef, assignment.MemberInfo), assignment.MemberInfo);

						ParseSet(builder, sourceRef.BuildContext, memberAccess, assignment.Expression, envelopes, false);
					}

					foreach (var parameter in generic.Parameters)
					{
						if (parameter.MemberInfo != null)
						{
							var memberAccess = Expression.MakeMemberAccess(EnsureDeclaringType(targetRef, parameter.MemberInfo), parameter.MemberInfo);

							ParseSet(builder, sourceRef.BuildContext, memberAccess, parameter.Expression, envelopes, false);
						}
					}

					break;
				}

				case SqlPlaceholderExpression { Sql: SqlValue { Value: null } }:
				case ConstantExpression { Value: null }:
					return;

				default:
					throw new NotSupportedException();
			}
		}

		[DebuggerDisplay("{FieldExpression} = {ValueExpression}")]
		public sealed class SetExpressionEnvelope
		{
			public SetExpressionEnvelope(Expression fieldExpression, Expression? valueExpression, bool forceParameter)
			{
				FieldExpression = fieldExpression;
				ValueExpression = valueExpression;
				ForceParameter  = forceParameter;
			}

			public Expression  FieldExpression { get; }
			public Expression? ValueExpression { get; }
			public bool        ForceParameter  { get; }
		}

		#endregion

		#region UpdateContext

		public sealed class UpdateContext : PassThroughContext
		{
			public UpdateContext(IBuildContext querySequence, UpdateTypeEnum updateType, SqlUpdateStatement updateStatement)
				: base(querySequence, querySequence.SelectQuery)
			{
				UpdateStatement = updateStatement;
				UpdateType      = updateType;
			}

			public SqlUpdateStatement         UpdateStatement { get; }
			public UpdateTypeEnum             UpdateType      { get; set; }

			public Expression? TablePath { get; set; }

			public ITableContext? TargetTable
			{
				get;
				set
				{
					field = value;

					UpdateStatement.Update.Table = value?.NamedTable;
				}
			}

			public IBuildContext QuerySequence
			{
				get => Context;
				set
				{
					Context     = value;
					SelectQuery = Context.SelectQuery;
				}
			}

			public BuildInfo?                  LastBuildInfo  { get; set; }
			public List<SetExpressionEnvelope> SetExpressions { get; } = new ();

			public LambdaExpression? OutputExpression { get; set; }

			public SelectQuery? OutputQuery { get; set; }

			public void FinalizeSetters()
			{
				var update = UpdateStatement.Update;

				if (update.Items.Count > 0 || LastBuildInfo == null)
					return;

				if (TargetTable == null)
				{
					throw new LinqToDBException("Update query has no defined target table.");
				}

				var tableContext = TargetTable;

				update.Table                = tableContext?.NamedTable;
				UpdateStatement.SelectQuery = QuerySequence.SelectQuery;

				SetExpressions.RemoveDuplicatesFromTail((s1, s2) =>
					ExpressionEqualityComparer.Instance.Equals(s1.FieldExpression, s2.FieldExpression));

				InitializeSetExpressions(Builder, TargetTable, QuerySequence, SetExpressions, update.Items, true);
			}

			public override void SetRunQuery<T>(Query<T> query, Expression expr)
			{
				switch (UpdateType)
				{
					case UpdateTypeEnum.Update:
					{
						QueryRunner.SetNonQueryQuery(query);
						break;
					}
					case UpdateTypeEnum.UpdateOutput:
					{
						var mapper = Builder.BuildMapper<T>(SelectQuery, expr);
						QueryRunner.SetRunQuery(query, mapper);
						break;
					}
					case UpdateTypeEnum.UpdateOutputInto:
					{
						QueryRunner.SetNonQueryQuery(query);
						break;
					}
					default:
						throw new InvalidOperationException($"Unexpected update type: {UpdateType}");
				}
			}

			static IEnumerable<(Expression path, SqlGenericConstructorExpression generic)> FindForRightProjectionPath(SqlGenericConstructorExpression generic, Expression currentPath, Type objecType)
			{
				if (generic.Type == objecType)
					yield return (currentPath, generic);

				// search for nesting
				foreach (var assignment in generic.Assignments)
				{
					if (assignment.Expression is SqlGenericConstructorExpression subGeneric)
					{
						var newPath = Expression.MakeMemberAccess(currentPath, assignment.MemberInfo);
						foreach (var sub in FindForRightProjectionPath(subGeneric, newPath, objecType))
							yield return sub;
					}
				}
			}

			static Expression BuildDefaultOutputExpression(Type outputType, IBuildContext insertedContext, IBuildContext deletedContext)
			{
				var returnType   = typeof(UpdateOutput<>).MakeGenericType(outputType);

				var insertedExpr = new ContextRefExpression(outputType, insertedContext);
				var deletedExpr  = new ContextRefExpression(outputType, deletedContext);

				return
					// new UpdateOutput<T> { Deleted = deleted, Inserted = inserted, }
					Expression.MemberInit(
						Expression.New(returnType),
						Expression.Bind(returnType.GetProperty(nameof(UpdateOutput<>.Deleted))!, deletedExpr),
						Expression.Bind(returnType.GetProperty(nameof(UpdateOutput<>.Inserted))!, insertedExpr));
			}

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if (SequenceHelper.IsSameContext(path, this) && flags.HasFlag(ProjectFlags.Expression))
				{
					FinalizeSetters();

					if (UpdateType == UpdateTypeEnum.UpdateOutput)
					{
						if (TargetTable == null)
							throw new InvalidOperationException();

						UpdateStatement.Output ??= new SqlOutputClause();

						OutputQuery ??= new SelectQuery();
						var outputSelectQuery = OutputQuery;

						var insertedDeletedRoot = QuerySequence;
						if (TablePath != null)
						{
							insertedDeletedRoot = new SelectContext(Parent, TablePath, QuerySequence, QuerySequence.SelectQuery, false);
						}

						var insertedContext = new AnchorContext(Parent, insertedDeletedRoot, SqlAnchor.AnchorKindEnum.Inserted);
						var deletedContext  = new AnchorContext(Parent, insertedDeletedRoot, SqlAnchor.AnchorKindEnum.Deleted);

						var outputBody = OutputExpression == null
							? BuildDefaultOutputExpression(TargetTable.ObjectType, insertedContext, deletedContext)
							: SequenceHelper.PrepareBody(OutputExpression, QuerySequence, deletedContext, insertedContext);

						var selectContext     = new SelectContext(Parent, outputBody, insertedContext, false);
						var outputRef         = new ContextRefExpression(path.Type, selectContext);
						var outputExpressions = new List<SetExpressionEnvelope>();

						var sqlExpr = Builder.BuildSqlExpression(selectContext, outputRef);
						sqlExpr = SequenceHelper.CorrectSelectQuery(sqlExpr, outputSelectQuery);

						if (sqlExpr is SqlPlaceholderExpression)
							outputExpressions.Add(new SetExpressionEnvelope(sqlExpr, sqlExpr, false));
						else
							ParseSetter(Builder, outputRef, outputRef, sqlExpr, outputExpressions);

						var setItems = new List<SqlSetExpression>();
						InitializeSetExpressions(Builder, selectContext, selectContext, outputExpressions, setItems, false);

						UpdateStatement.Output!.OutputColumns = setItems.Select(c => c.Column).ToList();

						return sqlExpr;
					}

					return Expression.Default(path.Type);
				}

				return base.MakeExpression(path, flags);
			}

			public override IBuildContext Clone(CloningContext context)
			{
				throw new NotSupportedException();
			}

			public override SqlStatement GetResultStatement()
			{
				return UpdateStatement;
			}
		}

		#endregion

		#region Set

		[BuildsMethodCall(nameof(LinqExtensions.Set))]
		internal sealed class Set : MethodCallBuilder
		{
			public static bool CanBuildMethod(MethodCallExpression call)
				=> call.IsQueryable;

			protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder,
				MethodCallExpression                                                 methodCall, BuildInfo buildInfo)
			{
				var sequence = builder.BuildSequence(new BuildInfo(buildInfo, methodCall.Arguments[0]));

				ExtractSequence(buildInfo, ref sequence, out var updateContext);

				var extract  = methodCall.Arguments[1].UnwrapLambda();
				var update   = methodCall.Arguments.Count > 2 ? methodCall.Arguments[2] : null;

				var extractExpr = SequenceHelper.PrepareBody(extract, sequence);
				if (updateContext.TargetTable == null)
				{
					var tableContext = SequenceHelper.GetTableOrCteContext(builder, extractExpr);
					updateContext.TargetTable = tableContext;
				}

				if (update == null)
				{
					if (updateContext.TargetTable == null)
					{
						var tableContext = SequenceHelper.GetTableOrCteContext(sequence);
						updateContext.TargetTable = tableContext;
					}

					// we have first lambda as whole update field part

					updateContext.SetExpressions.Add(new SetExpressionEnvelope(extractExpr, null, false));
				}
				else
				{
					var updateExpr      = update;
					var forceParameters = true;

					if (updateExpr.Unwrap() is LambdaExpression lambda)
					{
						forceParameters = false;
						updateExpr      = SequenceHelper.PrepareBody(lambda, sequence);
					}

					ParseSet(builder, sequence, extractExpr, updateExpr, updateContext.SetExpressions, forceParameters);
				}

				return BuildSequenceResult.FromContext(updateContext);
			}
		}

		#endregion
	}
}
