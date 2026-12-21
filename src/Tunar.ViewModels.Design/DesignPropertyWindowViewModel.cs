using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignPropertyWindowViewModel : IPropertyWindowViewModel
{
	readonly BindableReactiveProperty<string> waveDisplayName = new("Signal Gen");
	readonly BindableReactiveProperty<ImmutableArray<InstanceViewModel>> instances;
	readonly BindableReactiveProperty<bool> canUndo = new(false);
	readonly BindableReactiveProperty<bool> canRedo = new(false);
	readonly BindableReactiveProperty<string?> statusMessage = new("Design mode");
	readonly List<DesignPropertyItemViewModel> properties;
	readonly Subject<IInstanceSettingViewModel> instanceSettingRequested = new();
	readonly Subject<IEnumRulesEditorViewModel> enumRulesEditorRequested = new();
	DisposableBag disposables;

	public DesignPropertyWindowViewModel()
		: this(new BindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>(
			[new WaveformWindowConfig(1, "Waveform 1", [1, 2, 3, 4])]))
	{
	}

	public DesignPropertyWindowViewModel(
		BindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
			availableWaveformWindows)
	{
		AvailableWaveformWindows = availableWaveformWindows;
		AvailableWaveformWindowTitles = availableWaveformWindows
			.Select(static list => list.Select(static w => w.Title).ToImmutableArray())
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(ref disposables);

		properties = CreateWaveProperties();
		var waveInstance = new InstanceViewModel(
			1,
			"wave",
			waveDisplayName,
			[.. properties.Cast<IPropertyItemViewModel>()]);

		SearchQuery = new BindableReactiveProperty<string>(string.Empty);
		instances = new BindableReactiveProperty<ImmutableArray<InstanceViewModel>>([waveInstance]);

		DiscoverCommand = new ReactiveCommand<Unit>();
		_ = DiscoverCommand.Subscribe(_ => statusMessage.Value = "Discovered 1 instance (wave)")
			.AddTo(ref disposables);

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

		ImportTemplateCommand = new ReactiveCommand<TemplateFileRequest>();
		_ = ImportTemplateCommand.Subscribe(req =>
			statusMessage.Value = $"Imported template to {req.InstanceName} (mock)")
			.AddTo(ref disposables);

		ExportTemplateCommand = new ReactiveCommand<TemplateFileRequest>();
		_ = ExportTemplateCommand.Subscribe(req =>
			statusMessage.Value = $"Exported template from {req.InstanceName} (mock)")
			.AddTo(ref disposables);

		InstanceSettingCommand = new ReactiveCommand<string>();
		_ = InstanceSettingCommand.Subscribe(name =>
			instanceSettingRequested.OnNext(new DesignInstanceSettingViewModel(name)))
			.AddTo(ref disposables);

		OpenEnumRulesCommand = new ReactiveCommand<Unit>();
		_ = OpenEnumRulesCommand.Subscribe(_ =>
			enumRulesEditorRequested.OnNext(new DesignEnumRulesEditorViewModel()))
			.AddTo(ref disposables);
	}

	public IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances
		=> instances;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		AvailableWaveformWindows
	{ get; }

	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> AvailableWaveformWindowTitles
	{ get; }

	public IReadOnlyBindableReactiveProperty<bool> CanUndo => canUndo;

	public IReadOnlyBindableReactiveProperty<bool> CanRedo => canRedo;

	public IReadOnlyBindableReactiveProperty<string?> StatusMessage => statusMessage;

	public BindableReactiveProperty<string> SearchQuery { get; }

	public ReactiveCommand<Unit> DiscoverCommand { get; }

	public ReactiveCommand<Unit> UndoCommand { get; }

	public ReactiveCommand<Unit> RedoCommand { get; }

	public ReactiveCommand<TemplateFileRequest> ImportTemplateCommand { get; }

	public ReactiveCommand<TemplateFileRequest> ExportTemplateCommand { get; }

	public ReactiveCommand<string> InstanceSettingCommand { get; }

	public Observable<IInstanceSettingViewModel> InstanceSettingRequested
		=> instanceSettingRequested;

	public ReactiveCommand<Unit> OpenEnumRulesCommand { get; }

	public Observable<IEnumRulesEditorViewModel> EnumRulesEditorRequested
		=> enumRulesEditorRequested;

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
				false, "Sine", false, 50, OnWrite, OnStreamApply,
				"Wave Mode", ["Sine", "Square", "Triangle"]),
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
		UndoCommand.Dispose();
		RedoCommand.Dispose();
		ImportTemplateCommand.Dispose();
		ExportTemplateCommand.Dispose();
		InstanceSettingCommand.Dispose();
		OpenEnumRulesCommand.Dispose();
		instanceSettingRequested.Dispose();
		enumRulesEditorRequested.Dispose();

		foreach (var prop in properties)
		{
			prop.Dispose();
		}

		properties.Clear();
		waveDisplayName.Dispose();
		SearchQuery.Dispose();
		instances.Dispose();
		canUndo.Dispose();
		canRedo.Dispose();
		statusMessage.Dispose();
	}
}
