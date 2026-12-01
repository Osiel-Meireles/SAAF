using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Core.Enums;
using Sakrus.Core.Helpers;
using Sakrus.Infrastructure.Data;
using Sakrus.Services;

namespace Sakrus;

public static class DataSeeder
{
    private static readonly (string Quadra, string Ala, int Quantidade)[] QuadrasGavetasParticulares =
    {
        ("05 - PAFIR", "05", 200),
        ("05.04 - Santo Antônio", "GAV", 200),
        ("Santa Clara", "01", 120),
        ("Santa Clara II", "01", 100),
        ("São Cristóvão", "01", 200)
    };

    public static async Task MoverGavetasParaParticularAsync(ApplicationDbContext context)
    {
        var modelo = await context.ModelosJazigos.FirstOrDefaultAsync(m => m.Nome == "Padrão");
        if (modelo == null) return;

        foreach (var (quadra, ala, qtd) in QuadrasGavetasParticulares)
        {
            if (await context.Jazigos.AnyAsync(j => j.Quadra == quadra)) continue;
            if (await context.GavetasPublicas.AnyAsync(g => g.Quadra == quadra && (g.Ocupada || g.FalecidoId != null))) continue;

            var antigas = await context.GavetasPublicas.Where(g => g.Quadra == quadra).ToListAsync();
            context.GavetasPublicas.RemoveRange(antigas);

            var prefixo = quadra.Replace(" ", "");
            for (int i = 1; i <= qtd; i++)
            {
                context.Jazigos.Add(new Jazigo
                {
                    CodigoIdentificador = $"JAZ-Q{prefixo}-A{ala}-L{i:D3}",
                    Quadra = quadra,
                    Ala = ala,
                    NumeroLote = i.ToString("D3"),
                    ModeloJazigoId = modelo.Id,
                    Ocupado = false
                });
            }
            await context.SaveChangesAsync();
        }
    }

    /// <summary>
    /// Garante a gaveta pública 06.01 com 500 gavetas numeradas de 1 a 500.
    /// Idempotente: não recria nem apaga gavetas já existentes nessa quadra.
    /// </summary>
    public static async Task SeedGavetaPublica0601Async(ApplicationDbContext context)
    {
        const string quadra = "06.01";

        if (await context.GavetasPublicas.AnyAsync(g => g.Quadra == quadra))
            return;

        var gavetas = new List<GavetaPublica>(500);
        for (int i = 1; i <= 500; i++)
        {
            gavetas.Add(new GavetaPublica
            {
                Quadra = quadra,
                Setor = "01",
                Lote = i.ToString(),
                NumeroGaveta = i.ToString(),
                Ocupada = false
            });
        }

        context.GavetasPublicas.AddRange(gavetas);
        await context.SaveChangesAsync();
    }

    private static readonly (string Nome, string? Codigo, decimal ValorManutencaoAnual)[] ModelosJazigoCaafe =
    {
        ("Mausoléu", "1107", 68.99m),
        ("Jazigo com 5 ou mais gavetas", null, 0m),
        ("Jazigo com 4 gavetas", null, 0m),
        ("Jazigo com 3 gavetas", null, 0m),
        ("Jazigo com 2 gavetas", null, 0m),
        ("Jazigo com 1 gaveta", null, 0m),
        ("Jazigo social (cova ou sepultura)", null, 0m),
        ("Jazigo com 6 gavetas e 1 ossuário, modelo padrão", null, 0m),
        ("Jazigo com 4 gavetas sem galeria, modelo padrão", null, 0m),
        ("Jazigo com 4 gavetas com galeria", null, 0m),
        ("Gaveta em jazigo coletivo permanente", "1113", 34.82m),
        ("Gaveta em ossuário permanente", "1114", 69.66m),
        ("Gaveta em jazigo coletivo público temporário", "1113", 34.82m),
        ("Gaveta em ossuário coletivo público permanente", "1114", 69.66m),
        ("Jazigo infantil com uma gaveta", "1115", 17.37m),
        ("Gaveta em jazigo coletivo infantil público permanente", "1115", 17.37m),
        ("Jazigo com duas gavetas", null, 0m),
        ("Ossuário pequeno", "1297", 34.82m)
    };

    private static readonly (string Codigo, string Nome, decimal ValorManutencaoAnual)[] TiposRevestimentoCaafe =
    {
        ("1156", "Mármore/Granito", 55.55m),
        ("1157", "Porcelanato/Cerâmica", 48.63m),
        ("1158", "Sem revestimento", 41.67m)
    };

    /// <summary>
    /// Garante os tipos de jazigo e de revestimento da CAAFE.
    /// Idempotente: insere apenas os nomes ainda inexistentes (comparação sem diferenciar maiúsculas).
    /// </summary>
    public static async Task SeedTiposJazigoERevestimentoAsync(ApplicationDbContext context)
    {
        var modeloPadrao = await context.ModelosJazigos.FirstOrDefaultAsync(m => m.Nome == "Padrão");
        var percentualConcessao = modeloPadrao?.PercentualConcessao ?? 100m;
        var percentualManutencao = modeloPadrao?.PercentualManutencao ?? 0m;
        var taxaConstrucao = modeloPadrao?.TaxaConstrucao ?? 0m;

        var nomesModelos = (await context.ModelosJazigos.Select(m => m.Nome).ToListAsync())
            .Select(n => (n ?? string.Empty).Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (nome, codigo, valorManutencaoAnual) in ModelosJazigoCaafe)
        {
            if (!nomesModelos.Add(nome)) continue;

            context.ModelosJazigos.Add(new ModeloJazigo
            {
                Nome = nome,
                Codigo = codigo,
                ValorManutencaoAnual = valorManutencaoAnual,
                PercentualConcessao = percentualConcessao,
                PercentualManutencao = percentualManutencao,
                TaxaConstrucao = taxaConstrucao,
                Ativo = true
            });
        }

        var nomesRevestimentos = (await context.TiposRevestimento.Select(t => t.Nome).ToListAsync())
            .Select(n => (n ?? string.Empty).Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var (codigo, nome, valorManutencaoAnual) in TiposRevestimentoCaafe)
        {
            if (!nomesRevestimentos.Add(nome)) continue;

            context.TiposRevestimento.Add(new TipoRevestimento
            {
                Codigo = codigo,
                Nome = nome,
                ValorManutencaoAnual = valorManutencaoAnual,
                Ativo = true
            });
        }

        await context.SaveChangesAsync();
    }

    public static async Task SincronizarGavetasExistentesAsync(ApplicationDbContext context)
    {
        var jazigosComQuantidade = await context.Jazigos
            .Where(j => (j.QuantidadeGavetas != null && j.QuantidadeGavetas > 0)
                     || (j.QuantidadeGavetasOssuario != null && j.QuantidadeGavetasOssuario > 0))
            .Select(j => j.Id)
            .ToListAsync();

        foreach (var jazigoId in jazigosComQuantidade)
        {
            await GavetaService.SincronizarGavetasAsync(context, jazigoId);
        }

        var falecidosComGaveta = await context.Gavetas
            .Where(g => g.FalecidoId != null)
            .Select(g => g.FalecidoId!.Value)
            .ToListAsync();

        var sepultadosSemGaveta = await context.Falecidos
            .Where(f => f.Status == StatusFalecido.Sepultado
                     && f.JazigoId != null
                     && !falecidosComGaveta.Contains(f.Id))
            .ToListAsync();

        foreach (var falecido in sepultadosSemGaveta)
        {
            var livres = await context.Gavetas
                .Where(g => g.JazigoId == falecido.JazigoId!.Value && g.FalecidoId == null)
                .ToListAsync();

            var gaveta = livres.OrderBy(g => g.Numero, OrdenacaoNatural.Comparador).FirstOrDefault();
            if (gaveta == null) continue;

            gaveta.FalecidoId = falecido.Id;
            if (!gaveta.DataSepultamento.HasValue)
                gaveta.DataSepultamento = falecido.DataSepultamento;

            await context.SaveChangesAsync();
        }

        var jazigosComGavetas = await context.Jazigos
            .Where(j => j.Gavetas.Any())
            .Select(j => j.Id)
            .ToListAsync();

        foreach (var jazigoId in jazigosComGavetas)
        {
            await GavetaService.RecalcularOcupacaoAsync(context, jazigoId);
        }
    }

    public static async Task SeedLotesAsync(ApplicationDbContext context)
    {
        // Seed idempotente: nunca apaga dados existentes. A malha só é criada quando não há jazigos cadastrados.
        if (await context.Jazigos.AnyAsync())
            return;

        var modeloPadrao = await context.ModelosJazigos.FirstOrDefaultAsync(m => m.Nome == "Padrão");
        if (modeloPadrao == null)
        {
            modeloPadrao = new ModeloJazigo
            {
                Nome = "Padrão",
                PercentualConcessao = 100,
                PercentualManutencao = 0,
                TaxaConstrucao = 0
            };
            context.ModelosJazigos.Add(modeloPadrao);
            await context.SaveChangesAsync();
        }

        var mId = modeloPadrao.Id;
        var jazigosParaInserir = new List<Jazigo>();

        // HELPER FUNCTIONS
        void AddJazigos(string quadra, string ala, int count, bool isInfantil = false, Dictionary<int, string[]>? variacoes = null)
        {
            for (int i = 1; i <= count; i++)
            {
                // Lote normal
                jazigosParaInserir.Add(new Jazigo
                {
                    CodigoIdentificador = $"JAZ-Q{quadra.Replace(" ", "")}-A{ala}-L{i:D3}",
                    Quadra = quadra,
                    Ala = ala,
                    NumeroLote = i.ToString("D3"),
                    ModeloJazigoId = mId,
                    IsInfantil = isInfantil,
                    Ocupado = false
                });

                // Lotes com variação (ex: 10-A, 10-B)
                if (variacoes != null && variacoes.ContainsKey(i))
                {
                    foreach (var varSufixo in variacoes[i])
                    {
                        jazigosParaInserir.Add(new Jazigo
                        {
                            CodigoIdentificador = $"JAZ-Q{quadra.Replace(" ", "")}-A{ala}-L{i:D3}-{varSufixo}",
                            Quadra = quadra,
                            Ala = ala,
                            NumeroLote = $"{i:D3}-{varSufixo}",
                            ModeloJazigoId = mId,
                            IsInfantil = isInfantil,
                            Ocupado = false
                        });
                    }
                }
            }
        }

        void AddJazigosMult(string quadra, int[] alas, int count, bool isInfantil = false)
        {
            foreach (var ala in alas)
            {
                AddJazigos(quadra, ala.ToString("D2"), count, isInfantil);
            }
        }
        
        void AddJazigosRange(string quadra, int startAla, int endAla, int count, bool isInfantil = false)
        {
            for (int ala = startAla; ala <= endAla; ala++)
            {
                AddJazigos(quadra, ala.ToString("D2"), count, isInfantil);
            }
        }

        // ==========================================
        // QUADRA 01
        // ==========================================
        AddJazigos("01", "01", 59);
        AddJazigos("01", "02", 60);
        AddJazigos("01", "03", 49);
        AddJazigos("01", "04", 50);
        AddJazigos("01", "05", 48);
        AddJazigosMult("01", new[] { 6, 7 }, 20);
        AddJazigos("01", "08", 16);
        AddJazigosMult("01", new[] { 9, 10 }, 18);
        AddJazigos("01", "11", 37);
        AddJazigosMult("01", new[] { 12, 13, 15 }, 34);
        AddJazigos("01", "14", 35);
        AddJazigos("01", "16", 30);
        AddJazigos("01", "17", 35, variacoes: new() { { 1, new[] { "A", "B" } }, { 25, new[] { "A", "B" } }, { 30, new[] { "A", "B" } }, { 31, new[] { "A", "B" } } });
        AddJazigos("01", "18", 33, variacoes: new() { { 10, new[] { "A", "B" } } });
        AddJazigos("01", "19", 36);
        AddJazigos("01", "20", 37);
        AddJazigos("01", "21", 41);
        AddJazigos("01", "22", 45);
        AddJazigos("01", "23", 42);
        AddJazigos("01", "24", 43);
        AddJazigos("01", "25", 40);
        AddJazigos("01", "26", 39);
        AddJazigos("01", "27", 38);
        AddJazigos("01", "28", 23);
        AddJazigos("01", "29", 16);

        // ==========================================
        // QUADRA 02
        // ==========================================
        AddJazigosMult("02", new[] { 2, 3, 9, 10, 14 }, 20);
        AddJazigos("02", "04", 16);
        AddJazigos("02", "05", 21, variacoes: new() { { 12, new[] { "A" } } });
        AddJazigos("02", "06", 20, variacoes: new() { { 6, new[] { "A", "B" } } });
        AddJazigosMult("02", new[] { 7, 17 }, 19);
        AddJazigosMult("02", new[] { 8, 18 }, 21);
        AddJazigos("02", "11", 22, variacoes: new() { { 5, new[] { "A", "B" } } });
        AddJazigosMult("02", new[] { 12, 15, 16, 21 }, 18);
        AddJazigos("02", "13", 21, variacoes: new() { { 11, new[] { "A", "B" } } });
        AddJazigos("02", "19", 17);
        AddJazigosMult("02", new[] { 20, 25 }, 25);
        AddJazigosMult("02", new[] { 22, 26, 28 }, 23);
        AddJazigos("02", "23", 24);
        AddJazigos("02", "24", 25, variacoes: new() { { 20, new[] { "A", "B", "C" } } });
        AddJazigos("02", "27", 22);
        AddJazigos("02", "29", 25);
        AddJazigos("02", "30", 17);
        AddJazigos("02", "31", 3);

        // ==========================================
        // QUADRA 03
        // ==========================================
        AddJazigosRange("03", 1, 16, 32);
        AddJazigos("03", "17", 50);

        // ==========================================
        // QUADRA 03 INFANTIS
        // ==========================================
        AddJazigosRange("03 Infantis", 1, 2, 48, isInfantil: true);
        AddJazigosRange("03 Infantis", 3, 4, 68, isInfantil: true);

        // ==========================================
        // QUADRA 04
        // ==========================================
        AddJazigosRange("04", 1, 6, 16);

        // ==========================================
        // QUADRA COLETIVO
        // ==========================================
        AddJazigos("Coletivo", "00", 8);

        // ==========================================
        // QUADRA INFANTIS
        // ==========================================
        AddJazigos("Infantis", "01", 300, isInfantil: true);
        AddJazigos("Infantis", "02", 100, isInfantil: true);

        // ==========================================
        // DEMAIS QUADRAS
        // ==========================================
        AddJazigos("Provisória", "01", 100);
        AddJazigos("Novo Paraná", "01", 50);
        AddJazigos("Vila II", "01", 100);
        AddJazigos("Bela Vista", "01", 20);
        AddJazigos("Muriçoca", "01", 20);

        foreach (var (quadra, ala, qtd) in QuadrasGavetasParticulares)
            AddJazigos(quadra, ala, qtd);


        // Salvar Jazigos em Lotes
        int chunkSize = 500;
        for (int i = 0; i < jazigosParaInserir.Count; i += chunkSize)
        {
            context.Jazigos.AddRange(jazigosParaInserir.Skip(i).Take(chunkSize));
            await context.SaveChangesAsync();
        }

        // ==========================================
        // GAVETAS PÚBLICAS (Rotativos e Permanentes)
        // ==========================================
        var gavetasParaInserir = new List<GavetaPublica>();

        void AddGavetas(string quadra, string setor, int count)
        {
            for (int i = 1; i <= count; i++)
            {
                gavetasParaInserir.Add(new GavetaPublica
                {
                    Quadra = quadra,
                    Setor = setor,
                    Lote = i.ToString("D3"),
                    NumeroGaveta = i.ToString("D3"),
                    Ocupada = false
                });
            }
        }

        // Rotativos
        AddGavetas("05.07 Gaveta Pública", "01", 256);
        AddGavetas("Jazigo Rotativo Público QD 17", "01", 200);
        AddGavetas("Jazigo Rotativo Público QD 18", "01", 208);
        AddGavetas("Jazigo Temporário Público QD 05", "01", 256);

        // Permanentes
        AddGavetas("Gaveta Infantil Q 01 Ala 12", "INF", 300);
        AddGavetas("Santo Antônio", "01", 100);

        for (int i = 0; i < gavetasParaInserir.Count; i += chunkSize)
        {
            context.GavetasPublicas.AddRange(gavetasParaInserir.Skip(i).Take(chunkSize));
            await context.SaveChangesAsync();
        }

        // ==========================================
        // OSSUÁRIOS
        // ==========================================
        var ossuariosParaInserir = new List<Ossuario>();
        
        // Público I: Gavetas 01 a 50
        for (int i = 1; i <= 50; i++)
        {
            ossuariosParaInserir.Add(new Ossuario
            {
                Identificador = $"OSS-PUB-{i:D3}",
                Quadra = "Público I",
                Ala = "01",
                NumeroLote = i.ToString("D3"),
                Tipo = TipoOssuario.Geral,
                Capacidade = 10 
            });
        }
        
        context.Ossuarios.AddRange(ossuariosParaInserir);
        await context.SaveChangesAsync();
    }
}
