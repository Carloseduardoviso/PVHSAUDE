# PVH — ensaio técnico da API e SQL com TLS estrito (27/12/2026)

**SYNTHETIC_API_TLS_PASSED.** O gate operacional continua **NO-GO**. Este ensaio usa exclusivamente SQL Server Developer descartável, esquema de teste sem dados reais, e a API candidata. Não habilita Asaas real, não valida cobrança e não executa migrations na produção.

## Artefatos e escopo

- Base PVH local aa7fcb6bfac3538f563e4ceeab94682e37834fd4. API publicada offline, DLL SHA256 FAA277A560FF2E8E4A0DE031050F16E38F098C27E6EED691F63492E8BBF3C4B5. Contexto de build 89 arquivos allowlist, SHA256 37DBBE58E03A8878A02C671B90E55F8CE1A9B6DE5937BA45B4369D088947A820, configuração vazia.
- Imagens oficiais Microsoft linux/amd64 aprovadas para o teste: SDK 10.0.405 sha256:18f02aea0d72255a99c7477c33cd4455edc1aa2bc610ac60278fe56d0880d9ca; ASP.NET 10.0.16 sha256:3ffdf0657148df352d2154424a051dc1db6be4ace53f55399a683ca78d44d2d6. Imagem API base local sha256:17bfe304124e5b39ba681185e0bc80f1aeeeedc1981f533ab41545117d91fe1b; SQL 2022 Developer sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f. Build em cache sem upload de código, sem pull durante o ensaio.
- Helper independente, executado somente com argumento fixo `--run-synthetic`, entrada sintética privada, banco GUID, identidade de rede e arquivos exatos, login exclusivo com papéis limitados ao banco descartável, TLS obrigatório e CA confiável, sem portas publicadas/volume host, sem credenciais reais. API somente leitura, migração de startup explícita desativada, Asaas/mensageria desativados, sem comunicação externa.
- O arquivo SQL de evidência original (60 migrations) permanece intacto, SHA256 C87D61CFADCC3D7817ED99E47039EFE0715287C5CFA10DCE25EED0E839D5B146. **Não é executado.** A tentativa preliminar de executar SQL achatado falhou fechada (opções de sessão, depois referências de colunas na mesma batch); não reutilizar os runners legados de diagnóstico. O candidato aprovado executa o serviço EF Core `IMigrator.MigrateAsync` original, por alvo explícito, sem alteração das migrations da aplicação.
- Catálogo original 61 IDs SHA256 985E9C766E35BB7C9F7D88D36C4C6CFADF540C3D01D22C35443F1586760B1321; prefixo autorizado 60 SHA256 0C5148EEAD7300091EE6E76F593615CB164B05502042652BFE4B965D89E1A026. Última aplicada 20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas. Única pendente 20261226233733_AsaasProductionPersistenciaSegregada. Nenhuma migração operacional.
- Helper V2 publicado offline: 69 arquivos, manifesto SHA256 633ECF46E90216F10E0D2FF84D4F897B4CEE548A81CFC92ACFD8E1ACA14D631E; DLL 7931555143B9F965CA60FADEA17925BB86869AEC1FCCA5EF35570C6404773335. Assemblies Infra.Data, EF Core, EF SqlServer e SqlClient idênticas ao build API. O contexto e artefatos binários ficam somente na área de auditoria local; nenhuma chave, arquivo de credencial, configuração operacional, log bruto, backup ou binário incluído neste commit.

## Revisão e testes

V1: 87 testes puros do helper e 57 guardas. O primeiro ensaio EF chegou a TLS/isolamento, mas foi bloqueado em SQL_IDENTITY ordinal 0, sem migration. V2 acrescentou conversões SQL explícitas de tipos, validação estrita de tipos/nulos por ordinal 00–34 e diagnóstico limitado. Preservou todas as condições de identidade e as 18 guardas de recursos/API/SQL. Não foi comprovado que o erro V1 era especificamente de tipo; não foi necessário flexibilizar qualquer condição, e V2 passou.

V2: build/restauração offline exit 0; **236/236** testes puros do helper, **184/184** guardas PowerShell (inclui 127 novas rejeições/recibos controlados). Revisão independente antes de um único ensaio. Artefatos finais SHA256:

| Arquivo | SHA256 |
|---|---|
| scripts/Invoke-PvhApiTlsCandidateFixture.EfRuntimeIdentityV2.ps1 | 15C60EAF32414883A4CE6ABF826B47D0B08F1546AFBADF05AAC16FF7BB9BD62B |
| scripts/PvhApiTlsCandidateFixture.EfRuntimeIdentityV2Guards.psm1 | 5D619CA79A4D63DFC5780845096FEEBE98AAC9C8F195EADFCEDD7D429577FBFE |
| scripts/Test-PvhEfRuntimeFixture.IdentityV2Guards.ps1 | 72DBB7A1E955DD632807AB69129C24B48410B653576139D1C3AAA0A1B87ACF7A |
| scripts/Run-PvhApiTlsCandidateGuarded.EfRuntimeIdentityV2.ps1 | 131720245115FC4663979C5E413F94D6AA88548DBCAACF0AE74864387DF61F28 |
| scripts/Prepare-PvhEfRuntimeFixtureIdentityV2.ps1 | 0855C44A889B71E5D5D18557DB716460A97FAD993BBAF50C443670E3A3868FF7 |
| tests/PvhApiTlsMigrationFixtureIdentityV2/Program.cs | 3B51AADDBF5E3B76191829BD899FDECDF98BA2E67CB6DA3F0DA978E7E530C112 |
| tests/PvhApiTlsMigrationFixtureIdentityV2/SelfTest.cs | B7924B2DC2E0CB3A0E9284C5489A258D091F42BA653AC30AEDF19C10EB6ED95C |

## Ensaio real do candidato, em ambiente sintético

Run b8df3fba54fa460fb97ff137726e747b, exit 0. Guardas 3 amostras de oito segundos (preflight CPU 3/3/0, RAM livre 10333140/10237588/10242160 KiB; baseline CPU 23/5/1, RAM livre 10233428/10236484/10304536 KiB; ACTION=0 e idle=6). Resíduos antes 0/0/0/0/0.

- SchemaSessionVerified=true, SchemaApplied=true, MigrationProgress Valid=true LastCompleted=60 ActiveIndex=null Complete=true. EfRuntimeReceipt Valid=true Success=true IdentityVerified=true; 60 recibos BEGIN/END confirmados após ledger e sessão, última migration pendente.
- TlsLoginVerified=true, InstanceIdentityVerified=true, EndpointBindingVerified=true. CA efêmera SHA256 DA661EBAE76F6C064DA64E771CF96717B4207744560501D8F6F8A7626089D9F6, imagem API confiável efêmera sha256:ddfbf3b4b2a0d81025ce229eb21ab770e68cc9649d2ee7b4dff836bcfd435429.

| Variante | Health | Consulta SQL real da API | Resultado |
|---|---:|---:|---|
| UNTRUSTED_CA | 200 | 500 | CA desconhecida rejeitada (categoria específica verificada) |
| WRONG_SAN | 200 | 500 | Nome/SAN errado rejeitado (categoria específica verificada) |
| TRUSTED | 200 | 200 | Conexão SQL com criptografia e sessão da API confirmada |

UnknownCaRejected=true, WrongSanRejected=true, TrustedApiSqlVerified=true. A consulta de planos públicos sintéticos acessou o SQL com login de somente leitura; o health isolado não foi usado como prova de acesso ao banco.

Fingerprint antes = depois, exatamente:
```
55F40C344C9DA79E84C8DE608E064500A5BFFC89784201EEFCBCB6049E158805|8344950E28EF9B96B188F953688C202A1B0DCEFBA66CDD5144DD80FB318CA113|60|38
```
Schema e ledger permaneceram iguais (60 migrations, 38 no último contador do fingerprint). CleanupConfirmed=true, resíduos depois 0/0/0/0/0, EXIT=0. Stage terminal API_ROLLBACK; FailureCode=UNCLASSIFIED é o campo padrão não limpo no sucesso, não representa falha porque o estado terminal e exit são PASS, e o recibo EF Failure=null. OperationalHomologation=false, CanOperate=false.

## Próximas condições — produção NO-GO

O ensaio fecha a lacuna de funcionamento técnico sintético TLS da API; não comprova configuração do VPS. Ainda são necessários TLS confiável do SQL operacional, recuperação independente e backup real criptografado autorizado com restauração isolada e acesso seguro, inspeção do commit implantado e configuração de produção, credenciais Asaas configuradas de modo seguro, homologação externa e autorização específica para ativação. Não restaurar produção em SQL Developer; não executar os scripts em ambiente real. O backup/restore sintético anterior está documentado separadamente e não foi repetido neste ensaio.
