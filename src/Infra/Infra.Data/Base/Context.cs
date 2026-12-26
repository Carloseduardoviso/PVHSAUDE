using Microsoft.Data.SqlClient;
using Infra.Data.Config;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Entities;
using PVHSAUDE.Infra.Auth.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace Infra.Data.Base
{
    public class Context : DbContext
    {
        private IDbContextTransaction? _transaction;
        private readonly IAccount _account;

        public Context(DbContextOptions<Context> options, IAccount account) : base(options)
        {
            _account = account;
        }

        public DbSet<Especialidade> Especialidades { get; set; } = null!;
        public DbSet<Procedimento> Procedimentos { get; set; } = null!;
        public DbSet<CredenciadoEspecialidade> CredenciadoEspecialidades { get; set; } = null!;
        public DbSet<CredenciadoProcedimento> CredenciadoProcedimentos { get; set; } = null!;
        public DbSet<Credenciado> Credenciados { get; set; } = null!;
        public DbSet<MenuCredenciamento> MenusCredenciamento { get; set; } = null!;
        public DbSet<CredenciadoImagem> CredenciadoImagens { get; set; } = null!;
        public DbSet<Plano> Planos { get; set; } = null!;
        public DbSet<Contrato> Contratos { get; set; } = null!;
        public DbSet<Mensalidade> Mensalidades { get; set; } = null!;
        public DbSet<Pagamento> Pagamentos { get; set; } = null!;
        public DbSet<AsaasClienteVinculo> AsaasClientes { get; set; } = null!;
        public DbSet<AsaasCobrancaVinculo> AsaasCobrancas { get; set; } = null!;
        public DbSet<AsaasAssinaturaControle> AsaasAssinaturas { get; set; } = null!;
        public DbSet<AsaasParcelaControle> AsaasParcelas { get; set; } = null!;
        public DbSet<AsaasEventoWebhook> AsaasEventos { get; set; } = null!;
        public DbSet<AsaasProductionEvento> AsaasProductionEventos { get; set; } = null!;
        public DbSet<AsaasProductionFila> AsaasProductionFilas { get; set; } = null!;
        public DbSet<AsaasProductionDecisao> AsaasProductionDecisoes { get; set; } = null!;
        public DbSet<AsaasProductionLedger> AsaasProductionLedgers { get; set; } = null!;
        public DbSet<AsaasEventoRecepcao> AsaasEventosRecepcao { get; set; } = null!;
        public DbSet<AsaasEventoFila> AsaasEventosFila { get; set; } = null!;
        public DbSet<AsaasWebhookDecisaoAuditoria> AsaasWebhookDecisoesAuditoria { get; set; } = null!;
        public DbSet<MensagemWhatsAppOutbox> MensagensWhatsAppOutbox { get; set; } = null!;
        public DbSet<AsaasBaixaFinanceira> AsaasBaixas { get; set; } = null!;
        public DbSet<Desconto> Descontos { get; set; } = null!;
        public DbSet<Beneficiario> Beneficiarios { get; set; } = null!;
        public DbSet<Dependente> Dependentes { get; set; } = null!;
        public DbSet<Contato> Contatos { get; set; } = null!;
        public DbSet<IntencaoVenda> IntencoesVenda { get; set; } = null!;
        public DbSet<AcessoPublicoIntencao> AcessosPublicosIntencao { get; set; } = null!;
        public DbSet<EmailLembrete> EmailLembretes { get; set; } = null!;
        public DbSet<VerificacaoAcessoBeneficiario> VerificacoesAcessoBeneficiario { get; set; } = null!;
        public DbSet<RecuperacaoSenhaBeneficiario> RecuperacoesSenhaBeneficiario { get; set; } = null!;

        #region Configuração do Modelo

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfiguration(new CredenciadoConfig());
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(Context).Assembly);
            modelBuilder.Entity<Usuario>().Property(x => x.VersaoCredencial).HasDefaultValueSql("NEWID()");
            modelBuilder.ApplyConfiguration(new PlanoConfig());
            modelBuilder.ApplyConfiguration(new BeneficiarioConfig());
            modelBuilder.ApplyConfiguration(new DependenteConfig());

            RemovePluralizingTableNameConvention(modelBuilder);
            RemoveCascadeDeleteConventions(modelBuilder);
            modelBuilder.ApplyConfiguration(new CredenciadoImagemConfig());

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                modelBuilder.Entity(entityType.ClrType).ToTable(tb => tb.UseSqlOutputClause(false));
            }

            base.OnModelCreating(modelBuilder);
        }

        #endregion

        #region Convenções

        private static void RemovePluralizingTableNameConvention(ModelBuilder modelBuilder)
        {
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                var tableName = entityType.ClrType.Name;
                modelBuilder.Entity(entityType.ClrType).ToTable(tableName);
            }
        }

        private static void RemoveCascadeDeleteConventions(ModelBuilder modelBuilder)
        {
            foreach (var foreignKey in modelBuilder.Model.GetEntityTypes()
                .SelectMany(e => e.GetForeignKeys()))
            {
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
        #endregion

        #region AUDITORIA

        public async Task BeginTransactionAsync()
        {
            if (_transaction == null)
            {
                _transaction = await Database.BeginTransactionAsync();
            }
        }

        public async Task SaveAuditoriaAsync()
        {
            try
            {
                await SetContextInfo();
                await SaveChangesAsync();

                if (_transaction != null)
                {
                    await _transaction.CommitAsync();
                    await _transaction.DisposeAsync();
                    _transaction = null;
                }
            }
            catch (DbUpdateException ex)
            {
                foreach (var entry in ex.Entries)
                {
                    Console.WriteLine($"Entidade do tipo \"{entry.Entity.GetType().Name}\" no estado \"{entry.State}\" tem os seguintes erros de validação.");
                }
                await RollbackAsync();
                throw;
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"- Mensagem: \"{ex.Message}\", Dados: \"{ex.Data}\"");
                await RollbackAsync();
                throw;
            }
            catch (Exception ex)
            {
                await RollbackAsync();
                throw new InvalidOperationException("Erro ao confirmar a transação.", ex);
            }
        }

        public async Task RollbackAsync()
        {
            if (_transaction != null)
            {
                await _transaction.RollbackAsync();
                await _transaction.DisposeAsync();
                _transaction = null;
            }
        }

        private async Task SetContextInfo()
        {
            var usuarioId = _account.Current.IsLogado
                ? _account.Current.UsuarioId.ToString()
                : "UsuarioNaoAutenticado";

            var connection = Database.GetDbConnection();

            if (connection.State != ConnectionState.Open)
                await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = $"DECLARE @UsuarioId VARBINARY(128); SET @UsuarioId = CAST('{usuarioId}' as VARBINARY(128)); SET CONTEXT_INFO @UsuarioId;";
            command.CommandTimeout = 15;

            await command.ExecuteNonQueryAsync();
        }

        #endregion

    }
}


