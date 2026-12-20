using Avalonia.Controls;

using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Resources;

namespace Tunar.App.Views;

public partial class PropertyWindow : Window
{
	public PropertyWindow()
	{
		InitializeComponent();
	}

	public PropertyWindow(IPropertyWindowViewModel viewModel)
	{
		DataContext = viewModel;
		InitializeComponent();

		if (App.UseDesignMode)
		{
			Title = Strings.PropertyWindowTitleDesign;
		}
	}
}
