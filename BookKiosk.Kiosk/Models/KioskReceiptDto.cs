global using ReceiptDto = BookKiosk.Kiosk.Models.KioskReceiptDto;

using System.Text.Json.Serialization;
using BookKiosk.Application.DTOs.Order;
using BookKiosk.Domain.Enums;

namespace BookKiosk.Kiosk.Models;

public sealed class KioskReceiptDto
{
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime CompletedAt { get; set; }
    public List<ReceiptLineDto> Items { get; set; } = new();
    public decimal SubTotal { get; set; }
    public int? PromotionId { get; set; }
    public string? PromotionName { get; set; }
    public PromotionType? PromotionType { get; set; }
    public decimal DiscountAmount { get; set; }
    public int PointsUsed { get; set; }
    public decimal PointsUsedAmount { get; set; }
    public decimal TotalAmount { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public PaymentMethod PaymentMethod { get; set; }
    public string? EmployeeCode { get; set; }
    public string? EmployeeName { get; set; }

    [JsonIgnore]
    public string EmployeeDisplay => string.Join(" · ",
        new[] { EmployeeName, EmployeeCode }.Where(value => !string.IsNullOrWhiteSpace(value)));
}
