using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Mapping;
using LinqToDB.Internal.Reflection;
using LinqToDB.Linq;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	/// <summary>
	/// Translates the entity-builder Update overload
	/// <c>Update&lt;T&gt;(this ITable&lt;T&gt;, T item, Expression&lt;Func&lt;IEntityUpdateSpec&lt;T&gt;, IEntityUpdateSpec&lt;T&gt;&gt;&gt; configure)</c>
	/// into the existing
	/// <c>Update&lt;T&gt;(this IQueryable&lt;T&gt;, Expression&lt;Func&lt;T, bool&gt;&gt;, Expression&lt;Func&lt;T, T&gt;&gt;)</c>
	/// shape with a PK-match predicate. <see cref="UpdateBuilder"/> handles the resulting call.
	/// </summary>
	/// <remarks>
	/// Only the sync method names are registered — the async entry points on <see cref="LinqExtensions"/>
	/// embed the sync method-info into the captured expression tree and dispatch via
	/// <c>ExecuteAsync</c>, mirroring the rest of LinqToDB.
	/// <para>
	/// The public <c>Update</c> lowers to the plain <c>q.Update(predicate, setter)</c>. A chain with <c>Fetch</c> or
	/// <c>UseConcurrencyField</c> comes from <see cref="EntityUpdateExecutor"/> under one of three marker roots, one per
	/// statement: <c>UpdateEntity</c> (UPDATE), <c>UpdateEntityWithOutput</c> (UPDATE that returns the fetched columns)
	/// and <c>UpdateEntityReadBack</c> (SELECT of the fetched columns by primary key).
	/// </para>
	/// </remarks>
	[BuildsMethodCall(nameof(LinqExtensions.Update), nameof(LinqExtensions.UpdateEntity), nameof(LinqExtensions.UpdateEntityWithOutput), nameof(LinqExtensions.UpdateEntityReadBack))]
	sealed class EntityUpdateBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call)
			=> call.IsQueryable && IsEntityUpdateShape(call);

		/// <summary>
		/// True when <paramref name="call"/> is the entity-builder shape
		/// <c>(ITable&lt;T&gt;, T, Expression&lt;Func&lt;IEntityUpdateSpec&lt;T&gt;, IEntityUpdateSpec&lt;T&gt;&gt;&gt;)</c>.
		/// </summary>
		public static bool IsEntityUpdateShape(MethodCallExpression call)
			=> EntityBuilderParser.IsEntityBuilderShape(call, typeof(IEntityUpdateSpec<>));

		protected override BuildSequenceResult BuildMethodCall(
			ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var entityType   = methodCall.Method.GetGenericArguments()[0];
			var tableArg     = methodCall.Arguments[0];
			var itemArg      = methodCall.Arguments[1];        // Expression.Constant(item, T)
			var configureArg = methodCall.Arguments[2];

			var configureLambda = configureArg.UnwrapLambda();
			var entityParameter = Expression.Parameter(entityType, "x");
			var cfg             = EntityBuilderParser.Parse(configureLambda, entityParameter);

			var root = methodCall.Method.Name;

			// A nested call is left to UpdateContext, which rejects any nested UPDATE: an error returned here would be
			// recovered by the enclosing projection and run Update on the client for every row.
			if (root is nameof(LinqExtensions.Update) && !buildInfo.IsSubQuery && (cfg.Fetch.Count > 0 || cfg.Concurrency.Count > 0))
				return BuildSequenceResult.Error(methodCall, ErrorHelper.Error_EntityUpdate_CompiledQuery);

			var entityDescriptor = builder.MappingSchema.GetEntityDescriptor(
				entityType, builder.DataContext.Options.ConnectionOptions.OnEntityDescriptorCreated);

			var pkColumns = entityDescriptor.Columns.Where(c => c.IsPrimaryKey).ToList();
			if (pkColumns.Count == 0)
				return BuildSequenceResult.Error(
					methodCall,
					$"Entity Update requires the '{entityType.Name}' table to have a primary key — none is declared.");

			var concurrencyColumns = EntityBuilderParser.ResolveColumns(entityDescriptor, entityParameter, cfg.Concurrency, out var unresolved);
			if (concurrencyColumns == null)
				return BuildSequenceResult.Error(methodCall, string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_EntityUpdate_ConcurrencySelector, unresolved, entityType.Name));

			var fetchColumns = EntityBuilderParser.ResolveColumns(entityDescriptor, entityParameter, cfg.Fetch, out unresolved);
			if (fetchColumns == null)
				return BuildSequenceResult.Error(methodCall, string.Format(CultureInfo.InvariantCulture, ErrorHelper.Error_EntityUpdate_FetchSelector, unresolved, entityType.Name));

			// Build PK predicate: t => t.Pk1 == item.Pk1 && t.Pk2 == item.Pk2 && ...
			var tParm = Expression.Parameter(entityType, "t");

			Expression? predicateBody = null;
			foreach (var pk in pkColumns)
			{
				var lhs = pk.MemberAccessor.GetGetterExpression(tParm);
				var rhs = pk.MemberAccessor.GetGetterExpression(itemArg);
				var eq  = Expression.Equal(lhs, rhs);
				predicateBody = predicateBody == null ? eq : Expression.AndAlso(predicateBody, eq);
			}

			// The row was reached through the entity filters already; keeping them here would hide it after an UPDATE that
			// changes a filtered column. The guard is dropped for the same reason: the stored token is a new one.
			if (root is nameof(LinqExtensions.UpdateEntityReadBack))
			{
				var unfiltered = Expression.Call(null,
					Methods.LinqToDB.IgnoreFilters.MakeGenericMethod(entityType),
					tableArg, Expression.Constant(Array.Empty<Type>()));

				var byKey = Expression.Call(null,
					Methods.Queryable.Where.MakeGenericMethod(entityType),
					unfiltered, Expression.Quote(Expression.Lambda(predicateBody!, tParm)));

				var xParm = Expression.Parameter(entityType, "x");

				var select = Expression.Call(null,
					Methods.Queryable.Select.MakeGenericMethod(entityType, entityType),
					byKey, Expression.Quote(Expression.Lambda(EntitySetterBuilder.BuildProjection(entityType, AddConstructorColumns(entityDescriptor, fetchColumns), xParm), xParm)));

				return builder.TryBuildSequence(new BuildInfo(buildInfo, select));
			}

			// Guard: the record is updated only while it still holds the item's current value. EntityUpdateExecutor has
			// already validated the columns and added the next value to the chain.
			foreach (var cd in concurrencyColumns)
			{
				predicateBody = Expression.AndAlso(
					predicateBody!,
					Expression.Equal(cd.GetMemberAccessExpression(tParm), cd.GetMemberAccessExpression(itemArg)));
			}

			var predicateLambda = Expression.Lambda(typeof(Func<,>).MakeGenericType(entityType, typeof(bool)), predicateBody!, tParm);

			// Build (t, s) => new T { Col = ..., ... } via the shared setter-builder.
			var tsLambda = EntitySetterBuilder.BuildUpdateSetter(
				entityType, entityDescriptor, entityParameter,
				setOverrides: cfg.Set,
				ignoreList:   cfg.Ignore);

			// Substitute s with the item constant to get t => new T { … }; rebase t to share the predicate's parameter.
			var tsTargetParm = tsLambda.Parameters[0];
			var tsSourceParm = tsLambda.Parameters[1];

			var setterBody   = tsLambda.Body.Replace(tsSourceParm, itemArg).Replace(tsTargetParm, tParm);
			var setterLambda = Expression.Lambda(typeof(Func<,>).MakeGenericType(entityType, entityType), setterBody, tParm);

			Expression synth;

			if (root is nameof(LinqExtensions.UpdateEntityWithOutput))
			{
				// Synthesise q.Where(p).UpdateWithOutput(s, (deleted, inserted) => inserted). The predicate must go
				// through Where: UpdateBuilder honours the 3-argument predicate+setter form only for a plain Update.
				// Without a fetched column the rows only serve as a count, so the key is enough.
				var deletedParm  = Expression.Parameter(entityType, "deleted");
				var insertedParm = Expression.Parameter(entityType, "inserted");

				var outputLambda = Expression.Lambda(
					typeof(Func<,,>).MakeGenericType(entityType, entityType, entityType),
					EntitySetterBuilder.BuildProjection(entityType, fetchColumns.Count > 0 ? fetchColumns : pkColumns, insertedParm),
					deletedParm, insertedParm);

				var filtered = Expression.Call(null,
					Methods.Queryable.Where.MakeGenericMethod(entityType),
					tableArg, Expression.Quote(predicateLambda));

				synth = Expression.Call(null,
					Methods.LinqToDB.Update.UpdateWithOutputSetter.MakeGenericMethod(entityType, entityType),
					filtered, Expression.Quote(setterLambda), Expression.Quote(outputLambda));
			}
			else
			{
				// Synthesise q.Update(p, s). UpdateBuilder picks it up.
				synth = Expression.Call(null,
					Methods.LinqToDB.Update.UpdatePredicateSetter.MakeGenericMethod(entityType),
					tableArg, Expression.Quote(predicateLambda), Expression.Quote(setterLambda));
			}

			return builder.TryBuildSequence(new BuildInfo(buildInfo, synth));
		}

		/// <summary>Whether the entity is created without constructor arguments, so a projection fills it through its members only.</summary>
		public static bool IsBuiltFromMembers(Type entityType)
			=> !entityType.IsAbstract && GetConstructorParameters(entityType).Count == 0;

		// A constructor parameter without a projected column receives a default value. A constructor that validates its
		// arguments would then throw while the row is read, after the UPDATE has already run.
		static List<ColumnDescriptor> AddConstructorColumns(EntityDescriptor entityDescriptor, List<ColumnDescriptor> columns)
		{
			var parameters = GetConstructorParameters(entityDescriptor.ObjectType);

			if (parameters.Count == 0)
				return columns;

			return columns
				.Concat(entityDescriptor.Columns.Where(cd => parameters.Contains(GetRootMember(cd)) && !columns.Contains(cd)))
				.ToList();
		}

		// The constructor receives the nested object, not its columns.
		static string GetRootMember(ColumnDescriptor column)
			=> column.MemberAccessor.IsComplex ? EntitySetterBuilder.SplitMemberPath(column.MemberName)[0] : column.MemberName;

		static HashSet<string> GetConstructorParameters(Type type)
		{
			var constructors = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

			return constructors.Any(c => c.GetParameters().Length == 0)
				? []
				: new(constructors.SelectMany(c => c.GetParameters()).Select(p => p.Name!), StringComparer.OrdinalIgnoreCase);
		}
	}
}
