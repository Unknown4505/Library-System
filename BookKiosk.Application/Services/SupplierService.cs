using BookKiosk.Application.Validation;
using BookKiosk.Application.DTOs.Inventory;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace BookKiosk.Application.Services;

public interface ISupplierService
{
    Task<IEnumerable<SupplierDto>> GetSuppliersAsync();
    Task<SupplierDto> GetSupplierByIdAsync(int id);
    Task<SupplierDto> CreateSupplierAsync(CreateSupplierDto dto);
    Task<SupplierDto> UpdateSupplierAsync(int id, UpdateSupplierDto dto, bool preserveStatus = false);
    Task<bool> DeleteSupplierAsync(int id);
    Task<PaginatedResultDto<SupplierDto>> GetManagementAsync(SupplierManagementFilterDto filter);
    Task<bool> SetStatusAsync(int id, bool isActive);
}

public class SupplierService : ISupplierService
{
    private readonly ISupplierRepository _supplierRepository;
    private readonly IUnitOfWork _unitOfWork;

    public SupplierService(ISupplierRepository supplierRepository, IUnitOfWork unitOfWork)
    {
        _supplierRepository = supplierRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<IEnumerable<SupplierDto>> GetSuppliersAsync()
    {
        var suppliers = await _supplierRepository.GetAllAsync();
        return suppliers.Select(s => new SupplierDto
        {
            SupplierId = s.SupplierId,
            Name = s.Name,
            ContactName = s.ContactName,
            PhoneNumber = s.PhoneNumber,
            Email = s.Email,
            Address = s.Address,
            IsActive = s.IsActive
        }).ToList();
    }

    public async Task<SupplierDto> GetSupplierByIdAsync(int id)
    {
        var s = await _supplierRepository.GetByIdAsync(id);
        if (s == null)
            throw new KeyNotFoundException("Không tìm thấy thông tin nhà cung cấp.");

        return new SupplierDto
        {
            SupplierId = s.SupplierId,
            Name = s.Name,
            ContactName = s.ContactName,
            PhoneNumber = s.PhoneNumber,
            Email = s.Email,
            Address = s.Address,
            IsActive = s.IsActive
        };
    }

    public async Task<SupplierDto> CreateSupplierAsync(CreateSupplierDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
            throw new ArgumentException("Tên nhà cung cấp không được để trống.");

        var phone = SupplierContactPolicy.NormalizePhone(dto.PhoneNumber);
        var email = SupplierContactPolicy.NormalizeEmail(dto.Email);

        var supplier = new Supplier
        {
            Name = dto.Name.Trim(),
            ContactName = NormalizeContactName(dto.ContactName),
            PhoneNumber = phone.Trim(),
            Email = email,
            Address = dto.Address?.Trim(),
            IsActive = dto.IsActive
        };

        await _supplierRepository.AddAsync(supplier);
        await _unitOfWork.SaveChangesAsync();

        return new SupplierDto
        {
            SupplierId = supplier.SupplierId,
            Name = supplier.Name,
            ContactName = supplier.ContactName,
            PhoneNumber = supplier.PhoneNumber,
            Email = supplier.Email,
            Address = supplier.Address,
            IsActive = supplier.IsActive
        };
    }

    public async Task<SupplierDto> UpdateSupplierAsync(int id, UpdateSupplierDto dto, bool preserveStatus = false)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
            throw new ArgumentException("Tên nhà cung cấp không được để trống.");

        var phone = SupplierContactPolicy.NormalizePhone(dto.PhoneNumber);
        var email = SupplierContactPolicy.NormalizeEmail(dto.Email);
        await _unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var supplier = await _supplierRepository.GetByIdAsync(id)
                ?? throw new KeyNotFoundException("Không tìm thấy thông tin nhà cung cấp.");

            supplier.Name = dto.Name.Trim();
            supplier.ContactName = NormalizeContactName(dto.ContactName);
            supplier.PhoneNumber = phone.Trim();
            supplier.Email = email;
            supplier.Address = dto.Address?.Trim();
            if (!preserveStatus)
                supplier.IsActive = dto.IsActive;

            await _supplierRepository.UpdateAsync(supplier);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();
            return Map(supplier);
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    public async Task<bool> DeleteSupplierAsync(int id)
    {
        return await SetStatusAsync(id, false);
    }

    public async Task<PaginatedResultDto<SupplierDto>> GetManagementAsync(SupplierManagementFilterDto filter)
    {
        var (page, pageSize) = filter.NormalizePagination();
        var (items, totalCount) = await _supplierRepository.GetPagedAsync(page, pageSize, filter.Keyword, filter.IsActive);
        return new PaginatedResultDto<SupplierDto>
        {
            Items = items.Select(Map).ToList(), TotalCount = totalCount, Page = page, PageSize = pageSize
        };
    }

    public async Task<bool> SetStatusAsync(int id, bool isActive)
    {
        await _unitOfWork.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
            var supplier = await _supplierRepository.GetByIdAsync(id)
                ?? throw new KeyNotFoundException("Không tìm thấy thông tin nhà cung cấp.");
            if (supplier.IsActive != isActive)
            {
                supplier.IsActive = isActive;
                await _supplierRepository.UpdateAsync(supplier);
                await _unitOfWork.SaveChangesAsync();
            }
            await _unitOfWork.CommitAsync();
            return true;
        }
        catch
        {
            await _unitOfWork.RollbackAsync();
            throw;
        }
    }

    private static SupplierDto Map(Supplier s) => new()
    {
        SupplierId = s.SupplierId, Name = s.Name, ContactName = s.ContactName,
        PhoneNumber = s.PhoneNumber, Email = s.Email, Address = s.Address, IsActive = s.IsActive
    };

    private static string? NormalizeContactName(string? contactName)
    {
        if (string.IsNullOrWhiteSpace(contactName))
            return null;

        var normalized = contactName.Trim();
        if (normalized.Length > 100)
            throw new ArgumentException("Tên người liên hệ tối đa 100 ký tự.");

        return normalized;
    }
}
