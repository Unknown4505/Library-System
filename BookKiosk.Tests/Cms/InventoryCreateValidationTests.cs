using BookKiosk.CMS.Controllers;
using BookKiosk.CMS.Models.Catalog;
using BookKiosk.CMS.Models.Common;
using BookKiosk.CMS.Models.Inventory;
using BookKiosk.CMS.Services;
using BookKiosk.CMS.ViewModels.Inventory;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging;
using Moq;

namespace BookKiosk.Tests.Cms;

public sealed class InventoryCreateValidationTests
{
    private readonly Mock<ICmsApiClient> _api = new();

    private InventoryController CreateController()
    {
        var context = new DefaultHttpContext();
        var controller = new InventoryController(_api.Object, Mock.Of<ILogger<InventoryController>>())
        {
            ControllerContext = new ControllerContext { HttpContext = context },
            TempData = new TempDataDictionary(context, Mock.Of<ITempDataProvider>())
        };
        _api.Setup(client => client.GetSuppliersAsync())
            .ReturnsAsync(ApiResult<IEnumerable<SupplierDto>>.Ok([]));
        _api.Setup(client => client.GetBookByIdAsync(12))
            .ReturnsAsync(ApiResult<BookDto>.Ok(new BookDto
            {
                BookId = 12,
                Barcode = "9786040000012",
                Title = "Sách QA",
                Author = "Tác giả QA",
                ImageUrl = "/uploads/qa.jpg",
                StockQuantity = 7
            }));
        return controller;
    }

    private static CreateImportReceiptDto ValidDraft() => new()
    {
        SupplierId = 4,
        Notes = "Giữ ghi chú khi thử lại",
        Items =
        [
            new CreateImportReceiptItemDto { BookId = 12, Quantity = 10, ImportPrice = 150_000m }
        ]
    };

    [Fact]
    public async Task Invalid_model_preserves_complete_draft_without_mutation()
    {
        var controller = CreateController();
        controller.ModelState.AddModelError("Items[0].ImportPrice", "Giá nhập không hợp lệ.");

        var result = await controller.Create(ValidDraft());

        var model = result.Should().BeOfType<ViewResult>().Subject.Model
            .Should().BeOfType<CreateReceiptViewModel>().Subject;
        model.SupplierId.Should().Be(4);
        model.Notes.Should().Be("Giữ ghi chú khi thử lại");
        model.DraftItems.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            BookId = 12,
            Barcode = "9786040000012",
            Title = "Sách QA",
            Author = "Tác giả QA",
            ImageUrl = "/uploads/qa.jpg",
            StockQuantity = 7,
            Quantity = 10,
            ImportPrice = 150_000m
        });
        _api.Verify(client => client.CreateReceiptAsync(It.IsAny<CreateImportReceiptDto>()), Times.Never);
    }

    [Fact]
    public async Task Api_failure_preserves_complete_draft_for_retry()
    {
        var controller = CreateController();
        _api.Setup(client => client.CreateReceiptAsync(It.IsAny<CreateImportReceiptDto>()))
            .ReturnsAsync(ApiResult<int>.Fail("Backend tạm thời từ chối phiếu.", 409));

        var result = await controller.Create(ValidDraft());

        var model = result.Should().BeOfType<ViewResult>().Subject.Model
            .Should().BeOfType<CreateReceiptViewModel>().Subject;
        model.DraftItems.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            BookId = 12,
            Quantity = 10,
            ImportPrice = 150_000m
        }, options => options.ExcludingMissingMembers());
        controller.TempData["Error"].Should().Be("Backend tạm thời từ chối phiếu.");
        _api.Verify(client => client.CreateReceiptAsync(It.Is<CreateImportReceiptDto>(dto =>
            dto.Items.Count == 1 && dto.Items[0].Quantity == 10 && dto.Items[0].ImportPrice == 150_000m)), Times.Once);
    }

    [Fact]
    public void Production_sources_keep_invalid_price_out_of_zero_fallback_and_use_raw_password()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var inventory = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "Views", "Inventory", "Create.cshtml"));
        var employees = File.ReadAllText(Path.Combine(root, "BookKiosk.CMS", "wwwroot", "js", "employees.js"));

        inventory.Should().NotContain("parsed?.valid ? parsed.value : 0");
        inventory.Should().Contain("draftInputState.reject('price', bookId,");
        inventory.Should().Contain("validateDraftInputs()");
        employees.Should().Contain("password: rawValue('account-password')");
        employees.Should().Contain("confirmPassword: rawValue('account-confirm-password')");
    }
}
