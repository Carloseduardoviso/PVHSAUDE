# Asaas Production - escopo revisado 2026-12-27

Decisao do responsavel: utilizar VPS e SQL Server existentes, sem contratar infraestrutura adicional. A autoridade externa independente deixa de ser requisito de arquitetura para o release inicial. Os candidatos anteriores permanecem preservados, sem ativacao automatica.

Escopo inicial: cobranca avulsa, PIX, boleto e cartao hospedado, webhook autenticado e conciliacao. Reutilizar clientes e runtime segregados existentes. Manter flags Sandbox desligadas em Production, identidade SQL e conta remota verificadas, TLS confiavel, idempotencia, privilegio minimo e migracoes explicitas.

Risco residual: restauracao antiga pode reverter checkpoints locais. Antes de qualquer restauracao, suspender emissoes e processamento financeiro; apos restauracao, manter suspensao ate reconciliar com Asaas, revisar pendencias e obter novo aceite operacional. Esse procedimento precisa ser implementado e ensaiado; nao constitui protecao automatica contra rollback silencioso.

Prioridade: backup e recuperacao na infraestrutura existente, TLS SQL, baseline de migrations, homologacao Sandbox, pacote de release e ativacao controlada. Nao substituir evidencias por flags. Este registro nao habilita runtime, nao altera VPS e nao autoriza cobrancas reais.
