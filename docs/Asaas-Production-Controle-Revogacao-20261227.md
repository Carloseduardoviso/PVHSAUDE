# Asaas Production - controle de revogacao (27/12/2026)

Estado: candidato isolado, sem liberacao operacional. A trava de runtime continua fechada.

- Controle assinado com ECDSA P-256 e chave distinta da autorizacao.
- Vinculo ao identificador e digest da autorizacao, sequencia monotona e validade maxima de 60 segundos.
- Regra de checkpoint rejeita retrocesso, conflito e reativacao apos parada ou revogacao.
- Contrato de armazenamento exige commit atomico e duravel; a fixture e somente em memoria. Nenhum provedor persistente foi registrado na aplicacao.
- Ausencia de controle, falha de assinatura ou armazenamento indisponivel resulta em negacao. PodeOperar permanece false.

Validacao local Windows via Remote Desktop Commander: build Release sem avisos ou erros; cinco suites com exit 0.
- Controle: 31 verificacoes
- Admissao: 35
- Preflight: 24
- Escopo SQL puro: 60 (mais uma linha PASS de resumo)
- Politica runtime: 7
Total: 157 verificacoes, sem contabilizar a linha de resumo.

Pendencias: armazenamento persistente e concorrencia real, autoridade de controle independente, SQL descartavel (requisito de memoria livre nao atingido), TLS confiavel, inventario e backup/restauracao da base operacional, homologacao externa Sandbox, plano de rollback e autorizacao por etapa. Nenhum deploy, migracao, flag ou cobranca real foi executado.
