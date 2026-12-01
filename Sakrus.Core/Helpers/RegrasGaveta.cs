using System;
using System.Linq;
using Sakrus.Core.Entities;

namespace Sakrus.Core.Helpers;

public static class RegrasGaveta
{
    public static bool EstaOcupada(Gaveta gaveta) => gaveta.FalecidoId.HasValue;

    public static DateTime? DataLiberacao(Gaveta gaveta)
        => gaveta.DataSepultamento.HasValue
            ? RegrasDocumentos.DataLiberacaoExumacao(gaveta.DataSepultamento.Value)
            : null;

    public static bool PodeReutilizar(Gaveta gaveta, DateTime referencia)
    {
        if (!gaveta.FalecidoId.HasValue || !gaveta.DataSepultamento.HasValue)
            return false;

        return RegrasDocumentos.DataLiberacaoExumacao(gaveta.DataSepultamento.Value).Date <= referencia.Date;
    }

    public static bool EstaDisponivel(Gaveta gaveta, DateTime referencia)
        => !EstaOcupada(gaveta) || PodeReutilizar(gaveta, referencia);

    public static bool RecalcularOcupacao(Jazigo jazigo, DateTime referencia)
    {
        if (jazigo.Gavetas == null || jazigo.Gavetas.Count == 0)
            return jazigo.Ocupado;

        return !jazigo.Gavetas.Any(g => EstaDisponivel(g, referencia));
    }
}
