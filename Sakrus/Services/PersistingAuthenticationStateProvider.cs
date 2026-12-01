using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Enums;
using Sakrus.Infrastructure.Data;
using System.Security.Claims;

namespace Sakrus.Services;

/// <summary>
/// AuthenticationStateProvider para Blazor Server que lê o estado de autenticação
/// da requisição HTTP atual (cookies de autenticação).
/// 
/// Isso permite que o AuthorizeView funcione corretamente com cookie authentication
/// em Blazor Server InteractiveServer.
/// </summary>
public class PersistingAuthenticationStateProvider : AuthenticationStateProvider, IDisposable
{
    private static readonly TimeSpan IntervaloRevalidacao = TimeSpan.FromMinutes(5);

    private readonly IHttpContextAccessor _httpContextAccessor;
    // IServiceProvider em vez de IDbContextFactory: injetar a factory no construtor cria um ciclo
    // (DbContext → AuditInterceptor → CurrentUserService → este provider → DbContext) que trava a inicialização.
    private readonly IServiceProvider _services;
    private readonly ILogger<PersistingAuthenticationStateProvider> _logger;
    private readonly System.Threading.Timer _timer;
    private ClaimsPrincipal? _principalAtual;

    public PersistingAuthenticationStateProvider(
        IHttpContextAccessor httpContextAccessor,
        IServiceProvider services,
        ILogger<PersistingAuthenticationStateProvider> logger)
    {
        _httpContextAccessor = httpContextAccessor;
        _services = services;
        _logger = logger;
        _timer = new System.Threading.Timer(_ => _ = RevalidarAsync(), null, IntervaloRevalidacao, IntervaloRevalidacao);
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var principal = _principalAtual ?? _httpContextAccessor.HttpContext?.User;

        if (principal is null)
        {
            principal = new ClaimsPrincipal(new ClaimsIdentity());
        }

        return Task.FromResult(new AuthenticationState(principal));
    }

    private async Task RevalidarAsync()
    {
        try
        {
            var principal = _principalAtual ?? _httpContextAccessor.HttpContext?.User;
            if (principal?.Identity?.IsAuthenticated != true) return;

            var idClaim = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(idClaim, out var usuarioId)) return;

            var dbFactory = _services.GetRequiredService<IDbContextFactory<ApplicationDbContext>>();
            await using var db = await dbFactory.CreateDbContextAsync();
            var usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == usuarioId);

            if (usuario is null || !usuario.Ativo)
            {
                _principalAtual = new ClaimsPrincipal(new ClaimsIdentity());
                NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
                return;
            }

            var roleBanco = NivelAcessoHelper.ParaRole(usuario.NivelAcesso);
            var nivelClaim = principal.FindFirst("NivelAcesso")?.Value;
            var roleClaim = principal.FindFirst(ClaimTypes.Role)?.Value;

            if (nivelClaim == usuario.NivelAcesso.ToString() && roleClaim == roleBanco) return;

            var claims = principal.Claims
                .Where(c => c.Type != ClaimTypes.Role && c.Type != "NivelAcesso")
                .ToList();
            claims.Add(new Claim("NivelAcesso", usuario.NivelAcesso.ToString()));
            claims.Add(new Claim(ClaimTypes.Role, roleBanco));

            _principalAtual = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Falha ao revalidar o estado de autenticação do circuito");
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
    }
}
