using CommerceCore.API.Services;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Features.BusinessExplorer;
using CommerceCore.Application.Interfaces;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommerceCore.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    JwtTokenService jwtTokenService,
    IMediator mediator,
    ITenantContext tenantContext,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("dev-token")]
    public ActionResult<DevTokenResponseDto> IssueDevToken([FromBody] DevTokenRequestDto request)
    {
        if (!hostEnvironment.IsDevelopment())
        {
            return NotFound();
        }

        var response = jwtTokenService.GenerateDevToken(request.Role, request.TenantId);
        return Ok(response);
    }

    [AllowAnonymous]
    [HttpGet("demo-users")]
    public async Task<ActionResult<IReadOnlyList<DemoUserDto>>> GetDemoUsers(CancellationToken ct)
    {
        if (!hostEnvironment.IsDevelopment())
        {
            return NotFound();
        }

        var users = await mediator.Send(new GetDemoUsersQuery(), ct);
        return Ok(users);
    }

    [Authorize]
    [HttpGet("me")]
    public ActionResult<object> GetCurrentSession()
    {
        return Ok(new
        {
            tenantContext.TenantId,
            tenantContext.UserId,
            tenantContext.UserRole
        });
    }
}

[ApiController]
[Route("api/tenants")]
public sealed class TenantsController(
    IMediator mediator,
    IHostEnvironment hostEnvironment) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TenantDto>>> GetTenants(CancellationToken ct)
    {
        if (!hostEnvironment.IsDevelopment() && !(User.Identity?.IsAuthenticated ?? false))
        {
            return Unauthorized();
        }

        var tenants = await mediator.Send(new GetTenantsQuery(), ct);
        return Ok(tenants);
    }
}
