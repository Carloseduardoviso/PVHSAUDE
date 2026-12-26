# PVHSAUDE — desenvolvimento Asaas isolado (26/12/2026)

## Base e limites
- Cópia Git isolada da main pública `8ea2eac674c58316713c1b68d5d1a6d670ca6feb`.
- Nenhuma alteração no PC Windows, main remota, VPS, banco de produção, registros de pacientes, credenciais ou conta Asaas.
- Os testes usam dados fictícios e handlers HTTP em memória. O Sandbox existente foi preservado. A política que impede `Asaas:Enabled=true` em Production permanece ativa.

## Incremento 1 — identidade, vinculação e consulta Production
- Novas fábricas explícitas de cliente e cobrança distinguem Sandbox e Production; somente novas entidades, sem reclassificar legados ou alterar o schema. A criação de objetos não vale como reserva SQL ou autorização financeira.
- Cliente HTTP Production com apenas GET, sem rota/worker consumidor, sob opt-in `Asaas:Production:ReadOnlyProbeEnabled` e exigência de `Asaas:Enabled=false`, flags Sandbox explicitamente desligadas, chave exclusiva Production e identidades internas distintas.
- Antes da consulta, exige vínculos Production, cliente/cobrança já vinculados e coerência da origem de adesão. Consulta primeiro a identidade e aprovação remota da conta, depois confronta id, cliente, referência, valor, meio e estado de exclusão da cobrança. Status é exclusivamente consultivo. Sem confirmação de marcador SQL, sem baixa, ativação de carteirinha ou conclusão de homologação.
- Endpoint fixo HTTPS por ambiente; sem redirects, cookies, proxy, logging HTTP identificável, fallback ou retry; resposta limitada a 64 KiB, JSON sem campos duplicados e prazo de 20 segundos.
- Dependência transitiva vulnerável Microsoft.Bcl.Cryptography 10.0.2 fixada em 10.0.16 (CVE-2026-128145). Restore do projeto de testes confirmou 10.0.16 nos 7 grafos que utilizam esse pacote; sem aviso NU1903 após o ajuste. A versão do runtime no ambiente real ainda deve ser verificada.

## Evidências
- SDK .NET 10.0.405 e runtime 10.0.16 em computador Linux isolado.
- RED: política permitia optar por probe Production em Sandbox; falha reproduzida. RED: inexistência de fábrica explícita para novas entidades; falha reproduzida.
- Build Release da API, Web e dependências via Usuario.FormTests: zero erros, zero avisos.
- 8 suítes offline selecionadas, 203 verificações aprovadas: ambientes 45, Production consulta 26, Asaas 56, checkout 18, disponibilidade 4, parcelamento 31, probe 9, diagnóstico 14.
- Não executados: LocalDB Windows/SQL Server, suites SQL, ensaios externos Asaas ou startup operacional. Não foi possível executar graphify update pois a CLI não está instalada na cópia Linux. O grafo versionado não foi modificado.

## Próximos passos e trava de produção
1. Adaptar reserva persistente para vinculações Production no banco exclusivo, com marcador/conta verificados na mesma transação, bloqueios, conciliação por externalReference e nenhum reenvio após resultado incerto.
2. Completar emissão e reconciliação segregadas (PIX, boleto e cartão hospedado), com idempotência, eventos autenticados, controle de baixa e estorno; nenhum envio automático real nesta fase.
3. Homologar os fluxos Sandbox em ambiente de teste autorizado, com backup/rollback, webhooks HTTPS e evidência do SQL. Revisar os registros históricos e o delta de migrations.
4. Antes de go-live, remover e rotacionar as credenciais historicamente versionadas mencionadas em `Asaas-GoLive-Decision-20261212.md`; não imprimir/copiar valores. Verificar runtime do ambiente publicado.
5. Avaliar prontidão e solicitar aceite de implantação/ativação Production específico. Nenhuma transação real autorizada por este documento.

Fontes oficiais: https://docs.asaas.com/docs/sandbox ; https://docs.asaas.com/docs/receba-eventos-do-asaas-no-seu-endpoint-de-webhook ; https://docs.asaas.com/docs/general-best-practices ; https://github.com/dotnet/runtime/security/advisories/GHSA-jhxf-6qff-p2jg .

## Incremento 2 — contrato de emissão avulsa por ambiente
- `AsaasCobrancaAvulsaPayloadPolicy` prepara exatamente os cinco campos externos (customer, billingType, value, dueDate, externalReference) de PIX, boleto e cartão hospedado; não recebe dados de cartão, não faz HTTP, não altera banco.
- Sandbox passou a usar o contrato na emissão avulsa existente; requisições mantêm campos/semântica. Production só prepara payload a partir de novas entidades Production, vínculo remoto de cliente e origem coerente. Uma reserva incerta, já vinculada, parcelada ou com cliente de ambiente diverso é recusada; esta preparação não substitui a reserva financeira persistente.
- RED confirmado no Sandbox: ID com prefixo `pay_` era enviado como cliente em HTTP simulado. GREEN: bloqueio antes da transmissão; sem rede real.
- Build Release repetido: zero erros/avisos. 9 suítes offline: 216 verificações PASS (ambientes 45, consulta Production 26, payload 12, Asaas 57, checkout 18, disponibilidade 4, parcelamento 31, probe 9, diagnóstico 14).
- Sem POST Production, sem novo endpoint financeiro, sem ativação de produção, sem alterações no servidor ou base real. Próxima integração: reserva SQL segregada com verificação do marcador no contexto transacional e provas de concorrência/rollback/resultado incerto. Necessita SQL Server descartável; LocalDB não disponível nesta máquina Linux.

## Incremento 3 — vínculo do titular e ensaio de reserva transacional

- RED observado: uma mensalidade Production com cliente de qualquer beneficiário passava na preparação do payload sem titular confirmado. Regressão corrigida: exige o mesmo beneficiário resolvido a partir do contrato persistido; IDs vazios, origem ambígua, titular diferente ou ausente falham antes de HTTP. A consulta Production aplica a mesma política e confere a referência com o ID da solicitação. O chamador futuro deve obter o titular no banco, não de entrada do usuário.
- `AsaasProductionReservaEnsaioStore` prepara o ensaio de reserva de adesão avulsa em SQL Server LocalDB descartável, com nome estrito `PVHSAUDE_AsaasProductionTeste_<GUID N>`, autenticação integrada, proibição de destino externo, arquivos anexos e credenciais. Não está registrado no DI, não possui cliente HTTP, rota, job, chave, baixa ou permissão de envio.
- Caminho SQL compilado: transação serializável e applock transacional; confere o marcador único Production e identidades de banco/conta no mesmo SQL e transação; verifica origem e cliente persistidos e valor, cria reserva única; marca resultado incerto antes de eventual futura integração remota. Não retorna payload; repetição após a transição não pode promovê-la novamente. Mantém o bloqueio de Production operacional e não modifica o código de reserva Sandbox.
- Ensaio SQL adicional `--asaas-production-reserva-sql` cria somente LocalDB descartável com GUID aleatório, aplica migrations da cópia, testa marcador ausente/Sandbox/identidades divergentes, saldo, concorrência, estado incerto e repetição; limpa banco ao final. **Compilado, não executado**: computador Linux não oferece SQL Server LocalDB nem Docker. A prova transacional, locks, rollback e persistência real ainda exigem execução Windows. Não confundir o guard puro com o ensaio SQL.
- Evidência fresca: restore, build Release de API/Web/testes, 0 erros/0 avisos; 11 suítes sintéticas, 248 verificações aprovadas: ambientes 45, Production consulta 29, payload 16, Asaas 57, checkout 18, disponibilidade 4, parcelamento 31, probe 9, diagnóstico 14, guard de reserva 7 e painel Web 18. Guard verifica seletor e entrada real recusando destino não descartável antes de conexão. Nenhum endpoint Asaas externo acessado.
- Próximas validações: aplicar patch compatível em worktree no Windows e executar `dotnet run --project tests/Usuario.FormTests/Usuario.FormTests.csproj -c Release -- --asaas-production-reserva-sql` exclusivamente contra a fixture; ampliar reserva de mensalidade, reconciliação/webhooks e baixa Production após validação SQL. Ainda faltam aceite Sandbox com credenciais em secret store e implantação/autorização Production. Nenhuma alteração ao repositório Windows, push, ativação ou movimentação financeira.


## Validacao Windows — 26/12/2026, 18h22 (Porto Velho)

- Acesso direto oficial ao DESKTOP-MI73RHO, sem Remote Desktop Commander. Base local original main 8ea2eac limpa; patch 01–03 aplicado em clone separado, tree 81576e8578f53f804351d2dd649ab30e2f8ed4d0. Historicos c2666f0, 926335d, df53c15, 69f398c e 6d2b77a nao encontradas como commits nesse repositorio; nao se afirma perda.
- SDK Windows 10.0.401: restore e build Release aprovados com 0 erros/avisos, 49.09 s. LocalDB MSSQLLocalDB 17.0.4025.3.
- Ensaio SQL Production exclusivo em fixture GUID: exit 0, 12 verificacoes. Marcador ausente/Sandbox/identidades divergentes, valor diferente e origem duplicada rejeitados; concorrencia produz uma unica reserva e uma unica transicao duravel para reconciliacao; reentrada nao reabre tentativa. Nenhuma baixa. Consulta independente no LocalDB master confirmou zero bancos com prefixo PVHSAUDE_AsaasProductionTeste_.
- Regressao completa Asaas offline: exit 0, 39 suites, 793 verificacoes aprovadas (inclui ensaio SQL anterior como suite). A consulta independente de limpeza confirmou zero bancos descartaveis PVHSAUDE com padrao de teste.
- Evidencias aprovam somente escopo tecnico e dados sinteticos. Falta completar a emissao Production, reconciliacao, eventos autenticados, baixa/estorno e mensalidade; homologacao real Sandbox/Production e autorizacao externa continuam pendentes. Nao houve ativacao, transacao real, uso de credenciais reais, operacao em banco real, deploy ou push.


## Incremento 04 - reserva avulsa de mensalidade Production em ensaio SQL

- Amplia o store descartavel existente, sem novo endpoint, DI, migration, configuracao, chave, HTTP real ou baixa. A transacao continua restrita ao LocalDB com marcador Production e identidades sinteticas distintas; a trava exclusiva serializavel cobre mensalidade e adesao para impedir reuso cruzado de origem/solicitacao.
- A origem da mensalidade e o titular sao resolvidos pelo contrato persistido; a reserva exige titular esperado igual, cliente Production do titular, vencimento exato, mensalidade e contrato nao cancelados. Reusa RegraFinanceira, incluindo pagamentos manuais/estornos e baixas do ambiente correto; valor deve coincidir com saldo positivo pendente ou vencido. Uma baixa de outro ambiente e recusada.
- Antes de marcar o resultado incerto, revalida origem, cliente e saldo na mesma transacao: pagamento posterior impede a transicao, sem alterar a reserva pendente. A segunda transicao e bloqueada; nenhum identificador externo e gerado. Nao e autorizacao para emitir cobranca.
- TDD: RED build exit 1, somente CS1061 (novo metodo ausente), restore cache-only exit 0. GREEN build exit 0, zero erros/avisos. A primeira execucao SQL falhou na fixture por codigo sintetico do beneficiario acima de 10 caracteres; ajustaram-se exclusivamente os dois codigos de teste e a limpeza foi confirmada.
- Ensaio LocalDB final exit 0: 33 verificacoes (12 adesao/guards anteriores, 21 mensalidade), incluindo saldo parcial com estorno, titular divergente, contrato/parcela cancelados, mensalidade quitada/inexistente, cliente Sandbox, vencimento, colisao entre origens, concorrencia, idempotencia e revalidacao apos pagamento. Zero bancos de fixture restantes em consulta count-only.
- Regressao focada: 7 suites, 140 verificacoes (ambientes 45, consulta Production simulada 29, payload 16, guard descartavel 7, checkout mensalidade 12, financeiro beneficiario 9, reserva Sandbox 22), todos exit 0, limpeza count-only zero.
- Este incremento permanece isolado ate integracao pelo coordenador; nao prova homologacao de producao, emissao real, webhooks ou conciliacao externa.


## Incremento 05 - observacao Production de resultado incerto por referencia

- Sem rota nova ou consumidor: usa o cliente GET existente, conta remota aprovada e segregada, opt-in de leitura, Production operacional bloqueada, nenhuma chave real. A origem local e conferida na politica existente, inclusive titular de mensalidade confirmado; somente reserva avulsa ReconciliacaoPendente sem id remoto ou grupo de parcelamento.
- Consulta unica por referencia canonica, limite 2, offset 0; valida objeto list, hasMore=false, totalCount exato, metadados de pagina e estrutura JSON sem campos duplicados. Qualquer duplicidade ou pagina incompleta e recusada. Zero registros produz AusenciaInconclusiva, nunca prova falha de emissao ou libera reenvio.
- Uma correspondencia exige id pay_ valido, cliente, referencia, valor, meio e deleted=false exatos, status conhecido do dominio. Status apenas consultivo, sem persistencia de id/estado, baixa, estorno, emissao ou retry.
- RED: cache-only restore aprovado; build Release exit 1, zero avisos, seis erros esperados pela ausencia de tipos/metodo. GREEN: build Release sem restore exit 0, zero erros/avisos (4,54 s). Guarda de recursos duas amostras 10,11/10,14 GiB livres, CPU 18/4%, zero build/testes ativos concorrentes.
- Cinco suites offline exit 0, 198 verificacoes: 73 consulta (44 novas, incluindo GET estrito, ausencia inconclusiva, opt-in, conta/titular/ambiente, duplicidade, metadados, id/cliente/referencia, valor/meio, exclusao/status e limite de bytes), 45 ambientes, 16 payload, 7 guarda descartavel e 57 Asaas. As entidades permaneceram inalteradas nos casos de conciliacao.
- Evidencia somente simulada; nenhum SQL, HTTP externo, emissao Production, alteracao de configuracao, credencial real, implantacao ou push. Ainda faltam transporte e reconciliacao transacional autenticados e homologacao externa autorizada.

## Incremento 06 - conciliacao transacional Production em fixture descartavel

- Recibo de resultado da consulta GET passa a ser classe selada imutavel, sem construtor publico ou setters. Snapshot minimo antes do HTTP liga banco/conta internos, IDs de reserva/solicitacao/origem e cliente, titular, referencia, valor, vencimento, meio e instante de atualizacao; sem credenciais. O recibo nao constitui baixa ou autorizacao financeira.
- Store descartavel existente recebe recibo tipado, sem HTTP na transacao, DI, novas rotas ou migrations. Reconfere marcador, reserva, origem persistida, saldo, titular/cliente e snapshot sob transacao serializavel/applock. Ausencia inconclusiva nao modifica estado/instante; correspondencia unica vincula somente id nao utilizado, em reserva ainda incerta. Replay identico sem UPDATE, troca de id, duplicidade, outra identidade/entidade/cliente e drift de saldo bloqueados.
- RED: cache-only restore exit 0, build Release 9,56 s exit 1, 0 avisos e somente CS1061 pelo metodo de conciliacao ausente. GREEN build no-restore Release 4,64 s exit 0, 0 erros/avisos. Guarda 10,15/10,17 GiB CPU 13/4%, zero build concorrente.
- Fixture LocalDB GUID exclusiva com marcador Production: 50 verificacoes aprovadas, 33 anteriores e 17 novas, exit 0; guard 9,99/10,02 GiB, CPU 11/16%, zero build concorrente; count-only master confirmou zero fixtures restantes. Concorrencia e replay preservam id/instante, nenhum registro de baixa financeira; apenas pagamentos manuais sinteticos da fixture.
- Regressao HTTP/pura: cinco suites, 198 verificacoes aprovadas (consulta 73, ambientes 45, payload 16, guarda 7 e Asaas 57), total 248 verificacoes com fixture. Nao houve SQL operacional, HTTP real, emissao, baixa, estorno, ativacao, deploy ou push. Production permanece bloqueada; autenticidade operacional do marcador/recibo e integracao externa ainda precisam ser homologadas.

## Incremento 07 - recepcao de eventos Production em fixture descartavel

- Inbox e fila genericos existentes possuem CHECK Sandbox; inbox financeiro legado nao tem fingerprint. Essas tabelas, constraints e consumidores foram preservados. Tabela minima de ensaio e criada exclusivamente pela fixture GUID LocalDB, sem EF/migration/rota/DI/configuracao ativa, com PK EventoId, tipo, id de cobranca e hash; nenhum payload bruto, fila, credencial ou efeito financeiro.
- Token publico exclusivamente sintetico, comparacao SHA256 em tempo constante, entrada limitada a 32 KiB, JSON estrito com profundidade 32 e fingerprint canonico existente que recusa chaves duplicadas inclusive aninhadas. Allowlist dos quatro eventos financeiros compartilhada com inbox Sandbox sem mudar semantica; ids evt_/pay_ ASCII e ambiente explicito, quando informado, Production.
- Mesmo guard de destino descartavel, marcador banco/conta Production e transacao serializavel/applock do ensaio de reserva. SELECT com trava e INSERT parametrizado, reentrega equivalente retorna false, conflito especifico para mesmo evento com hash/tipo/pagamento divergente ou alias de caixa; sem reprocessamento.
- RED: restore cache-only exit 0, build 9,56 s exit 1, 0 avisos, somente CS0246 por classe nova ausente. GREEN: build Release no-restore 4,69 s exit 0, 0 erros/avisos. Ensaio GUID 32/32 verificacoes aprovadas, incluindo destino/marcador/conta, token, JSON/tamanho/ids, concorrencia/idempotencia, conflitos, quatro tipos e zero insercoes em inbox/filas/baixas/pagamentos existentes.
- Regressoes: reserva Production 50, webhook Sandbox legado 24, generico Sandbox 26, consulta Production 73, ambientes 45, payload 16, guarda 7 e Asaas 57, todos exit 0. Total 330 verificacoes em nove suites. Todas as guardas tiveram duas amostras RAM 10,12 a 10,59 GiB, CPU ate 28%, zero build concorrente. Count-only master confirmou zero fixtures nos tres prefixos testados.
- Este e um nucleo de ensaio somente, nao um inbox operacional. Continuam pendentes armazenamento operacional segregado, autenticidade do webhook real, conciliacao remota autenticada, trilha de auditoria/baixa/estorno e homologacao externa autorizada; nenhuma operacao real, deploy ou push.

## Incremento 08 - fila duravel Production exclusivamente em ensaio

- Tabela somente da fixture GUID LocalDB, FK ao recibo segregado e PK EventoId, snapshot tipo/id cobranca/hash, estado, tentativas e lease; schema real, constraints e fila Sandbox intactos, sem migration/DI/rota/worker. A recepcao isolada nao enfileira automaticamente.
- Enfileiramento explicito aceita somente recibo existente e validado sob o mesmo guard de banco/conta e transacao serializavel/applock; replay identico sem UPDATE, alias e drift bloqueados. Reserva deterministica por horario/id, uma transicao atomica a Reservado com lease GUID de 60s e maximo tres tentativas. Usa tempo SQL para validar vigencia no momento da alteracao.
- Conclusao/falha somente com lease vigente correspondente; recuperacao explicita de expirados, sem reprocessamento automatico. Terceira falha ou expiracao termina em FalhaDefinitiva; terminal nunca reabre. Toda transicao reconfere snapshot do recibo; drift exige revisao sem mudar estado/lease.
- RED: cache-only restore exit 0, build 10,41 s exit 1, 28 erros em cascata CS0246/0411/1061 e aviso CS8321 decorrentes de store/lease novos ausentes. GREEN inicial 32/32; final build Release no-restore 3,78 s exit 0, 0 erros/avisos, 38/38 verificacoes da fila, incluindo seis casos adicionais de ordenacao deterministica, leases independentes e terceira expiracao terminal.
- Regressoes: recepcao Production 32, reserva Production 50, consulta Production 73, ambientes 45, payload 16, guarda 7 e Asaas 57, todos exit 0. Total 318 verificacoes em oito suites. Guardas duplas RAM final 9,74–9,95 GiB, CPU ate 32%, zero build concorrente. Count-only master confirmou zero fixtures restantes.
- Recebimento e gerenciamento de fila nao autorizam processamento financeiro: nenhuma baixa, estorno, emissao, operacao externa, credencial real, alteracao operacional, deploy ou push. Fila e nucleo exclusivamente de ensaio; persistencia operacional segregada, processamento autenticado e homologacao externa continuam pendentes.

## Incremento 09 - decisao consultiva de evento Production por GET em ensaio

- Store de fila cria snapshot tipado sem construtor publico, sob marcador Production, transacao serializavel/applock e lease vigente SQL. Liga evento/fingerprint/tipo/lease/tentativas a cobranca criada e vinculada, origem/saldo persistidos, titular/cliente e identidades de banco/conta. Transacao termina antes de qualquer HTTP.
- Cliente GET existente exige identidades coincidentes, confirma conta remota aprovada e compara pagamento por id/referencia/cliente/valor/meio/deleted/status; status deve ser conciliavel pelo tipo de evento na politica financeira existente. Recibo tipado imutavel, sem chave, token ou efeito financeiro.
- Store revalida snapshot inteiro, saldo, recibo, marcador e lease antes do INSERT parametrizado em tabela minima somente fixture. Snapshot hash liga decisao ao contexto local original. Uma decisao por evento, replay identico no lease vigente sem UPDATE, outro snapshot/lease/status ou drift bloqueados. Nao conclui fila automaticamente nem altera cobranca/pagamento/baixa.
- RED: cache-only restore exit 0, build Release 10,21 s exit 1 com 0 avisos e 12 erros esperados CS0246/1061 (contratos e metodos novos ausentes). GREEN build no-restore Release 4,89 s exit 0, zero avisos/erros; fixture GUID 26/26, inclusive conta/ambiente/lease, dados remotos, status estorno, alteracao do marcador/saldo/snapshot, concorrencia/replay e zero efeito financeiro.
- Regressoes: fila Production 38, recepcao 32, reserva 50, consulta Production 73, ambientes 45, payload 16, guarda 7 e Asaas 57, todas exit 0. Total 344 verificacoes em nove suites. Guardas duplas RAM 9,66–10,15 GiB, CPU maximo 29%, zero build concorrente. Count-only master zero fixtures restantes.
- Nao e processamento financeiro operacional. Sem migration, rota, DI, HTTP externo, chave real, baixa, estorno, envio, ativacao, deploy ou push. Ainda faltam efeitos financeiros de ensaio, fluxo de ponta a ponta, isolamento/persistencia operacional, autenticidade externa e homologacao formal.