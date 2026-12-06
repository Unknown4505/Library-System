using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using BookKiosk.CMS.Services;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BookKiosk.Tests.Cms;

public class CmsPosReceiptMappingTests
{
    [Theory]
    [InlineData(null, null, "Khách vãng lai", null)]
    [InlineData(9101, 12, "Thành viên", 12)]
    public async Task PaidReceipt_UsesPersistedMemberAndEarnedPoints(
        int? memberId, int? pointsEarned, string expectedCustomer, int? expectedPoints)
    {
        var body = JsonSerializer.Serialize(new { data = new
        {
            orderId = 42,
            orderCode = "ORD-20261206-0042",
            orderStatus = "Paid",
            memberId,
            memberName = "Tên riêng không in mặc định",
            pointsEarned,
            createdAt = "2026-12-06T08:00:00Z",
            completedAt = "2026-12-06T08:01:00Z",
            totalAmount = 120000,
            items = Array.Empty<object>()
        }});
        using var client = new HttpClient(new StubHandler(body)) { BaseAddress = new Uri("http://localhost") };
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var api = new CmsOrderApi(client, config, NullLogger<CmsOrderApi>.Instance);

        var result = await api.GetOrderReceiptAsync(42);

        result.Success.Should().BeTrue();
        result.Data!.MemberDisplayName.Should().Be(expectedCustomer);
        result.Data.PointsEarned.Should().Be(expectedPoints);
    }

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }
}
