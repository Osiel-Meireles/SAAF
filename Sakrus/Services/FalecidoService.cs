using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Sakrus.Core.Entities;
using Sakrus.Core.Helpers;
using Sakrus.Infrastructure.Data;

namespace Sakrus.Services
{
    public class FalecidoService : IFalecidoService
    {
        private readonly IDbContextFactory<ApplicationDbContext> _dbFactory;
        private readonly IJazigoService _jazigoService;

        public FalecidoService(IDbContextFactory<ApplicationDbContext> dbFactory, IJazigoService jazigoService)
        {
            _dbFactory = dbFactory;
            _jazigoService = jazigoService;
        }

        public async Task<Falecido> RegistrarSepultamentoAsync(Falecido falecido, int? gavetaId = null)
        {
            using var _context = await _dbFactory.CreateDbContextAsync();
            using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync()
                : null;

            Jazigo? jazigo = null;
            Gaveta? gaveta = null;

            if (falecido.JazigoId.HasValue)
            {
                jazigo = await _context.Jazigos
                    .Include(j => j.Gavetas)
                    .FirstOrDefaultAsync(j => j.Id == falecido.JazigoId.Value);

                if (jazigo == null)
                    throw new InvalidOperationException("Jazigo especificado não encontrado.");

                if (jazigo.Gavetas.Count > 0 && !gavetaId.HasValue)
                    throw new InvalidOperationException("Este jazigo possui gavetas. Selecione a gaveta para o sepultamento.");

                if (jazigo.Gavetas.Count == 0 && jazigo.Ocupado)
                    throw new InvalidOperationException("Este jazigo já está ocupado. Verifique a disponibilidade antes de registrar o sepultamento.");

                if (gavetaId.HasValue)
                {
                    gaveta = jazigo.Gavetas.FirstOrDefault(g => g.Id == gavetaId.Value)
                        ?? await _context.Gavetas.FirstOrDefaultAsync(g => g.Id == gavetaId.Value);

                    if (gaveta == null)
                        throw new InvalidOperationException("Gaveta especificada não encontrada.");

                    if (RegrasGaveta.EstaOcupada(gaveta) && !RegrasGaveta.PodeReutilizar(gaveta, DateTime.UtcNow))
                    {
                        var liberacao = RegrasGaveta.DataLiberacao(gaveta);
                        throw new InvalidOperationException($"A gaveta {gaveta.Numero} está ocupada e só poderá ser reutilizada a partir de {liberacao:dd/MM/yyyy}.");
                    }

                    if (RegrasGaveta.EstaOcupada(gaveta) && gaveta.FalecidoId.HasValue)
                    {
                        var anterior = await _context.Falecidos
                            .FirstOrDefaultAsync(f => f.Id == gaveta.FalecidoId.Value);

                        if (anterior != null)
                        {
                            anterior.Status = StatusFalecido.Exumado;
                            _context.Falecidos.Update(anterior);

                            _context.ExumacoesRegistros.Add(new ExumacaoRegistro
                            {
                                FalecidoId = anterior.Id,
                                JazigoId = jazigo.Id,
                                DataAutorizacao = DateTime.UtcNow,
                                DataExecucao = DateTime.UtcNow,
                                HorarioExecucao = DateTime.UtcNow.TimeOfDay,
                                Executor = ExecutorExumacao.CemiterioMunicipal,
                                Observacoes = "Redução na mesma gaveta"
                            });
                        }
                    }
                }
                else
                {
                    // Verifica também se já não existe outro falecido ativo neste jazigo (para redundância)
                    var jaTemFalecido = await _context.Falecidos.AnyAsync(f => f.JazigoId == jazigo.Id);
                    if (jaTemFalecido && !jazigo.IsInfantil) // Jazigos infantis permitem múltiplos sepultamentos se divididos adequadamente
                    {
                        throw new InvalidOperationException("Este jazigo já contém restos mortais vinculados.");
                    }
                }
            }

            // 1. Adiciona o registro do falecido no banco
            _context.Falecidos.Add(falecido);

            // 2. Salva todas as alterações em uma única transação
            await _context.SaveChangesAsync();

            if (jazigo != null)
            {
                if (gaveta != null)
                {
                    gaveta.FalecidoId = falecido.Id;
                    gaveta.DataSepultamento = falecido.DataSepultamento;
                    _context.Gavetas.Update(gaveta);
                }

                jazigo.Ocupado = RegrasGaveta.RecalcularOcupacao(jazigo, DateTime.UtcNow);
                _context.Jazigos.Update(jazigo);

                await _context.SaveChangesAsync();
            }

            if (transaction != null) await transaction.CommitAsync();

            return falecido;
        }

        public async Task ExumarAsync(int falecidoId, ExecutorExumacao executor, string observacoes = "")
        {
            using var _context = await _dbFactory.CreateDbContextAsync();
            // Busca o falecido e seu jazigo
            var falecido = await _context.Falecidos
                .Include(f => f.Jazigo)
                .FirstOrDefaultAsync(f => f.Id == falecidoId);

            if (falecido == null)
            {
                throw new InvalidOperationException("Falecido não encontrado.");
            }

            if (falecido.Jazigo == null)
            {
                throw new InvalidOperationException("Falecido não possui jazigo vinculado.");
            }

            // Delega ao JazigoService para liberar o jazigo e registrar a exumação
            // Isso mantém a lógica centralizada e segue o SRP
            await _jazigoService.ExumarJazigoAsync(falecido.Id, falecido.JazigoId.Value, executor, observacoes);
        }
    }
}