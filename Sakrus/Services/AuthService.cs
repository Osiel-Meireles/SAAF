using System.Security.Claims;
using System.Security.Cryptography;
using BCrypt.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Core.Enums;
using Sakrus.Infrastructure.Data;

namespace Sakrus.Services;

public class AuthService : IAuthService
{
    private const string MensagemSemPermissao = "Apenas administradores podem gerenciar usuários.";
    private const string MensagemAutoRemocao = "Você não pode remover o próprio acesso de administrador.";
    private const string MensagemUltimoAdmin = "É necessário manter pelo menos um administrador ativo.";
    private const string MensagemSenhaFraca = "A senha deve ter no mínimo 10 caracteres, com 1 letra maiúscula, 1 número e 1 caractere especial.";

    private readonly IDbContextFactory<ApplicationDbContext> _dbFactory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<AuthService> _logger;
    private readonly IAuditService _auditService;
    private readonly Sakrus.Core.ICurrentUserService _currentUserService;

    public AuthService(
        IDbContextFactory<ApplicationDbContext> dbFactory,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AuthService> logger,
        IAuditService auditService,
        Sakrus.Core.ICurrentUserService currentUserService)
    {
        _dbFactory = dbFactory;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
        _auditService = auditService;
        _currentUserService = currentUserService;
    }

    public async Task<bool> LoginAsync(string email, string senha, bool lembrarMe)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is null) return false;

        using var _context = await _dbFactory.CreateDbContextAsync();

        // Busca o usuário ativo pelo e-mail (case-insensitive)
        var usuario = await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower() && u.Ativo);

        if (usuario is null)
        {
            _logger.LogWarning("Tentativa de login com e-mail não encontrado: {Email}", MascararEmail(email));
            return false;
        }

        // SEC-04: Verifica se o usuário está bloqueado por excesso de tentativas
        if (usuario.BloqueadoAte.HasValue && usuario.BloqueadoAte.Value > DateTime.UtcNow)
        {
            _logger.LogWarning("Conta temporariamente bloqueada (brute-force): {Email}", MascararEmail(email));
            return false;
        }

        // Verifica a senha contra o hash armazenado
        if (!BCrypt.Net.BCrypt.Verify(senha, usuario.SenhaHash))
        {
            _logger.LogWarning("Senha incorreta para o usuário: {Email}", MascararEmail(email));
            
            // Incrementa falhas e bloqueia se necessário
            usuario.TentativasLoginFalhas++;
            if (usuario.TentativasLoginFalhas >= 5)
            {
                usuario.BloqueadoAte = DateTime.UtcNow.AddMinutes(15);
                _logger.LogWarning("Conta bloqueada por 15 minutos (brute-force): {Email}", MascararEmail(email));
                // MED-01: Registrar lockout no AuditLog
                await _auditService.LogAcaoAsync(usuario.Id, MascararEmail(email), "LOCKOUT", "Usuario", usuario.Id.ToString());
            }
            
            // MED-01: Registrar tentativa de login falha no AuditLog
            await _auditService.LogAcaoAsync(usuario.Id, MascararEmail(email), "LOGIN_FALHOU", "Usuario", usuario.Id.ToString());
            await _context.SaveChangesAsync();
            return false;
        }

        // Reseta tentativas após login com sucesso
        usuario.TentativasLoginFalhas = 0;
        usuario.BloqueadoAte = null;
        await _context.SaveChangesAsync();

        // Cria as claims da sessão usando o helper centralizado
        var role = NivelAcessoHelper.ParaRole(usuario.NivelAcesso);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new(ClaimTypes.Name, usuario.Nome),
            new(ClaimTypes.Email, usuario.Email),
            new("NivelAcesso", usuario.NivelAcesso.ToString()),
            new(ClaimTypes.Role, role)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        var authProperties = new AuthenticationProperties
        {
            IsPersistent = lembrarMe,
            ExpiresUtc = lembrarMe
                ? DateTimeOffset.UtcNow.AddDays(7)
                : DateTimeOffset.UtcNow.AddHours(8),
            AllowRefresh = true
        };

        await httpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            authProperties);

        // MED-01: Registrar login bem-sucedido no AuditLog
        await _auditService.LogAcaoAsync(usuario.Id, usuario.Nome, "LOGIN", "Usuario", usuario.Id.ToString());

        _logger.LogInformation("Login realizado com sucesso: {Email} (Role: {Role})",
            usuario.Email, role);

        return true;
    }

    public async Task LogoutAsync()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is null) return;

        var email = httpContext.User.FindFirst(ClaimTypes.Email)?.Value;
        var idStr = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        
        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        // MED-01: Registrar logout no AuditLog
        if (int.TryParse(idStr, out var userId) && email is not null)
        {
            await _auditService.LogAcaoAsync(userId, email, "LOGOUT", "Usuario", userId.ToString());
        }

        _logger.LogInformation("Logout realizado: {Email}", email);
    }

    public async Task<(bool Sucesso, string Erro)> RegistrarUsuarioAsync(Usuario usuario, string senhaPlana)
    {
        using var _context = await _dbFactory.CreateDbContextAsync();
        await GarantirAdminAsync(_context);

        if (await _context.Usuarios.AnyAsync(u => u.Email.ToLower() == usuario.Email.ToLower()))
            return (false, "Já existe um usuário cadastrado com este e-mail.");

        if (!ValidarComplexidadeSenha(senhaPlana))
            return (false, MensagemSenhaFraca);

        usuario.SenhaHash = BCrypt.Net.BCrypt.HashPassword(senhaPlana);
        usuario.Ativo = true;

        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Novo usuário registrado: {Email}", usuario.Email);
        return (true, string.Empty);
    }

    public async Task<(bool Sucesso, string Erro)> AlterarSenhaAsync(int usuarioId, string senhaAtual, string novaSenha)
    {
        using var _context = await _dbFactory.CreateDbContextAsync();
        var usuario = await _context.Usuarios.FindAsync(usuarioId);
        if (usuario is null)
            return (false, "Usuário não encontrado.");

        if (!BCrypt.Net.BCrypt.Verify(senhaAtual, usuario.SenhaHash))
            return (false, "Senha atual incorreta.");

        if (!ValidarComplexidadeSenha(novaSenha))
            return (false, MensagemSenhaFraca);

        usuario.SenhaHash = BCrypt.Net.BCrypt.HashPassword(novaSenha);
        usuario.DeveTrocarSenha = false;
        await _context.SaveChangesAsync();

        _logger.LogInformation("Senha alterada para o usuário ID: {Id}", usuarioId);
        return (true, string.Empty);
    }

    public async Task<Usuario?> GetUsuarioAtualAsync()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is null || httpContext.User.Identity?.IsAuthenticated != true)
            return null;

        var idClaim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(idClaim, out var id)) return null;

        using var _context = await _dbFactory.CreateDbContextAsync();
        return await _context.Usuarios.FindAsync(id);
    }

    public async Task<bool> ValidarSenhaUsuarioAtualAsync(string senha)
    {
        var usuario = await GetUsuarioAtualAsync();
        if (usuario is null) return false;

        return BCrypt.Net.BCrypt.Verify(senha, usuario.SenhaHash);
    }

    public async Task<(bool Sucesso, string Erro)> AtualizarUsuarioAsync(int usuarioId, string nome, string email, int nivelAcesso, bool ativo)
    {
        using var _context = await _dbFactory.CreateDbContextAsync();
        await GarantirAdminAsync(_context);

        var usuario = await _context.Usuarios.FindAsync(usuarioId);
        if (usuario is null)
            return (false, "Usuário não encontrado.");

        if (usuarioId == _currentUserService.UserId && (nivelAcesso < 8 || !ativo))
            throw new InvalidOperationException(MensagemAutoRemocao);

        if (usuario.NivelAcesso >= 8 && usuario.Ativo && (nivelAcesso < 8 || !ativo))
            await GarantirOutroAdminAtivoAsync(_context, usuarioId);

        // Verifica se o email já está em uso por outro usuário
        var emailEmUso = await _context.Usuarios.AnyAsync(u => u.Email.ToLower() == email.ToLower() && u.Id != usuarioId);
        if (emailEmUso)
            return (false, "Já existe outro usuário com este e-mail.");

        usuario.Nome = nome;
        usuario.Email = email;
        usuario.NivelAcesso = nivelAcesso;
        usuario.Ativo = ativo;

        await _context.SaveChangesAsync();
        _logger.LogInformation("Usuário atualizado: ID {Id}, Email {Email}", usuarioId, MascararEmail(email));
        return (true, string.Empty);
    }

    public async Task<(bool Sucesso, string Erro, string SenhaGerada)> RedefinirSenhaAsync(int usuarioId)
    {
        using var _context = await _dbFactory.CreateDbContextAsync();
        await GarantirAdminAsync(_context);

        var usuario = await _context.Usuarios.FindAsync(usuarioId);
        if (usuario is null)
            return (false, "Usuário não encontrado.", string.Empty);

        // SEC-02: Gerar senha aleatória criptograficamente segura
        var novaSenha = GerarSenhaSegura(10);
        usuario.SenhaHash = BCrypt.Net.BCrypt.HashPassword(novaSenha);
        // A senha provisória deve ser trocada pelo próprio usuário no próximo acesso.
        usuario.DeveTrocarSenha = true;
        await _context.SaveChangesAsync();

        _logger.LogInformation("Senha redefinida pelo admin para usuário ID: {Id}", usuarioId);
        return (true, string.Empty, novaSenha);
    }

    public async Task<(bool Sucesso, string Erro)> ExcluirUsuarioAsync(int usuarioId)
    {
        using var _context = await _dbFactory.CreateDbContextAsync();
        await GarantirAdminAsync(_context);

        var usuario = await _context.Usuarios.FindAsync(usuarioId);
        if (usuario is null)
            return (false, "Usuário não encontrado.");

        if (usuarioId == _currentUserService.UserId)
            throw new InvalidOperationException(MensagemAutoRemocao);

        if (usuario.NivelAcesso >= 8 && usuario.Ativo)
            await GarantirOutroAdminAtivoAsync(_context, usuarioId);

        _context.Usuarios.Remove(usuario);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Usuário excluído: ID {Id}", usuarioId);
        return (true, string.Empty);
    }

    private async Task GarantirAdminAsync(ApplicationDbContext context)
    {
        var nivel = _currentUserService.NivelAcesso;
        if (nivel.HasValue)
        {
            if (nivel.Value < 8)
                throw new InvalidOperationException(MensagemSemPermissao);
            return;
        }

        if (await context.Usuarios.AnyAsync())
            throw new InvalidOperationException(MensagemSemPermissao);
    }

    private static async Task GarantirOutroAdminAtivoAsync(ApplicationDbContext context, int usuarioId)
    {
        var existeOutroAdmin = await context.Usuarios
            .AnyAsync(u => u.Id != usuarioId && u.NivelAcesso >= 8 && u.Ativo);

        if (!existeOutroAdmin)
            throw new InvalidOperationException(MensagemUltimoAdmin);
    }

    /// <summary>
    /// SEC-02: Gera uma senha aleatória usando RandomNumberGenerator (criptograficamente seguro).
    /// </summary>
    private static string GerarSenhaSegura(int tamanho)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789!@#$%";
        var result = new char[tamanho];
        var bytes = RandomNumberGenerator.GetBytes(tamanho);
        for (int i = 0; i < tamanho; i++)
        {
            result[i] = chars[bytes[i] % chars.Length];
        }
        return new string(result);
    }

    /// <summary>
    /// SEC-05: Mascara parcialmente o email para logs (LGPD-friendly).
    /// </summary>
    private static string MascararEmail(string email)
    {
        var idx = email.IndexOf('@');
        if (idx <= 1) return "***@***";
        return $"{email[0]}***@{email[(idx + 1)..]}";
    }

    /// <summary>
    /// MED-02: Valida complexidade da senha — 1 maiúscula + 1 minúscula + 1 número + 1 especial + mín 10 chars.
    /// </summary>
    private static bool ValidarComplexidadeSenha(string senha)
    {
        if (string.IsNullOrWhiteSpace(senha)) return false;
        if (senha.Length < 10) return false;
        bool temMaiuscula = senha.Any(char.IsUpper);
        bool temMinuscula = senha.Any(char.IsLower);
        bool temDigito = senha.Any(char.IsDigit);
        bool temEspecial = senha.Any(c => "!@#$%^&*()_+-=[]{}|;':\",./<>?".Contains(c));
        return temMaiuscula && temMinuscula && temDigito && temEspecial;
    }
}
