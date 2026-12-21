using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.Core.Services;

/// <summary>
/// Manages device telemetry stream slots, LRU paused eviction, and bulk release over ITuningService
/// </summary>
public sealed class StreamService(ITuningService tuningService) : IStreamService
{
	readonly record struct ActiveStreamEntry(
		StreamConfig Config,
		string Label,
		long LastUsedSeq);

	readonly Lock sync = new();
	readonly Dictionary<uint, ActiveStreamEntry> activeStreams = [];
	readonly ReactiveProperty<bool> isStreamingEnabled = new(false);
	readonly ReactiveProperty<int> allocatedCount = new(0);
	readonly ReactiveProperty<int> pausedCount = new(0);
	readonly ReactiveProperty<uint?> maxStreams = new(null);
	readonly Subject<ImmutableArray<ManagedStreamEntry>> streamsChanged = new();
	readonly Subject<uint> streamRemoved = new();
	long nextUsageSeq;

	public ReadOnlyReactiveProperty<bool> IsStreamingEnabled => isStreamingEnabled;
	public ReadOnlyReactiveProperty<int> AllocatedCount => allocatedCount;
	public ReadOnlyReactiveProperty<int> PausedCount => pausedCount;
	public ReadOnlyReactiveProperty<uint?> MaxStreams => maxStreams;
	public Observable<ImmutableArray<ManagedStreamEntry>> StreamsChanged => streamsChanged;
	public Observable<uint> StreamRemoved => streamRemoved;

	public ImmutableArray<ManagedStreamEntry> Snapshot
	{
		get
		{
			lock (sync)
			{
				return SnapshotLocked();
			}
		}
	}

	public void SetMaxStreams(uint? value) => maxStreams.Value = value;

	public void SyncSnapshot(bool streamingEnabled, IEnumerable<ManagedStreamEntry> streams)
	{
		ImmutableArray<ManagedStreamEntry> snapshot;
		int paused;
		lock (sync)
		{
			activeStreams.Clear();
			foreach (var item in streams)
			{
				activeStreams[item.Config.StreamId] = new ActiveStreamEntry(
					item.Config,
					item.Label,
					++nextUsageSeq);
			}

			snapshot = SnapshotLocked();
			paused = CountPausedLocked();
		}

		isStreamingEnabled.Value = streamingEnabled;
		PublishSnapshot(snapshot, paused);
	}

	public async Task SetStreamingEnabledAsync(
		bool enabled,
		CancellationToken cancellationToken = default)
	{
		await tuningService
			.SetStreamingEnabledAsync(enabled, cancellationToken)
			.ConfigureAwait(false);
		isStreamingEnabled.Value = enabled;
	}

	public async Task<EnableStreamResult> EnableStreamAsync(
		PropertyRef target,
		string label,
		uint periodMs,
		uint? preferredStreamId = null,
		CancellationToken cancellationToken = default)
	{
		uint streamId;
		StreamEviction? evicted = null;

		if (TryPlanEnable(target, preferredStreamId, out uint? plannedId, out var victim))
		{
			if (victim is { } candidate)
			{
				await RemoveFromDeviceAsync(candidate.Config.StreamId, cancellationToken)
					.ConfigureAwait(false);
				_ = RemoveLocally(candidate.Config.StreamId);
				evicted = new StreamEviction(candidate.Config.StreamId, candidate.Label);
				streamId = candidate.Config.StreamId;
			}
			else
			{
				streamId = plannedId!.Value;
			}
		}
		else
		{
			throw new StreamCapacityException(maxStreams.Value ?? 0);
		}

		var config = new StreamConfig(streamId, target, periodMs, true);
		await tuningService
			.SetStreamAsync(config, cancellationToken)
			.ConfigureAwait(false);

		UpsertLocally(config, label);
		return new EnableStreamResult(config, evicted);
	}

	public async Task<StreamConfig> PauseStreamAsync(
		uint streamId,
		uint? periodMs = null,
		CancellationToken cancellationToken = default)
	{
		ActiveStreamEntry existing;
		lock (sync)
		{
			if (!activeStreams.TryGetValue(streamId, out existing))
			{
				throw new KeyNotFoundException($"Stream {streamId} is not tracked");
			}
		}

		uint nextPeriodMs = periodMs is > 0 ? periodMs.Value : existing.Config.PeriodMs;
		var disabledConfig = new StreamConfig(
			existing.Config.StreamId,
			existing.Config.Target,
			nextPeriodMs,
			false);
		await tuningService
			.SetStreamAsync(disabledConfig, cancellationToken)
			.ConfigureAwait(false);

		UpsertLocally(disabledConfig, existing.Label);
		return disabledConfig;
	}

	public async Task UpsertStreamAsync(
		StreamConfig config,
		string label,
		CancellationToken cancellationToken = default)
	{
		await tuningService
			.SetStreamAsync(config, cancellationToken)
			.ConfigureAwait(false);
		UpsertLocally(config, label);
	}

	public async Task<bool> ReleaseStreamAsync(
		uint streamId,
		CancellationToken cancellationToken = default)
	{
		await RemoveFromDeviceAsync(streamId, cancellationToken).ConfigureAwait(false);
		return RemoveLocally(streamId);
	}

	public async Task<int> ReleasePausedStreamsAsync(
		CancellationToken cancellationToken = default)
	{
		uint[] pausedIds;
		lock (sync)
		{
			pausedIds =
			[.. activeStreams.Values
				.Where(static entry => !entry.Config.Enabled)
				.OrderBy(static entry => entry.LastUsedSeq)
				.Select(static entry => entry.Config.StreamId)];
		}

		int released = 0;
		foreach (uint streamId in pausedIds)
		{
			await RemoveFromDeviceAsync(streamId, cancellationToken).ConfigureAwait(false);
			if (RemoveLocally(streamId))
			{
				released++;
			}
		}

		return released;
	}

	public async Task ClearStreamsAsync(CancellationToken cancellationToken = default)
	{
		await tuningService.ClearStreamsAsync(cancellationToken).ConfigureAwait(false);

		uint[] removedIds;
		lock (sync)
		{
			removedIds = [.. activeStreams.Keys];
			activeStreams.Clear();
		}

		foreach (uint id in removedIds)
		{
			streamRemoved.OnNext(id);
		}

		PublishSnapshot([], 0);
	}

	public void Dispose()
	{
		isStreamingEnabled.Dispose();
		allocatedCount.Dispose();
		pausedCount.Dispose();
		maxStreams.Dispose();
		streamsChanged.Dispose();
		streamRemoved.Dispose();
	}

	bool TryPlanEnable(
		PropertyRef target,
		uint? preferredStreamId,
		out uint? allocatedId,
		out ActiveStreamEntry? evictionCandidate)
	{
		lock (sync)
		{
			allocatedId = null;
			evictionCandidate = null;

			if (preferredStreamId is uint existingId)
			{
				allocatedId = existingId;
				return true;
			}

			var byTarget = activeStreams.Values
				.FirstOrDefault(entry => entry.Config.Target == target);
			if (byTarget.Config is not null)
			{
				allocatedId = byTarget.Config.StreamId;
				return true;
			}

			uint limit = maxStreams.Value ?? uint.MaxValue;
			for (uint candidate = 0; candidate < limit; candidate++)
			{
				if (!activeStreams.ContainsKey(candidate))
				{
					allocatedId = candidate;
					return true;
				}
			}

			// All slots in [0, max_streams) are occupied; evict the LRU paused stream
			var victim = activeStreams.Values
				.Where(static entry => !entry.Config.Enabled)
				.OrderBy(static entry => entry.LastUsedSeq)
				.FirstOrDefault();

			if (victim.Config is not null)
			{
				evictionCandidate = victim;
				return true;
			}

			return false;
		}
	}

	async Task RemoveFromDeviceAsync(uint streamId, CancellationToken cancellationToken)
	{
		try
		{
			await tuningService
				.RemoveStreamAsync(streamId, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (TuningProtocolException ex) when (ex.StatusCode == TuningStatusCode.NotFound)
		{
			// Device already lacks this stream slot; proceed with local cleanup
		}
	}

	void UpsertLocally(StreamConfig config, string label)
	{
		ImmutableArray<ManagedStreamEntry> snapshot;
		int paused;
		lock (sync)
		{
			activeStreams[config.StreamId] = new ActiveStreamEntry(
				config,
				label,
				++nextUsageSeq);
			snapshot = SnapshotLocked();
			paused = CountPausedLocked();
		}

		PublishSnapshot(snapshot, paused);
	}

	bool RemoveLocally(uint streamId)
	{
		ImmutableArray<ManagedStreamEntry> snapshot;
		int paused;
		lock (sync)
		{
			if (!activeStreams.Remove(streamId))
			{
				return false;
			}

			snapshot = SnapshotLocked();
			paused = CountPausedLocked();
		}

		streamRemoved.OnNext(streamId);
		PublishSnapshot(snapshot, paused);
		return true;
	}

	void PublishSnapshot(ImmutableArray<ManagedStreamEntry> snapshot, int paused)
	{
		allocatedCount.Value = snapshot.Length;
		pausedCount.Value = paused;
		streamsChanged.OnNext(snapshot);
	}

	int CountPausedLocked()
		=> activeStreams.Values.Count(static entry => !entry.Config.Enabled);

	ImmutableArray<ManagedStreamEntry> SnapshotLocked()
		=> [.. activeStreams.Values.Select(static entry => new ManagedStreamEntry(entry.Config, entry.Label))];
}
