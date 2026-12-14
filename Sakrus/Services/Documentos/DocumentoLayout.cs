using Sakrus.Core.Entities;
using System.Globalization;
using System.Text;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Sakrus.Services.Documentos;

public static class DocumentoLayout
{
    private static readonly byte[]? Brasao = CarregarAsset("brasao.png");

    /// <summary>
    /// Logo colorido da CAAFE, exibido à direita do cabeçalho em todos os documentos.
    /// Opcional: enquanto o arquivo Assets/logo-caafe.png não existir, o espaço fica em branco.
    /// </summary>
    public static readonly byte[]? LogoCaafe = CarregarAsset("logo-caafe.png");

    public static readonly byte[]? AssinaturaSAAF = CarregarAsset("assinatura-saaf.png");

    public const string LinhaEstado = "ESTADO DA BAHIA";
    public const string LinhaSecretaria = "SECRETARIA MUNICIPAL DA FAZENDA";

    private const float AlturaLogos = 50;
    private const float LarguraLogos = 64;

    static DocumentoLayout()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private static byte[]? CarregarAsset(string nome)
    {
        var caminho = Path.Combine(AppContext.BaseDirectory, "Assets", nome);
        return File.Exists(caminho) ? File.ReadAllBytes(caminho) : null;
    }

    public static byte[] Criar(ContextoEmissao ctx, string titulo, Action<ColumnDescriptor> conteudo)
    {
        var tituloNumero = ctx.Numero != null ? $"{titulo} Nº {ctx.Numero}" : titulo;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                // Margens reduzidas (sobretudo a superior) para que os documentos caibam em uma página.
                page.MarginTop(0.8f, Unit.Centimetre);
                page.MarginBottom(0.8f, Unit.Centimetre);
                page.MarginHorizontal(1.5f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(9.5f));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.ConstantItem(LarguraLogos).Height(AlturaLogos).AlignMiddle().AlignLeft().Element(c =>
                        {
                            if (Brasao != null) c.Image(Brasao).FitArea();
                        });
                        row.RelativeItem().AlignMiddle().Column(c =>
                        {
                            c.Item().AlignCenter().Text(LinhaEstado).Bold().FontSize(8);
                            c.Item().AlignCenter().Text(ctx.Instituicao.CabecalhoLinha1).Bold().FontSize(10);
                            c.Item().AlignCenter().Text(LinhaSecretaria).Bold().FontSize(8);
                            c.Item().AlignCenter().Text(ctx.Instituicao.CabecalhoLinha2).Bold().FontSize(9);
                        });
                        row.ConstantItem(LarguraLogos).Height(AlturaLogos).AlignMiddle().AlignRight().Element(c =>
                        {
                            if (LogoCaafe != null) c.Image(LogoCaafe).FitArea();
                        });
                    });
                    col.Item().PaddingTop(4).AlignCenter().Text(tituloNumero).Bold().FontSize(12);
                });

                page.Content().PaddingTop(4).Column(conteudo);

                page.Footer().AlignCenter().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(8));
                    t.Span("Página ");
                    t.CurrentPageNumber();
                    t.Span(" de ");
                    t.TotalPages();
                });
            });
        }).GeneratePdf();
    }
}

public static class DocumentoBlocos
{
    private const string CaixaVaziaSvg =
        "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 12 12'>" +
        "<rect x='0.5' y='0.5' width='11' height='11' fill='none' stroke='black' stroke-width='1'/></svg>";

    private const string CaixaMarcadaSvg =
        "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 12 12'>" +
        "<rect x='0.5' y='0.5' width='11' height='11' fill='none' stroke='black' stroke-width='1'/>" +
        "<polyline points='2.5,6.5 5,9 9.5,3' fill='none' stroke='black' stroke-width='1.5'/></svg>";

    public static void Caixa(RowDescriptor row, bool marcado)
    {
        row.ConstantItem(12).Height(12).Svg(marcado ? CaixaMarcadaSvg : CaixaVaziaSvg);
    }

    private static void Opcoes(IContainer container, params (string rotulo, bool marcado)[] itens)
    {
        container.Row(row =>
        {
            foreach (var (rotulo, marcado) in itens)
            {
                row.AutoItem().PaddingRight(10).Row(r =>
                {
                    Caixa(r, marcado);
                    r.AutoItem().PaddingLeft(4).Text(rotulo).Bold();
                });
            }
        });
    }

    public static void FaixaServicos(this ColumnDescriptor col, bool liberacao, bool capela, bool sepultamento, bool translado)
    {
        col.Item().PaddingTop(4).Element(c => Opcoes(c,
            ("LIBERAÇÃO", liberacao), ("CAPELA", capela), ("SEPULTAMENTO", sepultamento), ("TRANSLADO", translado)));
    }

    public static void TituloBloco(this ColumnDescriptor col, string titulo)
    {
        col.Item().PaddingTop(4).Border(0.5f).Background(Colors.Grey.Lighten3).Padding(2).Text(titulo).Bold();
    }

    public static void BlocoTipoAtendimento(this ColumnDescriptor col, TipoAtendimentoFunerario? tipo, string? funeraria)
    {
        col.TituloBloco("TIPO DE ATENDIMENTO E FUNERÁRIA PRESTADORA DO SERVIÇO");
        col.Item().Border(0.5f).Padding(3).Column(c =>
        {
            c.Item().Element(e => Opcoes(e,
                ("PARTICULAR", tipo == TipoAtendimentoFunerario.Particular),
                ("ASSISTÊNCIA", tipo == TipoAtendimentoFunerario.Assistencia),
                ("ASSOCIADO", tipo is TipoAtendimentoFunerario.Associado or TipoAtendimentoFunerario.PlanoFuneral),
                ("AUXÍLIO FUNERAL", tipo == TipoAtendimentoFunerario.AuxilioFuneral)));
            c.Item().PaddingTop(3).Text(t =>
            {
                t.Span("FUNERÁRIA: ").Bold();
                t.Span(funeraria ?? string.Empty);
            });
        });
    }

    public static void TabelaModelo(this ColumnDescriptor col, params (string rotulo, string? valor, int span)[][] linhas)
    {
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                for (var i = 0; i < 12; i++)
                    c.RelativeColumn();
            });

            foreach (var linha in linhas)
            {
                foreach (var (rotulo, valor, span) in linha)
                {
                    table.Cell().ColumnSpan((uint)Math.Clamp(span, 1, 12)).Border(0.5f).Padding(2).Text(t =>
                    {
                        t.Span(rotulo.ToUpperInvariant() + ": ").Bold().FontSize(9);
                        t.Span(valor ?? string.Empty);
                    });
                }
            }
        });
    }

    public static void Declaracao(this ColumnDescriptor col, string texto)
    {
        col.TituloBloco("DECLARAÇÃO");
        col.Item().Border(0.5f).Padding(4).Text(t =>
        {
            t.Span(texto);
            t.Justify();
        });
    }

    public static void FechoModelo(this ColumnDescriptor col, ContextoEmissao ctx, string rotuloEsq, string rotuloDir)
    {
        var data = ctx.DataEmissao.ToString("dd 'de' MMMM 'de' yyyy", new CultureInfo("pt-BR"));
        col.Item().PaddingTop(8).Text($"Luís Eduardo Magalhães, {data}");
        col.BlocoAssinaturas(rotuloEsq, rotuloDir);
    }

    /// <summary>
    /// Fecho com data, assinaturas do Responsável/Funerária e, abaixo, o quadro da diretoria
    /// (assinatura do Presidente do Conselho e espaço para carimbo e assinatura da Coordenação).
    /// </summary>
    public static void FechoComDiretoria(this ColumnDescriptor col, ContextoEmissao ctx, string rotuloEsq, string rotuloDir)
    {
        var data = ctx.DataEmissao.ToString("dd 'de' MMMM 'de' yyyy", new CultureInfo("pt-BR"));
        col.Item().PaddingTop(6).Text($"Luís Eduardo Magalhães, {data}");
        col.BlocoAssinaturas(rotuloEsq, rotuloDir);
        col.AssinaturasDiretoria(ctx);
    }

    /// <summary>
    /// Quadro da diretoria (modelo do Anexo 02): duas células com borda, lado a lado.
    /// À esquerda, a assinatura do Presidente do Conselho (a imagem já traz nome e cargo);
    /// à direita, espaço em branco para carimbo e assinatura da Coordenação, feitos à mão após conferência.
    /// </summary>
    public static void AssinaturasDiretoria(this ColumnDescriptor col, ContextoEmissao ctx)
    {
        col.Item().ShowEntire().PaddingTop(8).Table(table =>
        {
            table.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); });

            table.Cell().Border(0.5f).Height(AlturaQuadroDiretoria).Padding(3).AlignCenter().AlignMiddle().Element(c =>
            {
                if (DocumentoLayout.AssinaturaSAAF != null)
                    c.Image(DocumentoLayout.AssinaturaSAAF).FitArea();
                else
                    c.AlignBottom().Text(CargoPresidente).FontSize(7);
            });

            table.Cell().Border(0.5f).Height(AlturaQuadroDiretoria).Element(c => CelulaCarimboCoordenacao(c, ctx));
        });
    }

    /// <summary>
    /// Espaço para carimbo e assinatura da Coordenação da CAAFE (célula com borda, à direita),
    /// no mesmo padrão do quadro da diretoria.
    /// </summary>
    public static void AssinaturaCoordenacao(this ColumnDescriptor col, ContextoEmissao ctx)
    {
        col.Item().ShowEntire().PaddingTop(8).Row(row =>
        {
            row.RelativeItem();
            row.RelativeItem().Border(0.5f).Height(AlturaQuadroDiretoria).Element(c => CelulaCarimboCoordenacao(c, ctx));
        });
    }

    /// <summary>
    /// Assinatura isolada do Presidente do Conselho (célula com borda, à esquerda), para documentos
    /// em que ele assina em momento diferente da Coordenação (ex.: despacho de recebimento).
    /// </summary>
    public static void AssinaturaPresidenteConselho(this ColumnDescriptor col, ContextoEmissao ctx)
    {
        col.Item().ShowEntire().PaddingTop(8).Row(row =>
        {
            row.RelativeItem().Border(0.5f).Height(AlturaQuadroDiretoria).Padding(3).AlignCenter().AlignMiddle().Element(c =>
            {
                if (DocumentoLayout.AssinaturaSAAF != null)
                    c.Image(DocumentoLayout.AssinaturaSAAF).FitArea();
                else
                    c.AlignBottom().Text(CargoPresidente).FontSize(7);
            });
            row.RelativeItem();
        });
    }

    private const string CargoPresidente = "Presidente do Conselho Municipal Deliberativo dos Serviços Funerários";

    /// <summary>Altura das células do quadro: suficiente para o carimbo da Coordenação.</summary>
    private const float AlturaQuadroDiretoria = 66;

    private static string CargoCoordenador(ContextoEmissao ctx)
        => string.IsNullOrWhiteSpace(ctx.Instituicao.CargoCoordenador)
            ? "Coordenador(a) do CAAFE"
            : ctx.Instituicao.CargoCoordenador;

    private static void CelulaCarimboCoordenacao(IContainer container, ContextoEmissao ctx)
    {
        container.Padding(3).AlignBottom().AlignCenter()
            .Text($"Carimbo e assinatura — {CargoCoordenador(ctx)}").FontSize(7).FontColor(Colors.Grey.Darken1);
    }

    /// <summary>
    /// Fecho com uma única assinatura (sem a assinatura da CAAFE/Coordenação).
    /// </summary>
    public static void FechoSimples(this ColumnDescriptor col, ContextoEmissao ctx, string rotulo)
    {
        var data = ctx.DataEmissao.ToString("dd 'de' MMMM 'de' yyyy", new CultureInfo("pt-BR"));
        col.Item().PaddingTop(8).Text($"Luís Eduardo Magalhães, {data}");
        col.BlocoAssinaturas(rotulo);
    }

    public static void Secao(this ColumnDescriptor col, string titulo)
    {
        col.Item().PaddingTop(4).Background(Colors.Grey.Lighten3).Padding(2).Text(titulo).Bold();
    }

    public static void Paragrafo(this ColumnDescriptor col, string texto, bool justificado = true)
    {
        col.Item().PaddingTop(3).Text(t =>
        {
            t.Span(texto);
            if (justificado)
                t.Justify();
        });
    }

    public static void Campos(this ColumnDescriptor col, params (string rotulo, string? valor)[] itens)
    {
        if (itens.Length == 0)
            return;

        col.Item().PaddingTop(3).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn();
                c.RelativeColumn();
            });

            for (var i = 0; i < itens.Length; i += 2)
            {
                table.Cell().Padding(1.5f).Text(t =>
                {
                    t.Span($"{itens[i].rotulo}: ").SemiBold();
                    t.Span(FormatarValor(itens[i].valor));
                });

                if (i + 1 < itens.Length)
                {
                    table.Cell().Padding(1.5f).Text(t =>
                    {
                        t.Span($"{itens[i + 1].rotulo}: ").SemiBold();
                        t.Span(FormatarValor(itens[i + 1].valor));
                    });
                }
            }
        });
    }

    public static void Tabela(this ColumnDescriptor col, IReadOnlyList<string> cabecalho, IEnumerable<IReadOnlyList<string>> linhas)
    {
        col.Item().PaddingTop(3).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                for (var i = 0; i < cabecalho.Count; i++)
                    c.RelativeColumn();
            });

            table.Header(h =>
            {
                foreach (var celula in cabecalho)
                    h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(2).Text(celula).SemiBold().FontSize(8.5f);
            });

            foreach (var linha in linhas)
            {
                foreach (var celula in linha)
                    table.Cell().Border(0.5f).Padding(2).Text(celula).FontSize(8.5f);
            }
        });
    }

    public static void BlocoAssinaturas(this ColumnDescriptor col, params string[] rotulos)
    {
        if (rotulos.Length == 0)
            return;

        col.Item().ShowEntire().PaddingTop(4).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.RelativeColumn();
                c.RelativeColumn();
            });

            for (var i = 0; i < rotulos.Length; i += 2)
            {
                table.Cell().PaddingVertical(4).PaddingHorizontal(8).SlotAssinatura(rotulos[i]);

                if (i + 1 < rotulos.Length)
                    table.Cell().PaddingVertical(4).PaddingHorizontal(8).SlotAssinatura(rotulos[i + 1]);
            }
        });
    }

    private static void SlotAssinatura(this IContainer container, string rotulo)
    {
        container.Column(c =>
        {
            c.Item().Height(AlturaSlotAssinatura);
            c.Item().LineHorizontal(0.5f);
            c.Item().AlignCenter().Text(rotulo).FontSize(8.5f);
        });
    }

    /// <summary>Espaço para assinatura manual acima da linha.</summary>
    private const float AlturaSlotAssinatura = 30;

    public static void LocalEData(this ColumnDescriptor col, ContextoEmissao ctx)
    {
        var dataExtenso = ctx.DataEmissao.ToString("dd 'de' MMMM 'de' yyyy", new CultureInfo("pt-BR"));
        col.Item().PaddingTop(6).Text($"{ctx.Instituicao.MunicipioEmissao} - {ctx.Instituicao.UfEmissao}, {dataExtenso}");
    }

    private static string FormatarValor(string? valor)
        => string.IsNullOrWhiteSpace(valor) ? "—" : valor;

    public static void ListaComCaixas(this ColumnDescriptor col, IEnumerable<string> itens, bool marcado = true)
    {
        col.Item().Border(0.5f).Padding(4).Column(c =>
        {
            foreach (var item in itens)
            {
                c.Item().PaddingTop(2).Row(r =>
                {
                    Caixa(r, marcado);
                    r.AutoItem().PaddingLeft(4).Text(item);
                });
            }
        });
    }
}
