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
    public async Task Aquisicao2015_ManutencaoSomenteNosUltimosSeisExercicios()
    {
        var (factory, jazigoId) = await CriarJazigoAsync(new DateTime(2015, 5, 10));
        var jazigo = await RecarregarJazigoAsync(factory, jazigoId);

        using var db = factory.CreateDbContext();
        var linhas = await FinanceiroJazigoComum.MontarLancamentosAsync(db, jazigo, Referencia);

        // Concessão permanece no ano da aquisição; manutenção de 2021 a 2026 (anos anteriores não são cobrados).
        Assert.Contains(linhas, l => l.Tipo == TipoLancamento.Concessao && l.Exercicio == 2015);
        Assert.DoesNotContain(linhas, l => l.Tipo == TipoLancamento.Manutencao && l.Exercicio < 2021);

        for (var exercicio = 2021; exercicio <= 2026; exercicio++)
            Assert.Contains(linhas, l => l.Exercicio == exercicio && l.Tipo == TipoLancamento.Manutencao);

        Assert.Equal(7, linhas.Count);
    }

    [Fact]
    public async Task Manutencao_ValorDoM2VezesArea()
    {
        // Lote de 2 m × 3 m = 6 m²; manutenção do tipo de jazigo = R$ 100,00/m².
        var (factory, jazigoId) = await CriarJazigoAsync(new DateTime(2022, 3, 1));
        var jazigo = await RecarregarJazigoAsync(factory, jazigoId);

        using var db = factory.CreateDbContext();
        var linhas = await FinanceiroJazigoComum.MontarLancamentosAsync(db, jazigo, Referencia);

        var manutencao2025 = linhas.Single(l => l.Exercicio == 2025 && l.Tipo == TipoLancamento.Manutencao);
        Assert.Equal(100m, manutencao2025.ValorM2);
        Assert.Equal(600m, manutencao2025.ValorDevido);
    }

    [Fact]
    public async Task DataVencimento_UsaPrimeiroSepultamento_SenaoAquisicao()
    {
        var (factory, jazigoId) = await CriarJazigoAsync(new DateTime(2018, 7, 20));
        var jazigo = await RecarregarJazigoAsync(factory, jazigoId);

        using (var db = factory.CreateDbContext())
        {
            Assert.Equal(new DateTime(2018, 7, 20),
                await FinanceiroJazigoComum.ResolverDataVencimentoAsync(db, jazigo, new DateTime(2018, 7, 20)));

            db.Falecidos.Add(new Falecido { Nome = "Primeiro", JazigoId = jazigoId, DataSepultamento = new DateTime(2019, 11, 4) });
            db.Falecidos.Add(new Falecido { Nome = "Segundo", JazigoId = jazigoId, DataSepultamento = new DateTime(2023, 2, 1) });
            await db.SaveChangesAsync();
        }

        using var dbLeitura = factory.CreateDbContext();
        Assert.Equal(new DateTime(2019, 11, 4),
            await FinanceiroJazigoComum.ResolverDataVencimentoAsync(dbLeitura, jazigo, new DateTime(2018, 7, 20)));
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
