# PVH - ensaio SQL concreto, exclusivamente sintetico - 27/12/2026

Resultado: SYNTHETIC_SQL_FIXTURE_PASSED. Este documento complementa Asaas-Production-BackupRestore-Fixture.md, Asaas-Production-BackupRestore-Runner.md e o runbook de release. O gate operacional permanece NO-GO. O ensaio nao e backup da producao, nao comprova recuperacao independente da VPS, nao habilita o Asaas.

## Artefatos e escopo

- Base PVH local 8c20cf69c8d16ad291e3f3baf59de2e75003aa33.
- scripts/Invoke-PvhSqlBackupRestoreFixture.ps1 SHA256 1A1DB12EADE4B38DBCB95326BCD76C95D9B3A0D98FBBA338C7E7B0346E91B71C.
- scripts/PvhSqlBackupRestoreFixture.Guards.psm1 SHA256 04562A4FF1EA22D202ADD84A7FF2C5A3174DA47A1AB3216CF558BFC50B53A429.
- scripts/Test-PvhSqlBackupRestoreFixture.Guards.ps1 SHA256 3E59391E8A879939657E8DD4F517F04216DAE3BD98C919FBFD5FAEF7C7B39B90; .gitattributes local preserva bytes exatos.
- Imagem SQL Server 2022 Developer local/cache, sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f, linux/amd64, sem pull. Licenca aceita somente para fixture sintetica; nunca restaurar uma base real de producao em Developer.
- Rede interna propria, dois containers e volume GUID, sem bind ou portas publicadas, CA privada efemera e SAN unico, credencial sintetica descartavel. Sem acesso a PVHSAUDE operacional, RAC_Isolated, Asaas, VPS, rede externa ou dados de pacientes.

## Revisao e evidencias

A suite PowerShell pura do snapshot final aprovou 324/324 testes, exit 0. Inclui negativa CA/SAN, identidade criptografica/endpoint, metadados Docker 29.10.2 estritos, pin de recursos, topologia IPv4 interna e sem gateway padrao, checksum, propriedade, cancelamento, cleanup e privacidade dos diagnosticos. Revisoes independentes confirmaram ausencia de P0/P1 na versao final. Ensaios anteriores falharam fechados em espera de recursos, classificacao TLS, representacao Linux MachineName, metadados IPv6, aliases explicitos e gateway interno; as correcoes foram justificadas por fonte oficial e testes RED, sem flexibilizar qualquer TLS ou guarda. A tentativa anterior deste hash foi adiada no preflight por ACTION_PRESENT, sem iniciar o runner.

Em 27/12/2026, apos backup/monitor RAC natural concluido, o preflight confirmou zero residuos, imagem local correta e tres amostras com intervalos de oito segundos: CPU 12/9/8%, RAM livre 11818236/11804108/11801300 KiB, zero ACTION e zero workers ociosos. O runner manteve guardas proprias (primeira CPU 7/16/2, RAM 11799204/11793760/11794892 KiB; ultima CPU 7/14/22, RAM 11704252/11703288/11700648 KiB, todas ACTION0/idle0).

Ensaio 83f4dd2e3c9245569db6db6c075e2c18, iniciado 06:48:46 UTC (02:48 local), processo exit 0. CA desconhecida e nome incorreto rejeitados; TLS estrito autenticado, instancia e endpoint vinculados com os tres flags true, CA e SAN validados em todos os recibos. Plan SHA256 A1660F05B07ED3E7C5E0CFAED8E67F2EE389830DE3059CFC9FE95BA472F30151; EndpointBinding SHA256 7C9BB55972449F3BFAD17D10B3E6BB51E01700692546CAD083DA948BFE4A3FE2. Backup sintetico 3461120 bytes, SHA256 4D34EBB1DCFE13393CEE9F5B79AA04AEA83CDC3204CFE7C7D98E3FE94F5A078C. Schema origem/restaurado SHA256 8FBE12557182F3095109DDA0EED87082A6E9CA071DE203A6C8ABD8B1455F9285.

| Fase | Horario UTC | Resultado |
| --- | --- | --- |
| SOURCE_ID | 06:51:36 | Fonte sintetica identificada, TLS e schema verificados. |
| NEW_BACKUP_CHECKSUM | 06:52:09 | COPY_ONLY CHECKSUM, artefato novo protegido no volume proprio. |
| VERIFYONLY_CHECKSUM | 06:52:49 | Verificacao checksum e mesmo artefato aprovados. |
| RESTORE_DISTINCT | 06:53:22 | Banco de destino distinto ausente antes do restore, sem REPLACE. |
| INTEGRITY_SCHEMA | 06:53:46 | DBCC e schema do restaurado validados, mesmo digest. |
| ROLLBACK_CLEANUP | 06:54:18 | Original sintetico preservado ate cleanup; recursos proprios removidos. |

CleanupConfirmed=true; consulta posterior independente por label e pasta propria confirmou 0 containers, 0 redes, 0 volumes, 0 diretorios privados residuais; nove servicos RAC ativos, tres healthy. OperationalBackupVerified=false e CanOperate=false. A fixture foi removida integralmente; o arquivo de 3,46 MB nao e backup persistente e nao deve ser usado para DR.

## Proximos passos de producao (ainda pendentes)

1. Rever a topologia efetiva atual da VPS e os artefatos candidatos de manutencao TLS; ensaiar o candidato SQL/API e healthcheck sem aplicacao automatica de migrations e com schema/ledger invariantes. Fixar imagens/configuracoes originais e rollback; preservar homologacao compartilhada e volumes. Nao confiar em flags declarativas como evidencias de execucao.
2. Validar snapshot/rollback atual, janela e autorizacao de manutencao antes de qualquer mudanca controlada. Exigir TLS estrito na conexao real e identidade exata do SQL/DB. Nao usar -C, TrustServerCertificate=True ou bypass.
3. Backup real protegido com checksum e validacao de lineage, criptografia antes de transferir, acesso SFTP confiavel e custodia independente; validar restauracao real em ambiente adequadamente licenciado e separado, sem dados pessoais em logs ou chat.
4. Confirmar conta/credenciais Asaas de producao segregadas, autenticacao do webhook, migracoes/release controlados, monitoramentos e aceite. Ativacao e cobrancas reais continuam bloqueadas ate evidencias aplicaveis.
