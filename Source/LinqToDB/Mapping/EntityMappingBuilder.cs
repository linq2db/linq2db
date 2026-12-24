using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using JetBrains.Annotations;

using LinqToDB.Expressions;
using LinqToDB.Internal.Extensions;

namespace LinqToDB.Mapping
{
	/// <summary>
	/// Fluent mapping entity builder.
	/// </summary>
	/// <typeparam name="TEntity">Entity mapping type.</typeparam>
	[PublicAPI]
	public class EntityMappingBuilder<TEntity>
	{
		#region Init

		/// <summary>
		/// Creates entity mapping builder.
		/// </summary>
		/// <param name="builder">Fluent mapping builder.</param>
		/// <param name="configuration">Optional mapping schema configuration name, for which this entity builder should be taken into account.
		/// <see cref="ProviderName"/> for standard configuration names.</param>
		public EntityMappingBuilder(FluentMappingBuilder builder, string? configuration)
		{
			_builder = builder ?? throw new ArgumentNullException(nameof(builder));

			Configuration = configuration;
		}

		readonly FluentMappingBuilder _builder;

		/// <summary>
		/// Gets mapping schema configuration name, for which this entity builder should be taken into account.
		/// <see cref="ProviderName"/> for standard configuration names.
		/// </summary>
		public string? Configuration { get; }

		#endregion

		#region GetAttributes

		/// <summary>
		/// Returns attributes of specified type, applied to specified entity type and active for current configuration.
		/// </summary>
		/// <typeparam name="TA">Mapping attribute type.</typeparam>
		/// <param name="type">Entity type.</param>
		/// <returns>Returns list of attributes.</returns>
		private IEnumerable<TA> GetAttributes<TA>(Type type)
			where TA : MappingAttribute
		{
			var attrs = _builder.GetAttributes<TA>(type);

			return string.IsNullOrEmpty(Configuration) ?
				attrs.Where(a => string.IsNullOrEmpty(a.Configuration)):
				attrs.Where(a => string.Equals(Configuration, a.Configuration, StringComparison.Ordinal)) ;
		}

		#endregion

		#region HasAttribute

		/// <summary>
		/// Adds mapping attribute to current entity.
		/// </summary>
		/// <param name="attribute">Mapping attribute to add.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasAttribute(MappingAttribute attribute)
		{
			_builder.HasAttribute<TEntity>(attribute);
			return this;
		}

		/// <summary>
		/// Adds mapping attribute to specified member.
		/// </summary>
		/// <param name="memberInfo">Target member.</param>
		/// <param name="attribute">Mapping attribute to add to specified member.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasAttribute(MemberInfo memberInfo, MappingAttribute attribute)
		{
			_builder.HasAttribute(memberInfo, attribute);
			return this;
		}

		/// <summary>
		/// Adds mapping attribute to a member, specified using lambda expression.
		/// </summary>
		/// <param name="func">Target member, specified using lambda expression.</param>
		/// <param name="attribute">Mapping attribute to add to specified member.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasAttribute(LambdaExpression func, MappingAttribute attribute)
		{
			_builder.HasAttribute(func, attribute);
			return this;
		}

		/// <summary>
		/// Adds mapping attribute to a member, specified using lambda expression.
		/// </summary>
		/// <param name="func">Target member, specified using lambda expression.</param>
		/// <param name="attribute">Mapping attribute to add to specified member.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasAttribute(Expression<Func<TEntity,object?>> func, MappingAttribute attribute)
		{
			_builder.HasAttribute(func, attribute);
			return this;
		}

		#endregion

		/// <summary>
		/// Creates entity builder for specified mapping type.
		/// </summary>
		/// <typeparam name="TE">Mapping type.</typeparam>
		/// <param name="configuration">Optional mapping schema configuration name, for which this entity builder should be taken into account.
		/// <see cref="ProviderName"/> for standard configuration names.</param>
		/// <returns>Returns new fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TE> Entity<TE>(string? configuration = null)
		{
			return _builder.Entity<TE>(configuration);
		}

		/// <summary>
		/// Adds column mapping to current entity.
		/// </summary>
		/// <param name="func">Column mapping property or field getter expression.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, TProperty> Property<TProperty>(Expression<Func<TEntity,TProperty>> func)
		{
			return new PropertyMappingBuilder<TEntity, TProperty>(this, func).IsColumn();
		}

		/// <summary>
		/// Adds member mapping to current entity.
		/// </summary>
		/// <param name="func">Column mapping property or field getter expression.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, TProperty> Member<TProperty>(Expression<Func<TEntity,TProperty>> func)
		{
			return new (this, func);
		}

		/// <summary>
		/// Adds association mapping to current entity.
		/// </summary>
		/// <typeparam name="TProperty">Association member type.</typeparam>
		/// <typeparam name="TThisKey">This association side key type.</typeparam>
		/// <typeparam name="TOtherKey">Other association side key type.</typeparam>
		/// <param name="prop">Association member getter expression.</param>
		/// <param name="thisKey">This association key getter expression.</param>
		/// <param name="otherKey">Other association key getter expression.</param>
		/// <param name="canBeNull">Defines type of join. True - left join, False - inner join.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, TProperty> Association<TProperty, TThisKey, TOtherKey>(
			Expression<Func<TEntity, TProperty>>   prop,
			Expression<Func<TEntity, TThisKey>>    thisKey,
			Expression<Func<TProperty, TOtherKey>> otherKey,
			bool?                                  canBeNull = null)
		{
			ArgumentNullException.ThrowIfNull(prop);
			ArgumentNullException.ThrowIfNull(thisKey);
			ArgumentNullException.ThrowIfNull(otherKey);

			var thisKeyName  = MemberHelper.GetMemberInfo(thisKey).Name;
			var otherKeyName = MemberHelper.GetMemberInfo(otherKey).Name;

			return Property( prop ).HasAttribute(new AssociationAttribute
			{
				ThisKey             = thisKeyName,
				OtherKey            = otherKeyName,
				ConfiguredCanBeNull = canBeNull,
			});
		}

		/// <summary>
		/// Adds association mapping to current entity.
		/// </summary>
		/// <typeparam name="TPropElement">Association member type.</typeparam>
		/// <typeparam name="TThisKey">This association side key type.</typeparam>
		/// <typeparam name="TOtherKey">Other association side key type.</typeparam>
		/// <param name="prop">Association member getter expression.</param>
		/// <param name="thisKey">This association key getter expression.</param>
		/// <param name="otherKey">Other association key getter expression.</param>
		/// <param name="canBeNull">Defines type of join. True - left join, False - inner join.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, IEnumerable<TPropElement>> Association<TPropElement, TThisKey, TOtherKey>(
			Expression<Func<TEntity, IEnumerable<TPropElement>>> prop,
			Expression<Func<TEntity, TThisKey>>                  thisKey,
			Expression<Func<TPropElement, TOtherKey>>            otherKey,
			bool?                                                canBeNull = null)
		{
			ArgumentNullException.ThrowIfNull(prop);
			ArgumentNullException.ThrowIfNull(thisKey);
			ArgumentNullException.ThrowIfNull(otherKey);

			var thisKeyName  = MemberHelper.GetMemberInfo(thisKey).Name;
			var otherKeyName = MemberHelper.GetMemberInfo(otherKey).Name;

			return Property( prop ).HasAttribute(new AssociationAttribute
			{
				ThisKey             = thisKeyName,
				OtherKey            = otherKeyName,
				ConfiguredCanBeNull = canBeNull,
			});
		}

		/// <summary>
		/// Adds one-to-many association mapping to current entity.
		/// </summary>
		/// <typeparam name="TOther">Other association side type</typeparam>
		/// <param name="prop">Association member getter expression.</param>
		/// <param name="predicate">Predicate expression.</param>
		/// <param name="canBeNull">Defines type of join. True - left join, False - inner join.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, IEnumerable<TOther>> Association<TOther>(
			Expression<Func<TEntity, IEnumerable<TOther>>> prop,
			Expression<Func<TEntity, TOther, bool>>        predicate,
			bool?                                          canBeNull = null)
		{
			ArgumentNullException.ThrowIfNull(prop);
			ArgumentNullException.ThrowIfNull(predicate);

			return Property( prop ).HasAttribute(new AssociationAttribute
			{
				Predicate           = predicate,
				ConfiguredCanBeNull = canBeNull,
			});
		}

		/// <summary>
		/// Adds one-to-one association mapping to current entity.
		/// </summary>
		/// <typeparam name="TOther">Other association side type</typeparam>
		/// <param name="prop">Association member getter expression.</param>
		/// <param name="predicate">Predicate expression</param>
		/// <param name="canBeNull">Defines type of join. True - left join, False - inner join.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, TOther> Association<TOther>(
			Expression<Func<TEntity, TOther>>       prop,
			Expression<Func<TEntity, TOther, bool>> predicate,
			bool?                                   canBeNull = null)
		{
			ArgumentNullException.ThrowIfNull(prop);
			ArgumentNullException.ThrowIfNull(predicate);

			return Property( prop ).HasAttribute(new AssociationAttribute
			{
				Predicate           = predicate,
				ConfiguredCanBeNull = canBeNull,
			});
		}

		/// <summary>
		/// Adds one-to-many association mapping to current entity.
		/// </summary>
		/// <typeparam name="TOther">Other association side type</typeparam>
		/// <param name="prop">Association member getter expression.</param>
		/// <param name="queryExpression">Query expression.</param>
		/// <param name="canBeNull">Defines type of join. True - left join, False - inner join.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, IEnumerable<TOther>> Association<TOther>(
			Expression<Func<TEntity, IEnumerable<TOther>>>              prop,
			Expression<Func<TEntity, IDataContext, IQueryable<TOther>>> queryExpression,
			bool?                                                       canBeNull = null)
		{
			ArgumentNullException.ThrowIfNull(prop);
			ArgumentNullException.ThrowIfNull(queryExpression);

			return Property( prop ).HasAttribute(new AssociationAttribute
			{
				QueryExpression     = queryExpression,
				ConfiguredCanBeNull = canBeNull,
			});
		}

		/// <summary>
		/// Adds one-to-one association mapping to current entity.
		/// </summary>
		/// <typeparam name="TOther">Other association side type</typeparam>
		/// <param name="prop">Association member getter expression.</param>
		/// <param name="queryExpression">Query expression.</param>
		/// <param name="canBeNull">Defines type of join. True - left join, False - inner join.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public PropertyMappingBuilder<TEntity, TOther> Association<TOther>(
			Expression<Func<TEntity, TOther>>                           prop,
			Expression<Func<TEntity, IDataContext, IQueryable<TOther>>> queryExpression,
			bool?                                                       canBeNull = null)
		{
			ArgumentNullException.ThrowIfNull(prop);
			ArgumentNullException.ThrowIfNull(queryExpression);

			return Property( prop ).HasAttribute(new AssociationAttribute
			{
				QueryExpression     = queryExpression,
				ConfiguredCanBeNull = canBeNull,
			});
		}

		/// <summary>
		/// Adds primary key mapping to current entity.
		/// </summary>
		/// <param name="func">Primary key getter expression.</param>
		/// <param name="order">Primary key field order.
		/// When multiple fields specified by getter expression, fields will be ordered from first mentioned
		/// field to last one starting from provided order with step <c>1</c>.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasPrimaryKey<TProperty>(Expression<Func<TEntity,TProperty>> func, int order = -1)
		{
			var n = 0;

			return SetAttribute(
				func,
				true,
				m => new PrimaryKeyAttribute(Configuration, order + n++ + (m && order == -1 ? 1 : 0)),
				(m,a) => a.Order = order + n++ + (m && order == -1 ? 1 : 0));
		}

		/// <summary>
		/// Adds identity column mapping to current entity.
		/// </summary>
		/// <param name="func">Identity field getter expression.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasIdentity<TProperty>(Expression<Func<TEntity,TProperty>> func)
		{
			return SetAttribute(
				func,
				false,
				 _    => new IdentityAttribute(Configuration),
				(_,_) => {});
		}

		/// <summary>
		/// Adds column mapping to current entity.
		/// </summary>
		/// <param name="func">Column member getter expression.</param>
		/// <param name="order">Unused.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasColumn(Expression<Func<TEntity,object?>> func, int order = -1)
		{
			return SetAttribute(
				func,
				true,
				 _    => new ColumnAttribute() { Configuration = Configuration, Order = order },
				(_,a) => a.IsColumn = true);
		}

		/// <summary>
		/// Instruct LINQ to DB to not incude specified member into mapping.
		/// </summary>
		/// <param name="func">Member getter expression.</param>
		/// <param name="order">Unused.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> Ignore(Expression<Func<TEntity,object?>> func, int order = -1)
		{
			return SetAttribute(
				func,
				true,
				 _    => new NotColumnAttribute { Configuration = Configuration, Order = order },
				(_,a) => a.IsColumn = false);
		}

		/// <summary>
		/// Adds option for skipping values for column on current entity during insert.
		/// </summary>
		/// <param name="func">Column member getter expression.</param>
		/// <param name="values">Values that should be skipped during insert.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasSkipValuesOnInsert(Expression<Func<TEntity, object?>> func, params object?[] values)
		{
			return SetAttribute(
				func,
				true,
				_ => new SkipValuesOnInsertAttribute(values) { Configuration = Configuration },
				(_,_) => { });
		}

		/// <summary>
		/// Adds option for skipping values for column on current entity during update.
		/// </summary>
		/// <param name="func">Column member getter expression.</param>
		/// <param name="values">Values that should be skipped during update.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasSkipValuesOnUpdate(Expression<Func<TEntity, object?>> func, params object?[] values)
		{
			return SetAttribute(
				func,
				true,
				_ => new SkipValuesOnUpdateAttribute(values) { Configuration = Configuration },
				(_,_) => { });
		}

		/// <summary>
		/// Sets database table name for current entity.
		/// </summary>
		/// <param name="tableName">Table name.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasTableName(string tableName)
		{
			return SetTable(a => a.Name = tableName);
		}

		/// <summary>
		/// Sets if it is required to use <see cref="PropertyMappingBuilder{TEntity, TProperty}.IsColumn"/> to treat property or field as column
		/// </summary>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> IsColumnRequired()
		{
			return SetTable(a => a.IsColumnAttributeRequired = true);
		}

		/// <summary>
		/// Sets if it is not required to use <see cref="PropertyMappingBuilder{TEntity, TProperty}.IsColumn"/> - all public fields and properties are treated as columns
		/// This is the default behaviour
		/// </summary>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> IsColumnNotRequired()
		{
			return SetTable(a => a.IsColumnAttributeRequired = false);
		}

		/// <summary>
		/// Sets database schema/owner name for current entity, to override default name.
		/// See <see cref="LinqExtensions.SchemaName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		/// <param name="schemaName">Schema/owner name.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasSchemaName(string schemaName)
		{
			return SetTable(a => a.Schema = schemaName);
		}

		/// <summary>
		/// Sets database name, to override default database name.
		/// See <see cref="LinqExtensions.DatabaseName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		/// <param name="databaseName">Database name.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasDatabaseName(string databaseName)
		{
			return SetTable(a => a.Database = databaseName);
		}

		/// <summary>
		/// Sets linked server name.
		/// See <see cref="LinqExtensions.ServerName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		/// <param name="serverName">Linked server name.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasServerName(string serverName)
		{
			return SetTable(a => a.Server = serverName);
		}

		/// <summary>
		/// Sets linked server name.
		/// See <see cref="TableExtensions.IsTemporary{T}(ITable{T},bool)"/> method for support information per provider.
		/// </summary>
		/// <param name="isTemporary">Linked server name.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasIsTemporary(bool isTemporary = true)
		{
			return SetTable(a => a.IsTemporary = isTemporary);
		}

		/// <summary>
		/// Sets Table options.
		/// See <see cref="TableExtensions.TableOptions{T}(ITable{T},TableOptions)"/> method for support information per provider.
		/// </summary>
		/// <param name="tableOptions">Table options.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasTableOptions(TableOptions tableOptions)
		{
			return SetTable(a =>
			{
				if (tableOptions.HasFlag(TableOptions.None))
					a.TableOptions = tableOptions;
				else
					a.TableOptions |= tableOptions;
			});
		}

		/// <summary>
		/// Sets flag, indicating that the table has triggers for the <c>UPDATE</c> operation.
		/// See <see cref="TableAttribute.HasTriggers"/>.
		/// </summary>
		/// <param name="hasTriggers">Flag value.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> HasTriggers(bool hasTriggers = true)
		{
			return SetTable(a => a.HasTriggers = hasTriggers);
		}

		/// <summary>
		/// Adds inheritance mapping for specified discriminator value.
		/// </summary>
		/// <typeparam name="TS">Discriminator value type.</typeparam>
		/// <param name="key">Discriminator member getter expression.</param>
		/// <param name="value">Discriminator value.</param>
		/// <param name="type">Mapping type, used with specified discriminator value.</param>
		/// <param name="isDefault">If <see langword="true"/>, current mapping type used by default.</param>
		/// <returns>Returns current fluent entity mapping builder.</returns>
		public EntityMappingBuilder<TEntity> Inheritance<TS>(Expression<Func<TEntity, TS>> key, TS value, Type type, bool isDefault = false)
		{
			HasAttribute(new InheritanceMappingAttribute {Code = value, Type = type, IsDefault = isDefault});
			var objProp = Expression.Lambda<Func<TEntity, object?>>(Expression.Convert(key.Body, typeof(object)), key.Parameters);
			Property(objProp).IsDiscriminator();

			return this;
		}

		// Filter key used by the keyless HasQueryFilter overloads — addresses the default (anonymous) filter slot.
		// Internal because the value is part of the wire shape between attribute storage and descriptor; consumers
		// should round-trip via the keyless overloads, not by passing this literal directly.
		internal const string DefaultQueryFilterKey = "";

		/// <summary>
		///     Specifies a LINQ predicate expression that will automatically be applied to any queries targeting
		///     this entity type. Targets the default (anonymous) filter slot — equivalent to the keyed overload
		///     called with an empty filter key.
		/// </summary>
		/// <param name="filter"> The LINQ predicate expression. </param>
		/// <returns> The same builder instance so that multiple configuration calls can be chained. </returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter(Expression<Func<TEntity, IDataContext, bool>> filter)
		{
			return HasQueryFilter<IDataContext>(DefaultQueryFilterKey, filter);
		}

		/// <summary>
		///     Specifies a LINQ predicate expression that will automatically be applied to any queries targeting
		///     this entity type. Targets the default (anonymous) filter slot.
		/// </summary>
		/// <param name="filter"> The LINQ predicate expression. </param>
		/// <returns> The same builder instance so that multiple configuration calls can be chained. </returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter(Expression<Func<TEntity, bool>> filter)
		{
			return HasQueryFilter(DefaultQueryFilterKey, filter);
		}

		/// <summary>
		///     Specifies a LINQ predicate expression that will automatically be applied to any queries targeting
		///     this entity type. Targets the default (anonymous) filter slot.
		/// </summary>
		/// <param name="filter"> The LINQ predicate expression. </param>
		/// <returns> The same builder instance so that multiple configuration calls can be chained. </returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter<TDataContext>(Expression<Func<TEntity, TDataContext, bool>> filter)
			where TDataContext : IDataContext
		{
			return HasQueryFilter(DefaultQueryFilterKey, filter);
		}

		/// <summary>
		///     Specifies a LINQ <see cref="IQueryable{T}" /> function that will automatically be applied to any queries targeting
		///     this entity type. Targets the default (anonymous) filter slot.
		/// </summary>
		/// <param name="filterFunc">Function which corrects input IQueryable.</param>
		/// <returns> The same builder instance so that multiple configuration calls can be chained. </returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter(Func<IQueryable<TEntity>, IDataContext, IQueryable<TEntity>> filterFunc)
		{
			return HasQueryFilter<IDataContext>(DefaultQueryFilterKey, filterFunc);
		}

		/// <summary>
		///     Specifies a LINQ <see cref="IQueryable{T}" /> function that will automatically be applied to any queries targeting
		///     this entity type. Targets the default (anonymous) filter slot.
		/// </summary>
		/// <param name="filterFunc"> The LINQ predicate expression. </param>
		/// <returns> The same builder instance so that multiple configuration calls can be chained. </returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter<TDataContext>(Func<IQueryable<TEntity>, TDataContext, IQueryable<TEntity>> filterFunc)
			where TDataContext : IDataContext
		{
			return HasQueryFilter(DefaultQueryFilterKey, filterFunc);
		}

		/// <summary>
		///     Specifies a named LINQ predicate expression that will automatically be applied to any queries
		///     targeting this entity type. Any number of filter keys may coexist on the same entity and are
		///     AND-combined at query time.
		///     <para>Passing <see langword="null"/> as <paramref name="filter"/> removes the previously registered
		///     entry under <paramref name="filterKey"/>.</para>
		/// </summary>
		/// <param name="filterKey">Filter identifier. An empty string targets the anonymous (default) filter slot.</param>
		/// <param name="filter">LINQ predicate expression, or <see langword="null"/> to remove the named entry.</param>
		/// <returns>The same builder instance so that multiple configuration calls can be chained.</returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter(string filterKey, Expression<Func<TEntity, IDataContext, bool>>? filter)
		{
			return HasQueryFilter<IDataContext>(filterKey, filter);
		}

		/// <summary>
		///     Specifies a named LINQ predicate expression that will automatically be applied to any queries
		///     targeting this entity type.
		///     <para>Passing <see langword="null"/> as <paramref name="filter"/> removes the previously registered
		///     entry under <paramref name="filterKey"/>.</para>
		/// </summary>
		/// <param name="filterKey">Filter identifier. An empty string targets the anonymous (default) filter slot.</param>
		/// <param name="filter">LINQ predicate expression, or <see langword="null"/> to remove the named entry.</param>
		/// <returns>The same builder instance so that multiple configuration calls can be chained.</returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter(string filterKey, Expression<Func<TEntity, bool>>? filter)
		{
			ArgumentNullException.ThrowIfNull(filterKey);

			if (filter == null)
				return HasAttribute(new QueryFilterAttribute { FilterKey = filterKey });

			var dcParam   = Expression.Parameter(typeof(IDataContext), "dc");
			var newFilter = Expression.Lambda<Func<TEntity, IDataContext, bool>>(filter.Body, [..filter.Parameters, dcParam]);
			return HasQueryFilter<IDataContext>(filterKey, newFilter);
		}

		/// <summary>
		///     Specifies a named LINQ predicate expression with a custom <typeparamref name="TDataContext"/>
		///     parameter that will automatically be applied to any queries targeting this entity type.
		///     <para>Passing <see langword="null"/> as <paramref name="filter"/> removes the previously registered
		///     entry under <paramref name="filterKey"/>.</para>
		/// </summary>
		/// <param name="filterKey">Filter identifier. An empty string targets the anonymous (default) filter slot.</param>
		/// <param name="filter">LINQ predicate expression, or <see langword="null"/> to remove the named entry.</param>
		/// <returns>The same builder instance so that multiple configuration calls can be chained.</returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter<TDataContext>(string filterKey, Expression<Func<TEntity, TDataContext, bool>>? filter)
			where TDataContext : IDataContext
		{
			ArgumentNullException.ThrowIfNull(filterKey);

			return HasAttribute(new QueryFilterAttribute { FilterKey = filterKey, FilterLambda = filter });
		}

		/// <summary>
		///     Specifies a named LINQ <see cref="IQueryable{T}"/> function that will automatically be applied to any
		///     queries targeting this entity type.
		///     <para>Passing <see langword="null"/> as <paramref name="filterFunc"/> removes the previously
		///     registered entry under <paramref name="filterKey"/>.</para>
		/// </summary>
		/// <param name="filterKey">Filter identifier. An empty string targets the anonymous (default) filter slot.</param>
		/// <param name="filterFunc">Function which corrects input IQueryable, or <see langword="null"/> to remove the named entry.</param>
		/// <returns>The same builder instance so that multiple configuration calls can be chained.</returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter(string filterKey, Func<IQueryable<TEntity>, IDataContext, IQueryable<TEntity>>? filterFunc)
		{
			return HasQueryFilter<IDataContext>(filterKey, filterFunc);
		}

		/// <summary>
		///     Specifies a named LINQ <see cref="IQueryable{T}"/> function with a custom <typeparamref name="TDataContext"/>
		///     parameter that will automatically be applied to any queries targeting this entity type.
		///     <para>Passing <see langword="null"/> as <paramref name="filterFunc"/> removes the previously
		///     registered entry under <paramref name="filterKey"/>.</para>
		/// </summary>
		/// <param name="filterKey">Filter identifier. An empty string targets the anonymous (default) filter slot.</param>
		/// <param name="filterFunc">Function which corrects input IQueryable, or <see langword="null"/> to remove the named entry.</param>
		/// <returns>The same builder instance so that multiple configuration calls can be chained.</returns>
		public EntityMappingBuilder<TEntity> HasQueryFilter<TDataContext>(string filterKey, Func<IQueryable<TEntity>, TDataContext, IQueryable<TEntity>>? filterFunc)
			where TDataContext : IDataContext
		{
			ArgumentNullException.ThrowIfNull(filterKey);

			return HasAttribute(new QueryFilterAttribute { FilterKey = filterKey, FilterFunc = filterFunc });
		}

		#region Dynamic Properties
		/// <summary>
		/// Adds dynamic columns store dictionary member mapping to current entity.
		/// </summary>
		/// <param name="func">Column mapping property or field getter expression.</param>
		/// <returns>Returns fluent property mapping builder.</returns>
		public EntityMappingBuilder<TEntity> DynamicColumnsStore(Expression<Func<TEntity, object?>> func)
		{
			Member(func)
				.HasAttribute(new DynamicColumnsStoreAttribute() { Configuration = Configuration });

			return this;
		}

		/// <summary>
		/// Specify value set/get logic for dynamic properties, defined using <see cref="Sql.Property{T}(object?, string)"/> API.
		/// </summary>
		/// <param name="getter">Getter expression. Parameters:
		/// <list type="number">
		/// <item>entity instance</item>
		/// <item>column name in database</item>
		/// <item>default value for column type (from <see cref="MappingSchema"/>)</item>
		/// </list>
		/// returns column value for provided entity instance.
		/// </param>
		/// <param name="setter">Setter expression. Parameters:
		/// <list type="number">
		/// <item>entity instance</item>
		/// <item>column name in database</item>
		/// <item>column value to set</item>
		/// </list>
		/// </param>
		/// <returns></returns>
		public EntityMappingBuilder<TEntity> DynamicPropertyAccessors(
			Expression<Func<TEntity, string, object?, object?>> getter,
			Expression<Action<TEntity, string, object?>>        setter)
		{
			_builder.HasAttribute<TEntity>(
				new DynamicColumnAccessorAttribute()
				{
					GetterExpression = getter,
					SetterExpression = setter,
					Configuration    = Configuration,
				});

			return this;
		}

		#endregion

		EntityMappingBuilder<TEntity> SetTable(Action<TableAttribute> setColumn)
		{
			return SetAttribute(
				() =>
				{
					var a = new TableAttribute { Configuration = Configuration, IsColumnAttributeRequired = false };
					setColumn(a);
					return a;
				},
				setColumn,
				a => new TableAttribute
				{
					Configuration             = a.Configuration,
					Name                      = a.Name,
					Schema                    = a.Schema,
					Database                  = a.Database,
					Server                    = a.Server,
					TableOptions              = a.TableOptions,
					IsColumnAttributeRequired = a.IsColumnAttributeRequired,
					IsView                    = a.IsView,
					HasTriggers               = a.HasTriggers,
				});
		}

		EntityMappingBuilder<TEntity> SetAttribute<TA>(
			Func<TA>         getNew,
			Action<TA>       modifyExisting,
			Func<TA,TA>      overrideAttribute)
			where TA : MappingAttribute
		{
			var existingAttr = GetAttributes<TA>(typeof(TEntity)).FirstOrDefault();

			if (existingAttr == null)
			{
				var attr = _builder.MappingSchema.GetAttribute<TA>(typeof(TEntity));

				if (attr != null)
				{
					var na = overrideAttribute(attr);

					modifyExisting(na);
					_builder.HasAttribute<TEntity>(na);

					return this;
				}

				_builder.HasAttribute<TEntity>(getNew());
			}
			else
				modifyExisting(existingAttr);

			return this;
		}

		internal EntityMappingBuilder<TEntity> SetAttribute<TA>(
			Func<TA>                   getNew,
			Action<TA>                 modifyExisting,
			Func<IEnumerable<TA>, TA?> existingGetter)
			where TA : MappingAttribute
		{
			var attr = existingGetter(GetAttributes<TA>(typeof(TEntity)));

			if (attr == null)
			{
				_builder.HasAttribute<TEntity>(getNew());
			}
			else
			{
				modifyExisting(attr);
			}

			return this;
		}

		internal EntityMappingBuilder<TEntity> SetAttribute<TProperty, TA>(
			Expression<Func<TEntity,TProperty>> func,
			bool                                processNewExpression,
			Func<bool,TA>                       getNew,
			Action<bool,TA>                     modifyExisting,
			Func<TA,TA>?                        overrideAttribute = null,
			Func<IEnumerable<TA>, TA?>?         existingGetter    = null
			)
			where TA : MappingAttribute
		{
			var ex = func.Body;

			if (ex is UnaryExpression expression)
				ex = expression.Operand;

			existingGetter ??= GetExisting;

			void SetAttr(Expression e, bool m)
			{
				var memberInfo = MemberHelper.GetMemberInfo(e);

				if (e is MemberExpression && memberInfo.ReflectedType != typeof(TEntity)) memberInfo = typeof(TEntity).GetMemberEx(memberInfo)!;

				if (memberInfo == null) throw new ArgumentException($"'{e}' cant be converted to a class member.");

				var attr = existingGetter!(_builder.GetAttributes<TA>(memberInfo));

				if (attr == null)
				{
					if (overrideAttribute != null)
					{
						attr = existingGetter(_builder.MappingSchema.GetAttributes<TA>(typeof(TEntity), memberInfo));

						if (attr != null)
						{
							var na = overrideAttribute(attr);

							modifyExisting(m, na);
							_builder.HasAttribute(memberInfo, na);

							return;
						}
					}

					_builder.HasAttribute(memberInfo, getNew(m));
				}
				else
					modifyExisting(m, attr);
			}

			if (processNewExpression && ex.NodeType == ExpressionType.New)
			{
				var nex = (NewExpression)ex;

				if (nex.Arguments.Count > 0)
				{
					foreach (var arg in nex.Arguments)
						SetAttr(arg, true);
					return this;
				}
			}

			SetAttr(ex, false);

			return this;
		}

		private static TA? GetExisting<TA>(IEnumerable<TA> attrs)
			where TA : MappingAttribute
		{
			return attrs.FirstOrDefault();
		}

		/// <summary>
		/// Adds configured mappings to builder's mapping schema.
		/// </summary>
		public FluentMappingBuilder Build()
		{
			return _builder.Build();
		}
	}
}
