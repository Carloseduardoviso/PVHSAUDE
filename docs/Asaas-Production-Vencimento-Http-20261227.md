# Asaas Production — conferência de vencimento do recibo HTTP (27/12/2026)

O cliente Production existente já implementa emissão com ticket único, reconciliação e bloqueio operacional. O recibo inicial do POST de cobrança não conferia o vencimento devolvido. O contrato exige agora que dueDate seja exatamente igual ao vencimento da reserva persistida, no formato canônico YYYY-MM-DD. A documentação de criação define dueDate como obrigatório; a resposta de pagamento deve identificar o mesmo compromisso. Referência: https://docs.asaas.com/reference/criar-nova-cobranca

A divergência, ausência, valor nulo ou formato não canônico mantém a reserva em ReconciliacaoPendente, sem vincular o recibo, baixa ou repetir o POST. Não foram alterados os caminhos GET para alterações de vencimento externas; sua política de reconciliação exige revisão específica.

## Evidência

- RED: o teste Vencimento divergente falhou antes da alteração de código.
- GREEN: build Release com 0 avisos e 0 erros; seis suítes com código 0.
- Contrato HTTP: 91 verificações; adaptador runtime: 31; serviço runtime: 25; checkout runtime: 25; policy runtime: 7; schema SQL: 38. Total 217 verificações.
- Os ensaios SQL desta execução utilizaram LocalDB descartável no notebook Windows, com dados fictícios e HTTP terminal simulado. A fábrica operacional permanece NO-GO.
- O SQL Server Developer em container não foi iniciado nesta execução: RAM física livre medida 5,29 e 5,66 GiB, abaixo do limite de 8 GiB do protocolo da fixture existente; os containers RAC continuam ativos. Homologação SQL Linux do candidato pendente. O ensaio TLS sintético anterior não é prova desta revisão.
- Nenhum deploy, alteração de flags, credencial real, operação financeira ou migration operacional.
