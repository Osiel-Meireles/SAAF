using System;
using System.Collections.Generic;

namespace Sakrus.Core.Helpers;

public static class RegrasDocumentos
{
    /// <summary>Prazo mínimo para exumação de adultos (anos após o sepultamento).</summary>
    public const int AnosParaExumacao = 5;

    /// <summary>Prazo mínimo para exumação de crianças (até <see cref="IdadeMaximaInfantil"/> anos).</summary>
    public const int AnosParaExumacaoInfantil = 3;

    /// <summary>Idade máxima (inclusive) em que o falecido é considerado criança para fins de exumação.</summary>
    public const int IdadeMaximaInfantil = 12;

    /// <summary>Quantidade de exercícios de manutenção exibidos e cobrados (o atual e os 5 anteriores).</summary>
    public const int ExerciciosManutencaoCobrados = 6;

    public const int MaxParcelas = 12;
    public const decimal ParcelaMinima = 100m;

    /// <summary>
    /// Primeiro exercício de manutenção ainda cobrado: os últimos <see cref="ExerciciosManutencaoCobrados"/> anos,
    /// contando o exercício de referência (ex.: em 2026, de 2021 a 2026).
    /// </summary>
    public static int PrimeiroExercicioManutencao(int exercicioReferencia)
        => exercicioReferencia - (ExerciciosManutencaoCobrados - 1);

    public static bool EhInfantil(int? idade)
        => idade.HasValue && idade.Value <= IdadeMaximaInfantil;

    /// <summary>
    /// Data a partir da qual a exumação é permitida: 3 anos para crianças (até 12 anos) e 5 anos para adultos.
    /// Idade desconhecida segue o prazo de adulto.
    /// </summary>
    public static DateTime DataLiberacaoExumacao(DateTime dataSepultamento, int? idadeFalecido = null)
        => dataSepultamento.AddYears(EhInfantil(idadeFalecido) ? AnosParaExumacaoInfantil : AnosParaExumacao);

    public static decimal? CalcularAreaM2(decimal? largura, decimal? comprimento)
    {
        if (largura == null || comprimento == null || largura <= 0 || comprimento <= 0)
            return null;

        return Math.Round(largura.Value * comprimento.Value, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalcularValor(decimal areaM2, decimal valorM2)
        => Math.Round(areaM2 * valorM2, 2, MidpointRounding.AwayFromZero);

    public static int MaxParcelasPermitidas(decimal total)
    {
        if (total <= 0)
            return 0;

        return Math.Clamp((int)Math.Floor(total / ParcelaMinima), 1, MaxParcelas);
    }

    public static IReadOnlyList<ParcelaSimulada> SimularParcelamento(decimal total, int parcelas)
    {
        var maxParcelas = MaxParcelasPermitidas(total);
        if (parcelas < 1 || parcelas > maxParcelas)
            throw new ArgumentOutOfRangeException(nameof(parcelas));

        var valorBase = Math.Floor(total / parcelas * 100) / 100;
        var resultado = new List<ParcelaSimulada>(parcelas);
        var soma = 0m;

        for (var numero = 1; numero <= parcelas; numero++)
        {
            var valor = numero == parcelas ? total - soma : valorBase;
            resultado.Add(new ParcelaSimulada(numero, valor));
            soma += valor;
        }

        return resultado;
    }

    public static IReadOnlyList<OpcaoParcelamento> OpcoesParcelamento(decimal total)
    {
        var maxParcelas = MaxParcelasPermitidas(total);
        var opcoes = new List<OpcaoParcelamento>(maxParcelas);

        for (var parcelas = 1; parcelas <= maxParcelas; parcelas++)
        {
            var simulacao = SimularParcelamento(total, parcelas);
            opcoes.Add(new OpcaoParcelamento(parcelas, simulacao[0].Valor, simulacao[^1].Valor));
        }

        return opcoes;
    }

    /// <summary>Chave de numeração do Termo de Autorização de Serviços Funerários (formato NNNN/AAAA).</summary>
    public const string ChaveTermoAutorizacao = "TERMO_AUTORIZACAO";

    public static string FormatarNumeroAnual(int sequencia, int ano, int digitos = 3)
        => $"{sequencia.ToString(new string('0', Math.Max(1, digitos)))}/{ano}";

    /// <summary>Quantidade de dígitos da sequência por chave de numeração.</summary>
    public static int DigitosNumeracao(string chave)
        => chave == ChaveTermoAutorizacao ? 4 : 3;

    public static int? CalcularIdade(DateTime? nascimento, DateTime referencia)
    {
        if (nascimento == null)
            return null;

        var idade = referencia.Year - nascimento.Value.Year;
        if (nascimento.Value.Date > referencia.AddYears(-idade))
            idade--;

        return idade;
    }
}

public record ParcelaSimulada(int Numero, decimal Valor);

public record OpcaoParcelamento(int Parcelas, decimal ValorParcela, decimal ValorUltimaParcela);
