<img src="docs/icone.png" width="96" alt="Ícone do SpotIsland">

# SpotIsland

Um notch estilo MacBook para o Windows que mostra a música que está tocando.

- **Fechado:** uma faixa preta fina no topo da tela, com uma linha na cor da capa que mostra o progresso da música. Fina para não cobrir as abas do navegador.
- **Mouse em cima:** abre com animação de mola e mostra capa, música, artista, barra de progresso (clique para pular) e os controles.
- **Rodinha do mouse** com ele aberto: muda o volume do Windows.
- **Troca de música:** abre sozinho por ~3 s mostrando a nova faixa.
- A cor de destaque vem da capa do álbum.
- Some sozinho quando um jogo ou vídeo está em tela cheia.
- Clique na capa para abrir o Spotify.
- **Fone Bluetooth:** quando um fone ou caixa de som conecta, o notch mostra o nome e a bateria.
- **Relógio de mesa:** depois de 5 minutos sem mexer no PC, a tela vira um relógio grande na cor da capa, com a música e o clima. O fundo anima conforme o tempo lá fora: sol, estrelas, nuvens, neblina, garoa, chuva, temporal com raios e neve. Mexer o mouse ou apertar uma tecla fecha.

Funciona com o Spotify e com outros players que aparecem nos controles de mídia do Windows (YouTube no navegador, por exemplo). O Spotify tem prioridade. Não precisa de login nem de chave de API.

![Proposta visual](docs/notch-mockup.png)

## Baixar e usar

1. Abra a página **[Releases](../../releases/latest)** e baixe o `SpotIsland.exe`. Ele é compilado automaticamente pelo GitHub a cada atualização.
2. Dê dois cliques. Se aparecer "O Windows protegeu o computador", clique em **Mais informações → Executar assim mesmo** (o exe não é assinado).
3. Abra o Spotify e toque uma música.

### Se o navegador bloquear o download

O `SpotIsland.exe` não tem assinatura digital (um certificado pago), então o Edge e o Chrome desconfiam dele. Se o arquivo ficar como `.crdownload` ou aparecer "não costuma ser baixado":

- **Edge:** aperte **Ctrl + J**, passe o mouse no arquivo, clique em **…** › **Manter** › **Mostrar mais** › **Manter mesmo assim**.
- **Chrome:** aperte **Ctrl + J** e clique em **Manter** (ou **⋮** › **Baixar arquivo não verificado**).
- Espere chegar a 100% (o arquivo tem uns 74 MB e termina em `.exe`).
- Se o Windows mostrar "O Windows protegeu o computador": **Mais informações** › **Executar assim mesmo**.

Na primeira vez, aparece uma tela de boas-vindas explicando o básico.

O app não aparece na barra de tarefas. As opções ficam no ícone da bandeja (perto do relógio do Windows):

- **Clique no ícone:** abre o **painel rápido**, com a música tocando e blocos de liga/desliga (notch fino, só Spotify, relógio de mesa, clima animado, aviso de fone, esconder parado) e "Mostrar o relógio agora".
- **Mais opções** (no painel) ou **botão direito → Configurações…:** abre a **janela completa**, com tudo explicado, mais:
  - depois de quantos minutos parado o relógio aparece (1 a 30);
  - cidade do clima (automática pela localização do PC, ou escolhida);
  - iniciar com o Windows;
  - versão instalada.
- **Sair:** no painel ou no botão direito.

Requer Windows 10 (versão 2004) ou Windows 11.

## Lista de testes

Testado num PC de mesa com Windows (build-15). O que foi conferido:

- [x] Boas-vindas aparece na primeira vez.
- [x] Com o Spotify tocando, aparece a faixa fina no topo; passar o mouse abre o notch.
- [x] Anterior, tocar/pausar e próxima funcionam.
- [x] Rodinha do mouse com ele aberto muda o volume.
- [x] Clicar no ícone da bandeja abre o painel; clicar fora fecha.
- [x] "Mais opções" abre as configurações e os interruptores funcionam.
- [x] Cidade do clima (automática e escolhida).
- [x] "Mostrar o relógio agora" abre o relógio com o clima animado; mexer o mouse fecha.
- [x] Depois de 5 minutos parado o relógio aparece sozinho.
- [x] Conectar um fone Bluetooth mostra o cartão.
- [x] Iniciar com o Windows.

Ainda não conferido:

- [ ] Clicar na barra de progresso pula a música.
- [ ] Trocar de música faz o notch abrir sozinho por uns segundos.
- [ ] Com zoom de tela em 125% ou 150% (Configurações › Sistema › Tela), ele continua centralizado e nítido.
- [ ] Com o navegador maximizado, a faixa fina não atrapalha clicar nas abas.
- [ ] Um vídeo em tela cheia esconde o notch (e o relógio não aparece durante o vídeo).
- [ ] Com o Spotify fechado e um vídeo do YouTube tocando, ele mostra o vídeo.

O GitHub também roda um teste visual a cada atualização (aba **Actions › Teste visual**): ele abre o app num Windows, tira prints de cada estado e guarda em **prints**.

## Compilar

Precisa do [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o dist
```
