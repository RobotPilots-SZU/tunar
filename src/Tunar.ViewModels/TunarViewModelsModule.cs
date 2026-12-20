using Jab;

using Tunar.Core.Services;
using Tunar.Protocol;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels;

[ServiceProviderModule]
[Singleton<ITransport, TcpTransport>]
[Singleton<ITuningProtocolClient>(Factory = nameof(CreateProtocolClient))]
[Singleton<ITuningService, TuningService>]
[Singleton<ICsvExportService, CsvExportService>]
[Singleton<IPresetService, PresetService>]
[Singleton<PropertyEditHistory>]
[Singleton<TuningWorkspaceService>]
[Transient<IConnectionViewModel, ConnectionViewModel>]
[Singleton<IMainViewModel, MainViewModel>]
[Transient<PropertyWindowViewModel>]
[Transient<WaveformWindowViewModel>]
[Singleton<Func<PropertyWindowViewModel>>(Factory = nameof(CreatePropertyWindowFactory))]
[Singleton<Func<WaveformWindowViewModel>>(Factory = nameof(CreateWaveformWindowFactory))]
public interface ITunarViewModelsModule
{
	static TuningProtocolClient CreateProtocolClient(ITransport transport)
		=> new(transport);

	static Func<PropertyWindowViewModel> CreatePropertyWindowFactory(
		ITuningService tuningService,
		PropertyEditHistory editHistory,
		TuningWorkspaceService workspace)
		=> () => new PropertyWindowViewModel(tuningService, editHistory, workspace);

	static Func<WaveformWindowViewModel> CreateWaveformWindowFactory(
		ITuningService tuningService,
		ICsvExportService csvExportService,
		TuningWorkspaceService workspace)
		=> () => new WaveformWindowViewModel(tuningService, csvExportService, workspace);
}
