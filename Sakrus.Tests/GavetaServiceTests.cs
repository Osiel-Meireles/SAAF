using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Core.Enums;
using Sakrus.Core.Helpers;
using Sakrus.Infrastructure.Data;
using Sakrus.Services;
using Xunit;

namespace Sakrus.Tests;

public class GavetaServiceTests
{
    private static ApplicationDbContext CriarContexto(string nome)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(nome)
            .Options;

        return new ApplicationDbContext(options);
    }

    private static async Task<Jazigo> CriarJazigoAsync(ApplicationDbContext db, int? gavetas, int? ossuario = null)
    {
        var jazigo = new Jazigo
        {
            CodigoIdentificador = "JZ-01",
            ModeloJazigoId = 1,
            QuantidadeGavetas = gavetas,
            QuantidadeGavetasOssuario = ossuario
        };

        db.Jazigos.Add(jazigo);
        await db.SaveChangesAsync();

        return jazigo;
    }

    [Fact]
    public async Task Sincronizar_CriaGavetasNumeradas_EhIdempotente()
    {
        using var db = CriarContexto(nameof(Sincronizar_CriaGavetasNumeradas_EhIdempotente));
        var jazigo = await CriarJazigoAsync(db, 3);

        var mensagem = await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        Assert.Null(mensagem);
        var numeros = await db.Gavetas.Where(g => g.JazigoId == jazigo.Id).Select(g => g.Numero).ToListAsync();
        Assert.Equal(new[] { "1", "2", "3" }, numeros.OrderBy(n => n, OrdenacaoNatural.Comparador));

        var segundaMensagem = await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        Assert.Null(segundaMensagem);
        Assert.Equal(3, await db.Gavetas.CountAsync(g => g.JazigoId == jazigo.Id));
    }

    [Fact]
    public async Task Sincronizar_CriaGavetasOssuario()
    {
        using var db = CriarContexto(nameof(Sincronizar_CriaGavetasOssuario));
        var jazigo = await CriarJazigoAsync(db, null, 2);

        var mensagem = await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        Assert.Null(mensagem);
        var numeros = await db.Gavetas.Where(g => g.JazigoId == jazigo.Id).Select(g => g.Numero).ToListAsync();
        Assert.Equal(new[] { "O1", "O2" }, numeros.OrderBy(n => n, OrdenacaoNatural.Comparador));
    }

    [Fact]
    public async Task Sincronizar_ReducaoComGavetaOcupada_RetornaErro()
    {
        using var db = CriarContexto(nameof(Sincronizar_ReducaoComGavetaOcupada_RetornaErro));
        var jazigo = await CriarJazigoAsync(db, 3);
        await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        var gaveta3 = await db.Gavetas.FirstAsync(g => g.JazigoId == jazigo.Id && g.Numero == "3");
        gaveta3.FalecidoId = 1;
        gaveta3.DataSepultamento = DateTime.UtcNow.AddYears(-1);
        jazigo.QuantidadeGavetas = 2;
        await db.SaveChangesAsync();

        var mensagem = await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        Assert.NotNull(mensagem);
        Assert.Contains("gaveta 3", mensagem);
        Assert.Equal(3, await db.Gavetas.CountAsync(g => g.JazigoId == jazigo.Id));
    }

    [Fact]
    public async Task Sincronizar_ReducaoComGavetaVazia_RemoveGaveta()
    {
        using var db = CriarContexto(nameof(Sincronizar_ReducaoComGavetaVazia_RemoveGaveta));
        var jazigo = await CriarJazigoAsync(db, 3);
        await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        jazigo.QuantidadeGavetas = 2;
        await db.SaveChangesAsync();

        var mensagem = await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        Assert.Null(mensagem);
        var numeros = await db.Gavetas.Where(g => g.JazigoId == jazigo.Id).Select(g => g.Numero).ToListAsync();
        Assert.Equal(new[] { "1", "2" }, numeros.OrderBy(n => n, OrdenacaoNatural.Comparador));
    }

    [Fact]
    public async Task Ocupado_SomenteQuandoTodasGavetasOcupadas()
    {
        using var db = CriarContexto(nameof(Ocupado_SomenteQuandoTodasGavetasOcupadas));
        var jazigo = await CriarJazigoAsync(db, 2);
        await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);

        var gavetas = await db.Gavetas.Where(g => g.JazigoId == jazigo.Id).ToListAsync();
        foreach (var gaveta in gavetas)
        {
            gaveta.FalecidoId = gaveta.Numero == "1" ? 1 : 2;
            gaveta.DataSepultamento = DateTime.UtcNow.AddYears(-1);
        }
        await db.SaveChangesAsync();

        await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);
        Assert.True(jazigo.Ocupado);

        gavetas[1].FalecidoId = null;
        gavetas[1].DataSepultamento = null;
        await db.SaveChangesAsync();

        await GavetaService.SincronizarGavetasAsync(db, jazigo.Id);
        Assert.False(jazigo.Ocupado);
    }

    [Fact]
    public void PrazoExumacao_Adulto_VenceEmCincoAnos()
    {
        var dataSepultamento = new DateTime(2020, 3, 10);
        var gaveta = new Gaveta
        {
            Id = 1,
            JazigoId = 1,
            Numero = "1",
            FalecidoId = 10,
            Falecido = new Falecido { Id = 10, DataNascimento = new DateTime(1950, 1, 1), DataFalecimento = new DateTime(2020, 3, 8) },
            DataSepultamento = dataSepultamento
        };

        Assert.False(RegrasGaveta.PrazoExumacaoVencido(gaveta, dataSepultamento.AddYears(4)));
        Assert.True(RegrasGaveta.PrazoExumacaoVencido(gaveta, dataSepultamento.AddYears(5)));
    }

    [Fact]
    public void PrazoExumacao_CriancaAteDozeAnos_VenceEmTresAnos()
    {
        var dataSepultamento = new DateTime(2020, 3, 10);
        var gaveta = new Gaveta
        {
            Id = 1,
            JazigoId = 1,
            Numero = "1",
            FalecidoId = 10,
            Falecido = new Falecido { Id = 10, DataNascimento = new DateTime(2010, 1, 1), DataFalecimento = new DateTime(2020, 3, 8) },
            DataSepultamento = dataSepultamento
        };

        Assert.False(RegrasGaveta.PrazoExumacaoVencido(gaveta, dataSepultamento.AddYears(2)));
        Assert.True(RegrasGaveta.PrazoExumacaoVencido(gaveta, dataSepultamento.AddYears(3)));
    }

    [Fact]
    public void PrazoExumacao_UsaIdadeInformadaSemDataNascimento()
    {
        var gaveta = new Gaveta
        {
            Numero = "1",
            FalecidoId = 10,
            Falecido = new Falecido { Id = 10, IdadeInformada = 8, DataFalecimento = new DateTime(2020, 3, 8) },
            DataSepultamento = new DateTime(2020, 3, 10)
        };

        Assert.Equal(new DateTime(2023, 3, 10), RegrasGaveta.DataLiberacao(gaveta));
    }

    [Fact]
    public void GavetaOcupada_ComPrazoVencido_ContinuaIndisponivelAteExumacao()
    {
        var jazigo = new Jazigo { Id = 1 };
        var gaveta = new Gaveta
        {
            Numero = "1",
            FalecidoId = 10,
            DataSepultamento = new DateTime(2010, 1, 1)
        };
        jazigo.Gavetas.Add(gaveta);

        Assert.True(RegrasGaveta.PrazoExumacaoVencido(gaveta, new DateTime(2026, 1, 1)));
        Assert.False(RegrasGaveta.EstaDisponivel(gaveta));
        Assert.True(RegrasGaveta.RecalcularOcupacao(jazigo));
        Assert.Contains("registre a exumação", RegrasGaveta.MensagemGavetaOcupada(gaveta, new DateTime(2026, 1, 1)));
    }

    [Fact]
    public async Task SincronizarGavetasExistentes_AtribuiGaveta1_EhIdempotente()
    {
        using var db = CriarContexto(nameof(SincronizarGavetasExistentes_AtribuiGaveta1_EhIdempotente));
        var jazigo = await CriarJazigoAsync(db, 2);

        var falecido = new Falecido
        {
            Nome = "Falecido Teste",
            DataFalecimento = DateTime.UtcNow.AddYears(-1),
            DataSepultamento = DateTime.UtcNow.AddYears(-1),
            Status = StatusFalecido.Sepultado,
            JazigoId = jazigo.Id
        };

        db.Falecidos.Add(falecido);
        await db.SaveChangesAsync();

        await DataSeeder.SincronizarGavetasExistentesAsync(db);

        var gaveta1 = await db.Gavetas.FirstAsync(g => g.JazigoId == jazigo.Id && g.Numero == "1");
        Assert.Equal(falecido.Id, gaveta1.FalecidoId);
        Assert.Equal(falecido.DataSepultamento, gaveta1.DataSepultamento);

        await DataSeeder.SincronizarGavetasExistentesAsync(db);

        Assert.Equal(2, await db.Gavetas.CountAsync(g => g.JazigoId == jazigo.Id));
        Assert.Equal(1, await db.Gavetas.CountAsync(g => g.FalecidoId == falecido.Id));
    }
}
