# PVHSAUDE — Fechamento para entrega de homologação (05/12/2026)

## Versão entregue

- Branch: `entrega/homologacao-beneficiarios-20261205`
- Commit validado: `fb0fd37` (local e remoto coincidem)
- Compilação Release: 0 erros e 0 avisos, PID 32812
- Testes da área do beneficiário: aprovados, PID 32812, exit 0
- Auditoria visual não autenticada anterior: 25 combinações aprovadas; telas internas autenticadas pendentes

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
