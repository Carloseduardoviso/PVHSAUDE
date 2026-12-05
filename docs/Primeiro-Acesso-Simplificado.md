# Simplificação do primeiro acesso do beneficiário — 04/12/2026

## Alteração concluída nesta rodada
- A tela de solicitação não usa mais a sequência obrigatória de confirmação de e-mail.
- O beneficiário ou dependente informa CPF, senha e confirmação na mesma tela, e recebe um aviso genérico de recebimento, sem identificação pública da existência do CPF.
- A solicitação retorna à própria página; o link do login para a antiga confirmação foi retirado.
- A tela informa que a administração precisa verificar a identidade e emitir o acesso, sem permitir ativação automática apenas com CPF.
- O cadastro continua pendente na API: não habilita login sem validação. A emissão administrativa produz senha temporária e substitui a senha da solicitação; a equipe deve entregá-la por canal seguro.
- Recuperação de senha existente permanece por código e e-mail, pois dispensar confirmação de cadastro não elimina a necessidade de verificação para recuperar o acesso.

## Próximas melhorias
- Criar um fluxo de ativação seguro que preserve a senha escolhida, mediante prova adicional de titularidade previamente aprovada. Não usar apenas CPF ou número público de carteirinha.
- Revisar a necessidade de manter formulário e endpoint legados de confirmação para usuários pendentes já existentes.
- Testar ponta a ponta o cadastro, emissão e login em ambiente homologado com identidades fictícias.

Compilação padrão e testes executados nesta rodada com sucesso; nenhuma alteração em dados ou ambiente de produção.