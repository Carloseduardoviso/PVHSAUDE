# PVH — terceira janela do healthcheck SQL: identidade validada e bloqueio do login fictício (27/12/2026)

**Estado: PENDENTE; healthcheck TLS ainda não homologado. NO-GO operacional.** Complementa as evidências iniciais e V2; nenhum acesso à VPS, dado real, backup, EF, pagamento ou alteração operacional.

## V3: correção limitada e testes puros

A causa V2 foi a representação Go de duração no template Docker (metadados JSON numéricos e comando exatos), não erro do healthcheck. V3 separou o guarda proprietário/estado/volumes de cleanup do guarda semântico, e aceita somente cinco campos JSON observados (comando exato e quatro números em ns), sem aceitar StartInterval ausente como valor livre, ou texto/duração arbitrária. O cleanup somente permite recursos próprios com identidade/montagens/volumes e estado exatos; running exige rede/membros próprios, created/exited sem força.

- Rascunho V3 inicial: module SHA 6EFE14E08CEEBD63BA8B0A661F0A41396E8B91F505420AEC46C6AC19B10BDD16; runner E8A8538D6B15F9231E10A889F9CA48CA849ED1DBCB286F3337D5A12774FC4F63. Primeiro teste V3 exit 1 antes dos casos, função original não visível devido a Import-Module aninhado com -Force; suíte original 60/60 exit 0.
- Correção revisada e reversível: apenas retirar -Force da importação aninhada; runner altera somente hash de módulo. Module final scripts/PvhSqlHealthTrustFixture.RuntimeMetadataV3.psm1 SHA **98466887FBD3D9CC06B0F65F72E25FEE0AEE118814E0B3500FF0F9BCE70F5574**; runner scripts/Invoke-PvhSqlHealthTrustFixture.V3.ps1 SHA **9254C6B6AAC51FB8648161B349B4222D3E7CB63365CD02F457005C47AC4E3731**. Reversão textual exata aos hashes iniciais. Teste scripts/Test-PvhSqlHealthTrustFixture.RuntimeMetadataV3.ps1 SHA **3AAACDB68A8501C9FC8E5A7A03FA2755CDBFCEDAEFD350234D786EB3DEC3407C** inalterado, guardas antigos EDC3FA.../F95D20... intactos.
- PowerShell 7, regressão original 60/60, suplementar 44/44, dois exit 0 após correção. Sem execução Docker/SQL no teste puro.

## V3: execução concreta, janela sintética exclusiva

Runner exato autorizado, base main/worktree d170f0267c61d345dad2329ce3bbef702e729f13. Processo exit 2, 156 s. State=SYNTHETIC_SQL_HEALTH_TRUST_BLOCKED, Stage=HEALTH_LOGIN, FailureCode=HEALTH_LOGIN_FAILED.

- OriginalImageIdentity=true, TrustedImageIdentity=true, SqlIdentityVerified=true, PrepUidSecretVerified=true, BaseUidSecretVerified=true. A imagem candidata foi construída apenas com CA pública, o usuário/entrypoint/cmd original foi preservado; o servidor sintético base foi iniciado e o cliente ODBC separado verificou identidade SQL estrita. A leitura do segredo pelo usuário mssql foi validada na preparação e no container base, antes da conexão administrativa. Os metadados do healthcheck passaram na V3.
- CandidateUidSecretVerified=false, UidSecretVerified=false, UnknownCaRejected=false, WrongSanRejected=false, RealHealthVerified=false, HealthStatus=NOT_CHECKED. Nenhuma destas fases foi atingida; não é evidência de TLS negativo ou health positivo.
- TrustedImage sha256:aa8b2f1c8c61aaf7ea4435fc954c21ac16d17021ffbf7d78c1f9aa4cac1f858e; CA pública SHA256 21B8BA0D4BFFC51E179949E7F8F8D44CACB0F7AA5C18C4E1E04D5EE1E524CE09; BindingSha256 090A577F587CCA5E044AFD0C9D21F8B91EADA965406AF6FEF7E0D26AE5B23F82.
- **CleanupConfirmed=true**, ResidualBefore=0/0/0/0/0, ResidualAfter=0/0/0/0/0. OperationalHomologation=false, CanOperate=false. Slot liberado para RAC; sem retry.

## Diagnóstico estático e proposta de investigação V4 (não implementada)

O batch atual agrega verificação de login GUID inexistente, CREATE LOGIN, EXECUTE AS LOGIN, sete predicados de ausência de papel/permissão, REVERT e marcador. O runner só recebeu HEALTH_LOGIN_FAILED: **não comprova** se falhou criação, política de senha, impersonação, verificação de papel/permissão, ou cardinalidade/saída do marcador. Não é aceitável inferir a causa a partir desse código genérico.

Sintaxe CREATE LOGIN com PASSWORD=N'...', CHECK_POLICY=ON e database default já passou no ensaio API/SQL V2 com outro login fictício. A presente fixture usa master e não mapeia um usuário de aplicação. As funções IS_SRVROLEMEMBER, IS_MEMBER e HAS_PERMS_BY_NAME podem retornar NULL por condições de contexto/visibilidade; o guarda atual trata NULL como falha e isso deve ser preservado. Referências [CREATE LOGIN](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-login-transact-sql), [EXECUTE AS](https://learn.microsoft.com/en-us/sql/t-sql/statements/execute-as-transact-sql), [IS_SRVROLEMEMBER](https://learn.microsoft.com/en-us/sql/t-sql/functions/is-srvrolemember-transact-sql), [IS_MEMBER](https://learn.microsoft.com/en-us/sql/t-sql/functions/is-member-transact-sql) e [HAS_PERMS_BY_NAME](https://learn.microsoft.com/en-us/sql/t-sql/functions/has-perms-by-name-transact-sql).

Proposta estrita: separar o batch em CREATE e ROLE, cada qual em conexão administrativa ODBC estrita, com exata identidade GUID/master e binding antes de cada chamada; em CREATE manter mesma sintaxe/política e marcador exato. Em ROLE verificar existência, EXECUTE AS LOGIN, identidade exata e todos os sete predicados inalterados, com códigos de falha distintos constantes (sem valores reais), REVERT e marcador. Capturar apenas números SQL de allowlist e categoria fixa por fase, nunca mensagem/SQL/credencial ou saída bruta; retorno zero exige marcador exato/sem stderr, qualquer número desconhecido suprimido e falha fechada. Preservar guarda e cleanup V3, sem adicionar permissões, remover predicado ou relaxar TLS. Testes puros e revisão independente antes de qualquer execução autorizada futura.

Não há necessidade de repetir EF ou backup. Nenhuma conexão real, alteração de servidor ou homologação financeira está autorizada por essa proposta.
