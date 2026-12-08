/*
 BookKiosk | CLEAN & RESEED DEMO V9 — SQL Server / SSMS
 Source: main 5bcf2d657ccc0c2b12266e377a7118b0f39d9bcc
 EF migration required: 20261206151544_AddPromotionV9ConditionalStacking
 IMPORTANT: Select BookKiosk_Dev in SSMS, stop API/CMS/Kiosk/background jobs.
 PREVIEW = read-only. APPLY = backup+verify, delete all 25 business tables, seed, validate, commit.
 TRIAL = same write transaction then rollback (identity counters may advance; prefer disposable copy).
 Never use on production. Do not execute selected fragments; execute whole batch.
 Synthetic demo credentials: admin / manager_demo / staff_demo — BookDemo2026!
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Mode varchar(10) = 'APPLY'; -- PREVIEW | TRIAL | APPLY
DECLARE @ExpectedServer nvarchar(256) = N'MSI'; -- paste ServerName returned by PREVIEW
DECLARE @ExpectedDb sysname = N'BookKiosk_Dev';
DECLARE @AsOfUtc datetime2(0) = SYSUTCDATETIME();
DECLARE @NowLocal datetime2(0) = DATEADD(hour,7,@AsOfUtc);
DECLARE @Today date = CONVERT(date,@NowLocal);
DECLARE @Start date = DATEFROMPARTS(YEAR(@Today)-4,1,1); -- 2022-01-01 for 2026
DECLARE @MonthStart date = DATEFROMPARTS(YEAR(@Today),MONTH(@Today),1);
DECLARE @Months int = DATEDIFF(month,@Start,@MonthStart)+1;
DECLARE @LastMonth int = @Months-1;
DECLARE @Server nvarchar(256) = CONVERT(nvarchar(256),SERVERPROPERTY('ServerName'));
DECLARE @BackupFile nvarchar(4000) = NULL;
DECLARE @PasswordHash nvarchar(100) = N'$2a$11$6oYi2VqJyDxX7Lv0pfqHKOKUs3HbfpvXaFqLSl5AYcFfk0uy0FAN2';
-- Change first kiosk MAC only if you know the actual configured demo device MAC.
DECLARE @DemoKioskMac varchar(50) = '00-14-22-01-23-45';

IF @@TRANCOUNT <> 0 THROW 51000, 'Open transaction detected. Start a new SSMS query window.', 1;
IF @Mode NOT IN ('PREVIEW','TRIAL','APPLY') THROW 51000, 'Invalid mode.', 1;
IF DB_NAME() <> @ExpectedDb OR @ExpectedDb <> N'BookKiosk_Dev'
    THROW 51000, 'Select exactly BookKiosk_Dev. Script refuses all other databases.', 1;
IF DATABASEPROPERTYEX(DB_NAME(),'Status') <> 'ONLINE' OR DATABASEPROPERTYEX(DB_NAME(),'Updateability') <> 'READ_WRITE'
    THROW 51000, 'Target must be online and writable.', 1;
IF OBJECT_ID(N'dbo.__EFMigrationsHistory',N'U') IS NULL
    THROW 51000, 'EF migration history missing. Do not bootstrap using init.sql.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId='20261206151544_AddPromotionV9ConditionalStacking')
    THROW 51000, 'Promotion V9 migration missing. Apply current EF migrations before seeding.', 1;
IF EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId > '20261206151544_AddPromotionV9ConditionalStacking')
    THROW 51000, 'Database migration is newer than reviewed schema; re-audit before seeding.', 1;
DECLARE @Tables table(Name sysname PRIMARY KEY);
INSERT @Tables VALUES ('Categories'),('Areas'),('Books'),('Users'),('Members'),('PointTransactions'),('Employees'),('SalaryPayments'),('WorkShifts'),('EmployeeShiftAssignments'),('Suppliers'),('ImportReceipts'),('ImportReceiptDetails'),('Orders'),('OrderDetails'),('OrderAppliedPromotions'),('PaymentTransactions'),('Promotions'),('PromotionOrderDiscounts'),('PromotionOrderDiscountTiers'),('PromotionProductDiscounts'),('PromotionVoucherDiscounts'),('VoucherRedemptions'),('Kiosks'),('KioskIncidents');
IF EXISTS(SELECT 1 FROM @Tables WHERE OBJECT_ID(N'dbo.'+QUOTENAME(Name),N'U') IS NULL)
    THROW 51000, 'One or more required business tables are missing.', 1;
IF EXISTS(SELECT 1 FROM sys.tables t WHERE t.schema_id=SCHEMA_ID('dbo') AND t.name<>'__EFMigrationsHistory' AND NOT EXISTS(SELECT 1 FROM @Tables x WHERE x.Name=t.name))
    THROW 51000, 'Unexpected dbo table; review schema drift before destructive seeding.', 1;
IF EXISTS(SELECT 1 FROM sys.foreign_keys WHERE is_disabled=1 OR is_not_trusted=1)
    OR EXISTS(SELECT 1 FROM sys.check_constraints WHERE is_disabled=1 OR is_not_trusted=1)
    THROW 51000, 'Disabled/untrusted constraints detected. Repair separately.', 1;
IF COL_LENGTH('dbo.Orders','PromotionTierLevelAtTime') IS NULL OR COL_LENGTH('dbo.Orders','EmployeeShiftAssignmentId') IS NULL
   OR COL_LENGTH('dbo.SalaryPayments','WorkedHoursSnapshot') IS NULL OR COL_LENGTH('dbo.Suppliers','ContactName') IS NULL
   OR COL_LENGTH('dbo.OrderAppliedPromotions','VoucherCodeAtTime') IS NULL
    THROW 51000, 'Schema drift detected.', 1;
SELECT @Mode AS Mode,@Server AS ServerName,DB_NAME() AS DatabaseName,@Start AS FirstMonth,@Today AS AsOfVietnamDate,@Months AS MonthBuckets,@AsOfUtc AS AsOfUtc;
SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
SELECT t.name AS TableName,SUM(p.rows) AS BeforeRows FROM sys.tables t JOIN sys.partitions p ON p.object_id=t.object_id AND p.index_id IN(0,1) WHERE t.name IN(SELECT Name FROM @Tables) AND t.schema_id=SCHEMA_ID('dbo') GROUP BY t.name ORDER BY t.name;
SELECT 'Invalid member mobile' AS Audit,COUNT_BIG(*) AS Violations FROM dbo.Members WHERE LEN(PhoneNumber)<>10 OR PhoneNumber COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%' OR LEFT(PhoneNumber,2) NOT IN('03','05','07','08','09')
UNION ALL SELECT 'Invalid supplier phone',COUNT_BIG(*) FROM dbo.Suppliers WHERE PhoneNumber IS NULL OR PhoneNumber COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%' OR NOT ((LEN(PhoneNumber)=10 AND LEFT(PhoneNumber,2) IN('03','05','07','08','09')) OR (LEN(PhoneNumber)=11 AND LEFT(PhoneNumber,2)='02'))
UNION ALL SELECT 'Invalid username',COUNT_BIG(*) FROM dbo.Users WHERE LEN(Username) NOT BETWEEN 3 AND 50 OR Username COLLATE Latin1_General_100_BIN2 LIKE '%[^A-Za-z0-9_]%'
UNION ALL SELECT 'Fractional order money',COUNT_BIG(*) FROM dbo.Orders WHERE SubTotal<>FLOOR(SubTotal) OR DiscountAmount<>FLOOR(DiscountAmount) OR TotalAmount<>FLOOR(TotalAmount)
UNION ALL SELECT 'Discounted orders without V9 snapshot',COUNT_BIG(*) FROM dbo.Orders o WHERE o.DiscountAmount>0 AND NOT EXISTS(SELECT 1 FROM dbo.OrderAppliedPromotions p WHERE p.OrderId=o.OrderId);
IF @Mode='PREVIEW' RETURN;
IF @ExpectedServer=N'' OR @ExpectedServer<>@Server THROW 51000, 'Copy ServerName from PREVIEW into @ExpectedServer before proceeding.',1;
-- At least one completed day this month and enough time for current-day demo fixtures.
IF DAY(@Today)=1 OR CONVERT(time,@NowLocal)<'00:45:00' OR CONVERT(time,@NowLocal)>='23:59:00' THROW 51000,'Run on day 2 or later between 00:45 and 23:58 Vietnam time.',1;
IF @Mode='APPLY'
BEGIN
    DECLARE @BackupDir nvarchar(4000)=CONVERT(nvarchar(4000),SERVERPROPERTY('InstanceDefaultBackupPath'));
    IF NULLIF(@BackupDir,N'') IS NULL THROW 51000,'Cannot resolve SQL Server backup directory. No data changed.',1;
    DECLARE @Sep nchar(1)=CASE WHEN CHARINDEX(N'/',@BackupDir)>0 THEN N'/' ELSE N'\' END;
    SET @BackupFile=@BackupDir+CASE WHEN RIGHT(@BackupDir,1) IN(N'/',N'\') THEN N'' ELSE @Sep END+N'BookKiosk_Dev_before_V9_'+REPLACE(CONVERT(varchar(19),@AsOfUtc,126),':','')+N'_'+CONVERT(nvarchar(36),NEWID())+N'.bak';
    BACKUP DATABASE [BookKiosk_Dev] TO DISK=@BackupFile WITH COPY_ONLY,CHECKSUM,INIT;
    RESTORE VERIFYONLY FROM DISK=@BackupFile WITH CHECKSUM;
    SELECT @BackupFile AS VerifiedBackup;
END;

-- Drop only this session's seed staging tables from an earlier successful execution.
DROP TABLE IF EXISTS #N,#Months,#Days,#Plan,#Cart,#Demand,#ImportLines,#Gross,#Applied,#Balance,#Final,#Ledger;
-- All destructive operations are within this transaction; no migration or schema changes.
BEGIN TRY
BEGIN TRANSACTION;
DECLARE @LockResult int;
EXEC @LockResult=sys.sp_getapplock @Resource=N'BookKiosk_Demo_Reseed_V9',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=0;
IF @LockResult<0 THROW 51000,'Another seed transaction is running.',1;

DELETE dbo.KioskIncidents;
DELETE dbo.PaymentTransactions;
DELETE dbo.PointTransactions;
DELETE dbo.VoucherRedemptions;
DELETE dbo.OrderAppliedPromotions;
DELETE dbo.OrderDetails;
DELETE dbo.Orders;
DELETE dbo.EmployeeShiftAssignments;
DELETE dbo.SalaryPayments;
DELETE dbo.WorkShifts;
DELETE dbo.ImportReceiptDetails;
DELETE dbo.ImportReceipts;
DELETE dbo.PromotionProductDiscounts;
DELETE dbo.PromotionOrderDiscountTiers;
DELETE dbo.PromotionOrderDiscounts;
DELETE dbo.PromotionVoucherDiscounts;
DELETE dbo.Promotions;
DELETE dbo.Books;
DELETE dbo.Employees;
DELETE dbo.Kiosks;
DELETE dbo.Members;
DELETE dbo.Suppliers;
DELETE dbo.Users;
DELETE dbo.Categories;
DELETE dbo.Areas;

-- Stable explicit IDs keep all seed relationships deterministic; no DBCC reseed needed.
-- In SQL Server identity counters are not transactional; TRIAL can leave harmless ID gaps.
CREATE TABLE #N(n int PRIMARY KEY);
;WITH d AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) x(n))
INSERT #N SELECT a.n+10*b.n+100*c.n+1000*e.n+10000*f.n+1 FROM d a CROSS JOIN d b CROSS JOIN d c CROSS JOIN d e CROSS JOIN d f;
CREATE TABLE #Months(M int PRIMARY KEY, StartDay date NOT NULL, EndDay date NOT NULL);
INSERT #Months SELECT n-1,DATEADD(month,n-1,@Start),DATEADD(month,n,@Start) FROM #N WHERE n<=@Months;
CREATE TABLE #Days(D int PRIMARY KEY, DayDate date NOT NULL, M int NOT NULL);
INSERT #Days SELECT n-1,DATEADD(day,n-1,@Start),DATEDIFF(month,@Start,DATEADD(day,n-1,@Start)) FROM #N WHERE n<=DATEDIFF(day,@Start,@Today);
DECLARE @BaseAt datetime2(0)=DATEADD(day,-60,CONVERT(datetime2(0),@Start));

SET IDENTITY_INSERT dbo.Categories ON;
INSERT dbo.Categories(CategoryId,Name,Description,IsActive,CreatedAt)
SELECT n,Name,N'Danh mục sách demo',IIF(n<=12 OR n=14,1,0),@BaseAt FROM (VALUES
(1,N'Sách Thiếu Nhi'),(2,N'Công Nghệ Thông Tin'),(3,N'Văn Học'),(4,N'Kinh tế'),(5,N'Kỹ năng sống'),(6,N'Ngoại ngữ'),(7,N'Khoa học'),(8,N'Lịch sử'),(9,N'Tâm lý'),(10,N'Giáo dục'),(11,N'Nghệ thuật'),(12,N'Truyện tranh'),(13,N'Sách ngừng kinh doanh'),(14,N'Danh mục mới - chưa có sách'),(15,N'Danh mục lưu trữ')) v(n,Name);
SET IDENTITY_INSERT dbo.Categories OFF;
UPDATE dbo.Categories SET UpdatedAt=DATEADD(hour,-7,CONVERT(datetime2(0),DATEFROMPARTS(YEAR(@Today)-1,1,1))) WHERE CategoryId=13;
SET IDENTITY_INSERT dbo.Areas ON;
INSERT dbo.Areas(AreaId,Name,MapCoordinates,IsActive,CreatedAt)
SELECT n,CASE n WHEN 1 THEN N'Kệ A1 - Tầng 1' WHEN 2 THEN N'Kệ B2 - Tầng 2' ELSE CONCAT(N'Kệ ',CHAR(65+(n-1)/5),n,N' - Tầng ',1+(n-1)/5) END,
NULL,IIF(n<=14,1,0),@BaseAt FROM #N WHERE n<=15;
SET IDENTITY_INSERT dbo.Areas OFF;

SET IDENTITY_INSERT dbo.Users ON;
INSERT dbo.Users(UserId,Username,PasswordHash,FullName,Role,IsActive,CreatedAt)
SELECT n,CASE n WHEN 1 THEN 'admin' WHEN 2 THEN 'manager_demo' WHEN 5 THEN 'staff_demo' ELSE CONCAT('demo_user_',RIGHT('00'+CONVERT(varchar(2),n),2)) END,
@PasswordHash,CONCAT(CASE WHEN n%4=0 THEN N'Nguyễn' WHEN n%4=1 THEN N'Trần' WHEN n%4=2 THEN N'Lê' ELSE N'Phạm' END,N' ',CASE WHEN n%2=0 THEN N'Minh' ELSE N'Gia' END,N' ',CASE n%5 WHEN 0 THEN N'An' WHEN 1 THEN N'Bảo' WHEN 2 THEN N'Khánh' WHEN 3 THEN N'Linh' ELSE N'Huy' END,N' (Demo ',n,N')'),
CASE WHEN n=1 THEN 1 WHEN n<=4 THEN 3 ELSE 2 END,IIF(n<=20,1,0),@BaseAt FROM #N WHERE n<=24;
SET IDENTITY_INSERT dbo.Users OFF;
SET IDENTITY_INSERT dbo.Employees ON;
INSERT dbo.Employees(EmployeeId,UserId,EmployeeCode,FullName,PhoneNumber,Email,Position,HireDate,EmploymentType,CurrentBaseSalary,HourlyRate,IsActive,CreatedAt,UpdatedAt)
SELECT UserId,UserId,CONCAT('NV',RIGHT('000'+CONVERT(varchar(3),UserId),3)),FullName,CONCAT('08',RIGHT('00000000'+CONVERT(varchar(8),UserId),8)),CONCAT('nv',UserId,'@example.test'),
CASE Role WHEN 1 THEN N'Quản trị' WHEN 3 THEN N'Quản lý' ELSE N'Nhân viên bán hàng' END,@BaseAt,IIF(UserId>=5 AND (UserId%3=0 OR UserId=20),2,1),
CASE WHEN UserId>=5 AND (UserId%3=0 OR UserId=20) THEN NULL ELSE 6500000+UserId*350000 END,
CASE WHEN UserId>=5 AND (UserId%3=0 OR UserId=20) THEN 30000+UserId*1000 END,IsActive,@BaseAt,CASE WHEN IsActive=0 THEN DATEADD(hour,-7,CONVERT(datetime2(0),DATEFROMPARTS(YEAR(@Today)-1,1,1))) END FROM dbo.Users;
SET IDENTITY_INSERT dbo.Employees OFF;

SET IDENTITY_INSERT dbo.Suppliers ON;
INSERT dbo.Suppliers(SupplierId,Name,ContactName,PhoneNumber,Email,Address,IsActive,CreatedAt,UpdatedAt)
SELECT n,CONCAT(N'Nhà sách - Nhà cung cấp Demo ',RIGHT('00'+CONVERT(varchar(2),n),2)),CONCAT(N'Liên hệ Demo ',n),
CASE WHEN n%5=0 THEN CONCAT('028',RIGHT('00000000'+CONVERT(varchar(8),n),8)) ELSE CONCAT('09',RIGHT('10000000'+CONVERT(varchar(8),10000000+n),8)) END,
CASE WHEN n%7=0 THEN NULL ELSE CONCAT('ncc',n,'@example.test') END,CONCAT(n*10,N' Đường Sách, TP. Hồ Chí Minh (demo)'),IIF(n<=20,1,0),@BaseAt,CASE WHEN n>20 THEN DATEADD(hour,-7,CONVERT(datetime2(0),DATEFROMPARTS(YEAR(@Today)-1,1,1))) END FROM #N WHERE n<=25;
SET IDENTITY_INSERT dbo.Suppliers OFF;
SET IDENTITY_INSERT dbo.Members ON;
INSERT dbo.Members(MemberId,PhoneNumber,FullName,Points,CreatedAt)
SELECT m.M*10+n,CONCAT('09',RIGHT('00000000'+CONVERT(varchar(8),m.M*10+n),8)),
CONCAT(CASE n%4 WHEN 0 THEN N'Nguyễn' WHEN 1 THEN N'Trần' WHEN 2 THEN N'Lê' ELSE N'Phạm' END,N' ',CASE n%3 WHEN 0 THEN N'Minh' WHEN 1 THEN N'Thanh' ELSE N'Gia' END,N' ',CASE n%5 WHEN 0 THEN N'An' WHEN 1 THEN N'Anh' WHEN 2 THEN N'Bảo' WHEN 3 THEN N'Hà' ELSE N'Linh' END,N' (Demo ',m.M*10+n,N')'),0,DATEADD(hour,-7,CONVERT(datetime2(0),m.StartDay)) FROM #Months m CROSS JOIN #N WHERE n<=10;
SET IDENTITY_INSERT dbo.Members OFF;

SET IDENTITY_INSERT dbo.Kiosks ON;
INSERT dbo.Kiosks(KioskId,KioskName,MacAddress,Status,LastPingAt,AreaId,CreatedAt)
SELECT n,CONCAT(N'Kiosk Demo ',RIGHT('00'+CONVERT(varchar(2),n),2)),CASE WHEN n=1 THEN @DemoKioskMac ELSE CONCAT('02-00-00-45-05-',RIGHT('00'+CONVERT(varchar(2),n),2)) END,
CASE WHEN n<=6 THEN 1 WHEN n<=10 THEN 2 ELSE 3 END,CASE WHEN n<=6 THEN DATEADD(second,-10*n,@AsOfUtc) ELSE DATEADD(hour,-n,@AsOfUtc) END,n,@BaseAt FROM #N WHERE n<=12;
SET IDENTITY_INSERT dbo.Kiosks OFF;

DECLARE @Titles table(TitleIndex int PRIMARY KEY,Title nvarchar(100),Author nvarchar(100));
INSERT @Titles VALUES (1,N'Dế Mèn Phiêu Lưu Ký',N'Tô Hoài'),(2,N'Clean Code',N'Robert C. Martin'),(3,N'Mắt Biếc',N'Nguyễn Nhật Ánh'),(4,N'Hoàng Tử Bé',N'Antoine de Saint-Exupéry'),(5,N'Nhà Giả Kim',N'Paulo Coelho'),(6,N'Đắc Nhân Tâm',N'Dale Carnegie'),(7,N'Tư Duy Nhanh Và Chậm',N'Daniel Kahneman'),(8,N'Sapiens',N'Yuval Noah Harari'),(9,N'Cây Cam Ngọt Của Tôi',N'José Mauro de Vasconcelos'),(10,N'Atomic Habits',N'James Clear'),(11,N'Lược Sử Thời Gian',N'Stephen Hawking'),(12,N'Cho Tôi Xin Một Vé Đi Tuổi Thơ',N'Nguyễn Nhật Ánh'),(13,N'Kinh Tế Học Hài Hước',N'Steven D. Levitt'),(14,N'Đi Tìm Lẽ Sống',N'Viktor Frankl'),(15,N'Rừng Na Uy',N'Haruki Murakami'),(16,N'Tuổi Trẻ Đáng Giá Bao Nhiêu',N'Rosie Nguyễn'),(17,N'Kafka Bên Bờ Biển',N'Haruki Murakami'),(18,N'Những Tấm Lòng Cao Cả',N'Edmondo De Amicis'),(19,N'Không Gia Đình',N'Hector Malot'),(20,N'Những Người Khốn Khổ',N'Victor Hugo');
SET IDENTITY_INSERT dbo.Books ON;
INSERT dbo.Books(BookId,Barcode,Title,Author,Publisher,ImageUrl,CostPrice,SellingPrice,StockQuantity,ReservedQuantity,CategoryId,AreaId,IsActive,CreatedAt,UpdatedAt)
SELECT n,CASE n WHEN 1 THEN '8935244878235' WHEN 2 THEN '9780132350884' WHEN 3 THEN '8936049520011' ELSE CONCAT('893450500',RIGHT('0000'+CONVERT(varchar(4),n),4)) END,
CONCAT(t.Title,CASE WHEN n>20 THEN CONCAT(N' - Bản demo ',1+(n-1)/20) ELSE N'' END),t.Author,N'NXB Demo',
CONCAT('https://localhost:7111/uploads/books/demo-cover-',RIGHT('00'+CONVERT(varchar(2),1+(n-1)%10),2),'.jpg'),
price*6/10,price,0,0,CASE WHEN n BETWEEN 131 AND 140 THEN 13 ELSE 1+(n-1)%12 END,CASE WHEN n%13=0 THEN NULL ELSE 1+(n-1)%13 END,
IIF(n BETWEEN 131 AND 140,0,1),@BaseAt,CASE WHEN n BETWEEN 131 AND 140 THEN DATEADD(hour,-7,CONVERT(datetime2(0),DATEFROMPARTS(YEAR(@Today)-1,1,1))) END
FROM #N CROSS APPLY(SELECT CASE n WHEN 1 THEN 100000 WHEN 2 THEN 200000 WHEN 3 THEN 200000 WHEN 31 THEN 80000 ELSE 45000+((n*17)%26)*5000 END price) p JOIN @Titles t ON t.TitleIndex=1+(n-1)%20 WHERE n<=150;
SET IDENTITY_INSERT dbo.Books OFF;

-- One order/product/voucher campaign per month; historical campaigns remain enabled but expire naturally.
SET IDENTITY_INSERT dbo.Promotions ON;
INSERT dbo.Promotions(PromotionId,Name,Description,PromotionType,StartDate,EndDate,IsActive,CreatedAt)
SELECT m.M*3+x.T,CASE WHEN m.M=@LastMonth AND x.T=1 THEN N'Khai trương Kiosk' WHEN m.M=@LastMonth AND x.T=3 THEN N'Voucher chào mừng' ELSE CONCAT(CASE x.T WHEN 1 THEN N'Giảm theo hóa đơn ' WHEN 2 THEN N'Giảm theo sách ' ELSE N'Voucher tháng ' END,CONVERT(char(7),m.StartDay,120)) END,
N'Chương trình demo BookKiosk',x.T,DATEADD(hour,-7,CONVERT(datetime2(0),m.StartDay)),DATEADD(second,-1,DATEADD(hour,-7,CONVERT(datetime2(0),m.EndDay))),1,DATEADD(day,-1,DATEADD(hour,-7,CONVERT(datetime2(0),m.StartDay))) FROM #Months m CROSS JOIN (VALUES(1),(2),(3)) x(T);
-- Additional voucher configurations for negative-input and quota demos (never invalid successful orders).
INSERT dbo.Promotions(PromotionId,Name,Description,PromotionType,StartDate,EndDate,IsActive,CreatedAt)
SELECT 1000+n,Name,N'Case demo voucher V9',3,
CASE n WHEN 4 THEN DATEADD(day,1,@AsOfUtc) WHEN 5 THEN DATEADD(day,-30,@AsOfUtc) ELSE DATEADD(hour,-7,CONVERT(datetime2(0),@MonthStart)) END,
CASE n WHEN 5 THEN DATEADD(day,-1,@AsOfUtc) ELSE DATEADD(day,30,@AsOfUtc) END,IIF(n=6,0,1),DATEADD(day,-31,@AsOfUtc)
FROM (VALUES(1,N'Voucher đã hết lượt'),(2,N'Voucher thành viên - mỗi người một lượt'),(3,N'Voucher không giới hạn'),(4,N'Voucher sắp hiệu lực'),(5,N'Voucher hết hạn'),(6,N'Voucher tạm ngưng')) v(n,Name);
SET IDENTITY_INSERT dbo.Promotions OFF;
INSERT dbo.PromotionOrderDiscounts(PromotionId,MinOrderValue,DiscountAmount) SELECT PromotionId,200000,10000 FROM dbo.Promotions WHERE PromotionType=1;
INSERT dbo.PromotionOrderDiscountTiers(PromotionId,TierLevel,MinOrderValue,DiscountAmount)
SELECT p.PromotionId,t.Level,t.Threshold,t.Discount FROM dbo.Promotions p CROSS JOIN (VALUES(1,200000,10000),(2,400000,30000),(3,600000,80000)) t(Level,Threshold,Discount) WHERE p.PromotionType=1;
INSERT dbo.PromotionProductDiscounts(PromotionId,BookId,DiscountAmount)
SELECT p.PromotionId,b.BookId,CASE b.BookId WHEN 1 THEN 5000 WHEN 3 THEN 30000 ELSE 3000+(b.BookId%4)*1000 END FROM dbo.Promotions p CROSS JOIN dbo.Books b WHERE p.PromotionType=2 AND b.BookId BETWEEN 1 AND 15 AND b.BookId<>2;
INSERT dbo.PromotionVoucherDiscounts(PromotionId,Code,MinOrderValue,DiscountAmount,UsageLimit,MemberOnly,PerMemberLimit)
SELECT p.PromotionId,CASE WHEN p.PromotionId=(@LastMonth*3+3) THEN 'WELCOME30' ELSE CONCAT('DEMO_',CONVERT(char(6),DATEADD(hour,7,p.StartDate),112)) END,200000,CASE WHEN p.PromotionId=(@LastMonth*3+3) THEN 30000 ELSE 15000 END,NULL,0,NULL FROM dbo.Promotions p WHERE p.PromotionType=3 AND p.PromotionId<1000;
INSERT dbo.PromotionVoucherDiscounts(PromotionId,Code,MinOrderValue,DiscountAmount,UsageLimit,MemberOnly,PerMemberLimit) VALUES
(1001,'DEMO_EXHAUSTED',200000,10000,1,0,NULL),(1002,'DEMO_MEMBER',200000,10000,NULL,1,1),(1003,'DEMO_UNLIMITED',200000,10000,NULL,0,NULL),(1004,'DEMO_UPCOMING',200000,10000,NULL,0,NULL),(1005,'DEMO_EXPIRED',200000,10000,NULL,0,NULL),(1006,'DEMO_INACTIVE',200000,10000,NULL,0,NULL);

-- Shift schedules: two non-overlapping completed shifts per completed day.
SET IDENTITY_INSERT dbo.WorkShifts ON;
INSERT dbo.WorkShifts(WorkShiftId,ShiftName,WorkDate,StartTime,EndTime,Status,FinalizedAt,FinalizedByUserId,CreatedAt)
SELECT d.D*2+s.S,CONCAT(CASE s.S WHEN 1 THEN N'Ca sáng ' ELSE N'Ca chiều ' END,CONVERT(char(10),d.DayDate,120)),d.DayDate,s.StartT,s.EndT,2,
DATEADD(minute,s.EndMin+5-420,CONVERT(datetime2(0),d.DayDate)),1,DATEADD(day,-1,DATEADD(hour,-7,CONVERT(datetime2(0),d.DayDate))) FROM #Days d CROSS JOIN (VALUES(1,CONVERT(time,'08:00'),CONVERT(time,'14:00'),840),(2,CONVERT(time,'14:00'),CONVERT(time,'22:00'),1320)) s(S,StartT,EndT,EndMin);
INSERT dbo.WorkShifts(WorkShiftId,ShiftName,WorkDate,StartTime,EndTime,Status,FinalizedAt,FinalizedByUserId,CreatedAt) VALUES
(100001,N'Ca đêm demo',DATEADD(day,1,@Start),'22:00','06:00',2,DATEADD(minute,365-420,CONVERT(datetime2(0),DATEADD(day,2,@Start))),1,DATEADD(day,-1,CONVERT(datetime2(0),@Start))),
(100002,N'Ca trực demo hôm nay',@Today,'00:00','23:59',1,NULL,NULL,DATEADD(day,-1,DATEADD(hour,-7,CONVERT(datetime2(0),@Today)))),
(100003,N'Ca chưa phân công',DATEADD(day,1,@Today),'08:00','14:00',1,NULL,NULL,@AsOfUtc),
(100004,N'Ca đủ giờ - chờ chốt',DATEADD(day,-1,@Today),'00:00','06:00',1,NULL,NULL,DATEADD(day,-2,@AsOfUtc)),
(100005,N'Ca đã hủy (lịch sử)',DATEADD(day,-2,@Today),'06:00','08:00',3,NULL,NULL,DATEADD(day,-3,@AsOfUtc));
SET IDENTITY_INSERT dbo.WorkShifts OFF;
SET IDENTITY_INSERT dbo.EmployeeShiftAssignments ON;
INSERT dbo.EmployeeShiftAssignments(AssignmentId,WorkShiftId,EmployeeId,AssignedKioskId,WorkedHours,IsActive,Note,CreatedAt)
SELECT s.WorkShiftId*10+n,s.WorkShiftId,5+((d.D*3+((s.WorkShiftId-1)%2)*4+n-1)%CASE WHEN YEAR(d.DayDate)<YEAR(@Today)-1 THEN 20 ELSE 16 END),
CASE WHEN n=1 THEN 1+(d.D%6) END,CASE WHEN n=4 AND d.D%13=0 THEN 0 WHEN (s.WorkShiftId-1)%2=0 THEN 6.00 ELSE 8.00 END,1,N'Phân công ca demo',s.CreatedAt
FROM dbo.WorkShifts s JOIN #Days d ON d.D=(s.WorkShiftId-1)/2 CROSS JOIN #N WHERE s.WorkShiftId<100000 AND n<=4;
INSERT dbo.EmployeeShiftAssignments(AssignmentId,WorkShiftId,EmployeeId,AssignedKioskId,WorkedHours,IsActive,Note,CreatedAt) VALUES
(1000011,100001,2,NULL,8.00,1,N'Ca qua đêm',DATEADD(day,-1,CONVERT(datetime2(0),@Start))),
(1000021,100002,5,1,NULL,1,N'Kiosk đang trực',DATEADD(day,-1,@AsOfUtc)),
(1000022,100002,6,NULL,NULL,1,N'Chưa nhập giờ',DATEADD(day,-1,@AsOfUtc)),
(1000023,100002,7,NULL,NULL,1,N'Nhân viên POS',DATEADD(day,-1,@AsOfUtc)),
(1000024,100002,8,NULL,NULL,1,N'Nhân viên POS',DATEADD(day,-1,@AsOfUtc)),
(1000025,100002,9,NULL,NULL,0,N'Phân công đã gỡ',DATEADD(day,-1,@AsOfUtc)),
(1000041,100004,10,NULL,6.00,1,N'Đủ giờ, chờ chốt',DATEADD(day,-2,@AsOfUtc)),
(1000051,100005,11,NULL,NULL,0,N'Ca hủy',DATEADD(day,-3,@AsOfUtc));
SET IDENTITY_INSERT dbo.EmployeeShiftAssignments OFF;

-- Plan orders before imports so purchased inventory can be reconciled exactly.
CREATE TABLE #Plan(OrderId int PRIMARY KEY,CreatedAt datetime2(0) NOT NULL,M int NOT NULL,Slot int NOT NULL,Status int NOT NULL,Channel int NOT NULL,PayMethod int NOT NULL,AssignmentId int NOT NULL,MemberId int NULL,VoucherCandidate int NULL,UsePoints bit NOT NULL,Scenario varchar(30) NOT NULL);
INSERT #Plan
SELECT d.D*10+n,DATEADD(minute,CASE WHEN n<=5 THEN 510+(n-1)*60 ELSE 870+(n-6)*60 END-420,CONVERT(datetime2(0),d.DayDate)),d.M,n,2,
CASE WHEN n%3=0 THEN 1 ELSE 2 END,CASE WHEN n%3=0 OR n%2=0 THEN 2 ELSE 1 END,
(d.D*2+CASE WHEN n<=5 THEN 1 ELSE 2 END)*10+CASE WHEN n%3=0 THEN 1 ELSE 2+(n%2) END,
CASE WHEN n=1 AND d.D%4=0 THEN NULL WHEN n=3 AND d.D%3=0 THEN 1 WHEN d.M=@LastMonth AND DAY(d.DayDate)=1 AND n=4 THEN 1 ELSE ((d.D*11+n*7)%((d.M+1)*7))/7*10+1+((d.D*11+n*7)%7) END,
CASE WHEN d.M=@LastMonth AND DAY(d.DayDate)=1 AND n=3 THEN 1001 WHEN d.M=@LastMonth AND DAY(d.DayDate)=1 AND n=4 THEN 1002 WHEN n IN(3,4,6) AND d.D%2=0 THEN d.M*3+3 END,
IIF(n IN(3,6,8,10) AND d.D%3=0,1,0),CASE n WHEN 1 THEN 'NO_PROMO' WHEN 2 THEN 'PRODUCT_ONLY' WHEN 3 THEN 'AUTO_EXACT_10' WHEN 4 THEN 'ORDER_ONLY' WHEN 5 THEN 'AUTO_ABOVE_10' WHEN 6 THEN 'TIER_2' WHEN 7 THEN 'TIER_3' WHEN 9 THEN 'SOLD_OUT' ELSE 'MIXED' END
FROM #Days d CROSS JOIN #N WHERE n<=CASE WHEN YEAR(d.DayDate)=YEAR(@Start) THEN 8 WHEN MONTH(d.DayDate) IN(1,7,8,9,11,12) THEN 10 ELSE 9 END;
-- Controlled 100-point balance (member 9 is excluded from the regular order pool).
INSERT #Plan VALUES(200001,DATEADD(minute,780-420,CONVERT(datetime2(0),@MonthStart)),@LastMonth,11,2,2,1,((DATEDIFF(day,@Start,@MonthStart))*2+1)*10+2,9,NULL,0,'POINTS_EXACT_100');
-- Pending rows are recent; QR timeout jobs may cancel them shortly after app restart.
INSERT #Plan SELECT 200010+n,DATEADD(second,-10-n,@AsOfUtc),@LastMonth,CASE n WHEN 1 THEN 12 WHEN 2 THEN 3 WHEN 3 THEN 4 WHEN 4 THEN 5 WHEN 5 THEN 6 ELSE 1 END,1,
IIF(n%2=0,1,2),IIF(n%2=0 OR n IN(3,5),2,1),CASE WHEN n%2=0 THEN 1000021 ELSE 1000023 END,
CASE WHEN n IN(2,3,5) THEN 1 ELSE NULL END,CASE WHEN n IN(2,3,5) THEN @LastMonth*3+3 END,IIF(n IN(2,3,5),1,0),'PENDING_DEMO' FROM #N WHERE n<=6;
INSERT #Plan SELECT 200020+n,DATEADD(minute,-35+5*n,@AsOfUtc),@LastMonth,CASE n WHEN 1 THEN 3 WHEN 2 THEN 4 WHEN 3 THEN 5 ELSE 6 END,3,
IIF(n%2=0,1,2),2,CASE WHEN n%2=0 THEN 1000021 ELSE 1000023 END,1,CASE WHEN n IN(1,2,4) THEN @LastMonth*3+3 END,1,'CANCELLED_DEMO' FROM #N WHERE n<=4;
CREATE TABLE #Cart(OrderId int NOT NULL,BookId int NOT NULL,Qty int NOT NULL,PRIMARY KEY(OrderId,BookId));
INSERT #Cart SELECT OrderId,CASE Slot WHEN 1 THEN 31 WHEN 2 THEN 1 WHEN 3 THEN 1 WHEN 4 THEN 2 WHEN 5 THEN 3 WHEN 6 THEN 2 WHEN 7 THEN 2 WHEN 9 THEN 145 WHEN 11 THEN 2 WHEN 12 THEN 147 END,
CASE Slot WHEN 3 THEN 2 WHEN 6 THEN 2 WHEN 7 THEN 3 WHEN 11 THEN 5 WHEN 12 THEN 2 ELSE 1 END FROM #Plan WHERE Slot NOT IN(8,10);
INSERT #Cart SELECT OrderId,31,1 FROM #Plan WHERE Slot=11;
INSERT #Cart SELECT p.OrderId,1+((p.OrderId*13+(n-1)*37)%CASE WHEN YEAR(DATEADD(hour,7,p.CreatedAt))<YEAR(@Today)-1 THEN 140 ELSE 130 END),1+((p.OrderId+n)%3) FROM #Plan p CROSS JOIN #N WHERE p.Slot IN(8,10) AND n<=4;

-- Monthly receipts cover every planned sale/reservation; inventory is never patched arbitrarily.
CREATE TABLE #Demand(M int,BookId int,Qty int,PRIMARY KEY(M,BookId));
INSERT #Demand SELECT p.M,c.BookId,SUM(c.Qty) FROM #Cart c JOIN #Plan p ON p.OrderId=c.OrderId WHERE p.Status IN(1,2) GROUP BY p.M,c.BookId;
CREATE TABLE #ImportLines(ReceiptId int,BookId int,Qty int,Cost decimal(18,0),PRIMARY KEY(ReceiptId,BookId));
INSERT #ImportLines
SELECT m.M*10+CASE WHEN b.BookId<=35 THEN 1 WHEN b.BookId<=58 THEN 2 WHEN b.BookId<=69 THEN 3 ELSE 4+(b.BookId-70)%7 END,b.BookId,q.Qty,b.CostPrice
FROM #Months m CROSS JOIN dbo.Books b LEFT JOIN #Demand d ON d.M=m.M AND d.BookId=b.BookId
CROSS APPLY(SELECT ISNULL(d.Qty,0)+CASE WHEN b.BookId IN(145,147,149) THEN 0 WHEN b.BookId=146 THEN IIF(m.M=0,3,0) WHEN b.BookId BETWEEN 131 AND 140 AND YEAR(m.StartDay)>=YEAR(@Today)-1 THEN 0 ELSE 3+(b.BookId+m.M)%3 END Qty) q WHERE q.Qty>0;
SET IDENTITY_INSERT dbo.ImportReceipts ON;
INSERT dbo.ImportReceipts(ImportReceiptId,SupplierId,UserId,TotalAmount,Note,CreatedAt)
SELECT i.ReceiptId,CASE WHEN YEAR(m.StartDay)<YEAR(@Today)-1 AND i.ReceiptId%10=0 THEN 21+(m.M%5) ELSE 1+(i.ReceiptId%20) END,5+(i.ReceiptId%16),SUM(i.Qty*i.Cost),N'Nhập kho demo theo kế hoạch bán',DATEADD(minute,(i.ReceiptId-1)%10+1-420,CONVERT(datetime2(0),m.StartDay)) FROM #ImportLines i JOIN #Months m ON m.M=(i.ReceiptId-1)/10 GROUP BY i.ReceiptId,m.M,m.StartDay;
SET IDENTITY_INSERT dbo.ImportReceipts OFF;
INSERT dbo.ImportReceiptDetails(ImportReceiptId,BookId,Quantity,CostPrice) SELECT ReceiptId,BookId,Qty,Cost FROM #ImportLines;

-- Calculate price and choose best product/order promotions at the order's historical timestamp.
CREATE TABLE #Gross(OrderId int PRIMARY KEY,SubTotal decimal(18,0) NOT NULL);
INSERT #Gross SELECT c.OrderId,SUM(c.Qty*b.SellingPrice) FROM #Cart c JOIN dbo.Books b ON b.BookId=c.BookId GROUP BY c.OrderId;
CREATE TABLE #Applied(OrderId int NOT NULL,Type int NOT NULL,PromotionId int NOT NULL,Amount decimal(18,0) NOT NULL,Tier int NULL,MinValue decimal(18,0) NULL,VoucherCode varchar(32) NULL,PRIMARY KEY(OrderId,Type));
INSERT #Applied SELECT p.OrderId,2,a.PromotionId,a.Amount,NULL,NULL,NULL FROM #Plan p CROSS APPLY(
 SELECT TOP(1) pr.PromotionId,SUM(c.Qty*CASE WHEN pd.DiscountAmount>b.SellingPrice THEN b.SellingPrice ELSE pd.DiscountAmount END) Amount
 FROM dbo.Promotions pr JOIN dbo.PromotionProductDiscounts pd ON pd.PromotionId=pr.PromotionId JOIN #Cart c ON c.BookId=pd.BookId AND c.OrderId=p.OrderId JOIN dbo.Books b ON b.BookId=c.BookId
 WHERE pr.PromotionType=2 AND pr.IsActive=1 AND p.CreatedAt BETWEEN pr.StartDate AND pr.EndDate GROUP BY pr.PromotionId ORDER BY Amount DESC,pr.PromotionId
) a WHERE a.Amount>0;
INSERT #Applied SELECT p.OrderId,1,a.PromotionId,a.DiscountAmount,a.TierLevel,a.MinOrderValue,NULL FROM #Plan p JOIN #Gross g ON g.OrderId=p.OrderId CROSS APPLY(
 SELECT TOP(1) pr.PromotionId,t.DiscountAmount,t.TierLevel,t.MinOrderValue FROM dbo.Promotions pr CROSS APPLY(SELECT TOP(1) t.* FROM dbo.PromotionOrderDiscountTiers t WHERE t.PromotionId=pr.PromotionId AND t.MinOrderValue<=g.SubTotal ORDER BY t.TierLevel DESC) t
 WHERE pr.PromotionType=1 AND pr.IsActive=1 AND p.CreatedAt BETWEEN pr.StartDate AND pr.EndDate ORDER BY t.DiscountAmount DESC,pr.PromotionId
) a WHERE a.DiscountAmount>0;
CREATE TABLE #Balance(MemberId int PRIMARY KEY,Points int NOT NULL);
INSERT #Balance SELECT MemberId,0 FROM dbo.Members;
CREATE TABLE #Final(OrderId int PRIMARY KEY,Discount decimal(18,0),PointsUsed int,Total decimal(18,0));
CREATE TABLE #Ledger(Seq int IDENTITY PRIMARY KEY,MemberId int,OrderId int,Type int,Points int,CreatedAt datetime2(0),Description nvarchar(255));
DECLARE @Oid int,@At datetime2(0),@Status int,@Member int,@Candidate int,@Use bit,@Gross decimal(18,0),@Auto decimal(18,0),@Voucher decimal(18,0),@Points int,@Balance int,@Total decimal(18,0),@Earn int,@Limit int,@Desired int;
DECLARE order_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT p.OrderId,p.CreatedAt,p.Status,p.MemberId,p.VoucherCandidate,p.UsePoints,g.SubTotal FROM #Plan p JOIN #Gross g ON g.OrderId=p.OrderId ORDER BY p.CreatedAt,p.OrderId;
OPEN order_cursor;
FETCH NEXT FROM order_cursor INTO @Oid,@At,@Status,@Member,@Candidate,@Use,@Gross;
WHILE @@FETCH_STATUS=0
BEGIN
    SELECT @Auto=ISNULL(SUM(Amount),0) FROM #Applied WHERE OrderId=@Oid;
    SET @Voucher=0;
    IF @Candidate IS NOT NULL AND @Auto*10<=@Gross
    BEGIN
        INSERT #Applied(OrderId,Type,PromotionId,Amount,Tier,MinValue,VoucherCode)
        SELECT @Oid,3,v.PromotionId,v.DiscountAmount,NULL,v.MinOrderValue,v.Code FROM dbo.PromotionVoucherDiscounts v JOIN dbo.Promotions p ON p.PromotionId=v.PromotionId
        WHERE v.PromotionId=@Candidate AND p.IsActive=1 AND @At BETWEEN p.StartDate AND p.EndDate AND @Gross>=v.MinOrderValue AND (@Member IS NOT NULL OR v.MemberOnly=0)
        AND (v.UsageLimit IS NULL OR v.UsageLimit>(SELECT COUNT(*) FROM #Applied a JOIN #Plan x ON x.OrderId=a.OrderId WHERE a.Type=3 AND a.PromotionId=v.PromotionId AND x.Status IN(1,2)))
        AND (v.PerMemberLimit IS NULL OR v.PerMemberLimit>(SELECT COUNT(*) FROM #Applied a JOIN #Plan x ON x.OrderId=a.OrderId WHERE a.Type=3 AND a.PromotionId=v.PromotionId AND x.Status IN(1,2) AND x.MemberId=@Member));
        SELECT @Voucher=ISNULL(SUM(Amount),0) FROM #Applied WHERE OrderId=@Oid AND Type=3;
    END;
    SET @Total=@Gross-@Auto-@Voucher;
    IF @Total<=0 THROW 51001,'Pricing produced nonpositive total.',1;
    SET @Points=0; SET @Balance=0;
    IF @Member IS NOT NULL AND @Use=1
    BEGIN
        SELECT @Balance=Points FROM #Balance WHERE MemberId=@Member;
        SET @Desired=CASE WHEN @Oid%11=0 THEN 100 WHEN @Oid%3=0 THEN 50 ELSE 10 END;
        SET @Limit=CONVERT(int,FLOOR((@Total-1)/1000));
        SELECT @Points=MIN(v) FROM (VALUES(@Balance),(@Limit),(@Desired),(100)) x(v);
    END;
    IF @Points>0
    BEGIN
        UPDATE #Balance SET Points=Points-@Points WHERE MemberId=@Member;
        INSERT #Ledger(MemberId,OrderId,Type,Points,CreatedAt,Description) VALUES(@Member,@Oid,2,@Points,@At,N'Sử dụng điểm demo');
    END;
    SET @Total=@Total-@Points*1000;
    IF @Status=2 AND @Member IS NOT NULL
    BEGIN
        SET @Earn=CONVERT(int,FLOOR(@Total/10000));
        IF @Earn>0
        BEGIN
            UPDATE #Balance SET Points=Points+@Earn WHERE MemberId=@Member;
            INSERT #Ledger(MemberId,OrderId,Type,Points,CreatedAt,Description) VALUES(@Member,@Oid,1,@Earn,DATEADD(minute,2,@At),N'Tích điểm từ hóa đơn đã trả');
        END;
    END;
    IF @Status=3 AND @Points>0
    BEGIN
        UPDATE #Balance SET Points=Points+@Points WHERE MemberId=@Member;
        INSERT #Ledger(MemberId,OrderId,Type,Points,CreatedAt,Description) VALUES(@Member,@Oid,1,@Points,DATEADD(minute,2,@At),N'Hoàn điểm khi hủy đơn demo');
    END;
    INSERT #Final VALUES(@Oid,@Auto+@Voucher,@Points,@Total);
    FETCH NEXT FROM order_cursor INTO @Oid,@At,@Status,@Member,@Candidate,@Use,@Gross;
END;
CLOSE order_cursor; DEALLOCATE order_cursor;

SET IDENTITY_INSERT dbo.Orders ON;
INSERT dbo.Orders(OrderId,OrderCode,SaleChannel,PaymentMethod,OrderStatus,UserId,MemberId,KioskId,EmployeeShiftAssignmentId,EmployeeCodeAtTime,EmployeeNameAtTime,PromotionId,PromotionNameAtTime,PromotionTypeAtTime,PromotionTierLevelAtTime,PromotionMinOrderValueAtTime,VoucherCodeAtTime,SubTotal,DiscountAmount,PointsUsed,PointsUsedAmountAtTime,TotalAmount,CreatedAt,CompletedAt,UpdatedAt)
SELECT p.OrderId,CONCAT('ORD-',CONVERT(char(8),p.CreatedAt,112),'-',CASE WHEN p.OrderId<1000 THEN RIGHT('0000'+CONVERT(varchar(10),p.OrderId),4) ELSE CONVERT(varchar(10),p.OrderId) END),p.Channel,p.PayMethod,p.Status,CASE WHEN p.Channel=2 THEN e.UserId END,p.MemberId,CASE WHEN p.Channel=1 THEN a.AssignedKioskId END,a.AssignmentId,e.EmployeeCode,e.FullName,
legacy.PromotionId,pr.Name,legacy.Type,legacy.Tier,legacy.MinValue,legacy.VoucherCode,g.SubTotal,f.Discount,f.PointsUsed,f.PointsUsed*1000,f.Total,p.CreatedAt,CASE WHEN p.Status=2 THEN DATEADD(minute,2,p.CreatedAt) END,CASE WHEN p.Status IN(2,3) THEN DATEADD(minute,2,p.CreatedAt) END
FROM #Plan p JOIN #Final f ON f.OrderId=p.OrderId JOIN #Gross g ON g.OrderId=p.OrderId JOIN dbo.EmployeeShiftAssignments a ON a.AssignmentId=p.AssignmentId JOIN dbo.Employees e ON e.EmployeeId=a.EmployeeId
OUTER APPLY(SELECT ap.* FROM #Applied ap WHERE ap.OrderId=p.OrderId AND (SELECT COUNT(*) FROM #Applied x WHERE x.OrderId=p.OrderId)=1) legacy LEFT JOIN dbo.Promotions pr ON pr.PromotionId=legacy.PromotionId;
SET IDENTITY_INSERT dbo.Orders OFF;
INSERT dbo.OrderDetails(OrderId,BookId,BookTitleAtTime,UnitPriceAtTime,DiscountPerUnitAtTime,Quantity,LineTotal)
SELECT c.OrderId,c.BookId,b.Title,b.SellingPrice,ISNULL(CASE WHEN pd.DiscountAmount>b.SellingPrice THEN b.SellingPrice ELSE pd.DiscountAmount END,0),c.Qty,c.Qty*b.SellingPrice FROM #Cart c JOIN dbo.Books b ON b.BookId=c.BookId LEFT JOIN #Applied a ON a.OrderId=c.OrderId AND a.Type=2 LEFT JOIN dbo.PromotionProductDiscounts pd ON pd.PromotionId=a.PromotionId AND pd.BookId=c.BookId;
INSERT dbo.OrderAppliedPromotions(OrderId,PromotionId,PromotionNameAtTime,PromotionTypeAtTime,DiscountAmount,TierLevelAtTime,MinOrderValueAtTime,VoucherCodeAtTime)
SELECT a.OrderId,a.PromotionId,p.Name,a.Type,a.Amount,a.Tier,a.MinValue,a.VoucherCode FROM #Applied a JOIN dbo.Promotions p ON p.PromotionId=a.PromotionId;
INSERT dbo.VoucherRedemptions(PromotionId,OrderId,MemberId,Status,CreatedAt,RedeemedAt,ReleasedAt)
SELECT a.PromotionId,o.OrderId,o.MemberId,o.OrderStatus,o.CreatedAt,CASE WHEN o.OrderStatus=2 THEN o.CompletedAt END,CASE WHEN o.OrderStatus=3 THEN o.UpdatedAt END FROM #Applied a JOIN dbo.Orders o ON o.OrderId=a.OrderId WHERE a.Type=3;
INSERT dbo.PointTransactions(MemberId,OrderId,Type,Points,CreatedAt,Description) SELECT MemberId,OrderId,Type,Points,CreatedAt,Description FROM #Ledger;
UPDATE m SET Points=b.Points FROM dbo.Members m JOIN #Balance b ON b.MemberId=m.MemberId;
INSERT dbo.PaymentTransactions(OrderId,ReferenceCode,Amount,Gateway,CreatedAt)
SELECT OrderId,CONCAT('DEMO-PAID-',OrderId),TotalAmount,CASE PaymentMethod WHEN 1 THEN 'Cash' ELSE 'DEV_SIMULATION' END,CompletedAt FROM dbo.Orders WHERE OrderStatus=2;
-- Extra QR reconciliation rows do not affect order revenue, stock or points.
INSERT dbo.PaymentTransactions(OrderId,ReferenceCode,Amount,Gateway,CreatedAt)
SELECT OrderId,CONCAT('DEMO-EXTRA-',OrderId),CASE WHEN OrderId%2=0 THEN TotalAmount+5000 ELSE TotalAmount-5000 END,'DEV_SIMULATION',DATEADD(minute,3,CompletedAt) FROM dbo.Orders WHERE OrderStatus=2 AND PaymentMethod=2 AND OrderId%97=0 AND TotalAmount>5000 AND DATEADD(minute,3,CompletedAt)<=@AsOfUtc;
INSERT dbo.PaymentTransactions(OrderId,ReferenceCode,Amount,Gateway,CreatedAt)
SELECT OrderId,CONCAT('DEMO-LATE-',OrderId),TotalAmount+CASE WHEN OrderId%2=0 THEN 5000 ELSE 0 END,'DEV_SIMULATION',DATEADD(minute,3,CreatedAt) FROM dbo.Orders WHERE OrderStatus=3;
INSERT dbo.PaymentTransactions(OrderId,ReferenceCode,Amount,Gateway,CreatedAt)
SELECT OrderId,CONCAT('DEMO-PENDING-',OrderId),CASE WHEN OrderId=200012 THEN TotalAmount-1000 ELSE TotalAmount+1000 END,'DEV_SIMULATION',DATEADD(second,5,CreatedAt) FROM dbo.Orders WHERE OrderId IN(200012,200014) AND TotalAmount>1000;
UPDATE b SET StockQuantity=ISNULL(i.Qty,0)-ISNULL(s.Qty,0),ReservedQuantity=ISNULL(r.Qty,0)
FROM dbo.Books b LEFT JOIN (SELECT BookId,SUM(Quantity) Qty FROM dbo.ImportReceiptDetails GROUP BY BookId) i ON i.BookId=b.BookId LEFT JOIN (SELECT d.BookId,SUM(d.Quantity) Qty FROM dbo.OrderDetails d JOIN dbo.Orders o ON o.OrderId=d.OrderId WHERE o.OrderStatus=2 GROUP BY d.BookId) s ON s.BookId=b.BookId LEFT JOIN(SELECT d.BookId,SUM(d.Quantity) Qty FROM dbo.OrderDetails d JOIN dbo.Orders o ON o.OrderId=d.OrderId WHERE o.OrderStatus=1 GROUP BY d.BookId) r ON r.BookId=b.BookId;

-- Salary snapshots: completed months Paid; current month mixes eligible early-paid full-time managers and Drafts. No future Paid rows.
;WITH H AS(SELECT a.EmployeeId,YEAR(s.WorkDate) Y,MONTH(s.WorkDate) M,SUM(a.WorkedHours) Hours FROM dbo.EmployeeShiftAssignments a JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId WHERE a.IsActive=1 AND s.Status=2 GROUP BY a.EmployeeId,YEAR(s.WorkDate),MONTH(s.WorkDate))
INSERT dbo.SalaryPayments(EmployeeId,PayMonth,PayYear,EmploymentTypeSnapshot,WorkedHoursSnapshot,HourlyRateSnapshot,BaseSalarySnapshot,AllowanceAmount,DeductionAmount,NetSalary,Status,PaidByUserId,PaidAt,Note,CreatedAt)
SELECT e.EmployeeId,MONTH(m.StartDay),YEAR(m.StartDay),e.EmploymentType,CASE WHEN e.EmploymentType=2 THEN ISNULL(h.Hours,0) END,e.HourlyRate,b.Base,adj.Allowance,adj.Deduction,b.Base+adj.Allowance-adj.Deduction,CASE WHEN m.M<@LastMonth OR e.EmployeeId IN(1,2,3) THEN 2 ELSE 1 END,CASE WHEN m.M<@LastMonth OR e.EmployeeId IN(1,2,3) THEN 1 END,CASE WHEN m.M<@LastMonth THEN DATEADD(minute,1350-420,CONVERT(datetime2(0),DATEADD(day,-1,m.EndDay))) WHEN e.EmployeeId IN(1,2,3) THEN @AsOfUtc END,N'Phiếu lương demo',CASE WHEN m.M=@LastMonth THEN DATEADD(minute,-1,@AsOfUtc) ELSE DATEADD(minute,1340-420,CONVERT(datetime2(0),DATEADD(day,-1,m.EndDay))) END
FROM #Months m CROSS JOIN dbo.Employees e LEFT JOIN H h ON h.EmployeeId=e.EmployeeId AND h.Y=YEAR(m.StartDay) AND h.M=MONTH(m.StartDay)
CROSS APPLY(SELECT CONVERT(decimal(18,0),CASE WHEN e.EmploymentType=1 THEN e.CurrentBaseSalary ELSE ROUND(ISNULL(h.Hours,0)*e.HourlyRate,0) END) Base) b
CROSS APPLY(SELECT IIF(e.EmployeeId%3=0,300000,0) Allowance,CASE WHEN e.EmployeeId%4=0 AND b.Base>=100000 THEN 100000 ELSE 0 END Deduction) adj
WHERE (e.IsActive=1 OR YEAR(m.StartDay)<YEAR(@Today)-1) AND (m.M<@LastMonth OR (e.EmployeeId<=15 AND (e.EmploymentType=1 OR NOT EXISTS(SELECT 1 FROM dbo.EmployeeShiftAssignments a JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId WHERE a.EmployeeId=e.EmployeeId AND a.IsActive=1 AND s.Status=1 AND YEAR(s.WorkDate)=YEAR(m.StartDay) AND MONTH(s.WorkDate)=MONTH(m.StartDay)))));

INSERT dbo.KioskIncidents(KioskId,ErrorCode,Description,CreatedAt,ResolvedAt)
SELECT 1+(m.M*3+n)%12,CASE n WHEN 1 THEN 'PRINTER_WARNING' WHEN 2 THEN 'PAYMENT_TIMEOUT' ELSE 'CAMERA_OFFLINE' END,N'Sự cố thiết bị mô phỏng - không gửi lệnh phần cứng',DATEADD(minute,60*n-420,CONVERT(datetime2(0),m.StartDay)),CASE WHEN n<>3 OR m.M<@LastMonth THEN DATEADD(minute,60*n+120-420,CONVERT(datetime2(0),m.StartDay)) END FROM #Months m CROSS JOIN #N WHERE n<=3;

-- Integrity gates: any failure throws before COMMIT.
IF (SELECT COUNT(*) FROM dbo.Orders)<>(SELECT COUNT(*) FROM #Plan) OR (SELECT COUNT(*) FROM dbo.OrderDetails)<>(SELECT COUNT(*) FROM #Cart)
    THROW 51002,'Order/cart coverage mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.Members WHERE LEN(PhoneNumber)<>10 OR LEFT(PhoneNumber,2) NOT IN('03','05','07','08','09') OR PhoneNumber COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%' OR NULLIF(LTRIM(RTRIM(FullName)),N'') IS NULL OR LEN(FullName)>255)
    THROW 51002,'Member form validation failed.',1;
IF EXISTS(SELECT 1 FROM dbo.Employees WHERE PhoneNumber IS NULL OR LEN(PhoneNumber)<>10 OR LEFT(PhoneNumber,2) NOT IN('03','05','07','08','09') OR PhoneNumber COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%' OR Email NOT LIKE '%_@_%._%' OR LEN(Email)>255 OR LEN(EmployeeCode)>50 OR NULLIF(LTRIM(RTRIM(EmployeeCode)),'') IS NULL OR LEN(FullName)>255 OR LEN(Position)>100 OR (EmploymentType=1 AND (CurrentBaseSalary IS NULL OR HourlyRate IS NOT NULL)) OR (EmploymentType=2 AND (CurrentBaseSalary IS NOT NULL OR HourlyRate IS NULL)))
    THROW 51002,'Employee form validation failed.',1;
IF EXISTS(SELECT 1 FROM dbo.Suppliers WHERE PhoneNumber IS NULL OR PhoneNumber COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%' OR NOT((LEN(PhoneNumber)=10 AND LEFT(PhoneNumber,2) IN('03','05','07','08','09')) OR (LEN(PhoneNumber)=11 AND LEFT(PhoneNumber,2)='02')) OR LEN(Email)>100 OR (Email IS NOT NULL AND Email NOT LIKE '%_@_%._%') OR NULLIF(LTRIM(RTRIM(Name)),N'') IS NULL OR LEN(Name)>255 OR LEN(ContactName)>100 OR LEN(Address)>500)
    THROW 51002,'Supplier form validation failed.',1;
IF EXISTS(SELECT 1 FROM dbo.Users WHERE LEN(Username) NOT BETWEEN 3 AND 50 OR Username COLLATE Latin1_General_100_BIN2 LIKE '%[^A-Za-z0-9_]%' OR LEN(FullName) NOT BETWEEN 2 AND 100 OR LEN(PasswordHash)<>60)
    THROW 51002,'User form validation failed.',1;
IF EXISTS(SELECT 1 FROM dbo.Books WHERE Barcode IS NULL OR LEN(Barcode) NOT BETWEEN 1 AND 50 OR LEN(Title) NOT BETWEEN 1 AND 255 OR LEN(Author) NOT BETWEEN 1 AND 255 OR CostPrice<0 OR SellingPrice<=0 OR CostPrice<>FLOOR(CostPrice) OR SellingPrice<>FLOOR(SellingPrice) OR SellingPrice>9007199254740991 OR CostPrice>9007199254740991 OR StockQuantity<0 OR ReservedQuantity<0 OR ReservedQuantity>StockQuantity)
    THROW 51002,'Book form/inventory validation failed.',1;
IF EXISTS(SELECT 1 FROM dbo.Kiosks WHERE LEN(MacAddress)<>17 OR MacAddress COLLATE Latin1_General_100_BIN2 NOT LIKE '[0-9A-Fa-f][0-9A-Fa-f]-[0-9A-Fa-f][0-9A-Fa-f]-[0-9A-Fa-f][0-9A-Fa-f]-[0-9A-Fa-f][0-9A-Fa-f]-[0-9A-Fa-f][0-9A-Fa-f]-[0-9A-Fa-f][0-9A-Fa-f]')
    THROW 51002,'Kiosk MAC format invalid.',1;
IF EXISTS(SELECT 1 FROM dbo.PromotionVoucherDiscounts WHERE LEN(Code) NOT BETWEEN 4 AND 32 OR Code COLLATE Latin1_General_100_BIN2 LIKE '%[^A-Z0-9_-]%' OR MinOrderValue<=DiscountAmount OR DiscountAmount<=0 OR MinOrderValue<>FLOOR(MinOrderValue) OR DiscountAmount<>FLOOR(DiscountAmount))
    THROW 51002,'Voucher configuration invalid.',1;
IF EXISTS(SELECT 1 FROM dbo.Promotions p WHERE p.StartDate>p.EndDate OR (p.PromotionType=1 AND (SELECT COUNT(*) FROM dbo.PromotionOrderDiscountTiers t WHERE t.PromotionId=p.PromotionId)<>3))
    OR EXISTS(SELECT 1 FROM dbo.PromotionOrderDiscountTiers t JOIN dbo.PromotionOrderDiscountTiers u ON u.PromotionId=t.PromotionId AND u.TierLevel=t.TierLevel+1 WHERE t.MinOrderValue>=u.MinOrderValue OR t.DiscountAmount>=u.DiscountAmount)
    OR EXISTS(SELECT 1 FROM dbo.PromotionOrderDiscountTiers WHERE MinOrderValue<=DiscountAmount OR DiscountAmount<=0 OR MinOrderValue<>FLOOR(MinOrderValue) OR DiscountAmount<>FLOOR(DiscountAmount))
    OR EXISTS(SELECT 1 FROM dbo.PromotionProductDiscounts pd JOIN dbo.Books b ON b.BookId=pd.BookId WHERE pd.DiscountAmount<=0 OR pd.DiscountAmount>b.SellingPrice OR pd.DiscountAmount<>FLOOR(pd.DiscountAmount))
    THROW 51002,'Promotion tier/product configuration invalid.',1;

IF EXISTS(SELECT 1 FROM dbo.Orders o OUTER APPLY(SELECT SUM(d.LineTotal) Gross,SUM(d.DiscountPerUnitAtTime*d.Quantity) ProductAmount FROM dbo.OrderDetails d WHERE d.OrderId=o.OrderId) d OUTER APPLY(SELECT SUM(p.DiscountAmount) Discount,SUM(CASE WHEN p.PromotionTypeAtTime=2 THEN p.DiscountAmount ELSE 0 END) ProductAmount,SUM(CASE WHEN p.PromotionTypeAtTime<>3 THEN p.DiscountAmount ELSE 0 END) AutomaticAmount,COUNT(*) N FROM dbo.OrderAppliedPromotions p WHERE p.OrderId=o.OrderId) a
WHERE o.SubTotal<>ISNULL(d.Gross,0) OR o.DiscountAmount<>ISNULL(a.Discount,0) OR ISNULL(d.ProductAmount,0)<>ISNULL(a.ProductAmount,0) OR o.TotalAmount<>o.SubTotal-o.DiscountAmount-ISNULL(o.PointsUsedAmountAtTime,0) OR o.PointsUsedAmountAtTime<>o.PointsUsed*1000 OR o.PointsUsed NOT BETWEEN 0 AND 100 OR (o.PointsUsed>0 AND o.MemberId IS NULL) OR o.TotalAmount<=0 OR o.SubTotal<>FLOOR(o.SubTotal) OR o.TotalAmount<>FLOOR(o.TotalAmount) OR (o.OrderStatus=2 AND (o.CompletedAt IS NULL OR o.CompletedAt<o.CreatedAt)) OR (o.OrderStatus<>2 AND o.CompletedAt IS NOT NULL) OR (o.SaleChannel=1 AND (o.PaymentMethod<>2 OR o.KioskId IS NULL OR o.UserId IS NOT NULL)) OR (o.SaleChannel=2 AND (o.UserId IS NULL OR o.KioskId IS NOT NULL)) OR (a.N<>1 AND (o.PromotionId IS NOT NULL OR o.PromotionNameAtTime IS NOT NULL OR o.PromotionTypeAtTime IS NOT NULL OR o.PromotionTierLevelAtTime IS NOT NULL OR o.PromotionMinOrderValueAtTime IS NOT NULL OR o.VoucherCodeAtTime IS NOT NULL)) OR (EXISTS(SELECT 1 FROM dbo.OrderAppliedPromotions p WHERE p.OrderId=o.OrderId AND p.PromotionTypeAtTime=3) AND ISNULL(a.AutomaticAmount,0)*10>o.SubTotal))
    THROW 51002,'Order totals/V9 snapshot/points/status mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.OrderDetails WHERE Quantity<=0 OR UnitPriceAtTime<=0 OR LineTotal<>Quantity*UnitPriceAtTime OR DiscountPerUnitAtTime<0 OR DiscountPerUnitAtTime>UnitPriceAtTime OR UnitPriceAtTime<>FLOOR(UnitPriceAtTime) OR DiscountPerUnitAtTime<>FLOOR(DiscountPerUnitAtTime))
    THROW 51002,'Order detail amount invalid.',1;
IF EXISTS(SELECT 1 FROM dbo.OrderAppliedPromotions a JOIN dbo.Promotions p ON p.PromotionId=a.PromotionId JOIN dbo.Orders o ON o.OrderId=a.OrderId WHERE a.PromotionTypeAtTime<>p.PromotionType OR a.PromotionNameAtTime<>p.Name OR a.DiscountAmount<=0 OR a.DiscountAmount<>FLOOR(a.DiscountAmount) OR o.CreatedAt NOT BETWEEN p.StartDate AND p.EndDate OR p.IsActive<>1)
    THROW 51002,'Applied promotion history mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.OrderAppliedPromotions a JOIN dbo.Orders o ON o.OrderId=a.OrderId WHERE a.PromotionTypeAtTime=1 AND NOT EXISTS(SELECT 1 FROM dbo.PromotionOrderDiscountTiers t WHERE t.PromotionId=a.PromotionId AND t.TierLevel=a.TierLevelAtTime AND t.MinOrderValue=a.MinOrderValueAtTime AND t.DiscountAmount=a.DiscountAmount AND t.MinOrderValue<=o.SubTotal AND NOT EXISTS(SELECT 1 FROM dbo.PromotionOrderDiscountTiers h WHERE h.PromotionId=t.PromotionId AND h.TierLevel>t.TierLevel AND h.MinOrderValue<=o.SubTotal)))
    THROW 51002,'Highest eligible order tier mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.VoucherRedemptions r JOIN dbo.Orders o ON o.OrderId=r.OrderId JOIN dbo.PromotionVoucherDiscounts v ON v.PromotionId=r.PromotionId WHERE r.Status<>o.OrderStatus OR ISNULL(r.MemberId,0)<>ISNULL(o.MemberId,0) OR (v.MemberOnly=1 AND r.MemberId IS NULL) OR o.SubTotal<v.MinOrderValue OR NOT EXISTS(SELECT 1 FROM dbo.OrderAppliedPromotions a WHERE a.OrderId=o.OrderId AND a.PromotionTypeAtTime=3 AND a.PromotionId=r.PromotionId AND a.VoucherCodeAtTime=v.Code AND a.DiscountAmount=v.DiscountAmount AND a.MinOrderValueAtTime=v.MinOrderValue) OR (r.Status=1 AND (r.RedeemedAt IS NOT NULL OR r.ReleasedAt IS NOT NULL)) OR (r.Status=2 AND (r.RedeemedAt IS NULL OR r.RedeemedAt<>o.CompletedAt OR r.ReleasedAt IS NOT NULL)) OR (r.Status=3 AND (r.ReleasedAt IS NULL OR r.RedeemedAt IS NOT NULL OR r.ReleasedAt<r.CreatedAt)))
    OR EXISTS(SELECT 1 FROM dbo.OrderAppliedPromotions a WHERE a.PromotionTypeAtTime=3 AND NOT EXISTS(SELECT 1 FROM dbo.VoucherRedemptions r WHERE r.OrderId=a.OrderId AND r.PromotionId=a.PromotionId))
    OR EXISTS(SELECT 1 FROM dbo.PromotionVoucherDiscounts v WHERE v.UsageLimit IS NOT NULL AND v.UsageLimit<(SELECT COUNT(*) FROM dbo.VoucherRedemptions r WHERE r.PromotionId=v.PromotionId AND r.Status IN(1,2)))
    OR EXISTS(SELECT 1 FROM dbo.VoucherRedemptions r JOIN dbo.PromotionVoucherDiscounts v ON v.PromotionId=r.PromotionId WHERE r.Status IN(1,2) AND v.PerMemberLimit IS NOT NULL GROUP BY r.PromotionId,r.MemberId,v.PerMemberLimit HAVING COUNT(*)>v.PerMemberLimit)
    THROW 51002,'Voucher ledger/limit mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.Members m OUTER APPLY(SELECT SUM(CASE WHEN p.Type=1 THEN p.Points ELSE -p.Points END) Balance FROM dbo.PointTransactions p WHERE p.MemberId=m.MemberId) x WHERE m.Points<>ISNULL(x.Balance,0) OR m.Points<0)
    OR EXISTS(SELECT 1 FROM (SELECT SUM(CASE WHEN Type=1 THEN Points ELSE -Points END) OVER(PARTITION BY MemberId ORDER BY CreatedAt,PointTransactionId ROWS UNBOUNDED PRECEDING) RunningBalance FROM dbo.PointTransactions) x WHERE RunningBalance<0)
    OR EXISTS(SELECT 1 FROM dbo.PointTransactions p JOIN dbo.Members m ON m.MemberId=p.MemberId JOIN dbo.Orders o ON o.OrderId=p.OrderId WHERE p.Points<=0 OR p.Type NOT IN(1,2) OR p.CreatedAt<m.CreatedAt OR p.CreatedAt<o.CreatedAt OR p.MemberId<>o.MemberId OR o.MemberId IS NULL)
    THROW 51002,'Member point balance/history mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.Orders o OUTER APPLY(SELECT SUM(CASE WHEN p.Type=2 THEN p.Points ELSE 0 END) Redeemed,SUM(CASE WHEN p.Type=1 THEN p.Points ELSE 0 END) Earned FROM dbo.PointTransactions p WHERE p.OrderId=o.OrderId) x WHERE ISNULL(x.Redeemed,0)<>o.PointsUsed OR ISNULL(x.Earned,0)<>CASE WHEN o.OrderStatus=3 THEN o.PointsUsed WHEN o.OrderStatus=2 AND o.MemberId IS NOT NULL THEN FLOOR(o.TotalAmount/10000) ELSE 0 END)
    THROW 51002,'Per-order point award/hold/refund mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.Orders o WHERE o.OrderStatus=2 AND NOT EXISTS(SELECT 1 FROM dbo.PaymentTransactions p WHERE p.OrderId=o.OrderId AND p.Amount=o.TotalAmount AND p.CreatedAt=o.CompletedAt))
    OR EXISTS(SELECT 1 FROM dbo.PaymentTransactions p JOIN dbo.Orders o ON o.OrderId=p.OrderId WHERE p.Amount<=0 OR p.Amount<>FLOOR(p.Amount) OR p.CreatedAt<o.CreatedAt OR (o.OrderStatus=1 AND p.Amount=o.TotalAmount))
    THROW 51002,'Payment ledger mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.ImportReceipts r OUTER APPLY(SELECT SUM(d.Quantity*d.CostPrice) Amount FROM dbo.ImportReceiptDetails d WHERE d.ImportReceiptId=r.ImportReceiptId) a WHERE r.TotalAmount<>ISNULL(a.Amount,0) OR r.TotalAmount<=0)
    OR EXISTS(SELECT 1 FROM dbo.ImportReceiptDetails WHERE Quantity<=0 OR CostPrice<0 OR CostPrice<>FLOOR(CostPrice))
    THROW 51002,'Import receipt amount mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.Books b OUTER APPLY(SELECT SUM(Quantity) Qty FROM dbo.ImportReceiptDetails WHERE BookId=b.BookId) i OUTER APPLY(SELECT SUM(CASE WHEN o.OrderStatus=2 THEN d.Quantity ELSE 0 END) Sold,SUM(CASE WHEN o.OrderStatus=1 THEN d.Quantity ELSE 0 END) Reserved FROM dbo.OrderDetails d JOIN dbo.Orders o ON o.OrderId=d.OrderId WHERE d.BookId=b.BookId) s WHERE b.StockQuantity<>ISNULL(i.Qty,0)-ISNULL(s.Sold,0) OR b.ReservedQuantity<>ISNULL(s.Reserved,0))
    THROW 51002,'Inventory reconciliation mismatch.',1;
-- Running available quantity: import +, checkout hold -, cancel release +; Paid holds remain deducted.
IF EXISTS(SELECT 1 FROM (
 SELECT BookId,SUM(Qty) OVER(PARTITION BY BookId ORDER BY AtTime,EventType,EventId ROWS UNBOUNDED PRECEDING) Available
 FROM (SELECT d.BookId,r.CreatedAt AtTime,0 EventType,r.ImportReceiptId EventId,d.Quantity Qty FROM dbo.ImportReceiptDetails d JOIN dbo.ImportReceipts r ON r.ImportReceiptId=d.ImportReceiptId
 UNION ALL SELECT d.BookId,o.CreatedAt,1,o.OrderId,-d.Quantity FROM dbo.OrderDetails d JOIN dbo.Orders o ON o.OrderId=d.OrderId
 UNION ALL SELECT d.BookId,o.UpdatedAt,2,o.OrderId,d.Quantity FROM dbo.OrderDetails d JOIN dbo.Orders o ON o.OrderId=d.OrderId WHERE o.OrderStatus=3) movements
) x WHERE Available<0)
    THROW 51002,'Historical available stock became negative.',1;

IF EXISTS(SELECT 1 FROM dbo.Orders o JOIN dbo.Members m ON m.MemberId=o.MemberId WHERE m.CreatedAt>o.CreatedAt)
    OR EXISTS(SELECT 1 FROM dbo.Orders o JOIN dbo.OrderDetails d ON d.OrderId=o.OrderId JOIN dbo.Books b ON b.BookId=d.BookId WHERE b.CreatedAt>o.CreatedAt OR (b.IsActive=0 AND (b.UpdatedAt IS NULL OR b.UpdatedAt<=o.CreatedAt)))
    OR EXISTS(SELECT 1 FROM dbo.ImportReceipts r JOIN dbo.Suppliers s ON s.SupplierId=r.SupplierId WHERE r.CreatedAt<s.CreatedAt OR (s.IsActive=0 AND (s.UpdatedAt IS NULL OR s.UpdatedAt<=r.CreatedAt)))
    THROW 51002,'Historical master-data timeline mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.Orders o JOIN dbo.EmployeeShiftAssignments a ON a.AssignmentId=o.EmployeeShiftAssignmentId JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId JOIN dbo.Employees e ON e.EmployeeId=a.EmployeeId WHERE a.IsActive<>1 OR s.Status=3 OR s.WorkDate<>CONVERT(date,DATEADD(hour,7,o.CreatedAt)) OR CONVERT(time,DATEADD(hour,7,o.CreatedAt))<s.StartTime OR CONVERT(time,DATEADD(hour,7,o.CreatedAt))>=s.EndTime OR o.EmployeeCodeAtTime<>e.EmployeeCode OR o.EmployeeNameAtTime<>e.FullName OR (o.SaleChannel=2 AND o.UserId<>e.UserId) OR (o.SaleChannel=1 AND ISNULL(o.KioskId,0)<>ISNULL(a.AssignedKioskId,0)))
    THROW 51002,'Order employee/shift responsibility mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.EmployeeShiftAssignments a JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId JOIN dbo.Employees e ON e.EmployeeId=a.EmployeeId WHERE s.WorkDate<CONVERT(date,DATEADD(hour,7,e.HireDate)) OR (e.IsActive=0 AND CONVERT(date,DATEADD(hour,7,e.UpdatedAt))<=s.WorkDate) OR a.WorkedHours<0 OR a.WorkedHours>CONVERT(decimal(9,2),(DATEDIFF(minute,s.StartTime,s.EndTime)+CASE WHEN s.EndTime<s.StartTime THEN 1440 ELSE 0 END)/60.0) OR (s.Status=2 AND a.IsActive=1 AND a.WorkedHours IS NULL))
    OR EXISTS(SELECT 1 FROM dbo.WorkShifts s WHERE s.StartTime=s.EndTime OR (s.Status=2 AND (s.FinalizedAt IS NULL OR s.FinalizedByUserId IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.EmployeeShiftAssignments a WHERE a.WorkShiftId=s.WorkShiftId AND a.IsActive=1))) OR (s.Status<>2 AND (s.FinalizedAt IS NOT NULL OR s.FinalizedByUserId IS NOT NULL)))
    THROW 51002,'Shift/assignment state mismatch.',1;
-- Validate overlap for active assignments using real local date/time (including overnight shifts).
IF EXISTS(SELECT 1 FROM (
 SELECT a.EmployeeId,a.AssignedKioskId,a.AssignmentId,DATEADD(minute,DATEDIFF(minute,CONVERT(time,'00:00'),s.StartTime),CONVERT(datetime2(0),s.WorkDate)) StartAt,DATEADD(minute,DATEDIFF(minute,CONVERT(time,'00:00'),s.EndTime)+CASE WHEN s.EndTime<s.StartTime THEN 1440 ELSE 0 END,CONVERT(datetime2(0),s.WorkDate)) EndAt
 FROM dbo.EmployeeShiftAssignments a JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId WHERE a.IsActive=1 AND s.Status IN(1,2)
) a JOIN (
 SELECT a.EmployeeId,a.AssignedKioskId,a.AssignmentId,DATEADD(minute,DATEDIFF(minute,CONVERT(time,'00:00'),s.StartTime),CONVERT(datetime2(0),s.WorkDate)) StartAt,DATEADD(minute,DATEDIFF(minute,CONVERT(time,'00:00'),s.EndTime)+CASE WHEN s.EndTime<s.StartTime THEN 1440 ELSE 0 END,CONVERT(datetime2(0),s.WorkDate)) EndAt
 FROM dbo.EmployeeShiftAssignments a JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId WHERE a.IsActive=1 AND s.Status IN(1,2)
) b ON a.AssignmentId<b.AssignmentId AND a.StartAt<b.EndAt AND b.StartAt<a.EndAt AND (a.EmployeeId=b.EmployeeId OR (a.AssignedKioskId IS NOT NULL AND a.AssignedKioskId=b.AssignedKioskId)))
    THROW 51002,'Employee/Kiosk shift overlap detected.',1;
IF EXISTS(SELECT 1 FROM dbo.SalaryPayments p JOIN dbo.Employees e ON e.EmployeeId=p.EmployeeId OUTER APPLY(SELECT ISNULL(SUM(a.WorkedHours),0) Hours FROM dbo.EmployeeShiftAssignments a JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId WHERE a.EmployeeId=p.EmployeeId AND a.IsActive=1 AND s.Status=2 AND YEAR(s.WorkDate)=p.PayYear AND MONTH(s.WorkDate)=p.PayMonth) h WHERE p.NetSalary<>p.BaseSalarySnapshot+p.AllowanceAmount-p.DeductionAmount OR p.NetSalary<0 OR p.PayMonth NOT BETWEEN 1 AND 12 OR p.PayYear<YEAR(@Start) OR (p.EmploymentTypeSnapshot=1 AND (p.WorkedHoursSnapshot IS NOT NULL OR p.HourlyRateSnapshot IS NOT NULL OR p.BaseSalarySnapshot<>e.CurrentBaseSalary)) OR (p.EmploymentTypeSnapshot=2 AND (p.WorkedHoursSnapshot IS NULL OR p.WorkedHoursSnapshot<>h.Hours OR p.HourlyRateSnapshot IS NULL OR p.BaseSalarySnapshot<>ROUND(h.Hours*p.HourlyRateSnapshot,0))) OR (p.Status=2 AND (p.PaidAt IS NULL OR p.PaidAt<p.CreatedAt OR p.PaidByUserId<>1 OR p.PaidByUserId IS NULL)) OR (p.Status=1 AND (p.PaidAt IS NOT NULL OR p.PaidByUserId IS NOT NULL OR e.IsActive=0)) OR ((p.Status=2 OR p.EmploymentTypeSnapshot=2) AND EXISTS(SELECT 1 FROM dbo.EmployeeShiftAssignments a JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId WHERE a.EmployeeId=p.EmployeeId AND a.IsActive=1 AND s.Status=1 AND YEAR(s.WorkDate)=p.PayYear AND MONTH(s.WorkDate)=p.PayMonth)))
    THROW 51002,'Salary snapshots/status/shift source mismatch.',1;
IF EXISTS(SELECT 1 FROM dbo.SalaryPayments p JOIN dbo.EmployeeShiftAssignments a ON a.EmployeeId=p.EmployeeId JOIN dbo.WorkShifts s ON s.WorkShiftId=a.WorkShiftId WHERE p.Status=2 AND a.IsActive=1 AND s.Status=2 AND YEAR(s.WorkDate)=p.PayYear AND MONTH(s.WorkDate)=p.PayMonth AND s.FinalizedAt>p.PaidAt)
    THROW 51002,'Salary paid before shift finalization.',1;
-- Historical event timestamps must not be future; scheduled Open shifts and upcoming promotions may be future.
IF EXISTS(SELECT 1 FROM dbo.Orders WHERE CreatedAt>@AsOfUtc OR CompletedAt>@AsOfUtc OR UpdatedAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.Members WHERE CreatedAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.ImportReceipts WHERE CreatedAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.PaymentTransactions WHERE CreatedAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.PointTransactions WHERE CreatedAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.SalaryPayments WHERE CreatedAt>@AsOfUtc OR PaidAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.WorkShifts WHERE CreatedAt>@AsOfUtc OR FinalizedAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.VoucherRedemptions WHERE CreatedAt>@AsOfUtc OR RedeemedAt>@AsOfUtc OR ReleasedAt>@AsOfUtc)
 OR EXISTS(SELECT 1 FROM dbo.KioskIncidents WHERE CreatedAt>@AsOfUtc OR ResolvedAt>@AsOfUtc)
    THROW 51002,'Future historical event found.',1;
IF EXISTS(SELECT 1 FROM #Months m WHERE NOT EXISTS(SELECT 1 FROM dbo.Orders o WHERE o.OrderStatus=2 AND DATEADD(hour,7,o.CompletedAt)>=m.StartDay AND DATEADD(hour,7,o.CompletedAt)<m.EndDay) OR NOT EXISTS(SELECT 1 FROM dbo.ImportReceipts r WHERE DATEADD(hour,7,r.CreatedAt)>=m.StartDay AND DATEADD(hour,7,r.CreatedAt)<m.EndDay) OR NOT EXISTS(SELECT 1 FROM dbo.Members x WHERE DATEADD(hour,7,x.CreatedAt)>=m.StartDay AND DATEADD(hour,7,x.CreatedAt)<m.EndDay) OR NOT EXISTS(SELECT 1 FROM dbo.WorkShifts s WHERE s.WorkDate>=m.StartDay AND s.WorkDate<m.EndDay AND s.Status=2) OR NOT EXISTS(SELECT 1 FROM dbo.SalaryPayments p WHERE p.PayYear=YEAR(m.StartDay) AND p.PayMonth=MONTH(m.StartDay) AND p.Status=2))
    THROW 51002,'One or more month buckets lack required history.',1;
IF NOT EXISTS(SELECT 1 FROM dbo.Members WHERE Points=100) OR NOT EXISTS(SELECT 1 FROM dbo.Members WHERE Points>100) OR NOT EXISTS(SELECT 1 FROM dbo.Members WHERE Points=0)
 OR NOT EXISTS(SELECT 1 FROM dbo.Books WHERE BookId=145 AND StockQuantity=0) OR NOT EXISTS(SELECT 1 FROM dbo.Books WHERE BookId=146 AND StockQuantity-ReservedQuantity=3) OR NOT EXISTS(SELECT 1 FROM dbo.Books WHERE BookId=147 AND StockQuantity=ReservedQuantity AND ReservedQuantity>0)
 OR NOT EXISTS(SELECT 1 FROM dbo.VoucherRedemptions WHERE Status=1) OR NOT EXISTS(SELECT 1 FROM dbo.VoucherRedemptions WHERE Status=2) OR NOT EXISTS(SELECT 1 FROM dbo.VoucherRedemptions WHERE Status=3) OR (SELECT COUNT(*) FROM dbo.VoucherRedemptions WHERE PromotionId=1001 AND Status IN(1,2))<>1
    THROW 51002,'Representative demo case coverage missing.',1;

-- Evidence: source data and business totals; all result sets are produced before commit/rollback.
SELECT t.name AS TableName,SUM(p.rows) AS SeededRows FROM sys.tables t JOIN sys.partitions p ON p.object_id=t.object_id AND p.index_id IN(0,1) WHERE t.name IN(SELECT Name FROM @Tables) AND t.schema_id=SCHEMA_ID('dbo') GROUP BY t.name ORDER BY t.name;
SELECT CONVERT(char(7),m.StartDay,120) AS [Month],ISNULL(o.PaidOrders,0) PaidOrders,ISNULL(o.Revenue,0) RevenueVND,ISNULL(i.ImportReceipts,0) ImportReceipts,ISNULL(i.ImportValue,0) ImportValueVND,ISNULL(x.MemberCount,0) NewMembers,ISNULL(h.Shifts,0) FinalizedShifts,ISNULL(s.PaidCount,0) PaidSalaryCount,ISNULL(s.PaidSalary,0) PaidSalaryVND,ISNULL(s.DraftCount,0) DraftSalaryCount
FROM #Months m
OUTER APPLY(SELECT COUNT(*) PaidOrders,SUM(TotalAmount) Revenue FROM dbo.Orders o WHERE o.OrderStatus=2 AND o.CompletedAt>=DATEADD(hour,-7,CONVERT(datetime2(0),m.StartDay)) AND o.CompletedAt<DATEADD(hour,-7,CONVERT(datetime2(0),m.EndDay))) o
OUTER APPLY(SELECT COUNT(*) ImportReceipts,SUM(TotalAmount) ImportValue FROM dbo.ImportReceipts r WHERE r.CreatedAt>=DATEADD(hour,-7,CONVERT(datetime2(0),m.StartDay)) AND r.CreatedAt<DATEADD(hour,-7,CONVERT(datetime2(0),m.EndDay))) i
OUTER APPLY(SELECT COUNT(*) MemberCount FROM dbo.Members x WHERE x.CreatedAt>=DATEADD(hour,-7,CONVERT(datetime2(0),m.StartDay)) AND x.CreatedAt<DATEADD(hour,-7,CONVERT(datetime2(0),m.EndDay))) x
OUTER APPLY(SELECT COUNT(*) Shifts FROM dbo.WorkShifts s WHERE s.Status=2 AND s.WorkDate>=m.StartDay AND s.WorkDate<m.EndDay) h
OUTER APPLY(SELECT SUM(CASE WHEN Status=2 THEN 1 ELSE 0 END) PaidCount,SUM(CASE WHEN Status=2 THEN NetSalary ELSE 0 END) PaidSalary,SUM(CASE WHEN Status=1 THEN 1 ELSE 0 END) DraftCount FROM dbo.SalaryPayments WHERE PayYear=YEAR(m.StartDay) AND PayMonth=MONTH(m.StartDay)) s ORDER BY m.StartDay;
SELECT YEAR(DATEADD(hour,7,CompletedAt)) [Year],COUNT(*) PaidOrders,SUM(SubTotal) GrossVND,SUM(DiscountAmount) DiscountsVND,SUM(PointsUsedAmountAtTime) PointsVND,SUM(TotalAmount) RevenueVND FROM dbo.Orders WHERE OrderStatus=2 GROUP BY YEAR(DATEADD(hour,7,CompletedAt)) ORDER BY [Year];
SELECT a.PromotionTypeAtTime,COUNT(*) AppliedCount,SUM(a.DiscountAmount) AppliedDiscountVND FROM dbo.OrderAppliedPromotions a JOIN dbo.Orders o ON o.OrderId=a.OrderId WHERE o.OrderStatus=2 GROUP BY a.PromotionTypeAtTime ORDER BY a.PromotionTypeAtTime;
-- Demo guide result sets (synthetic accounts/phones only).
SELECT Username,Role,IsActive FROM dbo.Users WHERE Username IN('admin','manager_demo','staff_demo');
SELECT BookId,Barcode,Title,SellingPrice,StockQuantity,ReservedQuantity,StockQuantity-ReservedQuantity Available FROM dbo.Books WHERE BookId IN(1,2,3,31,131,145,146,147,148,149) ORDER BY BookId;
SELECT TOP(12) MemberId,PhoneNumber,FullName,Points FROM dbo.Members WHERE MemberId IN(1,9,10) OR Points BETWEEN 1 AND 10 OR Points=100 ORDER BY CASE WHEN MemberId IN(1,9,10) THEN 0 ELSE 1 END,MemberId;
SELECT v.Code,p.Name,v.MinOrderValue,v.DiscountAmount,v.UsageLimit,v.MemberOnly,v.PerMemberLimit,p.IsActive,p.StartDate,p.EndDate,(SELECT COUNT(*) FROM dbo.VoucherRedemptions r WHERE r.PromotionId=v.PromotionId AND r.Status IN(1,2)) QuotaConsumed FROM dbo.PromotionVoucherDiscounts v JOIN dbo.Promotions p ON p.PromotionId=v.PromotionId WHERE p.PromotionId>=1000 OR p.PromotionId=@LastMonth*3+3 ORDER BY v.Code;
SELECT TOP(30) p.Scenario,o.OrderId,o.OrderCode,o.OrderStatus,o.SubTotal,o.DiscountAmount,o.PointsUsed,o.TotalAmount FROM #Plan p JOIN dbo.Orders o ON o.OrderId=p.OrderId WHERE p.M=@LastMonth ORDER BY p.OrderId DESC;
SELECT WorkShiftId,ShiftName,WorkDate,StartTime,EndTime,Status FROM dbo.WorkShifts WHERE WorkShiftId>=100001 ORDER BY WorkShiftId;
SELECT TOP(30) p.SalaryPaymentId,e.EmployeeCode,e.FullName,p.PayYear,p.PayMonth,p.EmploymentTypeSnapshot,p.Status,p.NetSalary FROM dbo.SalaryPayments p JOIN dbo.Employees e ON e.EmployeeId=p.EmployeeId WHERE p.PayYear=YEAR(@Today) AND p.PayMonth=MONTH(@Today) ORDER BY e.EmployeeId;
IF @Mode='TRIAL'
BEGIN
    ROLLBACK TRANSACTION;
    SELECT 'TRIAL PASS - rolled back. Existing data retained; identity gaps may remain.' AS Result;
END
ELSE
BEGIN
    COMMIT TRANSACTION;
    SELECT 'APPLY PASS - clean/reseed committed' AS Result,@BackupFile AS VerifiedBackup,@AsOfUtc AS SeedAsOfUtc;
END;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    SELECT 'FAILED - transaction rolled back' AS Result,ERROR_NUMBER() AS ErrorNumber,ERROR_LINE() AS ErrorLine,ERROR_MESSAGE() AS ErrorMessage,@BackupFile AS BackupFile;
    THROW;
END CATCH;
