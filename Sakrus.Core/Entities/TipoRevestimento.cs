using System.ComponentModel.DataAnnotations;

namespace Sakrus.Core.Entities;

public class TipoRevestimento
{
    public int Id { get; set; }

    [MaxLength(20)]
    public string? Codigo { get; set; }

    [Required]
    [MaxLength(150)]
    public string Nome { get; set; } = string.Empty;

    [Range(0, double.MaxValue)]
    public decimal ValorManutencaoAnual { get; set; }

    public bool Ativo { get; set; } = true;
}
