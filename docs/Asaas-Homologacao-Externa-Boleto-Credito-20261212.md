# PVHSAUDE — Testes externos Asaas Sandbox em 12/12/2026

## Escopo e execução
Foram executadas consultas GET e, exclusivamente na API oficial Sandbox (`https://api-sandbox.asaas.com/v3`), criados um cliente fictício e duas cobranças de teste com `externalReference` fixa. Nenhuma chave de API, documento de identificação, ID remoto ou linha digitável foi impressa nos logs. Nenhuma chamada à API de pagamentos Production foi realizada.

## Evidências obtidas
- Cliente de teste: cadastrado no Sandbox, com notificações desabilitadas e referência `pvh-hmlg-meios-20261212-cliente`.
- BOLETO: cobrança Sandbox de **R$ 10,00** criada com referência `pvh-hmlg-meios-20261212-boleto`. GET autenticado retornou `status=PENDING`, `billingType=BOLETO`, valor conferido e linha digitável disponível.
- CREDIT_CARD: cobrança Sandbox de **R$ 10,00** criada com referência `pvh-hmlg-meios-20261212-credit_card`. GET autenticado retornou `status=PENDING`, `billingType=CREDIT_CARD`, valor conferido e URL de fatura HTTPS oficial do domínio `sandbox.asaas.com`.
- Reexecução do script **sem opção de escrita** identificou as duas cobranças existentes por `externalReference` e reutilizou os registros, sem novo POST. Resultado exit 0.
- Ferramenta criada: `scripts/Homologar-Meios-Asaas-Sandbox.ps1`. Sem parâmetro, usa exclusivamente GET; com `-Executar`, admite somente a chave de Sandbox e cria registros ausentes. Se a resposta ao POST for indeterminada, interrompe e exige conciliação em execução posterior; não repete POST automaticamente.
- Produção: `Asaas__Environment=Production`, `Asaas__Enabled=false`. API, Web, Caddy e SQL Server saudáveis.
- Homologação na VPS: API e Web saudáveis, mas `SandboxWritesEnabled=false`, `SandboxCheckoutEnabled=false` e `SandboxFinancialPostingEnabled=false` preservados.
- SQL `PVHSAUDE_HOMOLOGACAO`: antes dos testes externos de emissão, zero intenções, zero vínculos de clientes e zero vínculos de cobrança; estes testes diretos na API Asaas **não** criam nem validam esses vínculos do PVH Saúde.

## Escopo ainda não homologado
- Confirmar ou simular pagamento do boleto no Sandbox, auditar eventos entregues no webhook HTTPS e correlacionar com dados do PVH Saúde.
- Validar aprovação e recusa de cartão com dados de teste no portal oficial Asaas, sem capturar número/CVV no PVH Saúde.
- Concluir criação via **checkout público integrado ao PVH Saúde**, persistência e reconciliação do webhook, baixa financeira e eventual liberação de carteirinha.
- Cartão de débito e parcelamento não estão implementados como opções explícitas no checkout atual.
- Clientes HTTP de Production ainda bloqueados por política de segurança; nenhum pagamento real autorizado.

## Referências
- https://docs.asaas.com/reference/criar-nova-cobranca
- https://docs.asaas.com/reference/criar-novo-cliente
- https://docs.asaas.com/reference/obter-linha-digitavel-do-boleto
- https://docs.asaas.com/reference/confirmar-pagamento

## Segurança
Todos os lançamentos desta etapa foram feitos em **Sandbox**, sem movimentação de dinheiro real. Reverter ou confirmar cobranças de teste requer operação separada. Nenhuma mudança em VPS, serviços de produção, banco ou flags.

## Atualizacao supervisionada: confirmacao de boleto Sandbox
- Mediante aprovacao expressa no painel Remote Desktop Commander, foi executada **uma unica** simulacao de confirmacao da cobranca BOLETO Sandbox identificada por `externalReference=pvh-hmlg-meios-20261212-boleto` (valor R$ 10,00, modalidade BOLETO, status anterior PENDING).
- POST ao endpoint oficial Sandbox de simulacao retornou `status=RECEIVED`; GET subsequente da mesma cobranca confirmou `status=RECEIVED`. Nenhum POST de confirmacao foi repetido.
- Consulta SQL de homologacao apos a confirmacao: `AsaasEventoWebhook=3`, `AsaasEventoRecepcao=0` e `AsaasEventoFila=0`. O numero de registros legados aumentou em relacao a leitura anterior (2), mas a correlacao pelo evento e a entrega HTTP exata ainda precisam ser auditadas antes de afirmar sucesso ponta a ponta. Nenhuma baixa financeira nem concessao de carteirinha confirmada.
- Caddy na VPS permaneceu `healthy`, flags de producao e de homologacao permaneceram bloqueadas conforme auditoria anterior.
- CREDIT_CARD continua `PENDING`, com fatura Sandbox oficial disponivel; nenhum cartao foi processado/confirmado. DEBIT_CARD nao implementado.
