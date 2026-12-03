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

## Pendencias de liberacao
- Fluxo HTTP real administrativo e verificacao CSRF no navegador.
- Concorrencia de pagamentos, duplicidade e identificadores cruzados.
- Indicadores e elegibilidade com banco real de homologacao.
- Validacao visual e aceite do responsavel.
- Revisao de configuracoes e segredos do ambiente final.
