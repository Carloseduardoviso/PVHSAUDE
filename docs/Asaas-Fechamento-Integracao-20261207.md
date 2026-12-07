# Etapa 01.49 — Retomada exclusiva Asaas e gate de homologacao

Data: 07/12/2026. Decisao: finalizar Asaas antes de qualquer nova etapa de mensageria WhatsApp. Todas as estruturas WhatsApp existentes permanecem preservadas, mas seu desenvolvimento e envio ficam pausados.

## Estado tecnico confirmado nesta etapa

- Build `dotnet build PVHSAUDE.slnx -c Release --nologo -v quiet`: **0 erros, 0 avisos**.
- 8 suites Asaas executadas com HTTP simulado e, quando aplicavel, LocalDB isolado; **161 verificacoes PASS**:
  - `--asaas`: 44
  - `--asaas-sql`: 16
  - `--asaas-webhook`: 20
  - `--asaas-conciliacao`: 12
  - `--asaas-baixa`: 18
  - `--asaas-worker`: 9
  - `--asaas-checkout-publico`: 20
  - `--asaas-checkout-sql`: 22
- `--asaas-probe` adicional: teste de diagnostico HTTP simulado aprovado, sem autenticacao remota.
- `scripts/Verificar-Prontidao-Webhook-Asaas-Sandbox.ps1`: receptor isolado presente, porta 5089 livre, token local protegido presente. **User Secrets Asaas ausentes no computador 080001325ADPLAN**. Nenhuma consulta real, cobranca, webhook ou postagem financeira efetuada nesta etapa.
- Historico: a segunda conta Sandbox havia permitido uma cobranca PIX ficticia de R$ 5 e simulacao de confirmacao em 05/12/2026 no DESKTOP-MI73RHO. Esta execucao nao repetiu nem consultou aquela cobranca.

## Gate de homologacao Asaas (sem risco de duplicacao)

1. Utilizar computador/perfil autorizado com chave **Sandbox** valida em armazenamento secreto local, sem transferir token para Git/chat/logs. O DESKTOP-MI73RHO permanece offline neste vinculo, e a maquina atual nao tem essa chave.
2. Validar somente leitura (`scripts/Testar-Homologacao-Asaas.ps1 -TestarConexaoLeitura`) antes de qualquer escrita; conferir estado da conta Sandbox e pagamento de teste existente. Nunca repetir POST com mesma intencao apos resultado incerto.
3. Preparar HTTPS temporario supervisionado e receptor isolado, com e-mail de alerta autorizado e token de webhook diferente da API key. A maquina atual tambem nao tem `cloudflared`. Nao abrir endpoint sem validacao de 401 sem token, limites e /health.
4. Conferir webhooks existentes via GET paginado, cadastrar apenas sob autorizacao expressa e com opt-in seguro. Receber evento realmente originado no Asaas Sandbox, testar duplicidade, ordem, conciliacao, pagamento confirmado e estorno em banco exclusivo de homologacao.
5. Auditar encerramento (`Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1 -ExigirInativo`), inativar o webhook e revisar filas interrompidas antes de derrubar o tunel.
6. Validar backup/restore, migrations pendentes e rollout da API com **banco nao produtivo** antes de qualquer implantacao. A API tem `Database.MigrateAsync` na inicializacao; nao iniciar contra o banco principal sem gate de mudanca.

## Bloqueadores externos

- Ausencia de credencial da segunda conta Sandbox no perfil atual; sem consulta autenticada externa.
- Ausencia do tunel HTTPS nesta maquina; webhook real ainda sem entrega confirmada.
- Publicacao em producao permanece proibida ate aceite da homologacao Sandbox e autorizacao separada.

Proxima fase 01.50: executar diagnostico de leitura e homologacao supervisonada quando os prerequisitos estiverem disponiveis; enquanto isso, evoluir os testes internos de resistencia de webhook/conciliacao sem ativar Escritas/Worker/Financeiro.
