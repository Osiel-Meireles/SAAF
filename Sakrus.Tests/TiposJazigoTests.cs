using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Infrastructure.Data;
using Sakrus.Services.Documentos;

namespace Sakrus.Tests;

public class TiposJazigoTests
{
    private static ApplicationDbContext CriarContexto(string nome)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(nome)
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task SeedTiposJazigoERevestimentoAsync_EIdempotente()
    {
        var nome = Guid.NewGuid().ToString();
        using var db = CriarContexto(nome);

        await DataSeeder.SeedTiposJazigoERevestimentoAsync(db);
        await DataSeeder.SeedTiposJazigoERevestimentoAsync(db);

        Assert.Equal(18, await db.ModelosJazigos.CountAsync());
        Assert.Equal(3, await db.TiposRevestimento.CountAsync());
        Assert.Equal(18, await db.ModelosJazigos.Select(m => m.Nome).Distinct().CountAsync());
        Assert.Equal(3, await db.TiposRevestimento.Select(t => t.Nome).Distinct().CountAsync());
    }

    [Fact]
    public async Task ObterValorManutencaoAsync_PrevaleceValorDoModelo()
    {
        var nome = Guid.NewGuid().ToString();
        using var db = CriarContexto(nome);

        var modelo = new ModeloJazigo { Nome = "Modelo", ValorManutencaoAnual = 100m };
        var revestimento = new TipoRevestimento { Nome = "Revestimento", ValorManutencaoAnual = 50m };
        db.ModelosJazigos.Add(modelo);
        db.TiposRevestimento.Add(revestimento);
        db.ConfiguracoesFinanceiras.Add(new ConfiguracaoFinanceira { TaxaManutencaoBase = 10m, DataUltimaAtualizacao = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var jazigo = new Jazigo
        {
            CodigoIdentificador = "JAZ-1",
            ModeloJazigoId = modelo.Id,
            TipoRevestimentoId = revestimento.Id
        };
        db.Jazigos.Add(jazigo);
        await db.SaveChangesAsync();

        var valor = await FinanceiroJazigoComum.ObterValorManutencaoAsync(db, jazigo);

        Assert.Equal(100m, valor);
    }

    [Fact]
    public async Task ObterValorManutencaoAsync_UsaRevestimentoQuandoModeloSemValor()
    {
        var nome = Guid.NewGuid().ToString();
        using var db = CriarContexto(nome);

        var modelo = new ModeloJazigo { Nome = "Modelo", ValorManutencaoAnual = 0m };
        var revestimento = new TipoRevestimento { Nome = "Revestimento", ValorManutencaoAnual = 50m };
        db.ModelosJazigos.Add(modelo);
        db.TiposRevestimento.Add(revestimento);
        db.ConfiguracoesFinanceiras.Add(new ConfiguracaoFinanceira { TaxaManutencaoBase = 10m, DataUltimaAtualizacao = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var jazigo = new Jazigo
        {
            CodigoIdentificador = "JAZ-2",
            ModeloJazigoId = modelo.Id,
            TipoRevestimentoId = revestimento.Id
        };
        db.Jazigos.Add(jazigo);
        await db.SaveChangesAsync();

        var valor = await FinanceiroJazigoComum.ObterValorManutencaoAsync(db, jazigo);

        Assert.Equal(50m, valor);
    }

    [Fact]
    public async Task ObterValorManutencaoAsync_UsaConfiguracaoBaseSemValores()
    {
        var nome = Guid.NewGuid().ToString();
        using var db = CriarContexto(nome);

        var modelo = new ModeloJazigo { Nome = "Modelo", ValorManutencaoAnual = 0m };
        db.ModelosJazigos.Add(modelo);
        db.ConfiguracoesFinanceiras.Add(new ConfiguracaoFinanceira { TaxaManutencaoBase = 10m, DataUltimaAtualizacao = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var jazigo = new Jazigo
        {
            CodigoIdentificador = "JAZ-3",
            ModeloJazigoId = modelo.Id
        };
        db.Jazigos.Add(jazigo);
        await db.SaveChangesAsync();

        var valor = await FinanceiroJazigoComum.ObterValorManutencaoAsync(db, jazigo);

        Assert.Equal(10m, valor);
    }
}
