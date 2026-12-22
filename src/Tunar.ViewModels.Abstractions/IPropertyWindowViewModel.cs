using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.ViewModels.Abstractions;

public readonly record struct TemplateFileRequest(string InstanceName, string FilePath);

public interface IPropertyWindowViewModel : IDisposable
{
	IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances { get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		AvailableWaveformWindows
	{ get; }
	IReadOnlyBindableReactiveProperty<ImmutableArray<string>> AvailableWaveformWindowTitles
	{ get; }
	IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	BindableReactiveProperty<string> SearchQuery { get; }
	ReactiveCommand<Unit> DiscoverCommand { get; }
	ReactiveCommand<TemplateFileRequest> ImportTemplateCommand { get; }
	ReactiveCommand<TemplateFileRequest> ExportTemplateCommand { get; }
	ReactiveCommand<string> InstanceSettingCommand { get; }
	Observable<IInstanceSettingViewModel> InstanceSettingRequested { get; }
	ReactiveCommand<Unit> OpenEnumRulesCommand { get; }
	Observable<IEnumRulesEditorViewModel> EnumRulesEditorRequested { get; }
}
