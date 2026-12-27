# Asaas Production - checkpoint SQL de ensaio (27/12/2026)

Estado: ensaio isolado, sem liberacao operacional.

Implementado provedor ICheckpointStore restrito a LocalDB MSSQLLocalDB e catalogo descartavel com prefixo e GUID. O destino e construido internamente, sem credenciais externas, e exige marcador proprio de identidade. Uma transacao serializavel com trava SQL exclusiva aplica Advance; a durabilidade atrasada deve estar desabilitada. Falhas de SQL e commits ambiguos nao autorizam operacao. A tabela e criada somente na fixture de testes. Nao ha DI, migracao operacional ou uso do banco da VPS.

Evidencias: build Release, zero erros e avisos; 5 suites exit 0:
- Checkpoint SQL: 25 (inclui concorrencia entre conexoes, rollback, marcador e assinatura/revogacao ponta a ponta).
- Controle candidato: 31.
- Admissao candidata: 35.
- Escopo SQL puro: 60 (mais linha de resumo).
- Politica runtime: 7.
Total 158 verificacoes. A fixture descartavel foi removida ao final. O primeiro ensaio de 21 verificacoes tambem passou; nao somado.

Limites: nao foi testado reinicio do servidor, replicacao, restaure de backup ou falha de energia; o SQL e LocalDB e nao container Linux. O provedor nao e um armazenamento operacional. A proxima etapa exige desenho do provedor de producao com identidade e TLS, migracao revisada, protecao contra perda/rollback de checkpoint, integracao de autoridade real e testes de indisponibilidade. A trava de runtime continua fechada. Nenhum deploy, migracao operacional ou cobranca real.
