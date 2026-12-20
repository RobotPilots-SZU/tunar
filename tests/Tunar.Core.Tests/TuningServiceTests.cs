using System.Collections.Immutable;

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
		_ = Assert.Single(instances);
		Assert.Equal("wave", instances[0].Name);
		Assert.Equal(2, instances[0].Properties.Length);

		var target = new PropertyRef(0, 0);
		await service.SetPropertyAsync(target, 3.5f);
		var (type, value) = await service.GetPropertyAsync(target);
		Assert.Equal(PropertyType.F32, type);
		Assert.Equal(3.5f, value is float f ? f : throw new InvalidOperationException());
	}

	[Fact]
	public async Task StreamTracksPerChannelDrops()
	{
		var fakeClient = new FakeProtocolClient();
		await using var service = new TuningService(fakeClient);
		await service.ConnectAsync("127.0.0.1", 1902);

		var received = new List<StreamSample>();
		var stats = new List<StreamStats>();
		using var subData = service.StreamData.Subscribe(received.Add);
		using var subStats = service.StreamStats.Subscribe(stats.Add);

		fakeClient.EmitStreamSample(
			new StreamSample(2, 0, 100, 1.0f));
		fakeClient.EmitStreamSample(
			new StreamSample(2, 3, 110, 2.0f));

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
			1.0f,
			2.0f));

		Assert.True(history.CanUndo);
		Assert.False(history.CanRedo);

		Assert.True(history.TryPopUndo(out var undone));
		Assert.Equal(1.0f, undone.PreviousValue is float prev ? prev : throw new InvalidOperationException());
		Assert.True(history.CanRedo);

		Assert.True(history.TryPopRedo(out var redone));
		Assert.Equal(2.0f, redone.NextValue is float next ? next : throw new InvalidOperationException());
	}

	[Fact]
	public async Task CsvAndPresetServicesRoundtrip()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), $"tunar-test-{Guid.NewGuid():N}");
		_ = Directory.CreateDirectory(tempDir);
		try
		{
			string csvPath = Path.Combine(tempDir, "samples.csv");
			var csvService = new CsvExportService();
			await csvService.ExportSamplesAsync(
				csvPath,
				[new StreamSample(0, 1, 42, 1.25f)],
				new Dictionary<uint, string> { [0] = "wave.out" });
			string csv = await File.ReadAllTextAsync(csvPath);
			Assert.Contains("timestamp_ms,stream_id,stream_name,seq,type,value", csv);
			Assert.Contains("42,0,wave.out,1,F32,1.25", csv);

			string presetPath = Path.Combine(tempDir, "preset.json");
			var presetService = new PresetService();
			var enumLabels = new Dictionary<byte, string>
			{
				[0] = "Sine",
				[1] = "Square",
				[2] = "Triangle",
			}.ToImmutableDictionary();
			var propMappings = new Dictionary<string, PropertyMapping>
			{
				["type"] = new(Alias: "Wave Mode", EnumLabels: enumLabels),
				["amp"] = new(Alias: "Amplitude", EnumLabels: []),
			}.ToImmutableDictionary();
			var template = new InstanceTemplate(
				TemplateName: "WaveGen",
				InstanceAlias: "Signal Gen",
				Properties: propMappings);
			var aliases = new Dictionary<string, string>
			{
				["wave"] = "Main Wave",
			}.ToImmutableDictionary();
			var bindings = new Dictionary<string, string>
			{
				["wave"] = "WaveGen",
			}.ToImmutableDictionary();

			var enumRule = new EnumMappingRule(
				RuleName: "MotorMode",
				Patterns: ["motor*.mode"],
				EnumLabels: new Dictionary<byte, string>
				{
					[0] = "Idle",
					[1] = "Torque",
				}.ToImmutableDictionary());

			var propertyAliases = new Dictionary<string, string>
			{
				["wave.amp"] = "Gain",
			}.ToImmutableDictionary();

			var preset = new TunarPreset(
				Host: "127.0.0.1",
				Port: 1902,
				Streams: [new PresetStreamEntry(0, "wave", "out", 5, true)],
				Properties: [new PresetPropertyEntry("wave", "amp", PropertyType.F32, "2.5")],
				WaveformWindows: [new WaveformWindowConfig(1, "Waveform 1", [0])],
				Templates: [template],
				InstanceAliases: aliases,
				InstanceTemplateBindings: bindings,
				EnumRules: [enumRule],
				PropertyAliases: propertyAliases);
			await presetService.SaveAsync(presetPath, preset);
			var loaded = await presetService.LoadAsync(presetPath);
			Assert.Equal(preset.Host, loaded.Host);
			Assert.Equal(preset.Port, loaded.Port);
			_ = Assert.Single(loaded.Streams);
			_ = Assert.Single(loaded.Properties);
			var window = Assert.Single(loaded.WaveformWindows);
			Assert.Equal(1, window.Id);
			Assert.Equal<uint>([0u], window.StreamIds);
			var loadedTemplate = Assert.Single(loaded.Templates);
			Assert.Equal("WaveGen", loadedTemplate.TemplateName);
			Assert.Equal("Signal Gen", loadedTemplate.InstanceAlias);
			Assert.Equal("Square", loadedTemplate.Properties["type"].EnumLabels[1]);
			Assert.Equal("Main Wave", loaded.InstanceAliases["wave"]);
			Assert.Equal("WaveGen", loaded.InstanceTemplateBindings["wave"]);
			var loadedRule = Assert.Single(loaded.EnumRules);
			Assert.Equal("MotorMode", loadedRule.RuleName);
			Assert.Equal<string>(["motor*.mode"], loadedRule.Patterns);
			Assert.Equal("Torque", loadedRule.EnumLabels[1]);
			Assert.Equal("Gain", loaded.PropertyAliases["wave.amp"]);

			string templatePath = Path.Combine(tempDir, "wave_template.json");
			await InstanceTemplateService.SaveAsync(templatePath, template);
			var roundtrippedTemplate = await InstanceTemplateService.LoadAsync(templatePath);
			Assert.Equal("WaveGen", roundtrippedTemplate.TemplateName);
			Assert.Equal("Wave Mode", roundtrippedTemplate.Properties["type"].Alias);
			Assert.Equal("Triangle", roundtrippedTemplate.Properties["type"].EnumLabels[2]);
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
			CancellationToken cancellationToken = default)
			=> Task.FromResult(new DeviceCapabilities(1, 1, 16, 2, 256));

		public Task<ImmutableArray<InstanceDescriptor>> DiscoverAllAsync(
			CancellationToken cancellationToken = default)
			=> Task.FromResult<ImmutableArray<InstanceDescriptor>>([
				new InstanceDescriptor(0, "wave", 2, [
					new PropertyDescriptor(0, "freq", PropertyType.F32, false),
					new PropertyDescriptor(1, "out", PropertyType.F32, true),
				]),
			]);

		public Task<(PropertyType Type, PropertyValue Value)> GetPropertyAsync(
			PropertyRef target,
			CancellationToken cancellationToken = default)
			=> Task.FromResult<(PropertyType, PropertyValue)>((PropertyType.F32, freq));

		public Task SetPropertyAsync(
			PropertyRef target,
			PropertyValue value,
			CancellationToken cancellationToken = default)
		{
			freq = value is float f
				? f
				: throw new InvalidOperationException($"Expected F32, got {value.Type}");
			return Task.CompletedTask;
		}

		public Task SetStreamAsync(
			StreamConfig config,
			CancellationToken cancellationToken = default)
			=> Task.CompletedTask;

		public Task RemoveStreamAsync(
			uint streamId,
			CancellationToken cancellationToken = default)
			=> Task.CompletedTask;

		public Task ClearStreamsAsync(CancellationToken cancellationToken = default)
			=> Task.CompletedTask;

		public Task SetStreamingEnabledAsync(
			bool enabled,
			CancellationToken cancellationToken = default)
			=> Task.CompletedTask;

		public Task<StreamTableSnapshot> ListStreamsAsync(
			CancellationToken cancellationToken = default)
			=> Task.FromResult(new StreamTableSnapshot(true, []));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
