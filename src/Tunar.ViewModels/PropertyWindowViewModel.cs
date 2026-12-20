using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using R3;

using Tunar.Core.Services;
using Tunar.Models;
using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.ViewModels;

public sealed class PropertyWindowViewModel : IPropertyWindowViewModel
{
	static readonly CompositeFormat DiscoverCompletedFormat =
		CompositeFormat.Parse(Strings.DiscoverCompleted);

	readonly ITuningService tuningService;
	readonly PropertyEditHistory editHistory;
	readonly TuningWorkspaceService workspace;
	readonly CompositeDisposable disposables = [];
	readonly Subject<string?> statusStream = new();

	public PropertyWindowViewModel(
		ITuningService tuningService,
		PropertyEditHistory editHistory,
		TuningWorkspaceService workspace)
	{
		this.tuningService = tuningService;
		this.editHistory = editHistory;
		this.workspace = workspace;

		_ = statusStream.AddTo(disposables);

		StatusMessage = statusStream
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		var canUndoStream = workspace.HistoryChanged
			.Select(_ => editHistory.CanUndo)
			.Publish();
		CanUndo = canUndoStream
			.ToReadOnlyBindableReactiveProperty(editHistory.CanUndo)
			.AddTo(disposables);

		var canRedoStream = workspace.HistoryChanged
			.Select(_ => editHistory.CanRedo)
			.Publish();
		CanRedo = canRedoStream
			.ToReadOnlyBindableReactiveProperty(editHistory.CanRedo)
			.AddTo(disposables);

		DiscoverCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		var discoverResults = DiscoverCommand
			.SelectAwait(DiscoverCoreAsync, AwaitOperation.Drop)
			.Where(static result => result.HasValue)
			.Select(static result => result!.Value)
			.Publish();

		ImmutableArray<InstanceViewModel> previousInstances = [];
		Instances = discoverResults
			.Do(onNext: next =>
			{
				DisposeInstanceItems(previousInstances);
				previousInstances = next;
			})
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(disposables);

		UndoCommand = canUndoStream
			.ToReactiveCommand(editHistory.CanUndo)
			.AddTo(disposables);
		_ = UndoCommand
			.SubscribeAwait((_, ct) => ApplyHistoryEditAsync(isUndo: true, ct), AwaitOperation.Drop)
			.AddTo(disposables);

		RedoCommand = canRedoStream
			.ToReactiveCommand(editHistory.CanRedo)
			.AddTo(disposables);
		_ = RedoCommand
			.SubscribeAwait((_, ct) => ApplyHistoryEditAsync(isUndo: false, ct), AwaitOperation.Drop)
			.AddTo(disposables);

		_ = canUndoStream.Connect().AddTo(disposables);
		_ = canRedoStream.Connect().AddTo(disposables);
		_ = discoverResults.Connect().AddTo(disposables);
	}

	public IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>>
		AvailableWaveformWindows => workspace.WaveformWindows;
	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> AvailableWaveformWindowIds
		=> workspace.WaveformWindowIds;
	public IReadOnlyBindableReactiveProperty<bool> CanUndo { get; }
	public IReadOnlyBindableReactiveProperty<bool> CanRedo { get; }
	public IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	public ReactiveCommand<Unit> DiscoverCommand { get; }
	public ReactiveCommand<Unit> UndoCommand { get; }
	public ReactiveCommand<Unit> RedoCommand { get; }

	public void Dispose()
	{
		DisposeInstanceItems(Instances.Value);
		disposables.Dispose();
	}

	PropertyItemViewModel? FindPropertyItem(PropertyRef target)
		=> Instances.Value
			.SelectMany(static inst => inst.Properties)
			.OfType<PropertyItemViewModel>()
			.FirstOrDefault(item => item.Target == target);

	static void DisposeInstanceItems(ImmutableArray<InstanceViewModel> list)
	{
		foreach (var instance in list)
		{
			instance.DisplayName.Dispose();
			foreach (var prop in instance.Properties)
			{
				(prop as IDisposable)?.Dispose();
			}
		}
	}

	async ValueTask<ImmutableArray<InstanceViewModel>?> DiscoverCoreAsync(
		Unit _,
		CancellationToken cancellationToken)
	{
		statusStream.OnNext(null);
		try
		{
			var descriptors = await tuningService
				.DiscoverAllAsync(cancellationToken)
				.ConfigureAwait(false);
			var snapshot = await tuningService
				.ListStreamsAsync(cancellationToken)
				.ConfigureAwait(false);

			var discoveredStreams = new List<(StreamConfig Config, string Label)>();
			var allItems = ImmutableArray.CreateBuilder<PropertyItemViewModel>();
			var streamsByTarget = snapshot.Streams.ToDictionary(static s => s.Target);
			var instanceBuilder = ImmutableArray.CreateBuilder<InstanceViewModel>(
				descriptors.Length);

			foreach (var instance in descriptors)
			{
				var propBuilder = ImmutableArray.CreateBuilder<IPropertyItemViewModel>(
					instance.Properties.Length);
				foreach (var prop in instance.Properties)
				{
					var item = new PropertyItemViewModel(
						instance.InstanceId,
						instance.Name,
						prop,
						tuningService,
						editHistory,
						workspace);

					if (streamsByTarget.TryGetValue(item.Target, out var existingStream))
					{
						item.SyncStreamState(
							existingStream,
							workspace.FindAssignedWindowId(existingStream.StreamId));
						discoveredStreams.Add((existingStream, item.Label));
					}

					allItems.Add(item);
					propBuilder.Add(item);
				}

				string instanceName = instance.Name;
				var displayName = workspace.MappingsChanged
					.Select(_ => workspace.GetInstanceDisplayName(instanceName))
					.ToReadOnlyBindableReactiveProperty(
						workspace.GetInstanceDisplayName(instanceName));

				instanceBuilder.Add(new InstanceViewModel(
					instance.InstanceId,
					instance.Name,
					displayName,
					propBuilder.ToImmutable()));
			}

			workspace.SetDiscoveredState(
				discoveredStreams,
				allItems.ToImmutable(),
				snapshot.StreamingEnabled);
			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				DiscoverCompletedFormat,
				descriptors.Length));
			return instanceBuilder.ToImmutable();
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
			return null;
		}
	}

	async ValueTask ApplyHistoryEditAsync(bool isUndo, CancellationToken cancellationToken)
	{
		bool popped = isUndo
			? editHistory.TryPopUndo(out var edit)
			: editHistory.TryPopRedo(out edit);
		if (!popped)
		{
			workspace.NotifyHistoryChanged();
			return;
		}

		var targetValue = isUndo ? edit.PreviousValue : edit.NextValue;
		statusStream.OnNext(null);
		try
		{
			await tuningService
				.SetPropertyAsync(edit.Target, targetValue, cancellationToken)
				.ConfigureAwait(false);
			FindPropertyItem(edit.Target)?.ApplyExternalValue(targetValue);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
		finally
		{
			workspace.NotifyHistoryChanged();
		}
	}
}
