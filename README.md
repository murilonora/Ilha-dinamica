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

O app não aparece na barra de tarefas: as opções ficam no ícone da bandeja (perto do relógio):

- **Notch fino quando fechado** (ligado por padrão; desligado, fica uma pílula maior com capa e equalizador)
- **Mostrar só o Spotify**
- **Esconder quando nada estiver tocando**
- **Relógio de mesa após 5 min parado** e **Mostrar relógio agora**
- **Cidade do clima…** (sem cidade escolhida, usa a localização do Windows ou, se ela estiver desligada, a cidade aproximada da internet)
- **Avisar quando um fone Bluetooth conectar**
- **Iniciar com o Windows**
- **Sair**

Requer Windows 10 (versão 2004) ou Windows 11.

## Lista de testes

Ainda não foi testado em um Windows de verdade. Vale conferir:

- [ ] Com o Spotify tocando, aparece a faixa fina no topo, centralizada.
- [ ] Passar o mouse abre o notch; tirar o mouse fecha.
- [ ] Anterior, tocar/pausar e próxima funcionam.
- [ ] Clicar na barra de progresso pula a música.
- [ ] Rodinha do mouse com ele aberto muda o volume.
- [ ] Trocar de música faz o notch abrir sozinho por uns segundos.
- [ ] Com zoom de tela em 125% ou 150% (Configurações › Sistema › Tela), ele continua centralizado e nítido.
- [ ] Com o navegador maximizado, a faixa fina não atrapalha clicar nas abas.
- [ ] Um vídeo em tela cheia esconde o notch.
- [ ] Com o Spotify fechado e um vídeo do YouTube tocando, ele mostra o vídeo.
- [ ] Conectar um fone Bluetooth mostra o cartão com o nome (e a bateria, se o Windows informar).
- [ ] "Mostrar relógio agora" no ícone da bandeja abre o relógio; mexer o mouse ou apertar uma tecla fecha.
- [ ] Em "Cidade do clima…", digitar a cidade e salvar faz o clima aparecer no relógio.
- [ ] Depois de 5 minutos parado o relógio aparece sozinho, mas não durante um vídeo em tela cheia.

O GitHub também roda um teste visual a cada atualização (aba **Actions › Teste visual**): ele abre o app num Windows, tira prints de cada estado e guarda em **prints**.

## Compilar

Precisa do [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o dist
```
