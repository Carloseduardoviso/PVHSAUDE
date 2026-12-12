# PVHSAUDE - Inspecao real da VPS Hostinger (12/12/2026)

## Escopo e seguranca
Inspecao remota autenticada somente leitura via SSH (maquina 080001325ADPLAN, VPS srv1986196), sem reiniciar containers, executar migrations, alterar DNS, criar cobrancas ou mudar configuracoes. Nao imprimir nem copiar segredos.

## Evidencias verificadas na VPS
- SSH com chave preexistente: conectado. Diretorio `/opt/pvhsaude` encontrado.
- Docker Compose de producao (`/opt/pvhsaude/compose.yaml`): `api`, `web`, `caddy`, `sqlserver` rodando e saudaveis.
- Docker Compose de homologacao (`/root/pvhsaude-homologacao/compose.yaml`): `api-hmlg` e `web-hmlg` rodando e saudaveis.
- Caddy ativo: `caddy validate --config /etc/caddy/Caddyfile` retornou `Valid configuration`. Aviso nao bloqueante sobre formatacao.
- DNS interno: Caddy resolve `api` e `web`. GET interno `http://api:8080/health` e GET interno `http://pvhsaude-homologacao-api-hmlg-1:8080/health` retornaram HTTP 200.
- HTTPS TLS, testado na propria VPS com `curl --resolve ...:443:127.0.0.1`, verificacao de certificado ligada: `pvhsaude.com.br/` HTTP 200 e `hmlg.pvhsaude.com.br/` HTTP 404 intencional na raiz, ambos com `ssl_verify=0` (certificado validado).
- `POST /api/integracoes/asaas/webhook` sem token retornou HTTP 401 em ambos os hosts; payload invalido nao foi aceito.
- No Caddy da VPS, webhook de producao encaminha para `api:8080`; webhook de homologacao encaminha para `pvhsaude-homologacao-api-hmlg-1:8080`. Outras rotas do host de homologacao retornam 404 por configuracao.
- Banco configurado na API de producao: `PVHSAUDE`; banco configurado na API de homologacao: `PVHSAUDE_HOMOLOGACAO`. Consulta SQL somente leitura confirmou ambos existentes e `ONLINE`. Sao bancos distintos na mesma instancia SQL Server.
- Homologacao: `Asaas__Environment=Sandbox` e `Asaas__Enabled=true`; flags `SandboxWritesEnabled`, `SandboxFinancialPostingEnabled`, `SandboxWorkerEnabled`, `SandboxCheckoutEnabled`, `SandboxPublicCheckoutEnabled`, `SandboxMensalidadeCheckoutEnabled` explicitamente `false`; `SandboxWebhooksEnabled=true`.
- A API homologacao participa tanto da rede `pvhsaude-homologacao_hmlg-backend` quanto da rede compartilhada `pvhsaude_backend`. Isso permite acesso ao SQL compartilhado e exige preservar o controle de acesso. Os bancos sao separados logicamente, nao ha isolamento fisico de SQL.
- Log recente (ultimos 30 minutos): zero linhas classificadas como erro no Caddy e zero ocorrencias do padrao error/fatal/exception na API de homologacao; isso nao garante ausencia de falhas em periodos anteriores.
- Checkout de producao na VPS permanece sem intervencoes. Nao foi realizada entrega real de evento Asaas nesta auditoria.

## Divergencia entre servidor e Git
- VPS em `/opt/pvhsaude`: HEAD `1a0ebec`, alteracoes locais em `Caddyfile` e `compose.yaml` e snapshots locais. Repositorio de desenvolvimento e GitHub `main`: `aeb9a53` antes desta documentacao. A VPS nao esta sincronizada com o ultimo commit e suas alteracoes locais **nao devem ser sobrescritas**.
- O Compose de homologacao encontra-se em `/root/pvhsaude-homologacao/compose.yaml`, fora da arvore principal. Nunca executar o Compose de producao como substituto de homologacao.

## Pendencias para homologacao de recebimento real
1. Confirmar por GET autenticado ou painel Asaas Sandbox o host cadastrado, historico de entregas, status HTTP, retentativas, `enabled` e `interrupted`; nao inferir entrega bem-sucedida somente do HTTP 401 sem token.
2. Confirmar politica de firewall e protecao do endpoint publico; manter token de webhook fora do Git e logs.
3. Validar persistencia de webhook real na inbox do banco `PVHSAUDE_HOMOLOGACAO`, com idempotencia e auditoria, sem ativar baixa, worker ou checkout.
4. Revisar backup e plano de rollback antes de qualquer deploy ou migracao.

## Resultado
**Preflight de infraestrutura e TLS aprovado**. A **homologacao real de eventos Asaas ainda nao esta concluida**. Nenhum servico reiniciado, nenhum banco modificado, nenhuma cobranca efetuada.
