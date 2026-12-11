SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [BeneficiarioId] uniqueidentifier NULL;

ALTER TABLE [Usuario] ADD [CpfSolicitado] nvarchar(11) NULL;

EXEC(N'CREATE UNIQUE INDEX [IX_Usuario_BeneficiarioId] ON [Usuario] ([BeneficiarioId]) WHERE [BeneficiarioId] IS NOT NULL');

EXEC(N'ALTER TABLE [Usuario] ADD CONSTRAINT [FK_Usuario_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260924220025_AcessoBeneficiario', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
DROP INDEX [IX_Usuario_BeneficiarioId] ON [Usuario];

CREATE UNIQUE INDEX [IX_Usuario_BeneficiarioId_CpfSolicitado] ON [Usuario] ([BeneficiarioId], [CpfSolicitado]) WHERE [BeneficiarioId] IS NOT NULL AND [CpfSolicitado] IS NOT NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260924222937_AcessoCpfTitularDependente', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [Dependente] ADD [Email] nvarchar(254) NULL;

CREATE TABLE [EmailLembrete] (
    [Id] uniqueidentifier NOT NULL,
    [PessoaId] uniqueidentifier NOT NULL,
    [DataValidade] date NOT NULL,
    [DiasAntes] int NOT NULL,
    [Destinatario] nvarchar(254) NOT NULL,
    [Enviado] bit NOT NULL DEFAULT CAST(0 AS bit),
    [EnviadoEm] datetime2 NULL,
    CONSTRAINT [PK_EmailLembrete] PRIMARY KEY ([Id])
);

CREATE UNIQUE INDEX [IX_EmailLembrete_PessoaId_DataValidade_DiasAntes] ON [EmailLembrete] ([PessoaId], [DataValidade], [DiasAntes]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260925002320_EmailDependenteELembretes', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [VerificacaoAcessoBeneficiario] (
    [Id] uniqueidentifier NOT NULL,
    [UsuarioId] uniqueidentifier NOT NULL,
    [BeneficiarioId] uniqueidentifier NOT NULL,
    [Destinatario] nvarchar(254) NOT NULL,
    [CodigoHash] nvarchar(64) NOT NULL,
    [CriadoEmUtc] datetime2 NOT NULL,
    [ExpiraEmUtc] datetime2 NOT NULL,
    [Tentativas] int NOT NULL,
    [ConsumidoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_VerificacaoAcessoBeneficiario] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_VerificacaoAcessoBeneficiario_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_VerificacaoAcessoBeneficiario_Usuario_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [Usuario] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_VerificacaoAcessoBeneficiario_BeneficiarioId] ON [VerificacaoAcessoBeneficiario] ([BeneficiarioId]);

CREATE INDEX [IX_VerificacaoAcessoBeneficiario_UsuarioId_CriadoEmUtc] ON [VerificacaoAcessoBeneficiario] ([UsuarioId], [CriadoEmUtc]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261202205527_ConfirmacaoAcessoBeneficiario', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [VersaoCredencial] uniqueidentifier NOT NULL DEFAULT (NEWID());

CREATE TABLE [RecuperacaoSenhaBeneficiario] (
    [Id] uniqueidentifier NOT NULL,
    [UsuarioId] uniqueidentifier NOT NULL,
    [BeneficiarioId] uniqueidentifier NOT NULL,
    [Destinatario] nvarchar(254) NOT NULL,
    [CodigoHash] nvarchar(64) NOT NULL,
    [CriadoEmUtc] datetime2 NOT NULL,
    [ExpiraEmUtc] datetime2 NOT NULL,
    [Tentativas] int NOT NULL,
    [ConsumidoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_RecuperacaoSenhaBeneficiario] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_RecuperacaoSenhaBeneficiario_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RecuperacaoSenhaBeneficiario_Usuario_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [Usuario] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_RecuperacaoSenhaBeneficiario_BeneficiarioId] ON [RecuperacaoSenhaBeneficiario] ([BeneficiarioId]);

CREATE INDEX [IX_RecuperacaoSenhaBeneficiario_UsuarioId_CriadoEmUtc] ON [RecuperacaoSenhaBeneficiario] ([UsuarioId], [CriadoEmUtc]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261202212934_RecuperacaoSenhaBeneficiario', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
DECLARE @var9 nvarchar(max);
SELECT @var9 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Usuario]') AND [c].[name] = N'VersaoCredencial');
IF @var9 IS NOT NULL EXEC(N'ALTER TABLE [Usuario] DROP CONSTRAINT ' + @var9 + ';');
ALTER TABLE [Usuario] ADD DEFAULT (NEWID()) FOR [VersaoCredencial];

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261202213115_AjusteVersaoCredencial', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [CredenciadoId] uniqueidentifier NULL;

EXEC(N'CREATE INDEX [IX_Usuario_CredenciadoId] ON [Usuario] ([CredenciadoId])');

EXEC(N'ALTER TABLE [Usuario] ADD CONSTRAINT [FK_Usuario_Credenciado_CredenciadoId] FOREIGN KEY ([CredenciadoId]) REFERENCES [Credenciado] ([Id]) ON DELETE NO ACTION');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261203123555_VinculoUsuarioCredenciado', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [Contrato] (
    [Id] uniqueidentifier NOT NULL,
    [Numero] nvarchar(50) NOT NULL,
    [BeneficiarioId] uniqueidentifier NOT NULL,
    [PlanoId] uniqueidentifier NOT NULL,
    [Valor] decimal(18,2) NOT NULL,
    [Periodicidade] int NOT NULL,
    [DataContratacao] date NOT NULL,
    [DataCancelamento] date NULL,
    [PrimeiroVencimento] date NOT NULL,
    CONSTRAINT [PK_Contrato] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Contrato_Datas] CHECK ([PrimeiroVencimento] >= [DataContratacao] AND ([DataCancelamento] IS NULL OR [DataCancelamento] >= [DataContratacao])),
    CONSTRAINT [CK_Contrato_Periodicidade] CHECK ([Periodicidade] IN (0,1,2,3)),
    CONSTRAINT [CK_Contrato_Valor] CHECK ([Valor] >= 0),
    CONSTRAINT [FK_Contrato_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Contrato_Plano_PlanoId] FOREIGN KEY ([PlanoId]) REFERENCES [Plano] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [Mensalidade] (
    [Id] uniqueidentifier NOT NULL,
    [ContratoId] uniqueidentifier NOT NULL,
    [NumeroParcela] int NOT NULL,
    [Competencia] date NOT NULL,
    [DataVencimento] date NOT NULL,
    [Valor] decimal(18,2) NOT NULL,
    [DataCancelamento] date NULL,
    CONSTRAINT [PK_Mensalidade] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Mensalidade_Competencia] CHECK (DAY([Competencia]) = 1 AND YEAR([Competencia]) = YEAR([DataVencimento]) AND MONTH([Competencia]) = MONTH([DataVencimento])),
    CONSTRAINT [CK_Mensalidade_Parcela] CHECK ([NumeroParcela] >= 1),
    CONSTRAINT [CK_Mensalidade_Valor] CHECK ([Valor] >= 0),
    CONSTRAINT [FK_Mensalidade_Contrato_ContratoId] FOREIGN KEY ([ContratoId]) REFERENCES [Contrato] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [Pagamento] (
    [Id] uniqueidentifier NOT NULL,
    [MensalidadeId] uniqueidentifier NOT NULL,
    [Valor] decimal(18,2) NOT NULL,
    [DataPagamento] date NOT NULL,
    [FormaPagamento] nvarchar(50) NOT NULL,
    [Observacao] nvarchar(500) NULL,
    [RegistradoPorId] uniqueidentifier NOT NULL,
    [RegistradoEmUtc] datetime2 NOT NULL,
    [EstornadoEmUtc] datetime2 NULL,
    [EstornadoPorId] uniqueidentifier NULL,
    [MotivoEstorno] nvarchar(500) NULL,
    CONSTRAINT [PK_Pagamento] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Pagamento_Estorno] CHECK (([EstornadoEmUtc] IS NULL AND [EstornadoPorId] IS NULL AND [MotivoEstorno] IS NULL) OR ([EstornadoEmUtc] IS NOT NULL AND [EstornadoPorId] IS NOT NULL AND [MotivoEstorno] IS NOT NULL AND [EstornadoEmUtc] >= [RegistradoEmUtc])),
    CONSTRAINT [CK_Pagamento_Valor] CHECK ([Valor] > 0),
    CONSTRAINT [FK_Pagamento_Mensalidade_MensalidadeId] FOREIGN KEY ([MensalidadeId]) REFERENCES [Mensalidade] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Pagamento_Usuario_EstornadoPorId] FOREIGN KEY ([EstornadoPorId]) REFERENCES [Usuario] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Pagamento_Usuario_RegistradoPorId] FOREIGN KEY ([RegistradoPorId]) REFERENCES [Usuario] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_Contrato_BeneficiarioId] ON [Contrato] ([BeneficiarioId]);

CREATE UNIQUE INDEX [IX_Contrato_Numero] ON [Contrato] ([Numero]);

CREATE INDEX [IX_Contrato_PlanoId] ON [Contrato] ([PlanoId]);

CREATE UNIQUE INDEX [IX_Mensalidade_ContratoId_Competencia] ON [Mensalidade] ([ContratoId], [Competencia]);

CREATE UNIQUE INDEX [IX_Mensalidade_ContratoId_NumeroParcela] ON [Mensalidade] ([ContratoId], [NumeroParcela]);

CREATE INDEX [IX_Mensalidade_DataVencimento] ON [Mensalidade] ([DataVencimento]);

CREATE INDEX [IX_Pagamento_DataPagamento] ON [Pagamento] ([DataPagamento]);

CREATE INDEX [IX_Pagamento_EstornadoPorId] ON [Pagamento] ([EstornadoPorId]);

CREATE INDEX [IX_Pagamento_MensalidadeId] ON [Pagamento] ([MensalidadeId]);

CREATE INDEX [IX_Pagamento_RegistradoPorId] ON [Pagamento] ([RegistradoPorId]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261203165632_EstruturaFinanceira', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [Mensalidade] ADD [CanceladoEmUtc] datetime2 NULL;

ALTER TABLE [Mensalidade] ADD [CanceladoPorId] uniqueidentifier NULL;

ALTER TABLE [Mensalidade] ADD [MotivoCancelamento] nvarchar(500) NULL;

EXEC(N'CREATE INDEX [IX_Mensalidade_CanceladoPorId] ON [Mensalidade] ([CanceladoPorId])');

EXEC(N'ALTER TABLE [Mensalidade] ADD CONSTRAINT [FK_Mensalidade_Usuario_CanceladoPorId] FOREIGN KEY ([CanceladoPorId]) REFERENCES [Usuario] ([Id]) ON DELETE NO ACTION');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261203172719_AuditoriaCancelamentoFinanceiro', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [CriadoEmUtc] datetime2 NULL;

ALTER TABLE [Usuario] ADD [UltimoLoginUtc] datetime2 NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261205134605_HistoricoAcessoBeneficiario', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [AsaasClienteVinculo] (
    [Id] uniqueidentifier NOT NULL,
    [BeneficiarioId] uniqueidentifier NULL,
    [IntencaoVendaId] uniqueidentifier NULL,
    [ClienteAsaasId] nvarchar(100) NULL,
    [CriadoEmUtc] datetime2 NOT NULL,
    [SincronizadoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_AsaasClienteVinculo] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_AsaasCliente_Responsavel] CHECK (([BeneficiarioId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([BeneficiarioId] IS NULL AND [IntencaoVendaId] IS NOT NULL)),
    CONSTRAINT [FK_AsaasClienteVinculo_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_AsaasClienteVinculo_IntencaoVenda_IntencaoVendaId] FOREIGN KEY ([IntencaoVendaId]) REFERENCES [IntencaoVenda] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [AsaasCobrancaVinculo] (
    [Id] uniqueidentifier NOT NULL,
    [SolicitacaoId] uniqueidentifier NOT NULL,
    [MensalidadeId] uniqueidentifier NULL,
    [IntencaoVendaId] uniqueidentifier NULL,
    [CobrancaAsaasId] nvarchar(100) NULL,
    [ReferenciaExterna] nvarchar(80) NOT NULL,
    [Valor] decimal(18,2) NOT NULL,
    [Vencimento] date NOT NULL,
    [Meio] nvarchar(30) NOT NULL,
    [Estado] nvarchar(40) NOT NULL,
    [CriadoEmUtc] datetime2 NOT NULL,
    [AtualizadoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_AsaasCobrancaVinculo] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_AsaasCobranca_Origem] CHECK (([MensalidadeId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([MensalidadeId] IS NULL AND [IntencaoVendaId] IS NOT NULL)),
    CONSTRAINT [CK_AsaasCobranca_Valor] CHECK ([Valor] > 0),
    CONSTRAINT [FK_AsaasCobrancaVinculo_IntencaoVenda_IntencaoVendaId] FOREIGN KEY ([IntencaoVendaId]) REFERENCES [IntencaoVenda] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_AsaasCobrancaVinculo_Mensalidade_MensalidadeId] FOREIGN KEY ([MensalidadeId]) REFERENCES [Mensalidade] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [AsaasEventoWebhook] (
    [EventoId] nvarchar(150) NOT NULL,
    [Tipo] nvarchar(100) NOT NULL,
    [CobrancaAsaasId] nvarchar(100) NOT NULL,
    [RecebidoEmUtc] datetime2 NOT NULL,
    [ProcessadoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_AsaasEventoWebhook] PRIMARY KEY ([EventoId])
);

CREATE UNIQUE INDEX [IX_AsaasClienteVinculo_BeneficiarioId] ON [AsaasClienteVinculo] ([BeneficiarioId]) WHERE [BeneficiarioId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasClienteVinculo_ClienteAsaasId] ON [AsaasClienteVinculo] ([ClienteAsaasId]) WHERE [ClienteAsaasId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasClienteVinculo_IntencaoVendaId] ON [AsaasClienteVinculo] ([IntencaoVendaId]) WHERE [IntencaoVendaId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasCobrancaVinculo_CobrancaAsaasId] ON [AsaasCobrancaVinculo] ([CobrancaAsaasId]) WHERE [CobrancaAsaasId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasCobrancaVinculo_IntencaoVendaId] ON [AsaasCobrancaVinculo] ([IntencaoVendaId]) WHERE [IntencaoVendaId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasCobrancaVinculo_MensalidadeId] ON [AsaasCobrancaVinculo] ([MensalidadeId]) WHERE [MensalidadeId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasCobrancaVinculo_ReferenciaExterna] ON [AsaasCobrancaVinculo] ([ReferenciaExterna]);

CREATE UNIQUE INDEX [IX_AsaasCobrancaVinculo_SolicitacaoId] ON [AsaasCobrancaVinculo] ([SolicitacaoId]);

CREATE INDEX [IX_AsaasEventoWebhook_CobrancaAsaasId] ON [AsaasEventoWebhook] ([CobrancaAsaasId]);

CREATE INDEX [IX_AsaasEventoWebhook_ProcessadoEmUtc] ON [AsaasEventoWebhook] ([ProcessadoEmUtc]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261205154924_IntegracaoAsaasEstrutura', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [AsaasBaixaFinanceira] (
    [Id] uniqueidentifier NOT NULL,
    [AsaasCobrancaVinculoId] uniqueidentifier NOT NULL,
    [MensalidadeId] uniqueidentifier NULL,
    [IntencaoVendaId] uniqueidentifier NULL,
    [CobrancaAsaasId] nvarchar(100) NOT NULL,
    [EventoConfirmacaoId] nvarchar(150) NOT NULL,
    [Valor] decimal(18,2) NOT NULL,
    [Meio] nvarchar(30) NOT NULL,
    [ConfirmadoEmUtc] datetime2 NOT NULL,
    [EventoEstornoId] nvarchar(150) NULL,
    [EstornadoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_AsaasBaixaFinanceira] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_AsaasBaixa_Estorno] CHECK (([EstornadoEmUtc] IS NULL AND [EventoEstornoId] IS NULL) OR ([EstornadoEmUtc] IS NOT NULL AND [EventoEstornoId] IS NOT NULL)),
    CONSTRAINT [CK_AsaasBaixa_Origem] CHECK (([MensalidadeId] IS NOT NULL AND [IntencaoVendaId] IS NULL) OR ([MensalidadeId] IS NULL AND [IntencaoVendaId] IS NOT NULL)),
    CONSTRAINT [CK_AsaasBaixa_Valor] CHECK ([Valor] > 0),
    CONSTRAINT [FK_AsaasBaixaFinanceira_AsaasCobrancaVinculo_AsaasCobrancaVinculoId] FOREIGN KEY ([AsaasCobrancaVinculoId]) REFERENCES [AsaasCobrancaVinculo] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_AsaasBaixaFinanceira_IntencaoVenda_IntencaoVendaId] FOREIGN KEY ([IntencaoVendaId]) REFERENCES [IntencaoVenda] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_AsaasBaixaFinanceira_Mensalidade_MensalidadeId] FOREIGN KEY ([MensalidadeId]) REFERENCES [Mensalidade] ([Id]) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX [IX_AsaasBaixaFinanceira_AsaasCobrancaVinculoId] ON [AsaasBaixaFinanceira] ([AsaasCobrancaVinculoId]);

CREATE UNIQUE INDEX [IX_AsaasBaixaFinanceira_CobrancaAsaasId] ON [AsaasBaixaFinanceira] ([CobrancaAsaasId]);

CREATE UNIQUE INDEX [IX_AsaasBaixaFinanceira_EventoConfirmacaoId] ON [AsaasBaixaFinanceira] ([EventoConfirmacaoId]);

CREATE UNIQUE INDEX [IX_AsaasBaixaFinanceira_EventoEstornoId] ON [AsaasBaixaFinanceira] ([EventoEstornoId]) WHERE [EventoEstornoId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasBaixaFinanceira_IntencaoVendaId] ON [AsaasBaixaFinanceira] ([IntencaoVendaId]) WHERE [IntencaoVendaId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_AsaasBaixaFinanceira_MensalidadeId] ON [AsaasBaixaFinanceira] ([MensalidadeId]) WHERE [MensalidadeId] IS NOT NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261205175327_IntegracaoAsaasBaixaFinanceira', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [AsaasClienteVinculo] ADD [TentativaCriacaoEmUtc] datetime2 NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261205181516_AsaasClienteTentativaCriacao', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [IntencaoVenda] ADD [DataNascimento] date NULL;

CREATE TABLE [AcessoPublicoIntencao] (
    [Id] uniqueidentifier NOT NULL,
    [IntencaoVendaId] uniqueidentifier NOT NULL,
    [TokenHash] nvarchar(64) NOT NULL,
    [CriadoEmUtc] datetime2 NOT NULL,
    [ExpiraEmUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_AcessoPublicoIntencao] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_AcessoPublicoIntencao_IntencaoVenda_IntencaoVendaId] FOREIGN KEY ([IntencaoVendaId]) REFERENCES [IntencaoVenda] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_AcessoPublicoIntencao_ExpiraEmUtc] ON [AcessoPublicoIntencao] ([ExpiraEmUtc]);

CREATE UNIQUE INDEX [IX_AcessoPublicoIntencao_IntencaoVendaId] ON [AcessoPublicoIntencao] ([IntencaoVendaId]);

CREATE UNIQUE INDEX [IX_AcessoPublicoIntencao_TokenHash] ON [AcessoPublicoIntencao] ([TokenHash]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261205182638_AsaasCheckoutPublicoToken', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [MensagemWhatsAppOutbox] (
    [Id] uniqueidentifier NOT NULL,
    [ReferenciaFinanceiraId] uniqueidentifier NOT NULL,
    [ChaveIdempotencia] nvarchar(64) NOT NULL,
    [Evento] nvarchar(40) NOT NULL,
    [Destinatario] nvarchar(15) NOT NULL,
    [TemplateAprovado] nvarchar(100) NOT NULL,
    [ConsentimentoConfirmado] bit NOT NULL,
    [Estado] nvarchar(30) NOT NULL,
    [Tentativas] int NOT NULL,
    [CriadoEmUtc] datetime2 NOT NULL,
    [UltimaTentativaEmUtc] datetime2 NULL,
    [EnviadoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_MensagemWhatsAppOutbox] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_MensagemWhatsApp_Consentimento] CHECK ([ConsentimentoConfirmado] = 1),
    CONSTRAINT [CK_MensagemWhatsApp_Estado] CHECK ([Estado] IN ('Pendente','Enviando','Enviado','Falha','Cancelado')),
    CONSTRAINT [CK_MensagemWhatsApp_Tentativas] CHECK ([Tentativas] >= 0 AND [Tentativas] <= 5)
);

CREATE UNIQUE INDEX [IX_MensagemWhatsAppOutbox_ChaveIdempotencia] ON [MensagemWhatsAppOutbox] ([ChaveIdempotencia]);

CREATE INDEX [IX_MensagemWhatsAppOutbox_Estado_CriadoEmUtc] ON [MensagemWhatsAppOutbox] ([Estado], [CriadoEmUtc]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261207133534_MensageriaWhatsAppOutbox', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [AsaasEventoWebhook] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';

ALTER TABLE [AsaasCobrancaVinculo] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';

ALTER TABLE [AsaasClienteVinculo] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';

ALTER TABLE [AsaasBaixaFinanceira] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';

CREATE TABLE [AsaasAmbienteBanco] (
    [Id] int NOT NULL,
    [AmbienteAsaas] nvarchar(16) NOT NULL,
    [DatabaseIdentity] uniqueidentifier NOT NULL,
    [ContaAsaasIdentidade] uniqueidentifier NOT NULL,
    CONSTRAINT [PK_AsaasAmbienteBanco] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_AsaasAmbienteBanco_Id] CHECK ([Id] = 1),
    CONSTRAINT [CK_AsaasAmbienteBanco_Ambiente] CHECK ([AmbienteAsaas] IN ('Sandbox','Production')),
    CONSTRAINT [CK_AsaasAmbienteBanco_Identidade] CHECK ([DatabaseIdentity] <> '00000000-0000-0000-0000-000000000000' AND [ContaAsaasIdentidade] <> '00000000-0000-0000-0000-000000000000')
);

EXEC(N'ALTER TABLE [AsaasEventoWebhook] ADD CONSTRAINT [CK_AsaasEvento_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');

EXEC(N'ALTER TABLE [AsaasCobrancaVinculo] ADD CONSTRAINT [CK_AsaasCobranca_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');

EXEC(N'ALTER TABLE [AsaasClienteVinculo] ADD CONSTRAINT [CK_AsaasCliente_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');

EXEC(N'ALTER TABLE [AsaasBaixaFinanceira] ADD CONSTRAINT [CK_AsaasBaixa_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261210201456_AsaasAmbienteSegregacao', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [MenuCredenciamento] (
    [Id] uniqueidentifier NOT NULL,
    [Nome] nvarchar(120) NOT NULL,
    [MenuPaiId] uniqueidentifier NULL,
    [Ativo] bit NOT NULL,
    [Ordem] int NOT NULL,
    [CriadoEmUtc] datetime2 NOT NULL,
    [AtualizadoEmUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_MenuCredenciamento] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_MenuCredenciamento_MenuCredenciamento_MenuPaiId] FOREIGN KEY ([MenuPaiId]) REFERENCES [MenuCredenciamento] ([Id]) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX [IX_MenuCredenciamento_MenuPaiId_Nome] ON [MenuCredenciamento] ([MenuPaiId], [Nome]) WHERE [MenuPaiId] IS NOT NULL;

IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Nome', N'MenuPaiId', N'Ativo', N'Ordem', N'CriadoEmUtc', N'AtualizadoEmUtc') AND [object_id] = OBJECT_ID(N'[MenuCredenciamento]'))
    SET IDENTITY_INSERT [MenuCredenciamento] ON;
INSERT INTO [MenuCredenciamento] ([Id], [Nome], [MenuPaiId], [Ativo], [Ordem], [CriadoEmUtc], [AtualizadoEmUtc])
VALUES ('10000000-0000-0000-0000-000000000001', N'Clínica terapêutica Parceiras', NULL, CAST(1 AS bit), 1, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000002', N'Clínica Médica e Especialidade', NULL, CAST(1 AS bit), 2, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000003', N'Laboratório e Exames', NULL, CAST(1 AS bit), 3, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000004', N'Exames e Imagens', NULL, CAST(1 AS bit), 4, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000005', N'Odontologia', NULL, CAST(1 AS bit), 5, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000006', N'Clínicas Populares', NULL, CAST(1 AS bit), 6, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000007', N'Academia', NULL, CAST(1 AS bit), 7, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000008', N'Futebol', NULL, CAST(1 AS bit), 8, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000009', N'Natação', NULL, CAST(1 AS bit), 9, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000010', N'Ótica', NULL, CAST(1 AS bit), 10, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000011', N'Roupa Esportiva', NULL, CAST(1 AS bit), 11, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000012', N'Clínica terapêutica credenciada', NULL, CAST(1 AS bit), 12, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z'),
('10000000-0000-0000-0000-000000000013', N'Empresa beneficiada', NULL, CAST(1 AS bit), 13, '2026-12-10T00:00:00.0000000Z', '2026-12-10T00:00:00.0000000Z');
IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Nome', N'MenuPaiId', N'Ativo', N'Ordem', N'CriadoEmUtc', N'AtualizadoEmUtc') AND [object_id] = OBJECT_ID(N'[MenuCredenciamento]'))
    SET IDENTITY_INSERT [MenuCredenciamento] OFF;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261210201510_MenusCredenciamento', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261210201915_CredenciadoMenuDinamico', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [Credenciado] ADD [MenuCredenciamentoId] uniqueidentifier NULL;

EXEC(N'CREATE INDEX [IX_Credenciado_MenuCredenciamentoId] ON [Credenciado] ([MenuCredenciamentoId])');

EXEC(N'ALTER TABLE [Credenciado] ADD CONSTRAINT [FK_Credenciado_MenuCredenciamento_MenuCredenciamentoId] FOREIGN KEY ([MenuCredenciamentoId]) REFERENCES [MenuCredenciamento] ([Id]) ON DELETE NO ACTION');

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261210202914_SincronizaModeloMenus', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [AsaasEventoRecepcao] (
    [EventoId] nvarchar(150) NOT NULL,
    [AmbienteAsaas] nvarchar(16) NOT NULL,
    [Tipo] nvarchar(100) NOT NULL,
    [Categoria] nvarchar(40) NOT NULL,
    [PayloadHash] nvarchar(64) NOT NULL,
    [PayloadCifrado] nvarchar(max) NOT NULL,
    [RecebidoEmUtc] datetime2 NOT NULL,
    [ProcessadoEmUtc] datetime2 NULL,
    CONSTRAINT [PK_AsaasEventoRecepcao] PRIMARY KEY ([EventoId]),
    CONSTRAINT [CK_AsaasEventoRecepcao_Ambiente] CHECK ([AmbienteAsaas] = 'Sandbox')
);

CREATE INDEX [IX_AsaasEventoRecepcao_AmbienteAsaas_RecebidoEmUtc] ON [AsaasEventoRecepcao] ([AmbienteAsaas], [RecebidoEmUtc]);

CREATE INDEX [IX_AsaasEventoRecepcao_ProcessadoEmUtc] ON [AsaasEventoRecepcao] ([ProcessadoEmUtc]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261211124844_AsaasEventoRecepcaoGenerica', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [AsaasEventoFila] (
    [EventoId] nvarchar(150) NOT NULL,
    [AmbienteAsaas] nvarchar(16) NOT NULL,
    [Estado] nvarchar(20) NOT NULL,
    [Tentativas] int NOT NULL,
    [LeaseId] uniqueidentifier NULL,
    [LeaseAteUtc] datetime2 NULL,
    [EnfileiradoEmUtc] datetime2 NOT NULL,
    [AtualizadoEmUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_AsaasEventoFila] PRIMARY KEY ([EventoId]),
    CONSTRAINT [CK_AsaasEventoFila_Ambiente] CHECK ([AmbienteAsaas] = 'Sandbox'),
    CONSTRAINT [CK_AsaasEventoFila_Estado] CHECK ([Estado] IN ('Pendente','Reservado')),
    CONSTRAINT [CK_AsaasEventoFila_Lease] CHECK (([Estado] = 'Pendente' AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR ([Estado] = 'Reservado' AND [LeaseId] IS NOT NULL AND [LeaseAteUtc] IS NOT NULL)),
    CONSTRAINT [CK_AsaasEventoFila_Tentativas] CHECK ([Tentativas] >= 0),
    CONSTRAINT [FK_AsaasEventoFila_AsaasEventoRecepcao_EventoId] FOREIGN KEY ([EventoId]) REFERENCES [AsaasEventoRecepcao] ([EventoId]) ON DELETE NO ACTION
);

CREATE INDEX [IX_AsaasEventoFila_AmbienteAsaas_Estado_EnfileiradoEmUtc] ON [AsaasEventoFila] ([AmbienteAsaas], [Estado], [EnfileiradoEmUtc]);

CREATE INDEX [IX_AsaasEventoFila_LeaseAteUtc] ON [AsaasEventoFila] ([LeaseAteUtc]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261211132215_AsaasWebhookFilaSegura', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
ALTER TABLE [AsaasEventoFila] DROP CONSTRAINT [CK_AsaasEventoFila_Estado];

ALTER TABLE [AsaasEventoFila] DROP CONSTRAINT [CK_AsaasEventoFila_Lease];

ALTER TABLE [AsaasEventoFila] ADD CONSTRAINT [CK_AsaasEventoFila_Estado] CHECK ([Estado] IN ('Pendente','Reservado','Concluido','FalhaDefinitiva'));

ALTER TABLE [AsaasEventoFila] ADD CONSTRAINT [CK_AsaasEventoFila_Lease] CHECK (([Estado] = 'Pendente' AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL) OR ([Estado] = 'Reservado' AND [LeaseId] IS NOT NULL AND [LeaseAteUtc] IS NOT NULL) OR ([Estado] IN ('Concluido','FalhaDefinitiva') AND [LeaseId] IS NULL AND [LeaseAteUtc] IS NULL));

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261211140831_AsaasWebhookFilaRecuperacao', N'10.0.11');

COMMIT;


GO

BEGIN TRANSACTION;
CREATE TABLE [AsaasWebhookDecisaoAuditoria] (
    [Id] uniqueidentifier NOT NULL,
    [EventoId] nvarchar(150) NOT NULL,
    [AmbienteAsaas] nvarchar(16) NOT NULL,
    [Decisao] nvarchar(32) NOT NULL,
    [ResponsavelId] nvarchar(120) NOT NULL,
    [Justificativa] nvarchar(500) NOT NULL,
    [LeaseId] uniqueidentifier NOT NULL,
    [Tentativa] int NOT NULL,
    [RegistradoEmUtc] datetime2 NOT NULL,
    CONSTRAINT [PK_AsaasWebhookDecisaoAuditoria] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_AsaasDecisao_Ambiente] CHECK ([AmbienteAsaas] = 'Sandbox'),
    CONSTRAINT [CK_AsaasDecisao_Escolha] CHECK ([Decisao] IN ('EncaminharRevisao','Rejeitar')),
    CONSTRAINT [CK_AsaasDecisao_Tentativa] CHECK ([Tentativa] BETWEEN 1 AND 3),
    CONSTRAINT [FK_AsaasWebhookDecisaoAuditoria_AsaasEventoRecepcao_EventoId] FOREIGN KEY ([EventoId]) REFERENCES [AsaasEventoRecepcao] ([EventoId]) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX [IX_AsaasWebhookDecisaoAuditoria_EventoId] ON [AsaasWebhookDecisaoAuditoria] ([EventoId]);

CREATE INDEX [IX_AsaasWebhookDecisaoAuditoria_RegistradoEmUtc] ON [AsaasWebhookDecisaoAuditoria] ([RegistradoEmUtc]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261211142019_AsaasWebhookAuditoriaDecisao', N'10.0.11');

COMMIT;


GO
