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
[Singleton<IConnectionViewModel, ConnectionViewModel>]
[Singleton<IMainViewModel, MainViewModel>]
public interface ITunarViewModelsModule
{
	static TuningProtocolClient CreateProtocolClient(ITransport transport)
		=> new(transport);
}
