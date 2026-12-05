# Implantação convencional — PVHSAÚDE

Docker não é requisito para a hospedagem convencional. Publicar API e Web separadamente em Release com dotnet publish. O servidor de destino deve possuir ASP.NET Core Runtime 10 atualizado; se IIS for escolhido, instalar também o Hosting Bundle e configurar aplicações e pools separados. O servidor definitivo e o modelo de hospedagem ainda precisam ser confirmados.

## Antes da implantação
- Confirmar URLs, HTTPS, identidade dos processos, permissões e configuração Api__BaseUrl.
- Configurar conexão SQL, JWT e SMTP externamente, sem credenciais no repositório. Manter SMTP desabilitado até validação.
- Preservar uploads, chaves de proteção de dados e logs fora das pastas substituídas na publicação.
- Obter backup restaurável do banco e dos arquivos persistentes; testar restauração e migrações em cópia isolada.
- Revisar migrações antes de iniciar a API, pois ela executa migrações na inicialização.
- Guardar publicação anterior e configurações protegidas; agendar janela e obter autorização.

## Validação
Publicar API e Web em diretórios separados, iniciar com configuração do ambiente aprovado e verificar /health em ambos. O endpoint atual verifica disponibilidade HTTP, não a conectividade SQL. Testar autenticação, permissões, consulta de carteirinha, financeiro e acesso credenciado com dados de homologação. Não habilitar Asaas.

## Rollback
Interromper a nova versão, preservar logs e restaurar os binários anteriores. Se houver alteração incompatível de esquema, não iniciar binários antigos antes de validar compatibilidade. Restaurar banco e arquivos somente com autorização, considerando perda de alterações posteriores ao backup. Revalidar serviços e acessos.

## Evidências locais
Publicação Release aprovada anteriormente; runtime ASP.NET Core 10.0.14 disponível no computador de desenvolvimento. IIS não foi identificado pelos serviços W3SVC/WAS neste computador. Não houve instalação de IIS nem implantação em produção. A migração das credenciais continua pendente.
