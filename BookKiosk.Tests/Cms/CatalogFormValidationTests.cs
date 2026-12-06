using BookKiosk.Application.DTOs.Search;
using BookKiosk.CMS.Controllers;
using BookKiosk.CMS.Models.Catalog;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Catalog;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Moq;

namespace BookKiosk.Tests.Cms;

public sealed class CatalogFormValidationTests
{
    private static Mock<IUrlHelper> LocalUrlHelper()
    {
        var url = new Mock<IUrlHelper>();
        url.Setup(helper => helper.IsLocalUrl(It.IsAny<string?>()))
            .Returns<string?>(value => !string.IsNullOrEmpty(value) && value.StartsWith('/') && !value.StartsWith("//"));
        return url;
    }

    private static void SetupListFailure(Mock<ICmsApiClient> api) =>
        api.Setup(client => client.GetAsync<PaginatedResult<CatalogSearchItemDto>>(It.IsAny<string>()))
            .ReturnsAsync(ApiResult<PaginatedResult<CatalogSearchItemDto>>.Fail("QA list unavailable"));

    [Fact]
    public async Task Category_validation_keeps_modal_draft_and_list_query_without_mutation()
    {
        var api = new Mock<ICmsApiClient>();
        SetupListFailure(api);
        var context = new DefaultHttpContext();
        var controller = new CategoriesController(api.Object, Mock.Of<ILogger<CategoriesController>>())
        {
            ControllerContext = new ControllerContext { HttpContext = context },
            TempData = new TempDataDictionary(context, Mock.Of<ITempDataProvider>()),
            Url = LocalUrlHelper().Object
        };

        var result = await controller.Create(new CreateCategoryDto { Name = "   ", Description = "Bản nháp" },
            "/Categories?keyword=van-hoc&page=2&bookCountMin=1");

        var view = result.Should().BeOfType<ViewResult>().Subject;
        view.ViewName.Should().Be("Index");
        var model = view.Model.Should().BeOfType<CatalogSearchViewModel>().Subject;
        model.ActiveForm.Should().Be("create");
        model.FormName.Should().Be("   ");
        model.FormDescription.Should().Be("Bản nháp");
        model.Keyword.Should().Be("van-hoc");
        model.Page.Should().Be(2);
        model.BookCountMin.Should().Be(1);
        view.ViewData["PaginationPath"].Should().Be("/Categories");
        view.ViewData["PaginationQueryString"].Should().Be("?keyword=van-hoc&page=2&bookCountMin=1");
        api.Verify(client => client.CreateCategoryAsync(It.IsAny<CreateCategoryDto>()), Times.Never);
    }

    [Fact]
    public async Task Area_edit_validation_keeps_correct_modal_and_draft_without_mutation()
    {
        var api = new Mock<ICmsApiClient>();
        SetupListFailure(api);
        var context = new DefaultHttpContext();
        var controller = new AreasController(api.Object, Mock.Of<ILogger<AreasController>>())
        {
            ControllerContext = new ControllerContext { HttpContext = context },
            TempData = new TempDataDictionary(context, Mock.Of<ITempDataProvider>()),
            Url = LocalUrlHelper().Object
        };

        var result = await controller.Edit(17, new UpdateAreaDto { Name = "\t" }, "/Areas?hasBooks=true&page=3");

        var view = result.Should().BeOfType<ViewResult>().Subject;
        var model = view.Model
            .Should().BeOfType<CatalogSearchViewModel>().Subject;
        model.ActiveForm.Should().Be("edit");
        model.EditId.Should().Be(17);
        model.FormName.Should().Be("\t");
        model.HasBooks.Should().BeTrue();
        model.Page.Should().Be(3);
        view.ViewData["PaginationPath"].Should().Be("/Areas");
        view.ViewData["PaginationQueryString"].Should().Be("?hasBooks=true&page=3");
        api.Verify(client => client.UpdateAreaAsync(It.IsAny<int>(), It.IsAny<UpdateAreaDto>()), Times.Never);
    }

    [Fact]
    public void Promotion_and_search_sources_cover_required_validation_contracts()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var promotion = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "wwwroot", "js", "promotion-v8-form.js"));
        var advanced = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "wwwroot", "js", "advanced-search.js"));
        var pos = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "wwwroot", "js", "pos.js"));
        var salary = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "wwwroot", "js", "salary-payments.js"));
        var booksView = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "Views", "Books", "Index.cshtml"));
        var inventoryView = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "Views", "Inventory", "Index.cshtml"));

        promotion.Should().Contain("^[A-Z0-9_-]{4,32}$");
        promotion.Should().Contain("Giới hạn theo thành viên yêu cầu bật");
        promotion.Should().Contain("Ngày kết thúc phải sau hoặc cùng ngày bắt đầu");
        promotion.Should().Contain("compareCanonicalIntegers");
        advanced.Should().Contain("form[data-advanced-search-form]");
        advanced.Should().Contain("[data-advanced-search-toggle]");
        advanced.Should().Contain("[\"fromDate\", \"toDate\"]");
        advanced.Should().Contain("bookkiosk:advanced-search-applied");
        advanced.Should().Contain("activePanel.owner?.contains(target)");
        advanced.Should().Contain("target.closest?.(\".flatpickr-calendar\")");
        pos.Should().Contain("pos-search-range");
        pos.Should().Contain("compareCanonicalIntegers");
        salary.Should().Contain("compareCanonicalIntegers(netSalaryMin, netSalaryMax)");
        booksView.Should().Contain("data-money-exact=\"true\"");
        inventoryView.Should().Contain("data-money-exact=\"true\"");
    }
}
