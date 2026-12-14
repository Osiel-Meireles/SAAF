using System;
using System.Linq;
using Sakrus.Core.Entities;

namespace Sakrus.Core.Helpers;

/// <summary>
/// Regras de ocupação das gavetas particulares.
/// Uma gaveta com falecido permanece ocupada até que a exumação seja registrada, mesmo após
/// o prazo legal: o prazo vencido apenas indica que a exumação já pode ser feita.
/// </summary>
public static class RegrasGaveta
{
    public static bool EstaOcupada(Gaveta gaveta) => gaveta.FalecidoId.HasValue;

    public static bool EstaDisponivel(Gaveta gaveta) => !EstaOcupada(gaveta);

    /// <summary>Data em que a exumação do falecido da gaveta passa a ser permitida.</summary>
    public static DateTime? DataLiberacao(Gaveta gaveta)
        => gaveta.DataSepultamento.HasValue
            ? RegrasDocumentos.DataLiberacaoExumacao(gaveta.DataSepultamento.Value, gaveta.Falecido?.Idade)
            : null;

    /// <summary>
    /// Indica que a gaveta está ocupada e o prazo mínimo para exumação já foi atingido.
    /// A gaveta continua ocupada: um novo sepultamento só é possível após registrar a exumação.
    /// </summary>
    public static bool PrazoExumacaoVencido(Gaveta gaveta, DateTime referencia)
    {
        if (!EstaOcupada(gaveta))
            return false;

        var liberacao = DataLiberacao(gaveta);
        return liberacao.HasValue && liberacao.Value.Date <= referencia.Date;
    }

    /// <summary>
    /// Mensagem exibida ao tentar sepultar em gaveta ocupada: o novo sepultamento exige
    /// o registro prévio da exumação (inclusive para reinumação na mesma gaveta).
    /// </summary>
    public static string MensagemGavetaOcupada(Gaveta gaveta, DateTime referencia)
    {
        if (PrazoExumacaoVencido(gaveta, referencia))
            return $"A gaveta {gaveta.Numero} está ocupada. O prazo de exumação já venceu: registre a exumação antes de realizar um novo sepultamento.";

        var liberacao = DataLiberacao(gaveta);
        return liberacao.HasValue
            ? $"A gaveta {gaveta.Numero} está ocupada. A exumação só é permitida a partir de {liberacao.Value:dd/MM/yyyy}."
            : $"A gaveta {gaveta.Numero} está ocupada. Registre a exumação antes de realizar um novo sepultamento.";
    }

    /// <summary>
    /// O jazigo é considerado ocupado quando todas as suas gavetas estão ocupadas.
    /// Sem gavetas cadastradas, mantém o valor atual (controle manual do lote).
    /// </summary>
    public static bool RecalcularOcupacao(Jazigo jazigo)
    {
        if (jazigo.Gavetas == null || jazigo.Gavetas.Count == 0)
            return jazigo.Ocupado;

        return jazigo.Gavetas.All(EstaOcupada);
    }
}
