using System.Collections.Concurrent;
using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.Protocol;

namespace Tunar.Core.Services;

/// <summary>
/// Domain tuning service exposing R3 reactive streams over ITuningProtocolClient
/// </summary>
public sealed class TuningService : ITuningService
{
	readonly ITuningProtocolClient client;
	readonly ReactiveProperty<ConnectionState> connectionState;
	readonly Subject<StreamSample> streamData = new();
	readonly Subject<StreamStats> streamStats = new();
	readonly ConcurrentDictionary<uint, StreamTracker> trackers = new();

	public TuningService(ITuningProtocolClient client)
	{
		this.client = client;
		connectionState = new ReactiveProperty<ConnectionState>(client.ConnectionState);
		client.ConnectionStateChanged += OnConnectionStateChanged;
		client.StreamDataReceived += OnStreamDataReceived;
	}

	public ReadOnlyReactiveProperty<ConnectionState> ConnectionState => connectionState;
	public Observable<StreamSample> StreamData => streamData;
	public Observable<StreamStats> StreamStats => streamStats;

	public async Task ConnectAsync(
		string host,
		int port,
		CancellationToken cancellationToken = default)
	{
		trackers.Clear();
		await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
	}

	public Task DisconnectAsync(CancellationToken cancellationToken = default)
		=> client.DisconnectAsync(cancellationToken);

	public Task<DeviceCapabilities> HelloAsync(
		uint clientProtocolVersion = 1,
		CancellationToken cancellationToken = default)
		=> client.HelloAsync(clientProtocolVersion, cancellationToken);

	public Task<ImmutableArray<InstanceDescriptor>> DiscoverAllAsync(
		CancellationToken cancellationToken = default)
		=> client.DiscoverAllAsync(cancellationToken);

	public Task<(PropertyType Type, PropertyValue Value)> GetPropertyAsync(
		PropertyRef target,
		CancellationToken cancellationToken = default)
		=> client.GetPropertyAsync(target, cancellationToken);

	public Task SetPropertyAsync(
		PropertyRef target,
		PropertyValue value,
		CancellationToken cancellationToken = default)
		=> client.SetPropertyAsync(target, value, cancellationToken);

	public async Task SetStreamAsync(
		StreamConfig config,
		CancellationToken cancellationToken = default)
	{
		await client.SetStreamAsync(config, cancellationToken).ConfigureAwait(false);
		trackers[config.StreamId] = new StreamTracker();
	}

	public async Task RemoveStreamAsync(
		uint streamId,
		CancellationToken cancellationToken = default)
	{
		await client.RemoveStreamAsync(streamId, cancellationToken).ConfigureAwait(false);
		_ = trackers.TryRemove(streamId, out _);
	}

	public async Task ClearStreamsAsync(CancellationToken cancellationToken = default)
	{
		await client.ClearStreamsAsync(cancellationToken).ConfigureAwait(false);
		trackers.Clear();
	}

	public Task SetStreamingEnabledAsync(
		bool enabled,
		CancellationToken cancellationToken = default)
		=> client.SetStreamingEnabledAsync(enabled, cancellationToken);

	public Task<StreamTableSnapshot> ListStreamsAsync(
		CancellationToken cancellationToken = default)
		=> client.ListStreamsAsync(cancellationToken);

	public async ValueTask DisposeAsync()
	{
		client.ConnectionStateChanged -= OnConnectionStateChanged;
		client.StreamDataReceived -= OnStreamDataReceived;
		await client.DisposeAsync().ConfigureAwait(false);
		streamData.Dispose();
		streamStats.Dispose();
		connectionState.Dispose();
	}

	void OnConnectionStateChanged(ConnectionState state) => connectionState.Value = state;

	void OnStreamDataReceived(StreamSample sample)
	{
		streamData.OnNext(sample);
		var tracker = trackers.GetOrAdd(sample.StreamId, static _ => new StreamTracker());
		streamStats.OnNext(tracker.Record(sample.StreamId, sample.Seq, sample.TimestampMs));
	}

	sealed class StreamTracker
	{
		bool hasLast;
		uint lastSeq;
		uint lastTimestampMs;
		uint receivedCount;
		uint droppedCount;
		double estimatedHz;

		public StreamStats Record(uint streamId, uint seq, uint timestampMs)
		{
			receivedCount++;
			if (hasLast)
			{
				uint seqDelta = unchecked(seq - lastSeq);
				if (seqDelta > 1)
				{
					droppedCount += seqDelta - 1;
				}

				uint dtMs = unchecked(timestampMs - lastTimestampMs);
				if (dtMs > 0)
				{
					double instantHz = 1000.0 / dtMs;
					estimatedHz = estimatedHz == 0
						? instantHz
						: estimatedHz * 0.8 + instantHz * 0.2;
				}
			}

			hasLast = true;
			lastSeq = seq;
			lastTimestampMs = timestampMs;
			return new StreamStats(streamId, receivedCount, droppedCount, estimatedHz);
		}
	}
}
