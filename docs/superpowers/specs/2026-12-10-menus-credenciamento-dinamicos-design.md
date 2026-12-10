# Menus dinâmicos de credenciamento

## Intenção

Substituir a lista fixa de `TipoCredenciado` por uma estrutura administrável de menus e submenus. O operador poderá criar um menu independente, como `Odontologia`, ou um menu pai, como `Esporte`, com submenus como `Futebol`, `Natação` e `Vôlei`. Ao cadastrar ou editar um credenciamento, todos os itens ativos poderão ser selecionados.

## Objetivos

- Criar uma tela administrativa para listar, criar, editar, ordenar e ativar/desativar menus.
- Representar menus e submenus na mesma estrutura hierárquica.
- Vincular cada credenciamento a exatamente um menu ou submenu ativo.
- Exibir no portal público a hierarquia e os credenciamentos associados.
- Preservar os dados existentes durante a migração do enum atual.

## Fora de escopo

- Permitir mais de um menu/submenu por credenciamento nesta primeira versão.
- Criar níveis ilimitados de navegação; a interface inicial trabalhará com menu e submenu.
- Apagar fisicamente menus já utilizados por credenciamentos.
- Alterar permissões de usuários administrativos.

## Regras

- Um registro sem `MenuPaiId` é um menu principal.
- Um registro com `MenuPaiId` é um submenu.
- Um menu pode existir sem submenus.
- Menu pai e submenu inativos não podem ser escolhidos em novos credenciamentos.
- Um item utilizado por credenciamentos não poderá ser excluído fisicamente; deverá ser desativado.
- A ordenação será persistida para controlar a apresentação administrativa e pública.
- O nome será obrigatório e não poderá duplicar outro item no mesmo nível.

## Abordagens consideradas

1. **Estrutura hierárquica única (selecionada):** tabela `MenuCredenciamento` autorreferenciada por `MenuPaiId`. Reduz duplicação, mantém menus e submenus no mesmo fluxo e permite evolução futura.
2. **Tabelas separadas:** uma tabela de menus e outra de submenus. É explícita, mas duplica regras e torna futuras extensões mais difíceis.
3. **Continuar usando enum:** descartada porque exige alteração de código e publicação para cada novo menu.

## Desenho técnico

- Criar entidade persistente para o menu, com identificador, nome, identificador opcional do pai, ativo, ordem e datas de auditoria.
- Alterar `Credenciado` para referenciar o menu selecionado por chave estrangeira, mantendo a leitura/migração dos valores antigos durante a transição.
- Criar migration para a nova tabela, coluna de vínculo e carga inicial baseada nos valores atuais de `TipoCredenciado`.
- Expor endpoints administrativos protegidos para CRUD, ativação e ordenação.
- Criar tela na área `Administração` para gerenciamento da árvore.
- Alterar `Create` e `Edit` de credenciamento para carregar a lista hierárquica ativa.
- Alterar o cliente/consulta pública para agrupar os credenciamentos por menu e submenu.
- Cobrir regras de domínio, persistência, autorização, migração e apresentação com testes.

## Critérios de aceite

- O operador cria `Esporte` sem precisar criar submenu.
- O operador adiciona `Futebol`, `Natação` e `Vôlei` como filhos de `Esporte`.
- O operador cria `Odontologia` sem filhos.
- Os quatro itens aparecem no cadastro e na edição de credenciamento.
- Um credenciamento associado a `Futebol` aparece dentro de `Esporte > Futebol` no portal.
- Itens desativados não aparecem para novas associações nem no portal público.
- Dados existentes continuam associados após a migration.
- Não é possível apagar ou desativar de forma inconsistente um item que ainda tenha dependentes sem tratamento explícito.
