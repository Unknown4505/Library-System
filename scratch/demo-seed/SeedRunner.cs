using BookKiosk.Domain.Entities;
using BookKiosk.Domain.Enums;
using BookKiosk.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

static class SeedRunner
{
    private const int RandomSeed = 4505;
    private const int DemoCoverCount = 10;
    private static readonly Uri DemoCoverBaseUri = ResolveDemoCoverBaseUri();

    private static Uri ResolveDemoCoverBaseUri()
    {
        // Demo covers are static files on the API host, shared by CMS and Kiosk.
        var configured = Environment.GetEnvironmentVariable("BOOKKIOSK_PUBLIC_API_URL")
            ?? Environment.GetEnvironmentVariable("ApiSettings__PublicBaseUrl")
            ?? "https://localhost:7111/";
        if (!Uri.TryCreate(configured.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidOperationException("BOOKKIOSK_PUBLIC_API_URL must be an absolute HTTP(S) URL.");
        return new Uri(uri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/");
    }

    private static string DemoCoverUrl(int bookNumber) =>
        new Uri(DemoCoverBaseUri, $"uploads/books/demo-cover-{(bookNumber - 1) % DemoCoverCount + 1:00}.jpg").AbsoluteUri;

    private static readonly string PasswordHash = BCrypt.Net.BCrypt.HashPassword("admin123", 11);

    public static async Task<SeedReport> CreateNewDevAsync(string server)
    {
        const string name = "BookKiosk_Dev";
        var master = $"Server={server};Database=master;Trusted_Connection=True;TrustServerCertificate=True";
        await using var sql = new SqlConnection(master);
        await sql.OpenAsync();
        await using (var exists = new SqlCommand("SELECT DB_ID(@name)", sql))
        {
            exists.Parameters.AddWithValue("@name", name);
            if (await exists.ExecuteScalarAsync() != DBNull.Value)
                throw new InvalidOperationException("BookKiosk_Dev already exists; init-dev never replaces existing data.");
        }

        await using (var create = new SqlCommand($"CREATE DATABASE [{name}]", sql))
            await create.ExecuteNonQueryAsync();
        try
        {
            var connection = $"Server={server};Database={name};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
            await using (var db = new ApplicationDbContext(options)) await db.Database.MigrateAsync();
            return await ResetSeedValidateAsync(connection, name);
        }
        catch
        {
            SqlConnection.ClearAllPools();
            await using var drop = new SqlCommand($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]", sql);
            await drop.ExecuteNonQueryAsync();
            throw;
        }
    }

    public static async Task<SeedReport> RunDisposableQaAsync(string server)
    {
        var name = "BookKiosk_SeedQA_" + Guid.NewGuid().ToString("N");
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^BookKiosk_SeedQA_[a-f0-9]{32}$")) throw new InvalidOperationException("Unsafe QA name.");
        var master = $"Server={server};Database=master;Trusted_Connection=True;TrustServerCertificate=True";
        await using var sql = new SqlConnection(master); await sql.OpenAsync();
        await using (var create = new SqlCommand($"CREATE DATABASE [{name}]", sql)) await create.ExecuteNonQueryAsync();
        try
        {
            var connection = $"Server={server};Database={name};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
            await using (var db = new ApplicationDbContext(options)) await db.Database.MigrateAsync();
            return await ResetSeedValidateAsync(connection, name);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var drop = new SqlCommand($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]", sql);
            await drop.ExecuteNonQueryAsync();
        }
    }

    public static async Task<SeedReport> ResetSeedValidateAsync(string connection, string database)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        db.Database.SetCommandTimeout(300);
        var before = await Counts(db);
        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            await Clean(db);
            var demo = await Seed(db);
            var validation = await Validate(db);
            if (validation.Errors.Count != 0) throw new InvalidOperationException(string.Join(" | ", validation.Errors));
            await tx.CommitAsync();
            var after = await Counts(db);
            var aggregates = await Aggregates(db);
            var report = new SeedReport { Success = true, Database = database, Before = before, After = after, Validation = validation, Aggregates = aggregates, RepresentativeCodes = demo };
            if (database == "BookKiosk_Dev") await WriteLocalArtifacts(report);
            return report;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public static async Task<SeedReport> ValidateExistingAsync(string connection, string database)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        db.Database.SetCommandTimeout(300);
        var counts = await Counts(db); var validation = await Validate(db); var aggregates = await Aggregates(db);
        var report = new SeedReport
        {
            Success = validation.Errors.Count == 0,
            Database = database,
            Before = counts,
            After = counts,
            Validation = validation,
            Aggregates = aggregates,
            RepresentativeCodes = new Dictionary<string, string>
            {
                ["Admin"] = "admin", ["Manager"] = "manager.demo", ["Staff"] = "staff.demo",
                ["BookBarcode"] = await db.Books.OrderBy(b => b.BookId).Select(b => b.Barcode).FirstAsync(),
                ["PendingOrder"] = await db.Orders.Where(o => o.OrderStatus == OrderStatus.Pending).OrderBy(o => o.OrderId).Select(o => o.OrderCode).FirstAsync(),
                ["KioskMac"] = await db.Kiosks.OrderBy(k => k.KioskId).Select(k => k.MacAddress).FirstAsync()
            }
        };
        await WriteLocalArtifacts(report); return report;
    }

    private static async Task Clean(ApplicationDbContext db)
    {
        await db.KioskIncidents.ExecuteDeleteAsync();
        await db.PaymentTransactions.ExecuteDeleteAsync();
        await db.PointTransactions.ExecuteDeleteAsync();
        await db.VoucherRedemptions.ExecuteDeleteAsync();
        await db.OrderDetails.ExecuteDeleteAsync();
        await db.Orders.ExecuteDeleteAsync();
        await db.EmployeeShiftAssignments.ExecuteDeleteAsync();
        await db.SalaryPayments.ExecuteDeleteAsync();
        await db.WorkShifts.ExecuteDeleteAsync();
        await db.ImportReceiptDetails.ExecuteDeleteAsync();
        await db.ImportReceipts.ExecuteDeleteAsync();
        await db.PromotionProductDiscounts.ExecuteDeleteAsync();
        await db.PromotionOrderDiscountTiers.ExecuteDeleteAsync();
        await db.PromotionOrderDiscounts.ExecuteDeleteAsync();
        await db.PromotionVoucherDiscounts.ExecuteDeleteAsync();
        await db.Promotions.ExecuteDeleteAsync();
        await db.Books.ExecuteDeleteAsync();
        await db.Employees.ExecuteDeleteAsync();
        await db.Kiosks.ExecuteDeleteAsync();
        await db.Members.ExecuteDeleteAsync();
        await db.Suppliers.ExecuteDeleteAsync();
        await db.Users.ExecuteDeleteAsync();
        await db.Categories.ExecuteDeleteAsync();
        await db.Areas.ExecuteDeleteAsync();
    }

    private static async Task<Dictionary<string, string>> Seed(ApplicationDbContext db)
    {
        var rng = new Random(RandomSeed);
        var nowLocal = DateTime.Now;
        var nowUtc = DateTime.UtcNow;
        var months = Months(new DateTime(2021, 1, 1), new DateTime(nowLocal.Year, nowLocal.Month, 1)).ToList();

        var categoryNames = new[] { "Sách Thiếu Nhi", "Công Nghệ Thông Tin", "Văn Học", "Kinh tế", "Kỹ năng sống", "Văn học nước ngoài", "Lịch sử", "Khoa học", "Tâm lý", "Ngoại ngữ", "Giáo dục", "Nghệ thuật", "Du lịch", "Triết học", "Sách tham khảo" };
        var categories = categoryNames.Select((name, i) => new Category { Name = name, Description = $"Danh mục demo {name}", IsActive = i < 12, CreatedAt = Utc(2020, 1, 2 + i) }).ToList();
        var areas = Enumerable.Range(1, 15).Select(i => new Area { Name = i switch { 1 => "Kệ A1 - Tầng 1", 2 => "Kệ B2 - Tầng 2", _ => $"Tầng {(i - 1) / 5 + 1} - Kệ {(char)('A' + (i - 1) / 5)}{(i - 1) % 5 + 1}" }, MapCoordinates = $"x={20 + i * 3};y={30 + i * 2}", IsActive = i <= 13, CreatedAt = Utc(2020, 2, Math.Min(i, 28)) }).ToList();
        db.AddRange(categories); db.AddRange(areas); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var users = Enumerable.Range(1, 20).Select(i => new User
        {
            Username = i switch { 1 => "admin", 2 => "admin.demo", 5 => "manager.demo", 9 => "staff.demo", _ => $"demo.user{i:00}" },
            PasswordHash = PasswordHash, FullName = $"Người dùng Demo {i:00}",
            Role = i <= 4 ? UserRole.Admin : i <= 8 ? UserRole.Manager : UserRole.Staff,
            IsActive = i <= 17, CreatedAt = Utc(2020, 3, Math.Min(i, 28))
        }).ToList();
        db.AddRange(users); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var books = Enumerable.Range(1, 60).Select(i =>
        {
            // Category 13 contains only inactive books; categories 14-15 intentionally stay empty for CMS filters.
            var category = categories[(i - 1) % 13]; var area = areas[(i - 1) % 13];
            var barcode = i switch { 1 => "8935244878235", 2 => "9780132350884", 3 => "8936049520011", _ => (8930000000000L + i).ToString() };
            return new Book { Barcode = barcode, Title = BookTitle(i), Author = $"Tác giả Demo {(i - 1) % 24 + 1:00}", Publisher = i % 6 == 0 ? null : $"NXB Demo {(i - 1) % 10 + 1}", ImageUrl = DemoCoverUrl(i), CostPrice = 25000 + i * 2500, SellingPrice = 45000 + i * 5000, StockQuantity = 0, ReservedQuantity = 0, CategoryId = category.CategoryId, AreaId = i % 10 == 0 ? null : area.AreaId, IsActive = i <= 52 && category.IsActive, CreatedAt = Utc(2020, 4, (i - 1) % 28 + 1) };
        }).ToList();
        db.AddRange(books); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var suppliers = Enumerable.Range(1, 20).Select(i => new Supplier { Name = $"Nhà cung cấp Demo {i:00}", ContactName = i % 5 == 0 ? null : $"Liên hệ {i:00}", PhoneNumber = i % 6 == 0 ? null : $"0287{i:07}", Email = i % 4 == 0 ? null : $"ncc{i:00}@demo.local", Address = i % 3 == 0 ? null : $"{i * 10} Đường Sách, TP.HCM", IsActive = i <= 17, CreatedAt = Utc(2020, 5, Math.Min(i, 28)) }).ToList();
        db.AddRange(suppliers); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var members = Enumerable.Range(1, months.Count * 5).Select(i => { var month = months[(i - 1) / 5]; return new Member { PhoneNumber = $"09{i:08}", FullName = $"Thành viên Demo {i:000}", Points = 0, CreatedAt = LocalToUtc(month.AddDays(((i - 1) % 5) * 5 + 1).AddHours(9 + i % 10)) }; }).ToList();
        db.AddRange(members); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var employees = Enumerable.Range(1, 20).Select(i => new Employee { EmployeeCode = $"NV{i:000}", UserId = i <= 16 ? users[i - 1].UserId : null, FullName = $"Nhân viên Demo {i:00}", PhoneNumber = $"08{i:08}", Email = $"nhanvien{i:00}@demo.local", Position = i <= 4 ? "Quản lý" : "Thu ngân", HireDate = i is >= 13 and <= 16 ? Utc(2025, i - 12, 1) : Utc(2020, (i % 12) + 1, 1), EmploymentType = i % 3 == 0 ? EmploymentType.PartTime : EmploymentType.FullTime, CurrentBaseSalary = i % 3 == 0 ? null : 8000000 + i * 250000, HourlyRate = i % 3 == 0 ? 45000 + i * 1000 : null, IsActive = i <= 16, CreatedAt = i is >= 13 and <= 16 ? Utc(2025, i - 12, 1) : Utc(2020, 6, Math.Min(i, 28)) }).ToList();
        db.AddRange(employees); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var kiosks = Enumerable.Range(1, 12).Select(i => new Kiosk { KioskName = $"Kiosk Demo {i:00}", MacAddress = i == 1 ? "00-14-22-01-23-45" : $"02-00-00-45-05-{i:X2}", Status = i <= 5 ? KioskStatus.Online : i <= 9 ? KioskStatus.Offline : KioskStatus.Error, LastPingAt = i <= 5 ? nowUtc.AddMinutes(-i) : nowUtc.AddHours(-(i + 2)), AreaId = areas[(i - 1) % 12].AreaId, CreatedAt = Utc(2020, 7, Math.Min(i, 28)) }).ToList();
        db.AddRange(kiosks); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var promotions = new List<Promotion>();
        for (var i = 0; i < 150; i++)
        {
            var month = months[i % months.Count]; var voucherType = i >= 140; var orderType = !voucherType && i % 2 == 0;
            var type = voucherType ? PromotionType.VoucherDiscount : orderType ? PromotionType.OrderDiscount : PromotionType.ProductDiscount;
            var label = voucherType ? "Voucher" : orderType ? "Ưu đãi hóa đơn" : "Ưu đãi sản phẩm";
            promotions.Add(new Promotion { Name = i == 0 ? "Khai trương Kiosk" : $"{label} {i + 1:000}", Description = "Dữ liệu demo analytics", PromotionType = type, StartDate = LocalToUtc(month), EndDate = LocalToUtc(month.AddMonths(1).AddTicks(-1)), IsActive = month >= new DateTime(nowLocal.Year, nowLocal.Month, 1).AddMonths(-1) && i % 7 != 0, CreatedAt = LocalToUtc(month) });
        }
        db.AddRange(promotions); await db.SaveChangesAsync();
        var orderPromos = promotions.Where(p => p.PromotionType == PromotionType.OrderDiscount).ToList();
        var productPromos = promotions.Where(p => p.PromotionType == PromotionType.ProductDiscount).ToList();
        var voucherPromos = promotions.Where(p => p.PromotionType == PromotionType.VoucherDiscount).ToList();
        var orderDiscounts = orderPromos.Select((p, index) => new PromotionOrderDiscount { PromotionId = p.PromotionId, MinOrderValue = 100000, DiscountAmount = 10000 + index % 3 * 5000 }).ToList();
        db.AddRange(orderDiscounts);
        var orderTiers = orderPromos.SelectMany((p, index) => new[]
        {
            new PromotionOrderDiscountTier { PromotionId = p.PromotionId, TierLevel = 1, MinOrderValue = 100000, DiscountAmount = 10000 + index % 3 * 5000 },
            new PromotionOrderDiscountTier { PromotionId = p.PromotionId, TierLevel = 2, MinOrderValue = 300000, DiscountAmount = 30000 + index % 3 * 5000 },
            new PromotionOrderDiscountTier { PromotionId = p.PromotionId, TierLevel = 3, MinOrderValue = 500000, DiscountAmount = 60000 + index % 3 * 5000 }
        }).ToList();
        db.AddRange(orderTiers);
        var voucherConfigs = voucherPromos.Select((p, index) => new PromotionVoucherDiscount
        {
            PromotionId = p.PromotionId, Code = $"DEMO{index + 1:000}", MinOrderValue = 20000,
            DiscountAmount = 1000, UsageLimit = 1000, MemberOnly = false
        }).ToList();
        db.AddRange(voucherConfigs);
        var productMappings = new List<PromotionProductDiscount>();
        foreach (var (promo, promoIndex) in productPromos.Select((p, index) => (p, index))) for (var j = 0; j < 3; j++) productMappings.Add(new PromotionProductDiscount { PromotionId = promo.PromotionId, BookId = books[(promoIndex * 3 + j * 7) % 58].BookId, DiscountAmount = 3000 + j * 2000 });
        db.AddRange(productMappings); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var shifts = new List<WorkShift>();
        foreach (var month in months)
        for (var i = 0; i < 9; i++)
        {
            var date = new DateOnly(month.Year, month.Month, 2 + i * 3);
            var slot = i % 3; var start = i == 8 ? new TimeOnly(22, 0) : slot == 0 ? new TimeOnly(7, 0) : slot == 1 ? new TimeOnly(13, 0) : new TimeOnly(18, 0); var end = i == 8 ? new TimeOnly(6, 0) : slot == 2 ? new TimeOnly(22, 0) : start.AddHours(5);
            var currentMonth = month.Year == nowLocal.Year && month.Month == nowLocal.Month;
            var status = currentMonth && date.ToDateTime(start) > nowLocal ? WorkShiftStatus.Open : i == 8 && month.Month % 4 == 0 ? WorkShiftStatus.Cancelled : WorkShiftStatus.Finalized;
            shifts.Add(new WorkShift { ShiftName = slot == 0 ? "Ca sáng" : slot == 1 ? "Ca chiều" : "Ca tối", WorkDate = date, StartTime = start, EndTime = end, Status = status, FinalizedAt = status == WorkShiftStatus.Finalized ? LocalToUtc(date.ToDateTime(end).AddMinutes(15)) : null, FinalizedByUserId = status == WorkShiftStatus.Finalized ? users[0].UserId : null, CreatedAt = LocalToUtc(date.ToDateTime(start).AddDays(-7)) });
        }
        db.AddRange(shifts); await db.SaveChangesAsync();
        var assignments = new List<EmployeeShiftAssignment>();
        foreach (var shift in shifts)
        {
        var shiftMonth = new DateTime(shift.WorkDate.Year, shift.WorkDate.Month, 1);
        var isCurrentMonth = shiftMonth == months.Last();
        var assignmentCount = isCurrentMonth && shift.WorkDate.Day == 2 ? 0 : isCurrentMonth && shift.WorkDate.Day == 5 ? 1 : 3;
        for (var j = 0; j < assignmentCount; j++)
        {
            var eligibleEmployees = employees.Where(e => e.HireDate.HasValue && DateOnly.FromDateTime(e.HireDate.Value) <= shift.WorkDate && (e.IsActive || shift.WorkDate.Year <= 2023)).ToList();
            var employee = eligibleEmployees[(shift.WorkShiftId + j * 5) % eligibleEmployees.Count]; var kiosk = j == 0 ? kiosks[shift.WorkShiftId % kiosks.Count] : null;
            var duration = shift.EndTime > shift.StartTime ? (decimal)(shift.EndTime - shift.StartTime).TotalHours : (decimal)((TimeSpan.FromHours(24) - (shift.StartTime - TimeOnly.MinValue)) + (shift.EndTime - TimeOnly.MinValue)).TotalHours;
            assignments.Add(new EmployeeShiftAssignment { WorkShiftId = shift.WorkShiftId, EmployeeId = employee.EmployeeId, AssignedKioskId = kiosk?.KioskId, WorkedHours = shift.Status == WorkShiftStatus.Finalized ? (j == 2 ? 0 : Math.Min(duration, 4 + j * .5m)) : null, IsActive = shift.Status != WorkShiftStatus.Cancelled, Note = shift.Status == WorkShiftStatus.Cancelled ? "Fixture ca hủy theo schema" : "Phân công demo", CreatedAt = shift.CreatedAt });
        }
        }
        db.AddRange(assignments); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var salaries = new List<SalaryPayment>();
        foreach (var month in months)
        foreach (var employee in (month == months.Last() ? employees.Where(e => e.IsActive && e.HireDate <= month.AddMonths(1).AddTicks(-1)).Take(10).ToList() : employees.Where(e => e.HireDate <= month.AddMonths(1).AddTicks(-1) && (e.IsActive || month.Year <= 2023)).ToList()))
        {
            var employeeIndex = employees.IndexOf(employee); var draft = month == months.Last() && employeeIndex < 10; var worked = employee.EmploymentType == EmploymentType.PartTime ? assignments.Where(a => a.EmployeeId == employee.EmployeeId && a.IsActive && a.WorkedHours.HasValue && shifts.First(s => s.WorkShiftId == a.WorkShiftId).Status == WorkShiftStatus.Finalized && shifts.First(s => s.WorkShiftId == a.WorkShiftId).WorkDate.Year == month.Year && shifts.First(s => s.WorkShiftId == a.WorkShiftId).WorkDate.Month == month.Month).Sum(a => a.WorkedHours!.Value) : (decimal?)null; var hourly = employee.HourlyRate;
            var baseAmount = employee.EmploymentType == EmploymentType.FullTime ? employee.CurrentBaseSalary!.Value : decimal.Round(worked!.Value * hourly!.Value, 0, MidpointRounding.AwayFromZero); var allowance = employeeIndex % 3 == 0 ? 300000 : 0; var deduction = employeeIndex % 4 == 0 ? Math.Min(100000, baseAmount + allowance) : 0;
            salaries.Add(new SalaryPayment { EmployeeId = employee.EmployeeId, PayMonth = month.Month, PayYear = month.Year, BaseSalarySnapshot = baseAmount, EmploymentTypeSnapshot = employee.EmploymentType, WorkedHoursSnapshot = worked, HourlyRateSnapshot = hourly, AllowanceAmount = allowance, DeductionAmount = deduction, NetSalary = baseAmount + allowance - deduction, Status = draft ? SalaryPaymentStatus.Draft : SalaryPaymentStatus.Paid, PaidAt = draft ? null : LocalToUtc(month.AddMonths(1).AddDays(-1).AddHours(10)), PaidByUserId = draft ? null : users[0].UserId, Note = draft ? "Bảng lương nháp để demo" : "Đã thanh toán demo", CreatedAt = LocalToUtc(month.AddDays(25)) });
        }
        db.AddRange(salaries); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var imported = new int[books.Count];
        var receipts = new List<ImportReceipt>();
        foreach (var month in months)
        for (var i = 0; i < 11; i++)
        {
            var supplierIndex = month.Year <= 2023 && i == 10 ? 17 + month.Month % 3 : (months.IndexOf(month) * 11 + i) % 17;
            var supplier = suppliers[supplierIndex]; var date = LocalToUtc(month.AddDays(1 + (i * 2) % 25).AddHours(9));
            var receipt = new ImportReceipt { SupplierId = supplier.SupplierId, UserId = users[8 + i % 8].UserId, Note = "Phiếu nhập demo", CreatedAt = date };
            var details = new List<ImportReceiptDetail>(); decimal total = 0;
            for (var j = 0; j < 5; j++) { var bi = (months.IndexOf(month) * 7 + i * 5 + j * 11) % books.Count; var qty = 8 + (i + j) % 18; var cost = books[bi].CostPrice + (month.Year - 2021) * 1000 + month.Month * 100; details.Add(new ImportReceiptDetail { BookId = books[bi].BookId, Quantity = qty, CostPrice = cost }); imported[bi] += qty; total += qty * cost; }
            receipt.TotalAmount = total; receipt.ImportReceiptDetails = details; receipts.Add(receipt);
        }
        db.AddRange(receipts); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var sold = new int[books.Count]; var memberBalances = new int[members.Count]; var orders = new List<Order>(); var plannedPoints = new List<(PointTransaction Tx, Order Order)>();
        var finalizedByMonth = assignments.Where(a => a.WorkedHours.HasValue && a.WorkedHours > 0).GroupBy(a => (shifts.First(s => s.WorkShiftId == a.WorkShiftId).WorkDate.Year, shifts.First(s => s.WorkShiftId == a.WorkShiftId).WorkDate.Month)).ToDictionary(g => g.Key, g => g.ToList());
        var sequence = 1;
        foreach (var month in months)
        {
            var seasonalCounts = new[] { 180, 140, 160, 155, 165, 185, 190, 195, 190, 170, 175, 195 };
            var paidCount = month == months.Last() ? Math.Min(40, nowLocal.Day * 10) : seasonalCounts[month.Month - 1];
            for (var i = 0; i < paidCount; i++)
            {
                var day = month == months.Last() ? 1 : 1 + (i * 7 + month.Month) % DateTime.DaysInMonth(month.Year, month.Month);
                var local = month.AddDays(day - 1).AddHours(8 + i % 13).AddMinutes((i * 17) % 60); if (local > nowLocal) local = nowLocal.AddMinutes(-(i + 1));
                var channel = i % 3 == 0 ? SaleChannel.Kiosk : SaleChannel.Counter; var payment = channel == SaleChannel.Kiosk || i % 2 == 0 ? PaymentMethod.QR : PaymentMethod.Cash;
                var lineCount = 2 + i % 2; var detail = new List<OrderDetail>(); var usedBooks = new HashSet<int>(); decimal subTotal = 0; decimal productDiscount = 0;
                Promotion? promotion = null; if (i % 5 == 0) promotion = orderPromos.FirstOrDefault(p => p.StartDate <= LocalToUtc(local) && p.EndDate >= LocalToUtc(local)); else if (i % 7 == 0) promotion = productPromos.FirstOrDefault(p => p.StartDate <= LocalToUtc(local) && p.EndDate >= LocalToUtc(local));
                for (var j = 0; j < lineCount; j++)
                {
                    var bi = (sequence * 13 + j * 17) % 58; if (promotion?.PromotionType == PromotionType.ProductDiscount && j == 0) { var map = productMappings.FirstOrDefault(x => x.PromotionId == promotion.PromotionId); if (map != null) bi = books.FindIndex(b => b.BookId == map.BookId); } while (!usedBooks.Add(bi)) bi = (bi + 1) % 58;
                    var qty = 1 + (i + j) % 3; var unit = books[bi].SellingPrice - (month.Year < 2024 ? 5000 : 0); var discountPerUnit = promotion?.PromotionType == PromotionType.ProductDiscount ? productMappings.FirstOrDefault(x => x.PromotionId == promotion.PromotionId && x.BookId == books[bi].BookId)?.DiscountAmount ?? 0 : 0; var line = unit * qty;
                    detail.Add(new OrderDetail { BookId = books[bi].BookId, BookTitleAtTime = books[bi].Title, UnitPriceAtTime = unit, DiscountPerUnitAtTime = discountPerUnit, Quantity = qty, LineTotal = line }); subTotal += line; productDiscount += discountPerUnit * qty; sold[bi] += qty;
                }
                var orderDiscount = promotion?.PromotionType == PromotionType.OrderDiscount && subTotal >= 100000 ? orderDiscounts.First(x => x.PromotionId == promotion.PromotionId).DiscountAmount : 0;
                int? memberId = null; var pointsUsed = 0; if (i % 4 != 0) { var mi = (sequence * 7) % members.Count; memberId = members[mi].MemberId; if (memberBalances[mi] >= 5 && i % 5 == 0) { pointsUsed = Math.Min(10, memberBalances[mi]); memberBalances[mi] -= pointsUsed; } }
                var pointsValue = pointsUsed * 1000m; var total = subTotal - productDiscount - orderDiscount - pointsValue; if (total <= 0) { pointsUsed = 0; pointsValue = 0; total = subTotal - productDiscount - orderDiscount; }
                var monthAssignments = finalizedByMonth.GetValueOrDefault((month.Year, month.Month)); var assignment = channel == SaleChannel.Counter && monthAssignments?.Count > 0 ? monthAssignments[i % monthAssignments.Count] : null; var employee = assignment == null ? null : employees.First(e => e.EmployeeId == assignment.EmployeeId); var kiosk = channel == SaleChannel.Kiosk ? kiosks[i % kiosks.Count] : assignment?.AssignedKioskId is int kid ? kiosks.First(k => k.KioskId == kid) : null;
                var order = new Order { OrderCode = $"DEMO-{local:yyyyMMdd}-{sequence:000000}", SaleChannel = channel, PaymentMethod = payment, OrderStatus = OrderStatus.Paid, UserId = channel == SaleChannel.Counter ? users[8 + i % 8].UserId : null, EmployeeShiftAssignmentId = assignment?.AssignmentId, KioskId = kiosk?.KioskId, EmployeeCodeAtTime = employee?.EmployeeCode, EmployeeNameAtTime = employee?.FullName, MemberId = memberId, PromotionId = promotion?.PromotionId, PromotionNameAtTime = promotion?.Name, PromotionTypeAtTime = promotion?.PromotionType, SubTotal = subTotal, DiscountAmount = productDiscount + orderDiscount, PointsUsed = pointsUsed, PointsUsedAmountAtTime = pointsValue, TotalAmount = total, CompletedAt = LocalToUtc(local), CreatedAt = LocalToUtc(local.AddMinutes(-4)), OrderDetails = detail };
                if (memberId.HasValue) { var mi = members.FindIndex(m => m.MemberId == memberId.Value); if (pointsUsed > 0) plannedPoints.Add((new PointTransaction { MemberId = memberId.Value, Type = PointTransactionType.Redeemed, Points = pointsUsed, Description = "Đổi điểm đơn demo", CreatedAt = order.CreatedAt.AddMinutes(1) }, order)); var earned = (int)(total / 10000); if (earned > 0) { memberBalances[mi] += earned; plannedPoints.Add((new PointTransaction { MemberId = memberId.Value, Type = PointTransactionType.Earned, Points = earned, Description = "Tích điểm đơn demo", CreatedAt = order.CompletedAt!.Value.AddMinutes(1) }, order)); } }
                order.PaymentTransactions.Add(new PaymentTransaction { ReferenceCode = $"PAY-DEMO-{sequence:000000}", Amount = total, Gateway = payment == PaymentMethod.Cash ? "CASH" : "SEPAY", CreatedAt = order.CompletedAt!.Value });
                if (payment == PaymentMethod.QR && i % 97 == 0) order.PaymentTransactions.Add(new PaymentTransaction { ReferenceCode = $"PAY-EXTRA-OVER-{sequence:000000}", Amount = total + 5000, Gateway = "SEPAY", CreatedAt = order.CompletedAt!.Value.AddMinutes(3) });
                if (payment == PaymentMethod.QR && i % 113 == 0) order.PaymentTransactions.Add(new PaymentTransaction { ReferenceCode = $"PAY-EXTRA-UNDER-{sequence:000000}", Amount = Math.Max(1, total - 5000), Gateway = "SEPAY", CreatedAt = order.CompletedAt!.Value.AddMinutes(4) });
                orders.Add(order); sequence++;
            }
        }
        db.AddRange(orders); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        foreach (var planned in plannedPoints) planned.Tx.OrderId = planned.Order.OrderId;
        db.AddRange(plannedPoints.Select(x => x.Tx)); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        for (var i = 0; i < members.Count; i++) members[i].Points = memberBalances[i];
        db.UpdateRange(members); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var pendingOrders = new List<Order>();
        var pendingPointTransactions = new List<PointTransaction>();
        var holdingMemberIndexes = Enumerable.Range(0, members.Count).Where(index => memberBalances[index] >= 5).Take(5).ToArray();
        if (holdingMemberIndexes.Length != 5) throw new InvalidOperationException("Not enough member balances for Pending point holds.");
        for (var i = 0; i < 15; i++)
        {
            var bi = i % 15; var qty = 1 + i % 2; var created = nowUtc;
            var holdPoints = i < 5 ? 5 : 0; var mi = i < 5 ? holdingMemberIndexes[i] : -1; var subtotal = books[bi].SellingPrice * qty; var total = subtotal - holdPoints * 1000m;
            var pending = new Order { OrderCode = $"DEMO-PENDING-{i + 1:000}", SaleChannel = i % 2 == 0 ? SaleChannel.Counter : SaleChannel.Kiosk, PaymentMethod = i % 2 == 0 ? PaymentMethod.Cash : PaymentMethod.QR, OrderStatus = OrderStatus.Pending, MemberId = mi >= 0 ? members[mi].MemberId : null, PointsUsed = holdPoints, PointsUsedAmountAtTime = holdPoints * 1000m, SubTotal = subtotal, TotalAmount = total, CreatedAt = created, KioskId = i % 2 == 0 ? null : kiosks[i % kiosks.Count].KioskId, OrderDetails = new List<OrderDetail> { new() { BookId = books[bi].BookId, BookTitleAtTime = books[bi].Title, UnitPriceAtTime = books[bi].SellingPrice, Quantity = qty, LineTotal = subtotal } } };
            if (pending.PaymentMethod == PaymentMethod.QR && i < 4) pending.PaymentTransactions.Add(new PaymentTransaction { ReferenceCode = $"PAY-PENDING-UNDER-{i + 1:000}", Amount = Math.Max(1, total - 10000), Gateway = "SEPAY", CreatedAt = created.AddSeconds(30) });
            pendingOrders.Add(pending);
            books[bi].ReservedQuantity += qty;
        }
        for (var i = 0; i < 15; i++)
        {
            var mi = holdingMemberIndexes[i % holdingMemberIndexes.Length]; var cancelled = new Order { OrderCode = $"DEMO-CANCELLED-{i + 1:000}", SaleChannel = i % 2 == 0 ? SaleChannel.Counter : SaleChannel.Kiosk, PaymentMethod = PaymentMethod.QR, OrderStatus = OrderStatus.Cancelled, MemberId = members[mi].MemberId, PointsUsed = i < 5 ? 5 : 0, PointsUsedAmountAtTime = i < 5 ? 5000 : 0, SubTotal = books[i].SellingPrice, TotalAmount = books[i].SellingPrice - (i < 5 ? 5000 : 0), CreatedAt = nowUtc.AddDays(-1).AddMinutes(-i), KioskId = i % 2 == 0 ? null : kiosks[i % kiosks.Count].KioskId, OrderDetails = new List<OrderDetail> { new() { BookId = books[i].BookId, BookTitleAtTime = books[i].Title, UnitPriceAtTime = books[i].SellingPrice, Quantity = 1, LineTotal = books[i].SellingPrice } } };
            if (i < 10) cancelled.PaymentTransactions.Add(new PaymentTransaction { ReferenceCode = $"PAY-LATE-CANCELLED-{i + 1:000}", Amount = cancelled.TotalAmount + (i % 2 == 0 ? 0 : 5000), Gateway = "SEPAY", CreatedAt = cancelled.CreatedAt.AddHours(2) });
            pendingOrders.Add(cancelled);
        }
        db.AddRange(pendingOrders); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        // Promotion V8 reporting fixtures: ten rows for each lifecycle state.
        // These rows are internally consistent with the linked Order state and snapshots.
        var voucherLedger = new List<VoucherRedemption>();
        var paidVoucherOrders = orders.Take(10).ToList();
        var pendingVoucherOrders = pendingOrders.Where(o => o.OrderStatus == OrderStatus.Pending).Take(10).ToList();
        var releasedVoucherOrders = pendingOrders.Where(o => o.OrderStatus == OrderStatus.Cancelled).Take(10).ToList();
        foreach (var (order, index) in paidVoucherOrders.Select((o, i) => (o, i)))
        {
            var voucher = voucherConfigs[index % voucherConfigs.Count];
            await db.Orders.Where(o => o.OrderId == order.OrderId).ExecuteUpdateAsync(s => s
                .SetProperty(o => o.PromotionId, voucher.PromotionId).SetProperty(o => o.PromotionNameAtTime, voucherPromos[index % voucherPromos.Count].Name)
                .SetProperty(o => o.PromotionTypeAtTime, PromotionType.VoucherDiscount).SetProperty(o => o.VoucherCodeAtTime, voucher.Code)
                .SetProperty(o => o.DiscountAmount, o => o.DiscountAmount + 1000).SetProperty(o => o.TotalAmount, o => o.TotalAmount - 1000));
            await db.PaymentTransactions.Where(x => x.OrderId == order.OrderId && x.Amount == order.TotalAmount).ExecuteUpdateAsync(s => s.SetProperty(x => x.Amount, x => x.Amount - 1000));
            voucherLedger.Add(new VoucherRedemption { PromotionId = voucher.PromotionId, OrderId = order.OrderId, MemberId = order.MemberId, Status = VoucherRedemptionStatus.Redeemed, CreatedAt = order.CreatedAt, RedeemedAt = order.CompletedAt });
        }
        foreach (var (order, index) in pendingVoucherOrders.Select((o, i) => (o, i)))
        {
            var voucher = voucherConfigs[index % voucherConfigs.Count];
            await db.Orders.Where(o => o.OrderId == order.OrderId).ExecuteUpdateAsync(s => s
                .SetProperty(o => o.PromotionId, voucher.PromotionId).SetProperty(o => o.PromotionNameAtTime, voucherPromos[index % voucherPromos.Count].Name)
                .SetProperty(o => o.PromotionTypeAtTime, PromotionType.VoucherDiscount).SetProperty(o => o.VoucherCodeAtTime, voucher.Code)
                .SetProperty(o => o.DiscountAmount, o => o.DiscountAmount + 1000).SetProperty(o => o.TotalAmount, o => o.TotalAmount - 1000));
            voucherLedger.Add(new VoucherRedemption { PromotionId = voucher.PromotionId, OrderId = order.OrderId, MemberId = order.MemberId, Status = VoucherRedemptionStatus.Reserved, CreatedAt = order.CreatedAt });
        }
        foreach (var (order, index) in releasedVoucherOrders.Select((o, i) => (o, i)))
        {
            var voucher = voucherConfigs[index % voucherConfigs.Count];
            await db.Orders.Where(o => o.OrderId == order.OrderId).ExecuteUpdateAsync(s => s
                .SetProperty(o => o.PromotionId, voucher.PromotionId).SetProperty(o => o.PromotionNameAtTime, voucherPromos[index % voucherPromos.Count].Name)
                .SetProperty(o => o.PromotionTypeAtTime, PromotionType.VoucherDiscount).SetProperty(o => o.VoucherCodeAtTime, voucher.Code));
            voucherLedger.Add(new VoucherRedemption { PromotionId = voucher.PromotionId, OrderId = order.OrderId, MemberId = order.MemberId, Status = VoucherRedemptionStatus.Released, CreatedAt = order.CreatedAt, ReleasedAt = order.CreatedAt.AddMinutes(4) });
        }
        db.AddRange(voucherLedger); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        foreach (var (pending, index) in pendingOrders.Where(o => o.OrderStatus == OrderStatus.Pending && o.PointsUsed > 0).Select((order, index) => (order, index)))
        {
            var mi = members.FindIndex(m => m.MemberId == pending.MemberId); memberBalances[mi] -= pending.PointsUsed;
            pendingPointTransactions.Add(new PointTransaction { MemberId = pending.MemberId!.Value, OrderId = pending.OrderId, Type = PointTransactionType.Redeemed, Points = pending.PointsUsed, Description = "Giữ điểm cho đơn Pending demo", CreatedAt = pending.CreatedAt.AddSeconds(10) });
        }
        foreach (var cancelled in pendingOrders.Where(o => o.OrderStatus == OrderStatus.Cancelled && o.PointsUsed > 0))
        {
            pendingPointTransactions.Add(new PointTransaction { MemberId = cancelled.MemberId!.Value, OrderId = cancelled.OrderId, Type = PointTransactionType.Redeemed, Points = cancelled.PointsUsed, Description = "Điểm từng giữ trước khi hủy đơn demo", CreatedAt = cancelled.CreatedAt.AddMinutes(1) });
            pendingPointTransactions.Add(new PointTransaction { MemberId = cancelled.MemberId!.Value, OrderId = cancelled.OrderId, Type = PointTransactionType.Earned, Points = cancelled.PointsUsed, Description = "Hoàn điểm khi hủy đơn demo", CreatedAt = cancelled.CreatedAt.AddMinutes(2) });
        }
        db.AddRange(pendingPointTransactions); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        for (var i = 0; i < members.Count; i++) members[i].Points = memberBalances[i];
        db.UpdateRange(members); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        for (var i = 0; i < books.Count; i++) { var implied = 40 + imported[i] - sold[i]; books[i].StockQuantity = Math.Max(books[i].ReservedQuantity, implied); if (i % 15 == 0) books[i].StockQuantity = books[i].ReservedQuantity; else if (i % 14 == 0) books[i].StockQuantity = books[i].ReservedQuantity + 3; }
        db.UpdateRange(books); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var incidents = Enumerable.Range(1, 120).Select(i => { var created = LocalToUtc(months[(i - 1) % months.Count].AddDays(1 + i % 25).AddHours(10)); return new KioskIncident { KioskId = kiosks[(i - 1) % kiosks.Count].KioskId, ErrorCode = i % 3 == 0 ? "CAMERA_OFFLINE" : i % 3 == 1 ? "PAYMENT_TIMEOUT" : "PRINTER_WARNING", Description = "Sự cố demo, không kích hoạt phần cứng", CreatedAt = created, ResolvedAt = i % 4 == 0 ? null : created.AddHours(2 + i % 8) }; }).ToList();
        db.AddRange(incidents); await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        return new Dictionary<string, string> { ["Admin"] = "admin", ["Manager"] = "manager.demo", ["Staff"] = "staff.demo", ["BookBarcode"] = books[0].Barcode, ["PendingOrder"] = "DEMO-PENDING-001", ["KioskMac"] = kiosks[0].MacAddress };
    }

    private static async Task<ValidationResult> Validate(ApplicationDbContext db)
    {
        var v = new ValidationResult(); var c = await Counts(db);
        var minimum = new Dictionary<string, long> { ["Categories"] = 15, ["Areas"] = 15, ["Books"] = 60, ["Users"] = 20, ["Members"] = 300, ["PointTransactions"] = 3000, ["Employees"] = 20, ["SalaryPayments"] = 600, ["WorkShifts"] = 600, ["EmployeeShiftAssignments"] = 1800, ["Suppliers"] = 20, ["ImportReceipts"] = 720, ["ImportReceiptDetails"] = 3600, ["Orders"] = 12000, ["OrderDetails"] = 30000, ["PaymentTransactions"] = 10000, ["Promotions"] = 150, ["PromotionOrderDiscounts"] = 60, ["PromotionOrderDiscountTiers"] = 180, ["PromotionProductDiscounts"] = 180, ["PromotionVoucherDiscounts"] = 10, ["VoucherRedemptions"] = 30, ["Kiosks"] = 12, ["KioskIncidents"] = 120 };
        foreach (var x in minimum) if (c[x.Key] < x.Value) v.Errors.Add($"{x.Key}={c[x.Key]} < {x.Value}");
        if (await db.Books.AnyAsync(b => b.StockQuantity < 0 || b.ReservedQuantity < 0 || b.ReservedQuantity > b.StockQuantity)) v.Errors.Add("Invalid inventory.");
        if (await db.Orders.AnyAsync(o => o.OrderStatus == OrderStatus.Paid && (!o.CompletedAt.HasValue || o.TotalAmount <= 0))) v.Errors.Add("Invalid Paid order.");
        if (await db.Orders.AnyAsync(o => o.OrderStatus != OrderStatus.Paid && o.CompletedAt.HasValue)) v.Errors.Add("Non-Paid CompletedAt found.");
        if (await db.Orders.AnyAsync(o => o.TotalAmount != o.SubTotal - o.DiscountAmount - o.PointsUsedAmountAtTime || o.TotalAmount <= 0)) v.Errors.Add("Order total formula mismatch.");
        if (await db.OrderDetails.AnyAsync(d => d.Quantity <= 0 || d.UnitPriceAtTime <= 0 || d.LineTotal != d.UnitPriceAtTime * d.Quantity || d.DiscountPerUnitAtTime < 0)) v.Errors.Add("Order detail snapshot mismatch.");
        var orderLineTotals = await db.OrderDetails.GroupBy(d => d.OrderId).Select(g => new { OrderId = g.Key, Total = g.Sum(x => x.LineTotal) }).ToDictionaryAsync(x => x.OrderId, x => x.Total);
        if ((await db.Orders.Select(o => new { o.OrderId, o.SubTotal }).ToListAsync()).Any(o => o.SubTotal != orderLineTotals.GetValueOrDefault(o.OrderId))) v.Errors.Add("Order subtotal does not match details.");
        var importTotals = await db.ImportReceiptDetails.GroupBy(d => d.ImportReceiptId).Select(g => new { Id = g.Key, Total = g.Sum(x => x.CostPrice * x.Quantity) }).ToDictionaryAsync(x => x.Id, x => x.Total);
        if ((await db.ImportReceipts.Select(r => new { r.ImportReceiptId, r.TotalAmount }).ToListAsync()).Any(r => r.TotalAmount != importTotals.GetValueOrDefault(r.ImportReceiptId))) v.Errors.Add("Import total does not match details.");
        if (await db.SalaryPayments.AnyAsync(s => s.NetSalary != s.BaseSalarySnapshot + s.AllowanceAmount - s.DeductionAmount)) v.Errors.Add("Salary formula mismatch.");
        var monthly = await db.Orders.Where(o => o.OrderStatus == OrderStatus.Paid && o.CompletedAt.HasValue && o.CompletedAt.Value < new DateTime(2026, 1, 1)).GroupBy(o => new { Year = o.CompletedAt!.Value.AddHours(7).Year, Month = o.CompletedAt.Value.AddHours(7).Month }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        foreach (var year in Enumerable.Range(2021, 5)) foreach (var month in Enumerable.Range(1, 12)) if (!monthly.Any(x => x.Key.Year == year && x.Key.Month == month && x.Count >= 100)) v.Errors.Add($"Missing >=100 Paid for {year}-{month:00}");
        var reserved = await db.OrderDetails.Where(d => d.Order!.OrderStatus == OrderStatus.Pending).GroupBy(d => d.BookId).Select(g => new { g.Key, Qty = g.Sum(x => x.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Qty);
        var bookStock = await db.Books.Select(b => new { b.BookId, b.ReservedQuantity }).ToListAsync(); if (bookStock.Any(b => b.ReservedQuantity != reserved.GetValueOrDefault(b.BookId))) v.Errors.Add("ReservedQuantity mismatch.");
        var ledger = await db.PointTransactions.GroupBy(p => p.MemberId).Select(g => new { MemberId = g.Key, Balance = g.Sum(x => x.Type == PointTransactionType.Earned ? x.Points : -x.Points) }).ToDictionaryAsync(x => x.MemberId, x => x.Balance);
        var memberPoints = await db.Members.Select(m => new { m.MemberId, m.Points }).ToListAsync(); if (memberPoints.Any(m => m.Points != ledger.GetValueOrDefault(m.MemberId) || m.Points < 0)) v.Errors.Add("Member point ledger mismatch.");
        var memberMonths = await db.Members.GroupBy(m => new { Year = m.CreatedAt.AddHours(7).Year, Month = m.CreatedAt.AddHours(7).Month }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        foreach (var month in Months(new DateTime(2021, 1, 1), new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1))) if (!memberMonths.Any(x => x.Key.Year == month.Year && x.Key.Month == month.Month && x.Count >= 5)) v.Errors.Add($"Missing five member registrations for {month:yyyy-MM}.");
        var importMonths = await db.ImportReceipts.GroupBy(r => new { Year = r.CreatedAt.AddHours(7).Year, Month = r.CreatedAt.AddHours(7).Month }).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        foreach (var month in Months(new DateTime(2021, 1, 1), new DateTime(2025, 12, 1))) if (!importMonths.Any(x => x.Key.Year == month.Year && x.Key.Month == month.Month && x.Count >= 10)) v.Errors.Add($"Missing ten imports for {month:yyyy-MM}.");
        if (await db.Orders.AnyAsync(o => o.SaleChannel == SaleChannel.Kiosk && o.PaymentMethod == PaymentMethod.Cash)) v.Errors.Add("Kiosk Cash order found.");
        if (await db.PaymentTransactions.CountAsync(p => p.ReferenceCode.StartsWith("PAY-EXTRA-OVER-")) < 10 || await db.PaymentTransactions.CountAsync(p => p.ReferenceCode.StartsWith("PAY-EXTRA-UNDER-")) < 10 || await db.PaymentTransactions.CountAsync(p => p.ReferenceCode.StartsWith("PAY-LATE-CANCELLED-")) < 10 || await db.PaymentTransactions.CountAsync(p => p.ReferenceCode.StartsWith("PAY-PENDING-UNDER-")) < 2) v.Errors.Add("Payment reconciliation coverage missing.");
        if (await db.Orders.CountAsync(o => o.OrderStatus == OrderStatus.Pending) < 10 || await db.Orders.CountAsync(o => o.OrderStatus == OrderStatus.Cancelled) < 10 || await db.Orders.CountAsync(o => o.OrderStatus == OrderStatus.Paid) < 10000) v.Errors.Add("Order status coverage missing.");
        if (await db.Orders.CountAsync(o => o.OrderStatus == OrderStatus.Pending && o.PointsUsed > 0) < 5 || await db.PointTransactions.CountAsync(p => p.Description == "Hoàn điểm khi hủy đơn demo") < 5) v.Errors.Add("Point hold/refund coverage missing.");
        var emptyCategoryCount = await db.Categories.CountAsync(c => !c.Books.Any()); if (emptyCategoryCount < 2) v.Errors.Add("Empty category coverage missing.");
        if (await db.Books.CountAsync(b => !db.OrderDetails.Any(d => d.BookId == b.BookId)) < 2) v.Errors.Add("Never-sold book coverage missing.");
        if (!await db.ImportReceipts.AnyAsync(r => !r.Supplier!.IsActive) || !await db.EmployeeShiftAssignments.AnyAsync(a => !a.Employee!.IsActive) || !await db.SalaryPayments.AnyAsync(s => !s.Employee!.IsActive)) v.Errors.Add("Inactive supplier/employee history coverage missing.");
        if (!await db.WorkShifts.AnyAsync(s => s.EndTime < s.StartTime) || !await db.WorkShifts.AnyAsync(s => !s.Assignments.Any()) || !await db.WorkShifts.AnyAsync(s => s.Assignments.Count == 1)) v.Errors.Add("Overnight/unassigned/single-assignment shift coverage missing.");
        var shiftRows = await db.WorkShifts.Select(s => new { s.WorkShiftId, s.WorkDate, s.StartTime, s.EndTime, s.Status }).ToListAsync();
        var employeeHireDates = (await db.Employees.Select(e => new { e.EmployeeId, e.HireDate }).ToListAsync()).ToDictionary(e => e.EmployeeId, e => e.HireDate.HasValue ? DateOnly.FromDateTime(e.HireDate.Value) : DateOnly.MinValue);
        var assignmentRows = await db.EmployeeShiftAssignments.Select(a => new { a.EmployeeId, a.WorkShiftId, a.WorkedHours, a.IsActive }).ToListAsync();
        var shiftById = shiftRows.ToDictionary(s => s.WorkShiftId);
        if (assignmentRows.Any(a => shiftById[a.WorkShiftId].WorkDate < employeeHireDates[a.EmployeeId])) v.Errors.Add("Assignment before hire date found.");
        if (assignmentRows.Any(a => { var shift = shiftById[a.WorkShiftId]; var duration = shift.EndTime > shift.StartTime ? (decimal)(shift.EndTime - shift.StartTime).TotalHours : (decimal)((TimeSpan.FromHours(24) - (shift.StartTime - TimeOnly.MinValue)) + (shift.EndTime - TimeOnly.MinValue)).TotalHours; return a.WorkedHours < 0 || a.WorkedHours > duration || shift.Status == WorkShiftStatus.Open && a.WorkedHours.HasValue; })) v.Errors.Add("Worked-hours/shift-state mismatch.");
        var finalizedHours = assignmentRows.Where(a => a.IsActive && a.WorkedHours.HasValue && shiftById[a.WorkShiftId].Status == WorkShiftStatus.Finalized).GroupBy(a => (a.EmployeeId, shiftById[a.WorkShiftId].WorkDate.Year, shiftById[a.WorkShiftId].WorkDate.Month)).ToDictionary(g => g.Key, g => g.Sum(x => x.WorkedHours!.Value));
        var partTimeSalaryRows = await db.SalaryPayments.Where(s => s.EmploymentTypeSnapshot == EmploymentType.PartTime).Select(s => new { s.EmployeeId, s.PayYear, s.PayMonth, s.WorkedHoursSnapshot, s.HourlyRateSnapshot, s.BaseSalarySnapshot }).ToListAsync();
        if (partTimeSalaryRows.Any(s => s.WorkedHoursSnapshot != finalizedHours.GetValueOrDefault((s.EmployeeId, s.PayYear, s.PayMonth)) || s.BaseSalarySnapshot != decimal.Round((s.WorkedHoursSnapshot ?? 0) * (s.HourlyRateSnapshot ?? 0), 0, MidpointRounding.AwayFromZero))) v.Errors.Add("Part-time salary source mismatch.");
        var totalRevenue = await db.Orders.Where(o => o.OrderStatus == OrderStatus.Paid).SumAsync(o => o.TotalAmount);
        var channelRevenue = await db.Orders.Where(o => o.OrderStatus == OrderStatus.Paid && o.SaleChannel == SaleChannel.Counter).SumAsync(o => o.TotalAmount) + await db.Orders.Where(o => o.OrderStatus == OrderStatus.Paid && o.SaleChannel == SaleChannel.Kiosk).SumAsync(o => o.TotalAmount);
        var paymentRevenue = await db.Orders.Where(o => o.OrderStatus == OrderStatus.Paid && o.PaymentMethod == PaymentMethod.Cash).SumAsync(o => o.TotalAmount) + await db.Orders.Where(o => o.OrderStatus == OrderStatus.Paid && o.PaymentMethod == PaymentMethod.QR).SumAsync(o => o.TotalAmount);
        if (totalRevenue != channelRevenue || totalRevenue != paymentRevenue) v.Errors.Add("Revenue partition mismatch.");
        if (!await db.Categories.AnyAsync(x => x.Name == "Sách Thiếu Nhi") || !await db.Categories.AnyAsync(x => x.Name == "Công Nghệ Thông Tin") || !await db.Categories.AnyAsync(x => x.Name == "Văn Học")) v.Errors.Add("DbInitializer category natural keys missing.");
        if (!await db.Areas.AnyAsync(x => x.Name == "Kệ A1 - Tầng 1") || !await db.Areas.AnyAsync(x => x.Name == "Kệ B2 - Tầng 2")) v.Errors.Add("DbInitializer area natural keys missing.");
        if (!await db.Books.AnyAsync(x => x.Barcode == "8935244878235") || !await db.Books.AnyAsync(x => x.Barcode == "9780132350884") || !await db.Books.AnyAsync(x => x.Barcode == "8936049520011")) v.Errors.Add("DbInitializer book natural keys missing.");
        if (!await db.Promotions.AnyAsync(x => x.Name == "Khai trương Kiosk") || !await db.Kiosks.AnyAsync(x => x.MacAddress == "00-14-22-01-23-45") || !await db.Users.AnyAsync(x => x.Username == "admin")) v.Errors.Add("DbInitializer promotion, kiosk, or admin natural key missing.");
        var credentialHashes = await db.Users.Where(x => x.Username == "admin" || x.Username == "admin.demo" || x.Username == "manager.demo" || x.Username == "staff.demo").Select(x => x.PasswordHash).ToListAsync();
        if (credentialHashes.Count != 4 || credentialHashes.Any(x => !BCrypt.Net.BCrypt.Verify("admin123", x))) v.Errors.Add("Demo credentials do not verify with BCrypt.");
        v.Passed = v.Errors.Count == 0; return v;
    }

    private static async Task<Dictionary<string, object>> Aggregates(ApplicationDbContext db)
    {
        var paid = db.Orders.AsNoTracking().Where(o => o.OrderStatus == OrderStatus.Paid && o.CompletedAt.HasValue);
        var revenue = await paid.GroupBy(o => new { Year = o.CompletedAt!.Value.AddHours(7).Year, Month = o.CompletedAt.Value.AddHours(7).Month }).Select(g => new { g.Key.Year, g.Key.Month, Revenue = g.Sum(x => x.TotalAmount), Orders = g.Count() }).OrderBy(x => x.Year).ThenBy(x => x.Month).ToListAsync();
        var yearly = await paid.GroupBy(o => o.CompletedAt!.Value.AddHours(7).Year).Select(g => new { Year = g.Key, Revenue = g.Sum(x => x.TotalAmount), Orders = g.Count() }).OrderBy(x => x.Year).ToListAsync();
        var quarterly = await paid.GroupBy(o => new { Year = o.CompletedAt!.Value.AddHours(7).Year, Quarter = (o.CompletedAt.Value.AddHours(7).Month - 1) / 3 + 1 }).Select(g => new { g.Key.Year, g.Key.Quarter, Revenue = g.Sum(x => x.TotalAmount), Orders = g.Count() }).OrderBy(x => x.Year).ThenBy(x => x.Quarter).ToListAsync();
        var topBooks = await db.OrderDetails.AsNoTracking().Where(d => d.Order!.OrderStatus == OrderStatus.Paid).GroupBy(d => new { d.BookId, d.BookTitleAtTime }).Select(g => new { g.Key.BookId, Title = g.Key.BookTitleAtTime, Quantity = g.Sum(x => x.Quantity), Revenue = g.Sum(x => x.LineTotal - x.DiscountPerUnitAtTime * x.Quantity) }).OrderByDescending(x => x.Quantity).ThenBy(x => x.BookId).Take(5).ToListAsync();
        var topCategories = await db.OrderDetails.AsNoTracking().Where(d => d.Order!.OrderStatus == OrderStatus.Paid).GroupBy(d => new { d.Book!.CategoryId, d.Book.Category!.Name }).Select(g => new { g.Key.CategoryId, Category = g.Key.Name, Quantity = g.Sum(x => x.Quantity), Revenue = g.Sum(x => x.LineTotal - x.DiscountPerUnitAtTime * x.Quantity) }).OrderByDescending(x => x.Revenue).Take(5).ToListAsync();
        var topSuppliers = await db.ImportReceiptDetails.AsNoTracking().GroupBy(d => new { d.ImportReceipt!.SupplierId, d.ImportReceipt.Supplier!.Name }).Select(g => new { g.Key.SupplierId, Supplier = g.Key.Name, Quantity = g.Sum(x => x.Quantity), ImportValue = g.Sum(x => x.CostPrice * x.Quantity) }).OrderByDescending(x => x.ImportValue).Take(5).ToListAsync();
        var topMembers = await paid.Where(o => o.MemberId.HasValue).GroupBy(o => new { o.MemberId, o.Member!.FullName }).Select(g => new { MemberId = g.Key.MemberId!.Value, Member = g.Key.FullName, Orders = g.Count(), Revenue = g.Sum(x => x.TotalAmount) }).OrderByDescending(x => x.Revenue).Take(5).ToListAsync();
        var topPromotions = await paid.Where(o => o.PromotionId.HasValue).GroupBy(o => new { o.PromotionId, o.PromotionNameAtTime }).Select(g => new { PromotionId = g.Key.PromotionId!.Value, Promotion = g.Key.PromotionNameAtTime, Uses = g.Count(), Discount = g.Sum(x => x.DiscountAmount) }).OrderByDescending(x => x.Uses).Take(5).ToListAsync();
        var topEmployees = await paid.Where(o => o.EmployeeShiftAssignmentId.HasValue && o.EmployeeCodeAtTime != null).GroupBy(o => new { o.EmployeeCodeAtTime, o.EmployeeNameAtTime }).Select(g => new { EmployeeCode = g.Key.EmployeeCodeAtTime, Employee = g.Key.EmployeeNameAtTime, Orders = g.Count(), Revenue = g.Sum(x => x.TotalAmount) }).OrderByDescending(x => x.Revenue).Take(5).ToListAsync();
        return new Dictionary<string, object>
        {
            ["MonthlyRevenue"] = revenue, ["YearlyRevenue"] = yearly, ["QuarterlyRevenue"] = quarterly,
            ["TotalRevenue"] = await paid.SumAsync(o => o.TotalAmount), ["PosRevenue"] = await paid.Where(o => o.SaleChannel == SaleChannel.Counter).SumAsync(o => o.TotalAmount), ["KioskRevenue"] = await paid.Where(o => o.SaleChannel == SaleChannel.Kiosk).SumAsync(o => o.TotalAmount), ["CashRevenue"] = await paid.Where(o => o.PaymentMethod == PaymentMethod.Cash).SumAsync(o => o.TotalAmount), ["QrRevenue"] = await paid.Where(o => o.PaymentMethod == PaymentMethod.QR).SumAsync(o => o.TotalAmount),
            ["ImportValue"] = await db.ImportReceipts.SumAsync(r => r.TotalAmount), ["ImportQuantity"] = await db.ImportReceiptDetails.SumAsync(d => d.Quantity),
            ["PointsEarned"] = await db.PointTransactions.Where(p => p.Type == PointTransactionType.Earned).SumAsync(p => p.Points), ["PointsRedeemed"] = await db.PointTransactions.Where(p => p.Type == PointTransactionType.Redeemed).SumAsync(p => p.Points),
            ["FinalizedWorkedHours"] = await db.EmployeeShiftAssignments.Where(a => a.IsActive && a.WorkShift!.Status == WorkShiftStatus.Finalized && a.WorkedHours.HasValue).SumAsync(a => a.WorkedHours!.Value), ["PaidSalary"] = await db.SalaryPayments.Where(s => s.Status == SalaryPaymentStatus.Paid).SumAsync(s => s.NetSalary),
            ["TopBooks"] = topBooks, ["TopCategories"] = topCategories, ["TopSuppliers"] = topSuppliers, ["TopMembers"] = topMembers, ["TopPromotions"] = topPromotions, ["TopEmployees"] = topEmployees
        };
    }

    private static async Task<Dictionary<string, long>> Counts(ApplicationDbContext db) => new() { ["Categories"] = await db.Categories.LongCountAsync(), ["Areas"] = await db.Areas.LongCountAsync(), ["Books"] = await db.Books.LongCountAsync(), ["Users"] = await db.Users.LongCountAsync(), ["Members"] = await db.Members.LongCountAsync(), ["PointTransactions"] = await db.PointTransactions.LongCountAsync(), ["Employees"] = await db.Employees.LongCountAsync(), ["SalaryPayments"] = await db.SalaryPayments.LongCountAsync(), ["WorkShifts"] = await db.WorkShifts.LongCountAsync(), ["EmployeeShiftAssignments"] = await db.EmployeeShiftAssignments.LongCountAsync(), ["Suppliers"] = await db.Suppliers.LongCountAsync(), ["ImportReceipts"] = await db.ImportReceipts.LongCountAsync(), ["ImportReceiptDetails"] = await db.ImportReceiptDetails.LongCountAsync(), ["Orders"] = await db.Orders.LongCountAsync(), ["OrderDetails"] = await db.OrderDetails.LongCountAsync(), ["PaymentTransactions"] = await db.PaymentTransactions.LongCountAsync(), ["Promotions"] = await db.Promotions.LongCountAsync(), ["PromotionOrderDiscounts"] = await db.PromotionOrderDiscounts.LongCountAsync(), ["PromotionOrderDiscountTiers"] = await db.PromotionOrderDiscountTiers.LongCountAsync(), ["PromotionProductDiscounts"] = await db.PromotionProductDiscounts.LongCountAsync(), ["PromotionVoucherDiscounts"] = await db.PromotionVoucherDiscounts.LongCountAsync(), ["VoucherRedemptions"] = await db.VoucherRedemptions.LongCountAsync(), ["Kiosks"] = await db.Kiosks.LongCountAsync(), ["KioskIncidents"] = await db.KioskIncidents.LongCountAsync() };

    private static async Task WriteLocalArtifacts(SeedReport report)
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), "scratch", "demo-seed"); Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "demo-credentials.local.txt"), "LOCAL DEMO ONLY - DO NOT COMMIT\nadmin / admin123\nadmin.demo / admin123\nmanager.demo / admin123\nstaff.demo / admin123\n");
        await File.WriteAllTextAsync(Path.Combine(root, "seed-report.local.json"), System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    private static IEnumerable<DateTime> Months(DateTime start, DateTime end) { for (var x = start; x <= end; x = x.AddMonths(1)) yield return x; }
    private static DateTime Utc(int y, int m, int d) => new(y, m, d, 3, 0, 0, DateTimeKind.Utc);
    private static DateTime LocalToUtc(DateTime local) => DateTime.SpecifyKind(local.AddHours(-7), DateTimeKind.Utc);
    private static string BookTitle(int i) { var names = new[] { "Dế Mèn Phiêu Lưu Ký", "Clean Code", "Nhà Giả Kim", "Tuổi Trẻ Đáng Giá Bao Nhiêu", "Đắc Nhân Tâm", "Tư Duy Nhanh Và Chậm", "Sapiens", "Hoàng Tử Bé", "Mắt Biếc", "Cho Tôi Xin Một Vé Đi Tuổi Thơ", "Lược Sử Thời Gian", "Thiên Tài Bên Trái Kẻ Điên Bên Phải", "Kinh Tế Học Hài Hước", "Muôn Kiếp Nhân Sinh", "Cây Cam Ngọt Của Tôi", "Đi Tìm Lẽ Sống", "Rừng Na Uy", "Kafka Bên Bờ Biển", "Nghệ Thuật Tinh Tế Của Việc Đếch Quan Tâm", "Atomic Habits" }; return $"{names[(i - 1) % names.Length]} - Bản {((i - 1) / names.Length) + 1}"; }

}

sealed class SeedReport { public bool Success { get; set; } public string Database { get; set; } = ""; public Dictionary<string, long> Before { get; set; } = new(); public Dictionary<string, long> After { get; set; } = new(); public ValidationResult Validation { get; set; } = new(); public Dictionary<string, object> Aggregates { get; set; } = new(); public Dictionary<string, string> RepresentativeCodes { get; set; } = new(); }
sealed class ValidationResult { public bool Passed { get; set; } public List<string> Errors { get; set; } = new(); }
