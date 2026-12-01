using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookKiosk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EnforcePositiveMiniHrIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            if (migrationBuilder.ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            {
                migrationBuilder.Sql(@"
DECLARE @oldId INT, @newId INT, @code VARCHAR(50), @userId INT;

WHILE EXISTS (SELECT 1 FROM [Employees] WHERE [EmployeeId] <= 0)
BEGIN
    SELECT TOP (1) @oldId = [EmployeeId], @code = [EmployeeCode], @userId = [UserId]
    FROM [Employees]
    WHERE [EmployeeId] <= 0
    ORDER BY [EmployeeId];

    SELECT @newId = ISNULL(MAX([EmployeeId]), 0) + 1 FROM [Employees] WHERE [EmployeeId] > 0;

    SET IDENTITY_INSERT [Employees] ON;
    INSERT INTO [Employees] (
        [EmployeeId], [EmployeeCode], [UserId], [FullName], [PhoneNumber], [Email],
        [Position], [HireDate], [CurrentBaseSalary], [IsActive], [CreatedAt], [UpdatedAt],
        [EmploymentType], [HourlyRate]
    )
    SELECT
        @newId, '__TMP_' + CAST(@newId AS VARCHAR(20)), NULL, [FullName], [PhoneNumber], [Email],
        [Position], [HireDate], [CurrentBaseSalary], [IsActive], [CreatedAt], [UpdatedAt],
        [EmploymentType], [HourlyRate]
    FROM [Employees]
    WHERE [EmployeeId] = @oldId;
    SET IDENTITY_INSERT [Employees] OFF;

    UPDATE [EmployeeShiftAssignments] SET [EmployeeId] = @newId WHERE [EmployeeId] = @oldId;
    UPDATE [SalaryPayments] SET [EmployeeId] = @newId WHERE [EmployeeId] = @oldId;

    DELETE FROM [Employees] WHERE [EmployeeId] = @oldId;

    UPDATE [Employees]
    SET [EmployeeCode] = @code, [UserId] = @userId
    WHERE [EmployeeId] = @newId;
END;

WHILE EXISTS (SELECT 1 FROM [WorkShifts] WHERE [WorkShiftId] <= 0)
BEGIN
    SELECT TOP (1) @oldId = [WorkShiftId] FROM [WorkShifts] WHERE [WorkShiftId] <= 0 ORDER BY [WorkShiftId];
    SELECT @newId = ISNULL(MAX([WorkShiftId]), 0) + 1 FROM [WorkShifts] WHERE [WorkShiftId] > 0;

    SET IDENTITY_INSERT [WorkShifts] ON;
    INSERT INTO [WorkShifts] ([WorkShiftId], [ShiftName], [WorkDate], [StartTime], [EndTime], [Status], [FinalizedAt], [FinalizedByUserId], [CreatedAt], [UpdatedAt])
    SELECT @newId, [ShiftName], [WorkDate], [StartTime], [EndTime], [Status], [FinalizedAt], [FinalizedByUserId], [CreatedAt], [UpdatedAt]
    FROM [WorkShifts] WHERE [WorkShiftId] = @oldId;
    SET IDENTITY_INSERT [WorkShifts] OFF;

    UPDATE [EmployeeShiftAssignments] SET [WorkShiftId] = @newId WHERE [WorkShiftId] = @oldId;
    DELETE FROM [WorkShifts] WHERE [WorkShiftId] = @oldId;
END;

WHILE EXISTS (SELECT 1 FROM [EmployeeShiftAssignments] WHERE [AssignmentId] <= 0)
BEGIN
    SELECT TOP (1) @oldId = [AssignmentId] FROM [EmployeeShiftAssignments] WHERE [AssignmentId] <= 0 ORDER BY [AssignmentId];
    SELECT @newId = ISNULL(MAX([AssignmentId]), 0) + 1 FROM [EmployeeShiftAssignments] WHERE [AssignmentId] > 0;

    SET IDENTITY_INSERT [EmployeeShiftAssignments] ON;
    INSERT INTO [EmployeeShiftAssignments] ([AssignmentId], [WorkShiftId], [EmployeeId], [AssignedKioskId], [WorkedHours], [Note], [IsActive], [CreatedAt], [UpdatedAt])
    SELECT @newId, [WorkShiftId], [EmployeeId], [AssignedKioskId], [WorkedHours], [Note], [IsActive], [CreatedAt], [UpdatedAt]
    FROM [EmployeeShiftAssignments] WHERE [AssignmentId] = @oldId;
    SET IDENTITY_INSERT [EmployeeShiftAssignments] OFF;

    UPDATE [Orders] SET [EmployeeShiftAssignmentId] = @newId WHERE [EmployeeShiftAssignmentId] = @oldId;
    DELETE FROM [EmployeeShiftAssignments] WHERE [AssignmentId] = @oldId;
END;

WHILE EXISTS (SELECT 1 FROM [SalaryPayments] WHERE [SalaryPaymentId] <= 0)
BEGIN
    SELECT TOP (1) @oldId = [SalaryPaymentId] FROM [SalaryPayments] WHERE [SalaryPaymentId] <= 0 ORDER BY [SalaryPaymentId];
    SELECT @newId = ISNULL(MAX([SalaryPaymentId]), 0) + 1 FROM [SalaryPayments] WHERE [SalaryPaymentId] > 0;

    SET IDENTITY_INSERT [SalaryPayments] ON;
    INSERT INTO [SalaryPayments] (
        [SalaryPaymentId], [EmployeeId], [PayMonth], [PayYear], [BaseSalarySnapshot],
        [AllowanceAmount], [DeductionAmount], [NetSalary], [Status], [PaidAt], [PaidByUserId],
        [Note], [CreatedAt], [UpdatedAt], [EmploymentTypeSnapshot], [HourlyRateSnapshot], [WorkedHoursSnapshot]
    )
    SELECT
        @newId, [EmployeeId], [PayMonth], [PayYear], [BaseSalarySnapshot],
        [AllowanceAmount], [DeductionAmount], [NetSalary], [Status], [PaidAt], [PaidByUserId],
        [Note], [CreatedAt], [UpdatedAt], [EmploymentTypeSnapshot], [HourlyRateSnapshot], [WorkedHoursSnapshot]
    FROM [SalaryPayments] WHERE [SalaryPaymentId] = @oldId;
    SET IDENTITY_INSERT [SalaryPayments] OFF;

    DELETE FROM [SalaryPayments] WHERE [SalaryPaymentId] = @oldId;
END;

DECLARE @reseed INT;
SELECT @reseed = ISNULL(MAX([EmployeeId]), 1) FROM [Employees];
IF IDENT_CURRENT('Employees') < @reseed DBCC CHECKIDENT ('[Employees]', RESEED, @reseed);

SELECT @reseed = ISNULL(MAX([WorkShiftId]), 1) FROM [WorkShifts];
IF IDENT_CURRENT('WorkShifts') < @reseed DBCC CHECKIDENT ('[WorkShifts]', RESEED, @reseed);

SELECT @reseed = ISNULL(MAX([AssignmentId]), 1) FROM [EmployeeShiftAssignments];
IF IDENT_CURRENT('EmployeeShiftAssignments') < @reseed DBCC CHECKIDENT ('[EmployeeShiftAssignments]', RESEED, @reseed);

SELECT @reseed = ISNULL(MAX([SalaryPaymentId]), 1) FROM [SalaryPayments];
IF IDENT_CURRENT('SalaryPayments') < @reseed DBCC CHECKIDENT ('[SalaryPayments]', RESEED, @reseed);
");
            }

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkShifts_WorkShiftId_Positive",
                table: "WorkShifts",
                sql: "[WorkShiftId] >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalaryPayments_SalaryPaymentId_Positive",
                table: "SalaryPayments",
                sql: "[SalaryPaymentId] >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmployeeShiftAssignments_AssignmentId_Positive",
                table: "EmployeeShiftAssignments",
                sql: "[AssignmentId] >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Employees_EmployeeId_Positive",
                table: "Employees",
                sql: "[EmployeeId] >= 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkShifts_WorkShiftId_Positive",
                table: "WorkShifts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalaryPayments_SalaryPaymentId_Positive",
                table: "SalaryPayments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmployeeShiftAssignments_AssignmentId_Positive",
                table: "EmployeeShiftAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Employees_EmployeeId_Positive",
                table: "Employees");
        }
    }
}
