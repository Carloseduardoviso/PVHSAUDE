# Asaas Production: vinculo offline de evidencias observadas (28/12/2026)

Base: `42fb46c`, worktree isolada. **NO-GO.** Este incremento nao e uma autorizacao de ativacao, nao muda o runtime policy, DI, portas, rotas, flags, credenciais, schema ou VPS.

## Decisao e alcance

O candidato de admissao aceita uma assinatura sobre dez hashes declarados. Isso nao prova que os relatorios foram localizados ou que seus bytes coincidem. A proxima frente minima e comparar os bytes dos dez relatorios observados com cada hash aceito pela assinatura, preservando identidade, janela, capacidade, parada e revogacao existentes. Alternativas descartadas: aceitar somente flags (nao prova nada), alterar o gate permanente (perigoso), ou construir uma autoridade externa adicional (fora do escopo revisado pelo responsavel).

`AsaasProductionEvidenceBindingCandidate.EvaluateBound` reutiliza a admissao existente, exige exatamente dez relatorios distintos e calcula SHA-256 dos bytes observados; limite de 2 MiB por relatorio, sem banco bruto, credencial ou dado pessoal. Nenhuma dependencia externa. A assinatura deve cobrir os hashes exatos; dados ausentes, alterados, duplicados, malformados, excedentes, revogacao, erro e expiracao mantem rejeicao. Mesmo o resultado positivo tem `PodeOperar=false`.

Nao e um coletor de evidencias, nao valida sua semantica nem estabelece custodia/independencia/raiz de confianca. Um caller que controla a assinatura e os relatorios pode produzir uma fixture consistente. Ainda e necessario validar e assinar artefatos oficiais, vincular ao release imutavel, revisar a conta e webhook, validar revogacao/parada viva, aceitar risco residual de rollback e obter aceite humano operacional expresso. Nao integrar este candidato em caminhos que permitam cobrancas antes disso.

## Evidencias operacionais reportadas (a verificar nos artefatos originais)

- SQL TLS estrito, encrypt=true; backup COPY_ONLY com checksum e VERIFYONLY criptografado 11,55 MB, restauracao real em container isolado sem rede/volumes compartilhados, DBCC CHECKDB aprovado, 62 migrations e 6 tabelas criticas; artefato original protegido na VPS.
- Sandbox: PIX, boleto e cartao, tres cobrancas ficticias R$10 cada, tres webhooks autenticos, tres baixas distintas R$30. Cartao via API com fixture oficial; falta checkout hospedado visual.
- API Production: saida exclusiva HTTPS GET identidade/status e NO-GO com zero motivos declarativos.
- Conta Production permanece PENDING (bank/docs/general); webhook existente interrompido, 110 tipos de evento. Nao reativar, nao emitir, nao substituir evidencia por flag. Nenhuma dessas anotacoes e uma assinatura, hash ou aceite real.

## Verificacao local executada em 28/12/2026

Guard: 15,77 GiB livres antes do build; nenhum build/teste .NET concorrente, apenas node servers MSBuild residentes. Inicio de regressao SQL com 15,01 GiB livres. Nenhum processo alheio interrompido.

- RED: substituicao temporaria e exclusiva do corpo candidato por chamada de assinatura sem comparar relatorios. Falha esperada em "Signed digests alone are not observed evidence" (exit nao zero). Arquivo candidato restaurado com SHA-256 identico.
- Build Release: 0 erros, 0 avisos, exit 0.
- GREEN: 26 verificacoes do candidato, exit 0.
- Admissao 35, controle 31, continuidade 12, dual checkpoint 11, runtime policy 7, preflight 29 verificacoes: todos exit 0.
- Regressao portatil: 11 suites, 292 verificacoes, 28 suites LocalDB nao executadas nesse modo, exit 0.
- Regressao completa Windows LocalDB descartavel: 39 suites, 884 verificacoes, exit 0.

As suites foram executadas pela entrada existente Usuario.FormTests em Release, sem VPS, credenciais reais ou operacao financeira. A regressao completa nao inclui o novo candidato, que foi executado em suite dedicada. Os resultados acima comprovam a fixture offline e preservacao das regressões; nao homologam runtime Production, credenciais, webhook, conta ou aprovacao operacional. Main permanece intocada. Revisao estatica independente do diff concluida: candidato exclusivamente offline, limites/rejeicoes e NO-GO preservados, sem abertura de caminho operacional. Esta revisao nao constitui homologacao independente das evidencias reais, nem autorizacao de ativacao. Integracao ainda pendente; nao publicar.
