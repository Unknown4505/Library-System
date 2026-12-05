extern alias BackendApi;

using System.Reflection;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Search;
using BookKiosk.Application.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Moq;
using CmsSearchController = BackendApi::BookKiosk.API.Controllers.CmsSearchController;

namespace BookKiosk.Tests.Backend;

public sealed class CatalogReadPolicyTests
{
    [Fact]
    public async Task Active_promotions_endpoint_forces_effective_status_before_search()
    {
        var service = new Mock<ICmsSearchService>();
        PromotionSearchFilter? captured = null;
        service.Setup(x => x.PromotionsAsync(It.IsAny<PromotionSearchFilter>()))
            .Callback<PromotionSearchFilter>(filter => captured = filter)
            .ReturnsAsync(new PaginatedResultDto<PromotionSearchItemDto>());
        var controller = new CmsSearchController(service.Object);

        await controller.ActivePromotions(new PromotionSearchFilter
        {
            Status = PromotionRuntimeStatus.Inactive,
            Page = 2,
            PageSize = 10
        });

        captured.Should().NotBeNull();
        captured!.Status.Should().Be(PromotionRuntimeStatus.Effective);
        captured.Page.Should().Be(2);
        captured.PageSize.Should().Be(10);
    }

    [Fact]
    public void Active_promotions_endpoint_is_limited_to_manager_and_staff()
    {
        RolesOf(nameof(CmsSearchController.ActivePromotions)).Should().Be("Manager,Staff");
    }

    [Fact]
    public void Supplier_search_allows_manager_but_not_staff()
    {
        RolesOf(nameof(CmsSearchController.Suppliers)).Should().Be("Admin,Manager");
    }

    [Fact]
    public void Cms_supplier_routes_are_limited_to_admin_and_manager()
    {
        typeof(BookKiosk.CMS.Controllers.SuppliersController)
            .GetCustomAttribute<AuthorizeAttribute>()?.Roles.Should().Be("Admin,Manager");
    }

    private static string? RolesOf(string methodName) =>
        typeof(CmsSearchController).GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public)!
            .GetCustomAttribute<AuthorizeAttribute>()?.Roles;
}
