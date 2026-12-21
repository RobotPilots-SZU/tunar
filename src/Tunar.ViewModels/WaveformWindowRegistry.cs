using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using R3;

using Tunar.Models;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

/// <summary>
/// Manages waveform window configurations and stream-to-window assignments
/// </summary>
public sealed class WaveformWindowRegistry : IDisposable
{
	static readonly CompositeFormat WaveformTitleFormat =
		CompositeFormat.Parse(Strings.WaveformWindowTitleFormat);

	readonly CompositeDisposable disposables = [];
	readonly ReactiveProperty<ImmutableArray<WaveformWindowConfig>> waveformWindows = new([]);
	readonly Subject<int> waveformWindowRemoved = new();
	readonly Subject<uint> streamRemovedFromWindow = new();

	int nextWaveformWindowId;

	public WaveformWindowRegistry()
	{
		_ = waveformWindows.AddTo(disposables);
		_ = waveformWindowRemoved.AddTo(disposables);
		_ = streamRemovedFromWindow.AddTo(disposables);

		WaveformWindowTitles = waveformWindows
			.Select(static list => list.Select(static w => w.Title).ToImmutableArray())
			.ToReadOnlyReactiveProperty([])
			.AddTo(disposables);
	}

	public ReadOnlyReactiveProperty<ImmutableArray<WaveformWindowConfig>> WaveformWindows
		=> waveformWindows;
	public Observable<ImmutableArray<WaveformWindowConfig>> WaveformWindowsChanged
		=> waveformWindows.Skip(1);
	public ReadOnlyReactiveProperty<ImmutableArray<string>> WaveformWindowTitles { get; }
	public Observable<int> WaveformWindowRemoved => waveformWindowRemoved;
	public Observable<uint> StreamRemovedFromWindow => streamRemovedFromWindow;

	public void CreateWaveformWindow()
	{
		nextWaveformWindowId++;
		int id = nextWaveformWindowId;
		string title = string.Format(
			CultureInfo.CurrentCulture,
			WaveformTitleFormat,
			id);

		var config = new WaveformWindowConfig(id, title, []);
		waveformWindows.Value = waveformWindows.Value.Add(config);
	}

	public void RenameWaveformWindow(int windowId, string newTitle)
	{
		string trimmed = newTitle.Trim();
		if (string.IsNullOrEmpty(trimmed))
		{
			return;
		}

		var current = waveformWindows.Value;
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
			waveformWindows.Value = builder.ToImmutable();
		}
	}

	public void RemoveWaveformWindow(int windowId)
	{
		var current = waveformWindows.Value;
		var updated = current.RemoveAll(w => w.Id == windowId);
		if (updated.Length == current.Length)
		{
			return;
		}

		waveformWindows.Value = updated;
		waveformWindowRemoved.OnNext(windowId);
	}

	public void ReplaceWaveformWindows(ImmutableArray<WaveformWindowConfig> windows)
	{
		foreach (var existing in waveformWindows.Value)
		{
			waveformWindowRemoved.OnNext(existing.Id);
		}

		if (windows.Length > 0)
		{
			nextWaveformWindowId = Math.Max(
				nextWaveformWindowId,
				windows.Max(static w => w.Id));
		}

		waveformWindows.Value = windows;
	}

	public void AssignStreamToWindow(uint streamId, int? targetWindowId)
	{
		var current = waveformWindows.Value;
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
			waveformWindows.Value = builder.ToImmutable();
		}
	}

	public bool RemoveSeriesFromWindow(int windowId, uint streamId)
	{
		var current = waveformWindows.Value;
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
			waveformWindows.Value = builder.ToImmutable();
			streamRemovedFromWindow.OnNext(streamId);
		}

		return changed;
	}

	public int? FindAssignedWindowId(uint streamId)
		=> waveformWindows.Value
			.FirstOrDefault(window => window.StreamIds.Contains(streamId))?.Id;

	public string FindAssignedWindowTitle(uint streamId)
		=> waveformWindows.Value
			.FirstOrDefault(window => window.StreamIds.Contains(streamId))?.Title
			?? string.Empty;

	public int? FindWindowIdByTitle(string? title)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return null;
		}

		string trimmed = title.Trim();
		return waveformWindows.Value
			.FirstOrDefault(w => string.Equals(w.Title, trimmed, StringComparison.OrdinalIgnoreCase))
			?.Id;
	}

	public string FindWindowTitleById(int windowId)
		=> waveformWindows.Value
			.FirstOrDefault(w => w.Id == windowId)?.Title
			?? string.Empty;

	public WaveformWindowConfig? FindWindowById(int windowId)
		=> waveformWindows.Value.FirstOrDefault(w => w.Id == windowId);

	public void Dispose() => disposables.Dispose();
}
