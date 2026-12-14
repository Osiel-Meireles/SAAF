using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using Sakrus.Core.Entities;
using Sakrus.Core.Helpers;
using Sakrus.Infrastructure.Data;

namespace Sakrus.Services.Documentos;

public record LinhaFinanceira(
    int Exercicio,
    TipoLancamento Tipo,
    decimal ValorM2,
    decimal? AreaM2,
    decimal ValorDevido,
    decimal ValorPago,
    string? Documento,
    DateTime? DataPagamento)
{
    public decimal Saldo => Math.Max(0m, ValorDevido - ValorPago);
    public bool EmAberto => Saldo > 0m;
    public int? LancamentoId { get; init; }
}

/// <summary>
/// Apuração financeira do lote particular (documentos 19 e 20).
/// O valor por m² é o cadastrado para cada exercício (ValoresMetroQuadrado); na ausência dele,
/// usa-se o valor vigente da configuração financeira. Lançamentos já registrados prevalecem
/// sobre o cálculo por área, preservando o histórico de cada ano.
/// </summary>
public static class FinanceiroJazigoComum
{
    public static async Task<decimal> ObterValorM2Async(ApplicationDbContext db, int exercicio)
    {
        var cadastrado = await db.ValoresMetroQuadrado
            .Where(v => v.Exercicio == exercicio)
            .Select(v => v.Valor)
            .FirstOrDefaultAsync();

        if (cadastrado > 0m)
            return cadastrado;

        var config = await db.ConfiguracoesFinanceiras.FirstOrDefaultAsync();
        return config?.ValorMetroQuadrado ?? 0m;
    }

    /// <summary>
    /// Valor do m² da concessão: quadras 01 e 02 usam um valor e as demais quadras outro.
    /// </summary>
    public static async Task<decimal> ObterValorConcessaoM2Async(ApplicationDbContext db, Jazigo jazigo)
    {
        var config = await db.ConfiguracoesFinanceiras
            .OrderByDescending(c => c.DataUltimaAtualizacao)
            .FirstOrDefaultAsync();

        if (config == null)
            return 0m;

        return EhQuadra0102(jazigo.Quadra)
            ? config.ValorConcessaoM2Quadras0102
            : config.ValorConcessaoM2Demais;
    }

    /// <summary>
    /// Valor anual da manutenção por m² (multiplicado pela área do lote): prevalece o valor do tipo de jazigo; na ausência dele,
    /// o valor do tipo de revestimento vinculado; por último, a taxa de manutenção base da configuração financeira.
    /// </summary>
    public static async Task<decimal> ObterValorManutencaoAsync(ApplicationDbContext db, Jazigo jazigo)
    {
        var modelo = jazigo.ModeloJazigo
            ?? await db.ModelosJazigos.FirstOrDefaultAsync(m => m.Id == jazigo.ModeloJazigoId);

        if (modelo != null && modelo.ValorManutencaoAnual > 0m)
            return modelo.ValorManutencaoAnual;

        var revestimento = jazigo.TipoRevestimento
            ?? (jazigo.TipoRevestimentoId.HasValue
                ? await db.TiposRevestimento.FirstOrDefaultAsync(t => t.Id == jazigo.TipoRevestimentoId.Value)
                : null);

        if (revestimento != null && revestimento.ValorManutencaoAnual > 0m)
            return revestimento.ValorManutencaoAnual;

        var config = await db.ConfiguracoesFinanceiras
            .OrderByDescending(c => c.DataUltimaAtualizacao)
            .FirstOrDefaultAsync();

        return config?.TaxaManutencaoBase ?? 0m;
    }

    private static bool EhQuadra0102(string? quadra)
    {
        var valor = (quadra ?? string.Empty).Trim();
        var ponto = valor.IndexOf('.');
        var segmento = (ponto >= 0 ? valor[..ponto] : valor).Trim();
        return segmento == "01" || segmento == "1"
            || segmento == "02" || segmento == "2";
    }

    public static DateTime ResolverDataBase(ContextoEmissao ctx, Jazigo jazigo, IReadOnlyList<LancamentoFinanceiro> lancamentos)
        => ResolverDataBase(jazigo, lancamentos, ctx.Campos.GetData("dataBase"), ctx.DataEmissao);

    public static DateTime ResolverDataBase(
        Jazigo jazigo,
        IReadOnlyList<LancamentoFinanceiro> lancamentos,
        DateTime? dataBase,
        DateTime dataEmissao)
    {
        if (dataBase.HasValue)
            return dataBase.Value;

        if (jazigo.DataAquisicao.HasValue && jazigo.DataAquisicao.Value != default)
            return jazigo.DataAquisicao.Value;

        var titular = DadosComuns.TitularAtivo(jazigo);
        if (titular != null && titular.DataAquisicao != default)
            return titular.DataAquisicao;

        var sepultamento = jazigo.Gavetas
            .Where(g => g.DataSepultamento.HasValue)
            .Select(g => g.DataSepultamento!.Value)
            .DefaultIfEmpty()
            .Min();
        if (sepultamento != default)
            return sepultamento;

        var primeiro = lancamentos.OrderBy(l => l.Exercicio).FirstOrDefault();
        return primeiro != null
            ? new DateTime(primeiro.Exercicio, 1, 1)
            : dataEmissao.Date;
    }

    /// <summary>
    /// Data que define o mês de vencimento da manutenção anual: a data do primeiro sepultamento
    /// realizado no jazigo (inclusive de falecidos já exumados); sem sepultamento (gaveta reservada),
    /// a data-base de aquisição.
    /// </summary>
    public static async Task<DateTime> ResolverDataVencimentoAsync(ApplicationDbContext db, Jazigo jazigo, DateTime dataBase)
    {
        var sepultadosAtuais = db.Falecidos
            .Where(f => f.JazigoId == jazigo.Id && f.DataSepultamento != null)
            .Select(f => f.DataSepultamento);

        var exumadosDoJazigo = db.ExumacoesRegistros
            .Where(e => e.JazigoId == jazigo.Id && e.Falecido.DataSepultamento != null)
            .Select(e => e.Falecido.DataSepultamento);

        var primeiroFalecido = await sepultadosAtuais.Concat(exumadosDoJazigo).MinAsync();

        var primeiraGaveta = jazigo.Gavetas
            .Where(g => g.DataSepultamento.HasValue)
            .Select(g => (DateTime?)g.DataSepultamento!.Value)
            .Min();

        var primeiro = new[] { primeiroFalecido, primeiraGaveta }
            .Where(d => d.HasValue)
            .Select(d => d!.Value)
            .DefaultIfEmpty()
            .Min();

        return primeiro != default ? primeiro : dataBase;
    }

    public static async Task<IReadOnlyList<LinhaFinanceira>> MontarLancamentosAsync(
        ApplicationDbContext db,
        Jazigo jazigo,
        DateTime referencia)
    {
        var lancamentos = await db.LancamentosFinanceiros
            .Where(l => l.JazigoId == jazigo.Id)
            .OrderBy(l => l.Exercicio)
            .ThenBy(l => l.Tipo)
            .ToListAsync();

        var dataBase = ResolverDataBase(jazigo, lancamentos, null, referencia);
        return await MontarLancamentosAsync(db, jazigo, dataBase, referencia);
    }

    public static async Task<IReadOnlyList<LinhaFinanceira>> MontarLancamentosAsync(
        ApplicationDbContext db,
        Jazigo jazigo,
        DateTime dataBase,
        DateTime referencia)
    {
        var lancamentos = await db.LancamentosFinanceiros
            .Where(l => l.JazigoId == jazigo.Id)
            .OrderBy(l => l.Exercicio)
            .ThenBy(l => l.Tipo)
            .ToListAsync();

        var area = jazigo.AreaM2;
        var valorConcessaoM2 = await ObterValorConcessaoM2Async(db, jazigo);
        var valorManutencao = await ObterValorManutencaoAsync(db, jazigo);
        var anoAquisicao = dataBase.Year;
        var exercicioReferencia = referencia.Year;
        // Somente os últimos 6 exercícios de manutenção são exibidos e cobrados (ex.: em 2026, de 2021 a 2026).
        // Exercícios anteriores deixam de ser cobrados, inclusive na folha de regularização.
        var manutencaoInicial = Math.Max(anoAquisicao, RegrasDocumentos.PrimeiroExercicioManutencao(exercicioReferencia));
        var exercicioMaximo = lancamentos.Count > 0
            ? Math.Max(exercicioReferencia, lancamentos.Max(l => l.Exercicio))
            : exercicioReferencia;

        if (exercicioMaximo < manutencaoInicial)
            exercicioMaximo = manutencaoInicial;

        var linhas = new List<LinhaFinanceira>();

        for (var exercicio = Math.Min(anoAquisicao, manutencaoInicial); exercicio <= exercicioMaximo; exercicio++)
        {
            var tipos = new List<TipoLancamento>(2);
            if (exercicio == anoAquisicao)
                tipos.Add(TipoLancamento.Concessao);
            if (exercicio >= manutencaoInicial)
                tipos.Add(TipoLancamento.Manutencao);

            foreach (var tipo in tipos)
            {
                var doAno = lancamentos.Where(l => l.Exercicio == exercicio && l.Tipo == tipo).ToList();
                var valorUnitario = tipo == TipoLancamento.Concessao ? valorConcessaoM2 : valorManutencao;
                var devido = CalcularDevido(doAno, tipo, area, valorConcessaoM2, valorManutencao);
                var pago = Math.Round(doAno.Where(l => l.Pago).Sum(l => l.Valor), 2, MidpointRounding.AwayFromZero);
                var comprovante = doAno
                    .Select(l => l.Observacao)
                    .FirstOrDefault(o => !string.IsNullOrWhiteSpace(o));
                var dataPagamento = doAno
                    .Where(l => l.Pago && l.DataPagamento.HasValue)
                    .Select(l => l.DataPagamento!.Value)
                    .DefaultIfEmpty()
                    .Min();

                linhas.Add(new LinhaFinanceira(
                    exercicio,
                    tipo,
                    valorUnitario,
                    area,
                    devido,
                    pago,
                    string.IsNullOrWhiteSpace(comprovante) ? null : comprovante,
                    dataPagamento == default ? null : dataPagamento)
                {
                    LancamentoId = doAno.Count > 0 ? doAno.Min(l => l.Id) : null
                });
            }
        }

        return linhas;
    }

    private static decimal CalcularDevido(
        IReadOnlyList<LancamentoFinanceiro> doAno,
        TipoLancamento tipo,
        decimal? area,
        decimal valorConcessaoM2,
        decimal valorManutencao)
    {
        if (tipo == TipoLancamento.Concessao)
        {
            if (doAno.Count > 0)
                return Math.Round(doAno.Sum(l => l.Valor), 2, MidpointRounding.AwayFromZero);

            if (area == null || valorConcessaoM2 <= 0m)
                return 0m;

            return RegrasDocumentos.CalcularValor(area.Value, valorConcessaoM2);
        }

        // Manutenção: exercício quitado preserva o valor histórico registrado.
        // Exercício em aberto (ou sem lançamento) vale o valor vigente do m² × área do lote.
        if (doAno.Any(l => l.Pago))
            return Math.Round(doAno.Sum(l => l.Valor), 2, MidpointRounding.AwayFromZero);

        if (area == null || valorManutencao <= 0m)
            return 0m;

        return RegrasDocumentos.CalcularValor(area.Value, valorManutencao);
    }

    public static IReadOnlyList<LinhaFinanceira> FiltrarTipo(IEnumerable<LinhaFinanceira> linhas, TipoLancamento tipo)
        => linhas.Where(l => l.Tipo == tipo).ToList();

    public static void RenderIdentificacaoLote(ColumnDescriptor col, Jazigo jazigo, string? gaveta)
    {
        col.Secao("Identificação e características do lote");
        var campos = new List<(string, string?)>
        {
            ("Cemitério", jazigo.Cemiterio?.Nome),
            ("Código do jazigo", string.IsNullOrWhiteSpace(jazigo.CodigoIdentificador) ? null : jazigo.CodigoIdentificador),
            ("Quadra", string.IsNullOrWhiteSpace(jazigo.Quadra) ? null : jazigo.Quadra),
            ("Ala", string.IsNullOrWhiteSpace(jazigo.Ala) ? null : jazigo.Ala),
            ("Lote", string.IsNullOrWhiteSpace(jazigo.NumeroLote) ? null : jazigo.NumeroLote)
        };
        if (!string.IsNullOrWhiteSpace(gaveta))
            campos.Add(("Gaveta relacionada", gaveta));
        campos.AddRange(new (string, string?)[]
        {
            ("Tipo de sepultura", jazigo.ModeloJazigo?.Nome),
            ("Tipo/classificação do jazigo", jazigo.ClassificacaoEspaco?.Nome),
            ("Revestimento", string.IsNullOrWhiteSpace(jazigo.Revestimento) ? null : jazigo.Revestimento),
            ("Largura", jazigo.Largura.HasValue ? $"{jazigo.Largura.Value.ToString("0.##")} m" : null),
            ("Comprimento", jazigo.Comprimento.HasValue ? $"{jazigo.Comprimento.Value.ToString("0.##")} m" : null),
            ("Área total", DadosComuns.FormatarArea(jazigo.AreaM2))
        });
        col.Campos(campos.ToArray());
    }

    /// <summary>
    /// Pré-condição comum dos documentos financeiros do lote particular: existência e área calculável.
    /// </summary>
    public static async Task<string?> ValidarLoteParticularAsync(ApplicationDbContext db, int entidadeId)
    {
        var jazigo = await db.Jazigos
            .Include(j => j.Cemiterio)
            .FirstOrDefaultAsync(j => j.Id == entidadeId);

        if (jazigo == null)
            return "Jazigo não encontrado";

        if (jazigo.AreaM2 == null)
            return "Informe a largura e o comprimento do lote para calcular a área";

        return null;
    }
}
