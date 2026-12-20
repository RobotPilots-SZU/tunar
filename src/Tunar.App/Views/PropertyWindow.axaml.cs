using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.App.Views;

public partial class PropertyWindow : Window
{
	readonly IPropertyWindowViewModel? viewModel;

	public PropertyWindow()
	{
		InitializeComponent();
	}

	public PropertyWindow(IPropertyWindowViewModel viewModel)
	{
		this.viewModel = viewModel;
		DataContext = viewModel;
		InitializeComponent();

		if (App.UseDesignMode)
		{
			Title = Strings.PropertyWindowTitleDesign;
		}
	}

	async void OnImportTemplateClick(object? sender, RoutedEventArgs e)
	{
		if (viewModel is null || sender is not Button { DataContext: InstanceViewModel instance })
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
		if (viewModel is null || sender is not Button { DataContext: InstanceViewModel instance })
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
