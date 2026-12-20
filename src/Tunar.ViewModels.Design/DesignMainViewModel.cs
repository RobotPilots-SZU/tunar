using System.Collections.Immutable;
using System.Globalization;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignMainViewModel : IMainViewModel
{
	readonly DesignConnectionViewModel connection = new();
	readonly BindableReactiveProperty<bool> isStreamingEnabled = new(true);
	readonly BindableReactiveProperty<string?> statusMessage = new("Design mode");
	readonly BindableReactiveProperty<ImmutableArray<WaveformWindowConfig>> waveformWindows =
		new([new WaveformWindowConfig("design-waveform-1", "Waveform 1", [1, 2, 3, 4])]);
	readonly Subject<IPropertyWindowViewModel> propertyWindowRequested = new();
	readonly Subject<IWaveformWindowViewModel> waveformWindowRequested = new();
	readonly Dictionary<string, DesignWaveformWindowViewModel> waveformWindowVms = [];
	DesignPropertyWindowViewModel? propertyWindowVm;
	DisposableBag disposables;
	int windowCounter = 1;

	public DesignMainViewModel()
	{
		ToggleStreamingCommand = new ReactiveCommand<Unit>();
		_ = ToggleStreamingCommand.Subscribe(_ =>
		{
			isStreamingEnabled.Value = !isStreamingEnabled.Value;
			statusMessage.Value = isStreamingEnabled.Value
				? "Streaming enabled"
				: "Streaming paused";
		}).AddTo(ref disposables);

		SavePresetCommand = new ReactiveCommand<string>();
		_ = SavePresetCommand.Subscribe(path => statusMessage.Value = $"Saved preset: {path}")
			.AddTo(ref disposables);

		LoadPresetCommand = new ReactiveCommand<string>();
		_ = LoadPresetCommand.Subscribe(path => statusMessage.Value = $"Loaded preset: {path}")
			.AddTo(ref disposables);

		OpenPropertyWindowCommand = new ReactiveCommand<Unit>();
		_ = OpenPropertyWindowCommand.Subscribe(_ =>
		{
			propertyWindowVm ??= new DesignPropertyWindowViewModel(waveformWindows);
			propertyWindowRequested.OnNext(propertyWindowVm);
		}).AddTo(ref disposables);

		CreateWaveformWindowCommand = new ReactiveCommand<Unit>();
		_ = CreateWaveformWindowCommand.Subscribe(_ =>
		{
			windowCounter++;
			string id = string.Create(
				CultureInfo.InvariantCulture,
				$"design-waveform-{windowCounter}");
			string title = string.Create(
				CultureInfo.InvariantCulture,
				$"Waveform {windowCounter}");
			waveformWindows.Value = waveformWindows.Value.Add(
				new WaveformWindowConfig(id, title, [1, 2, 3, 4]));
			var vm = new DesignWaveformWindowViewModel(title, id);
			waveformWindowVms[id] = vm;
		}).AddTo(ref disposables);

		OpenWaveformWindowCommand = new ReactiveCommand<string>();
		_ = OpenWaveformWindowCommand.Subscribe(id =>
		{
			var config = waveformWindows.Value.FirstOrDefault(w => w.Id == id);
			if (config is null)
			{
				return;
			}

			if (!waveformWindowVms.TryGetValue(id, out var vm))
			{
				vm = new DesignWaveformWindowViewModel(config.Title, config.Id);
				waveformWindowVms[id] = vm;
			}

			waveformWindowRequested.OnNext(vm);
		}).AddTo(ref disposables);

		RemoveWaveformWindowCommand = new ReactiveCommand<string>();
		_ = RemoveWaveformWindowCommand.Subscribe(id =>
		{
			waveformWindows.Value = waveformWindows.Value.RemoveAll(w => w.Id == id);
			if (waveformWindowVms.Remove(id, out var vm))
			{
				vm.Dispose();
			}
		}).AddTo(ref disposables);

		RenameWaveformWindowCommand = new ReactiveCommand<WaveformWindowRenameRequest>();
		_ = RenameWaveformWindowCommand.Subscribe(req =>
		{
			string trimmed = req.Title.Trim();
			if (string.IsNullOrEmpty(trimmed))
			{
				return;
			}

			waveformWindows.Value =
			[.. waveformWindows.Value.Select(w =>
				w.Id == req.WindowId ? w with { Title = trimmed } : w)];
			if (waveformWindowVms.TryGetValue(req.WindowId, out var vm))
			{
				vm.SetTitle(trimmed);
			}
		}).AddTo(ref disposables);
	}

	public IConnectionViewModel Connection => connection;

	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled => isStreamingEnabled;

	public IReadOnlyBindableReactiveProperty<string?> StatusMessage => statusMessage;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		WaveformWindows => waveformWindows;

	public ReactiveCommand<Unit> ToggleStreamingCommand { get; }

	public ReactiveCommand<string> SavePresetCommand { get; }

	public ReactiveCommand<string> LoadPresetCommand { get; }

	public ReactiveCommand<Unit> OpenPropertyWindowCommand { get; }

	public ReactiveCommand<Unit> CreateWaveformWindowCommand { get; }

	public ReactiveCommand<string> OpenWaveformWindowCommand { get; }

	public ReactiveCommand<string> RemoveWaveformWindowCommand { get; }

	public ReactiveCommand<WaveformWindowRenameRequest> RenameWaveformWindowCommand { get; }

	public Observable<IPropertyWindowViewModel> PropertyWindowRequested
		=> propertyWindowRequested;

	public Observable<IWaveformWindowViewModel> WaveformWindowRequested
		=> waveformWindowRequested;

	public void Dispose()
	{
		disposables.Dispose();
		ToggleStreamingCommand.Dispose();
		SavePresetCommand.Dispose();
		LoadPresetCommand.Dispose();
		OpenPropertyWindowCommand.Dispose();
		CreateWaveformWindowCommand.Dispose();
		OpenWaveformWindowCommand.Dispose();
		RemoveWaveformWindowCommand.Dispose();
		RenameWaveformWindowCommand.Dispose();
		propertyWindowVm?.Dispose();

		foreach (var vm in waveformWindowVms.Values)
		{
			vm.Dispose();
		}

		waveformWindowVms.Clear();
		connection.Dispose();
		isStreamingEnabled.Dispose();
		statusMessage.Dispose();
		waveformWindows.Dispose();
		propertyWindowRequested.Dispose();
		waveformWindowRequested.Dispose();
	}
}
