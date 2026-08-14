using AutoMapper;
using FluentValidation;
using IAConector.Application.Dtos.Commons;
using IAConector.Application.Exceptions;
using IAConector.Application.Modules.Users.Dtos;
using IAConector.Domain.Models;

namespace IAConector.Application.Modules.Users;

internal class UserAppService : IUserAppService {

    private readonly IUserManager _userManager;
    private readonly IMapper _mapper;
    private readonly IValidator<CreateUserDto> _createValidator;
    private readonly IValidator<UpdateUserDto> _updateValidator;

    public UserAppService(
        IMapper mapper,
        IUserManager userManager,
        IValidator<CreateUserDto> createValidator,
        IValidator<UpdateUserDto> updateValidator) {
        _mapper = mapper;
        _userManager = userManager;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
    }

    public async Task<UserDto> CreateAsync(CreateUserDto valModel) {
        await ValidateAsync(_createValidator, valModel);
        var vModel = _mapper.Map<CreateUserDto, User>(valModel);
        vModel = await _userManager.CreateAsync(vModel);
        return _mapper.Map<User, UserDto>(vModel);
    }

    public async Task<bool> DeleteAsync(int id) {
        return await _userManager.DeleteAsync(id);
    }

    public async Task<UserDto> GetByIdAsync(int id) {
        return _mapper.Map<User, UserDto>(await _userManager.GetByIdAsync(id));
    }

    public async Task<PaginationDto<List<UserDto>>> ListAsync(PaginationBaseQuery valPagination) {
        var vResult = _mapper.Map<PaginationDto<List<UserDto>>>(await _userManager.ListAsync(valPagination));
        return vResult;
    }

    public async Task<UserDto> ModifyAsync(UpdateUserDto valModel) {
        await ValidateAsync(_updateValidator, valModel);
        var vModel = _mapper.Map<UpdateUserDto, User>(valModel);
        vModel = await _userManager.ModifyAsync(vModel);
        return _mapper.Map<User, UserDto>(vModel);
    }

    public async Task<UserTransactionDemoResultDto> CreateBatchWithAuditLogAsync(CancellationToken cancellationToken = default) {
        var result = await _userManager.CreateBatchWithAuditLogAsync(cancellationToken);
        return new UserTransactionDemoResultDto {
            Message = result.Message,
            Users = _mapper.Map<List<UserDto>>(result.Users),
            DataLog = new DataLogSummaryDto {
                Id = result.DataLog.Id,
                Title = result.DataLog.Title,
                Entity = result.DataLog.Entity
            }
        };
    }

    public Task DemonstrateTransactionRollbackAsync(CancellationToken cancellationToken = default) {
        return _userManager.DemonstrateTransactionRollbackAsync(cancellationToken);
    }

    private static async Task ValidateAsync<T>(IValidator<T> validator, T model) {
        var result = await validator.ValidateAsync(model);
        if(!result.IsValid) {
            throw new CustomValidationException(result.Errors);
        }
    }
}