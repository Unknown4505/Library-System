namespace BookKiosk.CMS.ViewModels.HR;

public abstract class HumanResourcesPageViewModel
{
    public bool IsLive { get; init; }
}

public sealed class EmployeesPageViewModel : HumanResourcesPageViewModel;

public sealed class WorkShiftsPageViewModel : HumanResourcesPageViewModel;

public sealed class SalaryPaymentsPageViewModel : HumanResourcesPageViewModel
{
    public bool IsAdmin { get; init; }
}

