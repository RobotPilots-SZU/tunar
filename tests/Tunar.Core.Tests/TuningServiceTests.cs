using R3;
using Tunar.Core.Services;
using Tunar.Models;
using Tunar.Protocol;
using Xunit;

namespace Tunar.Core.Tests;

public sealed class TuningServiceTests
{
	[Fact]
	public async Task HelloDiscoverAndPropertyRoundtripWork()
	{
		var fakeClient = new FakeProtocolClient();
		await using var service = new TuningService(fakeClient);

		await service.ConnectAsync("127.0.0.1", 1902);
		var caps = await service.HelloAsync();
		Assert.Equal(1u, caps.ProtocolVersion);
		Assert.Equal(16u, caps.MaxStreams);

		var instances = await service.DiscoverAllAsync();
		Assert.Single(instances);
		Assert.Equal("wave", instances[0].Name);
		Assert.Equal(2, instances[0].Properties.Count);

		var target = new PropertyRef(0, 0);
		await service.SetPropertyAsync(target, PropertyValue.FromF32(3.5f));
		var (type, value) = await service.GetPropertyAsync(target);
		Assert.Equal(PropertyType.F32, type);
		Assert.Equal(3.5f, value.AsF32());
	}

	[Fact]
	public async Task StreamTracksPerChannelDrops()
	{
		var fakeClient = new FakeProtocolClient();
		await using var service = new TuningService(fakeClient);
		await service.ConnectAsync("127.0.0.1", 1902);

		var received = new List<StreamSample>();
		var stats = new List<StreamStats>();
		using var subData = service.StreamData.Subscribe(sample => received.Add(sample));
		using var subStats = service.StreamStats.Subscribe(item => stats.Add(item));

		fakeClient.EmitStreamSample(
			new StreamSample(2, 0, 100, PropertyValue.FromF32(1.0f)));
		fakeClient.EmitStreamSample(
			new StreamSample(2, 3, 110, PropertyValue.FromF32(2.0f)));

		Assert.Equal(2, received.Count);
		Assert.Equal(2u, stats[^1].DroppedCount);
		Assert.Equal(2u, stats[^1].ReceivedCount);
	}

	[Fact]
	public void PropertyEditHistoryUndoRedoWorks()
	{
		var history = new PropertyEditHistory();
		var target = new PropertyRef(0, 1);
		history.Record(new PropertyEditRecord(
			target,
			PropertyValue.FromF32(1.0f),
			PropertyValue.FromF32(2.0f)));

		Assert.True(history.CanUndo);
		Assert.False(history.CanRedo);

		Assert.True(history.TryPopUndo(out var undone));
		Assert.Equal(1.0f, undone.PreviousValue.AsF32());
		Assert.True(history.CanRedo);

		Assert.True(history.TryPopRedo(out var redone));
		Assert.Equal(2.0f, redone.NextValue.AsF32());
	}

	[Fact]
	public async Task CsvAndPresetServicesRoundtrip()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), $"tunar-test-{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempDir);
		try
		{
			string csvPath = Path.Combine(tempDir, "samples.csv");
			var csvService = new CsvExportService();
			await csvService.ExportSamplesAsync(
				csvPath,
				[new StreamSample(0, 1, 42, PropertyValue.FromF32(1.25f))],
				new Dictionary<uint, string> { [0] = "wave.out" });
			string csv = await File.ReadAllTextAsync(csvPath);
			Assert.Contains("timestamp_ms,stream_id,stream_name,seq,type,value", csv);
			Assert.Contains("42,0,wave.out,1,F32,1.25", csv);

			string presetPath = Path.Combine(tempDir, "preset.json");
			var presetService = new PresetService();
			var preset = new TunarPreset(
				"127.0.0.1",
				1902,
				[new PresetStreamEntry(0, "wave", "out", 5, true)],
				[new PresetPropertyEntry("wave", "amp", PropertyType.F32, "2.5")]);
			await presetService.SaveAsync(presetPath, preset);
			var loaded = await presetService.LoadAsync(presetPath);
			Assert.Equal(preset.Host, loaded.Host);
			Assert.Equal(preset.Port, loaded.Port);
			Assert.Single(loaded.Streams);
			Assert.Single(loaded.Properties);
		}
		finally
		{
			Directory.Delete(tempDir, recursive: true);
		}
	}

	sealed class FakeProtocolClient : ITuningProtocolClient
	{
		float freq = 1.0f;

		public ConnectionState ConnectionState { get; private set; } = ConnectionState.Disconnected;
		public event Action<ConnectionState>? ConnectionStateChanged;
		public event Action<StreamSample>? StreamDataReceived;

		public void EmitStreamSample(StreamSample sample) => StreamDataReceived?.Invoke(sample);

		public Task ConnectAsync(
			string host,
			int port,
			CancellationToken cancellationToken = default)
		{
			ConnectionState = ConnectionState.Connected;
			ConnectionStateChanged?.Invoke(ConnectionState);
			return Task.CompletedTask;
		}

		public Task DisconnectAsync(CancellationToken cancellationToken = default)
		{
			ConnectionState = ConnectionState.Disconnected;
			ConnectionStateChanged?.Invoke(ConnectionState);
			return Task.CompletedTask;
		}

		public Task<DeviceCapabilities> HelloAsync(
			uint clientProtocolVersion = 1,
			CancellationToken cancellationToken = default) =>
			Task.FromResult(new DeviceCapabilities(1, 1, 16, 2, 256));

		public Task<IReadOnlyList<InstanceDescriptor>> DiscoverAllAsync(
			CancellationToken cancellationToken = default) =>
			Task.FromResult<IReadOnlyList<InstanceDescriptor>>([
				new InstanceDescriptor(0, "wave", 2, [
					new PropertyDescriptor(0, "freq", PropertyType.F32, false),
					new PropertyDescriptor(1, "out", PropertyType.F32, true),
				]),
			]);

		public Task<(PropertyType Type, PropertyValue Value)> GetPropertyAsync(
			PropertyRef target,
			CancellationToken cancellationToken = default) =>
			Task.FromResult((PropertyType.F32, PropertyValue.FromF32(freq)));

		public Task SetPropertyAsync(
			PropertyRef target,
			PropertyValue value,
			CancellationToken cancellationToken = default)
		{
			freq = value.AsF32();
			return Task.CompletedTask;
		}

		public Task SetStreamAsync(
			StreamConfig config,
			CancellationToken cancellationToken = default) =>
			Task.CompletedTask;

		public Task RemoveStreamAsync(
			uint streamId,
			CancellationToken cancellationToken = default) =>
			Task.CompletedTask;

		public Task ClearStreamsAsync(CancellationToken cancellationToken = default) =>
			Task.CompletedTask;

		public Task SetStreamingEnabledAsync(
			bool enabled,
			CancellationToken cancellationToken = default) =>
			Task.CompletedTask;

		public Task<StreamTableSnapshot> ListStreamsAsync(
			CancellationToken cancellationToken = default) =>
			Task.FromResult(new StreamTableSnapshot(true, []));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
