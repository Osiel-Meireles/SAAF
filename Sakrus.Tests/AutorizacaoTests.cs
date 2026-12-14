using Sakrus.Core.Enums;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Sakrus.Core;
using Sakrus.Core.Entities;
using Sakrus.Infrastructure.Data;
using Sakrus.Services;
using Sakrus.Tests.Documentos;
using System.Security.Claims;

namespace Sakrus.Tests;

public class AutorizacaoTests
{
    private const string SenhaValida = "Senha@12345";

    private static ApplicationDbContext CriarContexto(string nome)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(nome)
            .Options;

        return new ApplicationDbContext(options);
    }

    private static AuthService CriarServico(string nome, int? nivelAcesso, int? usuarioId)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.NivelAcesso).Returns(nivelAcesso);
        currentUser.SetupGet(c => c.UserId).Returns(usuarioId);
        currentUser.SetupGet(c => c.UserName).Returns("Usuário Teste");

        var audit = new Mock<IAuditService>();
        var httpContextAccessor = new Mock<IHttpContextAccessor>();

        return new AuthService(
            new TestDbContextFactory(nome),
            httpContextAccessor.Object,
            NullLogger<AuthService>.Instance,
            audit.Object,
            currentUser.Object);
    }

    private static async Task<Usuario> CriarUsuarioAsync(string nome, string email, int nivelAcesso, bool ativo = true)
    {
        using var db = CriarContexto(nome);
        var usuario = new Usuario
        {
            Nome = email,
            Email = email,
            SenhaHash = "hash",
            NivelAcesso = nivelAcesso,
            Ativo = ativo
        };

        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync();
        return usuario;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task RegistrarUsuario_SemSerAdmin_LancaInvalidOperationException(int nivel)
    {
        var nome = $"{nameof(RegistrarUsuario_SemSerAdmin_LancaInvalidOperationException)}_{nivel}";
        using var db = CriarContexto(nome);
        await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);

        var service = CriarServico(nome, nivel, 2);
        var novo = new Usuario { Nome = "Novo", Email = "novo@sakrus.com", NivelAcesso = 1 };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RegistrarUsuarioAsync(novo, SenhaValida));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task AtualizarUsuario_SemSerAdmin_LancaInvalidOperationException(int nivel)
    {
        var nome = $"{nameof(AtualizarUsuario_SemSerAdmin_LancaInvalidOperationException)}_{nivel}";
        using var db = CriarContexto(nome);
        var alvo = await CriarUsuarioAsync(nome, "alvo@sakrus.com", 1);

        var service = CriarServico(nome, nivel, 2);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AtualizarUsuarioAsync(alvo.Id, "Alvo", "alvo@sakrus.com", 1, true));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task ExcluirUsuario_SemSerAdmin_LancaInvalidOperationException(int nivel)
    {
        var nome = $"{nameof(ExcluirUsuario_SemSerAdmin_LancaInvalidOperationException)}_{nivel}";
        using var db = CriarContexto(nome);
        var alvo = await CriarUsuarioAsync(nome, "alvo@sakrus.com", 1);

        var service = CriarServico(nome, nivel, 2);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExcluirUsuarioAsync(alvo.Id));
    }

    [Fact]
    public async Task Admin_RegistraAtualizaEExcluiUsuario()
    {
        var nome = nameof(Admin_RegistraAtualizaEExcluiUsuario);
        using var db = CriarContexto(nome);
        await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);

        var service = CriarServico(nome, 8, 1);
        var novo = new Usuario { Nome = "Novo", Email = "novo@sakrus.com", NivelAcesso = 1 };

        var registro = await service.RegistrarUsuarioAsync(novo, SenhaValida);
        Assert.True(registro.Sucesso);

        var atualizacao = await service.AtualizarUsuarioAsync(novo.Id, "Novo Nome", "novo@sakrus.com", 5, true);
        Assert.True(atualizacao.Sucesso);

        var exclusao = await service.ExcluirUsuarioAsync(novo.Id);
        Assert.True(exclusao.Sucesso);
    }

    [Fact]
    public async Task Bootstrap_SemUsuarioAutenticadoETabelaVazia_RegistraAdmin()
    {
        var nome = nameof(Bootstrap_SemUsuarioAutenticadoETabelaVazia_RegistraAdmin);
        using var db = CriarContexto(nome);

        var service = CriarServico(nome, null, null);
        var admin = new Usuario { Nome = "Admin", Email = "admin@sakrus.com", NivelAcesso = 10 };

        var resultado = await service.RegistrarUsuarioAsync(admin, SenhaValida);

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, await db.Usuarios.CountAsync());
    }

    [Fact]
    public async Task Admin_NaoPodeRebaixarProprioNivel()
    {
        var nome = nameof(Admin_NaoPodeRebaixarProprioNivel);
        using var db = CriarContexto(nome);
        var admin = await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);

        var service = CriarServico(nome, 10, admin.Id);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AtualizarUsuarioAsync(admin.Id, "Admin", "admin@sakrus.com", 5, true));

        Assert.Equal("Você não pode remover o próprio acesso de administrador.", excecao.Message);
    }

    [Fact]
    public async Task UltimoAdminAtivo_NaoPodeSerRebaixado()
    {
        var nome = nameof(UltimoAdminAtivo_NaoPodeSerRebaixado);
        using var db = CriarContexto(nome);
        var admin = await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);

        var service = CriarServico(nome, 10, 99);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AtualizarUsuarioAsync(admin.Id, "Admin", "admin@sakrus.com", 5, true));

        Assert.Equal("É necessário manter pelo menos um administrador ativo.", excecao.Message);
    }

    [Fact]
    public async Task UltimoAdminAtivo_NaoPodeSerDesativado()
    {
        var nome = nameof(UltimoAdminAtivo_NaoPodeSerDesativado);
        using var db = CriarContexto(nome);
        var admin = await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);

        var service = CriarServico(nome, 10, 99);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AtualizarUsuarioAsync(admin.Id, "Admin", "admin@sakrus.com", 10, false));

        Assert.Equal("É necessário manter pelo menos um administrador ativo.", excecao.Message);
    }

    [Fact]
    public async Task UltimoAdminAtivo_NaoPodeSerExcluido()
    {
        var nome = nameof(UltimoAdminAtivo_NaoPodeSerExcluido);
        using var db = CriarContexto(nome);
        var admin = await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);

        var service = CriarServico(nome, 10, 99);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExcluirUsuarioAsync(admin.Id));

        Assert.Equal("É necessário manter pelo menos um administrador ativo.", excecao.Message);
    }

    [Fact]
    public async Task SegundoAdmin_PodeSerRebaixadoEDesativado()
    {
        var nome = nameof(SegundoAdmin_PodeSerRebaixadoEDesativado);
        using var db = CriarContexto(nome);
        var admin = await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);
        var segundo = await CriarUsuarioAsync(nome, "segundo@sakrus.com", 8);

        var service = CriarServico(nome, 10, admin.Id);

        var rebaixamento = await service.AtualizarUsuarioAsync(segundo.Id, "Segundo", "segundo@sakrus.com", 5, true);
        Assert.True(rebaixamento.Sucesso);

        var desativacao = await service.AtualizarUsuarioAsync(segundo.Id, "Segundo", "segundo@sakrus.com", 5, false);
        Assert.True(desativacao.Sucesso);
    }

    [Fact]
    public async Task SegundoAdmin_PodeSerExcluido()
    {
        var nome = nameof(SegundoAdmin_PodeSerExcluido);
        using var db = CriarContexto(nome);
        var admin = await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);
        var segundo = await CriarUsuarioAsync(nome, "segundo@sakrus.com", 8);

        var service = CriarServico(nome, 10, admin.Id);

        var resultado = await service.ExcluirUsuarioAsync(segundo.Id);

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, await db.Usuarios.CountAsync());
    }

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(5, true, false)]
    [InlineData(8, true, true)]
    public async Task PermissaoService_MapeiaNiveis(int nivel, bool podeEditar, bool ehAdmin)
    {
        var provider = new FakeAuthenticationStateProvider(nivel);
        var service = new PermissaoService(provider);

        await service.CarregarAsync();

        Assert.Equal(nivel, service.NivelAcesso);
        Assert.Equal(podeEditar, service.PodeEditar);
        Assert.Equal(ehAdmin, service.EhAdmin);
    }

    [Fact]
    public async Task PermissaoService_UsuarioNaoAutenticado_NegaTudo()
    {
        var provider = new FakeAuthenticationStateProvider(null);
        var service = new PermissaoService(provider);

        await service.CarregarAsync();

        Assert.Equal(0, service.NivelAcesso);
        Assert.False(service.PodeEditar);
        Assert.False(service.EhAdmin);
    }

    private sealed class FakeAuthenticationStateProvider : AuthenticationStateProvider
    {
        private readonly int? _nivelAcesso;

        public FakeAuthenticationStateProvider(int? nivelAcesso)
        {
            _nivelAcesso = nivelAcesso;
        }

        public override Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            if (_nivelAcesso is null)
            {
                return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, "1"),
                new(ClaimTypes.Name, "Usuário Teste"),
                new("NivelAcesso", _nivelAcesso.Value.ToString())
            };

            var identity = new ClaimsIdentity(claims, "Teste");
            return Task.FromResult(new AuthenticationState(new ClaimsPrincipal(identity)));
        }
    }

    [Fact]
    public async Task RedefinirSenha_ExigeTrocaNoProximoAcesso_EAlterarSenhaLimpaAExigencia()
    {
        const string nome = nameof(RedefinirSenha_ExigeTrocaNoProximoAcesso_EAlterarSenhaLimpaAExigencia);
        var admin = await CriarUsuarioAsync(nome, "admin@sakrus.com", 10);
        var usuario = await CriarUsuarioAsync(nome, "operador@sakrus.com", 5);

        var (ok, _, senhaProvisoria) = await CriarServico(nome, 10, admin.Id).RedefinirSenhaAsync(usuario.Id);
        Assert.True(ok);
        using (var db = CriarContexto(nome))
            Assert.True((await db.Usuarios.FindAsync(usuario.Id))!.DeveTrocarSenha);

        var (alterou, erro) = await CriarServico(nome, 5, usuario.Id)
            .AlterarSenhaAsync(usuario.Id, senhaProvisoria, "NovaSenha@2026");
        Assert.True(alterou, erro);
        using (var db = CriarContexto(nome))
            Assert.False((await db.Usuarios.FindAsync(usuario.Id))!.DeveTrocarSenha);
    }

    [Theory]
    [InlineData(1, "19", true)]
    [InlineData(1, "18", false)]
    [InlineData(1, "1", false)]
    [InlineData(5, "18", true)]
    [InlineData(10, "1", true)]
    [InlineData(null, "1", true)]
    public void Visualizador_EmiteSomenteFolhaFinanceira(int? nivel, string codigo, bool esperado)
    {
        Assert.Equal(esperado, NivelAcessoHelper.PodeEmitirDocumento(nivel, codigo));
    }
}
