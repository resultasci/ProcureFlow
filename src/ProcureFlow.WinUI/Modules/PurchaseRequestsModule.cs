using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class PurchaseRequestsModule : ModuleBase
{
    public PurchaseRequestsModule(IServiceProvider services) : base(services) { }
    public override string Caption => "PurchaseRequestsModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
