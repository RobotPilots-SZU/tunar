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
	static readonly CompositeFormat TemplateImportedFormat =
		CompositeFormat.Parse(Strings.TemplateImported);
	static readonly CompositeFormat TemplateExportedFormat =
		CompositeFormat.Parse(Strings.TemplateExported);
	static readonly CompositeFormat NoTemplateToExportFormat =
		CompositeFormat.Parse(Strings.NoTemplateToExport);
	static readonly CompositeFormat MappingSavedFormat =
		CompositeFormat.Parse(Strings.MappingSaved);
	static readonly CompositeFormat EnumRulesSavedFormat =
		CompositeFormat.Parse(Strings.EnumRulesSaved);

	readonly ITuningService tuningService;
	readonly IStreamService streamService;
	readonly PropertyEditHistory editHistory;
	readonly MappingStoreService mappingStore;
	readonly WaveformWindowRegistry windowRegistry;
	readonly StreamSessionService streamSession;
	readonly WorkspaceSignals signals;
	readonly CompositeDisposable disposables = [];
	readonly Subject<string?> statusStream = new();
	readonly Subject<IInstanceSettingViewModel> instanceSettingRequested = new();
	readonly Subject<IEnumRulesEditorViewModel> enumRulesEditorRequested = new();
	ImmutableArray<InstanceViewModel> allInstances = [];

	public PropertyWindowViewModel(
		ITuningService tuningService,
		IStreamService streamService,
		PropertyEditHistory editHistory,
		MappingStoreService mappingStore,
		WaveformWindowRegistry windowRegistry,
		StreamSessionService streamSession,
		WorkspaceSignals signals)
	{
		this.tuningService = tuningService;
		this.streamService = streamService;
		this.editHistory = editHistory;
		this.mappingStore = mappingStore;
		this.windowRegistry = windowRegistry;
		this.streamSession = streamSession;
		this.signals = signals;

		_ = statusStream.AddTo(disposables);
		_ = instanceSettingRequested.AddTo(disposables);
		_ = enumRulesEditorRequested.AddTo(disposables);

		StatusMessage = statusStream
			.ToReadOnlyBindableReactiveProperty(null)
			.AddTo(disposables);

		var canUndoStream = signals.HistoryChanged
			.Select(_ => editHistory.CanUndo)
			.Publish();
		CanUndo = canUndoStream
			.ToReadOnlyBindableReactiveProperty(editHistory.CanUndo)
			.AddTo(disposables);

		var canRedoStream = signals.HistoryChanged
			.Select(_ => editHistory.CanRedo)
			.Publish();
		CanRedo = canRedoStream
			.ToReadOnlyBindableReactiveProperty(editHistory.CanRedo)
			.AddTo(disposables);

		SearchQuery = new BindableReactiveProperty<string>(string.Empty).AddTo(disposables);

		DiscoverCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		var discoverResults = DiscoverCommand
			.SelectAwait(DiscoverCoreAsync, AwaitOperation.Drop)
			.Where(static result => result.HasValue)
			.Select(static result => result!.Value)
			.Do(onNext: next =>
			{
				DisposeInstanceItems(allInstances);
				allInstances = next;
			})
			.Publish();

		var debouncedQuery = SearchQuery
			.Debounce(TimeSpan.FromMilliseconds(120))
			.Prepend(string.Empty);

		var filteredInstances = Observable
			.CombineLatest(
				discoverResults,
				debouncedQuery,
				mappingStore.MappingsChanged.Prepend(Unit.Default),
				static (source, query, _) => (source, query))
			.ObserveOnThreadPool()
			.Select(static tuple => FilterInstances(tuple.source, tuple.query))
			.ObserveOnCurrentSynchronizationContext(); // FIXME: 这里使用了一种比较反模式的调度方式. 需要后续统一其他调度方式, 使用更正统的依赖注入SynchronizeContext.

		Instances = filteredInstances
			.ToReadOnlyBindableReactiveProperty([])
			.AddTo(disposables);

		UndoCommand = canUndoStream
			.ObserveOnCurrentSynchronizationContext()
			.ToReactiveCommand(editHistory.CanUndo)
			.AddTo(disposables);
		_ = UndoCommand
			.SubscribeAwait((_, ct) => ApplyHistoryEditAsync(isUndo: true, ct), AwaitOperation.Drop)
			.AddTo(disposables);

		RedoCommand = canRedoStream
			.ObserveOnCurrentSynchronizationContext()
			.ToReactiveCommand(editHistory.CanRedo)
			.AddTo(disposables);
		_ = RedoCommand
			.SubscribeAwait((_, ct) => ApplyHistoryEditAsync(isUndo: false, ct), AwaitOperation.Drop)
			.AddTo(disposables);

		ImportTemplateCommand = new ReactiveCommand<TemplateFileRequest>().AddTo(disposables);
		_ = ImportTemplateCommand
			.SubscribeAwait(ImportTemplateAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		ExportTemplateCommand = new ReactiveCommand<TemplateFileRequest>().AddTo(disposables);
		_ = ExportTemplateCommand
			.SubscribeAwait(ExportTemplateAsync, AwaitOperation.Drop)
			.AddTo(disposables);

		InstanceSettingCommand = new ReactiveCommand<string>().AddTo(disposables);
		_ = InstanceSettingCommand
			.Subscribe(OpenInstanceSetting)
			.AddTo(disposables);

		OpenEnumRulesCommand = new ReactiveCommand<Unit>().AddTo(disposables);
		_ = OpenEnumRulesCommand
			.Subscribe(_ => OpenEnumRulesEditor())
			.AddTo(disposables);

		AvailableWaveformWindows = windowRegistry.WaveformWindows
			.ToReadOnlyBindableReactiveProperty(windowRegistry.WaveformWindows.CurrentValue)
			.AddTo(disposables);
		AvailableWaveformWindowTitles = windowRegistry.WaveformWindowTitles
			.ToReadOnlyBindableReactiveProperty(windowRegistry.WaveformWindowTitles.CurrentValue)
			.AddTo(disposables);

		_ = canUndoStream.Connect().AddTo(disposables);
		_ = canRedoStream.Connect().AddTo(disposables);
		_ = discoverResults.Connect().AddTo(disposables);
	}

	public IReadOnlyBindableReactiveProperty<ImmutableArray<InstanceViewModel>> Instances { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<WaveformWindowConfig>> AvailableWaveformWindows { get; }
	public IReadOnlyBindableReactiveProperty<ImmutableArray<string>> AvailableWaveformWindowTitles { get; }
	public IReadOnlyBindableReactiveProperty<bool> CanUndo { get; }
	public IReadOnlyBindableReactiveProperty<bool> CanRedo { get; }
	public IReadOnlyBindableReactiveProperty<string?> StatusMessage { get; }
	public BindableReactiveProperty<string> SearchQuery { get; }
	public ReactiveCommand<Unit> DiscoverCommand { get; }
	public ReactiveCommand<Unit> UndoCommand { get; }
	public ReactiveCommand<Unit> RedoCommand { get; }
	public ReactiveCommand<TemplateFileRequest> ImportTemplateCommand { get; }
	public ReactiveCommand<TemplateFileRequest> ExportTemplateCommand { get; }
	public ReactiveCommand<string> InstanceSettingCommand { get; }
	public Observable<IInstanceSettingViewModel> InstanceSettingRequested
		=> instanceSettingRequested;
	public ReactiveCommand<Unit> OpenEnumRulesCommand { get; }
	public Observable<IEnumRulesEditorViewModel> EnumRulesEditorRequested
		=> enumRulesEditorRequested;

	public void Dispose()
	{
		DisposeInstanceItems(allInstances);
		allInstances = [];
		disposables.Dispose();
	}

	PropertyItemViewModel? FindPropertyItem(PropertyRef target)
		=> allInstances
			.SelectMany(static inst => inst.Properties)
			.OfType<PropertyItemViewModel>()
			.FirstOrDefault(item => item.Target == target);

	static ImmutableArray<InstanceViewModel> FilterInstances(
		ImmutableArray<InstanceViewModel> source,
		string query)
	{
		string trimmed = query.Trim();
		if (string.IsNullOrEmpty(trimmed))
		{
			return source;
		}

		var builder = ImmutableArray.CreateBuilder<InstanceViewModel>(source.Length);
		foreach (var instance in source)
		{
			if (instance.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
				|| instance.DisplayName.Value.Contains(
					trimmed,
					StringComparison.OrdinalIgnoreCase))
			{
				builder.Add(instance);
				continue;
			}

			var matchingProps = instance.Properties
				.Where(prop =>
					prop.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
					|| prop.DisplayName.Value.Contains(
						trimmed,
						StringComparison.OrdinalIgnoreCase))
				.ToImmutableArray();

			if (matchingProps.Length > 0)
			{
				builder.Add(instance with { Properties = matchingProps });
			}
		}

		return builder.ToImmutable();
	}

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

	void OpenInstanceSetting(string instanceName)
	{
		var instance = allInstances.FirstOrDefault(item => item.Name == instanceName);
		if (instance is null)
		{
			return;
		}

		var editor = new InstanceSettingViewModel(instance, mappingStore);
		_ = editor.Saved
			.Subscribe(_ => statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				MappingSavedFormat,
				editor.TemplateName.Value,
				editor.InstanceName)))
			.AddTo(disposables);
		instanceSettingRequested.OnNext(editor);
	}

	void OpenEnumRulesEditor()
	{
		var editor = new EnumRulesEditorViewModel(mappingStore);
		_ = editor.Saved
			.Subscribe(_ => statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				EnumRulesSavedFormat,
				mappingStore.EnumRulesSnapshot.Length)))
			.AddTo(disposables);
		enumRulesEditorRequested.OnNext(editor);
	}

	async ValueTask ImportTemplateAsync(
		TemplateFileRequest request,
		CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(request.FilePath))
		{
			return;
		}

		statusStream.OnNext(null);
		try
		{
			var template = await InstanceTemplateService
				.LoadAsync(request.FilePath, cancellationToken)
				.ConfigureAwait(false);
			mappingStore.ApplyTemplateToInstance(request.InstanceName, template);
			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				TemplateImportedFormat,
				template.TemplateName,
				request.InstanceName));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
		}
	}

	async ValueTask ExportTemplateAsync(
		TemplateFileRequest request,
		CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(request.FilePath))
		{
			return;
		}

		statusStream.OnNext(null);
		var template = mappingStore.GetTemplateForInstance(request.InstanceName);
		if (template is null)
		{
			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				NoTemplateToExportFormat,
				request.InstanceName));
			return;
		}

		try
		{
			await InstanceTemplateService
				.SaveAsync(request.FilePath, template, cancellationToken)
				.ConfigureAwait(false);
			statusStream.OnNext(string.Format(
				CultureInfo.CurrentCulture,
				TemplateExportedFormat,
				template.TemplateName,
				request.FilePath));
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			statusStream.OnNext(ex.Message);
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

			var discoveredStreams = new List<ManagedStreamEntry>();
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
						streamService,
						editHistory,
						mappingStore,
						windowRegistry,
						streamSession,
						signals);

					if (streamsByTarget.TryGetValue(item.Target, out var existingStream))
					{
						item.SyncStreamState(
							existingStream,
							windowRegistry.FindAssignedWindowTitle(existingStream.StreamId));
						discoveredStreams.Add(new ManagedStreamEntry(existingStream, item.Label));
					}

					allItems.Add(item);
					propBuilder.Add(item);
				}

				string instanceName = instance.Name;
				var displayName = mappingStore.MappingsChanged
					.Select(_ => mappingStore.GetInstanceDisplayName(instanceName))
					.ToReadOnlyBindableReactiveProperty(
						mappingStore.GetInstanceDisplayName(instanceName));

				instanceBuilder.Add(new InstanceViewModel(
					instance.InstanceId,
					instance.Name,
					displayName,
					propBuilder.ToImmutable()));
			}

			streamService.SyncSnapshot(snapshot.StreamingEnabled, discoveredStreams);
			streamSession.SetPropertyItems(allItems.ToImmutable());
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
			signals.NotifyHistoryChanged();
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
			signals.NotifyHistoryChanged();
		}
	}
}
