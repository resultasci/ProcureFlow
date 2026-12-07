using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class CategoriesModule : ModuleBase
{
    public CategoriesModule(IServiceProvider services) : base(services) { }
    public override string Caption => "CategoriesModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
