# Homologação de acesso e usabilidade — 04/12/2026

## Escopo
Portal público, solicitação de carteirinha, login, cadastro, confirmação de e-mail, recuperação de senha e login administrativo.

## Evidências
- Revisão de acesso: 8a92755, 3c87b22.
- Correção dos testes: d3c0aab.
- Ajustes de espaçamento e WhatsApp: 31b56e2.
- Edge headless: 21/21 verificações de rota e largura, em 390, 768 e 1366 px, na execução inicial e no reteste.
- Reteste: verificação adicional de ausência de WhatsApp fixo nas telas de acesso e solicitação.
- Inspeção manual de capturas do login e confirmação em 390 px: botão de criação de conta visível e sem sobreposição do WhatsApp.
- Testes HTTP integrados aprovados: autenticação, isolamento administrativo, financeiro, elegibilidade, bloqueio, revogação de JWT/cookie e reativação.
- Banco isolado LocalDB PVHSAUDE_Homologacao_0404_20261203; e-mail desabilitado.
- Evidências locais: pasta temporária PVHSAUDE-acesso-fe5d0590cf1242e5b4326c4f0923e468/reteste-final e logs PVHSAUDE-homologacao-863e59cf1f804e22afdd4e10ad8c4df7.

## Limites e pendências
As verificações automatizadas de layout não substituem aceitação humana nem testes em aparelhos físicos. A confirmação ainda solicita CPF e senha em etapas distintas. Envio real de e-mail, câmera física, Asaas e implantação em produção não foram validados nesta rodada.

Antes da implantação, revisar configuração de segredos de desenvolvimento versionados, rotacionar credenciais reais se aplicável, validar SMTP, HTTPS, backup restaurável, migrações e aceite do cliente. Não publicar credenciais ou habilitar cobranças reais sem autorização.

Consultar Implantacao-Financeiro.md e Integracao-Asaas.md para os demais requisitos.
