# PVH — contrato declarativo de ensaio de backup/restauração isolado

Base 3722ec0d8c7fee0dffc8e3df935092fa8ae147c8. Complementa Asaas-Production-Release-Runbook-20261226.md (gates A e B). **NO-GO operacional. Nenhum backup, SQL, TLS real, restore ou conexão financeira foi executado neste incremento.**

## Contrato e limites

A suíte Tools.Asaas, entrada literal única `testar-backup-restore-fixture`, usa exclusivamente valores sintéticos fixos em memória. Não recebe string de conexão, credenciais ou opções de execução, não abre o banco/arquivo/rede e não expõe segredos. O código novo não altera o dispatcher operacional existente, as configurações, compose, backup-sqlserver.sh, migrations, startup ou gates financeiros. O contrato interno valida:

- Run, origem e destino como GUIDs não vazios, todos distintos; nomes canônicos exatos PVHBackupSrc_ e PVHBackupDst_ com GUID individual, e endpoint <run>.fixture.invalid. Não resolve DNS nem aceita PVHSAUDE/host real.
- Backup path derivado do GUID do run sob /var/opt/mssql/backup/pvh-fixture-<runN>.bak; sem caminhos livres, aliases, traversal ou sobreposição declarada. Não comprova presença, ausência, permissões, symlink/hardlink, resolução física ou exclusividade real.
- Opção SqlConnectionEncryptOption.Mandatory/Strict tipada, TrustServerCertificate explicitamente false no plano, hash SHA256 da CA declarado, canonical uppercase hex não zero. Não existe parsing de conexão, verificação criptográfica de cadeia, SAN, certificado, identidade SQL ou credencial; os predicados são declarações sintéticas. O hash do plano não é assinatura ou autenticidade.
- Pin SHA256 determinístico de versão/identidades/nomes/caminho/TLS/CA/UTC, validade máxima de duas horas, seis receipts com fases e IDs únicos na ordem SOURCE_ID, NEW_BACKUP_CHECKSUM, VERIFYONLY_CHECKSUM, RESTORE_DISTINCT, INTEGRITY_SCHEMA, ROLLBACK_CLEANUP. Mesmo plano/run/origem/destino/caminho/CA/SAN, UTC crescente, nenhum receipt futuro, timestamps UTC.
- Mesmo hash e tamanho (de 1 byte a 16 GiB para fixture) entre backup, verify, restore, integrity e cleanup; hash de schema declarado idêntico em origem, integridade e source-preserved. Rejeita claims indevidos por fase, falhas, falta de checksum/VERIFYONLY, exclusividade, destino inexistente antes, integridade ou cleanup, alteração de hash/tamanho/schema, aliases/IDs repetidos e troca de plano. Reexecutar a mesma avaliação é determinístico, não substitui registro persistente anti-replay.
- Apenas DeclaredFixtureComplete pode ser true. OperationalBackupVerified, TlsActuallyVerified e CanExecute são sempre false. Não é operador, autorização, software de backup, custódia, integridade real ou homologação.

## Evidências locais

RED em segunda janela natural após ACTION1: guard RAM 8916904/8892196/8883080 KiB, CPU 15/12/13%, zero ACTION, zero idle worker, disco 153 GB. Restore de cache somente local exit 0 (316 ms), Release 3,20 s exit 1, 0 avisos/15 erros CS0246/CS0103 esperados exclusivamente por tipos e policy inexistentes. Sem SQL/rede.

GREEN: guard RAM 8984992/8890528/8874004 KiB, CPU 19/24/21%, zero ACTION, zero idle worker, disco 152 GB. Build Release sem restore novo, exit 0, 4,65 s, 0 avisos/0 erros. Todas as suites chamadas explicitamente, sem executar comandos operacionais:

| Suite | Cenários | Falhas |
| --- | ---: | ---: |
| testar-backup-restore-fixture | 77 | 0 |
| testar-sql-producao | 19 | 0 |
| testar-auditoria-sql | 8 | 0 |
| testar-configuracao | 18 | 0 |
| testar-producao | 17 | 0 |
| testar-pacote | 23 | 0 |
| **Total (excluindo linhas de resumo)** | **162** | **0** |

Os testes originais do pacote criam e eliminam unicamente uma fixture temporária, sem SQL/HTTP. A nova suite não cria arquivos. Os testes de políticas de SQL não abriram banco. Nenhum comando de auditoria real ou de implantação foi chamado.

## Próxima etapa proposta: consumidor real de fixture, ainda não aprovado/executado

1. Antes de implementação, revisão e autorização de uma instância SQL descartável em rede interna exclusiva sem bind de host, sem compartilhamento/reuso de volume, portas, dataset, configuração ou credenciais do SQL/RAC/PVH existente. Gate mínimo **RAM livre 8 GiB** em três amostras, CPU <80%, zero ACTION e workers comprovadamente ociosos; espaço para backup+restore+limpeza. Não instalar, baixar imagem, iniciar Docker, tocar container alheio ou modificar serviço de host sem autorização específica. Se host/container indisponível, adiar para outro ambiente SQL Server isolado explicitamente fornecido com TLS confiável; LocalDB não substitui o ensaio real de TLS/backup/restore.
2. Criar CA efêmera exclusiva e certificado de servidor cuja SAN corresponda exatamente ao alias do run, ambos limitados à fixture. Aprovisionar chave privada somente em volume restrito da fixture, jamais imprimir ou reutilizar; cliente de teste confiando exclusivamente na CA por trust store do próprio cliente/container descartável, **sem modificar confiança do host**. Certificados próprios eliminados no cleanup; registrar metadados públicos/digest da CA e cert, datas e SAN. Verificar nome, CA, cadeia, prazo, TLS obrigatório e negativos de certificado errado/nome errado (rejeição antes de qualquer SQL, sem TrustServerCertificate=true nem sqlcmd -C).
3. Usar identidade administrativa efêmera de fixture apenas para provisionamento de DB source, identidades de backup/restore limitadas à instância, segregação do SQL runtime e nenhuma permissão em banco externo. Credencial gerada/manuseada em memória ou fonte efêmera protegida, jamais argv, stdout, stderr, shell history ou Git. Verificar container identity, endpoint, banco exato e run GUID por marcador sintético; aceitar somente nomes/caminhos da policy. Provar destino inexistente; garantir volume/pasta exclusiva sem links nem permissões compartilhadas. Não usar auth/identidade da produção.
4. Sem aceitar comando SQL livre, construir passos fixos, parâmetros/identificadores estritamente validados. Sem overwrite/REPLACE/reuso de mídia, backup COPY_ONLY + CHECKSUM para arquivo exclusivo novo; capturar metadata e SHA256/bytes do mesmo artefato em caminho canônico. Provar RESTORE VERIFYONLY com CHECKSUM, conteúdo e header/filelist correspondentes à origem, tamanho/hash iguais. Restaurar **apenas** para nome/arquivos físicos exclusivos de destino com MOVE; impedir alvo existente ou alias, não modificar a origem. Verificar DB atual por conexão TLS, cadeia source/run e identidade física distinta; schema/ledger/fixture sentinel apenas sintético, integridade DBCC CHECKDB e controles de conteúdo sintético.
5. Gerar receipts das operações observadas com horários UTC, identidade e hashes, sem dados/valores de configuração. Provar falha fechada em path/target trocados, arquivo alterado, destino pré-existente, CA/SAN erradas, falha do checksum (em cópia própria descartável) e falha de recuperação; não avançar nem gerar receipt de sucesso falso. Cleanup por lista exata de recursos GUID da própria fixture em finally, preservar origem até prova de invariância, remover apenas recursos criados, zero vestígio e nenhuma alteração aos serviços/volumes existentes. Retenção/descarte de artefato conforme plano; não remover nenhum backup real.
6. Só após ensaio real + revisão independente do consumidor, definir um procedimento de backup real (não reaproveitar a aceitação exclusiva da fixture como permissão). Backup real do VPS segue bloqueado pela falha ODBC18 em TLS, mesmo com consentimento específico para backup por rota segura. Exige evidência de rota existente e protocolo operacional testado, custódia criptografada, destino de recuperação isolado e autorização apropriada. Não alterar certificados/configuração do VPS nesta etapa; plano de manutenção TLS deverá ser submetido separadamente se não houver rota de confiança disponível.

Este documento registra apenas preparo técnico local. Não modifica a decisão NO-GO nem declara o backup de produção concluído.
