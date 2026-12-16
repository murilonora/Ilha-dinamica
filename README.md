# SpotIsland

Um notch estilo MacBook para o Windows que mostra o que está tocando no Spotify.

- **Fechado:** faixa preta fina no topo da tela, com a capa do álbum e um equalizador animado.
- **Mouse em cima:** abre com animação de mola e mostra capa, música, artista, barra de progresso (clique para pular) e os controles.
- **Troca de música:** abre sozinho por ~3 s mostrando a nova faixa.
- A cor de destaque vem da capa do álbum.
- Some sozinho quando um jogo ou vídeo está em tela cheia.
- Clique na capa para abrir o Spotify.

Funciona com o app de desktop do Spotify e lê a música pelos controles de mídia do próprio Windows, então não precisa de login nem de chave de API.

![Proposta visual](docs/notch-mockup.png)

## Baixar e usar

1. Abra **[download/SpotIsland.exe](download/SpotIsland.exe)** e clique no botão de download (ícone ⤓ à direita, ou "View raw").
2. Dê dois cliques. Se aparecer "O Windows protegeu o computador", clique em **Mais informações → Executar assim mesmo** (o exe não é assinado).
3. Abra o Spotify e toque uma música.

O app não aparece na barra de tarefas: as opções ficam no ícone da bandeja (perto do relógio):

- **Esconder quando nada estiver tocando**
- **Iniciar com o Windows**
- **Sair**

Requer Windows 10 (versão 2004) ou Windows 11.

## Compilar

Precisa do [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o dist
```
