using System;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;

using LinqToDB.DataProvider;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

#region ReSharper disable
// ReSharper disable SuggestUseVarKeywordEverywhere
// ReSharper disable SuggestUseVarKeywordEvident
#endregion

namespace LinqToDB.Internal.DataProvider.Firebird
{
	public partial class FirebirdSqlBuilder : BasicSqlBuilder<FirebirdOptions>
	{
		public override bool CteFirst => false;

		protected override ConcatBuildStyle ConcatStyle => ConcatBuildStyle.Pipes;

		// Firebird binds `||` tighter than every arithmetic operator, unary minus included
		protected override int GetPrecedence(ISqlExpression expr)
			=> expr is SqlConcatExpression ? Precedence.Unary + 1 : base.GetPrecedence(expr);

		public FirebirdSqlBuilder(IDataProvider provider, MappingSchema mappingSchema, DataOptions dataOptions, ISqlOptimizer sqlOptimizer, SqlProviderFlags sqlProviderFlags)
			: base(provider, mappingSchema, dataOptions, sqlOptimizer, sqlProviderFlags)
		{
		}

		protected FirebirdSqlBuilder(BasicSqlBuilder parentBuilder) : base(parentBuilder)
		{
		}

		protected override ISqlBuilder CreateSqlBuilder()
		{
			return new FirebirdSqlBuilder(this);
		}

		protected override void BuildSelectClause(SelectQuery selectQuery)
		{
			if (selectQuery.From.Tables.Count == 0)
			{
				AppendIndent();
				StringBuilder.Append("SELECT").AppendLine();
				BuildColumns(selectQuery);
				AppendIndent();
				StringBuilder.Append("FROM rdb$database").AppendLine();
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

		protected override void BuildSkipFirst(SelectQuery selectQuery)
		{
			if (Statement.QueryType is not QueryType.Update and not QueryType.Delete)
			{
				base.BuildSkipFirst(selectQuery);
			}
		}

		protected override void BuildOffsetLimit(SelectQuery selectQuery)
		{
			if (Statement.QueryType is QueryType.Update or QueryType.Delete)
			{
				// TAKE/SKIP resolved during render-prep (see SqlExpressionConvertVisitor.ResolveSkipTakeValues).
				var takeExpr = selectQuery.Select.TakeValue;
				var skipExpr = selectQuery.Select.SkipValue;

				if (takeExpr != null)
				{
					AppendIndent();

					if (skipExpr != null)
					{
						StringBuilder.AppendFormat(CultureInfo.InvariantCulture, "ROWS {0} + 1 TO {0} + {1}", WithStringBuilderBuildExpression(skipExpr), WithStringBuilderBuildExpression(takeExpr));
					}
					else
					{
						StringBuilder.AppendFormat(CultureInfo.InvariantCulture, "ROWS {0}", WithStringBuilderBuildExpression(takeExpr));
					}

					StringBuilder.AppendLine();
				}
			}
			else
			{
				base.BuildOffsetLimit(selectQuery);
			}
		}

		protected override bool   SkipFirst                     => false;
		protected override string SkipFormat                    => "SKIP {0}";
		protected override bool   IsRecursiveCteKeywordRequired => true;

		protected override string FirstFormat(SelectQuery selectQuery)
		{
			return "FIRST {0}";
		}

		protected override void BuildGetIdentity(SqlInsertClause insertClause)
		{
			var identityField = insertClause.Into!.GetIdentityField();

			if (identityField == null)
				throw new LinqToDBException($"Identity field must be defined for '{insertClause.Into.NameForLogging}'.");

			AppendIndent().AppendLine("RETURNING");
			AppendIndent().Append('\t');
			BuildExpression(identityField, false, true);
		}

		public override ISqlExpression? GetIdentityExpression(SqlTable table)
		{
			if (!table.SequenceAttributes.IsNullOrEmpty())
				return new SqlFragment("GEN_ID(" + ConvertInline(table.SequenceAttributes[0].SequenceName, ConvertType.SequenceName) + ", 1)");

			return base.GetIdentityExpression(table);
		}

		protected override void BuildDataTypeFromDataType(DbDataType type, bool forCreateTable, bool canBeNull)
		{
			switch (type.DataType)
			{
				// FB4+ types:
				case DataType.Int128        : StringBuilder.Append("INT128");                             break;
				case DataType.TimeTZ        : StringBuilder.Append("TIME WITH TIME ZONE");                break;
				case DataType.DateTimeOffset: StringBuilder.Append("TIMESTAMP WITH TIME ZONE");           break;
				case DataType.DecFloat      :
					StringBuilder.Append("DECFLOAT");
					if (type.Precision is not null and <= 16)
						StringBuilder.Append("(16)");
					break;

				case DataType.Decimal       :
					base.BuildDataTypeFromDataType(type.Precision > 18 ? type.WithPrecision(10) : type, forCreateTable, canBeNull);
					break;
				case DataType.SByte         :
				case DataType.Byte          : StringBuilder.Append("SmallInt");                           break;
				case DataType.Money         : StringBuilder.AppendFormat(CultureInfo.InvariantCulture, "Decimal(18{0}4)", InlineComma); break;
				case DataType.SmallMoney    : StringBuilder.AppendFormat(CultureInfo.InvariantCulture, "Decimal(10{0}4)", InlineComma); break;
				case DataType.DateTime2     :
				case DataType.SmallDateTime :
				case DataType.DateTime      : StringBuilder.Append("TimeStamp");                          break;
				case DataType.VarChar       :
				case DataType.NVarChar      :
					StringBuilder.Append("VarChar");

					// 10921 is implementation limit for UNICODE_FSS encoding
					// use 255 as default length, because FB have 64k row-size limits
					// also it is not good to depend on implementation limits
					if (type.Length is null or < 1)
						StringBuilder.Append("(255)");
					else
						StringBuilder.Append(CultureInfo.InvariantCulture, $"({type.Length})");

					// type for UUID, e.g. see https://firebirdsql.org/refdocs/langrefupd25-intfunc-gen_uuid.html
					StringBuilder.Append(" CHARACTER SET UNICODE_FSS");
																										  break;

				case DataType.Guid          : StringBuilder.Append("CHAR(16) CHARACTER SET OCTETS");      break;
				case DataType.NChar         :
				case DataType.Char          :
					if (type.SystemType == typeof(Guid) || type.SystemType == typeof(Guid?))
						StringBuilder.Append("CHAR(38)");
					else
						base.BuildDataTypeFromDataType(type, forCreateTable, canBeNull);
					break;

				case DataType.Binary when type.Length is null or < 1:
					StringBuilder.Append("CHAR CHARACTER SET OCTETS");
					break;

				case DataType.Binary:
					StringBuilder.Append(CultureInfo.InvariantCulture, $"CHAR({type.Length}) CHARACTER SET OCTETS");
					break;

				case DataType.VarBinary when type.Length is null or > 32_765:
					StringBuilder.Append("BLOB");
					break;

				case DataType.VarBinary:
					StringBuilder.Append(CultureInfo.InvariantCulture, $"VARCHAR({type.Length}) CHARACTER SET OCTETS");
					break;

				case DataType.Boolean       : StringBuilder.Append("BOOLEAN");                           break;
				case DataType.Double        : StringBuilder.Append("DOUBLE PRECISION");                  break;
				default: base.BuildDataTypeFromDataType(type, forCreateTable, canBeNull);                break;
			}
		}

		protected sealed override bool IsReserved(string word)
		{
			return ReservedWords.IsReserved(word, ProviderName.Firebird);
		}

		/// <summary>
		/// Check if identifier is valid without quotation. Expects non-zero length string as input.
		/// </summary>
		private bool IsValidIdentifier(string name)
		{
			// https://firebirdsql.org/file/documentation/reference_manuals/fblangref25-en/html/fblangref25-structure-identifiers.html
			return !IsReserved(name) &&
				name[0] is >= 'A' and <= 'Z' &&
				name.All(c => c is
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
				case ConvertType.NameToQueryFieldAlias :
				case ConvertType.NameToQueryTableAlias :
				case ConvertType.NameToQueryField      :
				case ConvertType.NameToQueryTable      :
				case ConvertType.NameToCteName         :
				case ConvertType.NameToProcedure       :
				case ConvertType.NameToPackage         :
				case ConvertType.SequenceName          :
					if (ProviderOptions.IdentifierQuoteMode == FirebirdIdentifierQuoteMode.Quote ||
					   (ProviderOptions.IdentifierQuoteMode == FirebirdIdentifierQuoteMode.Auto && !IsValidIdentifier(value)))
					{
						// I wonder what to do if identifier has " in name?
						return sb.Append('"').Append(value).Append('"');
					}

					break;

				case ConvertType.NameToQueryParameter  :
				case ConvertType.NameToCommandParameter:
				case ConvertType.NameToSprocParameter  :
					return sb.Append('@').Append(value);

				case ConvertType.SprocParameterToName  :
					return value.Length > 0 && value[0] == '@'
						? sb.Append(value.AsSpan(1))
						: sb.Append(value);
			}

			return sb.Append(value);
		}

		protected override void BuildInsertOrUpdateQuery(SqlInsertOrUpdateStatement insertOrUpdate)
		{
			BuildInsertOrUpdateQueryAsMerge(insertOrUpdate, "FROM rdb$database");
		}

		protected override void BuildCreateTableNullAttribute(SqlField field, DefaultNullable defaultNullable)
		{
			if (!field.CanBeNull)
				StringBuilder.Append("NOT NULL");
		}

		protected override DbDataType? GetParameterCastType(SqlParameter parameter)
		{
			return GetValueBasedParameterCastType(parameter);
		}

		protected override void BuildDropTableStatement(SqlDropTableStatement dropTable)
		{
			var identityField = dropTable.Table.IdentityFields.Count > 0 ? dropTable.Table.IdentityFields[0] : null;

			if (identityField == null && !dropTable.Table.TableOptions.HasDropIfExists() && !dropTable.Table.TableOptions.HasIsTemporary())
			{
				base.BuildDropTableStatement(dropTable);
				return;
			}

			BuildTag(dropTable);

			// implementation use following approach: http://www.firebirdfaq.org/faq69/
			StringBuilder
				.AppendLine("EXECUTE BLOCK AS BEGIN");

			Indent++;

			if (identityField != null)
			{
				BuildDropWithSchemaCheck("TRIGGER"  , "rdb$triggers"  , "rdb$trigger_name"  , "TIDENTITY_" + dropTable.Table.TableName.Name);
				BuildDropWithSchemaCheck("GENERATOR", "rdb$generators", "rdb$generator_name", "GIDENTITY_" + dropTable.Table.TableName.Name);
			}

			BuildDropWithSchemaCheck("TABLE", "rdb$relations", "rdb$relation_name", dropTable.Table.TableName.Name);

			Indent--;

			StringBuilder
				.AppendLine("END");

			void BuildDropWithSchemaCheck(string objectName, string schemaTable, string nameColumn, string identifier)
			{
				if (dropTable.Table.TableOptions.HasDropIfExists() || dropTable.Table.TableOptions.HasIsTemporary())
				{
					AppendIndent().Append(CultureInfo.InvariantCulture, $"IF (EXISTS(SELECT 1 FROM {schemaTable} WHERE {nameColumn} = ");

					var identifierValue = identifier;

					// if identifier is not quoted, it must be converted to upper case to match record in rdb$relation_name
					if (ProviderOptions.IdentifierQuoteMode == FirebirdIdentifierQuoteMode.None ||
						(ProviderOptions.IdentifierQuoteMode == FirebirdIdentifierQuoteMode.Auto && IsValidIdentifier(identifierValue)))
						identifierValue = identifierValue.ToUpperInvariant();

					BuildValue(null, identifierValue);

					StringBuilder
						.AppendLine(")) THEN");

					Indent++;
				}

				AppendIndent().Append("EXECUTE STATEMENT ");

				using var dropCommand = Pools.StringBuilder.Allocate();

				dropCommand.Value
					.Append("DROP ")
					.Append(objectName)
					.Append(' ');

				Convert(dropCommand.Value, identifier, ConvertType.NameToQueryTable);

				BuildValue(null, dropCommand.Value.ToString());

				StringBuilder.AppendLine(";");

				if (dropTable.Table.TableOptions.HasDropIfExists() || dropTable.Table.TableOptions.HasIsTemporary())
					Indent--;
			}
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
			if (name.Package != null)
			{
				(escape ? Convert(sb, name.Package, ConvertType.NameToPackage) : sb.Append(name.Package))
					.Append('.');
			}

			return escape ? Convert(sb, name.Name, objectType) : sb.Append(name.Name);
		}

		protected override string? GetProviderTypeName(IDataContext dataContext, DbParameter parameter)
		{
			if (DataProvider is FirebirdDataProvider provider)
			{
				var param = provider.TryGetProviderParameter(dataContext, parameter);
				if (param != null)
					return provider.Adapter.GetDbType(param).ToString();
			}

			return base.GetProviderTypeName(dataContext, parameter);
		}

		protected override void BuildDeleteQuery(SqlDeleteStatement deleteStatement)
		{
			if (deleteStatement.With?.Clauses.Count > 0)
			{
				BuildDeleteQuery2(deleteStatement);
			}
			else
			{
				base.BuildDeleteQuery(deleteStatement);
			}
		}

		protected override void BuildCreateTableCommand(SqlTable table)
		{
			var command = table.TableOptions.TemporaryOptionValue switch
			{
				TableOptions.IsTemporary                                                                                     or
				TableOptions.IsTemporary |                                           TableOptions.IsLocalTemporaryData       or
				TableOptions.IsTemporary | TableOptions.IsGlobalTemporaryStructure                                           or
				TableOptions.IsTemporary | TableOptions.IsGlobalTemporaryStructure | TableOptions.IsLocalTemporaryData       or
																					 TableOptions.IsLocalTemporaryData       or
																					 TableOptions.IsTransactionTemporaryData or
										   TableOptions.IsGlobalTemporaryStructure                                           or
										   TableOptions.IsGlobalTemporaryStructure | TableOptions.IsLocalTemporaryData       or
										   TableOptions.IsGlobalTemporaryStructure | TableOptions.IsTransactionTemporaryData =>
					"CREATE GLOBAL TEMPORARY TABLE ",

				0 =>
					"CREATE TABLE ",

				var value =>
					throw new InvalidOperationException($"Incompatible table options '{value}'"),
			};

			StringBuilder.Append(command);
		}

		protected override void BuildEndCreateTableStatement(SqlCreateTableStatement createTable)
		{
			base.BuildEndCreateTableStatement(createTable);

			if (createTable.StatementHeader == null)
			{
				var table = createTable.Table;

				if (table.TableOptions.IsTemporaryOptionSet())
				{
					AppendIndent().AppendLine(table.TableOptions.HasIsTransactionTemporaryData()
						? "ON COMMIT DELETE ROWS"
						: "ON COMMIT PRESERVE ROWS");
				}
			}
		}

		protected override void BuildCreateTableStatement(SqlCreateTableStatement createTable)
		{
			if (createTable.StatementHeader != null)
			{
				base.BuildCreateTableStatement(createTable);
				return;
			}

			var identityField  = createTable.Table.IdentityFields.Count > 0 ? createTable.Table.IdentityFields[0] : null;
			var checkExistence = createTable.Table.TableOptions.HasCreateIfNotExists() || createTable.Table.TableOptions.HasIsTemporary();

			if (identityField == null && !checkExistence)
			{
				base.BuildCreateTableStatement(createTable);
				return;
			}

			var tableName       = createTable.Table.TableName.Name;
			var identifierValue = tableName;

			// if identifier is not quoted, it must be converted to upper case to match record in rdb$relations, rdb$generators, rdb$triggers
			if (ProviderOptions.IdentifierQuoteMode == FirebirdIdentifierQuoteMode.None ||
				(ProviderOptions.IdentifierQuoteMode == FirebirdIdentifierQuoteMode.Auto && IsValidIdentifier(identifierValue)))
				identifierValue = identifierValue.ToUpperInvariant();

			StringBuilder.AppendLine("EXECUTE BLOCK AS BEGIN");
			Indent++;

			if (checkExistence)
			{
				AppendIndent().Append("IF (NOT EXISTS(SELECT 1 FROM rdb$relations WHERE rdb$relation_name = ");
				BuildValue(null, identifierValue);
				StringBuilder.AppendLine(")) THEN");
				Indent++;
			}

			AppendIndent().Append("EXECUTE STATEMENT ");

			var createBody = WithStringBuilder(static ctx =>
			{
				ctx.this_.StringBuilder.AppendLine();
				ctx.this_.Indent++;
				ctx.this_.BuildCreateTableStatementBody(ctx.createTable);
				ctx.this_.Indent--;
				ctx.this_.AppendIndent();
			}, (this_: this, createTable));

			BuildValue(null, createBody);
			StringBuilder.AppendLine(";");

			if (checkExistence)
				Indent--;

			if (identityField != null)
			{
				if (checkExistence)
				{
					AppendIndent().Append("IF (NOT EXISTS(SELECT 1 FROM rdb$generators WHERE rdb$generator_name = ");
					BuildValue(null, "GIDENTITY_" + identifierValue);
					StringBuilder.AppendLine(")) THEN");
					Indent++;
					AppendGenerator();
					Indent--;

					AppendIndent().Append("IF (NOT EXISTS(SELECT 1 FROM rdb$triggers WHERE rdb$trigger_name = ");
					BuildValue(null, "TIDENTITY_" + identifierValue);
					StringBuilder.AppendLine(")) THEN");
					Indent++;
					AppendTrigger();
					Indent--;
				}
				else
				{
					AppendGenerator();
					AppendTrigger();
				}

				void AppendGenerator()
				{
					AppendIndent().Append("EXECUTE STATEMENT ");

					var generatorSql = WithStringBuilder(static ctx =>
					{
						var this_ = ctx.this_;
						var sb    = this_.StringBuilder;

						sb.AppendLine();
						this_.Indent++;

						this_.AppendIndent().Append("CREATE GENERATOR ");
						this_.Convert(sb, "GIDENTITY_" + ctx.tableName, ConvertType.NameToQueryTable);
						sb.AppendLine();

						this_.Indent--;
						this_.AppendIndent();
					}, (this_: this, tableName));

					BuildValue(null, generatorSql);
					StringBuilder.AppendLine(";");
				}

				void AppendTrigger()
				{
					AppendIndent().Append("EXECUTE STATEMENT ");

					var triggerSql = WithStringBuilder(static ctx =>
					{
						var this_ = ctx.this_;
						var sb    = this_.StringBuilder;

						sb.AppendLine();
						this_.Indent++;

						this_.AppendIndent().Append("CREATE TRIGGER ");
						this_.Convert(sb, "TIDENTITY_" + ctx.tableName, ConvertType.NameToQueryTable);
						sb.Append(" FOR ");
						this_.Convert(sb, ctx.tableName, ConvertType.NameToQueryTable);
						sb.AppendLine();
						this_.AppendIndent().AppendLine("BEFORE INSERT POSITION 0");
						this_.AppendIndent().AppendLine("AS BEGIN");
						this_.Indent++;
						this_.AppendIndent().Append("NEW.");
						this_.Convert(sb, ctx.fieldName, ConvertType.NameToQueryField);
						sb.Append(" = GEN_ID(");
						this_.Convert(sb, "GIDENTITY_" + ctx.tableName, ConvertType.NameToQueryTable);
						sb.AppendLine(", 1);");
						this_.Indent--;
						this_.AppendIndent().AppendLine("END");

						this_.Indent--;
						this_.AppendIndent();
					}, (this_: this, tableName, fieldName: identityField!.PhysicalName));

					BuildValue(null, triggerSql);
					StringBuilder.AppendLine(";");
				}
			}

			Indent--;
			StringBuilder.AppendLine("END");
		}

		private void BuildCreateTableStatementBody(SqlCreateTableStatement createTable)
		{
			base.BuildCreateTableStatement(createTable);
		}

		protected override string GetPhysicalTableName(ISqlTableSource table, string? alias,
			bool ignoreTableExpression = false, string? defaultDatabaseName = null, bool withoutSuffix = false)
		{
			// for parameter-less table function skip argument list generation
			if (table is SqlTable tbl
				&& tbl.SqlTableType == SqlTableType.Function
				&& (tbl.TableArguments == null || tbl.TableArguments.Length == 0))
			{
				var tableName = tbl.TableName;
				if (tableName.Database == null && defaultDatabaseName != null)
					tableName = tableName with { Database = defaultDatabaseName };

				using var sb = Pools.StringBuilder.Allocate();

				BuildObjectName(sb.Value, tableName, ConvertType.NameToProcedure, true, tbl.TableOptions, withoutSuffix: withoutSuffix);

				return sb.Value.ToString();
			}

			return base.GetPhysicalTableName(table, alias, ignoreTableExpression: ignoreTableExpression, defaultDatabaseName: defaultDatabaseName, withoutSuffix: withoutSuffix);
		}

		// FB 2.5 need to use small values to avoid error due to bad row size calculation
		// resulting it being bigger than that limit (64Kb)
		// limit is the same for newer versions, but only FB 2.5 fails
		protected virtual int NullCharSize    => 1;
		protected virtual int UnknownCharSize => 8191;

		protected override void BuildTypedExpression(DbDataType dataType, ISqlExpression value)
		{
			if (dataType is { DbType: null, DataType: DataType.NVarChar or DataType.NChar })
			{
				object? providerValue = null;
				var     typeRequired  = false;

				var isClientValue = false;
				switch (value)
				{
					case SqlValue sqlValue:
						providerValue = sqlValue.Value;
						isClientValue = true;
						break;
					case SqlParameter param:
					{
						typeRequired = true;
						var paramValue = GetRenderValue(param);
						providerValue = paramValue.ProviderValue;
						isClientValue = true;
						break;
					}
				}

				var length = providerValue switch
				{
					string strValue => Encoding.UTF8.GetByteCount(strValue),
					char charValue => Encoding.UTF8.GetByteCount(new[] { charValue }),
					null when isClientValue => NullCharSize,
					_ => -1,
				};

				if (length == 0)
					length = 1;

				typeRequired = typeRequired || length > 0;

				if (typeRequired && length < 0)
				{
					length = UnknownCharSize;
				}

				if (typeRequired)
					StringBuilder.Append("CAST(");

				// the dropped CAST was a primary expression, so the bare operand keeps that precedence
				if (typeRequired)
					BuildExpression(value);
				else
					BuildExpression(Precedence.Primary, value);

				if (typeRequired)
				{
					if (dataType.DataType == DataType.NChar)
						StringBuilder.Append(CultureInfo.InvariantCulture, $" AS CHAR({length}))");
					else
						StringBuilder.Append(CultureInfo.InvariantCulture, $" AS VARCHAR({length}))");
				}
			}
			else
			{
				if (value is SqlValue { Value: decimal val })
					dataType = LimitDecimalPrecision(CorrectDecimalFacets(dataType, val));
				// a decimal cast keeps the precision and scale it states and takes only a missing one from the value, so the value
				// is read only then
				else if (value is SqlParameter param
					&& IsDecimalCastType(dataType)
					&& (dataType.Precision == null || dataType.Scale == null))
				{
					var providerValue = GetRenderValue(param).ProviderValue;

					// the default FirebirdSqlExpressionConvertVisitor gives a cast to decimal over another expression
					if (providerValue is not decimal && dataType is { DataType: DataType.Decimal, Precision: null, Scale: null })
						dataType = dataType.WithPrecisionScale(18, 10);
					else
						dataType = LimitDecimalPrecision(SizeDecimalFacetsToValue(dataType, providerValue));
				}

				base.BuildTypedExpression(dataType, value);
			}
		}

		/// <summary>
		/// A type sized from a value can have more digits than the 18 that <see cref="BuildDataTypeFromDataType"/> writes (it writes
		/// a larger precision as 10, which can leave the scale above the precision). Such a type gets 18 digits that keep the integer
		/// digits of the value, and as many places as are left.
		/// </summary>
		static DbDataType LimitDecimalPrecision(DbDataType dataType)
		{
			const int maxPrecision = 18;

			if (dataType.Precision is not int precision || precision <= maxPrecision)
				return dataType;

			var scale         = dataType.Scale ?? 0;
			var integerDigits = precision - scale;

			return dataType.WithPrecisionScale(maxPrecision, Math.Max(0, Math.Min(scale, maxPrecision - integerDigits)));
		}

		// a client collection with parameters casts each of them to the type of its member, whose default Decimal(18, 10) may not
		// hold the value, so a decimal one is sized from the value
		private protected override DbDataType GetSqlValuesTableValueType(DbDataType columnType, ISqlExpression value)
		{
			if (value is SqlParameter param && IsDecimalCastType(columnType) && GetRenderValue(param).ProviderValue is decimal decValue)
				return LimitDecimalPrecision(CorrectDecimalFacets(columnType, decValue));

			return columnType;
		}
	}
}
