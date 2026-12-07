using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class DepartmentsModule : ModuleBase
{
    public DepartmentsModule(IServiceProvider services) : base(services) { }
    public override string Caption => "DepartmentsModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
