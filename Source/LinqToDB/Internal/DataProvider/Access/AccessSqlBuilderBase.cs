using System;
using System.Collections.Generic;
using System.Text;

using LinqToDB.DataProvider;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Access
{
	public abstract class AccessSqlBuilderBase : BasicSqlBuilder
	{
		protected AccessSqlBuilderBase(IDataProvider? provider, MappingSchema mappingSchema, DataOptions dataOptions, ISqlOptimizer sqlOptimizer, SqlProviderFlags sqlProviderFlags)
			: base(provider, mappingSchema, dataOptions, sqlOptimizer, sqlProviderFlags)
		{
		}

		protected AccessSqlBuilderBase(BasicSqlBuilder parentBuilder) : base(parentBuilder)
		{
			_distinctFalseConstants = (parentBuilder as AccessSqlBuilderBase)?._distinctFalseConstants;
		}

		public override    bool IsNestedJoinSupported         => false;
		public override    bool WrapJoinCondition             => true;
		protected override bool IsValuesSyntaxSupported       => false;
		protected override bool SupportsColumnAliasesInSource => false;

		// Unlike SqlCe/YDB - which reject a duplicate root result-column name at the server - Access renders
		// such SQL fine: it auto-qualifies the colliding columns with their source alias (p.ID / d.ID). The
		// need is purely client-side: a raw ToSqlQuery -> Query<T> round-trip maps the result set by name and
		// can't map the qualified/duplicate columns back to the member, so it returns defaults. Forcing final
		// aliases on the collision (PersonID / PersonID_1) fixes that round-trip. It only actually matters for
		// exported SQL (normal execution reads by ordinal), but there's no builder signal to scope it there,
		// so it's forced on every root collision - the extra alias is harmless. #5599 / #5657.
		protected override bool RequiresUniqueRootColumnNames => true;

		#region Skip / Take Support

		protected override string FirstFormat(SelectQuery selectQuery)
		{
			return "TOP {0}";
		}

		#endregion

		protected override bool ParenthesizeJoin(List<SqlJoinedTable> joins) => true;

		protected virtual bool IsDistinctFalseConstantSupported => false;

		HashSet<ISqlExpression>? _distinctFalseConstants;

		// Jet and ACE fail or return a garbage number for a DISTINCT list with a constant zero and a constant False.
		// The cast has to stand at the constant, in a derived table too: a cast of the outer column conflicts with
		// ORDER BY. #6955
		protected override void BuildDistinctModifier(SelectQuery selectQuery)
		{
			base.BuildDistinctModifier(selectQuery);

			if (IsDistinctFalseConstantSupported)
				return;

			var                   hasZero        = false;
			List<ISqlExpression>? falseConstants = null;

			foreach (var column in selectQuery.Select.Columns)
			{
				var expression = GetConstantSource(column.Expression);

				if (expression.HasQueryParameter() || !expression.TryEvaluateExpressionForServer(RenderContext.EvaluationContext, out var value))
					continue;

				if (value is false)
					(falseConstants ??= []).Add(expression);
				else if (value is not (null or bool) && value.Equals(value.GetType().GetDefaultValue()))
					hasZero = true;
			}

			if (hasZero && falseConstants != null)
				(_distinctFalseConstants ??= new(Utils.ObjectReferenceEqualityComparer<ISqlExpression>.Default)).UnionWith(falseConstants);

			static ISqlExpression GetConstantSource(ISqlExpression expression)
			{
				return QueryHelper.UnwrapNullablity(expression) switch
				{
					SqlColumn { Parent.HasSetOperators: false } column                    => GetConstantSource(column.Expression),
					// the evaluator does not read a negation, and -0 is a zero as well
					SqlUnaryExpression { Operation: SqlUnaryOperation.Negation } negation => GetConstantSource(negation.Expr),
					_                                                                     => expression,
				};
			}
		}

		protected override void BuildColumnExpression(SelectQuery? selectQuery, ISqlExpression expr, string? alias,
			ref bool                                               addAlias)
		{
			if (_distinctFalseConstants?.Contains(expr) == true)
			{
				StringBuilder.Append("CBool(");
				base.BuildColumnExpression(selectQuery, expr, alias, ref addAlias);
				StringBuilder.Append(')');
				return;
			}

			if (expr is SqlValue { Value: null } sqlValue)
			{
				// NULL value typization. Critical for UNION, UNION ALL queries.
				//
				var type = sqlValue.ValueType.SystemType.UnwrapNullableType();

				// A converted column carries its model type here while the database only ever sees the stored one,
				// and what goes into the statement has to be something the provider can bind. A duration declared
				// in seconds is a number to Access, and default(TimeSpan) is not a value its driver can take - so
				// the type that decides the default is the stored one whenever the declaration names it.
				if (sqlValue.ValueType.DataType != DataType.Undefined)
				{
					var storedType = SqlDataType.GetDataType(sqlValue.ValueType.DataType).Type.SystemType;

					if (storedType != typeof(object))
						type = storedType.UnwrapNullableType();
				}

				object? defaultValue;
				if (type == typeof(string))
					defaultValue = "";
				else
					defaultValue = DefaultValue.GetValue(type);

				if (defaultValue != null)
				{
					StringBuilder.Append("IIF(False, ");
					BuildValue(sqlValue.ValueType, defaultValue);
					StringBuilder.Append(", NULL)");
					return;
				}
			}

			base.BuildColumnExpression(selectQuery, expr, alias, ref addAlias);
		}

		protected override void BuildIsDistinctPredicate(SqlPredicate.IsDistinct expr)
		{
			StringBuilder.Append("IIF(");
			BuildExpression(Precedence.Comparison, expr.Expr1);
			StringBuilder.Append(" = ");
			BuildExpression(Precedence.Comparison, expr.Expr2);
			StringBuilder.Append(" OR ");
			BuildExpression(Precedence.Comparison, expr.Expr1);
			StringBuilder.Append(" IS NULL AND ");
			BuildExpression(Precedence.Comparison, expr.Expr2);
			StringBuilder
				.Append(" IS NULL, 0, 1) = ")
				.Append(expr.IsNot ? '0' : '1');
		}

		// ^ evaluates left to right, and Wrap leaves an equal-precedence right operand bare. Decided here, not at
		// translation, because the convert visitor drops the numeric casts that can hide a nested power until now;
		// a nullability wrapper (Sql.AsNotNull) survives to here and renders as its operand.
		protected override void BuildBinaryExpression(SqlBinaryExpression expr)
		{
			if (expr is { Operation: "^" } && QueryHelper.UnwrapNullablity(expr.Expr2) is SqlBinaryExpression { Operation: "^" })
			{
				BuildExpression(GetPrecedence(expr), expr.Expr1);
				StringBuilder.Append(" ^ (");
				BuildExpression(expr.Expr2);
				StringBuilder.Append(')');
				return;
			}

			base.BuildBinaryExpression(expr);
		}

		// Access lexes "-2 ^ x" as (-2) ^ x, so a negated power keeps its own parentheses
		protected override void BuildUnaryExpression(SqlUnaryExpression expr)
		{
			if (expr.Operation == SqlUnaryOperation.Negation && QueryHelper.UnwrapNullablity(expr.Expr) is SqlBinaryExpression { Operation: "^" })
			{
				StringBuilder.Append("-(");
				BuildExpression(expr.Expr);
				StringBuilder.Append(')');
				return;
			}

			base.BuildUnaryExpression(expr);
		}

		protected override void BuildUpdateClause(SqlStatement statement, SelectQuery selectQuery,
			SqlUpdateClause                                    updateClause)
		{
			var fromPosition = StringBuilder.Length;
			base.BuildFromClause(statement, selectQuery);
			StringBuilder.Remove(fromPosition, 4).Insert(fromPosition, "UPDATE");
			base.BuildUpdateSet(selectQuery, updateClause);
		}

		protected virtual bool IsCaseExpressionSupported => false;

		protected override void BuildSqlCaseExpression(SqlCaseExpression caseExpression)
		{
			if (IsCaseExpressionSupported)
				base.BuildSqlCaseExpression(caseExpression);
			else
				BuildExpression(ConvertCaseToConditions(caseExpression, 0));
		}

		protected override void BuildSqlConditionExpression(SqlConditionExpression conditionExpression)
		{
			if (IsCaseExpressionSupported)
				base.BuildSqlConditionExpression(conditionExpression);
			else
				BuildSqlConditionExpressionAsFunction("IIF", conditionExpression);
		}

		protected override void BuildDataTypeFromDataType(DbDataType type, bool forCreateTable, bool canBeNull)
		{
			switch (type.DataType)
			{
				case DataType.DateTime  : StringBuilder.Append("DATETIME");                                break;
				case DataType.DateTime2 : StringBuilder.Append("timestamp");                               break;
				default                 : base.BuildDataTypeFromDataType(type, forCreateTable, canBeNull); break;
			}
		}

		public override StringBuilder Convert(StringBuilder sb, string value, ConvertType convertType)
		{
			// https://learn.microsoft.com/en-us/office/troubleshoot/access/error-using-special-characters
			switch (convertType)
			{
				case ConvertType.NameToQueryParameter:
				case ConvertType.NameToCommandParameter:
				case ConvertType.NameToSprocParameter:
					return sb.Append('@').Append(value);

				case ConvertType.NameToQueryField:
				case ConvertType.NameToQueryFieldAlias:
				case ConvertType.NameToQueryTableAlias:
					if (value.Length > 0 && value[0] == '[')
							return sb.Append(value);

					return sb.Append('[').Append(value).Append(']');

				case ConvertType.NameToDatabase  :
				case ConvertType.NameToSchema    :
				case ConvertType.NameToQueryTable:
				case ConvertType.NameToProcedure :
					if (value.Length > 0 && value[0] == '[')
							return sb.Append(value);

					return sb.Append('[').Append(value).Append(']');

				case ConvertType.SprocParameterToName:
					return value.Length > 0 && value[0] == '@'
						? sb.Append(value.AsSpan(1))
						: sb.Append(value);
			}

			return sb.Append(value);
		}

		protected override void BuildCreateTableIdentityAttribute2(SqlField field)
		{
			StringBuilder.Append("IDENTITY");
		}

		protected override void BuildCreateTablePrimaryKey(SqlCreateTableStatement createTable, string pkName, IEnumerable<string> fieldNames)
		{
			AppendIndent();
			StringBuilder.Append("CONSTRAINT ").Append(pkName).Append(" PRIMARY KEY CLUSTERED (");
			StringBuilder.AppendJoinStrings(InlineComma, fieldNames);
			StringBuilder.Append(')');
		}

		public override StringBuilder BuildObjectName(
			StringBuilder sb,
			SqlObjectName name,
			ConvertType objectType = ConvertType.NameToQueryTable,
			bool escape = true,
			TableOptions tableOptions = TableOptions.NotSet,
			bool withoutSuffix = false
		)
		{
			if (name.Database != null)
			{
				(escape ? Convert(sb, name.Database, ConvertType.NameToDatabase) : sb.Append(name.Database))
					.Append('.');
			}

			return escape ? Convert(sb, name.Name, objectType) : sb.Append(name.Name);
		}

		protected override void BuildMergeStatement(SqlMergeStatement merge)
		{
			throw new LinqToDBException($"{Name} provider doesn't support SQL MERGE statement");
		}

		protected virtual bool IsCommentSupported => false;

		protected override StringBuilder BuildSqlComment(StringBuilder sb, SqlComment comment)
		{
			// comments not supported by Access
			return IsCommentSupported ? base.BuildSqlComment(sb, comment) : sb;
		}

		protected override void BuildSubQueryExtensions(SqlStatement statement)
		{
			if (statement.SelectQuery?.SqlQueryExtensions is not null)
			{
				var len = StringBuilder.Length;

				AppendIndent();

				var prefix = Environment.NewLine;

				if (StringBuilder.Length > len)
				{
					var buffer = new char[StringBuilder.Length - len];

					StringBuilder.CopyTo(len, buffer, 0, StringBuilder.Length - len);

					prefix += new string(buffer);
				}

				BuildQueryExtensions(StringBuilder, statement.SelectQuery!.SqlQueryExtensions, null, prefix, Environment.NewLine, Sql.QueryExtensionScope.SubQueryHint);
			}
		}

		protected override void BuildQueryExtensions(SqlStatement statement)
		{
			if (statement.SqlQueryExtensions is not null)
				BuildQueryExtensions(StringBuilder, statement.SqlQueryExtensions, null, " ", null, Sql.QueryExtensionScope.QueryHint);
		}

		protected override void StartStatementQueryExtensions(SelectQuery? selectQuery)
		{
		}

		// Access has no CAST: a parameter that needs an explicit type is wrapped in a conversion function
		// instead, so the type hook does not apply and the rendering itself is overridden.
		protected override void BuildSqlParameterCastExpression(SqlParameterCastExpression parameterCast)
		{
			var parameter = parameterCast.Parameter;

			// A parameter that a later conversion turned into a non-query parameter renders as its literal
			// value - re-parameterising it inside CVar diverges from the base implementation.
			if (!parameter.IsQueryParameter)
			{
				BuildExpression(parameter);
				return;
			}

			var paramValue = parameter.GetParameterValue(RenderContext.EvaluationContext.ParameterValues);

			// 1. Single parameter loose precision when used with CVar
			// 2. Only CVar accepts NULL
			if (paramValue.ProviderValue != null && parameter.Type.DataType is DataType.Single)
				StringBuilder.Append("CSng(");
			else
				StringBuilder.Append("CVar(");

			BuildParameter(parameter);
			StringBuilder.Append(')');
		}

		protected override bool TryConvertParameterToSql(SqlParameterValue paramValue)
		{
			return paramValue.ProviderValue switch
			{
				// Access literals doesn't support less than second precision
				DateTime { Millisecond: not 0 } => false,
				_ => base.TryConvertParameterToSql(paramValue),
			};
		}

		protected override void BuildValue(DbDataType? dataType, object? value)
		{
			// Access literals doesn't support less than second precision
			if (value is DateTime dt && dt.Millisecond != 0)
			{
				BuildParameter(new SqlParameter(dataType ?? MappingSchema.GetDbDataType(typeof(DateTime)), "value", value));
				return;
			}

			base.BuildValue(dataType, value);
		}
	}
}
