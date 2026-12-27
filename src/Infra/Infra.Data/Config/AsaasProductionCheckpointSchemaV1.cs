namespace Infra.Data.Config;

/// <summary>Immutable SQL-managed schema V1. Never edit after registration; create a subsequent migration.</summary>
public static class AsaasProductionCheckpointSchemaV1
{
    public const string CreateTable = """
        CREATE TABLE dbo.AsaasProductionCheckpointHistory(
            ApprovalId uniqueidentifier NOT NULL,
            Sequence bigint NOT NULL,
            DatabaseIdentity uniqueidentifier NOT NULL,
            AccountIdentity uniqueidentifier NOT NULL,
            GrantSha256 char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
            PayloadSha256 char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
            TerminalStop bit NOT NULL,
            RecordedUtc datetime2 NOT NULL CONSTRAINT DF_AsaasCheckpoint_RecordedUtc DEFAULT SYSUTCDATETIME(),
            CONSTRAINT PK_AsaasProductionCheckpointHistory PRIMARY KEY(ApprovalId,Sequence),
            CONSTRAINT CK_AsaasCheckpoint_Identity CHECK(ApprovalId<>'00000000-0000-0000-0000-000000000000'
                AND DatabaseIdentity<>'00000000-0000-0000-0000-000000000000'
                AND AccountIdentity<>'00000000-0000-0000-0000-000000000000' AND DatabaseIdentity<>AccountIdentity),
            CONSTRAINT CK_AsaasCheckpoint_Sequence CHECK(Sequence>0),
            CONSTRAINT CK_AsaasCheckpoint_Hashes CHECK(LEN(GrantSha256)=64 AND LEN(PayloadSha256)=64
                AND GrantSha256 NOT LIKE '%[^0-9A-F]%' AND PayloadSha256 NOT LIKE '%[^0-9A-F]%'
                AND GrantSha256<>REPLICATE('0',64) AND PayloadSha256<>REPLICATE('0',64))
        );
        """;

    public const string ProtectHistory = """
        CREATE TRIGGER dbo.AsaasProductionCheckpointHistoryImmutable
        ON dbo.AsaasProductionCheckpointHistory INSTEAD OF UPDATE, DELETE AS
        BEGIN
            THROW 51141,'Checkpoint history is append-only',1;
        END;
        """;

    public const string CreateProcedure = """
        CREATE PROCEDURE dbo.AsaasProductionCheckpointCommit
          @approval uniqueidentifier,@db uniqueidentifier,@account uniqueidentifier,
          @grant varchar(8000),@sequence bigint,@payload varchar(8000),@stop bit
        AS
        BEGIN
          SET NOCOUNT ON;
          SET XACT_ABORT ON;
          IF @@TRANCOUNT<>0 RETURN 2;
          IF @approval IS NULL OR @approval='00000000-0000-0000-0000-000000000000'
             OR @db IS NULL OR @account IS NULL OR @db=@account
             OR @db='00000000-0000-0000-0000-000000000000' OR @account='00000000-0000-0000-0000-000000000000'
             OR @sequence IS NULL OR @sequence<=0 OR @stop IS NULL OR @grant IS NULL OR @payload IS NULL
             OR DATALENGTH(@grant)<>64 OR DATALENGTH(@payload)<>64 OR LEN(@grant)<>64 OR LEN(@payload)<>64
             OR @grant COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9A-F]%'
             OR @payload COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9A-F]%'
             OR @grant=REPLICATE('0',64) OR @payload=REPLICATE('0',64) RETURN 1;
          BEGIN TRY
            BEGIN TRANSACTION;
            DECLARE @lock int;
            EXEC @lock=sp_getapplock @Resource='Asaas:Production:CheckpointHistory',
              @LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=5000;
            IF @lock<0 OR NOT EXISTS(SELECT 1 FROM sys.databases WHERE database_id=DB_ID() AND delayed_durability=0)
              OR (SELECT COUNT_BIG(*) FROM dbo.AsaasAmbienteBanco WITH (UPDLOCK,HOLDLOCK))<>1
              OR NOT EXISTS(SELECT 1 FROM dbo.AsaasAmbienteBanco WITH (UPDLOCK,HOLDLOCK)
                 WHERE Id=1 AND AmbienteAsaas COLLATE Latin1_General_100_BIN2='Production'
                   AND DatabaseIdentity=@db AND ContaAsaasIdentidade=@account)
            BEGIN ROLLBACK; RETURN 2; END;
            DECLARE @oldSeq bigint,@oldGrant char(64),@oldPayload char(64),@oldStop bit,@oldDb uniqueidentifier,@oldAccount uniqueidentifier;
            SELECT TOP(1) @oldSeq=Sequence,@oldGrant=GrantSha256,@oldPayload=PayloadSha256,
              @oldStop=TerminalStop,@oldDb=DatabaseIdentity,@oldAccount=AccountIdentity
              FROM dbo.AsaasProductionCheckpointHistory WITH (UPDLOCK,HOLDLOCK)
              WHERE ApprovalId=@approval ORDER BY Sequence DESC;
            IF @oldSeq IS NOT NULL AND
               (@oldDb<>@db OR @oldAccount<>@account OR @oldGrant COLLATE Latin1_General_100_BIN2<>@grant
                 OR @oldSeq>@sequence OR (@oldStop=1 AND @stop=0)
                 OR (@oldSeq=@sequence AND (@oldPayload COLLATE Latin1_General_100_BIN2<>@payload OR @oldStop<>@stop)))
            BEGIN ROLLBACK; RETURN 1; END;
            IF @oldSeq IS NULL OR @oldSeq<@sequence
              INSERT dbo.AsaasProductionCheckpointHistory(ApprovalId,Sequence,DatabaseIdentity,AccountIdentity,GrantSha256,PayloadSha256,TerminalStop)
              VALUES(@approval,@sequence,@db,@account,@grant,@payload,@stop);
            COMMIT TRANSACTION WITH (DELAYED_DURABILITY=OFF);
            RETURN 0;
          END TRY
          BEGIN CATCH
            IF XACT_STATE()<>0 ROLLBACK;
            THROW;
          END CATCH
        END;
        """;

    public const string Down = """
        IF EXISTS(SELECT 1 FROM dbo.AsaasProductionCheckpointHistory)
          THROW 51142,'Checkpoint history must not be dropped',1;
        DROP PROCEDURE dbo.AsaasProductionCheckpointCommit;
        DROP TABLE dbo.AsaasProductionCheckpointHistory;
        """;
}
