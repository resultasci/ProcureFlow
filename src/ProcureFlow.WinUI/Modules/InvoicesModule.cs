using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class InvoicesModule : ModuleBase
{
    public InvoicesModule(IServiceProvider services) : base(services) { }
    public override string Caption => "InvoicesModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
