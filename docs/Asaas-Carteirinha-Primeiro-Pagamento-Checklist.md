# Carteirinha PVH Saúde — Roteiro do primeiro pagamento de teste

Verificado em 11/12/2026 no computador 080001325ADPLAN, com checkout desabilitado e somente consultas GET à API oficial de homologação. **Nenhum pagamento real ou de teste foi emitido.**

## Diagnóstico confirmado

- A conta Asaas Sandbox responde HTTP 200 em `myAccount/status/` e `pix/addressKeys`. Situação geral/comercial/bancária/documentos: `APPROVED`. Chaves PIX: 1, situação `ACTIVE`.
- A chave de homologação está presente nos User Secrets da API. Nenhum segredo deve ser copiado para o código, os arquivos versionados ou o frontend.
- Os arquivos `appsettings*.json` de Web e API não contêm bloco Asaas; o estado efetivo dependerá de User Secrets, environment variables e configuração do servidor.
- Preflight local: `Asaas:Enabled=true`, `Asaas:Environment=Sandbox`; `Asaas:SandboxWritesEnabled`, `Asaas:SandboxCheckoutEnabled`, `Asaas:SandboxPublicCheckoutEnabled`, webhooks e workers desabilitados ou ausentes; token de autenticação dos webhooks ausente. A aplicação Web também exige `Asaas:SandboxPublicCheckoutEnabled` e `Asaas:Environment=Sandbox`.
- O formulário público `/Carteirinha` já implementa etapas de cadastro, endereço, dependentes e pagamento. Quando a Web e a API comprovam disponibilidade, expõe PIX, boleto e link seguro de cartão Asaas Sandbox, com idempotência por token.
- A disponibilidade da conta via GET **não equivale** à homologação da emissão do checkout nem à confirmação de pagamento por webhook.

## Sequência operacional antes de habilitar emissão de testes

1. Selecionar banco SQL exclusivamente de homologação, validar marcadores de identidade e segregação de contas, realizar backup verificável e revisar/aplicar migrations pendentes em janela controlada. Nunca usar o banco principal nesta fase.
2. Configurar Web e API de homologação com URL correta, TLS e segredos por variáveis/secret store, sem adicionar chaves ao Git. Exigir `Asaas:Environment=Sandbox` em ambos os serviços.
3. Revalidar conta, cliente/credenciais Asaas e configuração de webhook HTTPS com token exclusivo, sem mistura de credenciais produção/Sandbox.
4. Autorizar explicitamente os gates de criação **somente no Sandbox** em configuração isolada: API `Asaas:SandboxWritesEnabled`, `Asaas:SandboxCheckoutEnabled`, `Asaas:SandboxPublicCheckoutEnabled` e Web `Asaas:SandboxPublicCheckoutEnabled` (além do gate de ambiente). Não habilitar `Asaas:SandboxFinancialPostingEnabled` ou worker financeiro nesta fase.
5. Fazer 1 pedido de teste com dados de homologação, selecionar PIX e verificar no GET o ID do cliente, referência externa, valor, meio e status antes de exibir QR Code/link. Confirmar que POST repetido não gera nova cobrança.
6. Repetir os cenários de boleto e cartão com dados de teste aprovados pelo Asaas. O cartão usa página hospedada no Asaas Sandbox; não coletar cartão no site PVH Saúde.
7. Validar a notificação webhook HTTPS e sua reentrega, duplicidade, concorrência, reservas, auditoria e conciliação com evento autenticado. Uma tela com status `PagamentoEfetuado` não deve por si só ativar a carteirinha.
8. Somente após evidências de homologação, segurança, backups, monitoramento e aprovação de operação avaliar separadamente o plano de produção na Hostinger. Não reutilizar dados e credenciais do Sandbox.

## Comandos de verificação sem emissão

- `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Testar-Homologacao-Asaas.ps1`: avalia flags, User Secrets e presença de gates, sem cobranças.
- `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Diagnosticar-Asaas-Sandbox.ps1`: GET de status e de chaves PIX no Sandbox. Evitar executar em logs que incluam chaves; o script não imprime as credenciais.
- `dotnet src/Tools.Asaas/bin/Release/net10.0/PVHSAUDE.Tools.Asaas.dll regressao-offline .`: regressão offline sem cobranças.

**Próxima entrega orientada à carteirinha:** homologação ponta a ponta de **uma** cobrança PIX de teste, após validação do SQL isolado e autorização dos gates; nunca emitir cobrança automaticamente durante testes de regressão.
