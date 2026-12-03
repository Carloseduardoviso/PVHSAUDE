# Integracao futura de pagamentos - Asaas

Estado atual: desabilitada. Nenhum cliente HTTP, webhook publico ou credencial configurado.
O registro manual de pagamentos permanece independente.

## Requisitos antes de habilitar
- Confirmar contrato atual da API Asaas e autenticar apenas em Sandbox inicialmente.
- Guardar chaves e segredo de webhook fora do Git, em configuracao protegida.
- Persistir vinculo unico entre cliente externo, mensalidade e cobranca externa.
- Implementar outbox e reconciliacao para evitar duplicidade em falhas de rede.
- Validar autenticidade do webhook, deduplicar eventos e conferir valor, moeda e referencia.
- Confirmar estado da cobranca no provedor antes de registrar baixa.
- Reutilizar regras financeiras e transacoes locais; nunca alterar status cadastral diretamente.
- Tratar estornos, pagamentos parciais, divergencias e eventos fora de ordem.
- Homologar PIX, boleto e cartao sem armazenar dados de cartao.
- Exigir autorizacao explicita para ativacao em producao.

A interface IProvedorCobrancaExterna e o adaptador desabilitado nao realizam chamadas externas.
