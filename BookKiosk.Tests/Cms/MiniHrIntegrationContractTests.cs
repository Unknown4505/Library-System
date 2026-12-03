using FluentAssertions;

namespace BookKiosk.Tests.Cms;

public sealed class MiniHrIntegrationContractTests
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
        var js=ReadCms("wwwroot","js","mini-hr-live.js");
        js.Should().Contain("setAssignmentHistoryLock(!item.isActive)");
        js.Should().Contain("Phân công lịch sử đã inactive được giữ nguyên và chỉ đọc");
        js.Should().Contain("item.isActive && item.assignedKioskId != null");
        js.Should().NotContain("assignments = assignments.filter");
    }

    [Fact]
    public void Salary_client_forwards_revision_and_disables_stale_pay()
    {
        var js=ReadCms("wwwroot","js","mini-hr-live.js");
        var controller=ReadCms("Controllers","MiniHrController.cs");
        js.Should().Contain("confirmationRevision: selected.confirmationRevision");
        js.Should().Contain("draftsRequiringUpdate.add(selected.salaryPaymentId)");
        js.Should().NotContain("Number(selected.netSalary)");
        controller.Should().Contain("operation is \"finalize\" ? null : body");
    }

    [Fact]
    public void Own_salary_uses_the_same_paginated_contract_and_server_side_filters_as_admin()
    {
        var js=ReadCms("wwwroot","js","mini-hr-live.js");
        var controller=ReadCms("Controllers","MiniHrController.cs");
        js.Should().Contain("const query = { page, pageSize: 10 }");
        js.Should().Contain("const items = data.items;");
        js.Should().NotContain("data.filter(item => item.status === 2");
        controller.Should().Contain("key is \"payMonth\" or \"payYear\" or \"page\" or \"pageSize\"");
        controller.Should().Contain("path + \"/me\"");
    }

    private static string ReadCms(params string[] parts)
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","BookKiosk.CMS"));
        return File.ReadAllText(Path.Combine([root,..parts]));
    }
}
