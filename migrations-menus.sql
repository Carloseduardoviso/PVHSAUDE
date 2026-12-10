IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
CREATE TABLE [Beneficiario] (
    [Id] int NOT NULL IDENTITY,
    [Nome] nvarchar(max) NOT NULL,
    [Cpf] nvarchar(max) NOT NULL,
    [DataNascimento] datetime2 NOT NULL,
    [Telefone] nvarchar(max) NULL,
    [Email] nvarchar(max) NULL,
    [Endereco] nvarchar(max) NULL,
    [Status] int NOT NULL,
    [Tipo] int NOT NULL,
    [DataAdesao] datetime2 NOT NULL,
    [DataInicio] datetime2 NOT NULL,
    [DataValidade] datetime2 NOT NULL,
    [PlanoId] int NOT NULL,
    CONSTRAINT [PK_Beneficiario] PRIMARY KEY ([Id])
);

CREATE TABLE [Dependente] (
    [Id] int NOT NULL IDENTITY,
    [BeneficiarioId] int NOT NULL,
    [Nome] nvarchar(max) NOT NULL,
    [Cpf] nvarchar(max) NOT NULL,
    [DataNascimento] datetime2 NOT NULL,
    [GrauParentesco] nvarchar(max) NOT NULL,
    CONSTRAINT [PK_Dependente] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Dependente_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_Dependente_BeneficiarioId] ON [Dependente] ([BeneficiarioId]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908174441_CreateBeneficiarios', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908192720_ConfiguracaoBeneficiarioDependente', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Beneficiario] ADD [NovoId] uniqueidentifier NULL;

ALTER TABLE [Beneficiario] ADD [NovoPlanoId] uniqueidentifier NULL;

ALTER TABLE [Dependente] ADD [NovoId] uniqueidentifier NULL;

ALTER TABLE [Dependente] ADD [NovoBeneficiarioId] uniqueidentifier NULL;

UPDATE [Beneficiario] SET [NovoId] = NEWID();
SELECT [PlanoId], NEWID() AS [NovoPlanoId]
INTO #PlanosGuid
FROM (SELECT DISTINCT [PlanoId] FROM [Beneficiario]) AS planos;
UPDATE b SET [NovoPlanoId] = p.[NovoPlanoId]
FROM [Beneficiario] b JOIN #PlanosGuid p ON p.[PlanoId] = b.[PlanoId];
DROP TABLE #PlanosGuid;
UPDATE d SET [NovoId] = NEWID(), [NovoBeneficiarioId] = b.[NovoId]
FROM [Dependente] d JOIN [Beneficiario] b ON b.[Id] = d.[BeneficiarioId];

ALTER TABLE [Dependente] DROP CONSTRAINT [FK_Dependente_Beneficiario_BeneficiarioId];

DROP INDEX [IX_Dependente_BeneficiarioId] ON [Dependente];

ALTER TABLE [Dependente] DROP CONSTRAINT [PK_Dependente];

ALTER TABLE [Beneficiario] DROP CONSTRAINT [PK_Beneficiario];

DECLARE @var nvarchar(max);
SELECT @var = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Dependente]') AND [c].[name] = N'BeneficiarioId');
IF @var IS NOT NULL EXEC(N'ALTER TABLE [Dependente] DROP CONSTRAINT ' + @var + ';');
ALTER TABLE [Dependente] DROP COLUMN [BeneficiarioId];

DECLARE @var1 nvarchar(max);
SELECT @var1 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Dependente]') AND [c].[name] = N'Id');
IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Dependente] DROP CONSTRAINT ' + @var1 + ';');
ALTER TABLE [Dependente] DROP COLUMN [Id];

DECLARE @var2 nvarchar(max);
SELECT @var2 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Beneficiario]') AND [c].[name] = N'Id');
IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Beneficiario] DROP CONSTRAINT ' + @var2 + ';');
ALTER TABLE [Beneficiario] DROP COLUMN [Id];

DECLARE @var3 nvarchar(max);
SELECT @var3 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Beneficiario]') AND [c].[name] = N'PlanoId');
IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [Beneficiario] DROP CONSTRAINT ' + @var3 + ';');
ALTER TABLE [Beneficiario] DROP COLUMN [PlanoId];

EXEC sp_rename N'[Beneficiario].[NovoId]', N'Id', 'COLUMN';

EXEC sp_rename N'[Beneficiario].[NovoPlanoId]', N'PlanoId', 'COLUMN';

EXEC sp_rename N'[Dependente].[NovoId]', N'Id', 'COLUMN';

EXEC sp_rename N'[Dependente].[NovoBeneficiarioId]', N'BeneficiarioId', 'COLUMN';

DECLARE @var4 nvarchar(max);
SELECT @var4 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Beneficiario]') AND [c].[name] = N'Id');
IF @var4 IS NOT NULL EXEC(N'ALTER TABLE [Beneficiario] DROP CONSTRAINT ' + @var4 + ';');
ALTER TABLE [Beneficiario] ALTER COLUMN [Id] uniqueidentifier NOT NULL;

DECLARE @var5 nvarchar(max);
SELECT @var5 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Beneficiario]') AND [c].[name] = N'PlanoId');
IF @var5 IS NOT NULL EXEC(N'ALTER TABLE [Beneficiario] DROP CONSTRAINT ' + @var5 + ';');
ALTER TABLE [Beneficiario] ALTER COLUMN [PlanoId] uniqueidentifier NOT NULL;

DECLARE @var6 nvarchar(max);
SELECT @var6 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Dependente]') AND [c].[name] = N'Id');
IF @var6 IS NOT NULL EXEC(N'ALTER TABLE [Dependente] DROP CONSTRAINT ' + @var6 + ';');
ALTER TABLE [Dependente] ALTER COLUMN [Id] uniqueidentifier NOT NULL;

DECLARE @var7 nvarchar(max);
SELECT @var7 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Dependente]') AND [c].[name] = N'BeneficiarioId');
IF @var7 IS NOT NULL EXEC(N'ALTER TABLE [Dependente] DROP CONSTRAINT ' + @var7 + ';');
ALTER TABLE [Dependente] ALTER COLUMN [BeneficiarioId] uniqueidentifier NOT NULL;

ALTER TABLE [Beneficiario] ADD CONSTRAINT [PK_Beneficiario] PRIMARY KEY ([Id]);

ALTER TABLE [Dependente] ADD CONSTRAINT [PK_Dependente] PRIMARY KEY ([Id]);

CREATE INDEX [IX_Dependente_BeneficiarioId] ON [Dependente] ([BeneficiarioId]);

ALTER TABLE [Dependente] ADD CONSTRAINT [FK_Dependente_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908195654_IdentificadoresGuid', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [Plano] (
    [Id] uniqueidentifier NOT NULL,
    [Nome] nvarchar(150) NOT NULL,
    [Descricao] nvarchar(1000) NULL,
    [TipoPessoa] int NOT NULL,
    [Valor] decimal(18,2) NOT NULL,
    [Periodicidade] int NOT NULL,
    [DiasValidade] int NULL,
    CONSTRAINT [PK_Plano] PRIMARY KEY ([Id])
);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908200527_CadastroPlanos', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
DECLARE @var8 nvarchar(max);
SELECT @var8 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Plano]') AND [c].[name] = N'DiasValidade');
IF @var8 IS NOT NULL EXEC(N'ALTER TABLE [Plano] DROP CONSTRAINT ' + @var8 + ';');
ALTER TABLE [Plano] DROP COLUMN [DiasValidade];

DECLARE @var9 nvarchar(max);
SELECT @var9 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Plano]') AND [c].[name] = N'TipoPessoa');
IF @var9 IS NOT NULL EXEC(N'ALTER TABLE [Plano] DROP CONSTRAINT ' + @var9 + ';');
ALTER TABLE [Plano] DROP COLUMN [TipoPessoa];

ALTER TABLE [Plano] ADD [DataValidade] date NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908201046_PlanoValidadeOpcional', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [Credenciado] (
    [Id] uniqueidentifier NOT NULL,
    [RazaoSocial] nvarchar(150) NOT NULL,
    [NomeFantasia] nvarchar(150) NOT NULL,
    [Cnpj] nvarchar(14) NOT NULL,
    [Telefone] nvarchar(20) NULL,
    [WhatsApp] nvarchar(20) NULL,
    [Email] nvarchar(254) NULL,
    [Cep] nvarchar(9) NULL,
    [Endereco] nvarchar(250) NULL,
    [Cidade] nvarchar(100) NULL,
    [Uf] nvarchar(2) NULL,
    [Observacoes] nvarchar(1000) NULL,
    [Tipo] int NOT NULL,
    [StatusCredenciamento] int NOT NULL,
    CONSTRAINT [PK_Credenciado] PRIMARY KEY ([Id])
);

CREATE UNIQUE INDEX [IX_Credenciado_Cnpj] ON [Credenciado] ([Cnpj]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908203056_CadastroCredenciados', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Credenciado] ADD [ImagemUrl] nvarchar(500) NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908205145_ImagemCredenciado', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Beneficiario] ADD [CredenciadoId] uniqueidentifier NULL;

CREATE INDEX [IX_Beneficiario_CredenciadoId] ON [Beneficiario] ([CredenciadoId]);

ALTER TABLE [Beneficiario] ADD CONSTRAINT [FK_Beneficiario_Credenciado_CredenciadoId] FOREIGN KEY ([CredenciadoId]) REFERENCES [Credenciado] ([Id]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908212245_EspecialidadesProcedimentos', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [Especialidade] (
    [Id] uniqueidentifier NOT NULL,
    [Nome] nvarchar(150) NOT NULL,
    [Ativo] bit NOT NULL,
    CONSTRAINT [PK_Especialidade] PRIMARY KEY ([Id])
);

CREATE TABLE [Procedimento] (
    [Id] uniqueidentifier NOT NULL,
    [Nome] nvarchar(150) NOT NULL,
    [Ativo] bit NOT NULL,
    CONSTRAINT [PK_Procedimento] PRIMARY KEY ([Id])
);

CREATE TABLE [CredenciadoEspecialidade] (
    [CredenciadoId] uniqueidentifier NOT NULL,
    [EspecialidadeId] uniqueidentifier NOT NULL,
    CONSTRAINT [PK_CredenciadoEspecialidade] PRIMARY KEY ([CredenciadoId], [EspecialidadeId]),
    CONSTRAINT [FK_CredenciadoEspecialidade_Credenciado_CredenciadoId] FOREIGN KEY ([CredenciadoId]) REFERENCES [Credenciado] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_CredenciadoEspecialidade_Especialidade_EspecialidadeId] FOREIGN KEY ([EspecialidadeId]) REFERENCES [Especialidade] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [CredenciadoProcedimento] (
    [CredenciadoId] uniqueidentifier NOT NULL,
    [ProcedimentoId] uniqueidentifier NOT NULL,
    CONSTRAINT [PK_CredenciadoProcedimento] PRIMARY KEY ([CredenciadoId], [ProcedimentoId]),
    CONSTRAINT [FK_CredenciadoProcedimento_Credenciado_CredenciadoId] FOREIGN KEY ([CredenciadoId]) REFERENCES [Credenciado] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_CredenciadoProcedimento_Procedimento_ProcedimentoId] FOREIGN KEY ([ProcedimentoId]) REFERENCES [Procedimento] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_CredenciadoEspecialidade_EspecialidadeId] ON [CredenciadoEspecialidade] ([EspecialidadeId]);

CREATE INDEX [IX_CredenciadoProcedimento_ProcedimentoId] ON [CredenciadoProcedimento] ([ProcedimentoId]);

CREATE UNIQUE INDEX [IX_Especialidade_Nome] ON [Especialidade] ([Nome]);

CREATE UNIQUE INDEX [IX_Procedimento_Nome] ON [Procedimento] ([Nome]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260908212328_CatalogosRelacionamentos', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Plano] ADD [CredenciadoId] uniqueidentifier NULL;

CREATE INDEX [IX_Plano_CredenciadoId] ON [Plano] ([CredenciadoId]);

ALTER TABLE [Plano] ADD CONSTRAINT [FK_Plano_Credenciado_CredenciadoId] FOREIGN KEY ([CredenciadoId]) REFERENCES [Credenciado] ([Id]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260909011106_PlanoEmpresaCredenciada', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
IF EXISTS (SELECT CredenciadoId FROM Plano WHERE CredenciadoId IS NOT NULL GROUP BY CredenciadoId HAVING COUNT(*) > 1)
    THROW 50001, 'Existe empresa vinculada a mais de um plano. Defina um único plano por empresa antes de aplicar esta migration.', 1;

ALTER TABLE [Plano] DROP CONSTRAINT [FK_Plano_Credenciado_CredenciadoId];

DROP INDEX [IX_Plano_CredenciadoId] ON [Plano];

ALTER TABLE [Credenciado] ADD [PlanoId] uniqueidentifier NULL;

EXEC(N'UPDATE empresa SET PlanoId = plano.Id
FROM Credenciado empresa INNER JOIN Plano plano ON plano.CredenciadoId = empresa.Id;');

DECLARE @var10 nvarchar(max);
SELECT @var10 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Plano]') AND [c].[name] = N'CredenciadoId');
IF @var10 IS NOT NULL EXEC(N'ALTER TABLE [Plano] DROP CONSTRAINT ' + @var10 + ';');
ALTER TABLE [Plano] DROP COLUMN [CredenciadoId];

CREATE INDEX [IX_Credenciado_PlanoId] ON [Credenciado] ([PlanoId]);

ALTER TABLE [Credenciado] ADD CONSTRAINT [FK_Credenciado_Plano_PlanoId] FOREIGN KEY ([PlanoId]) REFERENCES [Plano] ([Id]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260909012625_EmpresaComPlano', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [Usuario] (
    [Id] uniqueidentifier NOT NULL,
    [NomeCompleto] nvarchar(200) NOT NULL,
    [Email] nvarchar(254) NOT NULL,
    [EmailNormalizado] nvarchar(254) NOT NULL,
    [SenhaHash] nvarchar(512) NOT NULL,
    [Role] int NOT NULL,
    CONSTRAINT [PK_Usuario] PRIMARY KEY ([Id])
);

CREATE UNIQUE INDEX [IX_Usuario_EmailNormalizado] ON [Usuario] ([EmailNormalizado]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260909132533_CadastroUsuarios', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [Ativo] bit NOT NULL DEFAULT CAST(1 AS bit);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260909134628_UsuarioAtivo', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [Banner] (
    [Id] uniqueidentifier NOT NULL,
    [Titulo] nvarchar(200) NOT NULL,
    [Ativo] bit NOT NULL,
    [Imagem] varbinary(max) NOT NULL,
    [ContentType] nvarchar(30) NOT NULL,
    [CriadoEm] datetime2 NOT NULL,
    CONSTRAINT [PK_Banner] PRIMARY KEY ([Id])
);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260909142913_CadastroBanners', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [Contato] (
    [Id] uniqueidentifier NOT NULL,
    [Nome] nvarchar(100) NOT NULL,
    [Sobrenome] nvarchar(100) NOT NULL,
    [Email] nvarchar(254) NOT NULL,
    [Telefone] nvarchar(30) NOT NULL,
    [Cpf] nvarchar(20) NOT NULL,
    [Motivo] nvarchar(100) NOT NULL,
    [Mensagem] nvarchar(4000) NOT NULL,
    [EnviadoEm] datetime2 NOT NULL,
    CONSTRAINT [PK_Contato] PRIMARY KEY ([Id])
);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260909153642_CadastroContatos', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [MenusPermitidos] nvarchar(500) NOT NULL DEFAULT N'';

UPDATE [Usuario] SET [MenusPermitidos] = 'Banner,Beneficiario,Credenciado,Especialidades,Plano,Procedimentos' WHERE [Role] IN (0, 1);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260909173606_PermissoesMenusUsuarios', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [ConfiguracaoWhatsApp] (
    [Id] int NOT NULL,
    [Nome] nvarchar(100) NOT NULL,
    [Mensagem] nvarchar(2000) NOT NULL,
    [Telefone] nvarchar(15) NOT NULL,
    CONSTRAINT [PK_ConfiguracaoWhatsApp] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_ConfiguracaoWhatsApp_Unico] CHECK ([Id] = 1)
);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260911212124_ConfiguracaoWhatsAppUnica', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [EmpresaBeneficiada] (
    [Id] uniqueidentifier NOT NULL,
    [RazaoSocial] nvarchar(150) NOT NULL,
    [NomeFantasia] nvarchar(150) NOT NULL,
    [Cnpj] nvarchar(14) NOT NULL,
    [Telefone] nvarchar(20) NULL,
    [WhatsApp] nvarchar(20) NULL,
    [Email] nvarchar(254) NULL,
    [Cep] nvarchar(9) NULL,
    [Endereco] nvarchar(250) NULL,
    [Cidade] nvarchar(100) NULL,
    [Uf] nvarchar(2) NULL,
    [Observacoes] nvarchar(1000) NULL,
    [Tipo] int NOT NULL,
    [StatusCredenciamento] int NOT NULL,
    [ImagemUrl] nvarchar(500) NULL,
    [PlanoId] uniqueidentifier NULL,
    CONSTRAINT [PK_EmpresaBeneficiada] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_EmpresaBeneficiada_Plano_PlanoId] FOREIGN KEY ([PlanoId]) REFERENCES [Plano] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [EmpresaBeneficiadaEspecialidade] (
    [EmpresaBeneficiadaId] uniqueidentifier NOT NULL,
    [EspecialidadeId] uniqueidentifier NOT NULL,
    CONSTRAINT [PK_EmpresaBeneficiadaEspecialidade] PRIMARY KEY ([EmpresaBeneficiadaId], [EspecialidadeId]),
    CONSTRAINT [FK_EmpresaBeneficiadaEspecialidade_EmpresaBeneficiada_EmpresaBeneficiadaId] FOREIGN KEY ([EmpresaBeneficiadaId]) REFERENCES [EmpresaBeneficiada] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_EmpresaBeneficiadaEspecialidade_Especialidade_EspecialidadeId] FOREIGN KEY ([EspecialidadeId]) REFERENCES [Especialidade] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [EmpresaBeneficiadaProcedimento] (
    [EmpresaBeneficiadaId] uniqueidentifier NOT NULL,
    [ProcedimentoId] uniqueidentifier NOT NULL,
    CONSTRAINT [PK_EmpresaBeneficiadaProcedimento] PRIMARY KEY ([EmpresaBeneficiadaId], [ProcedimentoId]),
    CONSTRAINT [FK_EmpresaBeneficiadaProcedimento_EmpresaBeneficiada_EmpresaBeneficiadaId] FOREIGN KEY ([EmpresaBeneficiadaId]) REFERENCES [EmpresaBeneficiada] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_EmpresaBeneficiadaProcedimento_Procedimento_ProcedimentoId] FOREIGN KEY ([ProcedimentoId]) REFERENCES [Procedimento] ([Id]) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX [IX_EmpresaBeneficiada_Cnpj] ON [EmpresaBeneficiada] ([Cnpj]);

CREATE INDEX [IX_EmpresaBeneficiada_PlanoId] ON [EmpresaBeneficiada] ([PlanoId]);

CREATE INDEX [IX_EmpresaBeneficiadaEspecialidade_EspecialidadeId] ON [EmpresaBeneficiadaEspecialidade] ([EspecialidadeId]);

CREATE INDEX [IX_EmpresaBeneficiadaProcedimento_ProcedimentoId] ON [EmpresaBeneficiadaProcedimento] ([ProcedimentoId]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260915212512_CadastroEmpresasBeneficiadas', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Plano] ADD [TipoPessoa] int NOT NULL DEFAULT 1;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260915214115_PlanoTipoPessoa', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Beneficiario] ADD [EmpresaBeneficiadaId] uniqueidentifier NULL;

ALTER TABLE [Beneficiario] ADD [TipoPessoa] int NOT NULL DEFAULT 1;

CREATE INDEX [IX_Beneficiario_EmpresaBeneficiadaId] ON [Beneficiario] ([EmpresaBeneficiadaId]);

ALTER TABLE [Beneficiario] ADD CONSTRAINT [FK_Beneficiario_EmpresaBeneficiada_EmpresaBeneficiadaId] FOREIGN KEY ([EmpresaBeneficiadaId]) REFERENCES [EmpresaBeneficiada] ([Id]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260915220215_BeneficiarioTipoPessoaEmpresaBeneficiada', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [IntencaoVenda] (
    [Id] uniqueidentifier NOT NULL,
    [Nome] nvarchar(150) NOT NULL,
    [Email] nvarchar(254) NOT NULL,
    [Telefone] nvarchar(30) NOT NULL,
    [Cpf] nvarchar(20) NOT NULL,
    [PlanoId] uniqueidentifier NOT NULL,
    [PlanoNome] nvarchar(150) NOT NULL,
    [ValorPlano] decimal(18,2) NOT NULL,
    [QuantidadeDependentes] int NOT NULL,
    [ValorTotal] decimal(18,2) NOT NULL,
    [Endereco] nvarchar(500) NOT NULL,
    [Dependentes] nvarchar(4000) NOT NULL,
    [Status] int NOT NULL,
    [CriadoEm] datetime2 NOT NULL,
    CONSTRAINT [PK_IntencaoVenda] PRIMARY KEY ([Id])
);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260916012209_IntencoesVenda', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Plano] ADD [NotificacaoValidadeSuspensa] bit NOT NULL DEFAULT CAST(0 AS bit);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260916100000_PlanoNotificacaoValidade', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Contato] ADD [NotificacaoSuspensa] bit NOT NULL DEFAULT CAST(0 AS bit);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260918204952_ContatoNotificacaoSuspensa', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [IntencaoVenda] ADD [NotificacaoSuspensa] bit NOT NULL DEFAULT CAST(0 AS bit);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260918210748_IntencaoVendaNotificacaoSuspensa', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Beneficiario] ADD [Codigo] nvarchar(10) NULL;

UPDATE [Beneficiario] SET [Codigo] = 'RO001/' + CONVERT(varchar(4), DATEPART(year, [DataAdesao])) WHERE [Codigo] IS NULL

DECLARE @var11 nvarchar(max);
SELECT @var11 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Beneficiario]') AND [c].[name] = N'Codigo');
IF @var11 IS NOT NULL EXEC(N'ALTER TABLE [Beneficiario] DROP CONSTRAINT ' + @var11 + ';');
ALTER TABLE [Beneficiario] ALTER COLUMN [Codigo] nvarchar(10) NOT NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260918212506_BeneficiarioCodigo', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Dependente] ADD [Codigo] nvarchar(10) NULL;

WITH Maximo AS (SELECT ISNULL(MAX(TRY_CONVERT(int, SUBSTRING([Codigo], 3, CHARINDEX('/', [Codigo]) - 3))), 0) AS Numero FROM [Beneficiario]), Numerados AS (SELECT [Id], ROW_NUMBER() OVER (ORDER BY [Id]) AS Numero FROM [Dependente]) UPDATE d SET [Codigo] = 'RO' + RIGHT('000' + CONVERT(varchar(10), m.Numero + n.Numero), 3) + '/' + CONVERT(varchar(4), YEAR(GETUTCDATE())) FROM [Dependente] d CROSS JOIN Maximo m INNER JOIN Numerados n ON n.[Id] = d.[Id]

DECLARE @var12 nvarchar(max);
SELECT @var12 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Dependente]') AND [c].[name] = N'Codigo');
IF @var12 IS NOT NULL EXEC(N'ALTER TABLE [Dependente] DROP CONSTRAINT ' + @var12 + ';');
ALTER TABLE [Dependente] ALTER COLUMN [Codigo] nvarchar(10) NOT NULL;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260918213332_DependenteCodigo', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
WITH Maximo AS (SELECT ISNULL(MAX(TRY_CONVERT(int, SUBSTRING([Codigo], 3, CHARINDEX('/', [Codigo]) - 3))), 0) AS Numero FROM [Beneficiario]), Numerados AS (SELECT [Id], ROW_NUMBER() OVER (ORDER BY [Id]) AS Numero FROM [Dependente]) UPDATE d SET [Codigo] = 'RO' + RIGHT('000' + CONVERT(varchar(10), m.Numero + n.Numero), 3) + '/' + CONVERT(varchar(4), YEAR(GETUTCDATE())) FROM [Dependente] d CROSS JOIN Maximo m INNER JOIN Numerados n ON n.[Id] = d.[Id]

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260918214500_CorrigirCodigosDependentes', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Credenciado] ADD [DescontoId] uniqueidentifier NULL;

CREATE TABLE [Desconto] (
    [Id] uniqueidentifier NOT NULL,
    [Nome] nvarchar(150) NOT NULL,
    [Descricao] nvarchar(1000) NULL,
    [Valor] decimal(18,2) NOT NULL,
    [Periodicidade] int NOT NULL,
    [DataValidade] date NULL,
    [TipoPessoa] int NOT NULL,
    CONSTRAINT [PK_Desconto] PRIMARY KEY ([Id])
);

CREATE INDEX [IX_Credenciado_DescontoId] ON [Credenciado] ([DescontoId]);

ALTER TABLE [Credenciado] ADD CONSTRAINT [FK_Credenciado_Desconto_DescontoId] FOREIGN KEY ([DescontoId]) REFERENCES [Desconto] ([Id]) ON DELETE NO ACTION;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260918223854_DescontosECredenciadoDesconto', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
CREATE TABLE [CredenciadoImagem] (
    [Id] uniqueidentifier NOT NULL,
    [CredenciadoId] uniqueidentifier NOT NULL,
    [Url] nvarchar(500) NOT NULL,
    [CriadoEm] datetime2 NOT NULL,
    CONSTRAINT [PK_CredenciadoImagem] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_CredenciadoImagem_Credenciado_CredenciadoId] FOREIGN KEY ([CredenciadoId]) REFERENCES [Credenciado] ([Id]) ON DELETE CASCADE
);

CREATE INDEX [IX_CredenciadoImagem_CredenciadoId_CriadoEm_Id] ON [CredenciadoImagem] ([CredenciadoId], [CriadoEm], [Id]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260919002902_GaleriaImagensCredenciado', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [EmpresaBeneficiada] ADD [DataCadastro] datetime2 NOT NULL DEFAULT (GETUTCDATE());

ALTER TABLE [Credenciado] ADD [DataCadastro] datetime2 NOT NULL DEFAULT (GETUTCDATE());

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260919011925_CadastroDatasBusca', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
DECLARE @var13 nvarchar(max);
SELECT @var13 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[EmpresaBeneficiada]') AND [c].[name] = N'DataCadastro');
IF @var13 IS NOT NULL EXEC(N'ALTER TABLE [EmpresaBeneficiada] DROP CONSTRAINT ' + @var13 + ';');
ALTER TABLE [EmpresaBeneficiada] ADD DEFAULT (GETUTCDATE()) FOR [DataCadastro];

DECLARE @var14 nvarchar(max);
SELECT @var14 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Credenciado]') AND [c].[name] = N'DataCadastro');
IF @var14 IS NOT NULL EXEC(N'ALTER TABLE [Credenciado] DROP CONSTRAINT ' + @var14 + ';');
ALTER TABLE [Credenciado] ADD DEFAULT (GETUTCDATE()) FOR [DataCadastro];

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260919012459_AjusteDefaultDataCadastro', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
IF COL_LENGTH(N'[Banner]', N'Posicao') IS NULL
BEGIN
    ALTER TABLE [Banner] ADD [Posicao] int NOT NULL CONSTRAINT [DF_Banner_Posicao] DEFAULT 2;
END

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260921145033_AdicionaPosicaoBannerPortal', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
DECLARE @var15 nvarchar(max);
SELECT @var15 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Desconto]') AND [c].[name] = N'DataValidade');
IF @var15 IS NOT NULL EXEC(N'ALTER TABLE [Desconto] DROP CONSTRAINT ' + @var15 + ';');
ALTER TABLE [Desconto] DROP COLUMN [DataValidade];

DECLARE @var16 nvarchar(max);
SELECT @var16 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Desconto]') AND [c].[name] = N'Descricao');
IF @var16 IS NOT NULL EXEC(N'ALTER TABLE [Desconto] DROP CONSTRAINT ' + @var16 + ';');
ALTER TABLE [Desconto] DROP COLUMN [Descricao];

DECLARE @var17 nvarchar(max);
SELECT @var17 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Desconto]') AND [c].[name] = N'Periodicidade');
IF @var17 IS NOT NULL EXEC(N'ALTER TABLE [Desconto] DROP CONSTRAINT ' + @var17 + ';');
ALTER TABLE [Desconto] DROP COLUMN [Periodicidade];

DECLARE @var18 nvarchar(max);
SELECT @var18 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Desconto]') AND [c].[name] = N'TipoPessoa');
IF @var18 IS NOT NULL EXEC(N'ALTER TABLE [Desconto] DROP CONSTRAINT ' + @var18 + ';');
ALTER TABLE [Desconto] DROP COLUMN [TipoPessoa];

DECLARE @var19 nvarchar(max);
SELECT @var19 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Desconto]') AND [c].[name] = N'Valor');
IF @var19 IS NOT NULL EXEC(N'ALTER TABLE [Desconto] DROP CONSTRAINT ' + @var19 + ';');
ALTER TABLE [Desconto] DROP COLUMN [Valor];

ALTER TABLE [Desconto] ADD [Ativo] bit NOT NULL DEFAULT CAST(1 AS bit);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20260922201351_DescontoComoCatalogo', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [BeneficiarioId] uniqueidentifier NULL;

ALTER TABLE [Usuario] ADD [CpfSolicitado] nvarchar(11) NULL;

CREATE UNIQUE INDEX [IX_Usuario_BeneficiarioId] ON [Usuario] ([BeneficiarioId]) WHERE [BeneficiarioId] IS NOT NULL;

ALTER TABLE [Usuario] ADD CONSTRAINT [FK_Usuario_Beneficiario_BeneficiarioId] FOREIGN KEY ([BeneficiarioId]) REFERENCES [Beneficiario] ([Id]) ON DELETE NO ACTION;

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
DECLARE @var20 nvarchar(max);
SELECT @var20 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Usuario]') AND [c].[name] = N'VersaoCredencial');
IF @var20 IS NOT NULL EXEC(N'ALTER TABLE [Usuario] DROP CONSTRAINT ' + @var20 + ';');
ALTER TABLE [Usuario] ADD DEFAULT (NEWID()) FOR [VersaoCredencial];

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261202213115_AjusteVersaoCredencial', N'10.0.11');

COMMIT;
GO

BEGIN TRANSACTION;
ALTER TABLE [Usuario] ADD [CredenciadoId] uniqueidentifier NULL;

CREATE INDEX [IX_Usuario_CredenciadoId] ON [Usuario] ([CredenciadoId]);

ALTER TABLE [Usuario] ADD CONSTRAINT [FK_Usuario_Credenciado_CredenciadoId] FOREIGN KEY ([CredenciadoId]) REFERENCES [Credenciado] ([Id]) ON DELETE NO ACTION;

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

CREATE INDEX [IX_Mensalidade_CanceladoPorId] ON [Mensalidade] ([CanceladoPorId]);

ALTER TABLE [Mensalidade] ADD CONSTRAINT [FK_Mensalidade_Usuario_CanceladoPorId] FOREIGN KEY ([CanceladoPorId]) REFERENCES [Usuario] ([Id]) ON DELETE NO ACTION;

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

ALTER TABLE [AsaasEventoWebhook] ADD CONSTRAINT [CK_AsaasEvento_Ambiente] CHECK ([AmbienteAsaas] IN ('Sandbox','Production'));

ALTER TABLE [AsaasCobrancaVinculo] ADD CONSTRAINT [CK_AsaasCobranca_Ambiente] CHECK ([AmbienteAsaas] IN ('Sandbox','Production'));

ALTER TABLE [AsaasClienteVinculo] ADD CONSTRAINT [CK_AsaasCliente_Ambiente] CHECK ([AmbienteAsaas] IN ('Sandbox','Production'));

ALTER TABLE [AsaasBaixaFinanceira] ADD CONSTRAINT [CK_AsaasBaixa_Ambiente] CHECK ([AmbienteAsaas] IN ('Sandbox','Production'));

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

