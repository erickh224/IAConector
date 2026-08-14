// =============================================================================
// OPCIONAL — Controllers MVC (alternativa a Minimal APIs)
//
// Por defecto el template usa Endpoints (UserEndpoints.cs).
// Para usar Controllers:
//   1. Descomente todo el bloque inferior (quitar /* y */).
//   2. Comente app.MapUserEndpoints() en Program.cs para evitar rutas duplicadas.
//   3. MapControllers() ya está activo en Program.cs.
// =============================================================================
/*
using IAConector.Application.Dtos.Commons;
using IAConector.Application.Exceptions;
using IAConector.Application.Modules.Users;
using IAConector.Application.Modules.Users.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace IAConector.Api.Controllers;

[ApiController]
[Route("api/v1/users")]
public class UsersController : ControllerBase {
    private readonly IUserAppService _userAppService;

    public UsersController(IUserAppService userAppService) {
        _userAppService = userAppService;
    }

    [HttpGet("get_all/")]
    public async Task<IActionResult> GetAll([FromQuery] string filter = null, [FromQuery] int pageIndex = 1, [FromQuery] int rowsPerPage = 100) {
        var result = await _userAppService.ListAsync(new PaginationBaseQuery { Filter = filter, PageIndex = pageIndex, PageSize = rowsPerPage });
        return Ok(result);
    }

    [HttpGet("get_by_id/{id}")]
    public async Task<IActionResult> GetById([FromRoute] int id) {
        return Ok(await _userAppService.GetByIdAsync(id));
    }

    [HttpPost("create")]
    public async Task<IActionResult> Create([FromBody] CreateUserDto model) {
        if(model == null) throw new CustomFriendlyException("No existen parámetros para la ejecución de este endpoint, verifique e intente nuevamente");
        var created = await _userAppService.CreateAsync(model);
        return Created($"/users/get_by_id/{created.Id}", created);
    }

    [HttpPut("update")]
    public async Task<IActionResult> Update([FromBody] UpdateUserDto model) {
        if(model == null) throw new CustomFriendlyException("No existen parámetros para la ejecución de este endpoint, verifique e intente nuevamente");
        return Ok(await _userAppService.ModifyAsync(model));
    }

    [HttpDelete("delete/{id}")]
    public async Task<IActionResult> Delete([FromRoute] int id) {
        return Ok(await _userAppService.DeleteAsync(id));
    }

    [HttpPost("transaction_demo/success")]
    public async Task<IActionResult> TransactionDemoSuccess(CancellationToken cancellationToken) {
        return Ok(await _userAppService.CreateBatchWithAuditLogAsync(cancellationToken));
    }

    [HttpPost("transaction_demo/failure")]
    public async Task<IActionResult> TransactionDemoFailure(CancellationToken cancellationToken) {
        await _userAppService.DemonstrateTransactionRollbackAsync(cancellationToken);
        return Ok();
    }
}
*/