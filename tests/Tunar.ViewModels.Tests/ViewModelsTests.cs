using System.Collections.Immutable;

using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

using Xunit;

namespace Tunar.ViewModels.Tests;

public sealed class ViewModelsTests
{
	[Fact]
	public async Task ConnectionViewModelConnectsHandshakesAndClearsCapabilitiesOnDisconnect()
	{
		var service = new FakeTuningService();
		using var vm = new ConnectionViewModel(service);

		Assert.Equal(ConnectionState.Disconnected, vm.State.Value);
		Assert.Null(vm.Capabilities.Value);
		Assert.True(vm.ConnectCommand.CanExecute());
		Assert.False(vm.DisconnectCommand.CanExecute());

		vm.ConnectCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.Capabilities.Value is not null);

		Assert.Equal(ConnectionState.Connected, vm.State.Value);
		Assert.Equal(16u, vm.Capabilities.Value!.MaxStreams);
		await WaitUntilAsync(() => !vm.ConnectCommand.CanExecute());
		await WaitUntilAsync(vm.DisconnectCommand.CanExecute);

		vm.DisconnectCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.State.Value == ConnectionState.Disconnected);

		Assert.Null(vm.Capabilities.Value);
		await WaitUntilAsync(vm.ConnectCommand.CanExecute);
	}

	[Fact]
	public async Task ConnectionViewModelValidatesHostAndPortWithResxStrings()
	{
		var service = new FakeTuningService();
		using var vm = new ConnectionViewModel(service);

		vm.Host.Value = "   ";
		vm.ConnectCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.ErrorMessage.Value is not null);
		Assert.Equal(Strings.ConnectionHostEmpty, vm.ErrorMessage.Value);

		vm.Host.Value = "127.0.0.1";
		vm.Port.Value = 70000;
		vm.ConnectCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.ErrorMessage.Value == Strings.ConnectionPortOutOfRange);
	}

	[Fact]
	public async Task MainViewModelDispatchesPropertyAndWaveformWindowsWithStreamRouting()
	{
		var service = new FakeTuningService();
		var presets = new FakePresetService();
		var csv = new FakeCsvExportService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var connection = new ConnectionViewModel(service);
		using var vm = new MainViewModel(
			service,
			streamService,
			presets,
			mappingStore,
			windowRegistry,
			streamSession,
			signals,
			connection,
			() => new PropertyWindowViewModel(
				service,
				streamService,
				mappingStore,
				windowRegistry,
				streamSession,
				signals),
			() => new WaveformWindowViewModel(
				service,
				streamService,
				csv,
				windowRegistry,
				streamSession,
				mappingStore,
				signals));

		// Multiple subscribers to WaveformWindowRequested must share the single window instance
		var receivedA = new List<IWaveformWindowViewModel>();
		var receivedB = new List<IWaveformWindowViewModel>();
		using var subA = vm.WaveformWindowRequested.Subscribe(receivedA.Add);
		using var subB = vm.WaveformWindowRequested.Subscribe(receivedB.Add);

		vm.CreateWaveformWindowCommand.Execute(Unit.Default);
		vm.CreateWaveformWindowCommand.Execute(Unit.Default);
		Assert.Equal(2, vm.WaveformWindows.Value.Length);
		Assert.Empty(receivedA);

		vm.OpenWaveformWindowCommand.Execute(vm.WaveformWindows.Value[0].Id);
		vm.OpenWaveformWindowCommand.Execute(vm.WaveformWindows.Value[1].Id);

		Assert.Equal(2, receivedA.Count);
		Assert.Equal(2, receivedB.Count);
		Assert.Same(receivedA[0], receivedB[0]);
		Assert.NotEqual(receivedA[0].WindowId, receivedA[1].WindowId);

		// Renaming via BindableReactiveProperty debounces and updates config, live window Title, and preserves item VM
		var firstItem = vm.WaveformWindows.Value[0];
		firstItem.Title.Value = "Motor";
		firstItem.Title.Value = "Motor Scope";
		await WaitUntilAsync(() => windowRegistry.WaveformWindows.CurrentValue[0].Title == "Motor Scope");
		Assert.Same(firstItem, vm.WaveformWindows.Value[0]);
		Assert.Equal("Motor Scope", receivedA[0].Title.Value);

		// Open PropertyWindow
		IPropertyWindowViewModel? propertyVm = null;
		using var subProp = vm.PropertyWindowRequested.Subscribe(p => propertyVm = p);
		vm.OpenPropertyWindowCommand.Execute(Unit.Default);
		Assert.NotNull(propertyVm);

		// Discover populates Instances and IsStreamingEnabled on MainViewModel
		propertyVm.DiscoverCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => propertyVm.Instances.Value.Length == 1);

		Assert.True(vm.IsStreamingEnabled.Value);
		var freqItem = propertyVm.Instances.Value[0].Properties[0];
		var outItem = propertyVm.Instances.Value[0].Properties[1];
		Assert.False(freqItem.IsReadOnly);
		Assert.True(outItem.IsReadOnly);
		Assert.True(freqItem.WriteCommand.CanExecute());
		Assert.False(outItem.WriteCommand.CanExecute());

		// Read -> Write
		freqItem.ReadCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => freqItem.CurrentValueText.Value == "1");

		freqItem.EditValueText.Value = "4.5";
		freqItem.WriteCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => freqItem.CurrentValueText.Value == "4.5");

		// Assign outItem stream specifically to the second waveform window by title (alias)
		string targetWindowTitle = receivedA[1].Title.Value;
		outItem.IsSubscribed.Value = true;
		outItem.PeriodMs.Value = 20;
		outItem.AssignedWaveformWindowTitle.Value = targetWindowTitle;
		outItem.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => receivedA[1].Series.Value.Length == 1);

		Assert.Empty(receivedA[0].Series.Value);
		Assert.Equal(1, vm.WaveformWindows.Value[1].StreamCount.Value);
		Assert.Equal(
			receivedA[1].Series.Value[0].StreamId,
			windowRegistry.WaveformWindows.CurrentValue[1].StreamIds[0]);

		// Removing series from waveform window removes device stream and clears property assignment
		uint removedStreamId = receivedA[1].Series.Value[0].StreamId;
		receivedA[1].Series.Value[0].RemoveCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => receivedA[1].Series.Value.IsEmpty);
		Assert.Contains(removedStreamId, service.RemoveStreamCalls);
		Assert.Equal(0, vm.AllocatedStreamCount.Value);
		Assert.Equal(0, vm.WaveformWindows.Value[1].StreamCount.Value);
		Assert.Empty(windowRegistry.WaveformWindows.CurrentValue[1].StreamIds);
		Assert.False(outItem.IsSubscribed.Value);
		Assert.False(outItem.HasActiveStream.Value);
		Assert.Equal(string.Empty, outItem.AssignedWaveformWindowTitle.Value);
	}

	[Fact]
	public async Task WaveformWindowItemViewModelDebouncesRenamesIgnoresBlankAndSyncsExternalChanges()
	{
		using var windowRegistry = new WaveformWindowRegistry();
		windowRegistry.CreateWaveformWindow();
		var config = windowRegistry.WaveformWindows.CurrentValue[0];
		int renameEmissions = 0;
		using var sub = windowRegistry.WaveformWindowsChanged.Subscribe(_ => renameEmissions++);
		using var item = new WaveformWindowItemViewModel(config, windowRegistry);

		// Burst edits coalesce into a single debounced registry rename
		item.Title.Value = "A";
		item.Title.Value = "AB";
		item.Title.Value = "  Scope  ";
		await WaitUntilAsync(() => windowRegistry.WaveformWindows.CurrentValue[0].Title == "Scope");
		Assert.Equal(1, renameEmissions);

		// Blank/whitespace edits are ignored without reverting registry state
		item.Title.Value = "   ";
		await Task.Delay(400);
		Assert.Equal("Scope", windowRegistry.WaveformWindows.CurrentValue[0].Title);
		Assert.Equal(1, renameEmissions);

		// External rename syncs back into the item ViewModel without emitting another rename
		windowRegistry.RenameWaveformWindow(config.Id, "Remote Scope");
		item.Sync(windowRegistry.WaveformWindows.CurrentValue[0]);
		Assert.Equal("Remote Scope", item.Title.Value);
		await Task.Delay(400);
		Assert.Equal(2, renameEmissions);
	}

	[Fact]
	public async Task MainViewModelToggleStreamingUpdatesState()
	{
		var service = new FakeTuningService();
		var presets = new FakePresetService();
		var csv = new FakeCsvExportService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var connection = new ConnectionViewModel(service);
		using var vm = new MainViewModel(
			service,
			streamService,
			presets,
			mappingStore,
			windowRegistry,
			streamSession,
			signals,
			connection,
			() => new PropertyWindowViewModel(
				service,
				streamService,
				mappingStore,
				windowRegistry,
				streamSession,
				signals),
			() => new WaveformWindowViewModel(
				service,
				streamService,
				csv,
				windowRegistry,
				streamSession,
				mappingStore,
				signals));

		IPropertyWindowViewModel? propertyVm = null;
		using var subProp = vm.PropertyWindowRequested.Subscribe(p => propertyVm = p);
		vm.OpenPropertyWindowCommand.Execute(Unit.Default);
		Assert.NotNull(propertyVm);

		propertyVm.DiscoverCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => propertyVm.Instances.Value.Length == 1);
		Assert.True(vm.IsStreamingEnabled.Value);

		vm.ToggleStreamingCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => !vm.IsStreamingEnabled.Value);
		Assert.Equal(Strings.StreamingPaused, vm.StatusMessage.Value);

		vm.ToggleStreamingCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.IsStreamingEnabled.Value);
		Assert.Equal(Strings.StreamingEnabled, vm.StatusMessage.Value);
	}

	[Fact]
	public async Task WaveformWindowFiltersSamplesTracksPauseRecordClearAndExportsCsv()
	{
		var service = new FakeTuningService();
		var csv = new FakeCsvExportService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		var config = new StreamConfig(1, new PropertyRef(0, 1), 10, true);
		using var vm = new WaveformWindowViewModel(
				service,
				streamService,
				csv,
				windowRegistry,
				streamSession,
				mappingStore,
				signals)
			.Initialize(new WaveformWindowConfig(1, "Test", [1]), [(config, "wave.out")]);

		var emitted = new List<StreamSample>();
		int clearCount = 0;
		using var subSamples = vm.Samples.Subscribe(emitted.Add);
		using var subClear = vm.Cleared.Subscribe(_ => clearCount++);

		// Unrelated stream is filtered out
		service.EmitSample(new StreamSample(99, 0, 10, 9.0f));
		service.EmitSample(new StreamSample(1, 0, 20, 1.5f));
		_ = Assert.Single(emitted);
		Assert.Equal(0, vm.RecordedSampleCount.Value);

		// Pause blocks Samples emission, but recording still captures samples
		vm.TogglePauseCommand.Execute(Unit.Default);
		vm.ToggleRecordCommand.Execute(Unit.Default);
		Assert.True(vm.IsPaused.Value);
		Assert.True(vm.IsRecording.Value);

		service.EmitSample(new StreamSample(1, 1, 30, 2.5f));
		_ = Assert.Single(emitted);
		Assert.Equal(1, vm.RecordedSampleCount.Value);

		vm.ExportCsvCommand.Execute("out.csv");
		await WaitUntilAsync(() => csv.LastExportedSamples.Length == 1);
		Assert.Equal("out.csv", csv.LastFilePath);

		// Clear resets recorded count and notifies Cleared
		vm.ClearCommand.Execute(Unit.Default);
		Assert.Equal(0, vm.RecordedSampleCount.Value);
		Assert.Equal(1, clearCount);

		// Stats stream flows into the series VM
		service.EmitStats(new StreamStats(1, 5, 2, 100.0));
		Assert.Equal(5u, vm.Series.Value[0].Stats.Value.ReceivedCount);
		Assert.Equal(2u, vm.Series.Value[0].Stats.Value.DroppedCount);
	}

	[Fact]
	public void WaveformWindowTrackModeDefaultsTrueAndSupportsToggleAndIdempotentSet()
	{
		var service = new FakeTuningService();
		var csv = new FakeCsvExportService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var vm = new WaveformWindowViewModel(
				service,
				streamService,
				csv,
				windowRegistry,
				streamSession,
				mappingStore,
				signals)
			.Initialize(new WaveformWindowConfig(1, "TrackTest", []));

		Assert.True(vm.IsTrackMode.Value);

		vm.ToggleTrackModeCommand.Execute(Unit.Default);
		Assert.False(vm.IsTrackMode.Value);

		vm.SetTrackModeCommand.Execute(false);
		Assert.False(vm.IsTrackMode.Value);

		vm.SetTrackModeCommand.Execute(true);
		Assert.True(vm.IsTrackMode.Value);

		vm.SetTrackModeCommand.Execute(true);
		Assert.True(vm.IsTrackMode.Value);

		vm.ToggleTrackModeCommand.Execute(Unit.Default);
		Assert.False(vm.IsTrackMode.Value);
	}

	[Fact]
	public void WaveformGapPolicyBreaksOnMissingDataSequenceJumpTimeGapAndRollback()
	{
		var emptyCursor = new WaveformSampleCursor(false, 0, 0);
		Assert.True(WaveformGapPolicy.ShouldStartNewSegment(emptyCursor, 0, 100, 20));

		var cursor = new WaveformSampleCursor(true, 10, 1000);
		// Continuous sample within period threshold
		Assert.False(WaveformGapPolicy.ShouldStartNewSegment(cursor, 11, 1020, 20));

		// Boundary: max(20 * 2.5, 20 + 50) = 70ms is still continuous
		Assert.False(WaveformGapPolicy.ShouldStartNewSegment(cursor, 11, 1070, 20));

		// Time gap exceeding threshold breaks segment
		Assert.True(WaveformGapPolicy.ShouldStartNewSegment(cursor, 11, 1071, 20));

		// Sequence drop breaks segment even if dt is normal
		Assert.True(WaveformGapPolicy.ShouldStartNewSegment(cursor, 12, 1020, 20));

		// Duplicate sequence breaks segment
		Assert.True(WaveformGapPolicy.ShouldStartNewSegment(cursor, 10, 1020, 20));

		// Timestamp rollback breaks segment
		Assert.True(WaveformGapPolicy.ShouldStartNewSegment(cursor, 11, 999, 20));

		// Period 0 disables time gap check while retaining seq and rollback checks
		Assert.False(WaveformGapPolicy.ShouldStartNewSegment(cursor, 11, 5000, 0));
		Assert.True(WaveformGapPolicy.ShouldStartNewSegment(cursor, 12, 1020, 0));
		Assert.True(WaveformGapPolicy.ShouldStartNewSegment(cursor, 11, 500, 0));
	}

	[Fact]
	public void PropertyValueParserHandlesInvalidInputsAndEnum8Mappings()
	{
		Assert.False(PropertyValueParser.TryParse(PropertyType.F32, "", out _, out string? err));
		Assert.Equal(Strings.ValueEmpty, err);

		Assert.False(
			PropertyValueParser.TryParse(PropertyType.Enum8, "999", out _, out err));
		Assert.Equal(Strings.ValueInvalidEnum8, err);

		Assert.True(
			PropertyValueParser.TryParse(PropertyType.Bool, "true", out var boolVal, out err));
		Assert.Null(err);
		Assert.True(boolVal is bool b && b);

		var labels = new Dictionary<byte, string>
		{
			[0] = "Sine",
			[1] = "Square",
		}.ToImmutableDictionary();

		Assert.True(
			PropertyValueParser.TryParse(
				PropertyType.Enum8,
				"square",
				out var enumVal,
				out err,
				labels));
		Assert.Null(err);
		Assert.True(enumVal is byte ev && ev == 1);
		Assert.Equal("Square", PropertyValueParser.Format(new PropertyValue((byte)1), labels));
		Assert.Equal("5", PropertyValueParser.Format(new PropertyValue((byte)5), labels));

		Assert.True(
			PropertyValueParser.TryParse(
				PropertyType.Enum8,
				"2",
				out var numericVal,
				out err,
				labels));
		Assert.Null(err);
		Assert.True(numericVal is byte nv && nv == 2);
	}

	[Fact]
	public async Task WorkspaceTemplateAndAliasDrivePropertyAndInstanceDisplayState()
	{
		var service = new FakeTuningService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var propertyVm = new PropertyWindowViewModel(
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);

		// WaveformWindowTitles tracks created windows
		windowRegistry.CreateWaveformWindow();
		_ = Assert.Single(propertyVm.AvailableWaveformWindowTitles.Value);

		propertyVm.DiscoverCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => propertyVm.Instances.Value.Length == 1);

		var instanceVm = propertyVm.Instances.Value[0];
		var freqItem = instanceVm.Properties[0];
		var modeItem = new PropertyItemViewModel(
			0,
			"wave",
			new PropertyDescriptor(2, "type", PropertyType.Enum8, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);
		using var modeDispose = modeItem;

		modeItem.ApplyExternalValue(new PropertyValue((byte)1));
		Assert.Equal("1", modeItem.CurrentValueText.Value);
		Assert.Equal(PropertyType.Enum8, modeItem.Type);
		Assert.Empty(modeItem.EnumOptions.Value);

		var template = new InstanceTemplate(
			TemplateName: "WaveGen",
			InstanceAlias: "Signal Gen",
			Properties: new Dictionary<string, PropertyMapping>
			{
				["freq"] = new(Alias: "Frequency", EnumLabels: []),
				["type"] = new(
					Alias: "Mode",
					EnumLabels: new Dictionary<byte, string>
					{
						[0] = "Sine",
						[1] = "Square",
					}.ToImmutableDictionary()),
			}.ToImmutableDictionary());

		mappingStore.ApplyTemplateToInstance("wave", template);

		Assert.Equal("Signal Gen", instanceVm.DisplayName.Value);
		Assert.Equal("Frequency", freqItem.DisplayName.Value);
		Assert.Equal("Mode", modeItem.DisplayName.Value);
		Assert.Equal<string>(["Sine", "Square"], modeItem.EnumOptions.Value);
		Assert.Equal("Square", modeItem.CurrentValueText.Value);

		// Explicit instance alias overrides template InstanceAlias
		mappingStore.SetInstanceAlias("wave", "Primary Wave");
		Assert.Equal("Primary Wave", instanceVm.DisplayName.Value);

		// Clearing explicit alias falls back to template InstanceAlias
		mappingStore.SetInstanceAlias("wave", null);
		Assert.Equal("Signal Gen", instanceVm.DisplayName.Value);

		// Inline AliasText debounces and overrides template property alias
		freqItem.AliasText.Value = "Output Hz";
		await WaitUntilAsync(
			() => mappingStore.PropertyAliasesSnapshot.TryGetValue("wave.freq", out string? a)
				&& a == "Output Hz");
		Assert.Equal("Output Hz", freqItem.DisplayName.Value);

		// Clearing AliasText removes override and falls back to template alias
		freqItem.AliasText.Value = string.Empty;
		await WaitUntilAsync(
			() => !mappingStore.PropertyAliasesSnapshot.ContainsKey("wave.freq"));
		Assert.Equal("Frequency", freqItem.DisplayName.Value);
	}

	[Fact]
	public async Task InstanceSettingViewModelValidatesAndSavesTemplateToWorkspace()
	{
		var service = new FakeTuningService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var propertyVm = new PropertyWindowViewModel(
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);

		propertyVm.DiscoverCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => propertyVm.Instances.Value.Length == 1);

		var instance = propertyVm.Instances.Value[0];
		using var modeItem = new PropertyItemViewModel(
			0,
			"wave",
			new PropertyDescriptor(2, "type", PropertyType.Enum8, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);
		var editorInstance = new InstanceViewModel(
			instance.InstanceId,
			instance.Name,
			instance.DisplayName,
			[.. instance.Properties, modeItem]);

		using var editor = new InstanceSettingViewModel(editorInstance, mappingStore);
		int savedCount = 0;
		using var subSaved = editor.Saved.Subscribe(_ => savedCount++);

		editor.TemplateName.Value = "WaveGen";
		editor.InstanceAlias.Value = "Edited Gen";
		editor.Properties[0].DisplayAlias.Value = "Frequency";
		editor.Properties[2].DisplayAlias.Value = "Mode";
		editor.Properties[2].EnumLabelsText.Value = "bad_entry";

		editor.SaveCommand.Execute(Unit.Default);
		Assert.NotNull(editor.ErrorMessage.Value);
		Assert.Equal(0, savedCount);

		editor.Properties[2].EnumLabelsText.Value = "0=Sine\n1=Square\n2=Triangle";
		editor.SaveCommand.Execute(Unit.Default);

		Assert.Null(editor.ErrorMessage.Value);
		Assert.Equal(1, savedCount);
		var savedTemplate = mappingStore.GetTemplateForInstance("wave");
		Assert.NotNull(savedTemplate);
		Assert.Equal("WaveGen", savedTemplate.TemplateName);
		Assert.Equal("Edited Gen", savedTemplate.InstanceAlias);
		Assert.Equal("Frequency", savedTemplate.Properties["freq"].Alias);
		Assert.Equal("Triangle", savedTemplate.Properties["type"].EnumLabels[2]);
	}

	[Fact]
	// 测试 单一事实 与 多个双向绑定 ViewModel 的同步逻辑
	public void InstanceSettingViewModelSyncsWithStoreWhenIdleAndPreservesLocalEdits()
	{
		var service = new FakeTuningService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var freqItem = new PropertyItemViewModel(
			0,
			"wave",
			new PropertyDescriptor(0, "freq", PropertyType.F32, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);
		using var modeItem = new PropertyItemViewModel(
			0,
			"wave",
			new PropertyDescriptor(1, "type", PropertyType.Enum8, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);
		var instance = new InstanceViewModel(
			0,
			"wave",
			freqItem.DisplayName,
			[freqItem, modeItem]);
		using var editor = new InstanceSettingViewModel(instance, mappingStore);

		// External alias change syncs while idle
		mappingStore.SetPropertyAlias("wave", "freq", "Output Hz");
		Assert.Equal("Output Hz", editor.Properties[0].DisplayAlias.Value);

		// External template change syncs while idle
		var template = new InstanceTemplate(
			TemplateName: "WaveGen",
			InstanceAlias: "Signal Gen",
			Properties: new Dictionary<string, PropertyMapping>
			{
				["type"] = new(
					Alias: "Mode",
					EnumLabels: new Dictionary<byte, string>
					{
						[0] = "Sine",
						[1] = "Square",
					}.ToImmutableDictionary()),
			}.ToImmutableDictionary());
		mappingStore.ApplyTemplateToInstance("wave", template);
		Assert.Equal("WaveGen", editor.TemplateName.Value);
		Assert.Equal("Signal Gen", editor.InstanceAlias.Value);
		Assert.Equal("Mode", editor.Properties[1].DisplayAlias.Value);
		Assert.Equal($"0=Sine{Environment.NewLine}1=Square", editor.Properties[1].EnumLabelsText.Value);

		// Active local edits are preserved against external store updates
		editor.Properties[0].DisplayAlias.Value = "Draft Freq";
		mappingStore.SetPropertyAlias("wave", "freq", "External Hz");
		Assert.Equal("Draft Freq", editor.Properties[0].DisplayAlias.Value);

		// Saving resets editing state and resumes syncing from store
		editor.SaveCommand.Execute(Unit.Default);
		mappingStore.SetPropertyAlias("wave", "freq", "Synced Hz");
		Assert.Equal("Synced Hz", editor.Properties[0].DisplayAlias.Value);
	}

	[Fact]
	public void EnumRulesEditorViewModelSyncsWithStoreWhenIdleAndPreservesLocalEdits()
	{
		using var mappingStore = new MappingStoreService();
		using var editor = new EnumRulesEditorViewModel(mappingStore);

		// External rule replacement syncs while idle
		var initialRule = new EnumMappingRule(
			RuleName: "MotorMode",
			Patterns: ["motor_*.mode"],
			EnumLabels: new Dictionary<byte, string>
			{
				[0] = "Idle",
				[1] = "Run",
			}.ToImmutableDictionary());
		mappingStore.ReplaceEnumRules([initialRule]);
		var syncedRule = Assert.Single(editor.Rules.Value);
		Assert.Equal("MotorMode", syncedRule.RuleName.Value);
		Assert.Equal($"0=Idle{Environment.NewLine}1=Run", syncedRule.EnumLabelsText.Value);

		// Active local edits are preserved against external store updates
		syncedRule.RuleName.Value = "DraftRule";
		var externalRule = new EnumMappingRule(
			RuleName: "ExternalRule",
			Patterns: ["*.state"],
			EnumLabels: new Dictionary<byte, string>
			{
				[0] = "Off",
			}.ToImmutableDictionary());
		mappingStore.ReplaceEnumRules([externalRule]);
		var draftRule = Assert.Single(editor.Rules.Value);
		Assert.Equal("DraftRule", draftRule.RuleName.Value);

		// Saving resets editing state and resumes syncing from store
		editor.SaveCommand.Execute(Unit.Default);
		mappingStore.ReplaceEnumRules([externalRule]);
		var resyncedRule = Assert.Single(editor.Rules.Value);
		Assert.Equal("ExternalRule", resyncedRule.RuleName.Value);
	}

	[Fact]
	public void GlobalEnumRulesMatchWildcardsAndRespectTemplateOverride()
	{
		var service = new FakeTuningService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var motorLeftMode = new PropertyItemViewModel(
			0,
			"motor_left",
			new PropertyDescriptor(0, "mode", PropertyType.Enum8, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);
		using var motorRightMode = new PropertyItemViewModel(
			1,
			"motor_right",
			new PropertyDescriptor(0, "mode", PropertyType.Enum8, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);
		using var waveType = new PropertyItemViewModel(
			2,
			"wave",
			new PropertyDescriptor(0, "type", PropertyType.Enum8, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);

		using var editor = new EnumRulesEditorViewModel(mappingStore);
		editor.AddRuleCommand.Execute(Unit.Default);
		var entry = editor.Rules.Value[0];
		entry.RuleName.Value = "MotorMode";
		entry.PatternsText.Value = "motor*.mode";
		entry.EnumLabelsText.Value = "0=Idle\n1=Torque\n2=Velocity";
		editor.SaveCommand.Execute(Unit.Default);

		Assert.Null(editor.ErrorMessage.Value);
		Assert.Equal<string>(["Idle", "Torque", "Velocity"], motorLeftMode.EnumOptions.Value);
		Assert.Equal<string>(["Idle", "Torque", "Velocity"], motorRightMode.EnumOptions.Value);
		Assert.Empty(waveType.EnumOptions.Value);

		// Local instance template overrides global wildcard rule
		var overrideTemplate = new InstanceTemplate(
			TemplateName: "LeftMotor",
			InstanceAlias: null,
			Properties: new Dictionary<string, PropertyMapping>
			{
				["mode"] = new(
					Alias: null,
					EnumLabels: new Dictionary<byte, string>
					{
						[0] = "CustomIdle",
					}.ToImmutableDictionary()),
			}.ToImmutableDictionary());
		mappingStore.ApplyTemplateToInstance("motor_left", overrideTemplate);

		Assert.Equal<string>(["CustomIdle"], motorLeftMode.EnumOptions.Value);
		Assert.Equal<string>(["Idle", "Torque", "Velocity"], motorRightMode.EnumOptions.Value);
	}

	[Fact]
	public async Task PropertyWindowSearchFiltersByNameAndAliasAndHidesEmptyInstances()
	{
		var service = new FakeTuningService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var propertyVm = new PropertyWindowViewModel(
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);

		propertyVm.DiscoverCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => propertyVm.Instances.Value.Length == 1);
		Assert.Equal(2, propertyVm.Instances.Value[0].Properties.Length);

		// Filter by raw property name
		propertyVm.SearchQuery.Value = "freq";
		await WaitUntilAsync(
			() => propertyVm.Instances.Value.Length == 1
				&& propertyVm.Instances.Value[0].Properties.Length == 1);
		Assert.Equal("freq", propertyVm.Instances.Value[0].Properties[0].Name);

		// Filter by property alias
		mappingStore.SetPropertyAlias("wave", "out", "Voltage");
		propertyVm.SearchQuery.Value = "volt";
		await WaitUntilAsync(
			() => propertyVm.Instances.Value.Length == 1
				&& propertyVm.Instances.Value[0].Properties.Length == 1
				&& propertyVm.Instances.Value[0].Properties[0].Name == "out");

		// No match hides instance entirely
		propertyVm.SearchQuery.Value = "no_such_field";
		await WaitUntilAsync(() => propertyVm.Instances.Value.IsEmpty);

		// Clearing restores full list
		propertyVm.SearchQuery.Value = string.Empty;
		await WaitUntilAsync(
			() => propertyVm.Instances.Value.Length == 1
				&& propertyVm.Instances.Value[0].Properties.Length == 2);
	}

	[Fact]
	public async Task WatchUpdatesPropertyWithThrottleAndPausesStreamWithoutUnbinding()
	{
		var service = new FakeTuningService();
		var csv = new FakeCsvExportService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();

		windowRegistry.CreateWaveformWindow();
		var windowConfig = windowRegistry.WaveformWindows.CurrentValue[0];
		using var waveformVm = new WaveformWindowViewModel(
				service,
				streamService,
				csv,
				windowRegistry,
				streamSession,
				mappingStore,
				signals)
			.Initialize(windowConfig);
		using var item = new PropertyItemViewModel(
			0,
			"wave",
			new PropertyDescriptor(0, "freq", PropertyType.F32, false),
			service,
			streamService,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);

		var propertyUpdates = new List<string>();
		using var subProp = item.CurrentValueText
			.AsObservable()
			.Skip(1)
			.Subscribe(propertyUpdates.Add);

		var waveformSamples = new List<StreamSample>();
		using var subWave = waveformVm.Samples.Subscribe(waveformSamples.Add);

		item.EditValueText.Value = "99.9";
		item.IsSubscribed.Value = true;
		item.PeriodMs.Value = 20;
		item.AssignedWaveformWindowTitle.Value = windowConfig.Title;
		item.ApplyStreamCommand.Execute(Unit.Default);

		await WaitUntilAsync(() => service.SetStreamCalls.Count == 1);
		var enabledConfig = service.SetStreamCalls[0];
		Assert.True(enabledConfig.Enabled);
		uint streamId = enabledConfig.StreamId;
		Assert.Equal(streamId, item.ActiveStreamId);
		_ = Assert.Single(waveformVm.Series.Value);
		Assert.True(waveformVm.Series.Value[0].Enabled.Value);

		// Burst of samples should be throttled to the latest value via ThrottleLast
		service.EmitSample(new StreamSample(streamId, 0, 10, 1.0f));
		service.EmitSample(new StreamSample(streamId, 1, 30, 2.0f));
		service.EmitSample(new StreamSample(streamId, 2, 50, 3.5f));
		await WaitUntilAsync(() => item.CurrentValueText.Value == "3.5");
		_ = Assert.Single(propertyUpdates);
		Assert.Equal("99.9", item.EditValueText.Value);
		Assert.Equal(3, waveformSamples.Count);

		// Unchecking Watch and clicking Bind pauses stream while keeping binding
		item.IsSubscribed.Value = false;
		item.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => service.SetStreamCalls.Count == 2);

		var pausedConfig = service.SetStreamCalls[1];
		Assert.False(pausedConfig.Enabled);
		Assert.Equal(streamId, pausedConfig.StreamId);
		Assert.Empty(service.RemoveStreamCalls);
		Assert.Equal(streamId, item.ActiveStreamId);
		Assert.Equal(windowConfig.Title, item.AssignedWaveformWindowTitle.Value);
		_ = Assert.Single(waveformVm.Series.Value);
		Assert.False(waveformVm.Series.Value[0].Enabled.Value);

		// Samples arriving after pause must be ignored by both Property and Waveform
		service.EmitSample(new StreamSample(streamId, 3, 70, 8.0f));
		await Task.Delay(180);
		Assert.Equal("3.5", item.CurrentValueText.Value);
		Assert.Equal(3, waveformSamples.Count);

		// Re-enabling Watch resumes the same StreamId on both Property and Waveform
		item.IsSubscribed.Value = true;
		item.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => service.SetStreamCalls.Count == 3);

		var resumedConfig = service.SetStreamCalls[2];
		Assert.True(resumedConfig.Enabled);
		Assert.Equal(streamId, resumedConfig.StreamId);
		Assert.True(waveformVm.Series.Value[0].Enabled.Value);

		service.EmitSample(new StreamSample(streamId, 4, 90, 5.25f));
		await WaitUntilAsync(() => item.CurrentValueText.Value == "5.25");
		Assert.Equal(4, waveformSamples.Count);
	}

	[Fact]
	public async Task StreamSlotsAllocateFromZeroEvictLruPausedAndRejectWhenAllActive()
	{
		var service = new FakeTuningService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		streamService.SetMaxStreams(2);

		windowRegistry.CreateWaveformWindow();
		string windowTitle = windowRegistry.WaveformWindows.CurrentValue[0].Title;
		var statuses = new List<string?>();
		using var subStatus = signals.StatusNotification.Subscribe(statuses.Add);

		using var itemA = new PropertyItemViewModel(
			0, "wave", new PropertyDescriptor(0, "a", PropertyType.F32, false),
			service, streamService, mappingStore, windowRegistry, streamSession, signals);
		using var itemB = new PropertyItemViewModel(
			0, "wave", new PropertyDescriptor(1, "b", PropertyType.F32, false),
			service, streamService, mappingStore, windowRegistry, streamSession, signals);
		using var itemC = new PropertyItemViewModel(
			0, "wave", new PropertyDescriptor(2, "c", PropertyType.F32, false),
			service, streamService, mappingStore, windowRegistry, streamSession, signals);

		// Slots allocate starting from 0 per protocol [0, max_streams)
		itemA.IsSubscribed.Value = true;
		itemA.AssignedWaveformWindowTitle.Value = windowTitle;
		itemA.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemA.ActiveStreamId == 0u);

		itemB.IsSubscribed.Value = true;
		itemB.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemB.ActiveStreamId == 1u);

		// All slots actively enabled: opening itemC must fail explicitly
		itemC.IsSubscribed.Value = true;
		itemC.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemC.ErrorMessage.Value is not null);
		Assert.Null(itemC.ActiveStreamId);
		Assert.Contains("2", itemC.ErrorMessage.Value);

		// Pause itemA (older) then itemB (newer); itemA must be evicted first
		itemA.IsSubscribed.Value = false;
		itemA.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => streamSession.PausedStreamCount.CurrentValue == 1);

		itemB.IsSubscribed.Value = false;
		itemB.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => streamSession.PausedStreamCount.CurrentValue == 2);

		itemC.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemC.ActiveStreamId == 0u);

		Assert.Contains(0u, service.RemoveStreamCalls);
		Assert.Null(itemA.ActiveStreamId);
		Assert.False(itemA.HasActiveStream.Value);
		Assert.Equal(string.Empty, itemA.AssignedWaveformWindowTitle.Value);
		Assert.Equal(1u, itemB.ActiveStreamId);
		Assert.Empty(windowRegistry.WaveformWindows.CurrentValue[0].StreamIds);
		_ = Assert.Single(statuses);
		Assert.Contains("wave.a", statuses[0]);
	}

	[Fact]
	public async Task ManualReleasePausedClearStreamsAndSingleRowReleaseSyncState()
	{
		var service = new FakeTuningService();
		var presets = new FakePresetService();
		var csv = new FakeCsvExportService();
		using var mappingStore = new MappingStoreService();
		using var windowRegistry = new WaveformWindowRegistry();
		using var streamService = new StreamService(service);
		using var streamSession = new StreamSessionService(streamService, windowRegistry);
		using var signals = new WorkspaceSignals();
		using var connection = new ConnectionViewModel(service);
		using var vm = new MainViewModel(
			service,
			streamService,
			presets,
			mappingStore,
			windowRegistry,
			streamSession,
			signals,
			connection,
			() => new PropertyWindowViewModel(
				service, streamService, mappingStore, windowRegistry, streamSession, signals),
			() => new WaveformWindowViewModel(
				service, streamService, csv, windowRegistry, streamSession, mappingStore, signals));

		connection.ConnectCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => connection.State.Value == ConnectionState.Connected);
		Assert.Equal(16u, streamService.MaxStreams.CurrentValue);

		using var itemA = new PropertyItemViewModel(
			0, "wave", new PropertyDescriptor(0, "a", PropertyType.F32, false),
			service, streamService, mappingStore, windowRegistry, streamSession, signals);
		using var itemB = new PropertyItemViewModel(
			0, "wave", new PropertyDescriptor(1, "b", PropertyType.F32, false),
			service, streamService, mappingStore, windowRegistry, streamSession, signals);
		using var itemC = new PropertyItemViewModel(
			0, "wave", new PropertyDescriptor(2, "c", PropertyType.F32, false),
			service, streamService, mappingStore, windowRegistry, streamSession, signals);

		Assert.False(vm.ReleasePausedStreamsCommand.CanExecute());
		Assert.False(vm.ClearStreamsCommand.CanExecute());

		itemA.IsSubscribed.Value = true;
		itemA.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemA.ActiveStreamId == 0u);

		itemB.IsSubscribed.Value = true;
		itemB.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemB.ActiveStreamId == 1u);

		itemC.IsSubscribed.Value = true;
		itemC.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemC.ActiveStreamId == 2u);

		Assert.Equal(3, vm.AllocatedStreamCount.Value);
		Assert.Equal(0, vm.PausedStreamCount.Value);
		Assert.False(vm.ReleasePausedStreamsCommand.CanExecute());
		await WaitUntilAsync(vm.ClearStreamsCommand.CanExecute);

		// Single-row Release frees itemC immediately
		itemC.ReleaseStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => itemC.ActiveStreamId is null);
		Assert.Contains(2u, service.RemoveStreamCalls);
		Assert.Equal(2, vm.AllocatedStreamCount.Value);

		// Pause itemA and run Release Paused: removes itemA, keeps itemB active
		itemA.IsSubscribed.Value = false;
		itemA.ApplyStreamCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.PausedStreamCount.Value == 1);
		await WaitUntilAsync(vm.ReleasePausedStreamsCommand.CanExecute);

		vm.ReleasePausedStreamsCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.AllocatedStreamCount.Value == 1);
		Assert.Contains(0u, service.RemoveStreamCalls);
		Assert.Null(itemA.ActiveStreamId);
		Assert.Equal(1u, itemB.ActiveStreamId);

		// Clear Streams removes remaining itemB and resets counts
		vm.ClearStreamsCommand.Execute(Unit.Default);
		await WaitUntilAsync(() => vm.AllocatedStreamCount.Value == 0);
		Assert.Equal(1, service.ClearStreamsCalls);
		Assert.Null(itemB.ActiveStreamId);
		await WaitUntilAsync(() => !vm.ClearStreamsCommand.CanExecute());
		Assert.Equal(Strings.ClearedAllStreams, vm.StatusMessage.Value);
	}

	static async Task WaitUntilAsync(Func<bool> predicate, int timeoutMs = 2000)
	{
		var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
		while (!predicate())
		{
			if (DateTime.UtcNow >= deadline)
			{
				throw new TimeoutException("Timed out waiting for condition");
			}

			await Task.Delay(10);
		}
	}

	sealed class FakeTuningService : ITuningService
	{
		readonly ReactiveProperty<ConnectionState> connectionState =
			new(Models.ConnectionState.Disconnected);
		readonly Subject<StreamSample> streamData = new();
		readonly Subject<StreamStats> streamStats = new();
		float freq = 1.0f;

		public ReadOnlyReactiveProperty<ConnectionState> ConnectionState => connectionState;
		public Observable<StreamSample> StreamData => streamData;
		public Observable<StreamStats> StreamStats => streamStats;

		public void EmitSample(StreamSample sample) => streamData.OnNext(sample);
		public void EmitStats(StreamStats stats) => streamStats.OnNext(stats);

		public Task ConnectAsync(
			string host,
			int port,
			CancellationToken cancellationToken = default)
		{
			connectionState.Value = Models.ConnectionState.Connected;
			return Task.CompletedTask;
		}

		public Task DisconnectAsync(CancellationToken cancellationToken = default)
		{
			connectionState.Value = Models.ConnectionState.Disconnected;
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
			freq = value is float f ? f : freq;
			return Task.CompletedTask;
		}

		public List<StreamConfig> SetStreamCalls { get; } = [];
		public List<uint> RemoveStreamCalls { get; } = [];
		public int ClearStreamsCalls { get; private set; }

		public Task SetStreamAsync(
			StreamConfig config,
			CancellationToken cancellationToken = default)
		{
			SetStreamCalls.Add(config);
			return Task.CompletedTask;
		}

		public Task RemoveStreamAsync(
			uint streamId,
			CancellationToken cancellationToken = default)
		{
			RemoveStreamCalls.Add(streamId);
			return Task.CompletedTask;
		}

		public Task ClearStreamsAsync(CancellationToken cancellationToken = default)
		{
			ClearStreamsCalls++;
			return Task.CompletedTask;
		}

		public Task SetStreamingEnabledAsync(
			bool enabled,
			CancellationToken cancellationToken = default)
			=> Task.CompletedTask;

		public Task<StreamTableSnapshot> ListStreamsAsync(
			CancellationToken cancellationToken = default)
			=> Task.FromResult(new StreamTableSnapshot(true, []));

		public ValueTask DisposeAsync()
		{
			streamData.Dispose();
			streamStats.Dispose();
			connectionState.Dispose();
			return ValueTask.CompletedTask;
		}
	}

	sealed class FakePresetService : IPresetService
	{
		public TunarPreset? LastSaved { get; private set; }

		public Task SaveAsync(
			string filePath,
			TunarPreset preset,
			CancellationToken cancellationToken = default)
		{
			LastSaved = preset;
			return Task.CompletedTask;
		}

		public Task<TunarPreset> LoadAsync(
			string filePath,
			CancellationToken cancellationToken = default)
			=> Task.FromResult(LastSaved ?? new TunarPreset(
				Host: "127.0.0.1",
				Port: 1902,
				Streams: [],
				Properties: [],
				WaveformWindows: [],
				Templates: [],
				InstanceAliases: [],
				InstanceTemplateBindings: [],
				EnumRules: [],
				PropertyAliases: []));
	}

	sealed class FakeCsvExportService : ICsvExportService
	{
		public string? LastFilePath { get; private set; }
		public StreamSample[] LastExportedSamples { get; private set; } = [];

		public Task ExportSamplesAsync(
			string filePath,
			IReadOnlyList<StreamSample> samples,
			IReadOnlyDictionary<uint, string>? streamNames = null,
			CancellationToken cancellationToken = default)
		{
			LastFilePath = filePath;
			LastExportedSamples = [.. samples];
			return Task.CompletedTask;
		}
	}
}
