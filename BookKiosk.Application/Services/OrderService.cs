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
    private readonly ICheckoutPricingEvaluator _pricingEvaluator;

    public OrderService(
        IUnitOfWork unitOfWork,
        IOrderRepository orderRepository,
        IPromotionRepository promotionRepository,
        IMemberRepository memberRepository,
        IPaymentRepository paymentRepository,
        IConfiguration? configuration = null,
        IEmployeeResponsibilityService? employeeResponsibilityService = null,
        ICheckoutPricingEvaluator? pricingEvaluator = null)
    {
        _unitOfWork = unitOfWork;
        _orderRepository = orderRepository;
        _promotionRepository = promotionRepository;
        _memberRepository = memberRepository;
        _paymentRepository = paymentRepository;
        _configuration = configuration;
        _employeeResponsibilityService = employeeResponsibilityService;
        _pricingEvaluator = pricingEvaluator ?? new CheckoutPricingEvaluator(orderRepository, promotionRepository, memberRepository);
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
            var pricing = await _pricingEvaluator.EvaluateAsync(
                sortedItems, request.MemberId, request.VoucherCode, request.PointsToUse, lockVoucherQuota: true);
            EnsureAcceptedQuote(request.AcceptedQuoteToken, pricing.Quote);
            var books = pricing.Books;
            decimal subTotal = pricing.Quote.SubTotal;

            foreach (var item in sortedItems)
            {
                // Conditional atomic reserve ngay tại DB
                var reserved = await _orderRepository.TryIncreaseReservedQuantityAsync(item.BookId, item.Quantity);
                if (!reserved)
                    throw new InvalidOperationException($"Sách '{books[item.BookId].Title}' đã hết hàng hoặc không đủ số lượng tồn kho khả dụng.");
            }
            decimal pointsUsedAmount = pricing.Quote.PointsUsedAmount;
            if (request.MemberId.HasValue && request.PointsToUse > 0)
            {
                // Giữ điểm nguyên tử tại DB chống race condition 2 đơn cùng member
                var pointsDeducted = await _memberRepository.TryDeductPointsAsync(request.MemberId.Value, request.PointsToUse);
                if (!pointsDeducted)
                    throw new InvalidOperationException("Thành viên không đủ điểm khả dụng để sử dụng.");
            }
            decimal totalAmount = pricing.Quote.TotalAmount;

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
                PromotionId = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].PromotionId : null,
                PromotionNameAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].PromotionName : null,
                PromotionTypeAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].PromotionType : null,
                PromotionTierLevelAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].AppliedTierLevel : null,
                PromotionMinOrderValueAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].AppliedMinOrderValue : null,
                VoucherCodeAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].VoucherCode : null,
                SubTotal = subTotal,
                DiscountAmount = pricing.Quote.DiscountAmount,
                PointsUsed = request.PointsToUse,
                PointsUsedAmountAtTime = pointsUsedAmount,
                TotalAmount = totalAmount,
            };

            AddAppliedPromotionSnapshots(order, pricing.Quote.AppliedPromotions);

            foreach (var item in sortedItems)
            {
                var book = books[item.BookId];
                decimal discountPerUnit = pricing.ProductDiscountsPerUnit.TryGetValue(item.BookId, out var disc) ? disc : 0m;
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

            if (pricing.AppliedVoucher != null)
                await _promotionRepository.AddVoucherRedemptionAsync(new VoucherRedemption
                {
                    PromotionId = pricing.AppliedVoucher.PromotionId,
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
                decimal discountPerUnit = pricing.ProductDiscountsPerUnit.TryGetValue(item.BookId, out var disc) ? disc : 0m;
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
                Items = checkoutItems,
                AppliedPromotions = pricing.Quote.AppliedPromotions
            };
        }
        catch (Exception)
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public Task<CheckoutPreviewResponseDto> PreviewKioskAsync(CheckoutPreviewRequestDto request) =>
        PreviewAsync(request);

    public Task<CheckoutPreviewResponseDto> PreviewCounterAsync(CheckoutPreviewRequestDto request) =>
        PreviewAsync(request);

    private async Task<CheckoutPreviewResponseDto> PreviewAsync(CheckoutPreviewRequestDto request)
    {
        // PromotionId is retained only for wire compatibility; V9 automatic promotions
        // are authoritative and cannot be suppressed or replaced by legacy selection.
        var evaluation = await _pricingEvaluator.EvaluateAsync(
            request.Items, request.MemberId, request.VoucherCode, request.PointsToUse);
        return evaluation.Quote;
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
            AppliedPromotions = MapAppliedPromotions(order),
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

        // PromotionId is a legacy wire field. V9 ignores it so a client cannot use
        // manual selection to suppress mandatory automatic promotions.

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
            var pricing = await _pricingEvaluator.EvaluateAsync(
                sortedItems.Select(x => new CheckoutItemDto { BookId = x.BookId, Quantity = x.Quantity }).ToList(),
                request.MemberId, request.VoucherCode, request.PointsToUse, lockVoucherQuota: true);
            EnsureAcceptedQuote(request.AcceptedQuoteToken, pricing.Quote);
            var books = pricing.Books;
            decimal subTotal = pricing.Quote.SubTotal;

            foreach (var item in sortedItems)
            {
                var reserved = await _orderRepository.TryIncreaseReservedQuantityAsync(item.BookId, item.Quantity);
                if (!reserved)
                    throw new InvalidOperationException($"Sách '{books[item.BookId].Title}' đã hết hàng hoặc không đủ số lượng tồn kho khả dụng.");
            }
            decimal pointsUsedAmount = pricing.Quote.PointsUsedAmount;
            if (request.PointsToUse > 0 && request.MemberId.HasValue)
            {
                var deducted = await _memberRepository.TryDeductPointsAsync(member!.MemberId, request.PointsToUse);
                if (!deducted)
                    throw new InvalidOperationException("Thành viên không đủ số điểm để sử dụng.");
            }
            decimal totalAmount = pricing.Quote.TotalAmount;

            var order = new Order
            {
                SaleChannel = SaleChannel.Counter,
                OrderStatus = OrderStatus.Pending,
                PaymentMethod = paymentMethod,
                SubTotal = subTotal,
                PromotionId = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].PromotionId : null,
                PromotionNameAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].PromotionName : null,
                PromotionTypeAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].PromotionType : null,
                PromotionTierLevelAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].AppliedTierLevel : null,
                PromotionMinOrderValueAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].AppliedMinOrderValue : null,
                VoucherCodeAtTime = pricing.Quote.AppliedPromotions.Count == 1 ? pricing.Quote.AppliedPromotions[0].VoucherCode : null,
                DiscountAmount = pricing.Quote.DiscountAmount,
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
            AddAppliedPromotionSnapshots(order, pricing.Quote.AppliedPromotions);

            await _orderRepository.AddOrderAsync(order);
            await _unitOfWork.SaveChangesAsync();

            order.OrderCode = $"ORD-{DateTime.UtcNow:yyyyMMdd}-{order.OrderId:D4}";

            if (pricing.AppliedVoucher != null)
                await _promotionRepository.AddVoucherRedemptionAsync(new VoucherRedemption
                {
                    PromotionId = pricing.AppliedVoucher.PromotionId,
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
                decimal discountPerUnit = pricing.ProductDiscountsPerUnit.TryGetValue(item.BookId, out var disc) ? disc : 0m;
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
                Items = orderItemDtos,
                AppliedPromotions = pricing.Quote.AppliedPromotions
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
            AppliedPromotions = MapAppliedPromotions(order),
            Items = order.OrderDetails.Select(od => new OrderDetailItemDto
            {
                BookId = od.BookId,
                BookTitle = !string.IsNullOrWhiteSpace(od.BookTitleAtTime) ? od.BookTitleAtTime : (od.Book?.Title ?? $"Book #{od.BookId}"),
                Quantity = od.Quantity,
                UnitPriceAtTime = od.UnitPriceAtTime,
                DiscountPerUnit = od.DiscountPerUnitAtTime,
                LineTotal = od.LineTotal,
                LineDiscountAmount = od.DiscountPerUnitAtTime * od.Quantity,
                NetLineTotal = od.LineTotal - (od.DiscountPerUnitAtTime * od.Quantity)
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
            AppliedPromotions = MapAppliedPromotions(order),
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

    private static void EnsureAcceptedQuote(string? acceptedQuoteToken, CheckoutPreviewResponseDto quote)
    {
        if (!quote.CheckoutEligible)
        {
            var reason = string.Join(" ", quote.ValidationMessages);
            if (quote.TotalAmount <= 0 || quote.PointsUsed > quote.MaxPointsAllowed)
                throw new ArgumentException(reason);
            throw new InvalidOperationException(reason);
        }
        if (string.IsNullOrWhiteSpace(acceptedQuoteToken))
            throw new ArgumentException("Thiếu mã xác nhận báo giá. Vui lòng xem lại tổng tiền trước khi thanh toán.");
        if (!string.Equals(acceptedQuoteToken, quote.QuoteToken, StringComparison.Ordinal))
            throw new PricingChangedException(quote);
    }

    private static void AddAppliedPromotionSnapshots(Order order, IEnumerable<AppliedPromotionDto> promotions)
    {
        foreach (var promotion in promotions)
            order.AppliedPromotions.Add(new OrderAppliedPromotion
            {
                PromotionId = promotion.PromotionId,
                PromotionTypeAtTime = promotion.PromotionType,
                PromotionNameAtTime = promotion.PromotionName,
                DiscountAmount = promotion.DiscountAmount,
                TierLevelAtTime = promotion.AppliedTierLevel,
                MinOrderValueAtTime = promotion.AppliedMinOrderValue,
                VoucherCodeAtTime = promotion.VoucherCode
            });
    }

    private static List<AppliedPromotionDto> MapAppliedPromotions(Order order)
    {
        if (order.AppliedPromotions.Count > 0)
            return order.AppliedPromotions.OrderBy(x => x.PromotionTypeAtTime).Select(x => new AppliedPromotionDto
            {
                PromotionId = x.PromotionId ?? 0,
                PromotionName = x.PromotionNameAtTime,
                PromotionType = x.PromotionTypeAtTime,
                DiscountAmount = x.DiscountAmount,
                AppliedTierLevel = x.TierLevelAtTime,
                AppliedMinOrderValue = x.MinOrderValueAtTime,
                VoucherCode = x.VoucherCodeAtTime
            }).ToList();

        if (!order.PromotionId.HasValue && order.DiscountAmount <= 0) return new();
        return new()
        {
            new AppliedPromotionDto
            {
                PromotionId = order.PromotionId ?? 0,
                PromotionName = order.PromotionNameAtTime ?? order.Promotion?.Name ?? "Khuyến mãi",
                PromotionType = order.PromotionTypeAtTime ?? order.Promotion?.PromotionType ?? PromotionType.OrderDiscount,
                DiscountAmount = order.DiscountAmount,
                AppliedTierLevel = order.PromotionTierLevelAtTime,
                AppliedMinOrderValue = order.PromotionMinOrderValueAtTime,
                VoucherCode = order.VoucherCodeAtTime
            }
        };
    }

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
