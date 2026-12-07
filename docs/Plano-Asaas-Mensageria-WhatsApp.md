# PVHSAUDE — Foco de entrega: Asaas e mensageria WhatsApp

Data: 07/12/2026. Este plano substitui a prioridade de pequenas melhorias de cadastro como proxima frente de implementacao. Nao autoriza envio de mensagens, cobrancas ou webhook de producao.

## Estado confirmado na revisao

- **Asaas:** ja existem cliente de consulta e escrita protegido, reserva SQL de cobranca, checkout Sandbox, inbox de webhook com deduplicacao, conciliacao, baixa/estorno e worker opt-in, cobertos por testes simulados. A segunda conta Sandbox recebeu uma cobranca PIX ficticia de R$ 5,00 e confirmacao de teste em 05/12; a entrega real de webhook do Asaas segue pendente. Neste computador `080001325ADPLAN` nao ha User Secrets Asaas. Nao configurar producao.
- **WhatsApp:** hoje ha configuracao administrativa de nome/mensagem/numero e redirecionamento publico via `wa.me`. Isso e **atendimento por link**, nao mensageria automatica: nenhum servico de envio, fila de notificacoes nem integracao comprovada com API oficial de mensagens. O teste `Usuario.FormTests --whatsapp` foi aprovado (exit 0), mas nao dispara mensagens reais.

## Ordem para concluir as frentes prioritarias

1. **Mensageria segura (sem envio):** definir interface de provedor WhatsApp, implementacao desabilitada e eventos de negocio elegiveis (cobranca criada, vencimento proximo, pagamento confirmado, estorno), com testes de nao envio. Nao incluir dados de saude, detalhes financeiros sensiveis ou credenciais no texto.
2. **Outbox persistente:** gravar intencao de mensagem com referencia unica ao evento e destinatario, status, consentimento/opt-in e historico; deduplicar reentregas do webhook e reexecucoes, limitar tentativas e agendamento. Criar migration e testar apenas em LocalDB isolado.
3. **Provedor e configuracao:** selecionar canal oficial de WhatsApp Business/API ou integrador homologado, definir conta, identidade empresarial, templates aprovados, credenciais secretas, custos e politica LGPD; nao usar automacao informal do WhatsApp Web.
4. **Acoplamento com Asaas:** enfileirar mensagem somente apos transicao financeira autenticada/conciliada e persistida, nunca pelo payload bruto do webhook ou simples abertura de checkout. Vincular a titular/contato autorizado e origem da cobranca; observar estorno e duplicidade.
5. **Homologacao Sandbox com dupla confirmacao:** ensaios com cliente/numero autorizados e payload ficticio, validação de delivery status, falhas e retentativas com limites. Ativacao do envio real requer aprovacao separada e protecoes de rate-limit, consentimento, templates e custo.
6. **Homologacao autenticada Asaas:** configurar a chave Sandbox de forma segura no computador autorizado, obter email de alerta e endpoint HTTPS supervisionado, validar o webhook real, auditar inativacao e somente depois liberar a integracao de ponta a ponta em ambiente isolado.

## Etapa 01.45 — Fechamento do ajuste iniciado antes da repriorizacao

- A redefinicao de senha via codigo de recuperacao tambem invalida verificacoes de confirmacao anteriores na mesma transacao. Testes de `--area-beneficiario` e build Release aprovados com zero erros e avisos; nenhuma nova forma de autocadastro foi ativada.
- A prioridade daqui em diante e **Asaas + envio de mensagens WhatsApp**. Segredos, numero/consentimento e provedor de envio devem ser confirmados antes de habilitar chamadas externas.

## Etapa 01.46 — Base de mensageria financeira WhatsApp (07/12/2026)

- Adicionados `IMensageriaWhatsApp`, `IntencaoMensagemWhatsApp` e `EventoNotificacaoFinanceira` para cobranca criada, vencimento proximo, pagamento confirmado e pagamento estornado. A intencao armazena referencia financeira, destinatario, sinalizacao de consentimento e template, mas nao autoriza nem realiza envio.
- `MensageriaWhatsAppDesabilitada` e o unico provedor registrado por padrao na DI da Application. Toda tentativa de envio falha de forma explicita; nao existe cliente HTTP WhatsApp, configuracao de tokens, worker ou job habilitado.
- Testes `--mensageria-whatsapp`: 6 verificacoes aprovadas (resolucao DI e cinco tentativas bloqueadas, inclusive sem consentimento). Build Release da solucao aprovado com 0 erros e 0 avisos. Nenhuma API externa chamada, banco alterado ou mensagem enviada.
- Proxima frente: outbox transacional persistente com idempotencia por evento/destinatario e validacao de consentimento antes da selecao de qualquer provedor oficial. Webhook bruto do Asaas nunca deve acionar mensagem diretamente; permitir notificacao somente apos conciliacao e transicao financeira confirmada.

## Etapa 01.47 — Outbox SQL para notificacoes financeiras WhatsApp (07/12/2026)

- Criadas entidade `MensagemWhatsAppOutbox`, configuracao EF e migration `20261207133534_MensageriaWhatsAppOutbox`. O registro inclui referencia financeira, evento, destinatario, template, consentimento, estado e metadados de tentativas; a chave SHA-256 deterministica considera referencia financeira, evento e destinatario, com indice SQL unico.
- Insercao sem consentimento e eventos desconhecidos sao rejeitados. A tabela possui checks de consentimento, estado permitido e maximo de cinco tentativas. Nao existe dispatcher, worker ou provedor ativo de mensagens; eventos de webhook nao inserem itens automaticamente.
- A primeira tentativa de gerar migration com `--no-build` criou diff vazio e snapshot incorreto. Os artefatos gerados foram descartados e o snapshot restaurado a partir de HEAD; a migration foi regenerada corretamente com build, incluindo `CreateTable` e indices. Nao foi aplicada ao banco principal.
- Testes `--mensageria-whatsapp-outbox`: 8 verificacoes aprovadas, incluindo migrations em LocalDB temporario, gravacao de item pendente e rejeicao de duplicata real por indice unico SQL. Banco temporario excluido ao final. Build Release: 0 erros, 0 avisos.
- Pendencias para operacao: incluir selecao autenticada do destinatario com opt-in verificavel, enfileiramento transacional apos estado financeiro conciliado, processamento seguro/retries e integracao com API oficial WhatsApp Business aprovada. Nenhuma mensagem ou cobranca real foi disparada.
