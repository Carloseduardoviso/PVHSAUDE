# PVHSAUDE — Etapa 15: diagnóstico da implantação e HTTPS Asaas Sandbox
Data: 11/12/2026. Máquina de origem: 080001325ADPLAN.

## Evidências confirmadas (sem escritas remotas)

- Web/Api compilados Release com 0 erros e 0 avisos.
- O repositório inclui `Caddyfile` com `POST /api/integracoes/asaas/webhook` encaminhado a `api:8080`, enquanto demais URLs são encaminhadas a `web:8080`.
- `compose.yaml`: Caddy e API participam da rede `backend`, e `docker compose config --quiet` passou com valores locais fictícios para satisfazer interpolação. Nenhum container foi iniciado/alterado; segredos reais não foram usados neste comando.
- `scripts/Diagnosticar-Webhooks-Asaas-Sandbox.ps1`, consulta GET autenticada: **1 webhook ativo**, host `pvhsaude.com.br`, ID `b7832126-ecf3-4745-98ef-a0ea4efe6a14`. O ID local não foi encontrado e não deve ser preenchido automaticamente.
- `scripts/Auditar-Ciclo-Webhook-Asaas-Sandbox.ps1`, GET: **ativos=1, filasInterrompidas=0**. Isso descreve o cadastro na conta, não confirma recebimento ou sucesso das entregas.
- O GET a `https://pvhsaude.com.br/` falhou por falha de confiança SSL/TLS no computador usado. Inspeção de certificado remoto constatou interceptação por dispositivo Fortinet (emissor Fortinet). **Não desabilitar verificação de certificado** e não inferir indisponibilidade do servidor por esse teste.
- DNS observado localmente: `pvhsaude.com.br` respondeu `2.25.228.98` neste ambiente; pode ser filtragem/redirecionamento da rede. Não assumir que é o IP público correto do serviço.
- Não foi localizada configuração SSH da VPS no computador; não há evidência de qual versão de Caddy/Compose está efetivamente instalada na Hostinger.
- As etapas 10 a 14 seguem com alterações locais não versionadas; alterações Graphify preexistentes preservadas.

## Pendências críticas antes de disponibilizar pagamento da carteirinha

1. Verificar em acesso autorizado à Hostinger o `Caddyfile`, redes Docker, status dos serviços, resolução de `api:8080` e emissão do certificado HTTPS público sem interceptação por proxy.
2. Confirmar entrega real autenticada do webhook ativo no painel Asaas (últimos eventos, HTTP da entrega, retries/erros) e persistência no SQL isolado/autoridade da API, sem pagamentos nem baixas.
3. Garantir que o banco destinado à homologação seja **isolado do banco principal**, com backup e migrations revisadas; Compose atual aponta para banco `PVHSAUDE` e não pode ser usado inadvertidamente para homologação.
4. Habilitar as flags de checkout apenas após separação e aprovação explícitas do ambiente de homologação. As verificações anteriores mostram chave Sandbox disponível e conta aprovada, mas os gates de escrita continuam desligados.
5. Confirmar o checkout da carteirinha no browser com PIX de teste, sem compartilhar token, CPF ou credenciais; validar idempotência e confirmação via webhook.
6. Planejar publicação e retorno (rollback) com snapshot/backup do SQL. Não executar `docker compose up` ou `database update` apontando para banco principal sem revisão.

## Próxima validação sem escrita
- Acesso autenticado de leitura ao ambiente Hostinger para verificar `docker compose ps`, configuração carregada do Caddy e logs de entregas. Não confundir `git` local com estado do servidor.
- No painel Asaas Sandbox, conferir histórico do webhook ativo e respostas recentes da URL HTTPS, mantendo as credenciais fora de logs e repositório.

Nenhuma cobrança, alteração no Asaas, banco, deploy na VPS, worker ou operação financeira foi executada nesta etapa.
