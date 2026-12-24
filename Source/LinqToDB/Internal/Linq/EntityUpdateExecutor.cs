using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Async;
using LinqToDB.Expressions;
using LinqToDB.Internal.Async;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.Mapping;
using LinqToDB.Linq;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq
{
	/// <summary>
	/// Runtime half of the entity-builder UPDATE (<c>table.Update(item, b =&gt; ...)</c>): picks the statement shape, executes
	/// it, copies <c>Fetch</c>ed values onto the caller's item and reports a failed concurrency guard.
	/// <see cref="EntityUpdateBuilder"/> lowers the statement each marker root stands for.
	/// </summary>
	static class EntityUpdateExecutor
	{
		static readonly MethodInfo _update = MemberHelper.MethodOfGeneric(
			(ITable<int> t, int item, Expression<Func<IEntityUpdateSpec<int>, IEntityUpdateSpec<int>>> configure) => t.Update(item, configure));

		static readonly MethodInfo _updateEntity = MemberHelper.MethodOfGeneric(
			(ITable<int> t, int item, Expression<Func<IEntityUpdateSpec<int>, IEntityUpdateSpec<int>>> configure) => t.UpdateEntity(item, configure));

		static readonly MethodInfo _updateEntityWithOutput = MemberHelper.MethodOfGeneric(
			(ITable<int> t, int item, Expression<Func<IEntityUpdateSpec<int>, IEntityUpdateSpec<int>>> configure) => t.UpdateEntityWithOutput(item, configure));

		static readonly MethodInfo _updateEntityReadBack = MemberHelper.MethodOfGeneric(
			(ITable<int> t, int item, Expression<Func<IEntityUpdateSpec<int>, IEntityUpdateSpec<int>>> configure) => t.UpdateEntityReadBack(item, configure));

		public static int Update<T>(
			ITable<T>                                                    target,
			T                                                            item,
			Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure)
			where T : notnull
		{
			var source = target.GetLinqToDBSource();

			ScanChain(configure, out var hasFetch, out var hasGuard);

			if (!hasFetch && !hasGuard)
				return source.Execute<int>(BuildCall(_update, source, item, configure));

			var plan = CreatePlan(target, source, item, configure, hasFetch);

			if (plan.UseOutput)
			{
				var count   = 0;
				var updated = default(T);

				foreach (var row in source.CreateQuery<T>(BuildCall(_updateEntityWithOutput, source, item, plan.Configure)))
				{
					if (count++ == 0)
						updated = row;
				}

				// Not inside the loop: the statement can still fail after it has returned a row.
				if (count > 0)
					CopyColumns(plan.FetchColumns, updated!, item);

				return CheckGuard<T>(count, hasGuard);
			}

			var affected = CheckCount<T>(source.Execute<int>(BuildCall(_updateEntity, source, item, plan.Configure)));

			if (affected > 0 && plan.ReadBack != null)
			{
				foreach (var row in plan.ReadBack)
				{
					CopyColumns(plan.FetchColumns, row, item);
					break;
				}
			}

			return CheckGuard<T>(affected, hasGuard);
		}

		public static Task<int> UpdateAsync<T>(
			ITable<T>                                                    target,
			T                                                            item,
			Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure,
			CancellationToken                                            token)
			where T : notnull
		{
			var source = target.GetLinqToDBSource();

			ScanChain(configure, out var hasFetch, out var hasGuard);

			if (!hasFetch && !hasGuard)
				return source.ExecuteAsync<int>(BuildCall(_update, source, item, configure), token);

			return UpdateAsync(target, source, item, configure, hasFetch, hasGuard, token);
		}

		static async Task<int> UpdateAsync<T>(
			ITable<T>                                                    target,
			IQueryProviderAsync                                          source,
			T                                                            item,
			Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure,
			bool                                                         hasFetch,
			bool                                                         hasGuard,
			CancellationToken                                            token)
			where T : notnull
		{
			var plan = CreatePlan(target, source, item, configure, hasFetch);

			if (plan.UseOutput)
			{
				var count   = 0;
				var updated = default(T);
				var rows    = source.CreateQuery<T>(BuildCall(_updateEntityWithOutput, source, item, plan.Configure)).AsAsyncEnumerable();

				await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
				{
					if (count++ == 0)
						updated = row;
				}

				if (count > 0)
					CopyColumns(plan.FetchColumns, updated!, item);

				return CheckGuard<T>(count, hasGuard);
			}

			var affected = CheckCount<T>(await source.ExecuteAsync<int>(BuildCall(_updateEntity, source, item, plan.Configure), token).ConfigureAwait(false));

			if (affected > 0 && plan.ReadBack != null)
			{
				await foreach (var row in plan.ReadBack.AsAsyncEnumerable().WithCancellation(token).ConfigureAwait(false))
				{
					CopyColumns(plan.FetchColumns, row, item);
					break;
				}
			}

			return CheckGuard<T>(affected, hasGuard);
		}

		readonly record struct Plan<T>(
			bool                                                         UseOutput,
			Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> Configure,
			IReadOnlyList<ColumnDescriptor>                              FetchColumns,
			IQueryable<T>?                                               ReadBack)
			where T : notnull;

		// Everything that can reject the call happens here, before the UPDATE is sent.
		static Plan<T> CreatePlan<T>(
			ITable<T>                                                    target,
			IQueryProviderAsync                                          source,
			T                                                            item,
			Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure,
			bool                                                         hasFetch)
			where T : notnull
		{
			var dataContext      = target.DataContext;
			var flags            = dataContext.SqlProviderFlags;
			var entityDescriptor = dataContext.MappingSchema.GetEntityDescriptor(
				typeof(T), dataContext.Options.ConnectionOptions.OnEntityDescriptorCreated);

			var entityParameter = Expression.Parameter(typeof(T), "x");
			var config          = EntityBuilderParser.Parse(configure, entityParameter);

			IReadOnlyList<ColumnDescriptor> fetchColumns = hasFetch ? ResolveFetchColumns(entityDescriptor, entityParameter, config) : [];

			var updateConfigure = AddNextValues(dataContext.MappingSchema, entityDescriptor, entityParameter, config, configure);

			// OUTPUT / RETURNING reports values from before AFTER triggers ran, and SQL Server rejects it without INTO
			// on a table that has any enabled UPDATE trigger.
			// A type built through constructor parameters is read back by SELECT too: output columns are numbered in
			// parameter order but rendered in projection order, so the values would land on the wrong members.
			var canUseOutput = flags.IsUpdateOutputRowsSupported
				&& !entityDescriptor.HasTriggers
				&& EntityUpdateBuilder.IsBuiltFromMembers(typeof(T));

			if (!canUseOutput && !flags.IsAffectedRowsCountSupported)
			{
				throw flags.IsUpdateOutputRowsSupported
					? Error(ErrorHelper.Error_EntityUpdate_RowCountRequired, typeof(T).Name)
					: new LinqToDBException(ErrorHelper.Error_EntityUpdate_NotSupported);
			}

			if (canUseOutput && (hasFetch || !flags.IsAffectedRowsCountSupported))
				return new(true, updateConfigure, fetchColumns, null);

			if (!hasFetch)
				return new(false, updateConfigure, fetchColumns, null);

			var readBackCall = BuildCall(_updateEntityReadBack, source, item, configure);

			// Built now so that a projection which cannot be translated fails before the row is changed.
			var expressions = (IQueryExpressions)new RuntimeExpressionsContainer(readBackCall);
			_ = Query<T>.GetQuery(dataContext, ref expressions, out _);

			return new(false, updateConfigure, fetchColumns, source.CreateQuery<T>(readBackCall));
		}

		static List<ColumnDescriptor> ResolveFetchColumns(EntityDescriptor entityDescriptor, ParameterExpression entityParameter, EntityBuilderConfig config)
		{
			var entityType = entityDescriptor.ObjectType;

			if (entityType.IsValueType)
				throw Error(ErrorHelper.Error_EntityUpdate_FetchValueType, entityType.Name);

			if (entityType.IsAbstract)
				throw Error(ErrorHelper.Error_EntityUpdate_FetchAbstractType, entityType.Name);

			var columns = EntityBuilderParser.ResolveColumns(entityDescriptor, entityParameter, config.Fetch, out var unresolved)
				?? throw Error(ErrorHelper.Error_EntityUpdate_FetchSelector, unresolved, entityType.Name);

			// MemberAccessor.SetValue reports no error for these members: it does nothing, or sets the value on a copy.
			foreach (var column in columns)
			{
				if (!column.MemberAccessor.HasSetter)
					throw Error(ErrorHelper.Error_EntityUpdate_FetchReadOnlyMember, entityType.Name, column.MemberName);

				for (var member = column.GetMemberAccessExpression(entityParameter) as MemberExpression; member?.Expression is MemberExpression parent; member = parent)
				{
					if (parent.Type.IsValueType)
						throw Error(ErrorHelper.Error_EntityUpdate_FetchValueTypeMember, entityType.Name, column.MemberName, parent.Member.Name);
				}
			}

			return columns;
		}

		// The next value is asked for on every call, as UpdateOptimistic does: an attribute may return a lambda over a value
		// it has just computed. It goes first in the chain, so an explicit Set of the same column wins.
		static Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> AddNextValues<T>(
			MappingSchema                                                mappingSchema,
			EntityDescriptor                                             entityDescriptor,
			ParameterExpression                                          entityParameter,
			EntityBuilderConfig                                          config,
			Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure)
			where T : notnull
		{
			if (config.Concurrency.Count == 0)
				return configure;

			var columns = EntityBuilderParser.ResolveColumns(entityDescriptor, entityParameter, config.Concurrency, out var unresolved)
				?? throw Error(ErrorHelper.Error_EntityUpdate_ConcurrencySelector, unresolved, typeof(T).Name);

			var set    = MemberHelper.MethodOfGeneric((IEntityUpdateSpec<T> b) => b.Set(x => 1, (t, s) => 1));
			var ignore = MemberHelper.MethodOfGeneric((IEntityUpdateSpec<T> b) => b.Ignore(x => 1));
			var chain  = (Expression)configure.Parameters[0];

			foreach (var column in columns)
			{
				if (column.IsPrimaryKey)
					throw Error(ErrorHelper.Error_EntityUpdate_ConcurrencyPrimaryKey, typeof(T).Name, column.MemberName);

				var attribute = mappingSchema.GetAttribute<OptimisticLockPropertyBaseAttribute>(typeof(T), column.MemberInfo)
					?? throw Error(ErrorHelper.Error_EntityUpdate_ConcurrencyNoAttribute, typeof(T).Name, column.MemberName);

				var member    = column.GetMemberAccessExpression(entityParameter);
				var field     = Expression.Quote(Expression.Lambda(member, entityParameter));
				var nextValue = attribute.GetNextValue(column, Expression.Parameter(typeof(T), "record"));

				if (nextValue != null)
				{
					// The lambda's parameter is the stored record, while a 1-parameter setter binds to the item.
					var target = Expression.Parameter(typeof(T), "t");
					var item   = Expression.Parameter(typeof(T), "s");

					chain = Expression.Call(
						chain,
						set.MakeGenericMethod(member.Type),
						field,
						Expression.Quote(Expression.Lambda(nextValue.GetBody(target), target, item)));
				}
				else if (!config.Set.Exists(s => EntityBuilderParser.ResolveColumns(entityDescriptor, entityParameter, [s.Field], out _)?[0] == column))
				{
					chain = Expression.Call(chain, ignore.MakeGenericMethod(member.Type), field);
				}
			}

			return Expression.Lambda<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>>(
				configure.Body.Replace(configure.Parameters[0], chain),
				configure.Parameters);
		}

		static void ScanChain(LambdaExpression configure, out bool hasFetch, out bool hasGuard)
		{
			hasFetch = false;
			hasGuard = false;

			for (var expr = configure.Body; expr is MethodCallExpression call; expr = call.Object!)
			{
				switch (call.Method.Name)
				{
					case nameof(IEntityUpdateSpec<>.Fetch)              : hasFetch = true; break;
					case nameof(IEntityUpdateSpec<>.UseConcurrencyField): hasGuard = true; break;
				}
			}
		}

		static MethodCallExpression BuildCall<T>(
			MethodInfo                                                   root,
			IQueryProviderAsync                                          source,
			T                                                            item,
			Expression<Func<IEntityUpdateSpec<T>, IEntityUpdateSpec<T>>> configure)
			where T : notnull
		{
			return Expression.Call(
				null,
				root.MakeGenericMethod(typeof(T)),
				source.Expression,
				Expression.Constant(item, typeof(T)),
				Expression.Quote(configure));
		}

		static void CopyColumns<T>(IReadOnlyList<ColumnDescriptor> columns, T from, T to)
			where T : notnull
		{
			foreach (var column in columns)
			{
				column.MemberAccessor.SetValue(to, column.MemberAccessor.GetValue(from));
			}
		}

		// Without a count nothing shows that the UPDATE reached the row. Reading it back anyway could put another writer's
		// token on the item, and the next attempt would then pass the guard.
		static int CheckCount<T>(int affected)
		{
			if (affected < 0)
				throw Error(ErrorHelper.Error_EntityUpdate_RowCountUnknown, typeof(T).Name);

			return affected;
		}

		static int CheckGuard<T>(int affected, bool hasGuard)
		{
			if (affected == 0 && hasGuard)
				throw new LinqToDBConcurrencyException(string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_EntityUpdate_ConcurrencyConflict, typeof(T).Name));

			return affected;
		}

		static LinqToDBException Error(string format, params object?[] args)
			=> new(string.Format(CultureInfo.InvariantCulture, format, args));
	}
}
