using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.Options;

namespace LinqToDB.DataProvider.MySql
{
	/// <param name="BulkCopyType">
	/// Default bulk copy mode, used for MySql by <see cref="DataContextExtensions.BulkCopy{T}(IDataContext, IEnumerable{T})"/>
	/// methods, if mode is not specified explicitly.
	/// Default value: <see cref="BulkCopyType.MultipleRows"/>.
	/// </param>
	/// <param name="NoBackslashEscapes">
	/// Set to <see langword="true"/> when the server <c>sql_mode</c> contains <c>NO_BACKSLASH_ESCAPES</c>: a backslash in a
	/// string literal is then an ordinary character and is written once instead of doubled. The server mode is not read from
	/// the connection; set the matching driver option too (MySqlConnector: <c>No Backslash Escapes=true</c>).
	/// Default value: <see langword="false"/>.
	/// </param>
	public sealed record MySqlOptions
	(
		BulkCopyType BulkCopyType       = BulkCopyType.MultipleRows,
		bool         NoBackslashEscapes = false
		// If you add another parameter here, don't forget to update
		// MySqlOptions copy constructor and CreateID method.
	)
		: DataProviderOptions<MySqlOptions>(BulkCopyType)
	{
		public MySqlOptions() : this(BulkCopyType.MultipleRows)
		{
		}

		MySqlOptions(MySqlOptions original) : base(original)
		{
			NoBackslashEscapes = original.NoBackslashEscapes;
		}

		protected override IdentifierBuilder CreateID(IdentifierBuilder builder) => builder
			.Add(NoBackslashEscapes)
			;

		#region IEquatable implementation

		public bool Equals([NotNullWhen(true)] MySqlOptions? other)
		{
			if (ReferenceEquals(null, other)) return false;
			if (ReferenceEquals(this, other)) return true;

			return ((IOptionSet)this).ConfigurationID == ((IOptionSet)other).ConfigurationID;
		}

		public override int GetHashCode()
		{
			return ((IOptionSet)this).ConfigurationID;
		}

		#endregion
	}
}
