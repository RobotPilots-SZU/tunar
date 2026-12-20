using System.Collections.Immutable;
using System.Globalization;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignMainViewModel : IMainViewModel
{
	readonly DesignConnectionViewModel connection = new();
	readonly BindableReactiveProperty<ImmutableArray<InstanceViewModel>> instances;
	readonly BindableReactiveProperty<bool> isStreamingEnabled = new(true);
	readonly BindableReactiveProperty<bool> canUndo = new(false);
	readonly BindableReactiveProperty<bool> canRedo = new(false);
	readonly BindableReactiveProperty<string?> statusMessage = new("Design mode");
	readonly Subject<IWaveformWindowViewModel> waveformWindowRequested = new();
	readonly List<DesignPropertyItemViewModel> properties;
	DisposableBag disposables;
	int windowCounter;

	public DesignMainViewModel()
	{
		properties = CreateWaveProperties();
		var waveInstance = new InstanceViewModel(
			1,
			"wave",
			[.. properties.Cast<IPropertyItemViewModel>()]);

		instances = new BindableReactiveProperty<ImmutableArray<InstanceViewModel>>(
			[waveInstance]);

		DiscoverCommand = new ReactiveCommand<Unit>();
		_ = DiscoverCommand.Subscribe(_ => statusMessage.Value = "Discovered 1 instance (wave)")
			.AddTo(ref disposables);

		ToggleStreamingCommand = new ReactiveCommand<Unit>();
		_ = ToggleStreamingCommand.Subscribe(_ =>
		{
			isStreamingEnabled.Value = !isStreamingEnabled.Value;
			statusMessage.Value = isStreamingEnabled.Value
				? "Streaming enabled"
				: "Streaming paused";
		}).AddTo(ref disposables);

		UndoCommand = new ReactiveCommand<Unit>();
		_ = UndoCommand.Subscribe(_ =>
		{
			canUndo.Value = false;
			canRedo.Value = true;
			statusMessage.Value = "Undo applied (mock)";
		}).AddTo(ref disposables);

		RedoCommand = new ReactiveCommand<Unit>();
		_ = RedoCommand.Subscribe(_ =>
		{
			canUndo.Value = true;
			canRedo.Value = false;
			statusMessage.Value = "Redo applied (mock)";
		}).AddTo(ref disposables);

		SavePresetCommand = new ReactiveCommand<string>();
		_ = SavePresetCommand.Subscribe(path => statusMessage.Value = $"Saved preset: {path}")
			.AddTo(ref disposables);

		LoadPresetCommand = new ReactiveCommand<string>();
		_ = LoadPresetCommand.Subscribe(path => statusMessage.Value = $"Loaded preset: {path}")
			.AddTo(ref disposables);

		OpenWaveformWindowCommand = new ReactiveCommand<Unit>();
		_ = OpenWaveformWindowCommand.Subscribe(_ =>
		{
			windowCounter++;
			string title = string.Create(
				CultureInfo.InvariantCulture,
				$"Waveform #{windowCounter}");
			waveformWindowRequested.OnNext(new DesignWaveformWindowViewModel(title));
		}).AddTo(ref disposables);
	}

	public IConnectionViewModel Connection => connection;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances
		=> instances;

	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled => isStreamingEnabled;

	public IReadOnlyBindableReactiveProperty<bool> CanUndo => canUndo;

	public IReadOnlyBindableReactiveProperty<bool> CanRedo => canRedo;

	public IReadOnlyBindableReactiveProperty<string?> StatusMessage => statusMessage;

	public ReactiveCommand<Unit> DiscoverCommand { get; }

	public ReactiveCommand<Unit> ToggleStreamingCommand { get; }

	public ReactiveCommand<Unit> UndoCommand { get; }

	public ReactiveCommand<Unit> RedoCommand { get; }

	public ReactiveCommand<string> SavePresetCommand { get; }

	public ReactiveCommand<string> LoadPresetCommand { get; }

	public ReactiveCommand<Unit> OpenWaveformWindowCommand { get; }

	public Observable<IWaveformWindowViewModel> WaveformWindowRequested
		=> waveformWindowRequested;

	List<DesignPropertyItemViewModel> CreateWaveProperties()
	{
		void OnWrite(DesignPropertyItemViewModel item)
		{
			canUndo.Value = true;
			canRedo.Value = false;
			statusMessage.Value = $"Wrote {item.InstanceName}.{item.Name}";
		}

		void OnStreamApply(DesignPropertyItemViewModel item)
		{
			string state = item.IsSubscribed.Value ? "enabled" : "disabled";
			statusMessage.Value = $"Stream {state} for {item.InstanceName}.{item.Name}";
		}

		return
		[
			new(new PropertyRef(1, 1), "wave", "type", PropertyType.Enum8,
				false, "0", false, 50, OnWrite, OnStreamApply),
			new(new PropertyRef(1, 2), "wave", "freq", PropertyType.F32,
				false, "1.0", false, 50, OnWrite, OnStreamApply),
			new(new PropertyRef(1, 3), "wave", "amp", PropertyType.F32,
				false, "1.0", false, 50, OnWrite, OnStreamApply),
			new(new PropertyRef(1, 4), "wave", "offset", PropertyType.F32,
				false, "0.0", false, 50, OnWrite, OnStreamApply),
			new(new PropertyRef(1, 5), "wave", "enable", PropertyType.Bool,
				false, "true", false, 50, OnWrite, OnStreamApply),
			new(new PropertyRef(1, 6), "wave", "out", PropertyType.F32,
				true, "0.0", true, 20, OnWrite, OnStreamApply),
		];
	}

	public void Dispose()
	{
		disposables.Dispose();
		DiscoverCommand.Dispose();
		ToggleStreamingCommand.Dispose();
		UndoCommand.Dispose();
		RedoCommand.Dispose();
		SavePresetCommand.Dispose();
		LoadPresetCommand.Dispose();
		OpenWaveformWindowCommand.Dispose();

		foreach (var prop in properties)
		{
			prop.Dispose();
		}

		properties.Clear();
		connection.Dispose();
		instances.Dispose();
		isStreamingEnabled.Dispose();
		canUndo.Dispose();
		canRedo.Dispose();
		statusMessage.Dispose();
		waveformWindowRequested.Dispose();
	}
}
