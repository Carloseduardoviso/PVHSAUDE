# PVHSAUDE - Preflight Hostinger / Asaas (12/12/2026)

## Escopo
Auditoria de leitura a partir da maquina 080001325ADPLAN; sem deploy, migracoes, alteracoes DNS, modificacoes no Asaas, pagamentos ou baixas financeiras.

## Validacoes confirmadas
- Repositorio local: `C:\Users\05035144208\source\repos\PVHSAUDE`, branch `main`, HEAD `1a0ebec`.
- A regressao offline anterior desta sessao passou: 16 suites, 318 verificacoes, 2 mocks; compilacao Release 0 erros / 0 avisos.
- `git diff --check` passou; modificacoes preexistentes em `graphify-out` preservadas.
- `Caddyfile` local contem rota `POST /api/integracoes/asaas/webhook` para `api:8080`, outras rotas para `web:8080`.
- `compose.yaml` local ainda aponta `ConnectionStrings__DefaultConnection` para `Database=PVHSAUDE`, e inclui servico `migrator`: **nao iniciar compose para homologacao contra banco principal**.
- Hostinger MCP cadastrado no Codex como `https://mcp.hostinger.com`, transporte HTTP/OAuth. Estar configurado nao confirma sessao autenticada nem acesso a VPS.
- No computador, nao ha alias SSH em `~/.ssh/config`. Nao se estabeleceu sessao de terminal na VPS.
- Teste `curl -I https://pvhsaude.com.br/` falhou por timeout de resolucao (12 s). Resolvedor local retornou `2.25.228.98`. Este resultado pode refletir DNS/restricoes/interceptacao da rede local; nao prova indisponibilidade externa.

## Pendencias / criterios para aprovar homologacao publica
1. Identificar VPS autorizada e executar apenas consultas de leitura em `/opt/pvhsaude` (status Docker, redes, Caddy e certificados), sem imprimir variaveis ou credenciais.
2. Comparar arquivos realmente carregados na VPS com versao Git, e validar `api:8080/health` a partir da rede Docker.
3. Conferir no painel Asaas Sandbox historico de entregas e codigos HTTP do webhook ativo. Cadastro ativo nao equivale a entrega bem-sucedida.
4. Preparar SQL de homologacao explicitamente isolado, sem migrator automatico apontando para banco principal. Confirmar backup/restauracao antes de alteracoes em servidor.
5. Manter flags de escrita, worker, baixa e cobrancas reais desabilitadas ate testes reais supervisionados e autorizacao.

## Estado
Somente verificacoes locais efetuadas. Nenhuma mudanca realizada na VPS, conta Asaas, bancos, DNS ou servicos de producao. Nao liberar checkout nem considerar homologacao concluida.
