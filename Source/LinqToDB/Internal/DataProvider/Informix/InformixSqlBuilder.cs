using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;

using LinqToDB.DataProvider;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Informix
{
	public partial class InformixSqlBuilder : BasicSqlBuilder
	{
		public InformixSqlBuilder(IDataProvider? provider, MappingSchema mappingSchema, DataOptions dataOptions, ISqlOptimizer sqlOptimizer, SqlProviderFlags sqlProviderFlags)
			: base(provider, mappingSchema, dataOptions, sqlOptimizer, sqlProviderFlags)
		{
		}

		InformixSqlBuilder(BasicSqlBuilder parentBuilder) : base(parentBuilder)
		{
		}

		protected override ISqlBuilder CreateSqlBuilder()
		{
			return new InformixSqlBuilder(this);
		}

		protected override ConcatBuildStyle ConcatStyle => ConcatBuildStyle.Pipes;

		protected override void BuildTruncateTable(SqlTruncateTableStatement truncateTable)
		{
			StringBuilder.Append("TRUNCATE TABLE ");
		}

		protected override void BuildSql(
			SqlStatement statement,
			StringBuilder sb,
			ISqlBuilderRenderContext renderContext,
			int indent,
			ColumnAliasMode aliasMode,
			NullabilityContext? nullabilityContext
		)
		{
			base.BuildSql(statement, sb, renderContext, indent, aliasMode, nullabilityContext);

			sb
				.Replace("NULL IS NOT NULL", "1=0")
				.Replace("NULL IS NULL",     "1=1");
		}

		protected override void BuildSelectClause(SelectQuery selectQuery)
		{
			if (selectQuery.From.Tables.Count == 0)
			{
				AppendIndent().Append("SELECT").AppendLine();
				BuildColumns(selectQuery);
				AppendIndent().Append("FROM ").Append(FakeTable).AppendLine();
			}
			else if (selectQuery.Select.IsDistinct)
			{
				AppendIndent();
				StringBuilder.Append("SELECT");
				BuildSkipFirst(selectQuery);
				StringBuilder.Append(" DISTINCT");
				StringBuilder.AppendLine();
				BuildColumns(selectQuery);
			}
			else
				base.BuildSelectClause(selectQuery);
		}

		protected override string FirstFormat(SelectQuery selectQuery) => "FIRST {0}";
		protected override string SkipFormat  => "SKIP {0}";

		protected override void BuildIsDistinctPredicate(SqlPredicate.IsDistinct expr) => BuildIsDistinctPredicateFallback(expr);

		protected override void BuildLikePredicate(SqlPredicate.Like predicate)
		{
			if (predicate.IsNot)
				StringBuilder.Append("NOT ");

			var precedence = GetPrecedence(predicate);

			BuildExpression(precedence, predicate.Expr1);
			StringBuilder.Append(" LIKE ");
			BuildExpression(precedence, predicate.Expr2);

			if (predicate.Escape != null)
			{
				StringBuilder.Append(" ESCAPE ");
				BuildExpression(precedence, predicate.Escape);
			}
		}

		protected override void BuildDataTypeFromDataType(DbDataType type, bool forCreateTable, bool canBeNull)
		{
			switch (type.DataType)
			{
				case DataType.Guid       : StringBuilder.Append("VARCHAR(36)");               return;
				case DataType.VarBinary  : StringBuilder.Append("BYTE");                      return;
				case DataType.Boolean    : StringBuilder.Append("BOOLEAN");                   return;
				case DataType.DateTime   : StringBuilder.Append("datetime year to second");   return;
				case DataType.DateTime2 when type.Precision == 0:
					StringBuilder.Append("datetime year to second");
					return;
				case DataType.DateTime2  :
					StringBuilder.Append(CultureInfo.InvariantCulture, $"datetime year to fraction({Math.Max(1, Math.Min(type.Precision ?? 5, 5))})");
					return;
				case DataType.Time       :
					StringBuilder.Append(CultureInfo.InvariantCulture, $"INTERVAL HOUR TO FRACTION({type.Length ?? 5})");
					return;
				case DataType.Date       : StringBuilder.Append("DATETIME YEAR TO DAY");      return;
				case DataType.SByte      :
				case DataType.Byte       : StringBuilder.Append("SmallInt");                  return;
				case DataType.SmallMoney : StringBuilder.Append("Decimal(10, 4)");            return;
				case DataType.Decimal    :
					StringBuilder.Append("Decimal");
					if (type.Precision != null && type.Scale != null)
						StringBuilder.Append(CultureInfo.InvariantCulture, $"({type.Precision}, {type.Scale})");
					return;
				case DataType.NVarChar:
					if (type.Length is null or > 255 or < 1)
					{
						StringBuilder.Append("NVarChar(255)");

						return;
					}

					break;
			}

			base.BuildDataTypeFromDataType(type, forCreateTable, canBeNull);
		}

		// Keywords that Informix rejects as an unquoted table alias, but accepts as a column name. Only the alias is quoted:
		// a quoted column name is case-sensitive and does not match a column created without quotes. Found by trying every
		// word of the IBM keyword list and of the server parser's keyword table as an alias on Informix 15.
		static readonly HashSet<string> _tableAliasKeywords = new (StringComparer.OrdinalIgnoreCase)
		{
			"access_method", "account", "address", "alignment", "all_rows", "ansi", "append", "attach", "attributes",
			"authentication", "authid", "authorized", "auto", "avoid_execute", "based", "bigserial", "buckets", "buffered",
			"byte", "cannothash", "client", "collection", "commutator", "component", "components", "compressed",
			"connect_by_root", "context", "costfunc", "crcols", "datafiles", "dataskip", "datetime", "dbdate", "dbmoney",
			"dbpassword", "dbsecadm", "debug", "decrypt_binary", "decrypt_char", "define", "deluxe", "detach", "directives",
			"dirty", "disabled", "discard", "distributions", "document", "elif", "enabled", "encrypt_aes", "encrypt_tdes",
			"encryption", "environment", "erkey", "error", "exemption", "explicit", "express", "expression", "fillfactor",
			"filtering", "first_rows", "following", "foreach", "format", "fraction", "fragment", "fragments", "gethint", "grid",
			"handlesnulls", "hash", "high", "hint", "home", "idslbacrules", "import", "informix", "init", "int8", "integ",
			"internal", "internallength", "invisible", "iterator", "keep", "label", "let", "list", "listing", "locks", "log",
			"low", "matched", "matches", "maxerrors", "maxlen", "medium", "memory_resident", "moderate", "money", "name",
			"negator", "nlscase", "non_resident", "notemplatearg", "novalidate", "nulls", "numrows", "nvarchar", "opaque",
			"opclass", "optimization", "override", "page", "parallelizable", "partitions", "passedbyvalue", "password",
			"pdqpriority", "percall_cost", "policy", "preceding", "properties", "put", "recordend", "rejectfile", "remainder",
			"replcheck", "replication", "resolution", "respect", "restart", "resume", "retain", "returning", "robin", "rolling",
			"root", "round", "rowids", "sameas", "sampling", "save", "secondary", "secured", "selconst", "selfunc", "serial",
			"serial8", "setsessionauth", "siblings", "small", "smallfloat", "stability", "stack", "standard", "statchange",
			"statlevel", "step", "strategies", "support", "text", "trace", "transition", "unbounded", "units", "unlock",
			"unwind", "upon", "variant", "vercols", "violations", "visible", "wait", "warning", "xadatasource",
		};

		/// <summary>
		/// Check if identifier is valid without quotation. Expects non-zero length string as input.
		/// </summary>
		private bool IsValidIdentifier(string name)
		{
			// https://www.ibm.com/support/knowledgecenter/en/SSGU8G_12.1.0/com.ibm.sqls.doc/ids_sqs_1660.htm
			// TODO: add informix-specific reserved words list
			// TODO: Letter definitions is: In the default locale, must be an ASCII character in the range A to Z or a to z
			// add support for other locales later
			return !IsReserved(name) &&
				name[0] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_' &&
				name.All(c => c is
					(>= 'a' and <= 'z') or
					(>= 'A' and <= 'Z') or
					(>= '0' and <= '9') or
					'$' or
					'_'
				);
		}

		public override StringBuilder Convert(StringBuilder sb, string value, ConvertType convertType)
		{
			switch (convertType)
			{
				case ConvertType.NameToQueryFieldAlias:
				case ConvertType.NameToQueryField     :
				case ConvertType.NameToQueryTable     :
				case ConvertType.NameToCteName        :
				case ConvertType.NameToProcedure      :
				case ConvertType.NameToServer         :
				case ConvertType.NameToDatabase       :
				case ConvertType.NameToSchema         :
					if (value.Length > 0 && !IsValidIdentifier(value))
						// I wonder what to do if identifier has " in name?
						return sb.Append('"').Append(value).Append('"');

					break;

				case ConvertType.NameToQueryTableAlias:
					if (_tableAliasKeywords.Contains(value))
						return sb.Append('"').Append(value).Append('"');

					break;

				case ConvertType.NameToQueryParameter   :
					return SqlProviderFlags.IsParameterOrderDependent
						? sb.Append('?')
						: sb.Append('@').Append(value);

				case ConvertType.NameToCommandParameter :

				case ConvertType.NameToSprocParameter   :
					return sb.Append(':').Append(value);

				case ConvertType.SprocParameterToName   :
					return (value.Length > 0 && value[0] == ':')
						? sb.Append(value.AsSpan(1))
						: sb.Append(value);
			}

			return sb.Append(value);
		}

		protected override void BuildCreateTableFieldType(SqlField field)
		{
			if (field.IsIdentity)
			{
				if (field.Type.DataType == DataType.Int32)
				{
					StringBuilder.Append("SERIAL");
					return;
				}

				if (field.Type.DataType == DataType.Int64)
				{
					StringBuilder.Append("SERIAL8");
					return;
				}
			}

			base.BuildCreateTableFieldType(field);
		}

		protected override void BuildCreateTablePrimaryKey(SqlCreateTableStatement createTable, string pkName, IEnumerable<string> fieldNames)
		{
			AppendIndent();
			StringBuilder.Append("PRIMARY KEY (");
			StringBuilder.AppendJoinStrings(InlineComma, fieldNames);
			StringBuilder.Append(')');
		}

		// https://www.ibm.com/support/knowledgecenter/en/SSGU8G_12.1.0/com.ibm.sqls.doc/ids_sqs_1652.htm
		public override StringBuilder BuildObjectName(
			StringBuilder sb,
			SqlObjectName name,
			ConvertType objectType = ConvertType.NameToQueryTable,
			bool escape = true,
			TableOptions tableOptions = TableOptions.NotSet,
			bool withoutSuffix = false
		)
		{
			if (name.Server != null && name.Database == null)
				throw new LinqToDBException("You must specify database for linked server query");

			if (name.Database != null)
			{
				if (escape)
					Convert(sb, name.Database, ConvertType.NameToDatabase);
				else
					sb.Append(name.Database);
			}

			if (name.Server != null)
			{
				sb.Append('@');
				if (escape)
					Convert(sb, name.Server, ConvertType.NameToServer);
				else
					sb.Append(name.Server);
			}

			if (name.Database != null)
				sb.Append(':');

			if (name.Schema != null)
			{
				(escape ? Convert(sb, name.Schema, ConvertType.NameToSchema) : sb.Append(name.Schema))
					.Append('.');
			}

			return escape ? Convert(sb, name.Name, objectType) : sb.Append(name.Name);
		}

		protected override string? GetProviderTypeName(IDataContext dataContext, DbParameter parameter)
		{
			if (DataProvider is InformixDataProvider provider)
			{
				var param = provider.TryGetProviderParameter(dataContext, parameter);
				if (param != null)
					if (provider.Adapter.GetIfxType != null)
						return provider.Adapter.GetIfxType(param).ToString();
					else
						return provider.Adapter.GetDB2Type!(param).ToString();
			}

			return base.GetProviderTypeName(dataContext, parameter);
		}

		protected override void BuildTypedExpression(DbDataType dataType, ISqlExpression value)
		{
			BuildExpression(Precedence.Primary, value);

			StringBuilder.Append("::");

			BuildDataType(dataType, false, value.CanBeNullable(NullabilityContext));
		}

		protected override void BuildCreateTableCommand(SqlTable table)
		{
			var command = table.TableOptions.TemporaryOptionValue switch
			{
				TableOptions.IsTemporary                                                                              or
				TableOptions.IsTemporary |                                          TableOptions.IsLocalTemporaryData or
				TableOptions.IsTemporary | TableOptions.IsLocalTemporaryStructure                                     or
				TableOptions.IsTemporary | TableOptions.IsLocalTemporaryStructure | TableOptions.IsLocalTemporaryData or
																					TableOptions.IsLocalTemporaryData or
										   TableOptions.IsLocalTemporaryStructure                                     or
										   TableOptions.IsLocalTemporaryStructure | TableOptions.IsLocalTemporaryData =>
					"CREATE TEMP TABLE ",

				0 =>
					"CREATE TABLE ",

				var value =>
					throw new InvalidOperationException($"Incompatible table options '{value}'"),
			};

			StringBuilder.Append(command);

			if (table.TableOptions.HasCreateIfNotExists())
				StringBuilder.Append("IF NOT EXISTS ");
		}

		protected override void BuildDropTableStatement(SqlDropTableStatement dropTable)
		{
			BuildDropTableStatementIfExists(dropTable);
		}

		protected override void BuildSqlRow(SqlRowExpression expr, bool buildTableName, bool checkParentheses,
			bool                                   throwExceptionIfTableNotFound)
		{
			// Informix needs ROW(1,2) syntax instead of BasicSqlBuilder default (1,2)
			StringBuilder.Append("ROW (");
			foreach (var value in expr.Values)
			{
				BuildExpression(value, buildTableName, checkParentheses, throwExceptionIfTableNotFound);
				StringBuilder.Append(InlineComma);
			}

			StringBuilder.Length -= InlineComma.Length; // Note that SqlRow are never empty
			StringBuilder.Append(')');
		}

		protected override bool IsReserved(string word)
		{
			return ReservedWords.IsReserved(word, ProviderName.Informix);
		}

		// Informix only fills decimal facets the parameter type leaves unset.
		protected override bool ParameterCastDecimalNullsOnly => true;

		// Known cases of Informix having parameter typing issues:
		// - CTE query column
		protected override DbDataType? GetParameterCastType(SqlParameter parameter)
		{
			return GetValueBasedParameterCastType(parameter);
		}

		protected override void BuildInListPredicate(SqlPredicate.InList predicate)
		{
			// IFX doesn't support `NULL [NOT] IN`
			if (predicate.Expr1 is SqlParameter { IsQueryParameter: false } parameter)
			{
				var paramValue = parameter.GetParameterValue(RenderContext.EvaluationContext.ParameterValues);
				if (paramValue.ProviderValue == null)
				{
					var nullExpr = new SqlCastExpression(new SqlValue(paramValue.DbDataType, null), paramValue.DbDataType, null, isMandatory: true);
					predicate    = new SqlPredicate.InList(nullExpr, predicate.WithNull, predicate.IsNot, predicate.Values);
				}
			}

			base.BuildInListPredicate(predicate);
		}

		protected override void BuildInSubQueryPredicate(SqlPredicate.InSubQuery predicate)
		{
			// IFX doesn't support `NULL [NOT] IN`
			if (predicate.Expr1 is SqlParameter { IsQueryParameter: false } parameter)
			{
				var paramValue = parameter.GetParameterValue(RenderContext.EvaluationContext.ParameterValues);
				if (paramValue.ProviderValue == null)
				{
					var nullExpr = new SqlCastExpression(new SqlValue(paramValue.DbDataType, null), paramValue.DbDataType, null, isMandatory: true);
					predicate    = new SqlPredicate.InSubQuery(nullExpr, predicate.IsNot, predicate.SubQuery, predicate.DoNotConvert);
				}
			}

			base.BuildInSubQueryPredicate(predicate);
		}
	}
}
