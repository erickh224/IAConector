using IAConector.Application.Dtos.Commons;
using IAConector.Application.Modules.Users.Dtos;

namespace IAConector.Application.Modules.Users;

public interface IUserAppService {
    Task<UserDto> CreateAsync(CreateUserDto valModel);
    Task<UserDto> ModifyAsync(UpdateUserDto valModel);
    Task<bool> DeleteAsync(int id);
    Task<UserDto> GetByIdAsync(int id);
    Task<PaginationDto<List<UserDto>>> ListAsync(PaginationBaseQuery valPagination);
    Task<UserTransactionDemoResultDto> CreateBatchWithAuditLogAsync(CancellationToken cancellationToken = default);
    Task DemonstrateTransactionRollbackAsync(CancellationToken cancellationToken = default);
}