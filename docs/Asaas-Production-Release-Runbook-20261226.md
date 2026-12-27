# PVH Saúde Mais — plano de preparação para release Asaas Production avulso

**Registro:** 26/12/2026, 22h52 (UTC-04), auditoria de leitura; plano local de 27/12/2026 UTC. **Decisão: NO-GO.** Este documento não autoriza execução ou mudanças no VPS, banco, conta, flags, webhook ou cobranças. Não contém comandos executáveis de produção. Cada gate deve ter evidência separada e aprovação registrada; falha ou incerteza interrompe a fase.

## 1. Evidência observada e limites

| Controle | Observação |
| --- | --- |
| Identidade | hPanel autenticado, VPS srv1986196, IP 2.25.228.98, diretório /opt/pvhsaude. SSH local não estabelecido: nenhuma identidade autorizada disponível. |
| Saúde pública | pvhsaude.com.br / e /health: HTTP 200 e verificação TLS válida; hmlg.pvhsaude.com.br / e /health HTTP 404 com TLS válido. O 404 não prova indisponibilidade interna nem saúde funcional. |
| Serviços | Produção: api, web, caddy, sqlserver executando; dois containers com nome pvhsaude-homologacao executando; seis containers saudáveis no filtro pvhsaude. Saúde do container não prova readiness financeira. |
| Código | VPS HEAD 1a0ebecf91b87e5b53a4e70eb48acb9a21e18616; checkout com Caddyfile e compose.yaml modificados. Auditoria excluiu untracked; estado deles é desconhecido. Candidato local 4c0a0f4c6e0963d99064c968a946b73a0ff14512. |
| Imagens | API, Web e migrator identificados no inventário Compose sem repository/tag e tamanho informativo; não foi provada reconstrução, retenção ou recuperação bit-a-bit. Caddy 2 e SQL Server 2022-latest aparecem no inventário. |
| Backup | Diretório interno do SQL mostrou somente PVHSAUDE_PreAsaas_20261211_104338.bak (10.366.976 bytes) e PVHSAUDE_PreAsaas.bak (10.235.904 bytes), de 11/12. Não é inventário de todos os destinos; backup recente e restauração não comprovados. |
| Configuração (apenas predicados) | Asaas__Enabled=false; ambiente declarado Production; Asaas__Production__RuntimeEnabled ausente/vazio; Asaas__Production__WebhookAuthToken ausente/vazio; chave **nested** Asaas__Production__ApiKey e identificadores declarados de banco/conta/conta remota presentes. Não foi verificada presença/ausência da chave legada Asaas__ApiKey, nem validade, identidade, segregação efetiva ou demais flags. |
| SQL | Tentativa de identidade SQL estritamente criptografada pela credencial provisionada no container, sem expor valor, recusada pelo driver ODBC 18: certificado autoassinado não confiável. Nenhum resultado de DB_NAME(), migrations ou catálogo de backups; nenhuma consulta a dados assistenciais/financeiros. Não se repetiu com bypass de confiança nem em hmlg. |
| Capacidade | Banner do sistema indicava espaço e memória disponíveis, 63 atualizações e reboot requerido. Não atualizar/reiniciar durante esta auditoria; planejar manutenção de plataforma separadamente. |

## 2. Delta de código comparado offline

Git local contém ambos os objetos. Não houve consulta ao banco para inferir sua versão. O release observado possui **56 arquivos de migrations não Designer** e o candidato possui **61**; os 56 arquivos anteriores permanecem iguais e são prefixo da lista ordenada. O snapshot EF foi alterado; há cinco pares migration/Designer novos:

1. 20261212171220_AdicionaSnapshotParcelasAsaas20261212
2. 20261212181826_AdicionaControleIndividualParcelasAsaas
3. 20261212201230_AdicionaIntencaoAssinaturaAsaasSandbox
4. 20261212201923_AdicionaVencimentosIndividuaisParcelasAsaas
5. 20261226233733_AsaasProductionPersistenciaSegregada (tabelas AsaasProductionEvento, AsaasProductionFila, AsaasProductionDecisao, AsaasProductionLedger).

**Cinco é o delta entre árvores Git, não o número de migrations pendentes no SQL.** Só após conexão TLS validada e identidade de destino comprovada, confrontar cada ID **e versão** do ledger __EFMigrationsHistory com o manifest candidato; verificar prefixo completo, duplicidade, lacuna, ID extra, ordem, schema real e identidade do banco. Se baseline divergir, interromper e elaborar correção específica. Nunca preencher/apagar/modificar ledger para simular aplicação. Revisar Up/Down e impactos dados/locks de todos os pendentes reais. Objetos de parcelamento Sandbox não autorizam parcelamento Production.

Os arquivos versionados Caddyfile, compose.yaml, Dockerfiles API/Web e scripts/backup-sqlserver.sh não mudaram entre esses commits. Entretanto as versões VPS de Caddyfile/compose.yaml divergem do Git observado. No compose versionado há db-bootstrap/migrator, builds e SQL 2022-latest; scripts/backup-sqlserver.sh usa SQLCMD com bypass de confiança e não declara CHECKSUM nem RESTORE VERIFYONLY. O compose versionado contém uso de SQLCMD com bypass, não contém montagem TLS SQL reconhecida pela inspeção textual e não contém prefixo Production explícito. Isso é evidência do repositório, **não** uma leitura do compose efetivo do VPS. Não usar tais caminhos como procedimento novo aprovado.

Referências locais: Asaas-Production-Preflight-Offline.md, Asaas-Production-Preflight-CLI.md, Asaas-Integracao-Isolada-20261226.md, Gate-Producao.md, compose.yaml, scripts/backup-sqlserver.sh e src/Api/Services/AsaasProductionRuntimePolicy.cs. O Gate-Producao.md mais antigo descreve startup migration genérico; para o candidato o gate específico de Production e a política de migração explícita prevalecem. O preflight CLI validado localmente (89/89) é declarativo, não verifica SQL/conta remotamente; não existe na versão antiga observada. O preflight de configuração (165/165 incluindo regressões) não autoriza nenhuma operação. Não executar CLI inexistente no release remoto.

## 3. Sequência de gates e autorizações

### A — Proteção e capacidade antes de mudança (ação seguinte)

- [ ] Obter autorização **apenas** para produzir inventário de custódia/configuração e backup novo protegido de PVHSAUDE, sem migração, mudança de TLS, restart, deploy ou acesso financeiro. Usar mecanismo de backup já legitimamente administrado pelo responsável com transporte confiável; se TLS falhar e não houver rota segura aprovada, parar, não contornar. Não executar script legado com bypass.
- [ ] Registrar identidade/volume do SQL, disponibilidade, janela, espaço necessário, retenção, destino criptografado de acesso restrito, RPO/RTO, checksum do arquivo, horário UTC, consistência e custódia. Não sobrescrever backup antigo. Identificar cadeia de logs quando aplicável.
- [ ] Preservar em local controlado/restrito a configuração efetiva (incluindo modificados e todos os untracked pertinentes), volumes persistentes, uploads de API/Web, chaves Data Protection, configuração/certificados TLS, identidades, metadados de imagens atuais e logs de segurança. Não exportar chaves/valores para chat, Git, logs ou artefato público. Validar recuperação das imagens atuais, não presumir que tags apontam ao conteúdo antigo.
- [ ] Restaurar o backup novo somente em ambiente **descartável, segregado e autorizado**. Sem publicação, containers compartilhados indevidos, rede externa ou notificações/pagamentos. Se a cópia real for necessária para provar restauração, ela permanece em enclave de custódia autorizada, com acesso mínimo, sem abrir registros de paciente, sem transferência para hmlg de aplicação, descarte controlado. Para testes funcionais utilizar exclusivamente dados fictícios.
- [ ] Provar integridade, metadata do schema e recuperação com tempos medidos; VERIFYONLY/checksum sozinho não substitui restore. Documentar rollback e validar identidade de origem/destino antes de cada ação.

**Saída A:** backup novo e recuperação comprovados, pacote de retorno preservado e inventário sem valores; se a rota de backup exige TLS corrigido, A fica parcial, avançar apenas para planejamento/autorização B sem presumir backup válido. Nunca realizar mudanças irreversíveis antes de provar recuperação ou aprovar procedimento alternativo concreto de recuperação.

### B — TLS SQL e identidade (aprovação de manutenção separada)

- [ ] Planejar em ambiente isolado CA confiável e certificado de servidor com SAN correspondente ao nome DNS efetivamente usado pelos clientes; chave privada provisionada com ACL restrita, cadeia, expiração e renovação verificadas. Não fixar localhost como SAN sem confirmar o endpoint real. Preservar material anterior para retorno seguro.
- [ ] Testar conectividade criptografada, confiança e nome com cliente equivalente ao runtime, sucesso da identidade exata e negativos de CA/SAN incorretos; sem TrustServerCertificate=true, sem sqlcmd -C e sem desabilitar validação. Inventariar todos os consumidores (API, Web se aplicável, backup, bootstrap, migrator, monitoramento) que devem confiar na mesma cadeia ou em identidade explícita distinta. Revisar configuração de SQL/Compose e scripts de backup/migração sob a mesma política.
- [ ] Definir e testar conta runtime com permissões mínimas (somente operações necessárias; sem sa/sysadmin/db_owner/DDL permanente), identidade de backup e identidade de migração separadas com vigência limitada, custódia e rotação. Verificar isolamento de banco/conta hmlg vs produção. Autorizar explicitamente qualquer alteração/restart, janela, impacto e retorno.
- [ ] Somente após teste isolado e autorização operacional, estabelecer TLS confiável no destino; observar saúde, testar novamente identidade e registrar validação. Falha: parar e retorno controlado, jamais relaxar confiança. Conferir ledger metadata somente SELECT (nenhuma tabela de paciente ou cobrança); verificar baseline da seção 2 e catálogo metadata de backup.

**Saída B:** TLS e identidade reais comprovados, least privilege e baseline exato; A deve estar concluída antes de qualquer migration/release.

### C — Pacote candidato e ensaio hmlg (aprovação específica, sem produção)

- [ ] Antes de construir, revisar localmente as falhas de infraestrutura (seção 4); pin de imagens base/SQL/Caddy/artefatos por digest e versão, registrar commit candidato e hashes de imagens API/Web/migrator, migrations e inventário/SBOM; prova de build/teste/replay. Não confundir código Git com imagem em execução. Preparar pacote isolado sem secrets ou config real; não fazer pull/reset do checkout modificado no servidor.
- [ ] Provar diff de configuração **redigido** em revisão controlada, preservar overlay Caddy/compose, roteamento/domínios e volumes. Segredos somente da fonte protegida autorizada. Não substituir Caddyfile/compose nem limpar untracked; resolver divergências por revisão explícita. Definir estratégia de troca/rollback por digest e referências preservadas, sem recriar volume SQL.
- [ ] Hmlg: alvo, DB, credenciais SQL/Asaas, conta, webhook, rede, DNS, volumes, Data Protection e logs distintos; SQL TLS válido; ensaio com migrations reais do candidato em DB fictício/descartável e baseline compatível. Nenhum dado assistencial real, remetente/smtp/WhatsApp ou callback financeiro de produção. Bloquear saídas externas/reais por regra verificar negativa. Proteção de endpoint de hmlg e controle de acesso confirmado; HTTP público 404 não basta.
- [ ] Ensaiar migração e startup com automigração desligada, migrator explicitamente separado, reexecução no-op, integridade, permissões, saúde API/Web, autenticação/CSRF, sessão/keys/uploads e regressão; testar retorno em cenario de falha de código e schema. Rollback após escrita exige reconciliação/estratégia de preservação; nunca restaurar cegamente sobre alterações novas. Registrar janela, RPO/RTO observados e gates.
- [ ] Somente com autorização específica para Sandbox externo, conta distinta e dados fictícios, fazer homologação independente de PIX, boleto, cartão hospedado, autenticação webhook e replay/idempotência, confirmação/estorno integral simulado, HTTP 200 só após commit, baixa apenas descartável. Nenhuma cobrança real e nenhuma chave Production; não simular teste interno como prova externa.
- [ ] Executar o preflight CLI do candidato (somente fonte local já autorizada/protegida, excesso de informação proibido), interpretar saída 0 como CONFIGURACAO_DECLARADA_PRONTA_NO_GO. Exigir identidade de banco/conta, webhook e demais evidências independentes separadas. Flags explicitamente false.

**Saída C:** pacote identificado, rollback provado, ensaio hmlg técnico e Sandbox externo comprovado se autorizado; sem habilitar Production.

### D — Release operacional ainda NO-GO financeiro (nova autorização)

- [ ] Após A–C, revisão independente e autorização da janela, verificar novamente drift do alvo e baseline, backup recente e recuperação, hashes/versões, configuração preservada e plano de observação/retorno. Se divergência não aprovada, interromper. Plano exato de migrations baseado no ledger real; sem startup automático. Separar bootstrap necessário do migrator e não usar inicialização genérica do compose.
- [ ] Implantar somente artefatos fixados e migração autorizada, com flags desligadas e gate financeiro fechado. Avaliar saúde/TLS/redirecionamento/autenticação/carteirinha/uploads/monitoramento, sem cobrança real ou dados de paciente em logs, conferir ledger e identidade. Verificar que rollback de código é compatível com schema; dado novo exige decisão explícita, sem perda automática. Se falhar, aplicar somente retorno previsto, registrar incidentes e evidências.
- [ ] Confirmar operador, segurança da conta Production, chave restrita, token webhook independente e segregação de identidade por mecanismo autorizado, sem transferência de segredos para assistente/chat/Git. Leitura real de conta só mediante autorização própria; nunca chamar API real no desenvolvimento.

**Saída D:** software atualizado e comprovado, ainda NO-GO para operações Asaas Production.

### E — Decisão de ativação financeira (não autorizada por este plano)

- [ ] Revisão independente de todo o escopo avulso, aceite do responsável, regras de negócio, custos/risco operacional, monitoramento, suporte e procedimento de suspensão. Não alegar suporte Production a parcelamento, POST devolução, estorno parcial ou reemissão da mesma origem após estorno.
- [ ] Aprovação formal específica para desenvolvimento/revisão do gate e mecanismo de ativação (atualmente PodeOperar => false; startup recusa RuntimeEnabled=true). Implementar TDD e negativos de configuração/identidade/custódia/replay; nunca converter automaticamente declaração CLI em autorização real. Revalidar todos os gates.
- [ ] Somente depois nova decisão explícita sobre ativação; responsável deve autorizar a operação real conforme regra aplicável. Nenhuma ativação financeira é derivada de uma autorização de backup, TLS, homologação ou release.

## 4. Trabalho local ainda necessário

1. **Infraestrutura de release (P1):** preparar em worktree própria um caminho revisado e testado, com SQL TLS estrito para backup/restore e bootstrap/migrator, identidade/ambiente exatos, sem bypass; operações em fixture exclusivamente sintética antes de autorização de uso real. Material de CA/cert, configuração real, credenciais e valores ficam fora do Git. Adicionar guardas/manifest de backup e gate de migração explícita, sem executar scripts contra VPS. A atualização do compose efetivo depende de preservar o overlay operacional; não tentar derivar a partir do Git ignorando o drift.
2. **Integridade de pacote (P1):** manifest candidato, pin de imagens, evidência do conteúdo/hashes antes/depois, cadeia de custódia/rollback, teste de startup com migração explícita e flags falsas. Não reproduzir a imagem VPS antiga sem referência/auditoria.
3. **Configuração versionada (P1):** três campos de desenvolvimento não vazios anteriormente identificados (Jwt:SecretKey, Prometheus:Password, ActiveDirectory:Password). Planejar retirada e política de secret store, exposição histórica e rotação com responsável; nenhuma leitura de valor ou mudança nesta tarefa. Não afirmar que correspondem às credenciais ativas do VPS.
4. **Gate financeiro (P1):** escopo avulso tecnicamente implementado e validado sinteticamente; futura transição do NO-GO requer desenho, autorização e evidência explícitos após A–D. Não é uma simples flag. Ampliação de escopo financeiro é tarefa separada; não é necessária para release avulso desabilitado.

## 5. Próxima autorização a solicitar

“Você autoriza **somente a preparação de proteção e recuperação do PVHSAUDE**: definir destino restrito, inventorizar o que precisa ser preservado e gerar um backup novo por uma rota segura já autorizada, seguido de restauração isolada sem acessar dados de pacientes? Sem alterar TLS, banco/schema, configurações, serviços em execução, deploy, webhook ou cobranças. Se a conexão segura não estiver disponível, paro e apresento o plano de TLS para uma autorização de manutenção separada.”

Não iniciar nenhuma fase por este documento. Registro local de evidências documentais apenas; não é ensaio, homologação, autorização ou atestado da configuração atual.
