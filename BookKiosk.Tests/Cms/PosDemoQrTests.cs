using BookKiosk.CMS.Controllers;
using BookKiosk.CMS.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BookKiosk.Tests.Cms;

public class PosDemoQrTests
{
    [Fact]
    public void DevelopmentQr_IsRenderedLocallyAsSvg()
    {
        var controller = CreateController(Environments.Development);

        var result = controller.DemoQr("ORD-20261206-0042");

        var svg = result.Should().BeOfType<ContentResult>().Subject;
        svg.ContentType.Should().Be("image/svg+xml");
        svg.Content.Should().Contain("<path fill=\"black\"");
        svg.Content.Should().NotContain("qr.sepay.vn");
        controller.Response.Headers.CacheControl.ToString().Should().Be("no-store");
    }

    [Fact]
    public void DemoQr_IsUnavailableOutsideDevelopment()
    {
        CreateController(Environments.Production).DemoQr("ORD-20261206-0042")
            .Should().BeOfType<NotFoundResult>();
    }

    private static PosController CreateController(string environmentName)
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(environmentName);
        var controller = new PosController(Mock.Of<IPosApi>(),
            new ConfigurationBuilder().Build(), environment.Object, NullLogger<PosController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        return controller;
    }
}
