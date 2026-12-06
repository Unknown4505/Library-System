using System.Net;
using System.Text;
using System.Text.Json;
using System.Reflection;
using BookKiosk.CMS.Controllers;
using BookKiosk.CMS.Services;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BookKiosk.Tests.Cms;

public sealed class HumanResourcesControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory factory;

    public HumanResourcesControllerTests(CustomWebApplicationFactory factory) => this.factory = factory;

    [Theory]
    [InlineData("/Employees", "Quản lý nhân viên")]
    [InlineData("/WorkShifts", "Quản lý ca làm")]
    [InlineData("/SalaryPayments", "Quản lý bảng lương")]
    public async Task Admin_public_routes_render_resource_specific_views(string route, string heading)
    {
        using var client = Client("Admin");
        using var response = await client.GetAsync(route);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()).Normalize();
        html.Should().Contain(heading.Normalize()).And.Contain("/css/hr.css");
        html.Should().Contain("Nhân viên").And.Contain("Ca làm").And.Contain("Lương");
        html.Should().NotContain("Mini HR");
    }

    [Fact]
    public async Task Staff_can_view_own_salary_but_cannot_manage_employees_or_shifts()
    {
        using var client = Client("Staff");
        (await client.GetAsync("/SalaryPayments")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/Employees")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.GetAsync("/WorkShifts")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(typeof(EmployeesController), "Create")]
    [InlineData(typeof(EmployeesController), "Edit")]
    [InlineData(typeof(EmployeesController), "Status")]
    [InlineData(typeof(EmployeesController), "CreateAccount")]
    [InlineData(typeof(WorkShiftsController), "Create")]
    [InlineData(typeof(WorkShiftsController), "Assignments")]
    [InlineData(typeof(WorkShiftsController), "Finalize")]
    [InlineData(typeof(SalaryPaymentsController), "Create")]
    [InlineData(typeof(SalaryPaymentsController), "Pay")]
    public void All_resource_writes_require_antiforgery(Type controller, string method)
    {
        controller.GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Single(candidate => candidate.Name == method && candidate.GetCustomAttribute<HttpPostAttribute>() is not null)
            .GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()
            .Should().NotBeNull();
    }

    [Theory]
    [InlineData("Admin", "/api/management/search/salary", true)]
    [InlineData("Manager", "/api/management/search/salary/me", false)]
    [InlineData("Staff", "/api/management/search/salary/me", false)]
    public async Task Salary_proxy_returns_contract_page_and_enforces_role_query(string role, string path, bool admin)
    {
        var handler = new SalaryRecordingHandler();
        using var isolatedFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Cms:UseMockApi", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<HumanResourcesApi>();
                services.AddSingleton(new HumanResourcesApi(new HttpClient(handler)
                {
                    BaseAddress = new Uri("https://backend.test")
                }));
            });
        });
        using var client = isolatedFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Roles", role);

        using var response = await client.GetAsync("/SalaryPayments/Data?page=2&pageSize=99&payMonth=12&payYear=2026&status=1&employeeId=99");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        handler.Uri.Should().NotBeNull();
        handler.Uri!.AbsolutePath.Should().Be(path);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(handler.Uri.Query);
        query["page"].ToString().Should().Be("2");
        query["pageSize"].ToString().Should().Be("10");
        query["payMonth"].ToString().Should().Be("12");
        query["payYear"].ToString().Should().Be("2026");
        query.ContainsKey("status").Should().Be(admin);
        query.ContainsKey("employeeId").Should().Be(admin);
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        payload.RootElement.GetProperty("data").GetProperty("items").GetArrayLength().Should().Be(2);
        payload.RootElement.GetProperty("data").GetProperty("totalCount").GetInt32().Should().Be(12);
    }

    private HttpClient Client(string roles)
    {
        var isolatedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDataProtection().UseEphemeralDataProtectionProvider()));
        var client = isolatedFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Roles", roles);
        return client;
    }

    private sealed class SalaryRecordingHandler : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            const string json = """
                {"success":true,"code":"SUCCESS","data":{"items":[
                  {"salaryPaymentId":11,"employeeId":11,"employeeCode":"NV011","employeeName":"Nhân viên 11","employmentTypeSnapshot":1,"payMonth":12,"payYear":2026,"baseSalarySnapshot":150000,"allowanceAmount":0,"deductionAmount":0,"netSalary":150000,"status":2},
                  {"salaryPaymentId":12,"employeeId":12,"employeeCode":"NV012","employeeName":"Nhân viên 12","employmentTypeSnapshot":1,"payMonth":12,"payYear":2026,"baseSalarySnapshot":150000,"allowanceAmount":0,"deductionAmount":0,"netSalary":150000,"status":2}
                ],"page":2,"pageSize":10,"totalCount":12,"totalPages":2,"hasNextPage":false,"hasPreviousPage":true}}
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        }
    }
}
