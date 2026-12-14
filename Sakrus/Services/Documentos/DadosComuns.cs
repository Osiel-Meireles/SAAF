using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Infrastructure.Data;

namespace Sakrus.Services.Documentos;

public record PessoaQualificacao(
    string Nome,
    string? Cpf,
    string? Rg,
    string? OrgaoEmissor,
    string? Telefone,
    string? Endereco,
    string? Profissao,
    string? EstadoCivil,
    string? Parentesco,
    string? Numero = null,
    string? Bairro = null,
    string? MunicipioUf = null)
{
    /// <summary>Endereço completo: logradouro, número, bairro e município/UF.</summary>
    public string? EnderecoCompleto => DadosComuns.FormatarEndereco(Endereco, Numero, Bairro, MunicipioUf);
}

public record FalecidoQualificacao(
    string Nome,
    string? EstadoCivil,
    string? Sexo,
    int? Idade,
    string? Profissao,
    string? Endereco,
    string? LocalObito,
    string? LocalCorpo,
    DateTime? DataObito,
    string? NumeroDeclaracaoObito,
    string? NomePai,
    string? NomeMae,
    string? Naturalidade,
    string? CausaObito,
    string? Cartorio,
    string? MunicipioCartorio,
    string? MatriculaObito,
    DateTime? DataSepultamento,
    string? Numero = null,
    string? Bairro = null,
    string? MunicipioUf = null);

public record LocalCemiterial(
    string Tipo,
    int Id,
    string Cemiterio,
    string? Municipio,
    string? Quadra,
    string? Ala,
    string? Lote,
    string? Gaveta,
    string? Classificacao,
    DateTime? DataSepultamento);

public static class DadosComuns
{
    public static async Task<(Falecido Falecido, Atendimento? Atendimento, Responsavel? Responsavel, string LocalAtual)> ResolverFalecidoEOrigemAsync(ApplicationDbContext db, int entidadeId)
    {
        Falecido? falecido = await db.Falecidos
            .Include(f => f.Jazigo).ThenInclude(j => j.Cemiterio)
            .Include(f => f.Jazigo).ThenInclude(j => j.ClassificacaoEspaco)
            .FirstOrDefaultAsync(f => f.Id == entidadeId);

        Atendimento? atendimento = null;
        if (falecido != null)
        {
            atendimento = await db.Atendimentos
                .Include(a => a.Responsavel)
                .Include(a => a.Funeraria)
                .Include(a => a.EmpresaExecutora)
                .FirstOrDefaultAsync(a => a.FalecidoId == falecido.Id);
        }
        else
        {
            atendimento = await db.Atendimentos
                .Include(a => a.Responsavel)
                .Include(a => a.Funeraria)
                .Include(a => a.EmpresaExecutora)
                .Include(a => a.Falecido).ThenInclude(f => f.Jazigo).ThenInclude(j => j.Cemiterio)
                .Include(a => a.Falecido).ThenInclude(f => f.Jazigo).ThenInclude(j => j.ClassificacaoEspaco)
                .FirstOrDefaultAsync(a => a.Id == entidadeId);
            falecido = atendimento?.Falecido;
        }

        if (falecido == null)
            throw new DocumentoBloqueadoException("Falecido não encontrado");

        string localAtual = "Local não identificado";
        if (falecido.Jazigo != null)
        {
            var gaveta = await db.Gavetas.FirstOrDefaultAsync(g => g.FalecidoId == falecido.Id);
            localAtual = FormatarLocalJazigo(falecido.Jazigo, gaveta?.Numero);
        }
        else
        {
            var gavetaPublica = await db.GavetasPublicas.FirstOrDefaultAsync(g => g.FalecidoId == falecido.Id);
            if (gavetaPublica != null)
            {
                localAtual = $"Gaveta Pública nº {gavetaPublica.NumeroGaveta} (Quadra {gavetaPublica.Quadra}, Lote {gavetaPublica.Lote})";
            }
        }

        Responsavel? responsavel = atendimento?.Responsavel;

        return (falecido, atendimento, responsavel, localAtual);
    }

    public static async Task<PessoaQualificacao> ResponsavelAsync(ApplicationDbContext db, int responsavelId, string? parentesco = null)
    {
        var responsavel = await db.Responsaveis.FindAsync(responsavelId);
        if (responsavel == null)
            throw new DocumentoBloqueadoException("Responsável não encontrado");

        return new PessoaQualificacao(
            responsavel.Nome,
            FormatarCpf(responsavel.CPF),
            string.IsNullOrWhiteSpace(responsavel.RG) ? null : responsavel.RG,
            string.IsNullOrWhiteSpace(responsavel.OrgaoEmissor) ? null : responsavel.OrgaoEmissor,
            string.IsNullOrWhiteSpace(responsavel.Telefone) ? null : responsavel.Telefone,
            string.IsNullOrWhiteSpace(responsavel.Endereco) ? null : responsavel.Endereco,
            string.IsNullOrWhiteSpace(responsavel.Profissao) ? null : responsavel.Profissao,
            string.IsNullOrWhiteSpace(responsavel.EstadoCivil) ? null : responsavel.EstadoCivil,
            parentesco ?? (string.IsNullOrWhiteSpace(responsavel.Parentesco) ? null : responsavel.Parentesco),
            string.IsNullOrWhiteSpace(responsavel.Numero) ? null : responsavel.Numero,
            string.IsNullOrWhiteSpace(responsavel.Bairro) ? null : responsavel.Bairro,
            string.IsNullOrWhiteSpace(responsavel.MunicipioUf) ? null : responsavel.MunicipioUf);
    }

    public static async Task<FalecidoQualificacao> FalecidoAsync(ApplicationDbContext db, int falecidoId)
    {
        var falecido = await db.Falecidos.FindAsync(falecidoId);
        if (falecido == null)
            throw new DocumentoBloqueadoException("Falecido não encontrado");

        return new FalecidoQualificacao(
            falecido.Nome,
            string.IsNullOrWhiteSpace(falecido.EstadoCivil) ? null : falecido.EstadoCivil,
            string.IsNullOrWhiteSpace(falecido.Sexo) ? null : falecido.Sexo,
            falecido.Idade,
            string.IsNullOrWhiteSpace(falecido.Profissao) ? null : falecido.Profissao,
            string.IsNullOrWhiteSpace(falecido.Endereco) ? null : falecido.Endereco,
            null,
            string.IsNullOrWhiteSpace(falecido.LocalCorpo) ? null : falecido.LocalCorpo,
            falecido.DataFalecimento,
            null,
            string.IsNullOrWhiteSpace(falecido.NomePai) ? null : falecido.NomePai,
            string.IsNullOrWhiteSpace(falecido.NomeMae) ? null : falecido.NomeMae,
            string.IsNullOrWhiteSpace(falecido.Naturalidade) ? null : falecido.Naturalidade,
            CausaMorteTexto(falecido.CausaMorte, falecido.CausaMorteDescricao),
            string.IsNullOrWhiteSpace(falecido.CartorioRegistro) ? null : falecido.CartorioRegistro,
            string.IsNullOrWhiteSpace(falecido.MunicipioCartorio) ? null : falecido.MunicipioCartorio,
            string.IsNullOrWhiteSpace(falecido.MatriculaObito) ? null : falecido.MatriculaObito,
            falecido.DataSepultamento,
            string.IsNullOrWhiteSpace(falecido.Numero) ? null : falecido.Numero,
            string.IsNullOrWhiteSpace(falecido.Bairro) ? null : falecido.Bairro,
            string.IsNullOrWhiteSpace(falecido.MunicipioUf) ? null : falecido.MunicipioUf);
    }

    public static async Task<Jazigo> JazigoCompletoAsync(ApplicationDbContext db, int id)
    {
        var jazigo = await db.Jazigos
            .Include(j => j.Cemiterio)
            .Include(j => j.ClassificacaoEspaco)
            .Include(j => j.ModeloJazigo)
            .Include(j => j.Gavetas).ThenInclude(g => g.Falecido)
            .Include(j => j.Proprietarios).ThenInclude(p => p.Responsavel)
            .Include(j => j.Falecidos)
            .FirstOrDefaultAsync(j => j.Id == id);

        if (jazigo == null)
            throw new DocumentoBloqueadoException("Jazigo não encontrado");

        return jazigo;
    }

    public static JazigoProprietario? TitularAtivo(Jazigo jazigo)
        => jazigo.Proprietarios.FirstOrDefault(p => p.Ativo && p.TipoVinculo == TipoVinculoJazigo.Titular);

    public static PessoaQualificacao Qualificacao(JazigoProprietario? vinculo)
        => vinculo?.Responsavel == null
            ? new PessoaQualificacao(string.Empty, null, null, null, null, null, null, null, null)
            : new PessoaQualificacao(
                vinculo.Responsavel.Nome,
                FormatarCpf(vinculo.Responsavel.CPF),
                string.IsNullOrWhiteSpace(vinculo.Responsavel.RG) ? null : vinculo.Responsavel.RG,
                string.IsNullOrWhiteSpace(vinculo.Responsavel.OrgaoEmissor) ? null : vinculo.Responsavel.OrgaoEmissor,
                string.IsNullOrWhiteSpace(vinculo.Responsavel.Telefone) ? null : vinculo.Responsavel.Telefone,
                string.IsNullOrWhiteSpace(vinculo.Responsavel.Endereco) ? null : vinculo.Responsavel.Endereco,
                string.IsNullOrWhiteSpace(vinculo.Responsavel.Profissao) ? null : vinculo.Responsavel.Profissao,
                string.IsNullOrWhiteSpace(vinculo.Responsavel.EstadoCivil) ? null : vinculo.Responsavel.EstadoCivil,
                TipoVinculoTexto(vinculo.TipoVinculo),
                string.IsNullOrWhiteSpace(vinculo.Responsavel.Numero) ? null : vinculo.Responsavel.Numero,
                string.IsNullOrWhiteSpace(vinculo.Responsavel.Bairro) ? null : vinculo.Responsavel.Bairro,
                string.IsNullOrWhiteSpace(vinculo.Responsavel.MunicipioUf) ? null : vinculo.Responsavel.MunicipioUf);

    public static string TipoVinculoTexto(TipoVinculoJazigo tipo)
        => tipo switch
        {
            TipoVinculoJazigo.Titular => "Titular",
            TipoVinculoJazigo.CoUsuario => "Co-usuário",
            TipoVinculoJazigo.Beneficiario => "Beneficiário",
            TipoVinculoJazigo.Herdeiro => "Herdeiro",
            _ => tipo.ToString()
        };

    public static string FormatarLocalJazigo(Jazigo jazigo, string? gaveta = null)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(jazigo.Cemiterio?.Nome))
            partes.Add(jazigo.Cemiterio.Nome);
        if (!string.IsNullOrWhiteSpace(jazigo.Quadra))
            partes.Add($"Quadra {jazigo.Quadra}");
        if (!string.IsNullOrWhiteSpace(jazigo.Ala))
            partes.Add($"Ala {jazigo.Ala}");
        if (!string.IsNullOrWhiteSpace(jazigo.NumeroLote))
            partes.Add($"Lote {jazigo.NumeroLote}");
        if (!string.IsNullOrWhiteSpace(gaveta))
            partes.Add($"Gaveta {gaveta}");
        if (!string.IsNullOrWhiteSpace(jazigo.ClassificacaoEspaco?.Nome))
            partes.Add($"({jazigo.ClassificacaoEspaco.Nome})");

        return partes.Count > 0 ? string.Join(" / ", partes) : "—";
    }

    public static string FormatarMoeda(decimal valor)
        => valor.ToString("C", CultureInfoPtBr);

    public static string FormatarArea(decimal? areaM2)
        => areaM2.HasValue ? $"{areaM2.Value.ToString("0.##", CultureInfoPtBr)} m²" : "—";

    public static string FormatarData(DateTime? data)
        => data?.ToString("dd/MM/yyyy", CultureInfoPtBr) ?? "—";

    private static readonly System.Globalization.CultureInfo CultureInfoPtBr = new("pt-BR");

    public static async Task<Atendimento> AtendimentoCompletoAsync(ApplicationDbContext db, int id)
    {
        var atendimento = await db.Atendimentos
            .Include(a => a.Responsavel)
            .Include(a => a.Falecido)
            .Include(a => a.Funeraria)
            .Include(a => a.EmpresaExecutora)
            .Include(a => a.ServicosAuxilio).ThenInclude(s => s.ServicoAuxilio)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (atendimento == null)
            throw new DocumentoBloqueadoException("Atendimento não encontrado");

        return atendimento;
    }

    /// <summary>
    /// Monta o endereço completo ("Rua X, nº 10, Bairro Y, Município/UF"), omitindo as partes vazias.
    /// </summary>
    public static string? FormatarEndereco(string? logradouro, string? numero, string? bairro, string? municipioUf)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(logradouro)) partes.Add(logradouro.Trim());
        if (!string.IsNullOrWhiteSpace(numero)) partes.Add($"nº {numero.Trim()}");
        if (!string.IsNullOrWhiteSpace(bairro)) partes.Add(bairro.Trim());
        if (!string.IsNullOrWhiteSpace(municipioUf)) partes.Add(municipioUf.Trim());
        return partes.Count == 0 ? null : string.Join(", ", partes);
    }

    public static string FormatarCpf(string? cpf)
    {
        if (string.IsNullOrWhiteSpace(cpf))
            return string.Empty;

        var digitos = new string(cpf.Where(char.IsDigit).ToArray());
        if (digitos.Length != 11)
            return cpf;

        return $"{digitos[..3]}.{digitos.Substring(3, 3)}.{digitos.Substring(6, 3)}-{digitos[9..]}";
    }

    public static string CausaMorteTexto(CausaMorte causa, string? descricao = null)
    {
        if (!string.IsNullOrWhiteSpace(descricao))
            return descricao;

        return causa switch
        {
            CausaMorte.Natural => "Natural",
            CausaMorte.Acidente => "Acidente",
            CausaMorte.Homicidio => "Homicídio",
            CausaMorte.Pandemia => "Pandemia",
            CausaMorte.Desconhecida => "Desconhecida",
            _ => causa.ToString()
        };
    }

    public static string TipoAtendimentoTexto(TipoAtendimentoFunerario tipo)
        => tipo switch
        {
            TipoAtendimentoFunerario.Particular => "Particular",
            TipoAtendimentoFunerario.AuxilioFuneral => "Auxílio Funeral",
            TipoAtendimentoFunerario.Assistencia => "Assistência",
            TipoAtendimentoFunerario.Associado => "Associado",
            TipoAtendimentoFunerario.PlanoFuneral => "Plano Funeral",
            _ => tipo.ToString()
        };
}
