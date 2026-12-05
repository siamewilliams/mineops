using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using MineOps.Application.Common;

namespace MineOps.Infrastructure.Identity;

public sealed class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _accessor;

    public CurrentUserService(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public string? UserId => _accessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    public string? UserName =>
        _accessor.HttpContext?.User.Identity?.Name ??
        _accessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;

    public string? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
