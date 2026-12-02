using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using JetBrains.Annotations;

using LinqToDB.Async;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Reflection;
using LinqToDB.Linq;
using LinqToDB.Mapping;

using static LinqToDB.Internal.Reflection.Methods.LinqToDB.Merge;

namespace LinqToDB
{
	public static partial class LinqExtensions
	{

		private sealed class MergeQuery<TTarget, TSource>(
			IQueryable<TTarget> query
		) :
			IMergeableUsing<TTarget>,
			IMergeableOn<TTarget, TSource>,
			IMergeableSource<TTarget, TSource>,
			IMergeable<TTarget, TSource>
		{
			public IQueryable<TTarget> Query { get; } = query;
		}

		#region source/target configuration

		/// <summary>
		/// Starts merge operation definition from a subquery. If the query is not a table or a cte, it will be converted into a cte as the merge target.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <param name="target">Target table.</param>
		/// <returns>Returns merge command builder, that contains only target.</returns>
		[Pure, LinqTunnel]
		public static IMergeableUsing<TTarget> Merge<TTarget>(
			 this IQueryable<TTarget> target)
		{
			ArgumentNullException.ThrowIfNull(target);

			var query = target.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					MergeMethodInfo2.MakeGenericMethod(typeof(TTarget)),
					target.Expression));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// Starts merge operation definition from target table.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <param name="target">Target table.</param>
		/// <returns>Returns merge command builder, that contains only target.</returns>
		[Pure, LinqTunnel]
		public static IMergeableUsing<TTarget> Merge<TTarget>(
			 this ITable<TTarget> target)
			where TTarget : notnull
		{
			ArgumentNullException.ThrowIfNull(target);

			var query = target.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					MergeMethodInfo1.MakeGenericMethod(typeof(TTarget)),
					target.Expression, Expression.Constant(null, typeof(string))));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// Starts merge operation definition from target table.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <param name="target">Target table.</param>
		/// <param name="hint">Database-specific merge hint.</param>
		/// <returns>Returns merge command builder, that contains only target.</returns>
		[Pure, LinqTunnel]
		public static IMergeableUsing<TTarget> Merge<TTarget>(
			                    this ITable<TTarget> target,
			[SqlQueryDependent]      string          hint)
			where TTarget : notnull
		{
			ArgumentNullException.ThrowIfNull(target);
			ArgumentNullException.ThrowIfNull(hint);

			var query = target.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					MergeMethodInfo1.MakeGenericMethod(typeof(TTarget)),
					target.Expression, Expression.Constant(hint)));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// Starts merge operation definition from source query.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="source">Source data query.</param>
		/// <param name="target">Target query. If the query is not a table or a cte, it will be converted into a cte as the merge target.</param>
		/// <returns>Returns merge command builder with source and target set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableOn<TTarget, TSource> MergeInto<TTarget, TSource>(
			 this IQueryable<TSource> source,
			      IQueryable<TTarget> target)
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(target);

			var query = target.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					MergeIntoMethodInfo2.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					source.Expression, target.Expression));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Starts merge operation definition from source query.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="source">Source data query.</param>
		/// <param name="target">Target table.</param>
		/// <returns>Returns merge command builder with source and target set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableOn<TTarget, TSource> MergeInto<TTarget, TSource>(
			 this IQueryable<TSource> source,
			      ITable<TTarget>     target)
			where TTarget : notnull
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(target);

			var query = target.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					MergeIntoMethodInfo1.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					source.Expression, target.Expression, Expression.Constant(null, typeof(string))));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Starts merge operation definition from source query.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="source">Source data query.</param>
		/// <param name="target">Target table.</param>
		/// <param name="hint">Database-specific merge hint.</param>
		/// <returns>Returns merge command builder with source and target set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableOn<TTarget, TSource> MergeInto<TTarget, TSource>(
			                    this IQueryable<TSource> source,
			                         ITable<TTarget>     target,
			[SqlQueryDependent]      string              hint)
			where TTarget : notnull
		{
			ArgumentNullException.ThrowIfNull(source);
			ArgumentNullException.ThrowIfNull(target);
			ArgumentNullException.ThrowIfNull(hint);

			var query = target.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					MergeIntoMethodInfo1.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					source.Expression, target.Expression, Expression.Constant(hint)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Adds source query to merge command definition.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder.</param>
		/// <param name="source">Source data query.</param>
		/// <returns>Returns merge command builder with source and target set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableOn<TTarget, TSource> Using<TTarget, TSource>(
			 this IMergeableUsing<TTarget> merge,
			      IQueryable<TSource>      source)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(source);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UsingMethodInfo1.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, source.Expression));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Adds source collection to merge command definition.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder.</param>
		/// <param name="source">Source data collection.</param>
		/// <returns>Returns merge command builder with source and target set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableOn<TTarget, TSource> Using<TTarget, TSource>(
			      this IMergeableUsing<TTarget> merge,
			      IEnumerable<TSource>          source)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(source);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;

			IQueryable<TTarget> query;
			if (source is IQueryable<TSource> querySource)
				query = mergeQuery.Provider.CreateQuery<TTarget>(
					Expression.Call(
						null,
						UsingMethodInfo1.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
						mergeQuery.Expression, querySource.Expression));
			else
				query = mergeQuery.Provider.CreateQuery<TTarget>(
					Expression.Call(
						null,
						UsingMethodInfo2.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
						mergeQuery.Expression, Expression.Constant(source)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Sets target table as merge command source.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <param name="merge">Merge command builder.</param>
		/// <returns>Returns merge command builder with source and target set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableOn<TTarget, TTarget> UsingTarget<TTarget>(
			 this IMergeableUsing<TTarget> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UsingTargetMethodInfo.MakeGenericMethod(typeof(TTarget)),
					mergeQuery.Expression));

			return new MergeQuery<TTarget, TTarget>(query);
		}
		#endregion

		#region On predicate
		/// <summary>
		/// Adds definition of matching of target and source records using key value.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TKey">Source and target records join/match key type.</typeparam>
		/// <param name="merge">Merge command builder.</param>
		/// <param name="targetKey">Target record match key definition.</param>
		/// <param name="sourceKey">Source record match key definition.</param>
		/// <returns>Returns merge command builder with source, target and match (ON) set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableSource<TTarget, TSource> On<TTarget, TSource, TKey>(
			                this IMergeableOn<TTarget, TSource>  merge,
			[InstantHandle]      Expression<Func<TTarget, TKey>> targetKey,
			[InstantHandle]      Expression<Func<TSource, TKey>> sourceKey)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(targetKey);
			ArgumentNullException.ThrowIfNull(sourceKey);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					OnMethodInfo1.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TKey)),
					mergeQuery.Expression, Expression.Quote(targetKey), Expression.Quote(sourceKey)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Adds definition of matching of target and source records using match condition.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder.</param>
		/// <param name="matchCondition">Rule to match/join target and source records.</param>
		/// <returns>Returns merge command builder with source, target and match (ON) set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableSource<TTarget, TSource> On<TTarget, TSource>(
			                this IMergeableOn<TTarget, TSource>           merge,
			[InstantHandle]      Expression<Func<TTarget, TSource, bool>> matchCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(matchCondition);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					OnMethodInfo2.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Quote(matchCondition)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Adds definition of matching of target and source records using primary key columns.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <param name="merge">Merge command builder.</param>
		/// <returns>Returns merge command builder with source, target and match (ON) set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableSource<TTarget, TTarget> OnTargetKey<TTarget>(
			 this IMergeableOn<TTarget, TTarget> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					OnTargetKeyMethodInfo.MakeGenericMethod(typeof(TTarget)),
					mergeQuery.Expression));

			return new MergeQuery<TTarget, TTarget>(query);
		}
		#endregion

		#region KeepIdentity
		/// <summary>
		/// Makes insert operations of the merge command insert identity column values taken from the source
		/// instead of letting the database generate them. Applies the same rule as
		/// <see cref="Data.BulkCopyOptions.KeepIdentity"/>:
		/// <list type="bullet">
		/// <item>insert operations without a setter (<see cref="InsertWhenNotMatched{TTarget}(IMergeableSource{TTarget, TTarget})"/>,
		/// <see cref="InsertWhenNotMatchedAnd{TTarget}(IMergeableSource{TTarget, TTarget}, Expression{Func{TTarget, bool}})"/>)
		/// also insert columns marked with <see cref="ColumnAttribute.IsIdentity"/>, ignoring <see cref="ColumnAttribute.SkipOnInsert"/> for them;</item>
		/// <item>insert operations with a setter insert the columns the setter assigns, as without this call;</item>
		/// <item>update operations are not affected: without a setter they don't update identity columns.</item>
		/// </list>
		/// Must be called before any operation is added to the command.
		/// </summary>
		/// <remarks>
		/// <para>
		/// The source rows are expected to carry real identity values: a row with a default (e.g. <c>0</c>) identity
		/// value is inserted with that value.
		/// </para>
		/// <para>
		/// Provider support:
		/// <list type="bullet">
		/// <item>SQL Server, Sybase ASE: the command is wrapped into <c>SET IDENTITY_INSERT [table] ON</c> / <c>OFF</c>
		/// (the same happens for a setter that assigns an identity column without this call). The identity seed
		/// follows the inserted values.</item>
		/// <item>PostgreSQL: insert operations that insert an identity column get <c>OVERRIDING SYSTEM VALUE</c>, so
		/// <c>GENERATED ALWAYS</c> identity columns accept the values too.</item>
		/// <item>Firebird: not supported, throws <see cref="LinqToDBException"/> (as <see cref="Data.BulkCopyOptions.KeepIdentity"/>
		/// does): identity values generated by triggers would overwrite the inserted values, and <c>GENERATED ALWAYS</c>
		/// columns need a clause that fails on other columns.</item>
		/// <item>Other providers insert the identity column like any other column. It works for <c>GENERATED BY DEFAULT</c>
		/// identity columns and serial types; the database rejects values for <c>GENERATED ALWAYS</c> identity
		/// columns (Oracle, DB2, SAP HANA). A trigger that assigns the identity value unconditionally (such as the
		/// identity trigger of an Oracle table created by Linq To DB) silently replaces the inserted value.</item>
		/// </list>
		/// </para>
		/// <para>
		/// Sequences and identity generators are not adjusted after the insert on PostgreSQL, Oracle, DB2, SAP HANA
		/// and DuckDB: if inserted values are above the next generated value, reset the sequence
		/// (e.g. PostgreSQL <c>setval</c>) before inserting rows with generated identity values, or such inserts
		/// fail with duplicate key errors.
		/// </para>
		/// </remarks>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder.</param>
		/// <returns>Returns merge command builder with source, target and match (ON) set.</returns>
		[Pure, LinqTunnel]
		public static IMergeableSource<TTarget, TSource> KeepIdentity<TTarget, TSource>(
			 this IMergeableSource<TTarget, TSource> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					KeepIdentityMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression));

			return new MergeQuery<TTarget, TSource>(query);
		}
		#endregion

		#region Insert
		/// <summary>
		/// Adds new insert operation to merge and returns new merge command with added operation.
		/// This operation inserts new record to target table using data from the same fields of source record
		/// for each new record from source, not processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target and source records type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TTarget> InsertWhenNotMatched<TTarget>(
			 this IMergeableSource<TTarget, TTarget> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					InsertWhenNotMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TTarget)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, bool>>)), Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget>>))));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// Adds new insert operation to merge and returns new merge command with added operation.
		/// This operation inserts new record to target table using data from the same fields of source record
		/// for each new record from source that passes filtering with specified predicate, if it wasn't
		/// processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target and source records type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Operation execution condition over source record.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TTarget> InsertWhenNotMatchedAnd<TTarget>(
			                this IMergeableSource<TTarget, TTarget> merge,
			[InstantHandle]      Expression<Func<TTarget, bool>>    searchCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					InsertWhenNotMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TTarget)),
					mergeQuery.Expression, Expression.Quote(searchCondition), Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget>>))));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// Adds new insert operation to merge and returns new merge command with added operation.
		/// This operation inserts new record to target table using user-defined values for target columns
		/// for each new record from source, not processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="setter">Create record expression using source record. Expression should be a call to target
		/// record constructor with field/properties initializers to be recognized by API.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> InsertWhenNotMatched<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource> merge,
			[InstantHandle]      Expression<Func<TSource, TTarget>> setter)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(setter);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					InsertWhenNotMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TSource, bool>>)), Expression.Quote(setter)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Adds new insert operation to merge and returns new merge command with added operation.
		/// This operation inserts new record to target table using user-defined values for target columns
		/// for each new record from source that passes filtering with specified predicate, if it wasn't
		/// processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Operation execution condition over source record.</param>
		/// <param name="setter">Create record expression using source record. Expression should be a call to target
		/// record constructor with field/properties initializers to be recognized by API.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> InsertWhenNotMatchedAnd<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource> merge,
			[InstantHandle]      Expression<Func<TSource, bool>>    searchCondition,
			[InstantHandle]      Expression<Func<TSource, TTarget>> setter)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);
			ArgumentNullException.ThrowIfNull(setter);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					InsertWhenNotMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Quote(searchCondition), Expression.Quote(setter)));

			return new MergeQuery<TTarget, TSource>(query);
		}
		#endregion

		#region Update
		/// <summary>
		/// Adds new update operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using data from the same fields of source record
		/// for each record that was matched in source and target, if it wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target and source records type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TTarget> UpdateWhenMatched<TTarget>(
			 this IMergeableSource<TTarget, TTarget> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TTarget)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget, bool>>)), Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget, TTarget>>))));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// Adds new update operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using data from the same fields of source record
		/// for each record that was matched in source and target and passes filtering with specified predicate,
		/// if it wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target and source records type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Operation execution condition over target and source records.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TTarget> UpdateWhenMatchedAnd<TTarget>(
			                this IMergeableSource<TTarget, TTarget>       merge,
			[InstantHandle]      Expression<Func<TTarget, TTarget, bool>> searchCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TTarget)),
					mergeQuery.Expression, Expression.Quote(searchCondition), Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget, TTarget>>))));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// Adds new update operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using user-defined values for target columns
		/// for each record that was matched in source and target, if it wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="setter">Update record expression using target and source records.
		/// Expression should be a call to target record constructor with field/properties initializers to be recognized by API.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> UpdateWhenMatched<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource>          merge,
			[InstantHandle]      Expression<Func<TTarget, TSource, TTarget>> setter)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(setter);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, TSource, bool>>)), Expression.Quote(setter)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Adds new update operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using user-defined values for target columns
		/// for each record that was matched in source and target and passes filtering with specified predicate,
		/// if it wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Operation execution condition over target and source records.</param>
		/// <param name="setter">Update record expression using target and source records.
		/// Expression should be a call to target record constructor with field/properties initializers to be recognized by API.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> UpdateWhenMatchedAnd<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource>          merge,
			[InstantHandle]      Expression<Func<TTarget, TSource, bool>>    searchCondition,
			[InstantHandle]      Expression<Func<TTarget, TSource, TTarget>> setter)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);
			ArgumentNullException.ThrowIfNull(setter);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Quote(searchCondition), Expression.Quote(setter)));

			return new MergeQuery<TTarget, TSource>(query);
		}
		#endregion

		#region UpdateThenDelete
		/// <summary>
		/// IMPORTANT: This operation supported only by Oracle Database.
		/// Adds new update with delete operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using data from the same fields of source record
		/// for each record that was matched in source and target, if it wasn't processed by previous operations.
		/// After that it removes updated records if they are matched by delete predicate.
		/// </summary>
		/// <typeparam name="TTarget">Target and source records type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="deleteCondition">Delete execution condition over updated target and source records.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TTarget> UpdateWhenMatchedThenDelete<TTarget>(
			                this IMergeableSource<TTarget, TTarget>       merge,
			[InstantHandle]      Expression<Func<TTarget, TTarget, bool>> deleteCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(deleteCondition);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndThenDeleteMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TTarget)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget, bool>>)), Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget, TTarget>>)), Expression.Quote(deleteCondition)));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// IMPORTANT: This operation supported only by Oracle Database.
		/// Adds new update with delete operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using data from the same fields of source record
		/// for each record that was matched in source and target and passes filtering with specified predicate,
		/// if it wasn't processed by previous operations.
		/// After that it removes updated records if they are matched by delete predicate.
		/// </summary>
		/// <typeparam name="TTarget">Target and source records type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Update execution condition over target and source records.</param>
		/// <param name="deleteCondition">Delete execution condition over updated target and source records.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TTarget> UpdateWhenMatchedAndThenDelete<TTarget>(
			                this IMergeableSource<TTarget, TTarget>       merge,
			[InstantHandle]      Expression<Func<TTarget, TTarget, bool>> searchCondition,
			[InstantHandle]      Expression<Func<TTarget, TTarget, bool>> deleteCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);
			ArgumentNullException.ThrowIfNull(deleteCondition);

			var mergeQuery = ((MergeQuery<TTarget, TTarget>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndThenDeleteMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TTarget)),
					mergeQuery.Expression, Expression.Quote(searchCondition), Expression.Constant(null, typeof(Expression<Func<TTarget, TTarget, TTarget>>)), Expression.Quote(deleteCondition)));

			return new MergeQuery<TTarget, TTarget>(query);
		}

		/// <summary>
		/// IMPORTANT: This operation supported only by Oracle Database.
		/// Adds new update with delete operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using user-defined values for target columns
		/// for each record that was matched in source and target, if it wasn't processed by previous operations.
		/// After that it removes updated records if they matched by delete predicate.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="setter">Update record expression using target and source records.
		/// Expression should be a call to target record constructor with field/properties initializers to be recognized by API.</param>
		/// <param name="deleteCondition">Delete execution condition over updated target and source records.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> UpdateWhenMatchedThenDelete<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource>          merge,
			[InstantHandle]      Expression<Func<TTarget, TSource, TTarget>> setter,
			[InstantHandle]      Expression<Func<TTarget, TSource, bool>>    deleteCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(setter);
			ArgumentNullException.ThrowIfNull(deleteCondition);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndThenDeleteMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, TSource, bool>>)), Expression.Quote(setter), Expression.Quote(deleteCondition)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// IMPORTANT: This operation supported only by Oracle Database.
		/// Adds new update with delete operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table using user-defined values for target columns
		/// for each record that was matched in source and target and passes filtering with specified predicate,
		/// if it wasn't processed by previous operations.
		/// After that it removes updated records if they matched by delete predicate.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Update execution condition over target and source records.</param>
		/// <param name="setter">Update record expression using target and source records.
		/// Expression should be a call to target record constructor with field/properties initializers to be recognized by API.</param>
		/// <param name="deleteCondition">Delete execution condition over updated target and source records.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> UpdateWhenMatchedAndThenDelete<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource>          merge,
			[InstantHandle]      Expression<Func<TTarget, TSource, bool>>    searchCondition,
			[InstantHandle]      Expression<Func<TTarget, TSource, TTarget>> setter,
			[InstantHandle]      Expression<Func<TTarget, TSource, bool>>    deleteCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);
			ArgumentNullException.ThrowIfNull(setter);
			ArgumentNullException.ThrowIfNull(deleteCondition);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenMatchedAndThenDeleteMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Quote(searchCondition), Expression.Quote(setter), Expression.Quote(deleteCondition)));

			return new MergeQuery<TTarget, TSource>(query);
		}
		#endregion

		#region Delete
		/// <summary>
		/// Adds new delete operation to merge and returns new merge command with added operation.
		/// This operation removes record in target table for each record that was matched in source and target,
		/// if it wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> DeleteWhenMatched<TTarget, TSource>(
			 this IMergeableSource<TTarget, TSource> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					DeleteWhenMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, TSource, bool>>))));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// Adds new delete operation to merge and returns new merge command with added operation.
		/// This operation removes record in target table for each record that was matched in source and target,
		/// if it was matched by operation predicate and wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Operation execution condition over target and source records.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> DeleteWhenMatchedAnd<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource>       merge,
			[InstantHandle]      Expression<Func<TTarget, TSource, bool>> searchCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					DeleteWhenMatchedAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Quote(searchCondition)));

			return new MergeQuery<TTarget, TSource>(query);
		}
		#endregion

		#region UpdateBySource
		/// <summary>
		/// IMPORTANT: This operation supported only by Microsoft SQL Server.
		/// Adds new update by source operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table for each record that was matched only in target
		/// using user-defined values for target columns, if it wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="setter">Update record expression using target record. Expression should be a call to
		/// target record constructor with field/properties initializers to be recognized by API.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> UpdateWhenNotMatchedBySource<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource> merge,
			[InstantHandle]      Expression<Func<TTarget, TTarget>> setter)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(setter);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenNotMatchedBySourceAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, bool>>)), Expression.Quote(setter)));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// IMPORTANT: This operation supported only by Microsoft SQL Server.
		/// Adds new update by source operation to merge and returns new merge command with added operation.
		/// This operation updates record in target table for each record that was matched only in target
		/// using user-defined values for target columns, if it passed filtering by operation predicate and
		/// wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Operation execution condition over target record.</param>
		/// <param name="setter">Update record expression using target record. Expression should be a call to
		/// target record constructor with field/properties initializers to be recognized by API.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> UpdateWhenNotMatchedBySourceAnd<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource> merge,
			[InstantHandle]      Expression<Func<TTarget, bool>>    searchCondition,
			[InstantHandle]      Expression<Func<TTarget, TTarget>> setter)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);
			ArgumentNullException.ThrowIfNull(setter);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					UpdateWhenNotMatchedBySourceAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Quote(searchCondition), Expression.Quote(setter)));

			return new MergeQuery<TTarget, TSource>(query);
		}
		#endregion

		#region DeleteBySource
		/// <summary>
		/// IMPORTANT: This operation supported only by Microsoft SQL Server.
		/// Adds new delete by source operation to merge and returns new merge command with added operation.
		/// This operation removes record in target table for each record that was matched only in target
		/// and wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> DeleteWhenNotMatchedBySource<TTarget, TSource>(
			 this IMergeableSource<TTarget, TSource> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					DeleteWhenNotMatchedBySourceAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Constant(null, typeof(Expression<Func<TTarget, bool>>))));

			return new MergeQuery<TTarget, TSource>(query);
		}

		/// <summary>
		/// IMPORTANT: This operation supported only by Microsoft SQL Server.
		/// Adds new delete by source operation to merge and returns new merge command with added operation.
		/// This operation removes record in target table for each record that was matched only in target
		/// and passed filtering with operation predicate, if it wasn't processed by previous operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command builder interface.</param>
		/// <param name="searchCondition">Operation execution condition over target record.</param>
		/// <returns>Returns new merge command builder with new operation.</returns>
		[Pure, LinqTunnel]
		public static IMergeable<TTarget, TSource> DeleteWhenNotMatchedBySourceAnd<TTarget, TSource>(
			                this IMergeableSource<TTarget, TSource> merge,
			[InstantHandle]      Expression<Func<TTarget, bool>>    searchCondition)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(searchCondition);

			var mergeQuery = ((MergeQuery<TTarget, TSource>)merge).Query;
			var query = mergeQuery.Provider.CreateQuery<TTarget>(
				Expression.Call(
					null,
					DeleteWhenNotMatchedBySourceAndMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
					mergeQuery.Expression, Expression.Quote(searchCondition)));

			return new MergeQuery<TTarget, TSource>(query);
		}
		#endregion

		#region Merge

		/// <summary>
		/// Executes merge command and returns total number of target records, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <returns>Returns number of target table records, affected by merge command.</returns>
		public static int Merge<TTarget, TSource>(
			 this IMergeable<TTarget, TSource> merge)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				ExecuteMergeMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
				currentQuery.Expression);

			return currentQuery.Execute<int>(expr);
		}

		/// <summary>
		/// Executes merge command and returns output information, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new.
		/// Expression supports only record new expression with field initializers.</param>
		/// <returns>Sequence of records returned by output.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// <item>Firebird 3+ (doesn't support "action" parameter and prior to version 5 doesn't support more than one record; database limitation)</item>
		/// <item>PostgreSQL 17+ (doesn't support old data; database limitation)</item>
		/// </list>
		/// </remarks>
		public static IEnumerable<TOutput> MergeWithOutput<TTarget,TSource,TOutput>(
			this IMergeable<TTarget, TSource>                     merge,
			     Expression<Func<string,TTarget,TTarget,TOutput>> outputExpression)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				Methods.LinqToDB.Merge.MergeWithOutput.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				Expression.Quote(outputExpression));

			return currentQuery.CreateQuery<TOutput>(expr).AsEnumerable();
		}

		/// <summary>
		/// Executes merge command and returns output information, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new, <typeparamref name="TSource"/> source.
		/// Expression supports only record new expression with field initializers.</param>
		/// <returns>Sequence of records returned by output.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// <item>Firebird 3+ (doesn't support "action" parameter and prior to version 5 doesn't support more than one record; database limitation)</item>
		/// <item>PostgreSQL 17+ (doesn't support old data; database limitation)</item>
		/// </list>
		/// </remarks>
		public static IEnumerable<TOutput> MergeWithOutput<TTarget,TSource,TOutput>(
			this IMergeable<TTarget,TSource>                         merge,
			Expression<Func<string,TTarget,TTarget,TSource,TOutput>> outputExpression)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				MergeWithOutputSource.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				Expression.Quote(outputExpression));

			return currentQuery.CreateQuery<TOutput>(expr).AsEnumerable();
		}

		/// <summary>
		/// Executes merge command and returns output information, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new.        		
		/// Expression supports only record new expression with field initializers.</param>
		/// <returns>Async sequence of records returned by output.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// <item>Firebird 3+ (doesn't support "action" parameter and prior to version 5 doesn't support more than one record; database limitation)</item>
		/// <item>PostgreSQL 17+ (doesn't support old data; database limitation)</item>
		/// </list>
		/// </remarks>
		public static IAsyncEnumerable<TOutput> MergeWithOutputAsync<TTarget, TSource, TOutput>(
			this IMergeable<TTarget,TSource>                 merge,
			Expression<Func<string,TTarget,TTarget,TOutput>> outputExpression)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				Methods.LinqToDB.Merge.MergeWithOutput.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				Expression.Quote(outputExpression));

			return currentQuery.CreateQuery<TOutput>(expr).AsAsyncEnumerable();
		}

		/// <summary>
		/// Executes merge command and returns output information, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new, <typeparamref name="TSource"/> source.        		
		/// Expression supports only record new expression with field initializers.</param>
		/// <returns>Async sequence of records returned by output.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// <item>Firebird 3+ (doesn't support "action" parameter and prior to version 5 doesn't support more than one record; database limitation)</item>
		/// <item>PostgreSQL 17+ (doesn't support old data; database limitation)</item>
		/// </list>
		/// </remarks>
		public static IAsyncEnumerable<TOutput> MergeWithOutputAsync<TTarget,TSource,TOutput>(
			this IMergeable<TTarget,TSource>                         merge,
			Expression<Func<string,TTarget,TTarget,TSource,TOutput>> outputExpression)
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget,TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				MergeWithOutputSource.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				Expression.Quote(outputExpression));

			return currentQuery.CreateQuery<TOutput>(expr).AsAsyncEnumerable();
		}

		/// <summary>
		/// Executes merge command, inserts output information into table and returns total number of target records, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputTable">Table which should handle output result.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new.
        /// Expression supports only record new expression with field initializers.</param>
		/// <returns>Returns number of target table records, affected by merge command.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// </list>
		/// </remarks>
		public static int MergeWithOutputInto<TTarget,TSource,TOutput>(
			this IMergeable<TTarget,TSource>                 merge,
			ITable<TOutput>                                  outputTable,
			Expression<Func<string,TTarget,TTarget,TOutput>> outputExpression
			)
			where TOutput: notnull
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputTable);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				Methods.LinqToDB.Merge.MergeWithOutputInto.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				((IQueryable<TOutput>)outputTable).Expression,
				Expression.Quote(outputExpression));

			return currentQuery.Execute<int>(expr);
		}

		/// <summary>
		/// Executes merge command, inserts output information into table and returns total number of target records, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputTable">Table which should handle output result.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new, <typeparamref name="TSource"/> source.
        /// Expression supports only record new expression with field initializers.</param>
		/// <returns>Returns number of target table records, affected by merge command.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// </list>
		/// </remarks>
		public static int MergeWithOutputInto<TTarget,TSource,TOutput>(
			this IMergeable<TTarget,TSource>                         merge,
			ITable<TOutput>                                          outputTable,
			Expression<Func<string,TTarget,TTarget,TSource,TOutput>> outputExpression
			)
			where TOutput: notnull
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputTable);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				MergeWithOutputIntoSource.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				((IQueryable<TOutput>)outputTable).Expression,
				Expression.Quote(outputExpression));

			return currentQuery.Execute<int>(expr);
		}

		/// <summary>
		/// Executes merge command, inserts output information into table and returns total number of target records, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputTable">Table which should handle output result.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new.
		/// Expression supports only record new expression with field initializers.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>Returns number of target table records, affected by merge command.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// </list>
		/// </remarks>
		public static Task<int> MergeWithOutputIntoAsync<TTarget, TSource, TOutput>(
			this IMergeable<TTarget, TSource>                merge,
			ITable<TOutput>                                  outputTable,
			Expression<Func<string,TTarget,TTarget,TOutput>> outputExpression,
			CancellationToken                                token = default
		)
			where TOutput: notnull
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputTable);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				Methods.LinqToDB.Merge.MergeWithOutputInto.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				((IQueryable<TOutput>)outputTable).Expression,
				Expression.Quote(outputExpression)
			);

			return currentQuery.ExecuteAsync<int>(expr, token);
		}

		/// <summary>
		/// Executes merge command, inserts output information into table and returns total number of target records, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <typeparam name="TOutput">Output table record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="outputTable">Table which should handle output result.</param>
		/// <param name="outputExpression">Output record constructor expression.
		/// Parameters passed are as follows: string merge action, <typeparamref name="TTarget"/> old, <typeparamref name="TTarget"/> new, <typeparamref name="TSource"/> source.
		/// Expression supports only record new expression with field initializers.</param>
		/// <param name="token">Optional asynchronous operation cancellation token.</param>
		/// <returns>Returns number of target table records, affected by merge command.</returns>
		/// <remarks>
		/// Database support:
		/// <list type="bullet">
		/// <item>SQL Server 2008+</item>
		/// </list>
		/// </remarks>
		public static Task<int> MergeWithOutputIntoAsync<TTarget,TSource,TOutput>(
			this IMergeable<TTarget,TSource>                         merge,
			ITable<TOutput>                                          outputTable,
			Expression<Func<string,TTarget,TTarget,TSource,TOutput>> outputExpression,
			CancellationToken                                        token = default
		)
			where TOutput: notnull
		{
			ArgumentNullException.ThrowIfNull(merge);
			ArgumentNullException.ThrowIfNull(outputTable);
			ArgumentNullException.ThrowIfNull(outputExpression);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				MergeWithOutputIntoSource.MakeGenericMethod(typeof(TTarget), typeof(TSource), typeof(TOutput)),
				currentQuery.Expression,
				((IQueryable<TOutput>)outputTable).Expression,
				Expression.Quote(outputExpression)
			);

			return currentQuery.ExecuteAsync<int>(expr, token);
		}

		#endregion

		#region MergeAsync
		/// <summary>
		/// Executes merge command and returns total number of target records, affected by merge operations.
		/// </summary>
		/// <typeparam name="TTarget">Target record type.</typeparam>
		/// <typeparam name="TSource">Source record type.</typeparam>
		/// <param name="merge">Merge command definition.</param>
		/// <param name="token">Asynchronous operation cancellation token.</param>
		/// <returns>Returns number of target table records, affected by merge command.</returns>
		public static Task<int> MergeAsync<TTarget, TSource>(
			 this IMergeable<TTarget, TSource> merge,
			               CancellationToken   token = default)
		{
			ArgumentNullException.ThrowIfNull(merge);

			var mergeQuery   = ((MergeQuery<TTarget, TSource>)merge).Query;
			var currentQuery = mergeQuery.GetLinqToDBSource();

			var expr = Expression.Call(
				null,
				ExecuteMergeMethodInfo.MakeGenericMethod(typeof(TTarget), typeof(TSource)),
				currentQuery.Expression);

			return currentQuery.ExecuteAsync<int>(expr, token);
		}
		#endregion
	}
}
