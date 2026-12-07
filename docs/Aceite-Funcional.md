# Roteiro de aceite funcional — PVHSAÚDE

Data da preparação: 04/12/2026. Ambiente de homologação isolado, sem Docker e sem cobranças externas.

## Roteiro para demonstração ao cliente

| ID | Ação | Resultado esperado |
| --- | --- | --- |
| AC01 | Abrir portal público no computador e celular | Navegação legível, categorias e contatos disponíveis |
| AC02 | Abrir solicitação de carteirinha | Formulário orienta o preenchimento e não exige cobrança real durante homologação |
| AC03 | Cadastrar acesso de beneficiário elegível e confirmar código | Conta confirmada; login autorizado |
| AC04 | Solicitar recuperação de senha e confirmar código | Nova senha funciona; código não pode ser reutilizado |
| AC05 | Entrar como beneficiário | Dados próprios, plano, pagamentos, dependentes e carteirinha disponíveis |
| AC06 | Entrar como administrador e gestor | Apenas menus e operações autorizados; acesso direto indevido negado |
| AC07 | Cadastrar estabelecimento de Estética & Beleza | Categoria preservada; estabelecimento ativo aparece no catálogo correto |
| AC08 | Entrar como credenciado e consultar carteirinha válida | Resultado APTO sem exposição desnecessária de dados |
| AC09 | Consultar beneficiário inadimplente | Resultado INAPTO conforme regras financeiras |
| AC10 | Regularizar mensalidade de teste e consultar novamente | Elegibilidade restabelecida conforme regras vigentes |
| AC11 | Estornar pagamento de teste | Saldo e elegibilidade recalculados; histórico preservado |
| AC12 | Bloquear e reativar conta | Sessões revogadas; novo login necessário após reativação |
| AC13 | Testar leitura de QR em aparelho físico | Leitura válida e rejeição de código inválido ou expirado |

## Evidências técnicas
- Homologacao-Convencional.md: testes HTTP integrados aprovados no reteste, commit 8505b71.
- Homologacao-Acesso-Beneficiario.md: 21 verificações de rota e largura aprovadas.
- Nova execução dos testes padrão em 04/12/2026: processo 55188, código 0, 42,78 segundos; build sem erros ou avisos.
- Categoria EsteticaBeleza = 14, ação Home/EsteticaBeleza e menu público presentes. Existem testes de mapeamento, privacidade, catálogo e persistência; a execução específica de integração com banco para esta categoria não foi repetida nesta rodada.

## Registro do aceite
Para cada ID, registrar data, responsável, resultado (aprovado/reprovado/não executado), evidência e observações. Nenhum item recebe aceite comercial automático. Responsável do cliente e data de aprovação: a preencher.

## Pendências e condições de liberação
- Demonstrar os fluxos completos de cadastro, confirmação e recuperação com SMTP de homologação autorizado.
- Validar câmera física, cadastro de estabelecimento e experiência do cliente.
- Confirmar servidor, URLs, HTTPS, segredos externos, backup restaurável e plano de rollback.
- Investigar eventual recorrência da interrupção Web registrada na homologação convencional.
- Obter aprovação formal do cliente e autorização separada para produção.
- Asaas permanece fora da ativação real nesta entrega.

A preparação do roteiro não equivale a aceite do cliente nem autorização de implantação.
## Reteste de persistencia — 05/12/2026
- DESKTOP-MI73RHO, Usuario.FormTests --database, PID 19992: codigo 0, 11,29 segundos.
- Cadastro Estetica & Beleza pela API e recarga SQL Server aprovados; vinculos, galeria, permissoes administrativas e protecao de cadastros aprovados.
- Banco temporario isolado criado pela suite. Evidencia tecnica nao equivale a aceite comercial ou demonstracao em dispositivo fisico.

## Reteste WhatsApp - 05/12/2026
- PID 43580, --whatsapp: codigo 0, 15,16 segundos. Testes alinhados aos perfis existentes e antiforgery; redirecionamento e validacao aprovados. Sem alteracao de autorizacao em producao.

## Responsividade do portal publico - 05/12/2026
- PID 44188: emulacao Edge CDP, codigo 0, 35,05 segundos. Larguras 360, 390, 768, 1366 e 1920: scrollWidth igual a clientWidth em todas. Sem excesso horizontal. Capturas iniciais por tamanho de janela nao equivalem a emulacao. Sobreposicao do WhatsApp e areas autenticadas ainda pendentes.

- Rodape WhatsApp: PID 25508 regressao aprovada (16,51s); PID 42824 Edge CDP aprovado (34,80s), sem intersecao dos dois links legais com botao e sem excesso horizontal nas cinco resolucoes.

- 05/12/2026: auditoria Edge CDP de login e redirecionamento administrativo anônimo, script `scripts/Auditar-Responsividade-Administracao.cjs` invocado por `scripts/Executar-Auditoria-Administracao.ps1`. Processo 32960, saída 0 (51,78 s), build 0 erros/avisos, health API/Web OK. 25 verificações (cinco resoluções × login e quatro rotas protegidas); nenhum overflow horizontal, rotas protegidas redirecionam para Conta/Login. A responsividade de páginas **autenticadas** ainda não foi examinada por esta auditoria.


### Reteste de fechamento — 05/12/2026
- Web/API/SQL homologacao: PID 42728, exit 0, 166,98 s.
- Banco isolado e suite area-beneficiario: PID 43268, exit 0, 30,62 s.
- Cadastro automatico titular/dependente, login e historico UTC persistidos em SQL Server.
- Migration HistoricoAcessoBeneficiario aplicada somente em homologacao.
- Pendencias de entrega: verificacao de identidade no cadastro inicial, recuperacao autonoma sem email e revisao visual autenticada. Cadastro somente por CPF nao deve ser liberado em producao sem mitigacao de tomada de conta.

### Auditoria visual sem autenticacao — 05/12/2026
- PID 4984: 25 verificacoes (5 resolucoes x 5 rotas) concluídas, exit 0, sem overflow horizontal.
- Rotas administrativas sem login redirecionaram para /Conta/Login conforme esperado.
- Nao equivale a verificacao visual das telas administrativas autenticadas.
- Bloqueador de producao: cadastro publico por CPF+senha cria conta ativa sem prova de posse; pode expor dados de terceiros. Recuperacao autonoma sem e-mail permanece pendente.

### Bloqueio de cadastro por CPF sem verificacao — 05/12/2026
- Build Release: PID 15196, exit 0, 0 erros e 0 avisos.
- HTTP real em Production simulado com LocalDB de homologacao: PID 22732, exit 0; POST /api/acesso-beneficiario/cadastro retornou 403 conforme esperado.
- O bloqueio depende do ambiente ASPNETCORE_ENVIRONMENT/DOTNET_ENVIRONMENT. Desenvolvimento continua disponivel apenas para testes.
- Cadastro autonomo seguro e recuperacao autonoma sem e-mail ainda nao concluidos. Nao liberar producao como fluxo de cadastro final.

### Orientacao de credencial no portal — 05/12/2026
- Cliente web trata HTTP 403 do cadastro e informa a exigencia de credencial individual emitida apos verificacao administrativa de identidade.
- Tela de cadastro oferece link direto para definir senha pessoal com credencial temporaria, sem confirmacao de e-mail.
- Testes da area do beneficiario + regressao geral em Release: PID 21980, exit 0, 29,21 segundos.
- Recuperacao sem email continua assistida pela administracao; o autosservico independente de canal confiavel de identidade permanece pendente.
