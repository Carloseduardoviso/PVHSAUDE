# PVH Saúde — Fase 11: painel administrativo visual do Asaas Sandbox

Data: 12/12/2026. Desenvolvimento local apenas, sem implantação na VPS.

## Entregue
- Tela `/Administracao/AsaasParcelas` em ASP.NET MVC, somente leitura.
- Cards de situação da fila: pendentes, reservados, concluídos, falhas definitivas, leases vencidos e decisões auditadas.
- Tabela paginada com ID, tipo, categoria, estado, tentativas, recebimento e decisão de auditoria; filtros por status, sem exibir payload completo nem dados de cartão ou pagador.
- Novo `AsaasParcelasController` protegido por Administrador e permissão financeira `Configurar`. A consulta utiliza o cliente de monitoramento existente da API e não faz POST nem modifica cobranças.
- Estado seguro quando monitoramento Sandbox está desativado: exibe mensagem e não tenta contornar as flags.
- Testes `--asaas-parcelas-painel-web`: 12 verificações de RBAC, filtros, paginação, erros HTTP e exclusivamente GET.
- Correção de erro de sintaxe encontrado no teste antigo `AsaasWebhookParcelasPonteSqlTests.cs` (texto incidental após um valor de configuração), para restabelecer a compilação e regressão.
- Testes gerais: 25 suítes e 493 verificações, mais 2 preflights mock. Nenhuma chamada externa Asaas, cobrança ou webhook real.
- Compilação Release do frontend e testes: zero erros/avisos.

## Limites
- A tela é o primeiro estágio visual, com indicadores da fila geral de webhooks. Ainda **não** oferece visão por parcela e beneficiário, detalhes financeiros reconciliados, botão de decisão, nem ações administrativas. Apresentar estas melhorias apenas depois de avaliar exposição dos dados e necessidade de UX.
- O controle de parcelas e o reconciliador existem na API mas não são ativados pela tela.
- O Asaas Sandbox na Hostinger segue com flags financeiras desativadas; Production continua com Asaas desabilitado.

## Pendências prioritárias para produção
1. Regras de negócio aprovadas: liberação da carteirinha, elegibilidade, inadimplência, estorno e chargeback.
2. Checkout parcelado de ponta a ponta, incluindo confirmação segura de valor total/parcelas e dados exibidos no checkout hospedado.
3. Homologação oficial Sandbox de cartão parcelado e eventos reais; testar idempotência de reentregas e reconciliação.
4. Corrigir segredos versionados em configurações de desenvolvimento e avaliar rotação, sem expor valores.
5. Testar restore de backup atual, revisar migrações e executar deploy somente em homologação, com rollback.
6. Criar cliente operacional Production separado, testes de segregação e autorização financeira antes de discutir habilitação de cobranças reais.
