# Lotus Sound

**Lotus Sound** é um aplicativo para Windows que entende o que está ligado no áudio do seu PC, faz o som sair onde você quer, equaliza e explica problemas. Feito para quem joga no PC e não é especialista em áudio.

> Versão **0.9 Beta**. Nada no Windows muda sem você confirmar, e tudo o que o Lotus Sound mexe pode ser desfeito.

[English below](#english)

## O que ele faz

| Parte | O que você ganha | Estado |
|---|---|---|
| **Início** | Resumo do seu som, missão "prepare seu som" e o seletor **Caixa \| Fone** de um clique | OK |
| **Conexões** | Desenho dos conectores com as cores do driver; você arrasta Caixa e Fone para onde estão ligados | OK |
| **Troca caixa ⇄ fone** | Com caixa e fone no painel traseiro (mesmo dispositivo), o Lotus Sound aprende sozinho como deixar só um tocando, pelo Realtek Audio Console | Experimental |
| **Som · Mixer** | Volume e mudo por programa e por grupo (Jogo, Chat, Mídia, Sistema), ChatMix | OK |
| **Som · Equalizador** | Curva, presets, importar AutoEq, A/B, sempre pelo Equalizer APO oficial (você instala) | Experimental |
| **Ajuda · Saúde** | 9 checagens com evidência, nota de 0 a 100 só com o que foi verificado, missões, conquistas, 2 minijogos de calibração, laudo HTML e JSON | Experimental |
| **Ajuda · Drivers** | Passo a passo com links só oficiais. Nunca instala driver | OK |
| **Configurações** | Modo bandeja, atalho, travar saída padrão, iniciar com o Windows, Automação, idioma, histórico, Restaurar tudo, atualizações | OK (Automação: Experimental) |

O que não foi medido aparece como **NÃO VERIFICADO**, com o motivo. O Lotus Sound não promete ganho de FPS: áudio não dá FPS.

## Instalar

1. Baixe `Lotus-Sound-Setup-<versão>.exe` e o arquivo `.sha256` da página de versões do projeto.
2. Confira o SHA-256: `Get-FileHash .\Lotus-Sound-Setup-<versão>.exe -Algorithm SHA256`.
3. Rode o instalador. Ele instala só para o seu usuário, sem administrador, em `%LOCALAPPDATA%\Programs\Lotus Sound`.

Precisa do **.NET Desktop Runtime 10 (x64)** da Microsoft. Se faltar, o instalador abre a página oficial.

Seus dados ficam em `%LOCALAPPDATA%\LotusSound` e não são apagados ao desinstalar.

## Segurança

- Só APIs documentadas do Windows, exceto as classes isoladas descritas no ADR-002 (troca da saída padrão).
- Administrador só para gravar a configuração do Equalizer APO quando a pasta for protegida, uma vez, depois de você aceitar.
- No `config.txt` do Equalizer APO, o Lotus Sound só põe ou tira a sua própria linha `Include`.
- Nunca baixa nem instala driver ou programa de terceiros.

## Compilar

Veja [docs/build.md](docs/build.md). Resumo:

```powershell
dotnet build LotusSound.slnx -c Debug -p:Platform=x64
dotnet test tests/LotusSound.Tests -c Debug -p:Platform=x64
powershell -ExecutionPolicy Bypass -File tools\Run-UiTests.ps1
powershell -ExecutionPolicy Bypass -File tools\Build-Installer.ps1
```

Licença: [MIT](LICENSE).

---

## English

**Lotus Sound** is a Windows app that understands what is plugged into your PC's audio, sends the sound where you want it, equalizes it and explains problems. Made for PC players who are not audio experts.

- **Home**: summary, "set up your sound" mission and the one-click **Speakers | Headphones** switch.
- **Connections**: the jacks in the driver's colors; drag Speakers and Headphones to where they are plugged in.
- **Speakers ⇄ headphones switch** (Experimental): with both on the rear panel (same device), Lotus Sound learns by itself, through Realtek Audio Console, how to leave only one of them playing.
- **Sound**: per-program and per-group volume and mute, ChatMix; equalizer through the official Equalizer APO (Experimental).
- **Help**: Health (9 evidence-based checks, score from what was verified, missions, achievements, two calibration games, HTML/JSON report) and Drivers (official links only, never installs a driver).
- **Settings**: tray mode, hotkey, default output lock, start with Windows, Automation (Experimental), language, history, Restore everything, updates.

Nothing in Windows changes without your confirmation, and everything can be undone. What was not measured shows as **NOT VERIFIED**. Needs Microsoft .NET Desktop Runtime 10 (x64). License: MIT.
