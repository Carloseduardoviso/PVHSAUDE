# PVH — healthcheck SQL TLS no próprio container: evidência parcial, 27/12/2026

**Estado: PENDENTE, ENSAIO BLOQUEADO NO PREFLIGHT. NO-GO operacional.** Esta entrega preserva o plano isolado, o runner com guardas e os testes puros. Não comprova healthcheck real, confiança TLS dentro da imagem SQL candidata, nem disponibilidade ou segurança da VPS.

Base local a5b00b2f3c354c760def7dd5d66ec2ed42219e1a, worktree isolada. Leitura autorizada e restrita da imagem em cache: ID sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f linux/amd64; Config.User=mssql; Config.Entrypoint=["/opt/mssql/bin/launch_sqlservr.sh"]; Config.Cmd=["/opt/mssql/bin/sqlservr"]. Nenhum Config.Env, dado de banco ou log operacional lido. Não é metadado da VPS.

## Artefatos e revisão

| Artefato | SHA256 |
|---|---|
| docs/Asaas-Production-SqlHealthTrust-SyntheticPlan-20261227.INERT.md | 428C63BB02CCA3B1C804A4BC39BB9475693E51ADABECC4912CCB35F0BA72BF5C |
| docs/Asaas-Production-SqlHealthTrust-SyntheticPlan-20261227.V2.INERT.md | 533A3ED57610FC7FD09219DA5031355A9D8270EFFD8787B234AAAEBCDA8E45AD |
| scripts/PvhSqlHealthTrustFixture.Guards.psm1 | EDC3FA07555915260D417E6D9CCD17D6501885B12DEA535E54F1FCEF7815A2A5 |
| scripts/Test-PvhSqlHealthTrustFixture.Guards.ps1 | F95D20CF18405E8903782CE456436A3894D1287762C5665F4DBD83269E187241 |
| scripts/Invoke-PvhSqlHealthTrustFixture.ps1 (rascunho V1) | 807D4FD103FE776FD4DC4C8C9CFF83AFE1CDDA65B69D3B787389D3204A6750CD |
| scripts/Invoke-PvhSqlHealthTrustFixture.V2.ps1 (revisado para ensaio isolado) | C4837328EB651E023DF6A6BC533EF5F86E598CAE693BEDEBB9DA7C3028839FCE |

V2 acrescentou verificação de proprietário/UID/GID/modo 0600 e leitura pelo mssql na preparação, antes da partida do SQL, e novamente após cada partida, **antes** de Wait-Identity/admin. Funções originais de isolamento, propriedade, identidade e cleanup preservadas. Aliases de rede explícitos mantidos estritos; sem permitir nomes adicionais. Escopo de CA limitado à CA efêmera adicionada e futuro teste TLS positivo, sem alegar mensuração do conjunto anterior de CAs.

Teste puro PowerShell 7 exit 0, 2,06 s, **PURE_SQL_HEALTH_TRUST_GUARDS_PASSED 60** (60 verificações). Guardas de identidade, alias/rede IPv4 privada, membros, IPAM/IPv6, comando fixo strict ODBC, negativos específicos CA/SAN e rejeição de erro genérico. Módulo anterior de classificação TLS fixado por SHA, não alterado. Não houve execução RED separada desta suite; os testes foram preparados antes do módulo, mas somente o GREEN puro foi executado e observado. Revisão independente aprovou os hashes e, depois, uma única janela para ensaio V2.

## Execução V2 interrompida e recheck

A execução autorizada do runner V2 com os switches sintéticos/Developer retornou processo exit 2, antes de adquirir recurso:

- State=SYNTHETIC_SQL_HEALTH_TRUST_BLOCKED, Stage=PREFLIGHT, FailureCode=ACTION_PRESENT. Guarda de concorrência recusou iniciar; nenhum processo externo foi encerrado.
- OriginalImageIdentity=false, TrustedImageIdentity=false, SqlIdentityVerified=false, PrepUidSecretVerified=false, BaseUidSecretVerified=false, CandidateUidSecretVerified=false, UidSecretVerified=false, UnknownCaRejected=false, WrongSanRejected=false, RealHealthVerified=false; HealthStatus=NOT_CHECKED. TrustedImage=null, CaSha256=null, BindingSha256=null. Esses flags representam ensaio não executado, não resultados negativos de TLS.
- ResidualBefore=null (interrompido antes da leitura inicial de resíduos); CleanupConfirmed=true, ResidualAfter=0/0/0/0/0. OperationalHomologation=false, CanOperate=false. Nenhuma aquisição, build, SQL, EF, backup, cliente externo, Asaas ou dado real.

Uma única rechecagem natural autorizada, somente leitura, após espera e sem alterar processos, terminou exit 2 com marcador **NATURAL_RECHECK_BLOCKED OTHER**. Nenhuma amostra estável foi comprovada, sem saída crua e sem efeito. A categoria OTHER não identifica a causa nem prova uma segunda concorrência: a rechecagem não elevada pode esbarrar em acesso CIM/consulta de processos/host, ou outro erro não reconhecido. O wrapper classificava apenas sete mensagens fixas; qualquer outra exceção é propositalmente OTHER. Isso não é prova de bug da guarda nem de recursos insuficientes. Não se repetiu o runner ou a rechecagem. Slot liberado imediatamente para o RAC.

## Próxima ação

Manter o candidato V2 original e os guardas, sem flexibilização. Nova tentativa somente em janela distinta e autorizada, com pré-condições estáveis verificadas (CPU<80, RAM livre >=8GiB, ações zero, conjunto de workers ociosos estável), escopo exclusivo dos recursos GUID e teardown. Se falhar, registrar só categoria fixa e cleanup. O ensaio planejado continua restrito ao healthcheck TLS dentro do SQL Developer sintético, sem repetir EF ou backup e sem usar dados reais. Não há autorização automática de execução ou ativação em produção.
