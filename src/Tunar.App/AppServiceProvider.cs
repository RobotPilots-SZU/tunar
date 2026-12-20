using Jab;

using Tunar.ViewModels;

namespace Tunar.App;

[ServiceProvider]
[Import<ITunarViewModelsModule>]
public partial class AppServiceProvider
{
}
