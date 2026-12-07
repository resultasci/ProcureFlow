using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class QuotationsModule : ModuleBase
{
    public QuotationsModule(IServiceProvider services) : base(services) { }
    public override string Caption => "QuotationsModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
