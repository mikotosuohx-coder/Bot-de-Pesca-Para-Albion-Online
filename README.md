# Bot de Pesca para Albion Online (C# / .NET 8 WinForms)

Bot de pesca para Albion Online portado de Python para C# (.NET 8 WinForms), focado em inicialização rápida, baixo consumo de recursos e alta precisão no minigame.

## Funcionalidades

* **Captura de áudio WASAPI loopback** (via NAudio) com conversão automática de IEEE Float 32-bit para escala `Int16`.
* **Visão computacional** (via OpenCvSharp) com template matching em memória para detecção da boia e elementos de interface.
* **Suporte a 2 spots** com *jitter* sutil e rotação automática após resets ou falhas.
* **Uso automático de iscas (`F4`)** a cada 10 capturas, com cache de coordenada do botão `usar.png`.
* **Timeout de 5 minutos sem captura** com verificação de desconexão, reset (`R`) ou relogin automático.
* **Cooldown escalonado de reconexão:** 40 min → 20 min → 10 min (desliga após 3 falhas consecutivas).
* **HUD fixável no topo (`[ F ]`)** com 50% de transparência e seleção de 13 resoluções de tela.

## Atalhos

| Tecla | Ação |
| :--- | :--- |
| `F1` | Gravar até 2 posições do spot de pesca (posição atual do mouse) |
| `F2` | Ligar o bot |
| `F3` | Desligar o bot imediatamente |
| `F4` | Ativar / Desativar uso automático de iscas |

## Requisitos

* Windows
* **.NET 8 Desktop Runtime** (`WindowsDesktop Runtime 8`) para rodar o executável compilado
* A pasta `imagens/` deve permanecer no mesmo diretório do `FishingBotV28.exe`

## Como compilar

```powershell
dotnet build -c Release
