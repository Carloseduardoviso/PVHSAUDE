# Implantacao do modulo financeiro - 04.03.12

## Condicoes obrigatorias
- Homologar API real, navegador, concorrencia e idempotencia antes de liberar producao.
- Confirmar backup restauravel do SQL Server e versao anterior dos binarios.
- Configurar ConnectionStrings__DefaultConnection na API e Api__BaseUrl no Web por ambiente.
- Revisar JWT, HTTPS, credenciais e arquivos appsettings publicados; nao distribuir segredos.
- Asaas permanece desabilitado.

## Preparacao local
Executar dotnet publish src/Api/PVHSAUDE.Api.csproj -c Release e dotnet publish src/Web/PVHSAUDE.Web.csproj -c Release em diretorios separados.
Gerar SQL com dotnet ef migrations script --idempotent --project src/Infra/Infra.Data --startup-project src/Api --context Context --output migrations.sql.
Revisar o SQL antes de aplicar. A API executa MigrateAsync na inicializacao: nao iniciar contra producao antes da aprovacao das migrations.

## Ordem de implantacao autorizada
1. Janela de manutencao, interromper escritas e confirmar backup.
2. Revisar historico de migrations e aplicar SQL aprovado no banco correto.
3. Publicar API, validar health e autenticacao.
4. Publicar Web, validar login, menus, consultas e operacoes autorizadas.
5. Verificar elegibilidade de titular/dependente e sigilo no portal credenciado.
6. Monitorar logs, erros e consistencia financeira.

## Rollback
Interromper escritas, preservar evidencias e avaliar dados gravados apos a implantacao.
Restaurar binarios anteriores somente se compativeis com o schema. Se necessario, restaurar backup mediante aprovacao e reconciliacao das movimentacoes posteriores. Nao executar Down destrutivo automaticamente.

## Evidencias de homologacao funcional
- API e Web em HTTPS local para o frontend, SQL Server LocalDB isolado.
- 63 verificacoes integradas aprovadas: financeiro, concorrencia, login Web, carteirinha e isolamento.
- Sessao do beneficiario usa endpoint proprio; sessao administrativa permanece restrita.
- Publicacao Release API e Web e SQL idempotente gerados.
- Modelo EF sem alteracoes pendentes; oito projetos sem vulnerabilidades conhecidas nas fontes NuGet consultadas.
- Pacote sem appsettings.Development.json ou artifacts; campos conhecidos de senha SMTP, chave JWT e conexao vazios.
- Limite de requisicoes preservado; avaliar capacidade de atendimento do credenciado antes de producao.

- Regressao: 426 verificacoes aprovadas; revogacao JWT e cookie validada na suite integrada atual.
- Suite legada de revogacao ainda depende do banco anterior; usar a suite integrada atual.

## Pendencias de liberacao
- Verificacao visual em navegador, incluindo camera e QR Code.
- Revisao de configuracoes e segredos do ambiente final.
- Aceite do responsavel, backup restauravel e janela de implantacao autorizada.
- Asaas permanece desabilitado.

### Responsividade dos logins - homologacao visual

- Microsoft Edge headless com Emulation.setDeviceMetricsOverride: 390x844, 768x1024 e 1366x768.
- Administracao, beneficiario e credenciado: nove verificacoes com formulario presente, scrollWidth igual a clientWidth e nenhum elemento extrapolando a largura do viewport.
- Capturas mobile das tres telas inspecionadas: formularios e botoes sem cortes. Capturas anteriores por window-size apresentavam corte nao reproduzido com emulacao real.
- Nenhuma alteracao CSS necessaria para os logins.
- Pendentes: inspecao das paginas autenticadas e teste fisico de camera/QR Code.

### Homologacao das paginas autenticadas e contratos

- Suite integrada: 71 verificacoes aprovadas (63 anteriores e oito adicionais).
- Dados, plano, pagamentos, dependentes, carteirinha e alteracao de senha renderizados via HTTP autenticado.
- Corrigida dependencia do cadastro integral na pagina de contratos: GET api/financeiro/beneficiarios/selecao exige GerenciarContratos e retorna somente Id e Nome.
- Teste confirmou selecao financeira HTTP 200 e cadastro integral HTTP 403 para usuario com apenas menu Financeiro.
- Contratos autenticados HTTP 200; tratamento de 403 e 401 separado de indisponibilidade.
- Ainda pendentes: inspecao visual autenticada e camera fisica.

### Elegibilidade financeira na area do beneficiario

- API me informa AptaAtendimento usando a mesma regra de elegibilidade do portal credenciado.
- Emissao de QR exige elegibilidade atual; QR anterior continua sujeito a validacao em tempo real.
- Carteirinha e dependentes deixam de apresentar situacao ativa quando a elegibilidade nao e confirmada, sem alterar status cadastral.
- Homologacao integrada concluida com exit code 0 em 99,59 segundos: saldo vencido 100, parcial 40, quitacao 0 e estorno 40; paginas autenticadas e revogacao de sessoes aprovadas.
- Inspecao visual e camera fisica ainda pendentes.

### 04.04.11 - Homologacao visual autenticada (03/12/2026)

- Microsoft Edge headless isolado, emulacao CDP do viewport e escala 100%, com extensoes e sincronizacao desabilitadas.
- Execucao de homologacao integrada com codigo de saida zero: processo 34080, 36 verificacoes visuais PASS e zero FAIL.
- Foram verificadas 12 paginas autenticadas, cada uma em 390x844, 768x1024 e 1366x768.
- Area administrativa: painel financeiro, contratos, mensalidades e historico.
- Area do beneficiario: visao geral, dados, plano, pagamentos, dependentes, carteirinha e alteracao de senha.
- Area do credenciado: portal de validacao de carteirinhas.
- Validacoes automatizadas: rota autenticada correta, titulo H1 presente, largura efetiva esperada e ausencia de transbordamento horizontal da pagina (scrollWidth <= clientWidth + 2).
- 36 capturas PNG em diretorio temporario da homologacao, sem incluir dados ou credenciais reais no repositorio; amostras inspecionadas em celular e tablet.
- A primeira execucao apresentou escala incorreta de 125% do navegador (24 falsos negativos). Nova execucao isolada e corrigida aprovou os 36 cenarios; nao foi necessaria alteracao de CSS.
- Observacao de usabilidade: a tabela financeira de mensalidades utiliza rolagem interna horizontal no celular para preservar colunas; aprimoramento de apresentacao pode ser planejado separadamente.
- A validacao da camera fisica para leitura de QR Code nao foi realizada pelo navegador headless.
- O hook visual opcional no teste integrado depende das variaveis PVHSAUDE_VISUAL_SCRIPT e PVHSAUDE_VISUAL_DIR, sem executar o navegador quando nao configuradas.
- Evidencias locais: %TEMP%\PVHSAUDE-visual-5c43d9b9b0764707811b8ab2f95e7689 (36 PNG). Nao copiar o diretorio de perfil do navegador nem credenciais.
- Producao nao alterada. Asaas permanece desabilitado.

### 04.04.12 - Checklist de liberacao controlada

- [x] Compilacao e testes funcionais integrados aprovados no ambiente de homologacao.
- [x] 36 verificacoes visuais autenticadas aprovadas em 3 resolucoes.
- [x] Validacao de direitos de acesso e revogacao de sessoes no ambiente de testes.
- [ ] Teste fisico de camera e leitura de QR Code em dispositivo real.
- [ ] Confirmar URL final de API e Web, HTTPS, certificados, CORS, JWT, e-mail e rate limiting conforme capacidade real.
- [ ] Confirmar backup SQL Server restauravel, plano de rollback e janela de manutencao.
- [ ] Revisar migrations idempotentes e permissao para aplicacao ao banco de producao.
- [ ] Obter aceite formal do responsavel para a liberacao de producao.
- [ ] Habilitar Asaas somente em etapa propria, com autorizacao e homologacao sandbox.

Nao efetuar deploy, alterar a conexao de producao ou ativar cobrancas reais nesta etapa.

### 04.04.12 - Evidencias do Release atualizado

- Codigo-fonte 8532cf5; publicacao API e Web Release e SQL idempotente concluida (processo 30404, exit code 0, 38,15 s).
- Diretorio local: %TEMP%\PVHSAUDE-release-98e7134fec3d46f9aad3c626681b0b42.
- SHA256 API: 96635C676F52E2D8D5C49017387D42E0A7E60E78CAE4236E9937666728A4E981.
- SHA256 Web: 9A4EA76429AE553E169B4281C4A0A8066CE0BD1834D9090DFDE947B7B68686B3.
- SHA256 SQL: 08C3338E388118835D4D0DCBD473F1950E31ADC8503DBFD3FBD9B50A1F9F125D.
- Auditoria 31224: exit code 0, 30,72 s; modelo EF sem mudancas pendentes, oito projetos sem vulnerabilidades conhecidas nas fontes NuGet consultadas.
- Pacotes sem appsettings.Development.json ou artifacts; campos conhecidos de conexao, JWT e senha SMTP vazios. Esta verificacao nao substitui auditoria completa de segredos.
- Preparacao local concluida; liberacao de producao continua condicionada ao checklist anterior, incluindo camera fisica, configuracao final, backup restauravel e aceite.
- Nenhuma migration aplicada em producao; Asaas desabilitado.

### 04.04.13 - Regressao operacional

- Release: compilacao dos testes com zero avisos e zero erros.
- Processo 5192: exit code 0 em 27,74 segundos.
- 432 linhas PASS: area beneficiario 133, carteirinha 93, permissoes financeiras 113, seguranca financeira 72, administracao financeira 16 e JWT audience 5.
- Inclui seis verificacoes adicionais de CPF formatado e sem pontuacao para titular e dependente.
- Aviso IOException da auditoria observado durante testes de falha de armazenamento e protecao de links; suite aprovada.
- Contagem de linhas PASS nao comprova ausencia de testes opcionais ignorados.
- Testes fisicos de camera, aceite operacional e configuracoes finais continuam pendentes. Producao preservada.

### Etapa 11 - Homologacao visual e melhoria mobile (04/12/2026)

- Ambiente: computador 080001325ADPLAN; SQL Server LocalDB isolado PVHSAUDE_Homologacao_0404_20261203; API 15041 e Web HTTPS 15042.
- Portal publico: 15/15 verificacoes CDP aprovadas em 390x844, 768x1024 e 1366x768. Correcao da largura da pagina inicial registrada no commit d44bbc8.
- Modulo financeiro administrativo: 9/9 verificacoes autenticadas aprovadas (Painel, Contratos e Mensalidades), nas mesmas resolucoes.
- Area do beneficiario: 21/21 verificacoes autenticadas aprovadas, 7 paginas por 3 resolucoes; no reteste final (processo 11504, exit code 0, 166,11 s) foram verificadas abertura e fechamento do menu mobile, menu visivel em telas maiores, acoes da carteirinha sem sobreposicao e 21 imagens PNG nao vazias.
- Portal do credenciado: 3/3 verificacoes autenticadas aprovadas nas mesmas resolucoes.
- Total: 48/48 verificacoes visuais das paginas selecionadas. Estas verificacoes cobrem titulo, rota, largura da tela e ausencia de overflow horizontal; nao equivalem a uma inspecao manual integral de cada pixel.
- Foram inspecionadas manualmente amostras de tela, inclusive Carteirinha do beneficiario em 390px: menu recolhido e botoes separados. Script e capturas mantidos temporariamente no computador da homologacao.
- Teste HTTP integrado voltou a aprovar login, antiforgery, cobrancas, estornos, idempotencia, permissao financeira, elegibilidade e revogacao de sessao.
- Limitacoes: areas administrativas alem do financeiro nao tiveram cobertura visual integral nesta rodada; camera fisica/QR Code, leitura em dispositivos reais, aceite formal e requisitos de infraestrutura permanecem pendentes.
- O aviso generico de situacao cadastral indisponivel na carteirinha quando a elegibilidade nao e confirmada requer revisao de clareza; nao alterar regras de bloqueio financeiro sem testes especificos.
- Nenhum deploy de producao, migration de producao ou cobranca real Asaas foi executado. Preservados os arquivos graphify-out gerados pelo projeto.