using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components.Authorization;
using Sakrus.Core;

namespace Sakrus.Services;

public class CurrentUserService : ICurrentUserService
{
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly ILogger<CurrentUserService> _logger;
    private AuthenticationState? _estadoCache;

    public CurrentUserService(AuthenticationStateProvider authStateProvider, ILogger<CurrentUserService> logger)
    {
        _authStateProvider = authStateProvider;
        _logger = logger;
    }

    private ClaimsPrincipal? ObterUsuario()
    {
        try
        {
            var tarefa = _authStateProvider.GetAuthenticationStateAsync();
            if (tarefa.IsCompletedSuccessfully)
            {
                _estadoCache = tarefa.Result;
                return _estadoCache.User;
            }

            return _estadoCache?.User;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao resolver o usuário atual");
            return null;
        }
    }

    public int? UserId
    {
        get
        {
            var user = ObterUsuario();
            if (user?.Identity?.IsAuthenticated == true)
            {
                var idClaim = user.FindFirst(ClaimTypes.NameIdentifier);
                if (idClaim != null && int.TryParse(idClaim.Value, out var uid))
                {
                    return uid;
                }
            }
            return null;
        }
    }

    public string UserName
    {
        get
        {
            var user = ObterUsuario();
            if (user?.Identity?.IsAuthenticated == true)
            {
                return user.Identity.Name ?? "Sistema";
            }
            return "Sistema";
        }
    }

    public int? NivelAcesso
    {
        get
        {
            var user = ObterUsuario();
            if (user?.Identity?.IsAuthenticated == true)
            {
                var nivelClaim = user.FindFirst("NivelAcesso");
                if (nivelClaim != null && int.TryParse(nivelClaim.Value, out var nivel))
                {
                    return nivel;
                }
            }
            return null;
        }
    }
}
