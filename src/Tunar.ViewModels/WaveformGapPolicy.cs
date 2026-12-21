namespace Tunar.ViewModels;

public readonly record struct WaveformSampleCursor(
	bool HasLast,
	uint LastSeq,
	uint LastTimestampMs);

public static class WaveformGapPolicy
{
	public const double GapPeriodMultiplier = 2.5;
	public const double GapMinExtraMs = 50.0;

	public static bool ShouldStartNewSegment(
		WaveformSampleCursor cursor,
		uint seq,
		uint timestampMs,
		uint periodMs)
	{
		if (!cursor.HasLast)
		{
			return true;
		}

		// Timestamp rollback (e.g. device reboot) breaks segment so DataLogger keeps ascending X
		if (timestampMs < cursor.LastTimestampMs)
		{
			return true;
		}

		// Sequence discontinuity covers packet drops and pause/resume gaps
		if (unchecked(seq - cursor.LastSeq) != 1)
		{
			return true;
		}

		if (periodMs > 0)
		{
			double dtMs = (double)timestampMs - cursor.LastTimestampMs;
			double thresholdMs = Math.Max(
				periodMs * GapPeriodMultiplier,
				periodMs + GapMinExtraMs);
			if (dtMs > thresholdMs)
			{
				return true;
			}
		}

		return false;
	}
}
