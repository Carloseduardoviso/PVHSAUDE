# PVH - V4: diagnostico de login do healthcheck SQL (27/12/2026)

**PENDENTE: NO-GO operacional.** Complementa V2Actual e V3Actual, preservados byte a byte. Nenhuma VPS, dado real, operacao financeira, Asaas, backup, EF, download ou ativacao operacional.

## Causa estatica comprovada

O V3 chamava Test-PvhFixturePositiveMarker com PVH_HEALTH_LOGIN_OK e PVH_HEALTH_ROLE_OK. O modulo anterior PvhSqlBackupRestoreFixture.Guards.psm1 aceita exclusivamente PVH_FIXTURE_TLS_OK e PVH_FIXTURE_IDENTITY_OK. Portanto, mesmo exit 0 com marcador exato de health produziria false. O bloqueio V3 HEALTH_LOGIN_FAILED nao comprova que CREATE LOGIN ou ROLE passou ou falhou. A causa de falso negativo do verificador foi comprovada; o resultado do SQL daquele ensaio continua inconclusivo.

A proposta historica do V3Actual foi implementada no V4 separado, mantendo CREATE LOGIN do mesmo login ficticio GUID, CHECK_POLICY=ON e master. CREATE e ROLE sao fases distintas; ambas passam pelo mesmo Admin-Sql com binding exato e TLS estrito. ROLE verifica master, login existente e identidade impersonada exatos; mantem todos os sete predicados de ausencia de permissao/papel, NULL falha fechada, REVERT em sucesso/falha. Reaplica a verificacao apos reiniciar apenas o SQL candidato. Nao adiciona privilegios nem remove predicados.

Classificador dedicado: exit 0, marcador exato vinculado a fase, stderr sem conteudo; limite combinado 32768 caracteres; apenas uma linha SQLCMD de cabecalho valido/notacao estrita, codigos conhecidos por allowlist e categorias constantes. Entrada malformada/mista/desconhecida e caracteres de controle nao geram informacao bruta. Nenhuma senha, SQL, nome do servidor, estado, linha ou erro bruto e retornado. Identidade, CPU/RAM/idle, cleanup e escopo V3 intactos.

## Pins exatos e testes puros

- scripts/Invoke-PvhSqlHealthTrustFixture.V4.ps1 SHA256 CA93BE1DD640C250DA210130B7FA58F6BEE64DFB30902762A082753A90D58E1D
- scripts/PvhSqlHealthTrustFixture.LoginDiagnosticV4.psm1 SHA256 B60858968708A9979617ADBFA9B0CCFBD7B9FF7A0A8B9A9EA75BA40CE8606A40
- scripts/Test-PvhSqlHealthTrustFixture.LoginDiagnosticV4.ps1 SHA256 6750D4191E7FC5F5CF407BC1D51A4D26AE69F7AFEC7CA87FBAC29B6863CB5B93
- V3 runner 9254C6B6AAC51FB8648161B349B4222D3E7CB63365CD02F457005C47AC4E3731
- V3 runtime module 98466887FBD3D9CC06B0F65F72E25FEE0AEE118814E0B3500FF0F9BCE70F5574
- V3 test 3AAACDB68A8501C9FC8E5A7A03FA2755CDBFCEDAEFD350234D786EB3DEC3407C
- Original guards EDC3FA07555915260D417E6D9CCD17D6501885B12DEA535E54F1FCEF7815A2A5
- Original test F95D20CF18405E8903782CE456436A3894D1287762C5665F4DBD83269E187241

AST dos tres arquivos V4: 0 erros. PowerShell 7.6.9, tres processos independentes: V4 45/45, original 60/60, V3 44/44, exit 0 cada. 149 verificacoes puras distintas, 45 novas, sem SQL/Docker/rede. Primeiro wrapper apontava para executavel PowerShell inexistente e nao executou teste; corrigido para o executavel instalado, pins inalterados. V3 importacao aninhada -Force: falhou antes dos casos; retirar exclusivamente -Force e atualizar pin do modulo no runner produziu 44/44; reversao reproduziu os dois hashes originais, conforme V3Actual.

## Janela concreta V4 - bloqueio de recursos, nao falha de health

Worktree detached d170f0267c61d345dad2329ce3bbef702e729f13. Runner V4 exato, switch explicito sintetico/Developer, exit 2 em 5s. State=SYNTHETIC_SQL_HEALTH_TRUST_BLOCKED; Stage=PREFLIGHT; FailureCode=ACTION_PRESENT. Antes de efeitos: OriginalImageIdentity=false, TrustedImageIdentity=false, SqlIdentityVerified=false; todos os quatro indicadores de UID/segredo=false; UnknownCaRejected=false, WrongSanRejected=false, RealHealthVerified=false, HealthStatus=NOT_CHECKED. TrustedImage/CA/Binding/UID/GID null. CleanupConfirmed=true; ResidualBefore=null (guarda anterior), ResidualAfter=0/0/0/0/0. OperationalHomologation=false, CanOperate=false.

Uma unica rechecagem natural somente leitura com utilitarios originais pinados Resource-Sample/Assert-Idle: tres amostras, intervalo 8s, limites CPU<80%, RAM>=8GiB, disco>=10GB, ACTION=0, workers estaveis; NATURAL_RECHECK=PASS, exit 0. Nenhum novo ensaio nem mudanca de processo, servico ou container; slot devolvido RAC. A rechecagem nao e prova de health SQL. Novo ensaio apenas em janela distinta, revisada e autorizada; nenhuma repeticao imediata.

Nao repetir EF/backup ja comprovados. Real health intra-container, CA desconhecida e SAN errado continuam pendentes. Producao permanece NO-GO.
