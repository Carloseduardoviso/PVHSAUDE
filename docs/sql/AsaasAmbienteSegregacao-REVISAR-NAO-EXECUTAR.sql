BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    ALTER TABLE [AsaasEventoWebhook] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    ALTER TABLE [AsaasCobrancaVinculo] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    ALTER TABLE [AsaasClienteVinculo] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    ALTER TABLE [AsaasBaixaFinanceira] ADD [AmbienteAsaas] nvarchar(16) NOT NULL DEFAULT N'Sandbox';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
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
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    EXEC(N'ALTER TABLE [AsaasEventoWebhook] ADD CONSTRAINT [CK_AsaasEvento_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    EXEC(N'ALTER TABLE [AsaasCobrancaVinculo] ADD CONSTRAINT [CK_AsaasCobranca_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    EXEC(N'ALTER TABLE [AsaasClienteVinculo] ADD CONSTRAINT [CK_AsaasCliente_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    EXEC(N'ALTER TABLE [AsaasBaixaFinanceira] ADD CONSTRAINT [CK_AsaasBaixa_Ambiente] CHECK ([AmbienteAsaas] IN (''Sandbox'',''Production''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210201456_AsaasAmbienteSegregacao'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210201456_AsaasAmbienteSegregacao', N'10.0.11');
END;

COMMIT;
GO
