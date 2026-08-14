using IAConector.Application.Dtos.Commons;
using IAConector.Domain.Models;
using IAConector.Domain.Models.Paginations;

namespace IAConector.Application.Modules.Users;

public interface IUserManager {
    Task<User> CreateAsync(User valModel);
    Task<User> ModifyAsync(User valModel);
    Task<bool> DeleteAsync(int id);
    Task<Pagination<List<User>>> ListAsync(PaginationBaseQuery valPagination);
    Task<User> GetByIdAsync(int id);
    Task<UserTransactionDemoResult> CreateBatchWithAuditLogAsync(CancellationToken cancellationToken = default);
    Task DemonstrateTransactionRollbackAsync(CancellationToken cancellationToken = default);
}