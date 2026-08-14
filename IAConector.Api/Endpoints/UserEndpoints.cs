using IAConector.Application.Dtos.Commons;
using IAConector.Application.Exceptions;
using IAConector.Application.Modules.Users;
using IAConector.Application.Modules.Users.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace IAConector.Api.Endpoints;

public static class UserEndpoints {
    public static void MapUserEndpoints(this IEndpointRouteBuilder endpoints) {
        var _groupName = "Users";

        endpoints.MapGet("api/v1/users/get_all/", async (IUserAppService userAppService, [FromQuery] string? filter = null, [FromQuery] int pageIndex = 1, [FromQuery] int rowsPerPage = 100) => {
            return Results.Ok(await userAppService.ListAsync(new PaginationBaseQuery { Filter = filter, PageIndex = pageIndex, PageSize = rowsPerPage }));

        }).WithTags(_groupName).WithMetadata(new EndpointNameMetadata($"{_groupName}_GetAll"));

        endpoints.MapGet("api/v1/users/get_by_id/{id}", async (IUserAppService userAppService, [FromRoute] int id) => {
            return await userAppService.GetByIdAsync(id);
        }).WithTags(_groupName).WithMetadata(new EndpointNameMetadata($"{_groupName}_GetById"));

        endpoints.MapPost("api/v1/users/create", async (IUserAppService userAppService, [FromBody] CreateUserDto model) => {
            if(model == null) throw new CustomFriendlyException("No existen parámetros para la ejecución de este endpoint, verifique e intente nuevamente");
            var vModel = await userAppService.CreateAsync(model);
            return Results.Created($"/users/get_by_id/{vModel.Id}", vModel);

        }).WithTags(_groupName).WithMetadata(new EndpointNameMetadata($"{_groupName}_Create"));

        endpoints.MapPut("api/v1/users/update", async (IUserAppService userAppService, [FromBody] UpdateUserDto model) => {
            if(model == null) throw new CustomFriendlyException("No existen parámetros para la ejecución de este endpoint, verifique e intente nuevamente");
            var vModel = await userAppService.ModifyAsync(model);
            return Results.Ok(vModel);

        }).WithTags(_groupName).WithMetadata(new EndpointNameMetadata($"{_groupName}_Update"));

        endpoints.MapDelete("api/v1/users/delete/{id}", async (IUserAppService userAppService, [FromRoute] int id) => {
            return Results.Ok(await userAppService.DeleteAsync(id));

        }).WithTags(_groupName).WithMetadata(new EndpointNameMetadata($"{_groupName}_Delete"));

        endpoints.MapPost("api/v1/users/transaction_demo/success", async (IUserAppService userAppService, CancellationToken cancellationToken) => {
            return Results.Ok(await userAppService.CreateBatchWithAuditLogAsync(cancellationToken));

        }).WithTags(_groupName).WithMetadata(new EndpointNameMetadata($"{_groupName}_TransactionSuccess"));

        endpoints.MapPost("api/v1/users/transaction_demo/failure", async (IUserAppService userAppService, CancellationToken cancellationToken) => {
            await userAppService.DemonstrateTransactionRollbackAsync(cancellationToken);

        }).WithTags(_groupName).WithMetadata(new EndpointNameMetadata($"{_groupName}_TransactionFailure"));

    }
}