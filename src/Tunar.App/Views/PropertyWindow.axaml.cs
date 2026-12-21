using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using R3;

using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.App.Views;

public partial class PropertyWindow : Window
{
	readonly IPropertyWindowViewModel viewModel = null!;
	readonly CompositeDisposable disposables = [];

	public PropertyWindow()
	{
		InitializeComponent();
	}

	public PropertyWindow(IPropertyWindowViewModel viewModel) : this()
	{
		this.viewModel = viewModel;
		DataContext = viewModel;

		if (App.UseDesignMode)
		{
			Title = Strings.PropertyWindowTitleDesign;
		}

		_ = viewModel.MappingEditorRequested
			.Subscribe(editorVm => Dispatcher.UIThread.Post(() =>
			{
				var dialog = new MappingEditorWindow(editorVm);
				_ = dialog.ShowDialog(this);
			}))
			.AddTo(disposables);

		_ = viewModel.EnumRulesEditorRequested
			.Subscribe(editorVm => Dispatcher.UIThread.Post(() =>
			{
				var dialog = new EnumRulesEditorWindow(editorVm);
				_ = dialog.ShowDialog(this);
			}))
			.AddTo(disposables);

		Closed += (_, _) => disposables.Dispose();
	}

	// FIXME: 历史遗留. 目前对应 `InstanceSetting`
	void OnEditMappingClick(object? sender, RoutedEventArgs e)
	{
		if (sender is Button { DataContext: InstanceViewModel instance })
		{
			viewModel.EditMappingCommand.Execute(instance.Name);
		}
	}

	async void OnImportTemplateClick(object? sender, RoutedEventArgs e)
	{
		if (sender is not Button { DataContext: InstanceViewModel instance })
		{
			return;
		}

		var files = await StorageProvider.OpenFilePickerAsync(
			new FilePickerOpenOptions
			{
				Title = Strings.ImportTemplateTitle,
				AllowMultiple = false,
				FileTypeFilter =
				[
					new FilePickerFileType(Strings.TemplateFileType)
					{
						Patterns = ["*.json"],
					},
				],
			});

		string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
		if (!string.IsNullOrEmpty(path))
		{
			viewModel.ImportTemplateCommand.Execute(
				new TemplateFileRequest(instance.Name, path));
		}
	}

	async void OnExportTemplateClick(object? sender, RoutedEventArgs e)
	{
		if (sender is not Button { DataContext: InstanceViewModel instance })
		{
			return;
		}

		var file = await StorageProvider.SaveFilePickerAsync(
			new FilePickerSaveOptions
			{
				Title = Strings.ExportTemplateTitle,
				SuggestedFileName = Strings.DefaultTemplateName,
				DefaultExtension = "json",
				FileTypeChoices =
				[
					new FilePickerFileType(Strings.TemplateFileType)
					{
						Patterns = ["*.json"],
					},
				],
			});

		string? path = file?.TryGetLocalPath();
		if (!string.IsNullOrEmpty(path))
		{
			viewModel.ExportTemplateCommand.Execute(
				new TemplateFileRequest(instance.Name, path));
		}
	}
}
