using System.Net;
using System.Text;
using BookKiosk.CMS.Services;
using FluentAssertions;
using Xunit;

namespace BookKiosk.Tests.Cms;

public sealed class WorkShiftDetailProxyTests
{
    [Fact]
    public async Task Detail_lookup_uses_existing_search_and_matches_the_exact_id_across_pages()
    {
        var routes = new List<string>();
        using var client = new HttpClient(new StubHandler(request =>
        {
            var route = request.RequestUri!.PathAndQuery;
            routes.Add(route);
            return Json(route.Contains("page=1&")
                ? """{"success":true,"code":"SUCCESS","data":{"page":1,"totalPages":2,"items":[{"workShiftId":120}]}}"""
                : """{"success":true,"code":"SUCCESS","data":{"page":2,"totalPages":2,"items":[{"workShiftId":12,"assignments":[]}]}}""");
        })) { BaseAddress = new Uri("http://localhost") };

        var result = await new HumanResourcesApi(client).GetWorkShiftByIdAsync(12, CancellationToken.None);

        result.Status.Should().Be(200);
        result.Data!["workShiftId"]!.GetValue<int>().Should().Be(12);
        routes.Should().Equal(
            "/api/management/search/work-shifts?keyword=12&page=1&pageSize=100",
            "/api/management/search/work-shifts?keyword=12&page=2&pageSize=100");
    }

    [Fact]
    public async Task Detail_lookup_returns_not_found_when_search_has_no_exact_id()
    {
        using var client = new HttpClient(new StubHandler(_ => Json(
            """{"success":true,"code":"SUCCESS","data":{"page":1,"totalPages":1,"items":[{"workShiftId":120}]}}""")))
        { BaseAddress = new Uri("http://localhost") };

        var result = await new HumanResourcesApi(client).GetWorkShiftByIdAsync(12, CancellationToken.None);

        result.Status.Should().Be(404);
        result.Data.Should().BeNull();
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
