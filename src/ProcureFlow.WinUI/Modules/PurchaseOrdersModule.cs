using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class PurchaseOrdersModule : ModuleBase
{
    public PurchaseOrdersModule(IServiceProvider services) : base(services) { }
    public override string Caption => "PurchaseOrdersModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
