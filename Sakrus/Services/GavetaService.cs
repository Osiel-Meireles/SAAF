using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Core.Helpers;
using Sakrus.Infrastructure.Data;

namespace Sakrus.Services;

public static class GavetaService
{
    public static async Task<string?> SincronizarGavetasAsync(ApplicationDbContext db, int jazigoId)
    {
        var jazigo = await db.Jazigos
            .Include(j => j.Gavetas)
            .FirstOrDefaultAsync(j => j.Id == jazigoId);

        if (jazigo == null)
            return "Jazigo não encontrado.";

        var desejadas = new List<string>();

        if (jazigo.QuantidadeGavetas.HasValue && jazigo.QuantidadeGavetas.Value > 0)
        {
            for (var numero = 1; numero <= jazigo.QuantidadeGavetas.Value; numero++)
                desejadas.Add(numero.ToString());
        }

        if (jazigo.QuantidadeGavetasOssuario.HasValue && jazigo.QuantidadeGavetasOssuario.Value > 0)
        {
            for (var numero = 1; numero <= jazigo.QuantidadeGavetasOssuario.Value; numero++)
                desejadas.Add($"O{numero}");
        }

        var existentes = jazigo.Gavetas.ToList();
        var numerosExistentes = existentes
            .Select(g => g.Numero)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var remover = existentes
            .Where(g => !desejadas.Contains(g.Numero, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var ocupada = remover.FirstOrDefault(g => g.FalecidoId.HasValue);
        if (ocupada != null)
            return $"Não é possível reduzir a quantidade de gavetas: a gaveta {ocupada.Numero} está ocupada.";

        foreach (var gaveta in remover)
        {
            jazigo.Gavetas.Remove(gaveta);
            db.Gavetas.Remove(gaveta);
        }

        foreach (var numero in desejadas)
        {
            if (numerosExistentes.Contains(numero)) continue;

            jazigo.Gavetas.Add(new Gaveta
            {
                JazigoId = jazigo.Id,
                Numero = numero,
                ClassificacaoEspacoId = jazigo.ClassificacaoEspacoId
            });
        }

        jazigo.Ocupado = RegrasGaveta.RecalcularOcupacao(jazigo, DateTime.UtcNow);

        await db.SaveChangesAsync();

        return null;
    }

    public static async Task RecalcularOcupacaoAsync(ApplicationDbContext db, int jazigoId)
    {
        var jazigo = await db.Jazigos
            .Include(j => j.Gavetas)
            .FirstOrDefaultAsync(j => j.Id == jazigoId);

        if (jazigo == null)
            return;

        var ocupado = RegrasGaveta.RecalcularOcupacao(jazigo, DateTime.UtcNow);
        if (ocupado == jazigo.Ocupado)
            return;

        jazigo.Ocupado = ocupado;
        await db.SaveChangesAsync();
    }
}
