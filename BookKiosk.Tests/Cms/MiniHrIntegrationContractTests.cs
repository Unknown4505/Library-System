using FluentAssertions;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using BookKiosk.CMS.Controllers;
using BookKiosk.CMS.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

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
        js.Should().Contain("const items = data.items;");
        js.Should().NotContain("data.filter(item => item.status === 2");
        js.Should().NotContain("resource === 'salary' && !admin ? null");
        controller.Should().Contain("/api/management/search/salary/me");
        controller.Should().Contain("ownQuery[\"pageSize\"] = \"10\"");
        controller.Should().NotContain("/api/management/search/salary/me\" + Request.QueryString");
    }

    [Theory]
    [InlineData("Manager")]
    [InlineData("Staff")]
    public async Task Own_salary_proxy_preserves_paginated_shape_and_sanitizes_filters(string role)
    {
        var handler = new RecordingHandler();
        var controller = new MiniHrController(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Cms:UseMockApi"] = "false" }).Build())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "42"), new Claim(ClaimTypes.Role, role)], "Test"));
        controller.HttpContext.Request.QueryString = new QueryString("?payMonth=12&payYear=2026&page=2&pageSize=99&status=1&employeeId=999");

        var result = await controller.Read("salary", null,
            new MiniHrApi(new HttpClient(handler) { BaseAddress = new Uri("https://qa.local") }), default);

        var response = result.Should().BeOfType<ObjectResult>().Subject;
        response.StatusCode.Should().Be(200);
        handler.Path.Should().Contain("/api/management/search/salary/me?").And.Contain("payMonth=12").And
            .Contain("payYear=2026").And.Contain("page=2").And.Contain("pageSize=10");
        handler.Path.Should().NotContain("status=").And.NotContain("employeeId=").And.NotContain("pageSize=99");
        JsonSerializer.Serialize(response.Value).Should().Contain("\"items\"").And.Contain("\"totalCount\":12");
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public string Path { get; private set; } = "";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri!.PathAndQuery;
            const string body = """{"success":true,"code":"SUCCESS","data":{"items":[{"salaryPaymentId":11,"status":2}],"page":2,"pageSize":10,"totalCount":12,"totalPages":2,"hasNextPage":false,"hasPreviousPage":true}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    private static string ReadCms(params string[] parts)
    {
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","..","..","..","BookKiosk.CMS"));
        return File.ReadAllText(Path.Combine([root,..parts]));
    }
}
