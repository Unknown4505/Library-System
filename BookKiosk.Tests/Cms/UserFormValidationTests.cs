using BookKiosk.Application.DTOs.Users;
using BookKiosk.CMS.Controllers;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Users;
using BookKiosk.Domain.Enums;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Moq;

namespace BookKiosk.Tests.Cms;

public sealed class UserFormValidationTests
{
    private readonly Mock<ICmsApiClient> _api = new();

    private UsersController CreateController()
    {
        _api.Setup(client => client.GetUsersAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>()))
            .ReturnsAsync(ApiResult<PaginatedResult<UserDto>>.Ok(new PaginatedResult<UserDto>
            {
                Items = [], Page = 1, PageSize = 10, TotalCount = 0, TotalPages = 0
            }));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Cms:UseMockApi"] = "false" })
            .Build();
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?listQuery=%3Fsearch%3Dqa%26page%3D1");
        return new UsersController(_api.Object, configuration)
        {
            ControllerContext = new ControllerContext { HttpContext = context },
            TempData = new TempDataDictionary(context, Mock.Of<ITempDataProvider>())
        };
    }

    [Fact]
    public async Task Create_validation_reopens_modal_with_non_sensitive_draft_only()
    {
        var controller = CreateController();
        var request = new CreateUserDto
        {
            Username = "qa_user",
            FullName = "QA User",
            Password = "weak password",
            Role = UserRole.Manager
        };

        var result = await controller.Create(request, "different password");

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model
            .Should().BeOfType<UserManagementViewModel>().Subject;
        model.ActiveForm.Should().Be("create");
        model.FormUsername.Should().Be("qa_user");
        model.FormFullName.Should().Be("QA User");
        model.FormRole.Should().Be("Manager");
        model.ListReturnUrl.Should().Be("/Users?search=qa&page=1");
        view.ViewData["PaginationPath"].Should().Be("/Users");
        view.ViewData["PaginationQueryString"].Should().Be("?search=qa&page=1");
        typeof(UserManagementViewModel).GetProperties().Select(property => property.Name)
            .Should().NotContain(name => name.Contains("Password", StringComparison.OrdinalIgnoreCase));
        _api.Verify(client => client.CreateUserAsync(It.IsAny<CreateUserDto>()), Times.Never);
    }

    [Fact]
    public async Task Reset_mismatch_reopens_target_modal_without_calling_backend()
    {
        var controller = CreateController();

        var result = await controller.ResetPassword(29, "StrongPassword1", "StrongPassword2");

        var model = result.Should().BeOfType<ViewResult>().Subject.Model
            .Should().BeOfType<UserManagementViewModel>().Subject;
        model.ActiveForm.Should().Be("password");
        model.ActiveUserId.Should().Be(29);
        _api.Verify(client => client.ResetUserPasswordAsync(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void Production_user_forms_share_raw_password_and_confirmation_validation()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var script = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "wwwroot", "js", "user-forms.js"));
        var view = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "Views", "Users", "Index.cshtml"));

        script.Should().Contain("BookKioskValidation?.rawValue(password)");
        script.Should().Contain("confirmed === raw");
        view.Should().Contain("data-user-password-form");
        view.Should().Contain("name=\"confirmPassword\"");
    }
}
