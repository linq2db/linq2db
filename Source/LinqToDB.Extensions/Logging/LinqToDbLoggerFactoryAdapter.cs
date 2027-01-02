using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using LinqToDB.Data;

using Microsoft.Extensions.Logging;

namespace LinqToDB.Extensions.Logging
{
	public class LinqToDBLoggerFactoryAdapter
	{
		private readonly ILogger<DataConnection> _logger;
		private readonly LogLevel                _infoLevel;

		public LinqToDBLoggerFactoryAdapter(ILoggerFactory loggerFactory)
			: this(loggerFactory, LogLevel.Information)
		{
		}

		/// <param name="loggerFactory">Factory used to resolve the logger.</param>
		/// <param name="logLevel">
		/// Level at which <see cref="TraceLevel.Info"/> messages (query text, execution time, record count) are logged.
		/// </param>
		public LinqToDBLoggerFactoryAdapter(ILoggerFactory loggerFactory, LogLevel logLevel)
		{
			_logger    = loggerFactory.CreateLogger<DataConnection>();
			_infoLevel = logLevel;
		}

		[SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "Maybe we will use category in future")]
		public void OnTrace(string? message, string? category, TraceLevel level)
		{
			var logLevel = level switch
			{
				TraceLevel.Error   => LogLevel.Error,
				TraceLevel.Info    => _infoLevel,
				TraceLevel.Verbose => LogLevel.Trace,
				TraceLevel.Warning => LogLevel.Warning,
				_                  => LogLevel.None,
			};

			_logger.Log(logLevel, 0, message, null, (s, exception) => s ?? string.Empty);
		}
	}
}
