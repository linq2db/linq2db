using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Linq.Translation
{
	/// <summary>
	/// Read-only, translation-relevant subset of the provider's <c>SqlProviderFlags</c>, exposed to member
	/// translators via <see cref="ITranslationContext.ProviderFlags"/>. Only the flags member translators need
	/// are surfaced here, rather than the whole <c>SqlProviderFlags</c>.
	/// </summary>
	public sealed class TranslationProviderFlags
	{
		/// <summary>Initializes a new <see cref="TranslationProviderFlags"/>.</summary>
		/// <param name="defaultNullsOrdering">The provider's natural NULL placement when no <c>NULLS FIRST</c>/<c>NULLS LAST</c> is specified.</param>
		/// <param name="isNullsOrderingSupported">Whether the provider supports the <c>NULLS FIRST</c>/<c>NULLS LAST</c> keyword in <c>ORDER BY</c>.</param>
		public TranslationProviderFlags(NullsDefaultOrdering defaultNullsOrdering, bool isNullsOrderingSupported)
			: this(defaultNullsOrdering, isNullsOrderingSupported, false, false, false)
		{
		}

		/// <summary>Initializes a new <see cref="TranslationProviderFlags"/> that lowers no time zone conversion.</summary>
		/// <param name="defaultNullsOrdering">The provider's natural NULL placement when no <c>NULLS FIRST</c>/<c>NULLS LAST</c> is specified.</param>
		/// <param name="isNullsOrderingSupported">Whether the provider supports the <c>NULLS FIRST</c>/<c>NULLS LAST</c> keyword in <c>ORDER BY</c>.</param>
		/// <param name="canLowerIntervalDifference">Whether an elapsed date difference can be lowered to a value.</param>
		/// <param name="canLowerIntervalPart">Whether a member of an elapsed date difference can be lowered.</param>
		/// <param name="canLowerIntervalShift">Whether a date shifted by an interval can be lowered.</param>
		/// <param name="intervalResolution">The finest unit the provider can resolve when measuring elapsed time.</param>
		/// <param name="canMeasureDifferenceInTicks">Whether an elapsed date difference can become a tick count.</param>
		public TranslationProviderFlags(
			NullsDefaultOrdering defaultNullsOrdering,
			bool                 isNullsOrderingSupported,
			bool                 canLowerIntervalDifference,
			bool                 canLowerIntervalPart,
			bool                 canLowerIntervalShift,
			SqlIntervalUnit      intervalResolution,
			bool                 canMeasureDifferenceInTicks)
			: this(defaultNullsOrdering, isNullsOrderingSupported, canLowerIntervalDifference, canLowerIntervalPart, canLowerIntervalShift, intervalResolution, canMeasureDifferenceInTicks, false, false, false, false)
		{
		}

		/// <summary>Initializes a new <see cref="TranslationProviderFlags"/>.</summary>
		/// <param name="defaultNullsOrdering">The provider's natural NULL placement when no <c>NULLS FIRST</c>/<c>NULLS LAST</c> is specified.</param>
		/// <param name="isNullsOrderingSupported">Whether the provider supports the <c>NULLS FIRST</c>/<c>NULLS LAST</c> keyword in <c>ORDER BY</c>.</param>
		/// <param name="canLowerIntervalDifference">Whether an elapsed date difference can be lowered to a value.</param>
		/// <param name="canLowerIntervalPart">Whether a member of an elapsed date difference can be lowered.</param>
		/// <param name="canLowerIntervalShift">Whether a date shifted by an interval can be lowered.</param>
		/// <param name="intervalResolution">The finest unit the provider can resolve when measuring elapsed time.</param>
		/// <param name="canMeasureDifferenceInTicks">Whether an elapsed date difference can become a tick count.</param>
		/// <param name="canAttachZone">Whether a wall-clock reading can be given a zone's offset.</param>
		/// <param name="canConvertZone">Whether an instant can be re-expressed with another zone's offset.</param>
		/// <param name="canReadWallTime">Whether the wall-clock reading an instant shows in a zone can be produced.</param>
		/// <param name="requiresConstantTimeZone">Whether the time zone must be a constant rather than a bind.</param>
		/// <param name="canAttachFixedOffset">
		/// Whether a wall-clock reading can be given a fixed offset. Not implied by <paramref name="canAttachZone"/>:
		/// a provider that answers only the zone capabilities answers no fixed-offset one.
		/// </param>
		/// <param name="canConvertToFixedOffset">
		/// Whether an instant can be re-expressed with a fixed offset. Not implied by <paramref name="canConvertZone"/>.
		/// </param>
		/// <param name="canReadWallTimeAtFixedOffset">
		/// Whether the wall-clock reading an instant shows at a fixed offset can be produced. Not implied by
		/// <paramref name="canReadWallTime"/>.
		/// </param>
		public TranslationProviderFlags(
			NullsDefaultOrdering defaultNullsOrdering,
			bool                 isNullsOrderingSupported,
			bool                 canLowerIntervalDifference,
			bool                 canLowerIntervalPart,
			bool                 canLowerIntervalShift,
			SqlIntervalUnit      intervalResolution           = SqlIntervalUnit.Tick,
			bool                 canMeasureDifferenceInTicks  = true,
			bool                 canAttachZone                = false,
			bool                 canConvertZone               = false,
			bool                 canReadWallTime              = false,
			bool                 requiresConstantTimeZone     = false,
			bool                 canAttachFixedOffset         = false,
			bool                 canConvertToFixedOffset      = false,
			bool                 canReadWallTimeAtFixedOffset = false)
		{
			RequiresConstantTimeZone      = requiresConstantTimeZone;
			DefaultNullsOrdering          = defaultNullsOrdering;
			IsNullsOrderingSupported      = isNullsOrderingSupported;
			CanLowerIntervalDifference    = canLowerIntervalDifference;
			CanLowerIntervalPart          = canLowerIntervalPart;
			CanLowerIntervalShift         = canLowerIntervalShift;
			IntervalResolution            = intervalResolution;
			CanMeasureDifferenceInTicks   = canMeasureDifferenceInTicks;
			_canAttachZone                = canAttachZone;
			_canConvertZone               = canConvertZone;
			_canReadWallTime              = canReadWallTime;
			_canAttachFixedOffset         = canAttachFixedOffset;
			_canConvertToFixedOffset      = canConvertToFixedOffset;
			_canReadWallTimeAtFixedOffset = canReadWallTimeAtFixedOffset;
		}

		/// <summary>
		/// Whether the provider's grammar demands a constant in the time zone position rather than a bind. Where it
		/// does, the translator demotes the zone to a constant, which also puts its value in the query cache key.
		/// </summary>
		public bool RequiresConstantTimeZone { get; }

		readonly bool _canAttachZone;
		readonly bool _canConvertZone;
		readonly bool _canReadWallTime;

		/// <summary>
		/// Whether the provider can render the given time zone conversion. Asked while the expression is still being
		/// built, so a translator that cannot have one can decline and leave the member to .NET rather than letting
		/// the SQL builder fail the whole query.
		/// </summary>
		/// <remarks>
		/// The three kinds are separate capabilities rather than one flag: a provider whose offset-carrying type keeps
		/// the instant and nothing else can still read the wall clock in a named zone and attach a zone to a wall
		/// clock, so it supports <see cref="SqlTimeZoneConversionKind.ToWallTime"/> and
		/// <see cref="SqlTimeZoneConversionKind.AttachZone"/> but not <see cref="SqlTimeZoneConversionKind.ConvertZone"/>,
		/// and what it attaches reads back at <c>+00:00</c>.
		/// </remarks>
		public bool CanLowerTimeZoneConversion(SqlTimeZoneConversionKind kind) => kind switch
		{
			SqlTimeZoneConversionKind.AttachZone  => _canAttachZone,
			SqlTimeZoneConversionKind.ConvertZone => _canConvertZone,
			_                                     => _canReadWallTime,
		};

		readonly bool _canAttachFixedOffset;
		readonly bool _canConvertToFixedOffset;
		readonly bool _canReadWallTimeAtFixedOffset;

		/// <summary>
		/// Whether the provider can render the given conversion when the zone is a fixed offset - a
		/// <see cref="System.TimeSpan"/> or the literal <c>'UTC'</c> - rather than a zone name. Asked instead of
		/// <see cref="CanLowerTimeZoneConversion"/> wherever the zone is known to be fixed by the time the question
		/// is asked.
		/// </summary>
		/// <remarks>
		/// A separate capability because a dialect can have the one without the other: SQL Server before 2016 has
		/// no zone database, yet moves an instant to an offset and attaches one to a wall clock with its own
		/// functions.
		/// </remarks>
		public bool CanLowerFixedOffsetConversion(SqlTimeZoneConversionKind kind) => kind switch
		{
			SqlTimeZoneConversionKind.AttachZone  => _canAttachFixedOffset,
			SqlTimeZoneConversionKind.ConvertZone => _canConvertToFixedOffset,
			_                                     => _canReadWallTimeAtFixedOffset,
		};

		/// <summary>The provider's natural NULL placement when no <c>NULLS FIRST</c>/<c>NULLS LAST</c> is specified.</summary>
		public NullsDefaultOrdering DefaultNullsOrdering { get; }

		/// <summary>Whether the provider supports the <c>NULLS FIRST</c>/<c>NULLS LAST</c> keyword in <c>ORDER BY</c>.</summary>
		public bool IsNullsOrderingSupported { get; }

		/// <summary>
		/// Whether an elapsed date difference can be lowered to a value. Answered by the provider's
		/// <c>SqlExpressionConvertVisitor</c>, which owns the lowering and documents the contract.
		/// </summary>
		public bool CanLowerIntervalDifference { get; }

		/// <summary>
		/// Whether a member of an elapsed date difference can be lowered. Separate from
		/// <see cref="CanLowerIntervalDifference"/> because a provider may have only this half.
		/// </summary>
		public bool CanLowerIntervalPart { get; }

		/// <summary>
		/// Whether a date shifted by an interval can be lowered. Read for a shift by a <em>declared</em> duration
		/// only: that amount is real and nothing later removes it, so a provider that cannot spend one says so while
		/// the expression is still being built and leaves a projection free to fall back to .NET. A shift by a
		/// computed difference is built regardless, because it may cancel against the difference it came from and
		/// ask the provider for nothing at all.
		/// </summary>
		public bool CanLowerIntervalShift { get; }

		/// <summary>
		/// The finest unit the provider can resolve when measuring elapsed time. A <em>component</em> asked for in
		/// a finer unit is identically zero rather than merely imprecise, so the translator declines to build it
		/// and leaves the member to .NET.
		/// </summary>
		public SqlIntervalUnit IntervalResolution { get; }

		/// <summary>
		/// Whether an elapsed date difference can become a tick count. Where it cannot, a <em>total</em> asked for
		/// in a unit finer than <see cref="IntervalResolution"/> has nowhere to come from, so the translator
		/// declines to build it and leaves the member to .NET rather than letting the SQL builder fail the whole
		/// query. A total is otherwise built: a coarser measurement quantises one without making it meaningless.
		/// </summary>
		public bool CanMeasureDifferenceInTicks { get; }
	}
}
