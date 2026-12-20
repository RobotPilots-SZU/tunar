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

	readonly ITuningService tuningService;
	readonly IPresetService presetService;
	readonly TuningWorkspaceService workspace;
	readonly Func<PropertyWindowViewModel> propertyWindowFactory;
	readonly Func<WaveformWindowViewModel> waveformWindowFactory;
	readonly CompositeDisposable disposables = [];
	readonly Dictionary<int, WaveformWindowViewModel> waveformWindowVms = [];
	readonly Subject<string?> statusStream = new();
	ImmutableArray<PropertyItemViewModel> knownPropertyItems = [];
	PropertyWindowViewModel? propertyWindowVm;

	public MainViewModel(
		ITuningService tuningService,
		IPresetService presetService,
		TuningWorkspaceService workspace,
		IConnectionViewModel connection,
		Func<PropertyWindowViewModel> propertyWindowFactory,
		Func<WaveformWindowViewModel> waveformWindowFactory)
	{
		this.tuningService = tuningService;
		this.presetService = presetService;
		this.workspace = workspace;
		Connection = connection;
		this.propertyWindowFactory = propertyWindowFactory;
		this.waveformWindowFactory = waveformWindowFactory;

		_ = statusStream.AddTo(disposables);
		_ = workspace.PropertyItemsChanged
			.Subscribe(items => knownPropertyItems = items)
			.AddTo(disposables);

		StatusMessage = statusStream
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		ToggleStreamingCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = ToggleStreamingCommand
			.SubscribeAwait(ToggleStreamingCoreAsync, AwaitOperation.Drop)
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
			.Subscribe(_ => workspace.RequestPropertyWindow())
			.AddTo(disposables);

		CreateWaveformWindowCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = CreateWaveformWindowCommand
			.Subscribe(_ => workspace.CreateWaveformWindow())
			.AddTo(disposables);

		OpenWaveformWindowCommand = new ReactiveCommand<int>().AddTo(disposables);
		_ = OpenWaveformWindowCommand
			.Subscribe(workspace.OpenWaveformWindow)
			.AddTo(disposables);

		RemoveWaveformWindowCommand = new ReactiveCommand<int>().AddTo(disposables);
		_ = RemoveWaveformWindowCommand
			.Subscribe(workspace.RemoveWaveformWindow)
			.AddTo(disposables);

		RenameWaveformWindowCommand = new ReactiveCommand<WaveformWindowRenameRequest>()
			.AddTo(disposables);
		_ = RenameWaveformWindowCommand
			.Subscribe(req => workspace.RenameWaveformWindow(req.WindowId, req.Title))
			.AddTo(disposables);

		_ = workspace.WaveformWindowRemoved
			.Subscribe(DisposeWaveformWindow)
			.AddTo(disposables);

		var propertyWindowStream = workspace.PropertyWindowRequested
			.Select(_ => (IPropertyWindowViewModel)GetOrCreatePropertyWindow())
			.Publish();
		PropertyWindowRequested = propertyWindowStream;
		_ = propertyWindowStream.Connect().AddTo(disposables);

		var waveformWindowStream = workspace.WaveformWindowRequested
			.Select(config => (IWaveformWindowViewModel)GetOrCreateWaveformWindow(config))
			.Publish();
		WaveformWindowRequested = waveformWindowStream;
		_ = waveformWindowStream.Connect().AddTo(disposables);
	}

	public IConnectionViewModel Connection { get; }
	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled
		=> workspace.IsStreamingEnabled;
	public IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		WaveformWindows => workspace.WaveformWindows;
	public ReactiveCommand<Unit> ToggleStreamingCommand { get; }
	public ReactiveCommand<string> SavePresetCommand { get; }
	public ReactiveCommand<string> LoadPresetCommand { get; }
	public ReactiveCommand<Unit> OpenPropertyWindowCommand { get; }
	public ReactiveCommand<Unit> CreateWaveformWindowCommand { get; }
	public ReactiveCommand<int> OpenWaveformWindowCommand { get; }
	public ReactiveCommand<int> RemoveWaveformWindowCommand { get; }
	public ReactiveCommand<WaveformWindowRenameRequest> RenameWaveformWindowCommand { get; }
	public Observable<IPropertyWindowViewModel> PropertyWindowRequested { get; }
	public Observable<IWaveformWindowViewModel> WaveformWindowRequested { get; }

	public void Dispose()
	{
		Connection.Dispose();
		disposables.Dispose();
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
	}

	async ValueTask ToggleStreamingCoreAsync(Unit _, CancellationToken cancellationToken)
	{
		statusStream.OnNext(null);
		bool next = !workspace.IsStreamingEnabled.Value;
		try
		{
			await tuningService
				.SetStreamingEnabledAsync(next, cancellationToken)
				.ConfigureAwait(false);
			workspace.SetStreamingEnabled(next);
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
			foreach (var (config, _) in workspace.ActiveStreamsSnapshot)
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
				WaveformWindows: workspace.WaveformWindows.Value,
				Templates: workspace.TemplatesSnapshot,
				InstanceAliases: workspace.InstanceAliasesSnapshot,
				InstanceTemplateBindings: workspace.InstanceTemplateBindingsSnapshot,
				EnumRules: workspace.EnumRulesSnapshot,
				PropertyAliases: workspace.PropertyAliasesSnapshot);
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
			workspace.ReplaceMappings(
				preset.Templates,
				preset.InstanceAliases,
				preset.InstanceTemplateBindings,
				preset.EnumRules,
				preset.PropertyAliases);
			workspace.ReplaceWaveformWindows(preset.WaveformWindows);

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
				await tuningService
					.SetStreamAsync(config, cancellationToken)
					.ConfigureAwait(false);
				int? windowId = workspace.FindAssignedWindowId(entry.StreamId);
				string windowTitle = workspace.FindAssignedWindowTitle(entry.StreamId);
				item.SyncStreamState(config, windowTitle);
				workspace.UpsertStream(config, item.Label, windowId);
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
