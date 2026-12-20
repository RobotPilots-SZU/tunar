using Jab;

using Tunar.ViewModels.Abstractions;
using Tunar.ViewModels.Design;

namespace Tunar.App;

// TODO: wire Jab TunarViewModelsModule after merging viewmodel branch
[ServiceProvider]
[Singleton(typeof(IMainViewModel), typeof(DesignMainViewModel))]
public partial class AppServiceProvider
{
}
