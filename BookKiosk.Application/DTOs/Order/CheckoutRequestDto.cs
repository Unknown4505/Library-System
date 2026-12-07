namespace BookKiosk.Application.DTOs.Order;

public class CheckoutRequestDto
{
    public int? KioskId { get; set; }
    public int? MemberId { get; set; }
    public int PointsToUse { get; set; }
    public string? VoucherCode { get; set; }
    public string? AcceptedQuoteToken { get; set; }
    public List<CheckoutItemDto> Items { get; set; } = new();
}

public class CheckoutItemDto
{
    public int BookId { get; set; }
    public int Quantity { get; set; }
}
