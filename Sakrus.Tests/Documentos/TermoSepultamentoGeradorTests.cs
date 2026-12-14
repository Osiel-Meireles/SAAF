using Microsoft.EntityFrameworkCore;
using System.Text;
using Sakrus.Core.Entities;
using Sakrus.Services.Documentos;

namespace Sakrus.Tests.Documentos;

public class TermoSepultamentoGeradorTests
{
    private static async Task<(TestDbContextFactory factory, int atendimentoId, ConfiguracaoInstitucional instituicao)> CriarBaseAsync(bool comEmpresa = true, bool vinculaGaveta = true,
        bool comFuneraria = true, string nomeCemiterio = "Bela Vista")
    {
        var factory = new TestDbContextFactory("termo-sepultamento-" + Guid.NewGuid());
        using var db = factory.CreateDbContext();

        var cemiterio = new Cemiterio { Nome = nomeCemiterio };
        db.Funerarias.Add(new Funeraria { Nome = "HPF SERVICE LTDA", EhExecutora = true, Ativo = true });
        var classificacao = new ClassificacaoEspaco { Nome = "Tipo A", Natureza = NaturezaEspaco.Gaveta };
        var responsavel = new Responsavel
        {
            Nome = "João da Silva",
            CPF = "12345678901",
            RG = "1234567",
            OrgaoEmissor = "SSP/BA",
            Telefone = "77999999999",
            Endereco = "Rua A",
            Numero = "10",
            Bairro = "Centro",
            Municipio = "Vitória da Conquista",
            Uf = "BA",
            Profissao = "Comerciante",
            EstadoCivil = "Casado(a)",
            Parentesco = "Filho(a)"
        };
        var falecido = new Falecido
        {
            Nome = "Maria da Silva",
            DataFalecimento = new DateTime(2026, 4, 5),
            EstadoCivil = "Casada",
            Sexo = "Feminino",
            LocalCorpo = "Hospital Municipal",
            CausaMorte = CausaMorte.Natural,
            Profissao = "Aposentada",
            Endereco = "Rua B",
            Numero = "200",
            Bairro = "Candeias",
            Municipio = "Vitória da Conquista",
            Uf = "BA"
        };
        var funeraria = new Funeraria { Nome = "Funerária X" };
        var jazigo = new Jazigo { CodigoIdentificador = "J1", Quadra = "3", Ala = "A", NumeroLote = "12", Cemiterio = cemiterio };
        var gaveta = new Gaveta { Jazigo = jazigo, Numero = "02", ClassificacaoEspaco = classificacao };
        if (vinculaGaveta)
        {
            gaveta.Falecido = falecido;
            gaveta.DataSepultamento = new DateTime(2026, 4, 8);
        }
        var atendimento = new Atendimento
        {
            Responsavel = responsavel,
            Falecido = falecido,
            Funeraria = comFuneraria ? funeraria : null,
            EmpresaExecutora = comEmpresa ? funeraria : null,
            DataSepultamento = new DateTime(2026, 4, 8),
            HorarioSepultamento = new TimeSpan(10, 30, 0),
            LocalFalecimento = "Hospital Municipal",
            NumeroDeclaracaoObito = "DO-12345",
            GrauParentesco = "Filho(a)",
            LiberacaoMunicipal = true,
            TipoAtendimento = TipoAtendimentoFunerario.Particular
        };
        db.AddRange(atendimento, gaveta);
        await db.SaveChangesAsync();

        return (factory, atendimento.Id, new ConfiguracaoInstitucional());
    }

    private static ContextoEmissao CriarContexto(int atendimentoId, ConfiguracaoInstitucional instituicao)
        => new(atendimentoId, new CamposValores(), instituicao, null, new DateTime(2026, 4, 8, 10, 0, 0));

    private static int ContarPaginas(byte[] pdf)
    {
        var ascii = Encoding.ASCII.GetString(pdf);
        int count = 0;
        int idx = 0;
        while ((idx = ascii.IndexOf("/Type /Page", idx, StringComparison.Ordinal)) >= 0)
        {
            int after = idx + "/Type /Page".Length;
            if (after >= ascii.Length || ascii[after] != 's')
                count++;
            idx = after;
        }
        return count == 0 ? 1 : count;
    }

    [Fact]
    public async Task GeraPdf_Valido()
    {
        var (factory, atendimentoId, instituicao) = await CriarBaseAsync();
        var gerador = new TermoSepultamentoGerador(factory);

        var pdf = await gerador.GerarAsync(CriarContexto(atendimentoId, instituicao));

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(1, ContarPaginas(pdf));
    }

    [Fact]
    public async Task GavetaPublica_GeraPdfComDeclaracao()
    {
        var (factory, atendimentoId, instituicao) = await CriarBaseAsync();

        using (var db = factory.CreateDbContext())
        {
            var falecidoId = db.Atendimentos.Where(a => a.Id == atendimentoId).Select(a => a.FalecidoId).First();
            db.GavetasPublicas.Add(new GavetaPublica
            {
                Setor = "Setor A",
                Quadra = "1",
                Ala = "A",
                Lote = "10",
                NumeroGaveta = "05",
                Ocupada = true,
                FalecidoId = falecidoId,
                DataOcupacao = new DateTime(2026, 4, 8),
                Cemiterio = new Cemiterio { Nome = "Cemitério Público", Municipio = "Luís Eduardo Magalhães" }
            });
            await db.SaveChangesAsync();
        }

        var gerador = new TermoSepultamentoGerador(factory);
        var pdf = await gerador.GerarAsync(CriarContexto(atendimentoId, instituicao));

        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(1, ContarPaginas(pdf));
    }

    private static async Task<Funeraria> ResolverEmpresaAsync(TestDbContextFactory factory, int atendimentoId)
    {
        using var db = factory.CreateDbContext();
        var atendimento = await db.Atendimentos
            .Include(a => a.Falecido)
            .FirstAsync(a => a.Id == atendimentoId);
        var (_, empresa, _) = await SepultamentoComum.ResolverDadosSepultamentoAsync(
            factory, db, CriarContexto(atendimentoId, new ConfiguracaoInstitucional()), atendimento);
        return empresa;
    }

    [Fact]
    public async Task SemEmpresaExecutora_ForaDoJardimDaSaudade_UsaFunerariaDoAtendimento()
    {
        var (factory, atendimentoId, _) = await CriarBaseAsync(comEmpresa: false);

        var empresa = await ResolverEmpresaAsync(factory, atendimentoId);

        Assert.Equal("Funerária X", empresa.Nome);
    }

    [Fact]
    public async Task SemEmpresaExecutora_NoJardimDaSaudade_UsaExecutoraContratada()
    {
        var (factory, atendimentoId, _) = await CriarBaseAsync(
            comEmpresa: false, nomeCemiterio: "CEMITÉRIO MUNICIPAL JARDIM DA SAUDADE");

        var empresa = await ResolverEmpresaAsync(factory, atendimentoId);

        Assert.Equal("HPF SERVICE LTDA", empresa.Nome);
    }

    [Fact]
    public async Task SemEmpresaExecutoraNemFuneraria_Bloqueia()
    {
        var (factory, atendimentoId, instituicao) = await CriarBaseAsync(comEmpresa: false, comFuneraria: false);
        var gerador = new TermoSepultamentoGerador(factory);

        var ex = await Assert.ThrowsAsync<DocumentoBloqueadoException>(
            () => gerador.GerarAsync(CriarContexto(atendimentoId, instituicao)));

        Assert.Contains("empresa executora", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SemLocalSepultamento_Bloqueia()
    {
        var (factory, atendimentoId, instituicao) = await CriarBaseAsync(vinculaGaveta: false);
        var gerador = new TermoSepultamentoGerador(factory);

        var ex = await Assert.ThrowsAsync<DocumentoBloqueadoException>(
            () => gerador.GerarAsync(CriarContexto(atendimentoId, instituicao)));

        Assert.Contains("local de sepultamento", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AtendimentoInexistente_Bloqueia()
    {
        var factory = new TestDbContextFactory("termo-sepultamento-" + Guid.NewGuid());
        var gerador = new TermoSepultamentoGerador(factory);

        var ex = await Assert.ThrowsAsync<DocumentoBloqueadoException>(
            () => gerador.GerarAsync(CriarContexto(999, new ConfiguracaoInstitucional())));

        Assert.Contains("Atendimento", ex.Message);
    }

    [Fact]
    public async Task Qualificacao_PreencheCamposEnderecoEParentesco()
    {
        var (factory, atendimentoId, _) = await CriarBaseAsync();
        using var db = factory.CreateDbContext();

        var atendimento = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync(db.Atendimentos, a => a.Id == atendimentoId);
        var resp = await DadosComuns.ResponsavelAsync(db, atendimento.ResponsavelId, atendimento.GrauParentesco);
        var fal = await DadosComuns.FalecidoAsync(db, atendimento.FalecidoId);

        Assert.Equal("10", resp.Numero);
        Assert.Equal("Centro", resp.Bairro);
        Assert.Equal("Vitória da Conquista/BA", resp.MunicipioUf);
        Assert.Equal("Filho(a)", resp.Parentesco);
        Assert.Equal("Casado(a)", resp.EstadoCivil);

        Assert.Equal("200", fal.Numero);
        Assert.Equal("Candeias", fal.Bairro);
        Assert.Equal("Vitória da Conquista/BA", fal.MunicipioUf);
        Assert.Equal("Aposentada", fal.Profissao);
        Assert.Equal("Feminino", fal.Sexo);
        Assert.Equal("Casada", fal.EstadoCivil);
    }
}
