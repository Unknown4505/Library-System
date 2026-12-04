using System.Net;
using System.Reflection;
using BookKiosk.CMS.Controllers;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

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
            .Single(candidate => candidate.Name == method)
            .GetCustomAttribute<ValidateAntiForgeryTokenAttribute>()
            .Should().NotBeNull();
    }

    private HttpClient Client(string roles)
    {
        var isolatedFactory = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddDataProtection().UseEphemeralDataProtectionProvider()));
        var client = isolatedFactory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Roles", roles);
        return client;
    }
}
