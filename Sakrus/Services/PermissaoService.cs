using Microsoft.AspNetCore.Components.Authorization;
using Sakrus.Core.Enums;

namespace Sakrus.Services;

public sealed class PermissaoService
{
    private readonly AuthenticationStateProvider _authStateProvider;

    public PermissaoService(AuthenticationStateProvider authStateProvider)
    {
        _authStateProvider = authStateProvider;
    }

    public bool PodeEditar { get; private set; }

    public bool EhAdmin { get; private set; }

    public int NivelAcesso { get; private set; }

    public async Task CarregarAsync()
    {
        var authState = await _authStateProvider.GetAuthenticationStateAsync();
        var user = authState.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            PodeEditar = false;
            EhAdmin = false;
            NivelAcesso = 0;
            return;
        }

        var nivelClaim = user.FindFirst("NivelAcesso")?.Value;
        var nivel = int.TryParse(nivelClaim, out var valor) ? valor : 0;
        var role = NivelAcessoHelper.ParaRole(nivel);

        NivelAcesso = nivel;
        PodeEditar = role == NivelAcessoHelper.RoleAdmin || role == NivelAcessoHelper.RoleOperador;
        EhAdmin = role == NivelAcessoHelper.RoleAdmin;
    }
}
