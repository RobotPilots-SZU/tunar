using System.Collections.Immutable;

using R3;

using Tunar.Core.Services;
using Tunar.Models;

using Xunit;

namespace Tunar.Core.Tests;

public sealed class StreamServiceTests
{
	[Fact]
	public async Task EnableAllocatesFromZeroEvictsLruPausedAndThrowsWhenAllActive()
	{
		await using var tuning = new FakeTuningService();
		using var streams = new StreamService(tuning);
		streams.SetMaxStreams(2);

		var removed = new List<uint>();
		using var sub = streams.StreamRemoved.Subscribe(removed.Add);

		var r0 = await streams.EnableStreamAsync(new PropertyRef(0, 0), "wave.a", 10);
		Assert.Equal(0u, r0.Config.StreamId);
		Assert.Null(r0.Evicted);

		var r1 = await streams.EnableStreamAsync(new PropertyRef(0, 1), "wave.b", 10);
		Assert.Equal(1u, r1.Config.StreamId);
		Assert.Null(r1.Evicted);
		Assert.Equal(2, streams.AllocatedCount.CurrentValue);
		Assert.Equal(0, streams.PausedCount.CurrentValue);

		// All slots actively enabled: enabling a third stream throws StreamCapacityException
		var ex = await Assert.ThrowsAsync<StreamCapacityException>(() =>
			streams.EnableStreamAsync(new PropertyRef(0, 2), "wave.c", 10));
		Assert.Equal(2u, ex.MaxStreams);

		// Pause stream 0 (older) then stream 1 (newer); stream 0 must be evicted first
		_ = await streams.PauseStreamAsync(0);
		_ = await streams.PauseStreamAsync(1);
		Assert.Equal(2, streams.PausedCount.CurrentValue);

		var r2 = await streams.EnableStreamAsync(new PropertyRef(0, 2), "wave.c", 20);
		Assert.Equal(0u, r2.Config.StreamId);
		var evicted = Assert.IsType<StreamEviction>(r2.Evicted);
		Assert.Equal(0u, evicted.StreamId);
		Assert.Equal("wave.a", evicted.Label);
		Assert.Equal<uint>([0u], tuning.RemoveStreamCalls);
		Assert.Equal<uint>([0u], removed);
		Assert.Equal(2, streams.AllocatedCount.CurrentValue);
		Assert.Equal(1, streams.PausedCount.CurrentValue);
	}

	[Fact]
	public async Task ReleasePausedClearAndNotFoundToleranceSyncState()
	{
		await using var tuning = new FakeTuningService();
		using var streams = new StreamService(tuning);
		streams.SetMaxStreams(4);

		var removed = new List<uint>();
		using var sub = streams.StreamRemoved.Subscribe(removed.Add);

		_ = await streams.EnableStreamAsync(new PropertyRef(0, 0), "wave.a", 10);
		_ = await streams.EnableStreamAsync(new PropertyRef(0, 1), "wave.b", 10);
		_ = await streams.EnableStreamAsync(new PropertyRef(0, 2), "wave.c", 10);

		_ = await streams.PauseStreamAsync(0);
		_ = tuning.NotFoundStreamIds.Add(0);
		int releasedPaused = await streams.ReleasePausedStreamsAsync();
		Assert.Equal(1, releasedPaused);
		Assert.Equal(2, streams.AllocatedCount.CurrentValue);
		Assert.Equal(0, streams.PausedCount.CurrentValue);
		Assert.Equal<uint>([0u], removed);

		bool released = await streams.ReleaseStreamAsync(1);
		Assert.True(released);
		Assert.Equal(1, streams.AllocatedCount.CurrentValue);

		await streams.ClearStreamsAsync();
		Assert.Equal(1, tuning.ClearStreamsCalls);
		Assert.Equal(0, streams.AllocatedCount.CurrentValue);
		Assert.Equal<uint>([0u, 1u, 2u], removed);
	}

	[Fact]
	public async Task SetStreamingEnabledUpdatesReactiveState()
	{
		await using var tuning = new FakeTuningService();
		using var streams = new StreamService(tuning);

		Assert.False(streams.IsStreamingEnabled.CurrentValue);
		await streams.SetStreamingEnabledAsync(true);
		Assert.True(streams.IsStreamingEnabled.CurrentValue);
		await streams.SetStreamingEnabledAsync(false);
		Assert.False(streams.IsStreamingEnabled.CurrentValue);
	}

	sealed class FakeTuningService : ITuningService
	{
		readonly ReactiveProperty<ConnectionState> connectionState =
			new(Models.ConnectionState.Connected);
		readonly Subject<StreamSample> streamData = new();
		readonly Subject<StreamStats> streamStats = new();

		public List<StreamConfig> SetStreamCalls { get; } = [];
		public List<uint> RemoveStreamCalls { get; } = [];
		public HashSet<uint> NotFoundStreamIds { get; } = [];
		public int ClearStreamsCalls { get; private set; }

		public ReadOnlyReactiveProperty<ConnectionState> ConnectionState => connectionState;
		public Observable<StreamSample> StreamData => streamData;
		public Observable<StreamStats> StreamStats => streamStats;

		public Task ConnectAsync(string host, int port, CancellationToken ct = default)
			=> Task.CompletedTask;

		public Task DisconnectAsync(CancellationToken ct = default)
			=> Task.CompletedTask;

		public Task<DeviceCapabilities> HelloAsync(
			uint clientProtocolVersion = 1,
			CancellationToken ct = default)
			=> Task.FromResult(new DeviceCapabilities(1, 1, 16, 2, 256));

		public Task<ImmutableArray<InstanceDescriptor>> DiscoverAllAsync(
			CancellationToken ct = default)
			=> Task.FromResult<ImmutableArray<InstanceDescriptor>>([]);

		public Task<(PropertyType Type, PropertyValue Value)> GetPropertyAsync(
			PropertyRef target,
			CancellationToken ct = default)
			=> Task.FromResult<(PropertyType, PropertyValue)>((PropertyType.F32, 0f));

		public Task SetPropertyAsync(
			PropertyRef target,
			PropertyValue value,
			CancellationToken ct = default)
			=> Task.CompletedTask;

		public Task SetStreamAsync(StreamConfig config, CancellationToken ct = default)
		{
			SetStreamCalls.Add(config);
			return Task.CompletedTask;
		}

		public Task RemoveStreamAsync(uint streamId, CancellationToken ct = default)
		{
			RemoveStreamCalls.Add(streamId);
			return NotFoundStreamIds.Contains(streamId)
				? Task.FromException(
					new TuningProtocolException(TuningStatusCode.NotFound, "Not found"))
				: Task.CompletedTask;
		}

		public Task ClearStreamsAsync(CancellationToken ct = default)
		{
			ClearStreamsCalls++;
			return Task.CompletedTask;
		}

		public Task SetStreamingEnabledAsync(bool enabled, CancellationToken ct = default)
			=> Task.CompletedTask;

		public Task<StreamTableSnapshot> ListStreamsAsync(CancellationToken ct = default)
			=> Task.FromResult(new StreamTableSnapshot(true, []));

		public ValueTask DisposeAsync()
		{
			streamData.Dispose();
			streamStats.Dispose();
			connectionState.Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
