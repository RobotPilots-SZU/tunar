using System.Collections.Immutable;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels.Design;

public sealed class DesignPropertyWindowViewModel : IPropertyWindowViewModel
{
	readonly BindableReactiveProperty<ImmutableArray<InstanceViewModel>> instances = new([]);
	readonly BindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		availableWaveformWindows = new([]);
	readonly BindableReactiveProperty<ImmutableArray<string>> availableWaveformWindowTitles =
		new([]);
	readonly BindableReactiveProperty<bool> canUndo = new();
	readonly BindableReactiveProperty<bool> canRedo = new();
	readonly BindableReactiveProperty<string?> statusMessage = new();

	public IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances
		=> instances;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		AvailableWaveformWindows => availableWaveformWindows;

	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> AvailableWaveformWindowTitles
		=> availableWaveformWindowTitles;

	public IReadOnlyBindableReactiveProperty<bool> CanUndo => canUndo;

	public IReadOnlyBindableReactiveProperty<bool> CanRedo => canRedo;

	public IReadOnlyBindableReactiveProperty<string?> StatusMessage => statusMessage;

	public BindableReactiveProperty<string> SearchQuery { get; } = new(string.Empty);

	public ReactiveCommand<Unit> DiscoverCommand { get; } = new();

	public ReactiveCommand<Unit> UndoCommand { get; } = new();

	public ReactiveCommand<Unit> RedoCommand { get; } = new();

	public ReactiveCommand<TemplateFileRequest> ImportTemplateCommand { get; } = new();

	public ReactiveCommand<TemplateFileRequest> ExportTemplateCommand { get; } = new();

	public ReactiveCommand<string> InstanceSettingCommand { get; } = new();

	public Observable<IInstanceSettingViewModel> InstanceSettingRequested
		=> Observable.Empty<IInstanceSettingViewModel>();

	public ReactiveCommand<Unit> OpenEnumRulesCommand { get; } = new();

	public Observable<IEnumRulesEditorViewModel> EnumRulesEditorRequested
		=> Observable.Empty<IEnumRulesEditorViewModel>();

	public void Dispose()
	{
		DiscoverCommand.Dispose();
		UndoCommand.Dispose();
		RedoCommand.Dispose();
		ImportTemplateCommand.Dispose();
		ExportTemplateCommand.Dispose();
		InstanceSettingCommand.Dispose();
		OpenEnumRulesCommand.Dispose();
		SearchQuery.Dispose();
		instances.Dispose();
		availableWaveformWindows.Dispose();
		availableWaveformWindowTitles.Dispose();
		canUndo.Dispose();
		canRedo.Dispose();
		statusMessage.Dispose();
	}
}
