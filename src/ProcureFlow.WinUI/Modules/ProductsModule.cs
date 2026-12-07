using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class ProductsModule : ModuleBase
{
    public ProductsModule(IServiceProvider services) : base(services) { }
    public override string Caption => "ProductsModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
