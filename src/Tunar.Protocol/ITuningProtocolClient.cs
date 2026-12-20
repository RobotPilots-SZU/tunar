using System.Collections.Immutable;

using Tunar.Models;

namespace Tunar.Protocol;

/// <summary>
/// Model-level protocol client hiding generated protobuf types inside Tunar.Protocol
/// </summary>
public interface ITuningProtocolClient : IAsyncDisposable
{
	ConnectionState ConnectionState { get; }
	event Action<ConnectionState>? ConnectionStateChanged;
	event Action<StreamSample>? StreamDataReceived;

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
