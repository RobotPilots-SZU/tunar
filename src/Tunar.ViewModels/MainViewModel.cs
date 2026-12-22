using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

public sealed class MainViewModel : IMainViewModel
{
	static readonly CompositeFormat PresetSavedFormat =
		CompositeFormat.Parse(Strings.PresetSaved);
	static readonly CompositeFormat PresetLoadedFormat =
		CompositeFormat.Parse(Strings.PresetLoaded);
	static readonly CompositeFormat ReleasedPausedStreamsFormat =
		CompositeFormat.Parse(Strings.ReleasedPausedStreams);

	readonly ITuningService tuningService;
	readonly IStreamService streamService;
	readonly IPresetService presetService;
	readonly MappingStoreService mappingStore;
	readonly WaveformWindowRegistry windowRegistry;
	readonly StreamSessionService streamSession;
	readonly Func<PropertyWindowViewModel> propertyWindowFactory;
	readonly Func<WaveformWindowViewModel> waveformWindowFactory;
	readonly CompositeDisposable disposables = [];
	readonly Dictionary<int, WaveformWindowViewModel> waveformWindowVms = [];
	readonly Dictionary<int, WaveformWindowItemViewModel> waveformWindowItems = [];
	readonly Subject<string?> statusStream = new();
	ImmutableArray<int> lastWaveformWindowIds = [];
	ImmutableArray<IWaveformWindowItemViewModel> lastWaveformWindowItems = [];
	ImmutableArray<PropertyItemViewModel> knownPropertyItems = [];
	PropertyWindowViewModel? propertyWindowVm;

	public MainViewModel(
		ITuningService tuningService,
		IStreamService streamService,
		IPresetService presetService,
		MappingStoreService mappingStore,
		WaveformWindowRegistry windowRegistry,
		StreamSessionService streamSession,
		WorkspaceSignals signals,
		IConnectionViewModel connection,
		Func<PropertyWindowViewModel> propertyWindowFactory,
		Func<WaveformWindowViewModel> waveformWindowFactory)
	{
		this.tuningService = tuningService;
		this.streamService = streamService;
		this.presetService = presetService;
		this.mappingStore = mappingStore;
		this.windowRegistry = windowRegistry;
		this.streamSession = streamSession;
		Connection = connection;
		this.propertyWindowFactory = propertyWindowFactory;
		this.waveformWindowFactory = waveformWindowFactory;

		_ = statusStream.AddTo(disposables);
		_ = streamSession.PropertyItemsChanged
			.Subscribe(items => knownPropertyItems = items)
			.AddTo(disposables);

		_ = Connection.Capabilities
			.AsObservable()
			.Subscribe(caps => streamService.SetMaxStreams(caps?.MaxStreams))
			.AddTo(disposables);

		IsStreamingEnabled = streamSession.IsStreamingEnabled
			.ToReadOnlyBindableReactiveProperty(streamSession.IsStreamingEnabled.CurrentValue)
			.AddTo(disposables);
		AllocatedStreamCount = streamSession.AllocatedStreamCount
			.ToReadOnlyBindableReactiveProperty(streamSession.AllocatedStreamCount.CurrentValue)
			.AddTo(disposables);
		PausedStreamCount = streamSession.PausedStreamCount
			.ToReadOnlyBindableReactiveProperty(streamSession.PausedStreamCount.CurrentValue)
			.AddTo(disposables);
		WaveformWindows = windowRegistry.WaveformWindowsChanged
			.Select(SyncWaveformWindowItems)
			.ToReadOnlyBindableReactiveProperty(
				SyncWaveformWindowItems(windowRegistry.WaveformWindows.CurrentValue))
			.AddTo(disposables);

		StatusMessage = Observable
			.Merge(statusStream, signals.StatusNotification)
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		ToggleStreamingCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = ToggleStreamingCommand
			.SubscribeAwait(ToggleStreamingCoreAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		var canReleasePaused = Observable
			.CombineLatest(
				streamSession.PausedStreamCount,
				Connection.State.AsObservable(),
				static (paused, state) => paused > 0 && state == ConnectionState.Connected)
			.ObserveOnCurrentSynchronizationContext();

		ReleasePausedStreamsCommand = canReleasePaused
			.ToReactiveCommand(false)
			.AddTo(disposables);
		_ = ReleasePausedStreamsCommand
			.SubscribeAwait(ReleasePausedStreamsAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		var canClearStreams = Observable
			.CombineLatest(
				streamSession.AllocatedStreamCount,
				Connection.State.AsObservable(),
				static (allocated, state) => allocated > 0 && state == ConnectionState.Connected)
			.ObserveOnCurrentSynchronizationContext();

		ClearStreamsCommand = canClearStreams
			.ToReactiveCommand(false)
			.AddTo(disposables);
		_ = ClearStreamsCommand
			.SubscribeAwait(ClearStreamsAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		SavePresetCommand = new ReactiveCommand<string>().AddTo(disposables);
		_ = SavePresetCommand
			.SubscribeAwait(SavePresetAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		LoadPresetCommand = new ReactiveCommand<string>().AddTo(disposables);
		_ = LoadPresetCommand
			.SubscribeAwait(LoadPresetAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		OpenPropertyWindowCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = OpenPropertyWindowCommand
			.Subscribe(_ => signals.RequestPropertyWindow())
			.AddTo(disposables);

		CreateWaveformWindowCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = CreateWaveformWindowCommand
			.Subscribe(_ => windowRegistry.CreateWaveformWindow())
			.AddTo(disposables);

		OpenWaveformWindowCommand = new ReactiveCommand<int>().AddTo(disposables);
		_ = OpenWaveformWindowCommand
			.Subscribe(id =>
			{
				if (windowRegistry.FindWindowById(id) is { } config)
				{
					signals.RequestWaveformWindow(config);
				}
			})
			.AddTo(disposables);

		RemoveWaveformWindowCommand = new ReactiveCommand<int>().AddTo(disposables);
		_ = RemoveWaveformWindowCommand
			.Subscribe(windowRegistry.RemoveWaveformWindow)
			.AddTo(disposables);

		_ = windowRegistry.WaveformWindowRemoved
			.Subscribe(DisposeWaveformWindow)
			.AddTo(disposables);

		var propertyWindowStream = signals.PropertyWindowRequested
			.Select(_ => (IPropertyWindowViewModel)GetOrCreatePropertyWindow())
			.Publish();
		PropertyWindowRequested = propertyWindowStream;
		_ = propertyWindowStream.Connect().AddTo(disposables);

		var waveformWindowStream = signals.WaveformWindowRequested
			.Select(config => (IWaveformWindowViewModel)GetOrCreateWaveformWindow(config))
			.Publish();
		WaveformWindowRequested = waveformWindowStream;
		_ = waveformWindowStream.Connect().AddTo(disposables);
	}

	public IConnectionViewModel Connection { get; }
	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	public IReadOnlyBindableReactiveProperty<int> AllocatedStreamCount { get; }
	public IReadOnlyBindableReactiveProperty<int> PausedStreamCount { get; }
	public IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<IWaveformWindowItemViewModel>> WaveformWindows
	{ get; }
	public ReactiveCommand<Unit> ToggleStreamingCommand { get; }
	public ReactiveCommand<Unit> ReleasePausedStreamsCommand { get; }
	public ReactiveCommand<Unit> ClearStreamsCommand { get; }
	public ReactiveCommand<string> SavePresetCommand { get; }
	public ReactiveCommand<string> LoadPresetCommand { get; }
	public ReactiveCommand<Unit> OpenPropertyWindowCommand { get; }
	public ReactiveCommand<Unit> CreateWaveformWindowCommand { get; }
	public ReactiveCommand<int> OpenWaveformWindowCommand { get; }
	public ReactiveCommand<int> RemoveWaveformWindowCommand { get; }
	public Observable<IPropertyWindowViewModel> PropertyWindowRequested { get; }
	public Observable<IWaveformWindowViewModel> WaveformWindowRequested { get; }

	public void Dispose()
	{
		Connection.Dispose();
		disposables.Dispose();
		foreach (var item in waveformWindowItems.Values)
		{
			item.Dispose();
		}

		waveformWindowItems.Clear();
	}

	ImmutableArray<IWaveformWindowItemViewModel> SyncWaveformWindowItems(
		ImmutableArray<WaveformWindowConfig> configs)
	{
		bool listChanged = configs.Length != lastWaveformWindowIds.Length;
		var activeIds = new HashSet<int>(configs.Length);
		var builder = ImmutableArray.CreateBuilder<IWaveformWindowItemViewModel>(configs.Length);

		for (int i = 0; i < configs.Length; i++)
		{
			var config = configs[i];
			_ = activeIds.Add(config.Id);
			if (!listChanged && lastWaveformWindowIds[i] != config.Id)
			{
				listChanged = true;
			}

			if (waveformWindowItems.TryGetValue(config.Id, out var existing))
			{
				existing.Sync(config);
				builder.Add(existing);
			}
			else
			{
				var created = new WaveformWindowItemViewModel(config, windowRegistry);
				waveformWindowItems[config.Id] = created;
				builder.Add(created);
				listChanged = true;
			}
		}

		List<int>? removedIds = null;
		foreach (int id in waveformWindowItems.Keys)
		{
			if (!activeIds.Contains(id))
			{
				removedIds ??= [];
				removedIds.Add(id);
			}
		}

		if (removedIds is not null)
		{
			foreach (int id in removedIds)
			{
				if (waveformWindowItems.Remove(id, out var removed))
				{
					removed.Dispose();
				}
			}

			listChanged = true;
		}

		// Preserve array reference when only item fields changed so ItemsControl keeps TextBox focus
		if (!listChanged && lastWaveformWindowItems.Length == configs.Length)
		{
			return lastWaveformWindowItems;
		}

		lastWaveformWindowIds = [.. configs.Select(static c => c.Id)];
		lastWaveformWindowItems = builder.ToImmutable();
		return lastWaveformWindowItems;
	}

	PropertyWindowViewModel GetOrCreatePropertyWindow()
	{
		if (propertyWindowVm is null)
		{
			propertyWindowVm = propertyWindowFactory();
			_ = propertyWindowVm.AddTo(disposables);
		}

		return propertyWindowVm;
	}

	WaveformWindowViewModel GetOrCreateWaveformWindow(WaveformWindowConfig config)
	{
		if (!waveformWindowVms.TryGetValue(config.Id, out var vm))
		{
			vm = waveformWindowFactory().Initialize(config);
			waveformWindowVms[config.Id] = vm;
			_ = vm.AddTo(disposables);
		}

		return vm;
	}

	void DisposeWaveformWindow(int windowId)
	{
		if (waveformWindowVms.Remove(windowId, out var vm))
		{
			vm.Dispose();
		}

		if (waveformWindowItems.Remove(windowId, out var item))
		{
			item.Dispose();
		}
	}

	async ValueTask ToggleStreamingCoreAsync(Unit _, CancellationToken cancellationToken)
	{
		statusStream.OnNext(null);
		bool next = !streamService.IsStreamingEnabled.CurrentValue;
		try
		{
			await streamService
				.SetStreamingEnabledAsync(next, cancellationToken)
				.ConfigureAwait(false);
			statusStream.OnNext(next ? Strings.StreamingEnabled : Strings.StreamingPaused);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}

	async ValueTask ReleasePausedStreamsAsync(Unit _, CancellationToken cancellationToken)
	{
		statusStream.OnNext(null);
		try
		{
			int released = await streamService
				.ReleasePausedStreamsAsync(cancellationToken)
				.ConfigureAwait(false);
			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				ReleasedPausedStreamsFormat,
				released));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}

	async ValueTask ClearStreamsAsync(Unit _, CancellationToken cancellationToken)
	{
		statusStream.OnNext(null);
		try
		{
			await streamService
				.ClearStreamsAsync(cancellationToken)
				.ConfigureAwait(false);
			statusStream.OnNext(Strings.ClearedAllStreams);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}

	async ValueTask SavePresetAsync(string filePath, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(filePath))
		{
			return;
		}

		statusStream.OnNext(null);
		try
		{
			var byTarget = knownPropertyItems.ToDictionary(static item => item.Target);
			var streamEntries = new List<PresetStreamEntry>();
			foreach (var (config, _) in streamSession.ActiveStreamsSnapshot)
			{
				if (byTarget.TryGetValue(config.Target, out var item))
				{
					streamEntries.Add(new PresetStreamEntry(
						config.StreamId,
						item.InstanceName,
						item.Name,
						config.PeriodMs,
						config.Enabled));
				}
			}

			var propertyEntries = new List<PresetPropertyEntry>();
			foreach (var item in byTarget.Values)
			{
				if (item.IsReadOnly || !item.LastValue.HasValue)
				{
					continue;
				}

				propertyEntries.Add(new PresetPropertyEntry(
					item.InstanceName,
					item.Name,
					item.Type,
					PropertyValueParser.Format(item.LastValue.Value)));
			}

			var preset = new TunarPreset(
				Host: Connection.Host.Value,
				Port: Connection.Port.Value,
				Streams: [.. streamEntries],
				Properties: [.. propertyEntries],
				WaveformWindows: windowRegistry.WaveformWindows.CurrentValue,
				Templates: mappingStore.TemplatesSnapshot,
				InstanceAliases: mappingStore.InstanceAliasesSnapshot,
				InstanceTemplateBindings: mappingStore.InstanceTemplateBindingsSnapshot,
				EnumRules: mappingStore.EnumRulesSnapshot,
				PropertyAliases: mappingStore.PropertyAliasesSnapshot);
			await presetService
				.SaveAsync(filePath, preset, cancellationToken)
				.ConfigureAwait(false);
			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				PresetSavedFormat,
				filePath));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}

	async ValueTask LoadPresetAsync(string filePath, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(filePath))
		{
			return;
		}

		statusStream.OnNext(null);
		try
		{
			var preset = await presetService
				.LoadAsync(filePath, cancellationToken)
				.ConfigureAwait(false);
			Connection.Host.Value = preset.Host;
			Connection.Port.Value = preset.Port;
			mappingStore.ReplaceMappings(
				preset.Templates,
				preset.InstanceAliases,
				preset.InstanceTemplateBindings,
				preset.EnumRules,
				preset.PropertyAliases);
			windowRegistry.ReplaceWaveformWindows(preset.WaveformWindows);

			var byName = knownPropertyItems
				.ToDictionary(static item => (item.InstanceName, item.Name));

			foreach (var entry in preset.Properties)
			{
				if (!byName.TryGetValue((entry.InstanceName, entry.PropertyName), out var item)
					|| item.IsReadOnly
					|| !PropertyValueParser.TryParse(entry.Type, entry.Value, out var value, out _))
				{
					continue;
				}

				await tuningService
					.SetPropertyAsync(item.Target, value, cancellationToken)
					.ConfigureAwait(false);
				item.ApplyExternalValue(value);
			}

			foreach (var entry in preset.Streams)
			{
				if (!byName.TryGetValue((entry.InstanceName, entry.PropertyName), out var item))
				{
					continue;
				}

				var config = new StreamConfig(
					StreamId: entry.StreamId,
					Target: item.Target,
					PeriodMs: entry.PeriodMs,
					Enabled: entry.Enabled);
				await streamService
					.UpsertStreamAsync(config, item.Label, cancellationToken)
					.ConfigureAwait(false);
				int? windowId = windowRegistry.FindAssignedWindowId(entry.StreamId);
				string windowTitle = windowRegistry.FindAssignedWindowTitle(entry.StreamId);
				item.SyncStreamState(config, windowTitle);
				streamSession.AssignStreamToWindow(config.StreamId, windowId);
			}

			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				PresetLoadedFormat,
				filePath));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}
}
