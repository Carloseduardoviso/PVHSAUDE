# Revisão final de segurança — 13.01

## Resultado
A configuração base da API não contém valores para ConnectionStrings.DefaultConnection, Jwt.SecretKey ou Email.EmailSenha. A configuração de desenvolvimento versionada contém valores nos três campos. Não foi verificado se são credenciais reais; nenhum valor é reproduzido neste documento.

O contexto Docker exclui configurações de desenvolvimento e locais, arquivos de ambiente privados, chaves e certificados PFX, além de artefatos Graphify. Isso reduz exposição no estágio de build e na imagem migrator, que herda o código-fonte. Não remove dados do histórico Git ou de imagens antigas.

## Remediação antes da produção
- Confirmar com o responsável quais credenciais são reais e rotacioná-las se necessário.
- Migrar configuração local para .NET User Secrets ou variáveis de ambiente protegidas; não copiar valores para comandos registrados, documentação ou logs.
- Remover valores sensíveis dos arquivos versionados após validar a configuração substituta. Avaliar histórico Git e imagens/cache anteriores; não reescrever histórico sem autorização.
- Fornecer ConnectionStrings__DefaultConnection, Jwt__SecretKey e Email__EmailSenha por configuração segura de execução. Manter envio de e-mail desabilitado até validação SMTP.
- Validar build Docker e migração em ambiente isolado antes de implantação.

A configuração local existente foi preservada para não interromper o desenvolvimento. A rotação, remoção de segredos existentes e validação Docker são pendências explícitas; não houve implantação.
