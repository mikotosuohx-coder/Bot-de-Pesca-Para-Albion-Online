# Bot de Pesca para Albion Online (C# / .NET 8 WinForms)

Bot de pesca para Albion Online portado de Python para C# (.NET 8 WinForms), focado em inicialização rápida, baixo consumo de recursos e alta precisão no minigame.

> **Aviso:** Este bot não tem garantia. Utilize por sua conta e risco e fique atento às regras do jogo e ao ambiente ao redor. Já houve perda de contas por erros de uso, então recomenda-se fortemente usar uma **conta secundária** e transferir os peixes para a principal.

## Avisos importantes antes de usar

- **Áudio do jogo e apps de alteração de áudio:** O bot depende da captura de áudio do sistema (WASAPI loopback) para detectar a fisgada. Se você utiliza algum aplicativo de alteração de áudio, desligue-o enquanto o bot estiver operando.
- **Contato / suporte:** Para mais detalhes ou ajuda, envie mensagem no Discord para **`mikoto_max`**.

## Funcionalidades

- **Captura de áudio WASAPI loopback** (via NAudio) com conversão automática de IEEE Float 32-bit para escala `Int16`.
- **Visão computacional** (via OpenCvSharp) com template matching em memória para detecção da boia e elementos de interface.
- **Suporte a 2 spots** com *jitter* (`15 px` de raio) e rotação automática após resets ou falhas.
- **Uso automático de iscas (`F4`)** a cada 10 capturas, com cache de coordenada do botão `usar.png` (desativa sozinho quando a isca acaba ou o botão não aparece).
- **Timeout de 5 minutos sem captura** com verificação de desconexão, reset (`R`) ou relogin automático.
- **Cooldown escalonado de reconexão:** 40 min → 20 min → 10 min (desliga após 3 falhas consecutivas). Em área segura, o personagem tende a retomar o fluxo após o relogin sem precisar remarcar o `F1`.
- **HUD fixável no topo (`[ F ]`)** com transparência e seleção de resoluções de tela.

## Como configurar e usar

1. Abra o **Albion Online** e posicione o personagem em área segura (ex.: zonas azuis Tier 5), longe de monstros ou PvP.
2. Configure o áudio do jogo:
   - **Volume principal:** `55`
   - **Música:** `0`
   - **Efeitos sonoros:** `100`
   - **Som do ambiente:** `0`
3. Abra o `FishingBotV28.exe` (com a pasta `imagens/` no mesmo diretório, como no `.zip` da Release) e selecione a resolução do jogo.
4. Pressione **`F1`** com o mouse sobre a água para gravar até **2 spots**.
5. Pressione **`F2`** para **ligar** o bot.
6. Pressione **`F3`** para **desligar** imediatamente e limpar o estado ativo.
7. Pressione **`F4`** para **ativar/desativar iscas** (deixe o inventário aberto com o botão **usar** visível).

## Atalhos

| Tecla | Ação |
| :--- | :--- |
| `F1` | Gravar até 2 posições do spot de pesca (posição atual do mouse) |
| `F2` | Ligar o bot |
| `F3` | Desligar o bot imediatamente |
| `F4` | Ativar / Desativar uso automático de iscas |

## Requisitos e compilação

- Windows
- **.NET 8 Desktop Runtime** (`WindowsDesktop Runtime 8`) para rodar o executável compilado (ou use o pacote da aba **Releases**)
- A pasta `imagens/` deve permanecer ao lado do `FishingBotV28.exe`

```powershell
dotnet build -c Release
