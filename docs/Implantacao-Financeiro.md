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
