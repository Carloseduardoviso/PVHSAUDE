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