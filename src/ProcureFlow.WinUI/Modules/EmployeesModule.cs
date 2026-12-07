using ProcureFlow.WinUI.Infrastructure;

namespace ProcureFlow.WinUI.Modules;

public class EmployeesModule : ModuleBase
{
    public EmployeesModule(IServiceProvider services) : base(services) { }
    public override string Caption => "EmployeesModule";
    public override string IconKey => Icons.Report;
    public override Task LoadDataAsync() => Task.CompletedTask;
}
