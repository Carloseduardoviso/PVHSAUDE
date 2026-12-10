using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class PackageValidatorTests
{
    internal static bool Run(string repository)
    {
        var reference = Path.Combine(repository, "docs", "sql", "AsaasAmbienteSegregacao-REVISAR-NAO-EXECUTAR.sql");
        var sqlOriginal = File.ReadAllText(reference);
        var temp = Path.Combine(Path.GetTempPath(), "PVHSAUDE-Asaas-CSharp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        var sqlPath = Path.Combine(temp, "migration.sql");
        var manifestPath = Path.Combine(temp, "manifesto.json");
        var baseManifest = new Dictionary<string, object>
        {
            ["ambiente"] = "Sandbox",
            ["bancoAprovado"] = true,
            ["backupVerificado"] = true,
            ["inventarioLegadoAprovado"] = true,
            ["aprovacaoDba"] = true,
            ["janelaAprovada"] = true,
            ["bancoDestino"] = "PVH_Asaas_Sandbox_Homolog",
            ["backupBancoOrigem"] = "PVH_Asaas_Sandbox_Homolog",
            ["databaseIdentity"] = "c0df456a-35ea-444d-a06a-7516a452b5d9",
            ["accountIdentity"] = "a7ed1548-19c0-430d-9875-16bce9ef55c6",
            ["backupSha256"] = new string('A', 64),
            ["backupVerificadoEmUtc"] = "2026-12-10T12:00:00Z",
            ["backupVerificadoPor"] = "DBA-Teste",
            ["aprovacaoId"] = "ASAAS-TESTE-1234",
        };
        int passed = 0;
        bool Check(string name, string script, string? modifiedKey, object? modifiedValue, bool expected)
        {
            File.WriteAllText(sqlPath, script);
            var manifest = new Dictionary<string, object>(baseManifest)
            {
                ["sqlSha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sqlPath)))
            };
            if (modifiedKey is not null)
                manifest[modifiedKey] = modifiedValue ?? "";
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest));
            bool actual;
            try { actual = PackageValidator.Validate(reference, sqlPath, manifestPath); }
            catch (Exception) { actual = false; }
            if (actual != expected)
            {
                Console.Error.WriteLine("FAIL: " + name);
                return false;
            }
            passed++;
            Console.WriteLine("PASS: " + name);
            return true;
        }
        try
        {
            var manifests = new (string Name, string? Key, object? Value, bool Expected)[]
            {
                ("SQL estatico valido",null,null,true),
                ("Sem aprovacao de backup","backupVerificado",false,false),
                ("Sem aprovacao do DBA","aprovacaoDba",false,false),
                ("Sem inventario do legado","inventarioLegadoAprovado",false,false),
                ("Ambiente de producao recusado","ambiente","Production",false),
                ("Hash divergente recusado","sqlSha256",new string('0',64),false),
                ("Banco e backup diferentes recusados","backupBancoOrigem","Outro_Banco",false),
                ("Banco sem identificacao de homologacao recusado","bancoDestino","PVHSAUDE",false),
                ("Identidade de banco e conta iguais recusada","accountIdentity",baseManifest["databaseIdentity"],false),
                ("Backup sem hash recusado","backupSha256","",false),
                ("Backup sem operador recusado","backupVerificadoPor","",false),
                ("Sem aprovacao rastreavel recusado","aprovacaoId","",false)
            };
            foreach (var test in manifests)
                if (!Check(test.Name, sqlOriginal, test.Key, test.Value, test.Expected)) return false;

            var changedSql = new (string Name, string Extra)[]
            {
                ("SQL de insercao automatica de marcador rejeitado","INSERT INTO [AsaasAmbienteBanco] ([Id]) VALUES (1);"),
                ("Atualizacao financeira indevida","UPDATE [AsaasBaixaFinanceira] SET [Id]=1;"),
                ("Exclusao financeira indevida","DELETE FROM [AsaasEventoWebhook];"),
                ("Criacao de tabela nao autorizada","CREATE TABLE [PagamentoExtra] ([Id] int);"),
                ("Truncamento indevido","TRUNCATE TABLE [AsaasCobrancaVinculo];"),
                ("Execucao SQL dinamico indevido","EXEC(N'UPDATE [AsaasBaixaFinanceira] SET [Id]=1');"),
                ("Alteracao em tabela nao autorizada","ALTER TABLE [Credenciado] ADD [CampoTeste] int NULL;")
            };
            foreach (var test in changedSql)
                if (!Check(test.Name, sqlOriginal + "\n" + test.Extra, null, null, false)) return false;

            var changedContent = new (string Name, string Old, string New)[]
            {
                ("Alteracao sutil de campo","nvarchar(16)","nvarchar(15)"),
                ("Mudanca de valor padrao","DEFAULT N'Sandbox'","DEFAULT N'Production'"),
                ("Operacao inserida em comentario","BEGIN TRANSACTION;","BEGIN TRANSACTION;\n-- ALTER TABLE [Credenciado]"),
                ("Fim de linha divergente","BEGIN TRANSACTION;","BEGIN TRANSACTION; ")
            };
            foreach (var test in changedContent)
            {
                if (!sqlOriginal.Contains(test.Old, StringComparison.Ordinal)) throw new InvalidOperationException("Fixture ausente.");
                if (!Check(test.Name, sqlOriginal.Replace(test.Old,test.New,StringComparison.Ordinal),null,null,false)) return false;
            }
            Console.WriteLine("PASS: " + passed + "/23 cenarios C# offline; sem SQL ou HTTP.");
            return passed == 23;
        }
        finally
        {
            Directory.Delete(temp, true);
        }
    }
}
