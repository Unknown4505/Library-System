using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Order;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Application.Interfaces.Services;
using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace BookKiosk.Application.Services;

public interface IOrderService
{
    Task<CheckoutResponseDto> CheckoutKioskAsync(CheckoutRequestDto request, string? kioskCredential = null);
    Task<CheckoutPreviewResponseDto> PreviewKioskAsync(CheckoutPreviewRequestDto request);
    Task<CheckoutPreviewResponseDto> PreviewCounterAsync(CheckoutPreviewRequestDto request);
    Task<bool> CancelOrderAsync(int orderId);
    Task<PaymentStatusDto> GetPaymentStatusAsync(int orderId);
    Task<ReceiptDto> GetReceiptAsync(int orderId);

    // POS Counter & Orders CMS
    Task<CounterCheckoutResponseDto> CheckoutCounterAsync(CounterCheckoutRequestDto request, int cashierUserId);
    Task<PosReceiptDto> ConfirmCounterPaymentAsync(int orderId, int cashierUserId);
    Task<bool> CancelCounterOrderAsync(int orderId, int cashierUserId);
    Task<OrderDetailDto> GetOrderDetailAsync(int orderId);
    Task<PaginatedResultDto<OrderListItemDto>> GetOrdersAsync(OrderFilterDto filter);
}

public class OrderService : IOrderService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IOrderRepository _orderRepository;
    private readonly IPromotionRepository _promotionRepository;
    private readonly IMemberRepository _memberRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IConfiguration? _configuration;
    private readonly IEmployeeResponsibilityService? _employeeResponsibilityService;

    public OrderService(
        IUnitOfWork unitOfWork,
        IOrderRepository orderRepository,
        IPromotionRepository promotionRepository,
        IMemberRepository memberRepository,
        IPaymentRepository paymentRepository,
        IConfiguration? configuration = null,
        IEmployeeResponsibilityService? employeeResponsibilityService = null)
    {
        _unitOfWork = unitOfWork;
        _orderRepository = orderRepository;
        _promotionRepository = promotionRepository;
        _memberRepository = memberRepository;
        _paymentRepository = paymentRepository;
        _configuration = configuration;
        _employeeResponsibilityService = employeeResponsibilityService;
    }

    public async Task<CheckoutResponseDto> CheckoutKioskAsync(CheckoutRequestDto request, string? kioskCredential = null)
    {
        if (request.Items == null || !request.Items.Any())
            throw new ArgumentException("Danh sách sản phẩm không được để trống.");

        // A04: Validate BookId trùng lặp trong Items
        var duplicateBookIds = request.Items
            .GroupBy(i => i.BookId)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        if (duplicateBookIds.Any())
        {
            throw new ArgumentException($"Danh sách sản phẩm không được chứa các mã sách trùng lặp (BookId: {string.Join(", ", duplicateBookIds)}). Vui lòng gộp số lượng trước khi đặt hàng.");
        }

        foreach (var item in request.Items)
        {
            if (item.Quantity <= 0)
                throw new ArgumentException($"Số lượng sách (ID: {item.BookId}) phải lớn hơn 0.");
        }

        // D01: Validate điểm sử dụng theo API contract (tối đa 100 điểm, không cho phép số âm hoặc vượt quá 100)
        if (request.PointsToUse < 0 || request.PointsToUse > 100)
        {
            throw new ArgumentException("Số điểm sử dụng phải từ 0 đến 100 điểm.");
        }

        if (request.PointsToUse > 0 && !request.MemberId.HasValue)
        {
            throw new ArgumentException("Cần cung cấp thông tin thành viên để sử dụng điểm.");
        }

        var sortedItems = request.Items.OrderBy(i => i.BookId).ToList();
        var bookIds = sortedItems.Select(i => i.BookId).ToList();

        await _unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var responsibility = _employeeResponsibilityService is null
                ? null
                : await _employeeResponsibilityService.ResolveKioskAsync(request.KioskId, kioskCredential);
            var books = await _orderRepository.GetBooksByIdsAsync(bookIds);

            decimal subTotal = 0;

            foreach (var item in sortedItems)
            {
                if (!books.TryGetValue(item.BookId, out var book))
                    throw new System.Collections.Generic.KeyNotFoundException($"Không tìm thấy sách ID: {item.BookId}");

                if (!book.IsActive)
                    throw new InvalidOperationException($"Sách '{book.Title}' đã ngừng kinh doanh.");

                // Conditional atomic reserve ngay tại DB
                var reserved = await _orderRepository.TryIncreaseReservedQuantityAsync(item.BookId, item.Quantity);
                if (!reserved)
                    throw new InvalidOperationException($"Sách '{book.Title}' đã hết hàng hoặc không đủ số lượng tồn kho khả dụng.");

                subTotal += book.SellingPrice * item.Quantity;
            }

            var activePromotions = await _promotionRepository.GetAllActiveAsync();

            Promotion? selectedPromo = null;
            decimal selectedBenefit = 0m;
            Dictionary<int, decimal> selectedBookDiscounts = new();
            int? selectedTierLevel = null;
            decimal? selectedMinOrderValue = null;
            string? selectedVoucherCode = null;

            var candidatePromotions = new List<(Promotion Promo, decimal Benefit, Dictionary<int, decimal> Discounts)>();
            var cartItems = sortedItems.Select(i => (i.BookId, i.Quantity)).ToList();

            if (!string.IsNullOrWhiteSpace(request.VoucherCode))
            {
                var voucher = await ResolveVoucherAsync(request.VoucherCode, request.MemberId, subTotal);
                selectedPromo = voucher.Promotion!;
                selectedBenefit = voucher.DiscountAmount;
                selectedMinOrderValue = voucher.MinOrderValue;
                selectedVoucherCode = voucher.Code;
            }
            else
            {
                foreach (var promo in activePromotions.Where(p => p.PromotionType != PromotionType.VoucherDiscount))
                {
                    var result = CalculatePromotionBenefit(promo, subTotal, books, cartItems);
                    if (result.TotalBenefit > 0) candidatePromotions.Add((promo, result.TotalBenefit, result.BookDiscountsPerUnit));
                }
                if (candidatePromotions.Count > 0)
                {
                    var best = candidatePromotions.OrderByDescending(c => c.Benefit).ThenBy(c => c.Promo.PromotionId).First();
                    selectedPromo = best.Promo; selectedBenefit = best.Benefit; selectedBookDiscounts = best.Discounts;
                    var result = CalculatePromotionBenefit(best.Promo, subTotal, books, cartItems);
                    selectedTierLevel = result.TierLevel; selectedMinOrderValue = result.MinOrderValue;
                }
            }

            decimal totalAmountWithoutPoints = subTotal - selectedBenefit;
            if (totalAmountWithoutPoints < 0) totalAmountWithoutPoints = 0;

            decimal pointsUsedAmount = 0m;
            if (request.MemberId.HasValue && request.PointsToUse > 0)
            {
                var member = await _memberRepository.GetByIdAsync(request.MemberId.Value);
                if (member == null)
                    throw new System.Collections.Generic.KeyNotFoundException($"Không tìm thấy thành viên ID: {request.MemberId.Value}");

                // D01/D03: Không âm thầm giảm điểm, nếu không đủ điểm khả dụng phải báo lỗi
                if (member.Points < request.PointsToUse)
                    throw new InvalidOperationException($"Thành viên không đủ điểm khả dụng. Số điểm hiện có: {member.Points}, yêu cầu: {request.PointsToUse}.");

                // Quy đổi 1 điểm = 1.000 VNĐ. Số tiền giảm từ điểm không vượt quá giá trị đơn hàng
                decimal requestedPointsDiscount = request.PointsToUse * 1000m;
                if (requestedPointsDiscount > totalAmountWithoutPoints)
                    throw new InvalidOperationException("Số điểm sử dụng vượt quá giá trị thanh toán của đơn hàng.");

                // Giữ điểm nguyên tử tại DB chống race condition 2 đơn cùng member
                var pointsDeducted = await _memberRepository.TryDeductPointsAsync(request.MemberId.Value, request.PointsToUse);
                if (!pointsDeducted)
                    throw new InvalidOperationException("Thành viên không đủ điểm khả dụng để sử dụng.");

                pointsUsedAmount = requestedPointsDiscount;
            }
            else
            {
                request.PointsToUse = 0;
            }

            decimal totalAmount = totalAmountWithoutPoints - pointsUsedAmount;

            // Zero-payable check: TotalAmount <= 0 ném ArgumentException để trả HTTP 400 BAD_REQUEST và rollback kho/điểm
            if (totalAmount <= 0)
            {
                throw new ArgumentException("Tổng tiền thanh toán của đơn hàng sau giảm giá phải lớn hơn 0.");
            }

            var tempOrderCode = $"ORD-{DateTime.UtcNow:yyyyMMdd}-TEMP-{Guid.NewGuid():N}";
            var order = new Order
            {
                OrderCode = tempOrderCode,
                SaleChannel = SaleChannel.Kiosk,
                OrderStatus = OrderStatus.Pending,
                PaymentMethod = PaymentMethod.QR,
                MemberId = request.MemberId,
                KioskId = responsibility?.KioskId ?? request.KioskId,
                EmployeeShiftAssignmentId = responsibility?.AssignmentId,
                EmployeeCodeAtTime = responsibility?.EmployeeCode,
                EmployeeNameAtTime = responsibility?.EmployeeName,
                PromotionId = selectedPromo?.PromotionId,
                PromotionNameAtTime = selectedPromo?.Name,
                PromotionTypeAtTime = selectedPromo?.PromotionType,
                PromotionTierLevelAtTime = selectedTierLevel,
                PromotionMinOrderValueAtTime = selectedMinOrderValue,
                VoucherCodeAtTime = selectedVoucherCode,
                SubTotal = subTotal,
                DiscountAmount = selectedBenefit,
                PointsUsed = request.PointsToUse,
                PointsUsedAmountAtTime = pointsUsedAmount,
                TotalAmount = totalAmount,
            };

            foreach (var item in sortedItems)
            {
                var book = books[item.BookId];
                decimal discountPerUnit = selectedBookDiscounts.TryGetValue(item.BookId, out var disc) ? disc : 0m;
                order.OrderDetails.Add(new OrderDetail
                {
                    BookId = item.BookId,
                    BookTitleAtTime = book.Title,
                    Quantity = item.Quantity,
                    UnitPriceAtTime = book.SellingPrice,
                    DiscountPerUnitAtTime = discountPerUnit,
                    LineTotal = book.SellingPrice * item.Quantity
                });
            }

            await _orderRepository.AddOrderAsync(order);
            await _unitOfWork.SaveChangesAsync(); // SQL Server tự sinh OrderId duy nhất

            // Định dạng OrderCode chuẩn ORD-yyyyMMdd-XXXX dựa trên OrderId để triệt tiêu collision 100%
            order.OrderCode = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{order.OrderId:D4}";

            if (selectedVoucherCode != null)
                await _promotionRepository.AddVoucherRedemptionAsync(new VoucherRedemption
                {
                    PromotionId = selectedPromo!.PromotionId,
                    OrderId = order.OrderId,
                    MemberId = request.MemberId,
                    Status = VoucherRedemptionStatus.Reserved,
                    CreatedAt = DateTime.UtcNow
                });

            // Ghi nhận giao dịch trừ điểm (Points > 0 tuân thủ Check Constraint CK_PointTransactions_Points)
            if (request.MemberId.HasValue && request.PointsToUse > 0)
            {
                await _memberRepository.AddPointTransactionAsync(new PointTransaction
                {
                    MemberId = request.MemberId.Value,
                    OrderId = order.OrderId,
                    Points = request.PointsToUse,
                    Type = PointTransactionType.Redeemed,
                    Description = $"Sử dụng {request.PointsToUse} điểm cho đơn {order.OrderCode}"
                });
            }

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();

            var sepayQrCodeUrl = $"https://qr.sepay.vn/img?acc=0366994409&bank=MB&amount={(int)totalAmount}&des={order.OrderCode}";

            var checkoutItems = sortedItems.Select(item =>
            {
                var book = books[item.BookId];
                decimal discountPerUnit = selectedBookDiscounts.TryGetValue(item.BookId, out var disc) ? disc : 0m;
                decimal lineTotal = book.SellingPrice * item.Quantity;
                decimal lineDiscountAmount = discountPerUnit * item.Quantity;
                decimal netLineTotal = lineTotal - lineDiscountAmount;
                return new CheckoutItemDiscountDto
                {
                    BookId = item.BookId,
                    BookTitle = book.Title,
                    Quantity = item.Quantity,
                    UnitPriceAtTime = book.SellingPrice,
                    DiscountPerUnit = discountPerUnit,
                    LineTotal = lineTotal,
                    LineDiscountAmount = lineDiscountAmount,
                    NetLineTotal = netLineTotal
                };
            }).ToList();

            return new CheckoutResponseDto
            {
                OrderId = order.OrderId,
                OrderCode = order.OrderCode,
                SubTotal = subTotal,
                PromotionId = order.PromotionId,
                PromotionName = order.PromotionNameAtTime,
                PromotionType = order.PromotionTypeAtTime,
                AppliedTierLevel = order.PromotionTierLevelAtTime,
                AppliedMinOrderValue = order.PromotionMinOrderValueAtTime,
                VoucherCodeAtTime = order.VoucherCodeAtTime,
                DiscountAmount = order.DiscountAmount,
                PointsUsedAmount = pointsUsedAmount,
                TotalAmount = totalAmount,
                SepayQrCodeUrl = sepayQrCodeUrl,
                Items = checkoutItems
            };
        }
        catch (Exception)
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public Task<CheckoutPreviewResponseDto> PreviewKioskAsync(CheckoutPreviewRequestDto request) =>
        PreviewAsync(request, autoSelectPromotion: true);

    public Task<CheckoutPreviewResponseDto> PreviewCounterAsync(CheckoutPreviewRequestDto request) =>
        PreviewAsync(request, autoSelectPromotion: false);

    private async Task<CheckoutPreviewResponseDto> PreviewAsync(CheckoutPreviewRequestDto request, bool autoSelectPromotion)
    {
        if (request.Items == null || request.Items.Count == 0)
            throw new ArgumentException("Danh sách sản phẩm không được để trống.");
        if (request.Items.GroupBy(x => x.BookId).Any(x => x.Count() > 1) || request.Items.Any(x => x.Quantity <= 0))
            throw new ArgumentException("Danh sách sản phẩm hoặc số lượng không hợp lệ.");
        if (request.PointsToUse is < 0 or > 100)
            throw new ArgumentException("Số điểm sử dụng phải từ 0 đến 100 điểm.");
        if (request.PointsToUse > 0 && !request.MemberId.HasValue)
            throw new ArgumentException("Cần cung cấp thông tin thành viên để sử dụng điểm.");
        if (request.PromotionId.HasValue && !string.IsNullOrWhiteSpace(request.VoucherCode))
            throw new ArgumentException("Không được gửi đồng thời PromotionId và VoucherCode.");

        var items = request.Items.OrderBy(x => x.BookId).ToList();
        var books = await _orderRepository.GetBooksByIdsAsync(items.Select(x => x.BookId).ToList());
        decimal subTotal = 0m;
        foreach (var item in items)
        {
            if (!books.TryGetValue(item.BookId, out var book))
                throw new KeyNotFoundException($"Không tìm thấy sách ID: {item.BookId}");
            if (!book.IsActive) throw new InvalidOperationException($"Sách '{book.Title}' đã ngừng kinh doanh.");
            if (book.StockQuantity - book.ReservedQuantity < item.Quantity)
                throw new InvalidOperationException($"Sách '{book.Title}' không đủ tồn kho khả dụng.");
            subTotal += book.SellingPrice * item.Quantity;
        }

        Promotion? promotion = null;
        PromotionBenefit benefit = new(0m, new());
        bool? voucherValid = null;
        if (!string.IsNullOrWhiteSpace(request.VoucherCode))
        {
            var voucher = await ResolveVoucherAsync(request.VoucherCode, request.MemberId, subTotal, forUpdate: false);
            promotion = voucher.Promotion;
            benefit = new(voucher.DiscountAmount, new(), null, voucher.MinOrderValue);
            voucherValid = true;
        }
        else if (request.PromotionId.HasValue)
        {
            promotion = await _promotionRepository.GetByIdAsync(request.PromotionId.Value)
                ?? throw new ArgumentException("Chương trình khuyến mãi không tồn tại.");
            if (promotion.PromotionType == PromotionType.VoucherDiscount)
                throw new ArgumentException("Voucher phải được áp dụng bằng VoucherCode.");
            benefit = CalculatePromotionBenefit(promotion, subTotal, books, items.Select(x => (x.BookId, x.Quantity)));
            if (benefit.TotalBenefit <= 0) throw new ArgumentException("Đơn hàng chưa đủ điều kiện áp dụng chương trình khuyến mãi.");
        }
        else if (autoSelectPromotion)
        {
            var candidates = (await _promotionRepository.GetAllActiveAsync())
                .Where(x => x.PromotionType != PromotionType.VoucherDiscount)
                .Select(x => (Promotion: x, Benefit: CalculatePromotionBenefit(x, subTotal, books, items.Select(i => (i.BookId, i.Quantity)))))
                .Where(x => x.Benefit.TotalBenefit > 0)
                .OrderByDescending(x => x.Benefit.TotalBenefit)
                .ThenBy(x => x.Promotion.PromotionId)
                .FirstOrDefault();
            promotion = candidates.Promotion;
            if (promotion != null) benefit = candidates.Benefit;
        }

        decimal pointsAmount = 0m;
        if (request.PointsToUse > 0 && request.MemberId.HasValue)
        {
            var member = await _memberRepository.GetByIdAsync(request.MemberId.Value)
                ?? throw new KeyNotFoundException("Không tìm thấy thông tin thành viên.");
            if (member.Points < request.PointsToUse) throw new InvalidOperationException("Thành viên không đủ điểm khả dụng.");
            pointsAmount = request.PointsToUse * 1000m;
        }
        var total = subTotal - benefit.TotalBenefit - pointsAmount;
        if (total <= 0) throw new ArgumentException("Tổng tiền thanh toán sau giảm giá phải lớn hơn 0.");

        PromotionOrderDiscountTier? nextTier = null;
        if (promotion?.PromotionType == PromotionType.OrderDiscount)
            nextTier = promotion.OrderDiscountTiers.Where(x => x.MinOrderValue > subTotal).OrderBy(x => x.MinOrderValue).FirstOrDefault();

        return new CheckoutPreviewResponseDto
        {
            SubTotal = subTotal,
            PromotionId = promotion?.PromotionId,
            PromotionName = promotion?.Name,
            PromotionType = promotion?.PromotionType,
            AppliedTierLevel = benefit.TierLevel,
            AppliedMinOrderValue = benefit.MinOrderValue,
            DiscountAmount = benefit.TotalBenefit,
            PointsUsedAmount = pointsAmount,
            TotalAmount = total,
            NextTierMinOrderValue = nextTier?.MinOrderValue,
            RemainingAmountToNextTier = nextTier == null ? null : nextTier.MinOrderValue - subTotal,
            VoucherValid = voucherValid
        };
    }

    public async Task<bool> CancelOrderAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null) throw new System.Collections.Generic.KeyNotFoundException("Không tìm thấy đơn hàng.");
        
        if (order.OrderStatus != OrderStatus.Pending)
            throw new InvalidOperationException("Đơn hàng không ở trạng thái chờ thanh toán để hủy.");

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var transitioned = await _orderRepository.TryTransitionOrderStatusAsync(orderId, OrderStatus.Pending, OrderStatus.Cancelled);
            if (!transitioned)
                throw new InvalidOperationException("Đơn hàng đã được thanh toán hoặc đã bị hủy bởi tiến trình khác.");

            await _promotionRepository.TransitionVoucherRedemptionAsync(orderId,
                VoucherRedemptionStatus.Reserved, VoucherRedemptionStatus.Released, DateTime.UtcNow);

            // Nhả lại sách (trừ đi phần đã Reserved)
            foreach (var detail in order.OrderDetails)
            {
                await _orderRepository.IncreaseReservedQuantityAsync(detail.BookId, -detail.Quantity);
            }

            // Hoàn lại điểm thành viên nếu đơn hàng có sử dụng điểm
            if (order.MemberId.HasValue && order.PointsUsed > 0)
            {
                await _memberRepository.AddPointsAsync(order.MemberId.Value, order.PointsUsed);
                await _memberRepository.AddPointTransactionAsync(new PointTransaction
                {
                    MemberId = order.MemberId.Value,
                    OrderId = order.OrderId,
                    Points = order.PointsUsed, // Luôn dương theo constraint
                    Type = PointTransactionType.Earned,
                    Description = $"Hoàn {order.PointsUsed} điểm do đơn hàng {order.OrderCode} bị hủy"
                });
            }

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();
            return true;
        }
        catch (Exception)
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<PaymentStatusDto> GetPaymentStatusAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null) throw new System.Collections.Generic.KeyNotFoundException("Không tìm thấy đơn hàng.");
        
        return new PaymentStatusDto
        {
            OrderId = order.OrderId,
            OrderCode = order.OrderCode,
            Status = order.OrderStatus.ToString()
        };
    }

    public async Task<ReceiptDto> GetReceiptAsync(int orderId)
    {
        var order = await _orderRepository.GetReceiptOrderByIdAsync(orderId);
        if (order == null)
            throw new System.Collections.Generic.KeyNotFoundException("Không tìm thấy đơn hàng.");

        if (order.OrderStatus != OrderStatus.Paid || !order.CompletedAt.HasValue)
            throw new InvalidOperationException("Đơn hàng chưa hoàn tất thanh toán hoặc đã bị hủy.");

        string? promotionName = null;
        PromotionType? promotionType = null;

        if (!string.IsNullOrWhiteSpace(order.PromotionNameAtTime))
        {
            promotionName = order.PromotionNameAtTime;
            promotionType = order.PromotionTypeAtTime;
        }
        else if (order.PromotionId.HasValue || order.DiscountAmount > 0)
        {
            promotionName = order.Promotion?.Name ?? "Khuyến mãi";
            promotionType = order.Promotion?.PromotionType;
        }

        decimal pointsUsedAmount = order.PointsUsedAmountAtTime ?? (order.PointsUsed * 1000m);

        return new ReceiptDto
        {
            OrderId = order.OrderId,
            OrderCode = order.OrderCode,
            CreatedAt = order.CreatedAt,
            CompletedAt = order.CompletedAt.Value,
            EmployeeCode = order.EmployeeCodeAtTime,
            EmployeeName = order.EmployeeNameAtTime,
            SubTotal = order.SubTotal,
            PromotionId = order.PromotionId,
            PromotionName = promotionName,
            PromotionType = promotionType,
            AppliedTierLevel = order.PromotionTierLevelAtTime,
            AppliedMinOrderValue = order.PromotionMinOrderValueAtTime,
            VoucherCodeAtTime = order.VoucherCodeAtTime,
            DiscountAmount = order.DiscountAmount,
            PointsUsed = order.PointsUsed,
            PointsUsedAmount = pointsUsedAmount,
            TotalAmount = order.TotalAmount,
            PaymentMethod = order.PaymentMethod,
            Items = order.OrderDetails.Select(od =>
            {
                var bookTitle = !string.IsNullOrWhiteSpace(od.BookTitleAtTime)
                    ? od.BookTitleAtTime
                    : (od.Book?.Title ?? $"Book #{od.BookId}");

                var lineDiscount = od.DiscountPerUnitAtTime * od.Quantity;
                return new ReceiptLineDto
                {
                    BookId = od.BookId,
                    BookTitle = bookTitle,
                    Quantity = od.Quantity,
                    UnitPriceAtTime = od.UnitPriceAtTime,
                    DiscountPerUnit = od.DiscountPerUnitAtTime,
                    LineTotal = od.LineTotal,
                    LineDiscountAmount = lineDiscount,
                    NetLineTotal = od.LineTotal - lineDiscount
                };
            }).ToList()
        };
    }

    public async Task<CounterCheckoutResponseDto> CheckoutCounterAsync(CounterCheckoutRequestDto request, int cashierUserId)
    {
        if (request.Items == null || !request.Items.Any())
            throw new ArgumentException("Danh sách sản phẩm không được để trống.");

        var duplicateBookIds = request.Items
            .GroupBy(i => i.BookId)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        if (duplicateBookIds.Any())
        {
            throw new ArgumentException($"Danh sách sản phẩm không được chứa các mã sách trùng lặp (BookId: {string.Join(", ", duplicateBookIds)}). Vui lòng gộp số lượng trước khi tạo đơn.");
        }

        foreach (var item in request.Items)
        {
            if (item.Quantity <= 0)
                throw new ArgumentException($"Số lượng sách (ID: {item.BookId}) phải lớn hơn 0.");
        }

        if (request.PointsToUse < 0 || request.PointsToUse > 100)
        {
            throw new ArgumentException("Số điểm sử dụng phải từ 0 đến 100 điểm.");
        }

        if (request.PointsToUse > 0 && !request.MemberId.HasValue)
        {
            throw new ArgumentException("Cần cung cấp thông tin thành viên để sử dụng điểm.");
        }

        if (request.PromotionId.HasValue && request.PromotionId.Value <= 0)
        {
            throw new ArgumentException("Mã chương trình khuyến mãi không hợp lệ.");
        }
        if (request.PromotionId.HasValue && !string.IsNullOrWhiteSpace(request.VoucherCode))
            throw new ArgumentException("Không được gửi đồng thời PromotionId và VoucherCode.");

        var sortedItems = request.Items.OrderBy(i => i.BookId).ToList();
        var bookIds = sortedItems.Select(i => i.BookId).ToList();

        var paymentMethod = string.Equals(request.PaymentMethod, "QR", StringComparison.OrdinalIgnoreCase)
            ? PaymentMethod.QR
            : PaymentMethod.Cash;

        await _unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            Member? member = null;
            if (request.MemberId.HasValue)
            {
                if (request.MemberId.Value <= 0)
                    throw new ArgumentException("Mã thành viên không hợp lệ.");
                member = await _memberRepository.GetByIdAsync(request.MemberId.Value);
                if (member == null)
                    throw new System.Collections.Generic.KeyNotFoundException("Không tìm thấy thông tin thành viên.");
            }

            var responsibility = _employeeResponsibilityService is null
                ? null
                : await _employeeResponsibilityService.ResolvePosAsync(request.AssignmentId);
            var books = await _orderRepository.GetBooksByIdsAsync(bookIds);

            decimal subTotal = 0;

            foreach (var item in sortedItems)
            {
                if (!books.TryGetValue(item.BookId, out var book))
                    throw new System.Collections.Generic.KeyNotFoundException($"Không tìm thấy sách ID: {item.BookId}");

                if (!book.IsActive)
                    throw new InvalidOperationException($"Sách '{book.Title}' đã ngừng kinh doanh.");

                var reserved = await _orderRepository.TryIncreaseReservedQuantityAsync(item.BookId, item.Quantity);
                if (!reserved)
                    throw new InvalidOperationException($"Sách '{book.Title}' đã hết hàng hoặc không đủ số lượng tồn kho khả dụng.");

                var lineTotal = book.SellingPrice * item.Quantity;
                subTotal += lineTotal;
            }

            Promotion? appliedPromo = null;
            decimal appliedDiscountAmount = 0m;
            Dictionary<int, decimal> appliedBookDiscounts = new();
            int? appliedTierLevel = null;
            decimal? appliedMinOrderValue = null;
            string? appliedVoucherCode = null;

            var cartItems = sortedItems.Select(i => (i.BookId, i.Quantity)).ToList();

            if (!string.IsNullOrWhiteSpace(request.VoucherCode))
            {
                var voucher = await ResolveVoucherAsync(request.VoucherCode, request.MemberId, subTotal);
                appliedPromo = voucher.Promotion;
                appliedDiscountAmount = voucher.DiscountAmount;
                appliedMinOrderValue = voucher.MinOrderValue;
                appliedVoucherCode = voucher.Code;
            }
            else if (request.PromotionId.HasValue)
            {
                var promo = await _promotionRepository.GetByIdAsync(request.PromotionId.Value);
                if (promo == null || !promo.IsActive)
                {
                    throw new ArgumentException("Chương trình khuyến mãi không tồn tại hoặc đã ngừng hoạt động.");
                }
                if (promo.PromotionType == PromotionType.VoucherDiscount)
                    throw new ArgumentException("Voucher phải được áp dụng bằng VoucherCode, không phải PromotionId.");

                var now = DateTime.UtcNow;
                if (promo.StartDate > now || promo.EndDate < now)
                {
                    throw new ArgumentException("Chương trình khuyến mãi đã hết hạn hoặc chưa tới thời gian áp dụng.");
                }

                var benefit = CalculatePromotionBenefit(promo, subTotal, books, cartItems);
                if (benefit.TotalBenefit <= 0)
                {
                    throw new ArgumentException("Đơn hàng không đủ điều kiện áp dụng chương trình khuyến mãi đã chọn.");
                }

                appliedPromo = promo;
                appliedDiscountAmount = benefit.TotalBenefit;
                appliedBookDiscounts = benefit.BookDiscountsPerUnit;
                appliedTierLevel = benefit.TierLevel;
                appliedMinOrderValue = benefit.MinOrderValue;
            }

            decimal totalAmountWithoutPoints = subTotal - appliedDiscountAmount;
            if (totalAmountWithoutPoints < 0) totalAmountWithoutPoints = 0;

            decimal pointsUsedAmount = 0m;
            if (request.PointsToUse > 0 && request.MemberId.HasValue)
            {
                if (member!.Points < request.PointsToUse)
                    throw new InvalidOperationException("Thành viên không đủ số điểm để sử dụng.");

                decimal requestedPointsDiscount = request.PointsToUse * 1000m;
                if (requestedPointsDiscount > totalAmountWithoutPoints)
                    throw new InvalidOperationException("Số điểm sử dụng vượt quá giá trị thanh toán của đơn hàng.");

                var deducted = await _memberRepository.TryDeductPointsAsync(member.MemberId, request.PointsToUse);
                if (!deducted)
                    throw new InvalidOperationException("Thành viên không đủ số điểm để sử dụng.");

                pointsUsedAmount = requestedPointsDiscount;
            }
            else
            {
                request.PointsToUse = 0;
            }

            decimal totalAmount = totalAmountWithoutPoints - pointsUsedAmount;

            // Zero-payable check: TotalAmount <= 0 ném ArgumentException để trả HTTP 400 BAD_REQUEST và rollback kho/điểm
            if (totalAmount <= 0)
            {
                throw new ArgumentException("Tổng tiền thanh toán của đơn hàng sau giảm giá phải lớn hơn 0.");
            }

            var order = new Order
            {
                SaleChannel = SaleChannel.Counter,
                OrderStatus = OrderStatus.Pending,
                PaymentMethod = paymentMethod,
                SubTotal = subTotal,
                PromotionId = appliedPromo?.PromotionId,
                PromotionNameAtTime = appliedPromo?.Name,
                PromotionTypeAtTime = appliedPromo?.PromotionType,
                PromotionTierLevelAtTime = appliedTierLevel,
                PromotionMinOrderValueAtTime = appliedMinOrderValue,
                VoucherCodeAtTime = appliedVoucherCode,
                DiscountAmount = appliedDiscountAmount,
                PointsUsed = request.PointsToUse,
                PointsUsedAmountAtTime = pointsUsedAmount,
                TotalAmount = totalAmount,
                MemberId = request.MemberId,
                UserId = cashierUserId > 0 ? cashierUserId : null,
                EmployeeShiftAssignmentId = responsibility?.AssignmentId,
                EmployeeCodeAtTime = responsibility?.EmployeeCode,
                EmployeeNameAtTime = responsibility?.EmployeeName,
                CreatedAt = DateTime.UtcNow
            };

            await _orderRepository.AddOrderAsync(order);
            await _unitOfWork.SaveChangesAsync();

            order.OrderCode = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{order.OrderId:D4}";

            if (appliedVoucherCode != null)
                await _promotionRepository.AddVoucherRedemptionAsync(new VoucherRedemption
                {
                    PromotionId = appliedPromo!.PromotionId,
                    OrderId = order.OrderId,
                    MemberId = request.MemberId,
                    Status = VoucherRedemptionStatus.Reserved,
                    CreatedAt = DateTime.UtcNow
                });

            if (request.MemberId.HasValue && request.PointsToUse > 0)
            {
                await _memberRepository.AddPointTransactionAsync(new PointTransaction
                {
                    MemberId = request.MemberId.Value,
                    OrderId = order.OrderId,
                    Points = request.PointsToUse,
                    Type = PointTransactionType.Redeemed,
                    Description = $"Sử dụng {request.PointsToUse} điểm cho đơn {order.OrderCode}"
                });
            }

            var orderItemDtos = new List<CounterOrderItemDto>();

            foreach (var item in sortedItems)
            {
                var book = books[item.BookId];
                decimal discountPerUnit = appliedBookDiscounts.TryGetValue(item.BookId, out var disc) ? disc : 0m;
                decimal lineTotal = book.SellingPrice * item.Quantity;
                decimal lineDiscount = discountPerUnit * item.Quantity;
                decimal netLine = lineTotal - lineDiscount;

                order.OrderDetails.Add(new OrderDetail
                {
                    OrderId = order.OrderId,
                    BookId = item.BookId,
                    BookTitleAtTime = book.Title,
                    Quantity = item.Quantity,
                    UnitPriceAtTime = book.SellingPrice,
                    DiscountPerUnitAtTime = discountPerUnit,
                    LineTotal = lineTotal
                });

                orderItemDtos.Add(new CounterOrderItemDto
                {
                    BookId = item.BookId,
                    Title = book.Title,
                    BookTitle = book.Title,
                    Quantity = item.Quantity,
                    UnitPriceAtTime = book.SellingPrice,
                    DiscountPerUnit = discountPerUnit,
                    LineTotal = lineTotal,
                    LineDiscountAmount = lineDiscount,
                    NetLineTotal = netLine
                });
            }

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();

            DateTime? expiresAt = null;
            string? sepayQrUrl = null;
            if (paymentMethod == PaymentMethod.QR)
            {
                int timeoutMinutes = 4;
                if (_configuration?["OrderSettings:OrderTimeoutMinutes"] != null &&
                    int.TryParse(_configuration["OrderSettings:OrderTimeoutMinutes"], out var parsedTimeout))
                {
                    timeoutMinutes = parsedTimeout;
                }
                expiresAt = order.CreatedAt.AddMinutes(timeoutMinutes);
                var accountNumber = _configuration?["SePay:AccountNumber"] ?? "0366994409";
                var bankCode = _configuration?["SePay:BankCode"] ?? _configuration?["SePay:BankName"] ?? "MB";
                sepayQrUrl = $"https://qr.sepay.vn/img?acc={accountNumber}&bank={bankCode}&amount={(long)order.TotalAmount}&des={order.OrderCode}";
            }

            return new CounterCheckoutResponseDto
            {
                OrderId = order.OrderId,
                OrderCode = order.OrderCode,
                OrderStatus = order.OrderStatus,
                SubTotal = order.SubTotal,
                PromotionId = order.PromotionId,
                PromotionName = order.PromotionNameAtTime,
                PromotionType = order.PromotionTypeAtTime,
                AppliedTierLevel = order.PromotionTierLevelAtTime,
                AppliedMinOrderValue = order.PromotionMinOrderValueAtTime,
                VoucherCodeAtTime = order.VoucherCodeAtTime,
                DiscountAmount = order.DiscountAmount,
                PointsUsed = order.PointsUsed,
                PointsUsedAmount = pointsUsedAmount,
                TotalAmount = order.TotalAmount,
                SepayQrCodeUrl = sepayQrUrl,
                ExpiresAt = expiresAt,
                CreatedAt = order.CreatedAt,
                ServerTime = DateTime.UtcNow,
                RemainingSeconds = expiresAt.HasValue ? Math.Max(0, (int)(expiresAt.Value - DateTime.UtcNow).TotalSeconds) : null,
                Items = orderItemDtos
            };
        }
        catch (Exception)
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<PosReceiptDto> ConfirmCounterPaymentAsync(int orderId, int cashierUserId)
    {
        var order = await _orderRepository.GetOrderDetailWithRelationsAsync(orderId);
        if (order == null)
            throw new System.Collections.Generic.KeyNotFoundException("Không tìm thấy thông tin đơn hàng.");

        if (order.SaleChannel != SaleChannel.Counter)
            throw new InvalidOperationException("Chỉ cho phép xác nhận thanh toán tiền mặt cho đơn hàng tại quầy thu ngân.");

        if (order.TotalAmount <= 0)
            throw new InvalidOperationException("Đơn hàng có tổng tiền không hợp lệ, không thể xác nhận thanh toán.");

        // Idempotency: nếu đơn đã Paid, trả về hóa đơn hiện tại
        if (order.OrderStatus == OrderStatus.Paid && order.CompletedAt.HasValue)
        {
            return await BuildPaidPosReceiptAsync(order);
        }

        // Chặn thẳng đơn QR tại luồng thanh toán tiền mặt
        if (order.PaymentMethod == PaymentMethod.QR)
        {
            if (order.OrderStatus != OrderStatus.Paid)
            {
                throw new InvalidOperationException("Đơn hàng thanh toán bằng mã QR chưa hoàn tất thanh toán qua hệ thống. Không thể chốt thanh toán tiền mặt tại quầy.");
            }
            return await BuildPaidPosReceiptAsync(order);
        }

        if (order.OrderStatus == OrderStatus.Cancelled)
            throw new InvalidOperationException("Không thể xác nhận thanh toán cho đơn hàng đã bị hủy.");

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var completedAt = DateTime.UtcNow;
            var transitioned = await _orderRepository.TryPayOrderAsync(orderId, order.TotalAmount, completedAt);
            if (!transitioned)
            {
                await _unitOfWork.RollbackAsync();
                var checkOrder = await _orderRepository.GetOrderDetailWithRelationsAsync(orderId);
                if (checkOrder?.OrderStatus == OrderStatus.Paid)
                {
                    return await BuildPaidPosReceiptAsync(checkOrder);
                }
                throw new InvalidOperationException("Xác nhận thanh toán thất bại do trạng thái đơn hàng đã thay đổi.");
            }

            await _promotionRepository.TransitionVoucherRedemptionAsync(orderId,
                VoucherRedemptionStatus.Reserved, VoucherRedemptionStatus.Redeemed, DateTime.UtcNow);

            foreach (var item in order.OrderDetails)
            {
                await _orderRepository.DecreaseStockAndReservedQuantityAsync(item.BookId, item.Quantity);
            }

            if (order.MemberId.HasValue && order.TotalAmount >= 10000)
            {
                var pointsEarned = (int)(order.TotalAmount / 10000);
                if (pointsEarned > 0)
                {
                    await _memberRepository.AddPointsAsync(order.MemberId.Value, pointsEarned);
                    await _memberRepository.AddPointTransactionAsync(new PointTransaction
                    {
                        MemberId = order.MemberId.Value,
                        OrderId = order.OrderId,
                        Points = pointsEarned,
                        Type = PointTransactionType.Earned,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            var payment = new PaymentTransaction
            {
                OrderId = order.OrderId,
                Gateway = "Cash",
                Amount = order.TotalAmount,
                ReferenceCode = $"CASH-{order.OrderCode}",
                CreatedAt = DateTime.UtcNow
            };

            await _paymentRepository.AddTransactionAsync(payment);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();

            order.OrderStatus = OrderStatus.Paid;
            order.CompletedAt = completedAt;

            return await BuildPaidPosReceiptAsync(order);
        }
        catch (Exception)
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<bool> CancelCounterOrderAsync(int orderId, int cashierUserId)
    {
        var order = await _orderRepository.GetOrderByIdAsync(orderId);
        if (order == null)
            throw new System.Collections.Generic.KeyNotFoundException("Không tìm thấy thông tin đơn hàng.");

        if (order.SaleChannel != SaleChannel.Counter)
            throw new InvalidOperationException("Chỉ cho phép hủy đơn hàng tại quầy thu ngân.");

        if (order.OrderStatus == OrderStatus.Paid)
            throw new InvalidOperationException("Không thể hủy đơn hàng đã hoàn tất thanh toán.");

        if (order.OrderStatus == OrderStatus.Cancelled)
            return true;

        await _unitOfWork.BeginTransactionAsync();
        try
        {
            var transitioned = await _orderRepository.TryTransitionOrderStatusAsync(orderId, OrderStatus.Pending, OrderStatus.Cancelled);
            if (!transitioned)
            {
                var checkOrder = await _orderRepository.GetOrderByCodeNoTrackingAsync(order.OrderCode);
                if (checkOrder?.OrderStatus == OrderStatus.Paid)
                    throw new InvalidOperationException("Không thể hủy đơn hàng đã hoàn tất thanh toán.");
                return true;
            }

            await _promotionRepository.TransitionVoucherRedemptionAsync(orderId,
                VoucherRedemptionStatus.Reserved, VoucherRedemptionStatus.Released, DateTime.UtcNow);

            foreach (var item in order.OrderDetails)
            {
                await _orderRepository.ReleaseReservedQuantityAsync(item.BookId, item.Quantity);
            }

            if (order.MemberId.HasValue && order.PointsUsed > 0)
            {
                await _memberRepository.AddPointsAsync(order.MemberId.Value, order.PointsUsed);
                await _memberRepository.AddPointTransactionAsync(new PointTransaction
                {
                    MemberId = order.MemberId.Value,
                    OrderId = order.OrderId,
                    Points = order.PointsUsed,
                    Type = PointTransactionType.Earned,
                    Description = $"Hoàn {order.PointsUsed} điểm do đơn hàng {order.OrderCode} bị hủy"
                });
            }

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();
            return true;
        }
        catch (Exception)
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<OrderDetailDto> GetOrderDetailAsync(int orderId)
    {
        var order = await _orderRepository.GetOrderDetailWithRelationsAsync(orderId);
        if (order == null)
            throw new System.Collections.Generic.KeyNotFoundException("Không tìm thấy thông tin đơn hàng.");

        var pointsEarned = order.OrderStatus == OrderStatus.Paid && order.MemberId.HasValue
            ? await _memberRepository.GetEarnedPointsForOrderAsync(orderId)
            : 0;

        string? promotionName = null;
        if (!string.IsNullOrWhiteSpace(order.PromotionNameAtTime))
        {
            promotionName = order.PromotionNameAtTime;
        }
        else if (order.PromotionId.HasValue || order.DiscountAmount > 0)
        {
            promotionName = order.Promotion?.Name ?? "Khuyến mãi";
        }

        return new OrderDetailDto
        {
            OrderId = order.OrderId,
            OrderCode = order.OrderCode,
            CreatedAt = order.CreatedAt,
            CompletedAt = order.CompletedAt,
            SaleChannel = order.SaleChannel,
            OrderStatus = order.OrderStatus,
            PaymentMethod = order.PaymentMethod,
            SubTotal = order.SubTotal,
            PromotionId = order.PromotionId,
            DiscountAmount = order.DiscountAmount,
            PromotionName = promotionName,
            PromotionType = order.PromotionTypeAtTime ?? order.Promotion?.PromotionType,
            AppliedTierLevel = order.PromotionTierLevelAtTime,
            AppliedMinOrderValue = order.PromotionMinOrderValueAtTime,
            VoucherCodeAtTime = order.VoucherCodeAtTime,
            PointsUsed = order.PointsUsed,
            PointsUsedAmount = order.PointsUsedAmountAtTime ?? (order.PointsUsed * 1000m),
            TotalAmount = order.TotalAmount,
            CashierName = order.EmployeeNameAtTime ?? order.CreatedByUser?.FullName,
            EmployeeCode = order.EmployeeCodeAtTime,
            EmployeeName = order.EmployeeNameAtTime,
            MemberId = order.MemberId,
            MemberName = order.Member?.FullName,
            MemberPhone = order.Member?.PhoneNumber,
            PointsEarned = pointsEarned > 0 ? pointsEarned : null,
            ServerTime = DateTime.UtcNow,
            Items = order.OrderDetails.Select(od => new OrderDetailItemDto
            {
                BookId = od.BookId,
                BookTitle = !string.IsNullOrWhiteSpace(od.BookTitleAtTime) ? od.BookTitleAtTime : (od.Book?.Title ?? $"Book #{od.BookId}"),
                Quantity = od.Quantity,
                UnitPriceAtTime = od.UnitPriceAtTime,
                DiscountPerUnit = od.DiscountPerUnitAtTime,
                LineTotal = od.LineTotal,
                LineDiscountAmount = od.DiscountPerUnitAtTime * od.Quantity,
                NetLineTotal = od.LineTotal - od.DiscountPerUnitAtTime * od.Quantity
            }).ToList(),
            Payments = order.PaymentTransactions.Select(pt => new OrderPaymentTransactionDto
            {
                TransactionId = pt.TransactionId,
                ReferenceCode = pt.ReferenceCode,
                Amount = pt.Amount,
                Gateway = pt.Gateway,
                CreatedAt = pt.CreatedAt
            }).ToList()
        };
    }

    public async Task<PaginatedResultDto<OrderListItemDto>> GetOrdersAsync(OrderFilterDto filter)
    {
        var keyword = !string.IsNullOrWhiteSpace(filter.Keyword) ? filter.Keyword : filter.OrderCode;

        var (page, pageSize) = PaginationGuard.Normalize(filter.Page, filter.PageSize, 10, 10);
        var (orders, totalCount) = await _orderRepository.GetOrdersPagedAsync(
            filter.FromDate,
            filter.ToDate,
            filter.Status,
            filter.Channel,
            filter.PaymentMethod,
            keyword,
            filter.NeedsSupportOnly,
            page,
            pageSize);

        var items = orders.Select(o => new OrderListItemDto
        {
            OrderId = o.OrderId,
            OrderCode = o.OrderCode,
            CreatedAt = o.CreatedAt,
            CompletedAt = o.CompletedAt,
            SaleChannel = o.SaleChannel,
            OrderStatus = o.OrderStatus,
            PaymentMethod = o.PaymentMethod,
            SubTotal = o.SubTotal,
            DiscountAmount = o.DiscountAmount,
            PointsUsed = o.PointsUsed,
            TotalAmount = o.TotalAmount,
            CashierName = o.EmployeeNameAtTime ?? o.CreatedByUser?.FullName,
            EmployeeCode = o.EmployeeCodeAtTime,
            EmployeeName = o.EmployeeNameAtTime,
            HasMember = o.MemberId.HasValue,
            NeedsSupport = o.OrderStatus != OrderStatus.Paid && o.PaymentTransactions.Any(pt => pt.Amount > 0)
        }).ToList();

        return new PaginatedResultDto<OrderListItemDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    private async Task<PosReceiptDto> BuildPaidPosReceiptAsync(Order order)
    {
        var receipt = BuildPosReceipt(order);
        if (order.OrderStatus == OrderStatus.Paid && order.MemberId.HasValue)
        {
            var pointsEarned = await _memberRepository.GetEarnedPointsForOrderAsync(order.OrderId);
            receipt.PointsEarned = pointsEarned > 0 ? pointsEarned : null;
        }
        return receipt;
    }

    private static PosReceiptDto BuildPosReceipt(Order order)
    {
        string? promotionName = null;
        var promotionType = order.PromotionTypeAtTime ?? order.Promotion?.PromotionType;

        if (!string.IsNullOrWhiteSpace(order.PromotionNameAtTime))
        {
            promotionName = order.PromotionNameAtTime;
        }
        else if (order.PromotionId.HasValue || order.DiscountAmount > 0)
        {
            promotionName = order.Promotion?.Name ?? "Khuyến mãi";
        }

        decimal pointsUsedAmount = order.PointsUsedAmountAtTime ?? (order.PointsUsed * 1000m);

        return new PosReceiptDto
        {
            OrderCode = order.OrderCode,
            CreatedAt = order.CreatedAt,
            CompletedAt = order.CompletedAt ?? DateTime.UtcNow,
            CashierName = order.EmployeeNameAtTime ?? order.CreatedByUser?.FullName ?? "Thu ngân",
            EmployeeCode = order.EmployeeCodeAtTime,
            EmployeeName = order.EmployeeNameAtTime,
            MemberDisplayName = order.MemberId.HasValue ? "Thành viên" : "Khách vãng lai",
            SubTotal = order.SubTotal,
            PromotionId = order.PromotionId,
            PromotionName = promotionName,
            PromotionType = promotionType,
            AppliedTierLevel = order.PromotionTierLevelAtTime,
            AppliedMinOrderValue = order.PromotionMinOrderValueAtTime,
            VoucherCodeAtTime = order.VoucherCodeAtTime,
            DiscountAmount = order.DiscountAmount,
            PointsUsed = order.PointsUsed,
            PointsUsedAmount = pointsUsedAmount,
            TotalAmount = order.TotalAmount,
            PaymentMethod = order.PaymentMethod.ToString(),
            Items = order.OrderDetails.Select(od =>
            {
                var bookTitle = !string.IsNullOrWhiteSpace(od.BookTitleAtTime)
                    ? od.BookTitleAtTime
                    : (od.Book?.Title ?? $"Book #{od.BookId}");

                var lineDiscount = od.DiscountPerUnitAtTime * od.Quantity;
                return new PosReceiptItemDto
                {
                    BookId = od.BookId,
                    Title = bookTitle,
                    BookTitle = bookTitle,
                    Quantity = od.Quantity,
                    UnitPrice = od.UnitPriceAtTime,
                    UnitPriceAtTime = od.UnitPriceAtTime,
                    DiscountPerUnit = od.DiscountPerUnitAtTime,
                    LineTotal = od.LineTotal,
                    LineDiscountAmount = lineDiscount,
                    NetLineTotal = od.LineTotal - lineDiscount
                };
            }).ToList()
        };
    }

    private sealed record PromotionBenefit(decimal TotalBenefit, Dictionary<int, decimal> BookDiscountsPerUnit,
        int? TierLevel = null, decimal? MinOrderValue = null);

    private async Task<PromotionVoucherDiscount> ResolveVoucherAsync(string rawCode, int? memberId, decimal subTotal, bool forUpdate = true)
    {
        var code = PromotionService.NormalizeVoucherCode(rawCode);
        if (!System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z0-9_-]{4,32}$"))
            throw new ArgumentException("Mã voucher không hợp lệ.");
        var voucher = await _promotionRepository.GetVoucherByCodeAsync(code, forUpdate);
        var promotion = voucher?.Promotion;
        var now = DateTime.UtcNow;
        if (voucher == null || promotion == null || !promotion.IsActive || promotion.PromotionType != PromotionType.VoucherDiscount ||
            promotion.StartDate > now || promotion.EndDate < now)
            throw new ArgumentException("Voucher không tồn tại, chưa có hiệu lực hoặc đã hết hạn.");
        if (voucher.MemberOnly && !memberId.HasValue)
            throw new ArgumentException("Voucher này chỉ dành cho thành viên.");
        if (subTotal < voucher.MinOrderValue)
            throw new ArgumentException("Đơn hàng chưa đạt giá trị tối thiểu của voucher.");
        var total = await _promotionRepository.GetVoucherUsageAsync(promotion.PromotionId);
        if (voucher.UsageLimit.HasValue && total.Reserved + total.Redeemed >= voucher.UsageLimit.Value)
            throw new InvalidOperationException("Voucher đã hết lượt sử dụng.");
        if (voucher.PerMemberLimit.HasValue)
        {
            if (!memberId.HasValue) throw new ArgumentException("Voucher yêu cầu thành viên.");
            var member = await _promotionRepository.GetVoucherUsageAsync(promotion.PromotionId, memberId.Value);
            if (member.Reserved + member.Redeemed >= voucher.PerMemberLimit.Value)
                throw new InvalidOperationException("Thành viên đã đạt giới hạn sử dụng voucher.");
        }
        return voucher;
    }

    private static PromotionBenefit CalculatePromotionBenefit(
        Promotion promo,
        decimal subTotal,
        Dictionary<int, Book> books,
        IEnumerable<(int BookId, int Quantity)> items)
    {
        var bookDiscounts = new Dictionary<int, decimal>();
        if (!promo.IsActive)
        {
            return new(0m, bookDiscounts);
        }

        var now = DateTime.UtcNow;
        if (promo.StartDate > now || promo.EndDate < now)
        {
            return new(0m, bookDiscounts);
        }

        if (promo.PromotionType == PromotionType.OrderDiscount)
        {
            var tier = promo.OrderDiscountTiers
                .Where(x => subTotal >= x.MinOrderValue)
                .OrderByDescending(x => x.TierLevel)
                .FirstOrDefault();
            if (tier != null)
            {
                var benefit = Math.Min(tier.DiscountAmount, subTotal);
                return new(benefit, bookDiscounts, tier.TierLevel, tier.MinOrderValue);
            }
            if (promo.OrderDiscount != null && subTotal >= promo.OrderDiscount.MinOrderValue)
                return new(Math.Min(promo.OrderDiscount.DiscountAmount, subTotal), bookDiscounts, null, promo.OrderDiscount.MinOrderValue);
            return new(0m, bookDiscounts);
        }
        else if (promo.PromotionType == PromotionType.ProductDiscount)
        {
            decimal totalBenefit = 0m;
            var promoProductDiscounts = promo.ProductDiscounts.ToDictionary(pd => pd.BookId, pd => pd.DiscountAmount);

            foreach (var (bookId, quantity) in items)
            {
                if (promoProductDiscounts.TryGetValue(bookId, out var configuredDiscount))
                {
                    if (books.TryGetValue(bookId, out var book))
                    {
                        decimal discountPerUnit = Math.Min(configuredDiscount, book.SellingPrice);
                        if (discountPerUnit > 0)
                        {
                            bookDiscounts[bookId] = discountPerUnit;
                            totalBenefit += discountPerUnit * quantity;
                        }
                    }
                }
            }
            return new(totalBenefit, bookDiscounts);
        }

        return new(0m, bookDiscounts);
    }
}
