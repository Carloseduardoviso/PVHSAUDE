# PVHSAUDE — Fechamento para entrega de homologação (05/12/2026)

## Versão entregue

- Branch: `entrega/homologacao-beneficiarios-20261205`
- Commit de implementação previamente validado: `fb0fd37`; a branch foi atualizada posteriormente com evidências de homologação. Conferir o HEAD no GitHub para o commit mais recente.
- Compilação Release: 0 erros e 0 avisos, PID 32812
- Testes da área do beneficiário: aprovados, PID 32812, exit 0
- Auditoria visual CDP anônima repetida nesta etapa: 25 combinações (5 rotas x 5 larguras: 360, 390, 768, 1366, 1920 px) aprovadas; compilação 0 avisos/erros, API e Web /health aprovados; script `scripts/Executar-Auditoria-Administracao.ps1` PID 31684, exit 0. As rotas internas redirecionaram para `/Conta/Login`, sem overflow. **Este teste não valida a interface autenticada**; telas internas autenticadas permanecem pendentes.

## Funcionalidades verificadas

- Portal do beneficiário com CPF/senha, acesso de titulares e dependentes
- Emissão e troca de credencial temporária pela administração
- Bloqueio, reativação, revogação de credenciais e histórico de acessos
- Rotas públicas do cadastro por CPF isoladas: proibidas em ambientes diferentes de Development

## Bloqueadores para produção

1. Cadastro automático em produção sem comprovação de identidade: **não liberado**. A API retorna HTTP 403 fora de Development, e a interface orienta a obtenção de credencial individual.
2. Recuperação autônoma de senha sem e-mail: **não implementada**; alternativa assistida pela administração disponível.
3. Testes visuais autenticados e aceite do cliente: **pendentes**.
4. Migration `20261205134605_HistoricoAcessoBeneficiario`: **confirmada como aplicada** no banco isolado `PVHSAUDE_Homologacao_0404_20261203` por `dotnet ef migrations list` com connection string explícita (PID 28824, exit 0). Apareceu como **Pending** somente na conexão padrão anteriormente consultada. Não aplicar em outros bancos sem conferir connection string, backup e autorização do destino.

## Procedimento de entrega

- Demonstrar a branch de homologação, sem mesclar na `main` e sem publicar em produção.
- Conferir com o cliente os fluxos de titular, dependente, credenciado e área administrativa.
- Obter aprovação expressa do mecanismo de identificação e do canal confiável de recuperação de senha.
- Antes da implantação: confirmar banco-alvo, backup, migrações pendentes, configurações de ambiente, segredos e logs.

## Observação técnica

O arquivo `graphify-out/cache/last_query_stamp` permanece modificado localmente como cache de ferramenta; não faz parte da entrega.

## Validação integrada final na main — 05/12/2026

- Branch ativa: `main`; execução de `scripts/Testar-AmbienteFinanceiro.ps1` no DESKTOP-MI73RHO, PID 29140, **exit 0**, 157,09 segundos.
- Ambiente isolado: `PVHSAUDE_Homologacao_0404_20261203`; nenhum banco de produção foi migrado ou publicado.
- Aprovados: autenticação administrativa e antiforgery, painel financeiro, mensalidades, CSV, contratos, cancelamentos, estornos, indicadores, pagamentos concorrentes, inadimplência, estados APTO/INAPTO, login credenciado e isolamento administrativo.
- Aprovados: ativação do beneficiário com credencial temporária sem e-mail, bloqueio de reutilização, login e páginas autenticadas Dados, Plano, Pagamentos, Dependentes, Carteirinha e AlterarSenha.
- Aprovados: bloqueio e reativação de contas, revogação de JWT e cookie, proibição de bloqueio por beneficiário.
- Logs locais da execução: `C:\Users\CARLOS~1\AppData\Local\Temp\PVHSAUDE-homologacao-6512d6f172bc45efa890fa361afd073e`.
- **Conclusão: homologação técnica integrada aprovada.** Não equivale a inspeção visual completa ou aceite do cliente.
- **Produção ainda condicionada** à validação do destino do banco/backup e à definição formal do fluxo de cadastro/recuperação. Cadastro somente com CPF continua desativado fora de Development; recuperação autônoma sem e-mail não existe, com alternativa assistida pela administração.
