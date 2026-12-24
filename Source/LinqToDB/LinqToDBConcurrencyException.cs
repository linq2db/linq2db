using System;

namespace LinqToDB
{
	/// <summary>
	/// Exception, thrown when an update guarded by a concurrency field affected no records: the record was changed or
	/// deleted after the item was loaded, or a query filter hides it.
	/// </summary>
	/// <seealso cref="Linq.IEntityUpdateSpec{TTarget}.UseConcurrencyField{TV}"/>
	[Serializable]
	public class LinqToDBConcurrencyException : LinqToDBException
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="LinqToDBConcurrencyException"/> class
		/// with the specified error message.
		/// </summary>
		/// <param name="message">The message to display to the client when the
		/// exception is thrown.</param>
		/// <seealso cref="Exception.Message"/>
		public LinqToDBConcurrencyException(string message)
			: base(message)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="LinqToDBConcurrencyException"/> class
		/// with the specified error message and InnerException property.
		/// </summary>
		/// <param name="message">The message to display to the client when the
		/// exception is thrown.</param>
		/// <param name="innerException">The InnerException, if any, that threw
		/// the current exception.</param>
		/// <seealso cref="Exception.Message"/>
		/// <seealso cref="Exception.InnerException"/>
		public LinqToDBConcurrencyException(string message, Exception innerException)
			: base(message, innerException)
		{
		}
	}
}
