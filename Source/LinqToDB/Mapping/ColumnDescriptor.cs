using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Expressions;
using LinqToDB.Internal.Conversion;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Mapping;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Reflection;
using LinqToDB.SqlQuery;

namespace LinqToDB.Mapping
{
	/// <summary>
	/// Stores mapping entity column descriptor.
	/// </summary>
	[DebuggerDisplay("Member:{MemberName}, Column:'{ColumnName}'")]
	public class ColumnDescriptor : IColumnChangeDescriptor
	{
		/// <summary>
		/// Creates descriptor instance.
		/// </summary>
		/// <param name="mappingSchema">Mapping schema, associated with descriptor.</param>
		/// <param name="entityDescriptor">Entity descriptor.</param>
		/// <param name="columnAttribute">Column attribute, from which descriptor data should be extracted.</param>
		/// <param name="memberAccessor">Column mapping member accessor.</param>
		/// <param name="hasInheritanceMapping">Owning entity included in inheritance mapping.</param>
		public ColumnDescriptor(MappingSchema mappingSchema, EntityDescriptor entityDescriptor, ColumnAttribute? columnAttribute, MemberAccessor memberAccessor, bool hasInheritanceMapping)
		{
			MappingSchema         = mappingSchema;
			EntityDescriptor      = entityDescriptor;
			MemberAccessor        = memberAccessor;
			MemberInfo            = memberAccessor.MemberInfo;
			HasInheritanceMapping = hasInheritanceMapping;

			MemberType = MemberInfo switch
			{
				FieldInfo { MemberType: MemberTypes.Field } fi => fi.FieldType,
				PropertyInfo { MemberType: MemberTypes.Property } pi => pi.PropertyType,
				_ => throw new LinqToDBException($"Column should be mapped to property of field. Was: {MemberInfo.GetType()}."),
			};

			var dataType = mappingSchema.GetDataType(MemberType);
			if (dataType.Type.DataType == DataType.Undefined)
			{
				// A value converter decides the type of its column itself.
				var hasValueConverter = mappingSchema.HasAttribute<ValueConverterAttribute>(memberAccessor.TypeAccessor.Type, MemberInfo);
				var storageType       = hasValueConverter ? MemberType : GetStorageEnum(MemberType);

				// The chain stops before an enum with a data type of its own, which then is the type of the column.
				if (!hasValueConverter && ConvertBuilder.GetMappedEnum(mappingSchema, storageType) is { } typedEnum)
					dataType = mappingSchema.GetDataType(typedEnum);

				if (dataType.Type.DataType == DataType.Undefined)
					dataType = mappingSchema.GetUnderlyingDataType(storageType, out var _);
			}

			MemberName        = columnAttribute?.MemberName ?? MemberInfo.Name;
			ColumnName        = columnAttribute?.Name       ?? MemberInfo.Name;
			Storage           = columnAttribute?.Storage;
			PrimaryKeyOrder   = columnAttribute?.PrimaryKeyOrder   ?? 0;
			IsDiscriminator   = columnAttribute?.IsDiscriminator   ?? false;
			SkipOnEntityFetch = columnAttribute?.SkipOnEntityFetch ?? false;
			DataType          = columnAttribute != null ? columnAttribute.DataType : dataType.Type.DataType;
			DbType            = columnAttribute != null ? columnAttribute.DbType   : dataType.Type.DbType;
			CreateFormat      = columnAttribute?.CreateFormat;

			if (columnAttribute == null || columnAttribute.DataType == DataType.Undefined || columnAttribute.DataType == dataType.Type.DataType)
			{
				Length    = columnAttribute?.HasLength()    != true ? dataType.Type.Length    : columnAttribute.Length;
				Precision = columnAttribute?.HasPrecision() != true ? dataType.Type.Precision : columnAttribute.Precision;
				Scale     = columnAttribute?.HasScale()     != true ? dataType.Type.Scale     : columnAttribute.Scale;
			}
			else
			{
				if (columnAttribute.HasLength())    Length    = columnAttribute.Length;
				if (columnAttribute.HasPrecision()) Precision = columnAttribute.Precision;
				if (columnAttribute.HasScale())     Scale     = columnAttribute.Scale;
			}

			if (columnAttribute?.HasOrder() == true)
				Order = columnAttribute.Order;

			if (Storage == null)
			{
				StorageType = MemberType;
				StorageInfo = MemberInfo;
			}
			else
			{
				var expr = ExpressionHelper.PropertyOrField(Expression.Constant(null, MemberInfo.DeclaringType!), Storage);
				StorageType = expr.Type;
				StorageInfo = expr.Member;
			}

			if (columnAttribute?.HasIsIdentity() == true)
			{
				IsIdentity = columnAttribute.IsIdentity;
			}
			else if (MemberName.IndexOf('.', StringComparison.Ordinal) < 0)
			{
				var hasIdentity = mappingSchema.HasAttribute<IdentityAttribute>(MemberAccessor.TypeAccessor.Type, MemberInfo);
				if (hasIdentity)
					IsIdentity = true;
			}

			SequenceName = mappingSchema.GetAttribute<SequenceNameAttribute>(memberAccessor.TypeAccessor.Type, MemberInfo);

			if (SequenceName != null)
				IsIdentity = true;

			SkipOnInsert = columnAttribute?.HasSkipOnInsert() == true ? columnAttribute.SkipOnInsert : IsIdentity;
			SkipOnUpdate = columnAttribute?.HasSkipOnUpdate() == true ? columnAttribute.SkipOnUpdate : IsIdentity;

			CanBeNull = AnalyzeCanBeNull(columnAttribute);

			if (columnAttribute?.HasIsPrimaryKey() == true)
				IsPrimaryKey = columnAttribute.IsPrimaryKey;
			else if (MemberName.IndexOf('.', StringComparison.Ordinal) < 0)
			{
				var a = mappingSchema.GetAttribute<PrimaryKeyAttribute>(MemberAccessor.TypeAccessor.Type, MemberInfo);

				if (a != null)
				{
					IsPrimaryKey    = true;
					PrimaryKeyOrder = a.Order;
				}
			}

			if (DbType == null || DataType == DataType.Undefined)
			{
				var a = mappingSchema.GetAttribute<DataTypeAttribute>(MemberAccessor.TypeAccessor.Type, MemberInfo);

				if (a != null)
				{
					DbType ??= a.DbType;

					if (DataType == DataType.Undefined && a.DataType.HasValue)
						DataType = a.DataType.Value;
				}
			}

			var vc = mappingSchema.GetAttribute<ValueConverterAttribute>(memberAccessor.TypeAccessor.Type, MemberInfo);
			if (vc != null)
			{
				ValueConverter = vc.GetValueConverter(this);
			}

			var duration = mappingSchema.GetAttribute<DurationAttribute>(memberAccessor.TypeAccessor.Type, MemberInfo);
			if (duration != null)
			{
				// A declared unit and a hand-written converter are two answers to the same question, and the two
				// halves of a query believe different ones: the value comes back through the converter, while the
				// SQL is built on the unit. A pair that disagrees is then wrong by whatever they differ by, and
				// wrong without saying so - a unit of seconds beside a converter storing ticks reads an hour and a
				// half as fifteen million. Letting one of them quietly win is the failure this feature exists to
				// prevent, so the pair is refused where it is stated.
				if (ValueConverter != null)
				{
					throw new LinqToDBException(
						$"Member '{memberAccessor.TypeAccessor.Type.Name}.{MemberInfo.Name}' declares both a duration unit ({duration.Unit}) and a value converter. "
						+ "The unit is what the SQL translation is built on and the converter is what the value is read through, so the two cannot both define the stored form. "
						+ "State the unit and let the conversion follow from it, or keep the converter and drop the unit.");
				}

				// A unit describes how a duration is stored, so it says nothing about a member that is not one. Left
				// alone such a column would carry a unit no conversion follows from, and the unit is what the rest of
				// the query trusts - the SQL is built on it and two columns are called interchangeable by it. Refused
				// here for the same reason the pair above is: a declaration that cannot mean anything is a mistake in
				// the mapping, and it is cheaper to hear about it now than to find the query answering oddly later.
				ValueConverter = CreateDurationConverter(MemberType, duration.Unit)
					?? throw new LinqToDBException(
						$"Member '{memberAccessor.TypeAccessor.Type.Name}.{MemberInfo.Name}' declares a duration unit ({duration.Unit}) but is a {MemberType.Name}. "
						+ "A duration unit describes how a TimeSpan is stored, so it can only be declared on a TimeSpan or TimeSpan? member.");

				DurationUnit = duration.Unit;
			}

			var skipValueAttributes = mappingSchema.GetAttributes<SkipBaseAttribute>(MemberAccessor.TypeAccessor.Type, MemberInfo);
			if (skipValueAttributes.Length > 0)
			{
				SkipBaseAttributes    = skipValueAttributes;
				SkipModificationFlags = SkipBaseAttributes.Aggregate(SkipModification.None, (s, c) => s | c.Affects);
			}
		}

		/// <summary>
		/// Builds the <see cref="TimeSpan"/> to integral conversion implied by a declared duration unit.
		/// </summary>
		/// <remarks>
		/// Writing a duration whose precision is finer than the storage unit truncates - storing 1.5 seconds in a
		/// column declared as seconds keeps 1. That is inherent to the storage the user chose, not something the
		/// conversion can avoid.
		/// </remarks>
		static IValueConverter? CreateDurationConverter(Type memberType, DurationUnit unit)
		{
			if (!SqlIntervalUnits.TryGetTicksRatio(SqlIntervalType.ToIntervalUnit(unit), out var perUnit, out var perTick))
				return null;

			// ticks = amount * perUnit / perTick, so the stored amount is its inverse.
			//
			// Checked, for the reason SqlIntervalUnits.TryToTicks gives: a silent wrap here is a wrong duration,
			// not a large one. It is reachable - a unit finer than a tick scales up rather than down, so storing
			// nanoseconds multiplies by a hundred and leaves the long past about 292 years, well inside what a
			// TimeSpan holds - and reading a coarse unit back scales up the same way from whatever the column has.
			if (memberType == typeof(TimeSpan))
			{
				return new ValueConverter<TimeSpan, long>(
					ts => checked(ts.Ticks * perTick) / perUnit,
					v  => TimeSpan.FromTicks(checked(v * perUnit) / perTick),
					handlesNulls: false);
			}

			if (memberType == typeof(TimeSpan?))
			{
				return new ValueConverter<TimeSpan?, long?>(
					ts => ts == null ? null : checked(ts.Value.Ticks * perTick) / perUnit,
					v  => v  == null ? null : TimeSpan.FromTicks(checked(v.Value * perUnit) / perTick),
					handlesNulls: true);
			}

			return null;
		}

		private bool AnalyzeCanBeNull(ColumnAttribute? columnAttribute)
		{
			if (columnAttribute?.HasCanBeNull() == true)
				return columnAttribute.CanBeNull;

			var na = MappingSchema.GetAttribute<NullableAttribute>(MemberAccessor.TypeAccessor.Type, MemberInfo);
			if (na != null)
				return na.CanBeNull;

			if (Common.Configuration.UseNullableTypesMetadata && Nullability.TryAnalyzeMember(MemberInfo, out var isNullable))
				return isNullable;

			if (IsIdentity)
				return false;

			return MappingSchema.GetCanBeNull(MemberType) || ConvertBuilder.HasNullMember(MappingSchema, MemberType);
		}

		/// <summary>
		/// Gets MappingSchema for current ColumnDescriptor.
		/// </summary>
		public MappingSchema  MappingSchema   { get; }

		/// <summary>
		/// Gets Entity descriptor.
		/// </summary>
		public EntityDescriptor EntityDescriptor { get; }

		/// <summary>
		/// Gets column mapping member accessor.
		/// </summary>
		public MemberAccessor MemberAccessor  { get; }

		/// <summary>
		/// Indicates that owning entity included in inheritance mapping.
		/// </summary>
		public bool HasInheritanceMapping { get; }

		/// <summary>
		/// Gets column mapping member (field or property).
		/// </summary>
		public MemberInfo     MemberInfo      { get; }

		/// <summary>
		/// Gets value storage member (field or property).
		/// </summary>
		public MemberInfo     StorageInfo     { get; }

		/// <summary>
		/// Gets type of column mapping member (field or property).
		/// </summary>
		public Type           MemberType      { get; }

		/// <summary>
		/// Gets type of column value storage member (field or property).
		/// </summary>
		public Type           StorageType     { get; }

		/// <summary>
		/// Gets the name of mapped member.
		/// When applied to class or interface, should contain name of property of field.
		///
		/// If column is mapped to a property or field of composite object, <see cref="MemberName"/> should contain a path to that
		/// member using dot as separator.
		/// <example>
		/// <code>
		/// public class Address
		/// {
		///     public string City     { get; set; }
		///     public string Street   { get; set; }
		///     public int    Building { get; set; }
		/// }
		///
		/// [Column("city", "Residence.Street")]
		/// [Column("user_name", "Name")]
		/// public class User
		/// {
		///     public string Name;
		///
		///     [Column("street", ".Street")]
		///     [Column("building_number", MemberName = ".Building")]
		///     public Address Residence { get; set; }
		/// }
		/// </code>
		/// </example>
		/// </summary>
		public string         MemberName      { get; }

		string IColumnChangeDescriptor.MemberName => MemberName;

		/// <summary>
		/// Gets the name of a column in database.
		/// If not specified, <see cref="MemberName"/> value will be used.
		/// </summary>
		public string        ColumnName      { get; private set; }

		string IColumnChangeDescriptor.ColumnName
		{
			get => ColumnName;
			set => ColumnName = value;
		}

		/// <summary>
		/// Gets storage property or field to hold the value from a column.
		/// Could be usefull e.g. in combination of private storage field and getter-only mapping property.
		/// </summary>
		public string?        Storage         { get; }

		/// <summary>
		/// Gets whether a column contains a discriminator value for a LINQ to DB inheritance hierarchy.
		/// <see cref="InheritanceMappingAttribute"/> for more details.
		/// Default value: <see langword="false"/>.
		/// </summary>
		public bool           IsDiscriminator { get; }

		/// <summary>
		/// Gets LINQ to DB type for column.
		/// </summary>
		public DataType       DataType        { get; }

		/// <summary>
		/// Gets the name of the database column type.
		/// </summary>
		public string?        DbType          { get; }

		/// <summary>
		/// Gets whether a column contains values that the database auto-generates.
		/// </summary>
		public bool           IsIdentity      { get; }

		/// <summary>
		/// Gets whether a column is insertable.
		/// This flag will affect only insert operations with implicit columns specification like
		/// <see cref="DataExtensions.Insert{T}(IDataContext, T, string?, string?, string?, string?, TableOptions)"/>
		/// method and will be ignored when user explicitly specifies value for this column.
		/// </summary>
		public bool           SkipOnInsert    { get; }

		/// <summary>
		/// Gets whether a column must be explicitly defined in a Select statement to be fetched. If <see langword="true"/>, a "SELECT *"-ish statement won't retrieve this column.
		/// Default value: <see langword="false"/>.
		/// </summary>
		public bool           SkipOnEntityFetch { get; }

		/// <summary>
		/// Gets whether the column has specific values that should be skipped on insert.
		/// </summary>
		public bool           HasValuesToSkipOnInsert => SkipBaseAttributes?.Any(s => s.Affects.HasFlag(SkipModification.Insert)) ?? false;

		/// <summary>
		/// Gets whether the column has specific values that should be skipped on update.
		/// </summary>
		public bool           HasValuesToSkipOnUpdate => SkipBaseAttributes?.Any(s => s.Affects.HasFlag(SkipModification.Update)) ?? false;

		/// <summary>
		/// Gets whether the column has specific values that should be skipped on insert.
		/// </summary>
		private SkipBaseAttribute[]? SkipBaseAttributes { get; }

		/// <summary>
		/// Gets flags for which operation values are skipped.
		/// </summary>
		public SkipModification SkipModificationFlags { get; }

		/// <summary>
		/// Checks if the passed object has values that should bes skipped based on the given flags.
		/// </summary>
		/// <param name="obj">The object containing the values for the operation.</param>
		/// <param name="descriptor"><see cref="EntityDescriptor"/> of the current instance.</param>
		/// <param name="flags">The flags that specify which operation should be checked.</param>
		/// <returns><see langword="true"/> if object contains values that should be skipped. </returns>
		public virtual bool ShouldSkip(object obj, EntityDescriptor descriptor, SkipModification flags)
		{
			if (SkipBaseAttributes == null)
				return false;

			foreach (var skipBaseAttribute in SkipBaseAttributes)
				if ((skipBaseAttribute.Affects & flags) != 0 && skipBaseAttribute.ShouldSkip(obj, descriptor, this))
					return true;

			return false;
		}

		/// <summary>
		/// Gets whether a column is updatable.
		/// This flag will affect only update operations with implicit columns specification like
		/// <see cref="DataExtensions.Update{T}(IDataContext, T, string?, string?, string?, string?, TableOptions)"/>
		/// method and will be ignored when user explicitly specifies value for this column.
		/// </summary>
		public bool           SkipOnUpdate    { get; }

		/// <summary>
		/// Gets whether this member represents a column that is part or all of the primary key of the table.
		/// Also see <see cref="PrimaryKeyAttribute"/>.
		/// </summary>
		public bool           IsPrimaryKey    { get; }

		/// <summary>
		/// Gets order of current column in composite primary key.
		/// Order is used for query generation to define in which order primary key columns must be mentioned in query
		/// from columns with smallest order value to greatest.
		/// </summary>
		public int            PrimaryKeyOrder { get; }

		/// <summary>
		/// Gets whether a column can contain null values.
		/// </summary>
		public bool           CanBeNull       { get; }

		/// <summary>
		/// Gets the length of the database column.
		/// </summary>
		public int?           Length          { get; }

		/// <summary>
		/// Gets the precision of the database column.
		/// </summary>
		public int?           Precision       { get; }

		/// <summary>
		/// Gets the Scale of the database column.
		/// </summary>
		public int?           Scale           { get; }

		/// <summary>
		/// Custom template for column definition in create table SQL expression, generated using
		/// <see cref="DataExtensions.CreateTable{T}(IDataContext, string?, string?, string?, string?, string?, DefaultNullable, string?, TableOptions)"/> methods.
		/// Template accepts following string parameters:
		/// - {0} - column name;
		/// - {1} - column type;
		/// - {2} - NULL specifier;
		/// - {3} - identity specification.
		/// </summary>
		public string?        CreateFormat    { get; }

		/// <summary>
		/// Sort order for column list.
		/// Positive values first, then unspecified (null), then negative values.
		/// </summary>
		public int?           Order           { get; }

		/// <summary>
		/// Gets sequence name for specified column.
		/// </summary>
		public SequenceNameAttribute? SequenceName { get; }

		/// <summary>
		/// Gets value converter for specific column.
		/// </summary>
		public IValueConverter? ValueConverter  { get; }

		/// <summary>
		/// Gets the unit in which this column stores a duration, or <see langword="null"/> when the column was not
		/// declared as a duration. See <see cref="DurationAttribute"/>.
		/// </summary>
		/// <remarks>
		/// A <see cref="TimeSpan"/> column without this set keeps its existing, provider-defined meaning - notably a
		/// time of day where <see cref="TimeSpan"/> maps to a <c>TIME</c> column. Duration semantics are opt-in so
		/// that existing mappings are not silently reinterpreted.
		/// </remarks>
		public DurationUnit?    DurationUnit    { get; }
		LambdaExpression?    _getOriginalValueLambda;

		LambdaExpression?    _getDbValueLambda;
		Expression?          _getDefaultDbValueExpression;
		LambdaExpression?    _getDbParamLambda;
		Expression?          _getDefaultDbParamExpression;

		Func<object,object>? _getter;

		/// <summary>
		/// Returns DbDataType for current column.
		/// </summary>
		/// <returns></returns>
		public DbDataType GetDbDataType(bool completeDataType)
		{
			var systemType         = MemberType;
			var dataType           = DataType;
			DbDataType? dbDataType = null;

			if (completeDataType && dataType == DataType.Undefined)
				// When a ValueConverter is present, resolve the DB type from the converter's *provider* type
				// against this descriptor's (active, provider-inclusive) MappingSchema rather than the member
				// type - so e.g. an F# 'decimal option' (provider type Nullable<decimal>) picks up the
				// provider's decimal(18,10) and 'string option' the provider's preferred string type. The
				// member type often has no DB type of its own (the converter is what maps it to a column).
				// Falls back to the member type when there is no converter.
				dbDataType = CalculateDbDataType(MappingSchema, ValueConverter?.ToProviderExpression.Body.Type ?? GetStorageEnum(systemType));

			return new DbDataType(systemType, dbDataType?.DataType ?? dataType, DbType ?? dbDataType?.DbType, Length ?? dbDataType?.Length, Precision ?? dbDataType?.Precision, Scale ?? dbDataType?.Scale);
		}

		// An enum that maps onto another enum is stored the way a column of that enum is.
		Type GetStorageEnum(Type type)
		{
			while (ConvertBuilder.GetMappedEnum(MappingSchema, type) is { } mapped
				&& MappingSchema.GetDataType(mapped.UnwrapNullableType()).Type.DataType == DataType.Undefined
				&& MappingSchema.GetConvertExpression(type, typeof(DataParameter), false, false, ConversionType.ToDatabase) == null)
			{
				type = mapped;
			}

			return type;
		}

		/// <summary>
		/// Returns DbDataType for current column after conversions.
		/// </summary>
		/// <returns></returns>
		public DbDataType GetConvertedDbDataType()
		{
			var dbDataType = GetDbDataType(true);

			var systemType = dbDataType.SystemType;

			if (ValueConverter != null)
				systemType = ValueConverter.ToProviderExpression.Body.Type;
			else
			{
				LambdaExpression? convertLambda = null;

				for (var type = dbDataType.SystemType; convertLambda == null && type != null; type = ConvertBuilder.GetMappedEnum(MappingSchema, type))
				{
					convertLambda = MappingSchema.GetConvertExpression(
						dbDataType.WithSystemType(type),
						dbDataType.WithSystemType(typeof(DataParameter)), createDefault: false);
				}

				// it is conversion via DataParameter, so we don't know destination type
				if (convertLambda != null)
				{
					systemType = typeof(object);
				}
				else
				{
					var enumType = systemType.UnwrapNullableType();
					if (enumType.IsEnum)
					{
						var type = ConvertBuilder.GetEnumStorageType(MappingSchema, dbDataType.SystemType);
						if (type != null)
						{
							systemType = type;
						}
					}
				}
			}

			if (dbDataType.SystemType != systemType)
				dbDataType = dbDataType.WithSystemType(systemType);

			return dbDataType;
		}

		public static DbDataType CalculateDbDataType(MappingSchema mappingSchema, Type systemType)
		{
			DbDataType dbDataType = default;

			if (systemType.UnwrapNullableType().IsEnum)
			{
				var enumType = mappingSchema.GetDefaultFromEnumType(systemType);

				if (enumType != null)
					dbDataType = mappingSchema.GetDataType(enumType).Type;

				if (dbDataType.DataType == DataType.Undefined && systemType.IsNullableType)
				{
					enumType = mappingSchema.GetDefaultFromEnumType(systemType.UnwrapNullableType());

					if (enumType != null)
						dbDataType = mappingSchema.GetDataType(enumType).Type;
				}

				if (dbDataType.DataType == DataType.Undefined)
				{
					enumType = mappingSchema.GetDefaultFromEnumType(typeof(Enum));

					if (enumType != null)
						dbDataType = mappingSchema.GetDataType(enumType).Type;
				}

				if (dbDataType.DataType == DataType.Undefined)
					dbDataType = mappingSchema.GetUnderlyingDataType(systemType, out var canBeNull).Type;
			}

			if (dbDataType.DataType == DataType.Undefined)
				dbDataType = mappingSchema.GetDataType(systemType).Type;
			if (dbDataType.DataType == DataType.Undefined)
				dbDataType = mappingSchema.GetUnderlyingDataType(systemType, out var _).Type;

			return dbDataType.WithSystemType(systemType);
		}

		/// <summary>
		/// Returns Lambda for extracting original column value from entity object.
		/// </summary>
		/// <returns>Returns Lambda which extracts member value.</returns>
		public LambdaExpression GetOriginalValueLambda()
		{
			if (_getOriginalValueLambda != null)
				return _getOriginalValueLambda;

			var objParam   = Expression.Parameter(MemberAccessor.TypeAccessor.Type, "obj");
			var getterExpr = MemberAccessor.GetGetterExpression(objParam);

			_getOriginalValueLambda = Expression.Lambda(getterExpr, objParam);
			return _getOriginalValueLambda;
		}

		/// <summary>
		/// Returns Lambda for extracting column value, converted to database type, from entity object.
		/// </summary>
		/// <returns>Returns Lambda which extracts member value to database type.</returns>
		public LambdaExpression GetDbValueLambda()
		{
			if (_getDbValueLambda != null)
				return _getDbValueLambda;

			var paramGetter = GetDbParamLambda();

			if (typeof(DataParameter).IsSameOrParentOf(paramGetter.Body.Type))
			{
				var param = Expression.Parameter(typeof(DataParameter), "p");
				var convertExpression = Expression.Lambda(ExpressionHelper.PropertyOrField(param, "Value"), param);
				convertExpression = MappingSchema.AddNullCheck(convertExpression);
				paramGetter =
					Expression.Lambda(InternalExtensions.ApplyLambdaToExpression(convertExpression, paramGetter.Body),
						paramGetter.Parameters);
			}

			_getDbValueLambda = paramGetter;
			return _getDbValueLambda;
		}

		/// <summary>
		/// Returns Lambda for extracting column value, converted to database type, from entity object.
		/// </summary>
		/// <returns>Returns Lambda which extracts member value to database type.</returns>
		public Expression GetDefaultDbValueExpression()
		{
			if (_getDefaultDbValueExpression != null)
				return _getDefaultDbValueExpression;

			var paramGetter = GetDefaultDbParamExpression();

			if (typeof(DataParameter).IsSameOrParentOf(paramGetter.Type))
			{
				var param             = Expression.Parameter(typeof(DataParameter), "p");
				var convertExpression = Expression.Lambda(ExpressionHelper.PropertyOrField(param, "Value"), param);

				convertExpression = MappingSchema.AddNullCheck(convertExpression);
				paramGetter       = InternalExtensions.ApplyLambdaToExpression(convertExpression, paramGetter);
			}

			_getDefaultDbValueExpression = paramGetter;
			return _getDefaultDbValueExpression;
		}

		/// <summary>
		/// Returns Lambda for extracting column value, converted to database type or <see cref="DataParameter"/>, from entity object.
		/// </summary>
		/// <returns>Returns Lambda which extracts member value to database type or <see cref="DataParameter"/>.</returns>
		public LambdaExpression GetDbParamLambda()
		{
			if (_getDbParamLambda != null)
				return _getDbParamLambda;

			var objParam   = Expression.Parameter(MemberAccessor.TypeAccessor.Type, "obj");
			var getterExpr = MemberAccessor.GetGetterExpression(objParam);
			var dbDataType = GetDbDataType(true);

			if (IsDiscriminator && MemberAccessor.HasSetter)
			{
				var param = Expression.Parameter(getterExpr.Type, "v");

				var current = EntityDescriptor.InheritanceRoot ?? EntityDescriptor;

				if (current.InheritanceMapping.Count > 0)
				{
					// suggest default discriminator value

					var defaultValue = current.InheritanceMapping.FirstOrDefault(m => m.IsDefault);
					var valueExpr = MappingSchema.GenerateConvertedValueExpression(defaultValue?.Code, param.Type);

					for (var index = current.InheritanceMapping.Count - 1; index >= 0; index--)
					{
						var mapping = current.InheritanceMapping[index];
						valueExpr = Expression.Condition(Expression.TypeIs(objParam, mapping.Type),
							MappingSchema.GenerateConvertedValueExpression(mapping.Code, param.Type), valueExpr);
					}

					Expression defaultCheckExpression = param.Type == typeof(string)
						? Expression.Call(typeof(string), nameof(string.IsNullOrEmpty), Type.EmptyTypes, param)
						: Expression.Equal(param, new DefaultValueExpression(MappingSchema, param.Type));

					var suggestLambda = Expression.Lambda(
						Expression.Condition(
							defaultCheckExpression,
							valueExpr,
							param
						),
						param
					);

					getterExpr = InternalExtensions.ApplyLambdaToExpression(suggestLambda, getterExpr);
				}

			}

			getterExpr = ApplyConversions(getterExpr, dbDataType, true);

			_getDbParamLambda = Expression.Lambda(getterExpr, objParam);
			return _getDbParamLambda;
		}

		/// <summary>
		/// Returns default column value, converted to database type or <see cref="DataParameter"/>.
		/// </summary>
		public Expression GetDefaultDbParamExpression()
		{
			if (_getDefaultDbParamExpression != null)
				return _getDefaultDbParamExpression;

			Expression defaultExpression = new DefaultValueExpression(MappingSchema, MemberAccessor.Type);

			var dbDataType = GetDbDataType(true);

			defaultExpression = ApplyConversions(defaultExpression, dbDataType, true);

			_getDefaultDbParamExpression = defaultExpression;
			return _getDefaultDbParamExpression;
		}

		/// <summary>
		/// Helper function for applying all needed conversions for converting value to database type.
		/// </summary>
		/// <param name="mappingSchema">Mapping schema.</param>
		/// <param name="getterExpr">Expression which returns value which has to be converted.</param>
		/// <param name="dbDataType">Database type.</param>
		/// <param name="valueConverter">Optional <see cref="IValueConverter"/></param>
		/// <param name="includingEnum">Provides default enum conversion.</param>
		/// <returns>Expression with applied conversions.</returns>
		public static Expression ApplyConversions(MappingSchema mappingSchema, Expression getterExpr, DbDataType dbDataType, IValueConverter? valueConverter, bool includingEnum)
		{
			return ApplyConversions(mappingSchema, getterExpr, dbDataType, valueConverter, includingEnum, canBeNull: false, isColumn: false);
		}

		private static Expression ApplyConversions(MappingSchema mappingSchema, Expression getterExpr, DbDataType dbDataType, IValueConverter? valueConverter, bool includingEnum, bool canBeNull, bool isColumn)
		{
			// search for type preparation converter
			var prepareConverter = mappingSchema.GetConvertExpression(getterExpr.Type, getterExpr.Type, false, false, ConversionType.ToDatabase);

			if (prepareConverter != null)
				getterExpr = InternalExtensions.ApplyLambdaToExpression(prepareConverter, getterExpr);

			if (valueConverter != null)
			{
				var toProvider = valueConverter.ToProviderExpression;
				var fromType   = toProvider.Parameters[0].Type;
				var assignable = fromType.IsAssignableFrom(getterExpr.Type);

				if (assignable || fromType.IsAssignableFrom(getterExpr.Type.UnwrapNullableType()))
				{
					if (!valueConverter.HandlesNulls && getterExpr.Type.IsNullableOrReferenceType)
					{
						if (canBeNull && !toProvider.Body.Type.IsNullableOrReferenceType)
						{
							toProvider = Expression.Lambda(
								toProvider.Body.EnsureNullable(),
								toProvider.Parameters);
						}

						toProvider = mappingSchema.AddNullCheck(toProvider);
					}

					if (!assignable)
					{
						var variable = Expression.Variable(getterExpr.Type);
						var assign   = Expression.Assign(variable, getterExpr);

						var resultType = toProvider.ReturnType.MakeNullable();

						var convert = InternalExtensions.ApplyLambdaToExpression(toProvider, ExpressionHelper.Property(variable, nameof(Nullable<>.Value)));
						if (resultType != toProvider.ReturnType)
							convert = Expression.Convert(convert, resultType);

						getterExpr = Expression.Block(
							new[] { variable },
							assign,
							Expression.Condition(
								ExpressionHelper.Property(variable, nameof(Nullable<>.HasValue)),
								convert,
								new DefaultValueExpression(mappingSchema, resultType)));
					}
					else
					{
						if (getterExpr.Type != fromType && getterExpr.Type == fromType.UnwrapNullableType())
							getterExpr = Expression.Convert(getterExpr, fromType);

						getterExpr = InternalExtensions.ApplyLambdaToExpression(toProvider, getterExpr);
					}
				}
			}

			if (!getterExpr.Type.IsSameOrParentOf(typeof(DataParameter)) || getterExpr.Type == typeof(object))
			{
				var convertLambda = mappingSchema.GetConvertExpression(
					dbDataType.WithSystemType(getterExpr.Type),
					dbDataType.WithSystemType(typeof(DataParameter)),
					createDefault  : false,
					conversionType : ConversionType.ToDatabase);

				if (convertLambda != null)
				{
					getterExpr = InternalExtensions.ApplyLambdaToExpression(convertLambda, getterExpr);
				}
				else
				{
					// For DataType.Enum we do not provide any additional conversion
					if (valueConverter == null && includingEnum && dbDataType.DataType != DataType.Enum && getterExpr.Type.UnwrapNullableType().IsEnum)
					{
						// The database holds the values of the last enum in the chain. A value without a column keeps the first step:
						// what it is compared with decides how it has to be written.
						var mappedEnum = isColumn ? ConvertBuilder.GetMappedEnum(mappingSchema, getterExpr.Type) : null;

						var type = dbDataType.SystemType != typeof(object) && !dbDataType.SystemType.UnwrapNullableType().IsEnum
							? dbDataType.SystemType
							: mappedEnum ?? Converter.GetDefaultMappingFromEnumType(mappingSchema, getterExpr.Type);

						if (type != null)
						{
							var enumConverter = type == mappedEnum
								? ConvertBuilder.GetMappedEnumConverter(mappingSchema, getterExpr.Type, type, ConversionType.ToDatabase)
								: mappingSchema.GetConvertExpression(getterExpr.Type, type, conversionType: ConversionType.ToDatabase)!;
							getterExpr = InternalExtensions.ApplyLambdaToExpression(enumConverter, getterExpr);

							convertLambda = mappingSchema.GetConvertExpression(
								dbDataType.WithSystemType(getterExpr.Type),
								dbDataType.WithSystemType(typeof(DataParameter)),
								createDefault  : false,
								conversionType : ConversionType.ToDatabase);

							if (convertLambda != null)
							{
								getterExpr = InternalExtensions.ApplyLambdaToExpression(convertLambda, getterExpr);
							}
							else if (type == mappedEnum)
							{
								getterExpr = ApplyConversions(mappingSchema, getterExpr, dbDataType, null, includingEnum, canBeNull, isColumn);
							}
						}
					}
				}
			}

			return getterExpr;
		}

		/// <summary>
		/// Helper function for applying all needed conversions for converting value to database type.
		/// </summary>
		/// <param name="getterExpr">Expression which returns value which has to be converted.</param>
		/// <param name="dbDataType">Database type.</param>
		/// <param name="includingEnum">Provides default enum conversion.</param>
		/// <returns>Expression with applied conversions.</returns>
		public Expression ApplyConversions(Expression getterExpr, DbDataType dbDataType, bool includingEnum)
		{
			return ApplyConversions(MappingSchema, getterExpr, dbDataType, ValueConverter, includingEnum, CanBeNull, isColumn: true);
		}

		ColumnDescriptor[]? _valueSiblings;

		/// <summary>
		/// Sets the other inheritance-mapped columns that map a distinct member to the same physical
		/// column as this one. Lets <see cref="GetProviderValue"/> read the value from the member matching
		/// the row's runtime type, so inserts of a base-typed (mixed) source write shared columns correctly.
		/// Set once, by the inheritance root while it builds its descriptor graph - before this column is
		/// reachable by anything that could build <see cref="GetProviderValue"/>'s getter.
		/// </summary>
		internal void SetValueSiblings(ColumnDescriptor[] siblings) => _valueSiblings = siblings;

		/// <summary>
		/// Extracts column value, converted to database type, from entity object.
		/// </summary>
		/// <param name="obj">Entity object to extract column value from.</param>
		/// <returns>Returns column value, converted to database type.</returns>
		public virtual object? GetProviderValue(object obj)
		{
			if (_getter == null)
			{
				var objParam      = Expression.Parameter(typeof(object), "obj");

				// A column inherited from an abstract intermediate type is owned by the member's declaring
				// type, which every concrete subtype shares. Guarding/casting by the single concrete entity
				// type would exclude sibling subtypes, so a base-typed (mixed) insert would write the default
				// for them. Widen to the declaring type for inheritance-mapped columns.
				var entityType    = MemberAccessor.TypeAccessor.Type;
				if (HasInheritanceMapping
					&& MemberAccessor.MemberInfo.DeclaringType is { } declaringType
					&& declaringType != entityType
					&& declaringType.IsAssignableFrom(entityType))
				{
					entityType = declaringType;
				}

				var objExpression = Expression.Convert(objParam, entityType);
				var getterExpr    = InternalExtensions.ApplyLambdaToExpression(GetDbValueLambda(), objExpression);

				if (HasInheritanceMapping)
				{
					// The column value belongs to a specific entity type. When several sibling types map
					// distinct members to the same physical column, pick the value from the member matching
					// the row's runtime type; for any other type write the default. Without this, a
					// base-typed (mixed) insert writes the default for every non-primary sibling row.
					Expression elseExpr = GetDefaultDbValueExpression();

					// The value-sibling chain below is only reached when TypeIs(obj, entityType) is false.
					// Declaring-type widening above and the sibling chain are mutually exclusive on a given
					// physical column in current TPH models: a shared column is reached either via one
					// inherited (widened) member or via distinct sibling members, never both. If a future
					// mapping ever targets one physical column with both an inherited shared member (which
					// widens entityType so TypeIs is true for all subtypes) AND value-siblings, this branch
					// becomes unreachable and those sibling rows would write the default — revisit then.
					if (_valueSiblings != null)
					{
						// A sibling may map a member of another CLR type to this physical column (e.g. int beside
						// this column's long). Its value is written to this column, so every branch yields this
						// column's value type - lifted to nullable when a sibling's value can be NULL, so that a
						// NULL is written as NULL rather than as this column's default.
						var siblingValues = new List<(Type type, Expression value)>();
						var valueType     = getterExpr.Type;

						foreach (var sibling in _valueSiblings)
						{
							var siblingType = sibling.MemberAccessor.TypeAccessor.Type;
							var siblingExpr = InternalExtensions.ApplyLambdaToExpression(
								sibling.GetDbValueLambda(), Expression.Convert(objParam, siblingType));

							siblingValues.Add((siblingType, siblingExpr));

							if (siblingExpr.Type != valueType && siblingExpr.Type.IsNullableOrReferenceType && !valueType.IsNullableOrReferenceType)
								valueType = valueType.AsNullable();
						}

						getterExpr = ConvertDbValue(getterExpr, valueType);
						elseExpr   = ConvertDbValue(elseExpr,   valueType);

						foreach (var (siblingType, siblingExpr) in siblingValues)
						{
							elseExpr = Expression.Condition(Expression.TypeIs(objParam, siblingType), ConvertDbValue(siblingExpr, valueType), elseExpr);
						}
					}

					// Additional check that column member belong to proper entity
					//
					getterExpr = Expression.Condition(Expression.TypeIs(objParam, entityType),
						getterExpr, elseExpr);
				}

				var getterLambda = Expression.Lambda<Func<object, object>>(Expression.Convert(getterExpr, typeof(object)), objParam);

				_getter = getterLambda.CompileExpression();
			}

			return _getter(obj);
		}

		Expression ConvertDbValue(Expression value, Type type)
		{
			if (value.Type == type)
				return value;

			var convert = MappingSchema.GetConvertExpression(value.Type, type, conversionType: ConversionType.ToDatabase)!;

			return InternalExtensions.ApplyLambdaToExpression(convert, value);
		}
	}
}
