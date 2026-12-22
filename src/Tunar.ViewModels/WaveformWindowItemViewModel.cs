using R3;

using Tunar.Models;
using Tunar.ViewModels.Abstractions;

namespace Tunar.ViewModels;

public sealed class WaveformWindowItemViewModel : IWaveformWindowItemViewModel, IDisposable
{
	static readonly TimeSpan RenameDebounceInterval = TimeSpan.FromMilliseconds(300);

	readonly CompositeDisposable disposables = [];
	readonly BindableReactiveProperty<int> streamCount;
	string lastConfigTitle;
	int editVersion;

	public WaveformWindowItemViewModel(
		WaveformWindowConfig config,
		WaveformWindowRegistry windowRegistry)
	{
		Id = config.Id;
		lastConfigTitle = config.Title;

		Title = new BindableReactiveProperty<string>(config.Title).AddTo(disposables);
		streamCount = new BindableReactiveProperty<int>(config.StreamIds.Length).AddTo(disposables);

		// BindableReactiveProperty suppresses duplicate consecutive values before debounce
		_ = Title
			.Skip(1)
			.Select(text => (Version: Interlocked.Increment(ref editVersion), Text: text))
			.Debounce(RenameDebounceInterval)
			.ObserveOnCurrentSynchronizationContext()
			.Subscribe(edit =>
			{
				if (edit.Version != Volatile.Read(ref editVersion))
				{
					return;
				}

				string trimmed = edit.Text.Trim();
				if (trimmed.Length > 0
					&& !string.Equals(
						trimmed,
						windowRegistry.FindWindowTitleById(Id),
						StringComparison.Ordinal))
				{
					windowRegistry.RenameWaveformWindow(Id, trimmed);
				}
			})
			.AddTo(disposables);
	}

	public int Id { get; }
	public BindableReactiveProperty<string> Title { get; }
	public IReadOnlyBindableReactiveProperty<int> StreamCount => streamCount;

	public void Sync(WaveformWindowConfig config)
	{
		streamCount.Value = config.StreamIds.Length;
		if (!string.Equals(lastConfigTitle, config.Title, StringComparison.Ordinal))
		{
			lastConfigTitle = config.Title;
			if (!string.Equals(Title.Value.Trim(), config.Title, StringComparison.Ordinal))
			{
				Title.Value = config.Title;
			}
		}
	}

	public void Dispose() => disposables.Dispose();
}
