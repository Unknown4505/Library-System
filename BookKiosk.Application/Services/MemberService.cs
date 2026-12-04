using AutoMapper;
using BookKiosk.Application.DTOs.Common;
using BookKiosk.Application.DTOs.Members;
using BookKiosk.Application.Interfaces.Repositories;
using BookKiosk.Domain.Entities;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace BookKiosk.Application.Services;

public interface IMemberService
{
    Task<ApiResponseDto<MemberDto>> GetMemberByPhoneAsync(string phoneNumber);
    Task<ApiResponseDto<PaginatedResultDto<PointTransaction>>> GetPointHistoryAsync(int id, int page, int pageSize);
    Task<ApiResponseDto<MemberDto>> CreateMemberAsync(CreateMemberDto request);
    Task<ApiResponseDto<MemberDto>> UpdateMemberAsync(int id, UpdateMemberDto request);
}

public class MemberService : IMemberService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMemberRepository _memberRepository;
    private readonly IMapper _mapper;

    public MemberService(IUnitOfWork unitOfWork, IMemberRepository memberRepository, IMapper mapper)
    {
        _unitOfWork = unitOfWork;
        _memberRepository = memberRepository;
        _mapper = mapper;
    }

    public async Task<ApiResponseDto<MemberDto>> GetMemberByPhoneAsync(string phoneNumber)
    {
        var member = await _memberRepository.GetByPhoneAsync(phoneNumber);
        if (member == null) return ApiResponseDto<MemberDto>.Error("NOT_FOUND", "Không tìm thấy thành viên.");
        return ApiResponseDto<MemberDto>.Ok(_mapper.Map<MemberDto>(member));
    }

    public async Task<ApiResponseDto<PaginatedResultDto<PointTransaction>>> GetPointHistoryAsync(int id, int page, int pageSize)
    {
        (page, pageSize) = PaginationGuard.Normalize(page, pageSize, 10, 10);
        var (items, totalCount) = await _memberRepository.GetPointHistoryPagedAsync(id, page, pageSize);
        return ApiResponseDto<PaginatedResultDto<PointTransaction>>.Ok(new()
        { Items = items.ToList(), TotalCount = totalCount, Page = page, PageSize = pageSize });
    }

    public async Task<ApiResponseDto<MemberDto>> CreateMemberAsync(CreateMemberDto request)
    {
        if (await _memberRepository.CheckPhoneExistsAsync(request.PhoneNumber))
            return ApiResponseDto<MemberDto>.Error("BAD_REQUEST", "Số điện thoại đã tồn tại.");

        var member = _mapper.Map<Member>(request);
        member.Points = 0;
        await _memberRepository.AddAsync(member);
        await _unitOfWork.SaveChangesAsync();
        
        return ApiResponseDto<MemberDto>.Ok(_mapper.Map<MemberDto>(member));
    }

    public async Task<ApiResponseDto<MemberDto>> UpdateMemberAsync(int id, UpdateMemberDto request)
    {
        var member = await _memberRepository.GetByIdAsync(id);
        if (member == null) return ApiResponseDto<MemberDto>.Error("NOT_FOUND", "Không tìm thấy thành viên.");

        _mapper.Map(request, member);
        await _unitOfWork.SaveChangesAsync();
        return ApiResponseDto<MemberDto>.Ok(_mapper.Map<MemberDto>(member));
    }
}
