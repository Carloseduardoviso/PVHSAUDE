# PVH — segunda janela do healthcheck SQL: bloqueio de metadados e cleanup (27/12/2026)

**Estado: PENDENTE. NO-GO operacional. Nenhum healthcheck SQL real homologado.** Complementa docs/Asaas-Production-SqlHealthTrust-SyntheticEvidence-20261227.md. Runner V2 pin C4837328EB651E023DF6A6BC533EF5F86E598CAE693BEDEBB9DA7C3028839FCE, base d170f0267c61d345dad2329ce3bbef702e729f13, janela distinta autorizada.

## Evidência da tentativa V2

Processo exit 2 em cerca de 114 s. State=SYNTHETIC_SQL_HEALTH_TRUST_BLOCKED, Stage=BASE_SQL, FailureCode=HEALTH_RUNTIME_COMMAND. Guarda e resíduos iniciais aceitos (0/0/0/0/0). OriginalImageIdentity=true, TrustedImageIdentity=true, PrepUidSecretVerified=true. BaseUidSecretVerified=false, CandidateUidSecretVerified=false, SqlIdentityVerified=false, UnknownCaRejected=false, WrongSanRejected=false, RealHealthVerified=false, HealthStatus=NOT_CHECKED. Imagem derivada efêmera sha256:72f62c198835a8dd6d81c1a2dfa89abae1a5751b487c385f96fd6281e1dcfc2c, CA pública SHA256 3AFA3B09357128AC0D0F067C327DEF1EA56AE81BB51116F6899EB69793F62486. O SQL ainda não tinha sido iniciado; os flags não representam resultados negativos de TLS. Nenhuma conexão SQL, login, schema/EF, backup, operação financeira, VPS ou dado real.

Cleanup do runner inicialmente incompleto (CleanupConfirmed=false, resíduos 1/0/2/0/0). O mesmo guarda semântico de health era indevidamente exigido para remover um container próprio criado.

## Diagnóstico somente leitura e cleanup independente

Inspeção estrita de metadados selecionados — sem Config.Env, logs, senha, SQL, start/stop. Container próprio full ID 75aa72dd5f5ffa63a5f69226365e585faedd5fade4eac2e02c0b87e52e5aadd0, label pvh.sql.health.fixture=84778e886b144a87b05f41cb61c0ef24, nome /pvh-health-base-84778e886b144a87b05f41cb61c0ef24, imagem base exata sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f. State=created, Running=false, User=mssql; privileged/publish false, zero binds/portas. Dois volumes local, label GUID idêntico e único consumidor: pvh-health-data-84778e886b144a87b05f41cb61c0ef24 em /var/opt/mssql RW, pvh-health-secret-84778e886b144a87b05f41cb61c0ef24 em /run/secrets RO.

**Causa concreta:** HealthCommandExact=true e HealthDurationJsonExact=true, StartInterval ausente. Docker Go template representa durações como `15s|12s|10|1m30s`, não nanossegundos em texto; JSON possui os inteiros exatos. Nenhuma divergência no comando ou nos valores de duração.

Após revisão e autorização específica do cleanup, nova verificação dos IDs/labels/estado/consumidores e remoção ordinária (sem força) por full ID do container nunca iniciado; os dois volumes próprios removidos somente após zero consumidores. Exit 0, OWNED_SYNTHETIC_CLEANUP_PASSED, ContainerRemoved=true, VolumesRemoved=2, ResidualBefore=1/0/2/0/0, ResidualAfter=0/0/0/0/0, BaseImageRetained=true, NoForce=true. Filtro de contagem RAC pelo label literal retornou 0/0 antes/depois; não prova a contagem de nove serviços, nenhum recurso fora do escopo foi tocado.

## Revisão V3 proposta

Ajuste estritamente sintético: o parser de health deve ler **Config.Healthcheck JSON** com exatamente cinco propriedades observadas, tipos corretos, comando CMD-SHELL exato, nanossegundos inteiros exatos e StartInterval ausente; nada genérico é aceito. Separar cleanup de propriedade/montagens/volume/estado da prova semântica de health. Created/exited próprios e não running podem ser removidos sem força após validação; running próprio somente com rede própria e membros exatos validados, conforme cleanup já escopado, qualquer outra condição bloqueia. Nenhuma nova execução autorizada pelo documento.

V1/V2 permanecem preservados. Rascunho V3 AST válido, aguardando testes puros suplementares e revisão independente. Ainda falta executar health positivo e certificados negativos específicos no próprio SQL candidato quando houver janela distinta autorizada. Não há homologação operacional.
