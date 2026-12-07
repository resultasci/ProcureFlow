using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class SuppliersModule : ModuleBase
{
    public SuppliersModule(IServiceProvider services) : base(services) { }
    public override string Caption => "SuppliersModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
