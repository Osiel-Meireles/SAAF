using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Core.Helpers;
using Sakrus.Services.Documentos;

namespace Sakrus.Tests.Documentos;

public class FinanceiroJazigoTests
{
    private static readonly DateTime Referencia = new(2026, 10, 2, 10, 0, 0);

    private static async Task<(TestDbContextFactory Factory, int JazigoId)> CriarJazigoAsync(
        DateTime? dataAquisicao,
        DateTime? dataAquisicaoTitular = null)
    {
        var factory = new TestDbContextFactory("financeiro-jazigo-" + Guid.NewGuid());
        using var db = factory.CreateDbContext();

        var modelo = new ModeloJazigo { Nome = "Tradicional", ValorManutencaoAnual = 100m };
        var jazigo = new Jazigo
        {
            CodigoIdentificador = "J-01",
            Quadra = "3",
            Ala = "A",
            NumeroLote = "12",
            Largura = 2m,
            Comprimento = 3m,
            DataAquisicao = dataAquisicao,
            ModeloJazigo = modelo
        };

        if (dataAquisicaoTitular.HasValue)
        {
            var titular = new Responsavel { Nome = "João Titular", CPF = "11122233344" };
            jazigo.Proprietarios.Add(new JazigoProprietario
            {
                Responsavel = titular,
                TipoVinculo = TipoVinculoJazigo.Titular,
                TipoTitulo = TipoTituloJazigo.Concessao,
                DataAquisicao = dataAquisicaoTitular.Value,
                Ativo = true
            });
        }

        db.Jazigos.Add(jazigo);
        db.ValoresMetroQuadrado.Add(new ValorMetroQuadrado { Exercicio = Referencia.Year, Valor = 100m });
        db.ConfiguracoesFinanceiras.Add(new ConfiguracaoFinanceira
        {
            ValorMetroQuadrado = 100m,
            TaxaManutencaoBase = 50m,
            ValorConcessaoM2Quadras0102 = 276.66m,
            ValorConcessaoM2Demais = 366.55m
        });

        await db.SaveChangesAsync();

        return (factory, jazigo.Id);
    }

    private static async Task<Jazigo> RecarregarJazigoAsync(TestDbContextFactory factory, int jazigoId)
    {
        using var db = factory.CreateDbContext();
        return await db.Jazigos
            .Include(j => j.ModeloJazigo)
            .Include(j => j.Gavetas)
            .Include(j => j.Proprietarios).ThenInclude(p => p.Responsavel)
            .FirstAsync(j => j.Id == jazigoId);
    }

    [Fact]
    public async Task Aquisicao2015_ManutencaoIniciaEm2020()
    {
        var (factory, jazigoId) = await CriarJazigoAsync(new DateTime(2015, 5, 10));
        var jazigo = await RecarregarJazigoAsync(factory, jazigoId);

        using var db = factory.CreateDbContext();
        var linhas = await FinanceiroJazigoComum.MontarLancamentosAsync(db, jazigo, Referencia);

        Assert.Contains(linhas, l => l.Tipo == TipoLancamento.Concessao && l.Exercicio == 2015);
        Assert.DoesNotContain(linhas, l => l.Tipo == TipoLancamento.Manutencao && l.Exercicio < RegrasDocumentos.AnoInicialManutencao);

        for (var exercicio = 2015; exercicio <= 2019; exercicio++)
            Assert.DoesNotContain(linhas, l => l.Exercicio == exercicio && l.Tipo == TipoLancamento.Manutencao);

        for (var exercicio = 2020; exercicio <= 2026; exercicio++)
            Assert.Contains(linhas, l => l.Exercicio == exercicio && l.Tipo == TipoLancamento.Manutencao);

        Assert.Equal(8, linhas.Count);
    }

    [Fact]
    public async Task Aquisicao2022_ConcessaoEManutencaoNoMesmoExercicio()
    {
        var (factory, jazigoId) = await CriarJazigoAsync(new DateTime(2022, 3, 1));
        var jazigo = await RecarregarJazigoAsync(factory, jazigoId);

        using var db = factory.CreateDbContext();
        var linhas = await FinanceiroJazigoComum.MontarLancamentosAsync(db, jazigo, Referencia);

        Assert.Contains(linhas, l => l.Exercicio == 2022 && l.Tipo == TipoLancamento.Concessao);
        Assert.Contains(linhas, l => l.Exercicio == 2022 && l.Tipo == TipoLancamento.Manutencao);

        for (var exercicio = 2022; exercicio <= 2026; exercicio++)
            Assert.Contains(linhas, l => l.Exercicio == exercicio && l.Tipo == TipoLancamento.Manutencao);

        Assert.Equal(6, linhas.Count);
    }

    [Fact]
    public async Task ResolverDataBase_PrefereDataAquisicaoDoJazigo()
    {
        var (factory, jazigoId) = await CriarJazigoAsync(new DateTime(2018, 7, 20), new DateTime(2021, 2, 15));
        var jazigo = await RecarregarJazigoAsync(factory, jazigoId);

        var dataBase = FinanceiroJazigoComum.ResolverDataBase(jazigo, Array.Empty<LancamentoFinanceiro>(), null, Referencia);

        Assert.Equal(new DateTime(2018, 7, 20), dataBase);
    }

    [Fact]
    public async Task LancamentoId_PreenchidoSomenteNoExercicioComLancamento()
    {
        var (factory, jazigoId) = await CriarJazigoAsync(new DateTime(2022, 3, 1));

        int lancamentoId;
        using (var db = factory.CreateDbContext())
        {
            var lancamento = new LancamentoFinanceiro
            {
                JazigoId = jazigoId,
                Exercicio = 2024,
                Tipo = TipoLancamento.Manutencao,
                Valor = 100m,
                Pago = true,
                DataPagamento = new DateTime(2024, 4, 1)
            };
            db.LancamentosFinanceiros.Add(lancamento);
            await db.SaveChangesAsync();
            lancamentoId = lancamento.Id;
        }

        var jazigo = await RecarregarJazigoAsync(factory, jazigoId);
        using var dbLeitura = factory.CreateDbContext();
        var linhas = await FinanceiroJazigoComum.MontarLancamentosAsync(dbLeitura, jazigo, Referencia);

        Assert.Equal(lancamentoId, linhas.Single(l => l.Exercicio == 2024 && l.Tipo == TipoLancamento.Manutencao).LancamentoId);
        Assert.Null(linhas.Single(l => l.Exercicio == 2025 && l.Tipo == TipoLancamento.Manutencao).LancamentoId);
        Assert.Null(linhas.Single(l => l.Exercicio == 2022 && l.Tipo == TipoLancamento.Concessao).LancamentoId);
    }
}
