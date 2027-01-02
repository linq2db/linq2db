using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;

using LinqToDB.DataProvider;
using LinqToDB.DataProvider.DuckDB;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.DuckDB
{
	public class DuckDBSqlBuilder : BasicSqlBuilder<DuckDBOptions>
	{
		public DuckDBSqlBuilder(IDataProvider? provider, MappingSchema mappingSchema, DataOptions dataOptions, ISqlOptimizer sqlOptimizer, SqlProviderFlags sqlProviderFlags)
			: base(provider, mappingSchema, dataOptions, sqlOptimizer, sqlProviderFlags)
		{
		}

		DuckDBSqlBuilder(BasicSqlBuilder parentBuilder) : base(parentBuilder)
		{
		}

		protected override ISqlBuilder CreateSqlBuilder() => new DuckDBSqlBuilder(this);

		protected override bool IsRecursiveCteKeywordRequired => true;
		protected override bool SupportsMaterializedCteHint   => true;

		protected override ConcatBuildStyle ConcatStyle       => ConcatBuildStyle.Pipes;

		// DuckDB's parser is PostgreSQL's (libpg_query): prefix + - > ^ > * / // % > + - > any other operator (|| & | and
		// prefix ~, one level, left to right) > BETWEEN IN LIKE > comparisons. // sits with * (measured: 1 * 7 + 1 // 2
		// is 7).
		static readonly SqlPrecedenceTable _precedenceTable = CreatePrecedenceTable();

		static SqlPrecedenceTable CreatePrecedenceTable()
		{
			const int arithmetic = SqlPrecedenceTable.ArithmeticGroup | SqlPrecedenceTable.PrefixGroup;

			var prefix         = new SqlOperatorPrecedence(Precedence.Unary,          SqlAssociativity.Left, false, arithmetic);
			var multiplicative = new SqlOperatorPrecedence(Precedence.Multiplicative, SqlAssociativity.Left, false, arithmetic);
			var additive       = new SqlOperatorPrecedence(Precedence.Additive,       SqlAssociativity.Left, false, arithmetic);
			var other          = new SqlOperatorPrecedence(Precedence.Comparison + 5, SqlAssociativity.Left, true,  arithmetic);
			var match          = new SqlOperatorPrecedence(Precedence.Comparison + 2, SqlAssociativity.None, false, SqlPrecedenceTable.AllGroups);

			return SqlPrecedenceTable.Default.With(
				(SqlPrecedenceKeys.Negation,        prefix),
				(SqlPrecedenceKeys.NegativeLiteral, prefix),
				(SqlPrecedenceKeys.BitwiseNegation, other with { Associative = false }),
				("*",                               multiplicative),
				("/",                               multiplicative),
				("%",                               multiplicative),
				("+",                               additive),
				("-",                               additive),
				("&",                               other),
				("|",                               other),
				("//",                              multiplicative),
				(SqlPrecedenceKeys.Concatenation,   other),
				(SqlPrecedenceKeys.Between,         match),
				(SqlPrecedenceKeys.Class(Precedence.Unary),       prefix),
				(SqlPrecedenceKeys.Class(Precedence.Bitwise),     other with { Associative = false }),
				(SqlPrecedenceKeys.Class(Precedence.Concatenate), other with { Associative = false }),
				// a template declared as a comparison may be any other operator (~ ^@ &&): one of that level is
				// parenthesized inside it, which a real comparison predicate does not need
				(SqlPrecedenceKeys.Template(Precedence.Comparison), other with { Associative = false, Groups = SqlPrecedenceTable.AllGroups }));
		}

		protected override SqlPrecedenceTable PrecedenceTable => _precedenceTable;

		protected override string LimitFormat (SelectQuery selectQuery) => "LIMIT {0}";
		protected override string OffsetFormat(SelectQuery selectQuery) => "OFFSET {0} ";

		// DuckDB places IGNORE NULLS inside the parentheses after the last argument, e.g.
		// LAG(expr, offset, default IGNORE NULLS), NTH_VALUE(expr, n IGNORE NULLS).
		protected override WindowNullsPlacement GetWindowNullsPlacement(SqlExtendedFunction extendedFunction)
			=> WindowNullsPlacement.AfterLastArgument;

		protected override void BuildDistinctModifier(SelectQuery selectQuery)
		{
			StringBuilder.Append(" DISTINCT");
			BuildDistinctOnExpressions(selectQuery);
		}

		protected override void BuildGetIdentity(SqlInsertClause insertClause)
		{
			var identityField = insertClause.Into!.GetIdentityField()
				?? throw new LinqToDBException($"Identity field must be defined for '{insertClause.Into.NameForLogging}'.");

			AppendIndent().AppendLine("RETURNING ");
			AppendIndent().Append('\t');
			BuildExpression(identityField, false, true);
			StringBuilder.AppendLine();
		}

		protected override void BuildDataTypeFromDataType(DbDataType type, bool forCreateTable, bool canBeNull)
		{
			switch (type.DataType)
			{
				case DataType.Decimal       :
					StringBuilder.Append("DECIMAL");
					if (type.Precision > 0)
					{
						StringBuilder
							.Append('(')
							.Append(type.Precision.Value.ToString(NumberFormatInfo.InvariantInfo));
						if (type.Scale > 0)
							StringBuilder
								.Append(", ")
								.Append(type.Scale.Value.ToString(NumberFormatInfo.InvariantInfo));
						StringBuilder
							.Append(')');
					}

					break;
				case DataType.SByte         : StringBuilder.Append("TINYINT");        break;
				case DataType.Byte          : StringBuilder.Append("UTINYINT");       break;
				case DataType.Int16         : StringBuilder.Append("SMALLINT");       break;
				case DataType.UInt16        : StringBuilder.Append("USMALLINT");      break;
				case DataType.Int32         : StringBuilder.Append("INTEGER");        break;
				case DataType.UInt32        : StringBuilder.Append("UINTEGER");       break;
				case DataType.Int64         : StringBuilder.Append("BIGINT");         break;
				case DataType.UInt64        : StringBuilder.Append("UBIGINT");        break;
				case DataType.Int128        : StringBuilder.Append("HUGEINT");        break;
				case DataType.UInt128       : StringBuilder.Append("UHUGEINT");       break;
				case DataType.Single        : StringBuilder.Append("FLOAT");          break;
				case DataType.Double        : StringBuilder.Append("DOUBLE");         break;
				case DataType.DateTime or DataType.DateTime2
					when type.Precision > 6 : StringBuilder.Append("TIMESTAMP_NS");   break;
				case DataType.DateTime or DataType.DateTime2
					when type.Precision is null or > 3
											: StringBuilder.Append("TIMESTAMP");      break;
				case DataType.DateTime or DataType.DateTime2
					when type.Precision > 0 : StringBuilder.Append("TIMESTAMP_MS");   break;
				case DataType.DateTime or DataType.DateTime2
											: StringBuilder.Append("TIMESTAMP_S");    break;
				case DataType.DateTimeOffset: StringBuilder.Append("TIMESTAMPTZ");    break;
				case DataType.Date          : StringBuilder.Append("DATE");           break;
				case DataType.Time
					when type.Precision > 6 : StringBuilder.Append("TIME_NS");        break;
				case DataType.Time          : StringBuilder.Append("TIME");           break;
				case DataType.TimeTZ        : StringBuilder.Append("TIMETZ");         break;
				case DataType.Boolean       : StringBuilder.Append("BOOLEAN");        break;
				case  DataType.NVarChar
					or DataType.VarChar
					or DataType.NChar
					or DataType.Char        : StringBuilder.Append("VARCHAR");        break;
				case DataType.Json          : StringBuilder.Append("JSON");           break;
				case DataType.Guid          : StringBuilder.Append("UUID");           break;
				case DataType.Binary
					or DataType.VarBinary
					or DataType.Blob        : StringBuilder.Append("BLOB");           break;
				case DataType.Interval      : StringBuilder.Append("INTERVAL");       break;
				case DataType.VarNumeric    : StringBuilder.Append("BIGNUM");         break;
				case DataType.BitArray      : StringBuilder.Append("BITSTRING");      break;
				default                     : base.BuildDataTypeFromDataType(type, forCreateTable, canBeNull); break;
			}
		}

		protected sealed override bool IsReserved(string word)
		{
			return ReservedWords.IsReserved(word, ProviderName.DuckDB);
		}

		public override StringBuilder Convert(StringBuilder sb, string value, ConvertType convertType)
		{
			switch (convertType)
			{
				case ConvertType.NameToQueryField:
					if (string.Equals(value, PseudoFunctions.MERGE_ACTION, StringComparison.Ordinal))
						return sb.Append("merge_action");
					goto case ConvertType.NameToQueryFieldAlias;

				case ConvertType.NameToQueryFieldAlias:
				case ConvertType.NameToQueryTable     :
				case ConvertType.NameToCteName        :
				case ConvertType.NameToQueryTableAlias:
				case ConvertType.NameToDatabase       :
				case ConvertType.NameToSchema         :
				case ConvertType.SequenceName         :
				{
					var quote =
						   IsReserved(value)
						|| (value.Length > 0 && value[0] != '_' && !char.IsLetter(value[0]))
						|| value.Skip(1).Any(c => !char.IsLetter(c) && !c.IsAsciiDigit() && c is not '_');

					if (quote)
						return sb.Append('"').Append(value.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');

					break;
				}

				case ConvertType.NameToQueryParameter:
				case ConvertType.NameToSprocParameter:
					return sb.Append('$').Append(value);

				case ConvertType.NameToCommandParameter:
					return sb.Append(value);

				case ConvertType.SprocParameterToName:
					return (value.Length > 0 && value[0] == '$')
						? sb.Append(value.AsSpan(1))
						: sb.Append(value);
			}

			return sb.Append(value);
		}

		protected override void BuildInsertOrUpdateQuery(SqlInsertOrUpdateStatement insertOrUpdate)
		{
			BuildInsertOrUpdateQueryAsOnConflictUpdateOrNothing(insertOrUpdate);
		}

		public override ISqlExpression? GetIdentityExpression(SqlTable table)
		{
			if (!table.SequenceAttributes.IsNullOrEmpty())
			{
				var attr = GetSequenceNameAttribute(table, false);

				if (attr != null)
				{
					var sequenceName = new SqlObjectName(attr.SequenceName, Server: table.TableName.Server, Database: table.TableName.Database, Schema: attr.Schema ?? table.TableName.Schema);

					using var sb = Pools.StringBuilder.Allocate();
					sb.Value.Append("nextval(");
					MappingSchema.ConvertToSqlValue(sb.Value, null, DataOptions, BuildObjectName(new (), sequenceName, ConvertType.SequenceName, true, TableOptions.NotSet).ToString());
					sb.Value.Append(')');

					return new SqlFragment(sb.Value.ToString());
				}
			}

			return base.GetIdentityExpression(table);
		}

		protected override void BuildCreateTableStatement(SqlCreateTableStatement createTable)
		{
			// DuckDB doesn't support GENERATED AS IDENTITY with PRIMARY KEY constraint.
			// For identity fields, create a sequence first, then use DEFAULT nextval().
			var table = createTable.Table;
			foreach (var field in table.Fields)
			{
				if (field.IsIdentity)
				{
					var seqName = GetIdentitySequenceName(table.TableName.Name, field.PhysicalName);
					StringBuilder.Append("CREATE SEQUENCE IF NOT EXISTS ");
					Convert(StringBuilder, seqName, ConvertType.SequenceName);
					StringBuilder.AppendLine(" START 1;");
				}
			}

			base.BuildCreateTableStatement(createTable);
		}

		protected override void BuildCreateTableFieldType(SqlField field)
		{
			base.BuildCreateTableFieldType(field);

			if (field.IsIdentity)
			{
				var tableName = ((SqlCreateTableStatement)Statement).Table!.TableName.Name;

				var seqName = GetIdentitySequenceName(tableName, field.PhysicalName);
				StringBuilder.Append(" DEFAULT NEXTVAL('\"");
				StringBuilder.Append(seqName.Replace("\"", "\"\"", StringComparison.Ordinal));
				StringBuilder.Append("\"')");
			}
		}

		protected override bool BuildJoinType(SqlJoinedTable join, SqlSearchCondition condition)
		{
			switch (join.JoinType)
			{
				case JoinType.CrossApply : StringBuilder.Append("INNER JOIN LATERAL "); return true;
				case JoinType.OuterApply : StringBuilder.Append("LEFT JOIN LATERAL ");  return true;
			}

			return base.BuildJoinType(join, condition);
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
			var isTemp      = tableOptions.HasIsTemporary();
			var schemaName  = isTemp ? null : name.Schema;
			var dbName      = isTemp ? null : name.Database;

			// DuckDB supports [database.][schema.]object_name
			// Two-part name (db.name) is valid — DuckDB resolves it as catalog.table
			if (dbName != null)
			{
				(escape ? Convert(sb, dbName, ConvertType.NameToDatabase) : sb.Append(dbName)).Append('.');
			}

			if (schemaName != null)
			{
				(escape ? Convert(sb, schemaName, ConvertType.NameToSchema) : sb.Append(schemaName)).Append('.');
			}

			return escape ? Convert(sb, name.Name, objectType) : sb.Append(name.Name);
		}

		protected override void BuildDropTableStatement(SqlDropTableStatement dropTable)
		{
			var table = dropTable.Table;

			BuildTag(dropTable);
			AppendIndent().Append("DROP TABLE ");

			if (table.TableOptions.HasDropIfExists())
				StringBuilder.Append("IF EXISTS ");

			BuildPhysicalTable(table, null);

			// Drop identity sequences created by BuildCreateTableStatement
			// and reset sequences created by BuildTruncateTableStatement.
			if (table.IdentityFields.Count > 0)
			{
				StringBuilder.AppendLine(";");
				foreach (var field in table.IdentityFields)
				{
					var seqName = GetIdentitySequenceName(table.TableName.Name, field.PhysicalName);
					AppendIndent().Append("DROP SEQUENCE IF EXISTS ");
					Convert(StringBuilder, seqName, ConvertType.SequenceName);
					StringBuilder.AppendLine(";");

					// Also drop the reset sequence created by truncate identity reset workaround
					AppendIndent().Append("DROP SEQUENCE IF EXISTS ");
					Convert(StringBuilder, seqName + "_reset", ConvertType.SequenceName);
					StringBuilder.AppendLine(";");
				}
			}
			else
			{
				StringBuilder.AppendLine();
			}
		}

		protected override void BuildCreateTableNullAttribute(SqlField field, DefaultNullable defaultNullable)
		{
			if (!field.CanBeNull && !field.IsPrimaryKey)
				StringBuilder.Append("NOT NULL");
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
					"CREATE TEMPORARY TABLE ",

				0 =>
					"CREATE TABLE ",

				var value =>
					throw new LinqToDBException($"Incompatible table options '{value}'"),
			};

			StringBuilder.Append(command);

			if (table.TableOptions.HasCreateIfNotExists())
				StringBuilder.Append("IF NOT EXISTS ");
		}

		protected override void PrintParameterName(StringBuilder sb, DbParameter parameter)
		{
			if (!parameter.ParameterName.StartsWith('$'))
				sb.Append('$');
			sb.Append(parameter.ParameterName);
		}

		// DuckDB.NET exposes no parameter type of its own: it binds to the type the statement expects
		protected override string? GetProviderTypeName(IDataContext dataContext, DbParameter parameter)
		{
			return base.GetProviderTypeName(dataContext, parameter) ?? parameter.DbType switch
			{
				DbType.Boolean        => "BOOLEAN",
				DbType.SByte          => "TINYINT",
				DbType.Byte           => "UTINYINT",
				DbType.Int16          => "SMALLINT",
				DbType.UInt16         => "USMALLINT",
				DbType.Int32          => "INTEGER",
				DbType.UInt32         => "UINTEGER",
				DbType.Int64          => "BIGINT",
				DbType.UInt64         => "UBIGINT",
				DbType.Single         => "FLOAT",
				DbType.Double         => "DOUBLE",
				DbType.Currency       => "DECIMAL",
				DbType.VarNumeric     => "BIGNUM",
				DbType.Date           => "DATE",
				DbType.Time           => "TIME",
				DbType.DateTime
					or DbType.DateTime2 => "TIMESTAMP",
				DbType.DateTimeOffset => "TIMESTAMPTZ",
				DbType.Guid           => "UUID",
				_                     => null,
			};
		}

		protected override void BuildCreateTablePrimaryKey(SqlCreateTableStatement createTable, string pkName, IEnumerable<string> fieldNames)
		{
			AppendIndent()
				.Append("PRIMARY KEY (")
				.AppendJoinStrings(InlineComma, fieldNames)
				.Append(')');
		}

		protected override void BuildTruncateTableStatement(SqlTruncateTableStatement truncateTable)
		{
			var table = truncateTable.Table!;

			BuildTag(truncateTable);
			AppendIndent();
			StringBuilder.Append("TRUNCATE TABLE ");
			BuildPhysicalTable(table, null);
			StringBuilder.AppendLine(";");

			// DuckDB uses sequences for identity (CREATE SEQUENCE + DEFAULT nextval()).
			// TRUNCATE does not automatically reset sequences.
			// ALTER SEQUENCE RESTART is not implemented in DuckDB, and DROP SEQUENCE
			// is blocked by table dependency while the table exists.
			// Workaround: create a new sequence and switch the column DEFAULT to it.
			// The old sequence becomes orphaned but cannot be dropped.
			if (truncateTable.ResetIdentity)
			{
				foreach (var field in table.IdentityFields)
				{
					var oldSeqName = GetIdentitySequenceName(table.TableName.Name, field.PhysicalName);
					var newSeqName = oldSeqName + "_reset";

					AppendIndent();
					StringBuilder.Append("DROP SEQUENCE IF EXISTS ");
					Convert(StringBuilder, newSeqName, ConvertType.SequenceName);
					StringBuilder.AppendLine(";");

					AppendIndent();
					StringBuilder.Append("CREATE SEQUENCE ");
					Convert(StringBuilder, newSeqName, ConvertType.SequenceName);
					StringBuilder.AppendLine(" START 1;");

					AppendIndent();
					StringBuilder.Append("ALTER TABLE ");
					BuildPhysicalTable(table, null);
					StringBuilder.Append(" ALTER COLUMN ");
					Convert(StringBuilder, field.PhysicalName, ConvertType.NameToQueryField);
					StringBuilder.Append(" SET DEFAULT nextval('");
					Convert(StringBuilder, newSeqName, ConvertType.SequenceName);
					StringBuilder.AppendLine("');");
				}
			}
		}

		// DuckDB.NET parameters not well-typed, which prevents DuckDB
		// from picking the right operator overload (e.g. -(TIMESTAMP, INTERVAL) or
		// arithmetic on DECIMAL).
		// We need an explicit CAST in SQL so DuckDB sees the intended type.
		//
		// Known/handled cases:
		// - INTERVAL
		// - DECIMAL
		protected override DbDataType? GetParameterCastType(SqlParameter parameter)
		{
			return parameter.Type.DataType is DataType.Interval or DataType.Decimal ? parameter.Type : null;
		}

		/// <summary>
		/// Returns the sequence name used for identity columns: <c>{tableName}_{fieldName}_seq</c>.
		/// Must match across CreateTable, CreateTableFieldType, and TruncateTable.
		/// </summary>
		static string GetIdentitySequenceName(string tableName, string fieldName)
			=> $"{tableName}_{fieldName}_seq";
	}
}
