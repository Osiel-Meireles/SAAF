using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Core.Enums;
using Sakrus.Infrastructure.Data;
using Sakrus.Services;
using Sakrus.Tests.Documentos;
using Xunit;

namespace Sakrus.Tests;

public class SepultamentoGavetaTests
{
    private static ApplicationDbContext CriarContexto(string nome)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(nome)
            .Options;

        return new ApplicationDbContext(options);
    }

    private static FalecidoService CriarService(string nome)
        => new(new TestDbContextFactory(nome), null!);

    private static Falecido NovoFalecido(string nome, int jazigoId)
        => new()
        {
            Nome = nome,
            DataFalecimento = DateTime.UtcNow.AddDays(-1),
            DataSepultamento = DateTime.UtcNow.AddDays(-1),
            Status = StatusFalecido.Sepultado,
            JazigoId = jazigoId
        };

    private static async Task<(int JazigoId, int Gaveta1Id, int Gaveta2Id)> CriarJazigoComGavetasAsync(
        ApplicationDbContext db, int quantidade)
    {
        var jazigo = new Jazigo
        {
            CodigoIdentificador = "JZ-01",
            ModeloJazigoId = 1,
            QuantidadeGavetas = quantidade
        };

        db.Jazigos.Add(jazigo);
        await db.SaveChangesAsync();

        await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        var gaveta1 = await db.Gavetas.FirstAsync(g => g.JazigoId == jazigo.Id && g.Numero == "1");
        var gaveta2 = await db.Gavetas.FirstAsync(g => g.JazigoId == jazigo.Id && g.Numero == "2");

        return (jazigo.Id, gaveta1.Id, gaveta2.Id);
    }

    [Fact]
    public async Task RegistrarSepultamento_EmGavetasLivres_MantemJazigoDesocupadoAtePreencherTodas()
    {
        const string nome = nameof(RegistrarSepultamento_EmGavetasLivres_MantemJazigoDesocupadoAtePreencherTodas);
        int jazigoId, gaveta1Id, gaveta2Id;

        using (var db = CriarContexto(nome))
        {
            (jazigoId, gaveta1Id, gaveta2Id) = await CriarJazigoComGavetasAsync(db, 2);
        }

        var service = CriarService(nome);

        var primeiro = await service.RegistrarSepultamentoAsync(NovoFalecido("Primeiro", jazigoId), gaveta1Id);

        using (var db = CriarContexto(nome))
        {
            Assert.False((await db.Jazigos.FirstAsync(j => j.Id == jazigoId)).Ocupado);
            Assert.Equal(primeiro.Id, (await db.Gavetas.FirstAsync(g => g.Id == gaveta1Id)).FalecidoId);
        }

        var segundo = await service.RegistrarSepultamentoAsync(NovoFalecido("Segundo", jazigoId), gaveta2Id);

        using (var db = CriarContexto(nome))
        {
            Assert.True((await db.Jazigos.FirstAsync(j => j.Id == jazigoId)).Ocupado);
            Assert.Equal(segundo.Id, (await db.Gavetas.FirstAsync(g => g.Id == gaveta2Id)).FalecidoId);
        }
    }

    [Fact]
    public async Task RegistrarSepultamento_EmGavetaOcupadaHaQuatroAnos_LancaErro()
    {
        const string nome = nameof(RegistrarSepultamento_EmGavetaOcupadaHaQuatroAnos_LancaErro);
        int jazigoId, gaveta1Id;
        int falecidoAnteriorId;

        using (var db = CriarContexto(nome))
        {
            (jazigoId, gaveta1Id, _) = await CriarJazigoComGavetasAsync(db, 2);

            var anterior = NovoFalecido("Anterior", jazigoId);
            db.Falecidos.Add(anterior);
            await db.SaveChangesAsync();

            var gaveta = await db.Gavetas.FirstAsync(g => g.Id == gaveta1Id);
            gaveta.FalecidoId = anterior.Id;
            gaveta.DataSepultamento = DateTime.UtcNow.AddYears(-4);
            await db.SaveChangesAsync();

            falecidoAnteriorId = anterior.Id;
        }

        var service = CriarService(nome);

        var excecao = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RegistrarSepultamentoAsync(NovoFalecido("Novo", jazigoId), gaveta1Id));

        Assert.Contains("gaveta 1", excecao.Message);

        using (var db = CriarContexto(nome))
        {
            Assert.Equal(falecidoAnteriorId, (await db.Gavetas.FirstAsync(g => g.Id == gaveta1Id)).FalecidoId);
            Assert.Equal(StatusFalecido.Sepultado, (await db.Falecidos.FirstAsync(f => f.Id == falecidoAnteriorId)).Status);
            Assert.Equal(1, await db.Falecidos.CountAsync(f => f.JazigoId == jazigoId));
            Assert.Equal(0, await db.ExumacoesRegistros.CountAsync());
        }
    }

    [Fact]
    public async Task RegistrarSepultamento_EmGavetaOcupadaHaSeisAnos_RegistraReducao()
    {
        const string nome = nameof(RegistrarSepultamento_EmGavetaOcupadaHaSeisAnos_RegistraReducao);
        int jazigoId, gaveta1Id;
        int falecidoAnteriorId;

        using (var db = CriarContexto(nome))
        {
            (jazigoId, gaveta1Id, _) = await CriarJazigoComGavetasAsync(db, 2);

            var anterior = NovoFalecido("Anterior", jazigoId);
            db.Falecidos.Add(anterior);
            await db.SaveChangesAsync();

            var gaveta = await db.Gavetas.FirstAsync(g => g.Id == gaveta1Id);
            gaveta.FalecidoId = anterior.Id;
            gaveta.DataSepultamento = DateTime.UtcNow.AddYears(-6);
            await db.SaveChangesAsync();

            falecidoAnteriorId = anterior.Id;
        }

        var service = CriarService(nome);

        var novo = await service.RegistrarSepultamentoAsync(NovoFalecido("Novo", jazigoId), gaveta1Id);

        using (var db = CriarContexto(nome))
        {
            Assert.Equal(novo.Id, (await db.Gavetas.FirstAsync(g => g.Id == gaveta1Id)).FalecidoId);
            Assert.Equal(StatusFalecido.Exumado, (await db.Falecidos.FirstAsync(f => f.Id == falecidoAnteriorId)).Status);

            var reducao = await db.ExumacoesRegistros.FirstAsync();
            Assert.Equal(falecidoAnteriorId, reducao.FalecidoId);
            Assert.Equal(jazigoId, reducao.JazigoId);
            Assert.Equal("Redução na mesma gaveta", reducao.Observacoes);
            Assert.Equal(ExecutorExumacao.CemiterioMunicipal, reducao.Executor);
        }
    }

    [Fact]
    public async Task ExumarJazigo_LiberaGaveta_RecalculaOcupacao()
    {
        const string nome = nameof(ExumarJazigo_LiberaGaveta_RecalculaOcupacao);
        int jazigoId, gaveta1Id, gaveta2Id;
        int falecido1Id;

        using (var db = CriarContexto(nome))
        {
            (jazigoId, gaveta1Id, gaveta2Id) = await CriarJazigoComGavetasAsync(db, 2);

            var primeiro = NovoFalecido("Primeiro", jazigoId);
            var segundo = NovoFalecido("Segundo", jazigoId);
            db.Falecidos.AddRange(primeiro, segundo);
            await db.SaveChangesAsync();

            var gaveta1 = await db.Gavetas.FirstAsync(g => g.Id == gaveta1Id);
            gaveta1.FalecidoId = primeiro.Id;
            gaveta1.DataSepultamento = DateTime.UtcNow.AddYears(-1);

            var gaveta2 = await db.Gavetas.FirstAsync(g => g.Id == gaveta2Id);
            gaveta2.FalecidoId = segundo.Id;
            gaveta2.DataSepultamento = DateTime.UtcNow.AddYears(-1);

            var jazigo = await db.Jazigos.FirstAsync(j => j.Id == jazigoId);
            jazigo.Ocupado = true;

            await db.SaveChangesAsync();

            falecido1Id = primeiro.Id;
        }

        var jazigoService = new JazigoService(new TestDbContextFactory(nome), null!);
        await jazigoService.ExumarJazigoAsync(falecido1Id, jazigoId, ExecutorExumacao.CemiterioMunicipal);

        using (var db = CriarContexto(nome))
        {
            var gaveta1 = await db.Gavetas.FirstAsync(g => g.Id == gaveta1Id);
            Assert.Null(gaveta1.FalecidoId);
            Assert.Null(gaveta1.DataSepultamento);
            Assert.False((await db.Jazigos.FirstAsync(j => j.Id == jazigoId)).Ocupado);
        }
    }
}
