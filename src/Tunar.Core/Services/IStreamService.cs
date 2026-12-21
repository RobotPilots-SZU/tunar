using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.Core.Services;

public sealed record ManagedStreamEntry(StreamConfig Config, string Label);

public readonly record struct StreamEviction(uint StreamId, string Label);

public sealed record EnableStreamResult(StreamConfig Config, StreamEviction? Evicted);

public sealed class StreamCapacityException(uint maxStreams)
	: InvalidOperationException($"All {maxStreams} stream slot(s) are active")
{
	public uint MaxStreams { get; } = maxStreams;
}

public interface IStreamService : IDisposable
{
	ReadOnlyReactiveProperty<bool> IsStreamingEnabled { get; }
	ReadOnlyReactiveProperty<int> AllocatedCount { get; }
	ReadOnlyReactiveProperty<int> PausedCount { get; }
	ReadOnlyReactiveProperty<uint?> MaxStreams { get; }
	Observable<ImmutableArray<ManagedStreamEntry>> StreamsChanged { get; }
	Observable<uint> StreamRemoved { get; }
	ImmutableArray<ManagedStreamEntry> Snapshot { get; }

	void SetMaxStreams(uint? value);

	void SyncSnapshot(bool streamingEnabled, IEnumerable<ManagedStreamEntry> streams);

	Task SetStreamingEnabledAsync(bool enabled, CancellationToken cancellationToken = default);

	Task<EnableStreamResult> EnableStreamAsync(
		PropertyRef target,
		string label,
		uint periodMs,
		uint? preferredStreamId = null,
		CancellationToken cancellationToken = default);

	Task<StreamConfig> PauseStreamAsync(
		uint streamId,
		uint? periodMs = null,
		CancellationToken cancellationToken = default);

	Task UpsertStreamAsync(
		StreamConfig config,
		string label,
		CancellationToken cancellationToken = default);

	Task<bool> ReleaseStreamAsync(
		uint streamId,
		CancellationToken cancellationToken = default);

	Task<int> ReleasePausedStreamsAsync(CancellationToken cancellationToken = default);

	Task ClearStreamsAsync(CancellationToken cancellationToken = default);
}
