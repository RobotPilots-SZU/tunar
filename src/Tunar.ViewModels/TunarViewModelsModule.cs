using Jab;

using Tunar.Core.Services;
using Tunar.Protocol;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels;

[ServiceProviderModule]
[Singleton<ITransport, TcpTransport>]
[Singleton<ITuningProtocolClient>(Factory = nameof(CreateProtocolClient))]
[Singleton<ITuningService, TuningService>]
[Singleton<IStreamService, StreamService>]
[Singleton<ICsvExportService, CsvExportService>]
[Singleton<IPresetService, PresetService>]
[Singleton<PropertyEditHistory>]
[Singleton<MappingStoreService>]
[Singleton<WaveformWindowRegistry>]
[Singleton<StreamSessionService>]
[Singleton<WorkspaceSignals>]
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
		IStreamService streamService,
		PropertyEditHistory editHistory,
		MappingStoreService mappingStore,
		WaveformWindowRegistry windowRegistry,
		StreamSessionService streamSession,
		WorkspaceSignals signals)
		=> () => new PropertyWindowViewModel(
			tuningService,
			streamService,
			editHistory,
			mappingStore,
			windowRegistry,
			streamSession,
			signals);

	static Func<WaveformWindowViewModel> CreateWaveformWindowFactory(
		ITuningService tuningService,
		IStreamService streamService,
		ICsvExportService csvExportService,
		WaveformWindowRegistry windowRegistry,
		StreamSessionService streamSession,
		MappingStoreService mappingStore,
		WorkspaceSignals signals)
		=> () => new WaveformWindowViewModel(
			tuningService,
			streamService,
			csvExportService,
			windowRegistry,
			streamSession,
			mappingStore,
			signals);
}
