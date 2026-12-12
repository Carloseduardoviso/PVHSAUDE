# PVH Saúde — Fase 12: detalhamento de parcelas no painel administrativo

Data: 12/12/2026. Entrega exclusiva de código e testes locais, sem deploy ou migrations remotas.

## Implementado

- Novo serviço `AsaasParcelasPainelConsultaService` com consulta somente leitura ao ledger SQL da homologação Sandbox, condicionada à flag exclusiva `Asaas:Sandbox:AdminInstallmentReadEnabled` (desligada por padrão) e `Asaas:Enabled=true` em ambiente `Sandbox`.
- Endpoint `GET /api/integracoes/asaas/admin/parcelas/{vinculoId}` sob autorização de Administrador com permissão Financeiro, GUID de identidade válido e limitação de requisições `login`.
- Visualização `/Administracao/AsaasParcelas/Detalhes?vinculoId=...` com total, valor recebido, quantidade e estado de cada parcela, datas de confirmação/estorno/chargeback e aviso de ledger incompleto. Não exibe nome, CPF, endereço, dados de cartão ou tokens Asaas.
- Novo cliente HTTP tipado `AsaasParcelasDetalheApiClient`, incorporado à autenticação existente do Web. Apenas GET, sem pagamentos nem alterações de estado.
- O indicador `TodasRecebidas` é apenas informativo: nunca libera automaticamente adesão ou carteirinha. O grupo só é marcado como completo se número, quantidade e soma das parcelas coincidirem com a reserva.
- Nenhum botão de conciliação/decisão, endpoint financeiro de escrita ou agendamento foi adicionado à interface.

## Testes

- API administrativa: 21 verificações (incluindo RBAC e nova flag independente).
- Tela Web: 18 verificações, incluindo acesso indevido, GUID inválido, respostas 401/403/404/503 e GET apenas.
- Nova suíte `--asaas-parcelas-painel-sql`: 11 verificações em SQL LocalDB isolado, registros incompletos, pagamento parcial, estorno, chargeback e manutenção da adesão não quitada.
- Regressão offline total: **26 suítes, 513 verificações, 2 preflights simulados**, sem chamadas externas ao Asaas, sem chaves reais.
- Compilação Release do projeto de testes com 0 erros e 0 avisos. SQL temporário removido ao final.

## Limitações e próximo avanço

- Visualização de detalhes pelo identificador do vínculo; a tela geral de webhooks ainda não fornece uma listagem específica de grupos parcelados com filtro e navegação para os detalhes.
- Requer migrations de fases anteriores implantadas em homologação antes de usar o novo endpoint com dados reais.
- Próximos passos prioritários são checkout público parcelado com aceite do valor total, homologação Asaas Sandbox com eventos reais, política aprovada de liberação/suspensão da carteirinha e testes de implantação/rollback.
- A Hostinger continua com containers healthy, `Asaas__Enabled=false` em produção, e flags de escrita/checkout/baixa desligadas em homologação.
- Nenhuma migration, deploy, mudança de containers ou configuração remota foi realizada. Preservados arquivos Graphify preexistentes.
