using Jab;

using Tunar.Protocol;
using Tunar.ViewModels;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Design;

namespace Tunar.App;

[ServiceProviderModule]
[Singleton<ITransport, TcpTransport>]
public interface ITcpTransportModule
{
}

[ServiceProviderModule]
[Singleton<ITransport, MockTransport>]
public interface IMockTransportModule
{
}

[ServiceProviderModule]
[Singleton<ITuningProtocolClient>(Factory = nameof(CreateProtocolClient))]
public interface ITuningProtocolModule
{
	static TuningProtocolClient CreateProtocolClient(ITransport transport)
		=> new(transport);
}

[ServiceProviderModule]
[Singleton<IMainViewModel, DesignMainViewModel>]
public interface IDesignViewModelsModule
{
}

[ServiceProvider]
[Import<ITcpTransportModule>]
[Import<ITuningProtocolModule>]
[Import<ITunarViewModelsModule>]
public sealed partial class NormalAppServiceProvider
{
}

[ServiceProvider]
[Import<IMockTransportModule>]
[Import<ITuningProtocolModule>]
[Import<ITunarViewModelsModule>]
public sealed partial class MockAppServiceProvider
{
}

[ServiceProvider]
[Import<IDesignViewModelsModule>]
public sealed partial class DesignAppServiceProvider
{
}
