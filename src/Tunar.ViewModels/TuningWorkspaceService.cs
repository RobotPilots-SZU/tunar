using System.Collections.Immutable;
using System.Globalization;
using System.IO.Enumeration;
using System.Text;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

/// <summary>
/// Single authoritative workspace state and R3 signal bus shared across ViewModels
/// </summary>
// FIXME: 该类型已膨胀为上帝对象. 需要按照功能分层.
public sealed class TuningWorkspaceService : IDisposable
{
	static readonly CompositeFormat WaveformTitleFormat =
		CompositeFormat.Parse(Strings.WaveformWindowTitleFormat);

	readonly Dictionary<uint, (StreamConfig Config, string Label)> activeStreams = [];
	readonly CompositeDisposable disposables = [];
	readonly Subject<ImmutableArray<WaveformWindowConfig>> waveformWindowsStream = new();
	readonly Subject<bool> streamingEnabledStream = new();
	readonly Subject<ImmutableArray<(StreamConfig Config, string Label)>> streamsChanged = new();
	readonly Subject<ImmutableArray<PropertyItemViewModel>> propertyItemsChanged = new();
	readonly Subject<Unit> historyChanged = new();
	readonly Subject<Unit> mappingsChanged = new();
	readonly Subject<Unit> propertyWindowRequested = new();
	readonly Subject<WaveformWindowConfig> waveformWindowRequested = new();
	readonly Subject<int> waveformWindowRemoved = new();
	readonly Subject<uint> streamRemovedFromWindow = new();

	ImmutableDictionary<string, InstanceTemplate> templates = [];
	int nextWaveformWindowId;

	public TuningWorkspaceService()
	{
		_ = waveformWindowsStream.AddTo(disposables);
		_ = streamingEnabledStream.AddTo(disposables);
		_ = streamsChanged.AddTo(disposables);
		_ = propertyItemsChanged.AddTo(disposables);
		_ = historyChanged.AddTo(disposables);
		_ = mappingsChanged.AddTo(disposables);
		_ = propertyWindowRequested.AddTo(disposables);
		_ = waveformWindowRequested.AddTo(disposables);
		_ = waveformWindowRemoved.AddTo(disposables);
		_ = streamRemovedFromWindow.AddTo(disposables);

		var windowsShared = waveformWindowsStream.Publish();
		WaveformWindows = windowsShared
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(disposables);
		WaveformWindowTitles = windowsShared
			.Select(static list => list.Select(static w => w.Title).ToImmutableArray())
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(disposables);
		_ = windowsShared.Connect().AddTo(disposables);

		IsStreamingEnabled = streamingEnabledStream
			.ToReadOnlyBindableReactiveProperty(false)
			.AddTo(disposables);
	}

	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		WaveformWindows
	{ get; }
	public Observable<ImmutableArray<WaveformWindowConfig>> WaveformWindowsChanged
		=> waveformWindowsStream;
	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> WaveformWindowTitles
	{ get; }
	public IReadOnlyBindableReactiveProperty<bool> IsStreamingEnabled { get; }
	public Observable<ImmutableArray<(StreamConfig Config, string Label)>> StreamsChanged
		=> streamsChanged;
	public Observable<ImmutableArray<PropertyItemViewModel>> PropertyItemsChanged
		=> propertyItemsChanged;
	public Observable<Unit> HistoryChanged => historyChanged;
	public Observable<Unit> MappingsChanged => mappingsChanged;
	public Observable<Unit> PropertyWindowRequested => propertyWindowRequested;
	public Observable<WaveformWindowConfig> WaveformWindowRequested => waveformWindowRequested;
	public Observable<int> WaveformWindowRemoved => waveformWindowRemoved;
	public Observable<uint> StreamRemovedFromWindow => streamRemovedFromWindow;

	public ImmutableArray<(StreamConfig Config, string Label)> ActiveStreamsSnapshot
		=> [.. activeStreams.Values];

	public ImmutableArray<InstanceTemplate> TemplatesSnapshot
		=> [.. templates.Values];

	public ImmutableDictionary<string, string> InstanceAliasesSnapshot { get; private set; }
		= [];

	public ImmutableDictionary<string, string> InstanceTemplateBindingsSnapshot
	{ get; private set; } = [];

	public ImmutableDictionary<string, string> PropertyAliasesSnapshot { get; private set; }
		= [];

	public ImmutableArray<EnumMappingRule> EnumRulesSnapshot { get; private set; } = [];

	public void RequestPropertyWindow() => propertyWindowRequested.OnNext(Unit.Default);

	public void CreateWaveformWindow()
	{
		nextWaveformWindowId++;
		int id = nextWaveformWindowId;
		string title = string.Format(
			CultureInfo.CurrentCulture,
			WaveformTitleFormat,
			id);

		var config = new WaveformWindowConfig(id, title, []);
		waveformWindowsStream.OnNext(WaveformWindows.Value.Add(config));
	}

	public void OpenWaveformWindow(int windowId)
	{
		if (WaveformWindows.Value.FirstOrDefault(w => w.Id == windowId) is { } config)
		{
			waveformWindowRequested.OnNext(config);
		}
	}

	public void RenameWaveformWindow(int windowId, string newTitle)
	{
		string trimmed = newTitle.Trim();
		if (string.IsNullOrEmpty(trimmed))
		{
			return;
		}

		var current = WaveformWindows.Value;
		var builder = ImmutableArray.CreateBuilder<WaveformWindowConfig>(current.Length);
		bool changed = false;

		foreach (var window in current)
		{
			if (window.Id == windowId && window.Title != trimmed)
			{
				builder.Add(window with { Title = trimmed });
				changed = true;
			}
			else
			{
				builder.Add(window);
			}
		}

		if (changed)
		{
			waveformWindowsStream.OnNext(builder.ToImmutable());
		}
	}

	public void RemoveWaveformWindow(int windowId)
	{
		var current = WaveformWindows.Value;
		var updated = current.RemoveAll(w => w.Id == windowId);
		if (updated.Length == current.Length)
		{
			return;
		}

		waveformWindowsStream.OnNext(updated);
		waveformWindowRemoved.OnNext(windowId);
	}

	public void ReplaceWaveformWindows(ImmutableArray<WaveformWindowConfig> windows)
	{
		foreach (var existing in WaveformWindows.Value)
		{
			waveformWindowRemoved.OnNext(existing.Id);
		}

		if (windows.Length > 0)
		{
			nextWaveformWindowId = Math.Max(
				nextWaveformWindowId,
				windows.Max(static w => w.Id));
		}

		waveformWindowsStream.OnNext(windows);
	}

	public void SetInstanceAlias(string instanceName, string? alias)
	{
		InstanceAliasesSnapshot = string.IsNullOrWhiteSpace(alias)
			? InstanceAliasesSnapshot.Remove(instanceName)
			: InstanceAliasesSnapshot.SetItem(instanceName, alias.Trim());
		mappingsChanged.OnNext(Unit.Default);
	}

	public void SetPropertyAlias(string instanceName, string propertyName, string? alias)
	{
		string key = $"{instanceName}.{propertyName}";
		string trimmed = alias?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(trimmed)
			|| string.Equals(trimmed, propertyName, StringComparison.Ordinal))
		{
			if (!PropertyAliasesSnapshot.ContainsKey(key))
			{
				return;
			}

			PropertyAliasesSnapshot = PropertyAliasesSnapshot.Remove(key);
		}
		else
		{
			if (PropertyAliasesSnapshot.TryGetValue(key, out string? existing)
				&& string.Equals(existing, trimmed, StringComparison.Ordinal))
			{
				return;
			}

			PropertyAliasesSnapshot = PropertyAliasesSnapshot.SetItem(key, trimmed);
		}

		mappingsChanged.OnNext(Unit.Default);
	}

	public void UpsertTemplate(InstanceTemplate template)
	{
		templates = templates.SetItem(template.TemplateName, template);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void BindTemplateToInstance(string instanceName, string templateName)
	{
		InstanceTemplateBindingsSnapshot = InstanceTemplateBindingsSnapshot.SetItem(
			instanceName,
			templateName);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void ApplyTemplateToInstance(string instanceName, InstanceTemplate template)
	{
		templates = templates.SetItem(template.TemplateName, template);
		InstanceTemplateBindingsSnapshot = InstanceTemplateBindingsSnapshot.SetItem(
			instanceName,
			template.TemplateName);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void UnbindTemplate(string instanceName)
	{
		InstanceTemplateBindingsSnapshot = InstanceTemplateBindingsSnapshot.Remove(instanceName);
		mappingsChanged.OnNext(Unit.Default);
	}

	public void ReplaceEnumRules(ImmutableArray<EnumMappingRule> rules)
	{
		EnumRulesSnapshot = rules;
		mappingsChanged.OnNext(Unit.Default);
	}

	public void ReplaceMappings(
		ImmutableArray<InstanceTemplate> nextTemplates,
		ImmutableDictionary<string, string> nextAliases,
		ImmutableDictionary<string, string> nextBindings,
		ImmutableArray<EnumMappingRule> nextEnumRules,
		ImmutableDictionary<string, string> nextPropertyAliases)
	{
		var builder = ImmutableDictionary.CreateBuilder<string, InstanceTemplate>();
		foreach (var template in nextTemplates)
		{
			builder[template.TemplateName] = template;
		}

		templates = builder.ToImmutable();
		InstanceAliasesSnapshot = nextAliases;
		InstanceTemplateBindingsSnapshot = nextBindings;
		EnumRulesSnapshot = nextEnumRules;
		PropertyAliasesSnapshot = nextPropertyAliases;
		mappingsChanged.OnNext(Unit.Default);
	}

	public InstanceTemplate? GetTemplateForInstance(string instanceName)
		=> InstanceTemplateBindingsSnapshot.TryGetValue(instanceName, out string? templateName)
			&& templates.TryGetValue(templateName, out var template)
			? template
			: null;

	public string GetInstanceDisplayName(string instanceName)
	{
		if (InstanceAliasesSnapshot.TryGetValue(instanceName, out string? alias)
			&& !string.IsNullOrWhiteSpace(alias))
		{
			return alias;
		}

		var template = GetTemplateForInstance(instanceName);
		return !string.IsNullOrWhiteSpace(template?.InstanceAlias)
			? template.InstanceAlias
			: instanceName;
	}

	public string GetPropertyAlias(string instanceName, string propertyName)
	{
		string key = $"{instanceName}.{propertyName}";
		if (PropertyAliasesSnapshot.TryGetValue(key, out string? alias)
			&& !string.IsNullOrWhiteSpace(alias))
		{
			return alias;
		}

		string? templateAlias = GetPropertyMapping(instanceName, propertyName)?.Alias;
		return !string.IsNullOrWhiteSpace(templateAlias) ? templateAlias : string.Empty;
	}

	public string GetPropertyDisplayName(string instanceName, string propertyName)
	{
		string alias = GetPropertyAlias(instanceName, propertyName);
		return !string.IsNullOrEmpty(alias) ? alias : propertyName;
	}

	public PropertyMapping? GetPropertyMapping(string instanceName, string propertyName)
	{
		var template = GetTemplateForInstance(instanceName);
		return template is not null
			&& template.Properties.TryGetValue(propertyName, out var mapping)
			? mapping
			: null;
	}

	/// <summary>
	/// Resolves Enum8 labels: instance template overrides first, then global wildcard rules
	/// </summary>
	public ImmutableDictionary<byte, string>? GetEnumLabels(
		string instanceName,
		string propertyName)
	{
		var localLabels = GetPropertyMapping(instanceName, propertyName)?.EnumLabels;
		if (localLabels is { Count: > 0 })
		{
			return localLabels;
		}

		string fullName = $"{instanceName}.{propertyName}";
		foreach (var rule in EnumRulesSnapshot)
		{
			foreach (string pattern in rule.Patterns)
			{
				if (!string.IsNullOrWhiteSpace(pattern)
					&& FileSystemName.MatchesSimpleExpression(
						pattern.Trim(),
						fullName,
						ignoreCase: true))
				{
					return rule.EnumLabels;
				}
			}
		}

		return null;
	}

	public ImmutableArray<(StreamConfig Config, string Label)> ResolveSeriesForWindow(
		int windowId)
	{
		var config = WaveformWindows.Value.FirstOrDefault(w => w.Id == windowId);
		if (config is null)
		{
			return [];
		}

		var builder = ImmutableArray.CreateBuilder<(StreamConfig, string)>(
			config.StreamIds.Length);
		foreach (uint streamId in config.StreamIds)
		{
			if (activeStreams.TryGetValue(streamId, out var entry))
			{
				builder.Add(entry);
			}
		}

		return builder.ToImmutable();
	}

	public void SetDiscoveredState(
		IEnumerable<(StreamConfig Config, string Label)> streams,
		ImmutableArray<PropertyItemViewModel> propertyItems,
		bool streamingEnabled)
	{
		activeStreams.Clear();
		foreach (var entry in streams)
		{
			activeStreams[entry.Config.StreamId] = entry;
		}

		streamingEnabledStream.OnNext(streamingEnabled);
		propertyItemsChanged.OnNext(propertyItems);
		streamsChanged.OnNext(ActiveStreamsSnapshot);
	}

	public void SetStreamingEnabled(bool enabled) => streamingEnabledStream.OnNext(enabled);

	public void UpsertStream(StreamConfig config, string label, int? targetWindowId)
	{
		activeStreams[config.StreamId] = (config, label);
		AssignStreamToWindow(config.StreamId, targetWindowId);
		streamsChanged.OnNext(ActiveStreamsSnapshot);
	}

	public void RemoveStreamByTarget(PropertyRef target)
	{
		uint? removedId = activeStreams
			.Where(pair => pair.Value.Config.Target == target)
			.Select(static pair => (uint?)pair.Key)
			.FirstOrDefault();

		if (removedId is uint id)
		{
			_ = activeStreams.Remove(id);
			AssignStreamToWindow(id, null);
			streamsChanged.OnNext(ActiveStreamsSnapshot);
		}
	}

	public void RemoveSeriesFromWindow(int windowId, uint streamId)
	{
		var current = WaveformWindows.Value;
		var builder = ImmutableArray.CreateBuilder<WaveformWindowConfig>(current.Length);
		bool changed = false;

		foreach (var window in current)
		{
			if (window.Id == windowId && window.StreamIds.Contains(streamId))
			{
				builder.Add(window with { StreamIds = window.StreamIds.Remove(streamId) });
				changed = true;
			}
			else
			{
				builder.Add(window);
			}
		}

		if (changed)
		{
			waveformWindowsStream.OnNext(builder.ToImmutable());
			streamRemovedFromWindow.OnNext(streamId);
			streamsChanged.OnNext(ActiveStreamsSnapshot);
		}
	}

	public void NotifyHistoryChanged() => historyChanged.OnNext(Unit.Default);

	public int? FindAssignedWindowId(uint streamId)
		=> WaveformWindows.Value
			.FirstOrDefault(window => window.StreamIds.Contains(streamId))?.Id;

	public string FindAssignedWindowTitle(uint streamId)
		=> WaveformWindows.Value
			.FirstOrDefault(window => window.StreamIds.Contains(streamId))?.Title
			?? string.Empty;

	public int? FindWindowIdByTitle(string? title)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return null;
		}

		string trimmed = title.Trim();
		return WaveformWindows.Value
			.FirstOrDefault(w => string.Equals(w.Title, trimmed, StringComparison.OrdinalIgnoreCase))
			?.Id;
	}

	public string FindWindowTitleById(int windowId)
		=> WaveformWindows.Value
			.FirstOrDefault(w => w.Id == windowId)?.Title
			?? string.Empty;

	public uint AllocateStreamId()
	{
		uint candidate = 1;
		while (activeStreams.ContainsKey(candidate))
		{
			candidate++;
		}

		return candidate;
	}

	public void Dispose() => disposables.Dispose();

	void AssignStreamToWindow(uint streamId, int? targetWindowId)
	{
		var current = WaveformWindows.Value;
		var builder = ImmutableArray.CreateBuilder<WaveformWindowConfig>(current.Length);
		bool changed = false;

		foreach (var window in current)
		{
			bool hasStream = window.StreamIds.Contains(streamId);
			bool shouldHaveStream = targetWindowId.HasValue && window.Id == targetWindowId.Value;

			if (shouldHaveStream && !hasStream)
			{
				builder.Add(window with { StreamIds = window.StreamIds.Add(streamId) });
				changed = true;
			}
			else if (!shouldHaveStream && hasStream)
			{
				builder.Add(window with { StreamIds = window.StreamIds.Remove(streamId) });
				changed = true;
			}
			else
			{
				builder.Add(window);
			}
		}

		if (changed)
		{
			waveformWindowsStream.OnNext(builder.ToImmutable());
		}
	}
}
