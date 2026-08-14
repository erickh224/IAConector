using System.Linq.Expressions;
using IAConector.Application.Dtos.Commons;
using IAConector.Application.Exceptions;
using IAConector.Domain.Models;
using IAConector.Domain.Models.Paginations;
using IAConector.Domain.Tools;
using Maxxa.Shared.Abstractions.Persistence;
using Maxxa.Shared.Abstractions.Persistence.Specifications;

namespace IAConector.Application.Modules.Users;

internal class UserManager : IUserManager {

    private readonly IUnitOfWork _unitOfWork;
    private string _validationMessage = string.Empty;

    public UserManager(IUnitOfWork unitOfWork) {
        _unitOfWork = unitOfWork;
    }

    public async Task<User> CreateAsync(User valModel) {
        if(await CanCreate(valModel)) {
            valModel.Id = 0;
            var vResult = await _unitOfWork.Repository<User>().AddAsync(valModel);
            await _unitOfWork.SaveChangesAsync();
            return vResult;
        }

        throw new CustomFriendlyException(_validationMessage);
    }

    public async Task<bool> DeleteAsync(int id) {
        var vRecord = await GetByIdAsync(id);
        if(vRecord == null) {
            throw new CustomFriendlyException(ToolMessages.InformationToUser.TheRecordNotExist);
        }

        if(await CanDelete(vRecord)) {
            await _unitOfWork.Repository<User>().DeleteAsync(vRecord);
            await _unitOfWork.SaveChangesAsync();
            return true;
        }

        throw new CustomFriendlyException(_validationMessage);
    }

    public async Task<User> GetByIdAsync(int id) {
        return await _unitOfWork.Repository<User>().GetByIdAsync(id)
            ?? throw new CustomFriendlyException(ToolMessages.InformationToUser.TheRecordNotExist);
    }

    public async Task<Pagination<List<User>>> ListAsync(PaginationBaseQuery valPagination) {
        return await ListWithEfAsync(valPagination);
    }

    public async Task<User> ModifyAsync(User valModel) {
        if(await CanUpdate(valModel)) {
            var vRecord = await GetByIdAsync(valModel.Id);
            if(vRecord == null) {
                throw new CustomFriendlyException(ToolMessages.InformationToUser.TheRecordNotExist);
            }

            vRecord.Name = valModel.Name;
            vRecord.Email = valModel.Email;

            await _unitOfWork.Repository<User>().UpdateAsync(vRecord);
            await _unitOfWork.SaveChangesAsync();
            return vRecord;
        }

        throw new CustomFriendlyException(_validationMessage);
    }

    public Task<UserTransactionDemoResult> CreateBatchWithAuditLogAsync(CancellationToken cancellationToken = default) {
        return _unitOfWork.ExecuteInTransactionWithStrategyAsync(async () => {
            var users = new List<User>();
            for(var i = 1; i <= 3; i++) {
                var user = new User {
                    Name = $"Usuario Prueba {i}",
                    Email = $"usuario_tx_{Guid.NewGuid():N}@test.com"
                };
                await _unitOfWork.Repository<User>().AddAsync(user, cancellationToken);
                users.Add(user);
            }

            var dataLog = new DataLog {
                Id = Guid.NewGuid(),
                TraceIdentifier = Guid.NewGuid().ToString("N"),
                Title = "Prueba transaccional",
                Message = "Registro de auditoría en la misma transacción",
                Entity = nameof(User),
                DateOccurrence = DateTime.UtcNow
            };
            await _unitOfWork.Repository<DataLog>().AddAsync(dataLog, cancellationToken);

            return new UserTransactionDemoResult {
                Message = "Cuatro registros insertados exitosamente en una transacción (3 Users, 1 DataLog)",
                Users = users,
                DataLog = dataLog
            };
        }, cancellationToken);
    }

    public async Task DemonstrateTransactionRollbackAsync(CancellationToken cancellationToken = default) {
        try {
            await _unitOfWork.ExecuteInTransactionWithStrategyAsync(async () => {
                var user1 = new User {
                    Name = "Usuario Prueba Fallido 1",
                    Email = $"usuario_fallido_{Guid.NewGuid():N}@test.com"
                };
                var user2 = new User {
                    Name = "Usuario Prueba Fallido 2",
                    Email = $"usuario_fallido_{Guid.NewGuid():N}@test.com"
                };
                await _unitOfWork.Repository<User>().AddAsync(user1, cancellationToken);
                await _unitOfWork.Repository<User>().AddAsync(user2, cancellationToken);
                throw new InvalidOperationException("Error intencional para probar rollback transaccional");
            }, cancellationToken);
        } catch(Exception ex) when(ex is not CustomFriendlyException) {
            throw new CustomFriendlyException($"Error intencional en transacción para probar rollback: {ex.Message}");
        }
    }


    private async Task<Pagination<List<User>>> ListWithEfAsync(PaginationBaseQuery valPagination) {
        Expression<Func<User, bool>>? where = null;
        if(!string.IsNullOrWhiteSpace(valPagination.Filter)) {
            var filter = valPagination.Filter.Trim();
            where = u => u.Name.Contains(filter) || u.Email.Contains(filter);
        }

        var spec = new GenericSpecificationPagined<User>(
            valPagination.PageIndex,
            valPagination.PageSize,
            where,
            ignoreQueryFilters: false,
            valIsPagingEnable: true
        ).AddOrderBy(u => u.Id);

        var (data, count) = await _unitOfWork.Repository<User>().ListAndCountAsync(spec);
        return BuildPagination(valPagination, count, data.ToList());
    }

    private static Pagination<List<User>> BuildPagination(PaginationBaseQuery valPagination, int totalRecords, List<User> data) {
        var totalPages = Convert.ToInt32(Math.Ceiling(Convert.ToDecimal(totalRecords) / Convert.ToDecimal(valPagination.PageSize)));

        return new Pagination<List<User>>() {
            Data = data,
            Count = totalRecords,
            PageCount = totalPages,
            PageIndex = valPagination.PageIndex,
            PageSize = valPagination.PageSize
        };
    }

    private async Task<bool> CanCreate(User valModel) {
        _validationMessage = string.Empty;

        var spec = new GenericSpecification<User>(u => u.Email == valModel.Email.Trim());
        var count = await _unitOfWork.Repository<User>().CountAsync(spec);
        if(count > 0) {
            _validationMessage = ToolMessages.InformationToUser.TheRecordAlreadyExist;
            return false;
        }
        return true;
    }

    private async Task<bool> CanUpdate(User valModel) {
        _validationMessage = string.Empty;
        var existingRecord = await GetByIdAsync(valModel.Id);
        if(existingRecord == null) {
            _validationMessage = ToolMessages.InformationToUser.TheRecordNotExist;
            return false;
        }
        return true;
    }

    private Task<bool> CanDelete(User valModel) {
        _validationMessage = string.Empty;
        return Task.FromResult(true);
    }
}
