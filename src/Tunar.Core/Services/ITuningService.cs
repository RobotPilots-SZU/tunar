using System.Collections.Immutable;

using R3;

using Tunar.Models;

namespace Tunar.Core.Services;

public interface ITuningService : IAsyncDisposable
{
	ReadOnlyReactiveProperty<ConnectionState> ConnectionState { get; }
	Observable<StreamSample> StreamData { get; }
	Observable<StreamStats> StreamStats { get; }

	Task ConnectAsync(string host, int port, CancellationToken cancellationToken = default);
	Task DisconnectAsync(CancellationToken cancellationToken = default);

	Task<DeviceCapabilities> HelloAsync(
		uint clientProtocolVersion = 1,
		CancellationToken cancellationToken = default);

	Task<ImmutableArray<InstanceDescriptor>> DiscoverAllAsync(
		CancellationToken cancellationToken = default);

	Task<(PropertyType Type, PropertyValue Value)> GetPropertyAsync(
		PropertyRef target,
		CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes a property without returning an applied_value; re-read via GetPropertyAsync if needed
	/// </summary>
	Task SetPropertyAsync(
		PropertyRef target,
		PropertyValue value,
		CancellationToken cancellationToken = default);

	Task SetStreamAsync(StreamConfig config, CancellationToken cancellationToken = default);
	Task RemoveStreamAsync(uint streamId, CancellationToken cancellationToken = default);
	Task ClearStreamsAsync(CancellationToken cancellationToken = default);
	Task SetStreamingEnabledAsync(bool enabled, CancellationToken cancellationToken = default);
	Task<StreamTableSnapshot> ListStreamsAsync(CancellationToken cancellationToken = default);
}
