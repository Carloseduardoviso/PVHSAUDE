# PVH Saude - Login administrativo com API local (10/12/2026)

## Sintoma
A tela `/Conta/Login` apresentava "Nao foi possivel entrar. Verifique a conexao com a API e tente novamente." Esse aviso e emitido pelo `ContaController` quando a requisicao ao `UsuarioApiClient` falha com `HttpRequestException`.

## Diagnostico confirmado no computador DESKTOP-MI73RHO
- O Web utiliza `Api:BaseUrl=http://localhost:5004/` e chama `POST /Auth/login`.
- O servidor API nao estava escutando em `5004` (conexao recusada).
- Em User Secrets locais, `Asaas:Enabled=true` e `Asaas:Environment=Sandbox`, mas identidades obrigatorias de banco e conta Asaas nao estavam configuradas. `AsaasEnvironmentPolicy` e `AsaasDatabaseGuard` impedem corretamente o startup financeiro nessas condicoes.
- Nao preencher GUIDs ficticios, nao aplicar migrations e nao desabilitar a protecao da integracao Asaas para contornar o problema.

## Correcao de desenvolvimento seguro
- `AsaasMigrationGate` suporta a flag opt-in `Database:AutoMigrateOnStartup=false` quando Asaas esta desabilitado; o comportamento padrao anterior foi mantido.
- Adicionado o perfil `PVH Login local (Asaas inativo)` em `src/Api/Properties/launchSettings.json`, com `Asaas__Enabled=false`, `Database__AutoMigrateOnStartup=false` e `Email__Enabled=false`. Esse perfil nao altera User Secrets e nao habilita transacoes financeiras.
- No Visual Studio, selecione **PVH Login local (Asaas inativo)** na API e inicie o projeto Web na configuracao Development. A API utiliza `http://localhost:5004/`; o Web pode ser acessado em `https://localhost:7165/Conta/Login`.
- Nao usar este perfil para homologacao financeira ou Production. Para Asaas real, concluir as aprovacoes, o banco Sandbox exclusivo e as verificacoes de identidade.

## Validacao local
- API iniciada em `127.0.0.1:5004` com variaveis temporarias equivalentes ao perfil e lembretes por e-mail desabilitados.
- `GET /health` na API: HTTP 200.
- `POST /Auth/login` com JSON vazio: HTTP 400 (rota responde sem credenciais reais).
- Banco do projeto: `SELECT 1` somente leitura aprovado.
- Web iniciado em HTTPS 7165 e HTTP 5232; `GET https://localhost:7165/Conta/Login`: HTTP 200.
- Testes `--asaas-ambientes` passaram; adicionados casos de migracao desabilitada via flag e preservacao do padrao.
- **Nao foi testado login autenticado**: credenciais reais nao foram enviadas ao terminal ou copiadas.
- Inicializacoes desta analise sao sessoes locais temporarias; apos reinicio, use os perfis do Visual Studio.

## Proximas etapas
- Confirmar autenticacao com conta autorizada na interface, sem compartilhar senha ou token.
- Homologar Asaas apenas no banco isolado aprovado. Nao alterar flags financeiras nem ativar Production nesta correcao.
