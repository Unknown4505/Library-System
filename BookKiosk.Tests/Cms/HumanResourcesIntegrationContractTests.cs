using FluentAssertions;

namespace BookKiosk.Tests.Cms;

public sealed class HumanResourcesIntegrationContractTests
{
    [Fact]
    public void Pos_client_uses_backend_policy_and_preserves_legacy_checkout()
    {
        var js=ReadCms("wwwroot","js","pos.js");
        js.Should().Contain("/Pos/AssignmentPolicy");
        js.Should().Contain("typeof policy.data?.strictAssignmentRequired !== 'boolean'");
        js.Should().Contain("if (strictAssignmentRequired === false) return 0;");
        js.Should().Contain("if (assignmentId > 0) payload.assignmentId = assignmentId;");
        js.Should().Contain("hệ thống không tự chuyển sang chế độ tương thích");
    }

    [Fact]
    public void Shift_client_keeps_inactive_history_read_only_in_full_replacement()
    {
        var js=ReadCms("wwwroot","js","work-shifts.js");
        js.Should().Contain("setAssignmentHistoryLock(!item.isActive)");
        js.Should().Contain("Phân công lịch sử đã inactive được giữ nguyên và chỉ đọc");
        js.Should().Contain("item.isActive && item.assignedKioskId != null");
        js.Should().NotContain("assignments = assignments.filter");
    }

    [Fact]
    public void Salary_client_forwards_revision_and_disables_stale_pay()
    {
        var js=ReadCms("wwwroot","js","salary-payments.js");
        var salaryView=ReadCms("Views","SalaryPayments","Index.cshtml");
        var employeeView=ReadCms("Views","Employees","_EmployeeForm.cshtml");
        var controller=ReadCms("Controllers","WorkShiftsController.cs");
        js.Should().Contain("confirmationRevision: selected.confirmationRevision");
        js.Should().Contain("if (error.status === 409)");
        js.Should().NotContain("Number(selected.netSalary)");
        js.Should().Contain("BookKioskMoneyInput?.formatExact(amount)");
        js.Should().NotContain("format(Number(amount))");
        salaryView.Should().Contain("data-money-exact=\"true\"");
        employeeView.Should().Contain("data-money-exact=\"true\"");
        controller.Should().Contain("WriteWorkShiftAsync(HttpMethod.Post, $\"/api/work-shifts/{id}/finalize\", null");
    }

    [Fact]
    public void Hr_mutations_only_require_recovery_after_a_request_was_attempted()
    {
        var shifts=ReadCms("wwwroot","js","work-shifts.js");
        var salary=ReadCms("wwwroot","js","salary-payments.js");

        shifts.Should().Contain("let requestAttempted = false;")
            .And.Contain("if (requestAttempted) markUncertain(error);");
        salary.Should().Contain("let requestAttempted = false;")
            .And.Contain("if (requestAttempted && (!error?.status || error.status >= 500))");
    }

    [Fact]
    public void Historical_assignment_keeps_employee_picker_available_for_reselection()
    {
        var shifts=ReadCms("wwwroot","js","work-shifts.js");

        shifts.Should().Contain("['shift-employee-search', 'shift-employee']")
            .And.Contain("get(id).disabled = assignmentsLocked;");
        shifts.Should().Contain("assignmentsLocked || historyLocked")
            .And.Contain("setAssignmentHistoryLock(!!existing && !existing.isActive)");
    }

    [Fact]
    public void Salary_edit_requires_a_verified_requested_record_and_never_falls_back_to_create()
    {
        var salary=ReadCms("wwwroot","js","salary-payments.js");

        salary.Should().Contain("const isCreatePage = pageMode === 'create';")
            .And.Contain("const isEditPage = pageMode === 'edit';")
            .And.Contain("Number(selected.salaryPaymentId) !== requestedId")
            .And.Contain("const creating = isCreatePage;");
        salary.Should().NotContain("const creating = !selected;");
    }

    [Fact]
    public void Employee_onboarding_uses_safe_account_lookup_and_does_not_keep_password_in_employee_draft()
    {
        var js=ReadCms("wwwroot","js","employees.js");
        var view=ReadCms("Views","Employees","_EmployeeForm.cshtml");
        js.Should().Contain("/Employees/Accounts?");
        js.Should().Contain("/Employees/Accounts/Create");
        js.Should().Contain("userId: selectedAccount?.userId ?? null");
        js.Should().Contain("password: rawValue('account-password')");
        js.Should().Contain("confirmPassword: rawValue('account-confirm-password')");
        js.Should().Contain("get('account-password').value = ''");
        js.Should().Contain("ảnh hưởng quyền xem phiếu lương cá nhân");
        js.Should().Contain("mode === 'edit' ? `/Employees/Edit/${requestedEmployeeId}` : '/Employees/Create'");
        js.Should().Contain("setEditorReady(false)");
        js.Should().Contain("Number(item?.employeeId) !== requestedEmployeeId");
        view.Should().Contain("employee-account-modal");
        view.Should().Contain("employee-load-retry");
        view.Should().Contain("employee-form-fields");
        view.Should().Contain("data-error-for=\"userId\"");
        view.Should().NotContain("employee-account\" class=\"form-control\" type=\"number\"");
    }

    [Fact]
    public void Resource_specific_lists_use_ten_item_pages_and_keep_lookup_pagination()
    {
        var employees=ReadCms("wwwroot","js","employees.js");
        var shifts=ReadCms("wwwroot","js","work-shifts.js");
        var salary=ReadCms("wwwroot","js","salary-payments.js");
        var common=ReadCms("wwwroot","js","hr-common.js");
        var salaryController=ReadCms("Controllers","SalaryPaymentsController.cs");

        employees.Should().Contain("CmsPagination.create");
        shifts.Should().Contain("CmsPagination.create");
        salary.Should().Contain("CmsPagination.create");
        common.Should().Contain("async function lookupAll").And.Contain("const pageSize = 10");
        shifts.Should().Contain("lookupAll('/Employees/Lookup'");
        salary.Should().Contain("lookupAll('/Employees/Lookup'");
        employees.Should().Contain("accountPage, pageSize: 10");
        employees.Should().Contain("data.hasNextPage");
        salary.Should().NotContain("Array.isArray(data)");
        salaryController.Should().Contain("/api/management/search/salary/me");
        salaryController.Should().Contain("query[\"pageSize\"] = \"10\"");
        salaryController.Should().NotContain("+ Request.QueryString");
    }

    [Fact]
    public void Production_cms_uses_resource_specific_hr_components()
    {
        var cmsRoot=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","BookKiosk.CMS"));
        File.Exists(Path.Combine(cmsRoot,"Controllers","MiniHrController.cs")).Should().BeFalse();
        File.Exists(Path.Combine(cmsRoot,"wwwroot","js","mini-hr-live.js")).Should().BeFalse();
        File.Exists(Path.Combine(cmsRoot,"wwwroot","css","mini-hr.css")).Should().BeFalse();
        foreach (var resource in new[] { "Employees", "WorkShifts", "SalaryPayments" })
        {
            File.Exists(Path.Combine(cmsRoot,"Controllers",resource+"Controller.cs")).Should().BeTrue();
            File.Exists(Path.Combine(cmsRoot,"Views",resource,"Index.cshtml")).Should().BeTrue();
        }
    }

    private static string ReadCms(params string[] parts)
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","BookKiosk.CMS"));
        return File.ReadAllText(Path.Combine([root,..parts]));
    }
}
