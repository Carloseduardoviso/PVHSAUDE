# Vídeos no logo e nos banners

## Intenção

Permitir que o operador envie vídeos para o logo do portal e para banners, mantendo suporte às imagens atuais. O portal deverá renderizar mídias mistas dentro dos carrosséis existentes.

## Regras aprovadas

- Formatos aceitos: imagens JPG, PNG e WEBP; vídeos MP4 e WEBM.
- Limite recomendado: 25 MB para banners e 15 MB para o logo.
- Vídeos devem usar `autoplay`, `muted`, `loop` e `playsinline`; controles ficam disponíveis quando apropriado.
- A mídia será identificada pelo content type validado a partir dos bytes/extensão, nunca apenas pelo nome enviado.
- Vários banners na mesma posição permanecem em um único carrossel, podendo misturar imagens e vídeos.
- A pré-visualização administrativa deve funcionar para imagem e vídeo.
- O endpoint de mídia deve devolver o content type correto e `nosniff`.

## Abordagens

1. **Mídia mista real (selecionada):** armazenar e renderizar imagens e vídeos com elementos HTML distintos. Mantém a qualidade original e atende ao pedido.
2. **Gerar somente capa:** converter vídeo para imagem. Descartada porque não exibe o vídeo no portal.

## Escopo técnico

- Ampliar validação e metadados de banners para `video/mp4` e `video/webm`.
- Ampliar o storage do logo e sua validação.
- Atualizar ViewModels, formulários, previews e partials do portal.
- Garantir que cada posição continue agrupando todos os banners em carrossel.
- Adicionar testes de formato, limite, content type, mídia mista e fallback seguro.

## Fora de escopo

- Transcodificação, geração automática de thumbnails ou edição de vídeo.
- Upload de áudio isolado.
- Reprodução com áudio automático.
