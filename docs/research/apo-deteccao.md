# Spike M7 — Detecção do Equalizer APO

Data: 20/12/2026. PC de referência: Realtek ALC897 (driver 6.0.9971.1), NVIDIA RTX 5060, Windows 11 26H2.
**O Equalizer APO não está instalado neste PC** (não existe `HKLM\SOFTWARE\EqualizerAPO` nem `C:\Program Files\EqualizerAPO`).
Pela regra do projeto o Lotus Sound não instala o APO; tudo abaixo vem da documentação oficial e de leituras deste PC.

## Fontes (documentação oficial, lidas em 20/12/2026)
- Developer documentation: <https://sourceforge.net/p/equalizerapo/wiki/Developer%20documentation/>
- Documentation (guia do usuário): <https://sourceforge.net/p/equalizerapo/wiki/Documentation/>
- Configuration reference: <https://sourceforge.net/p/equalizerapo/wiki/Configuration%20reference/>
- Nenhum código do APO (GPL v2) foi copiado.

## 1. Instalado e onde fica a configuração
- A chave `HKLM\SOFTWARE\EqualizerAPO` existe quando o APO está instalado (a documentação manda ligar `EnableTrace` nela).
- O valor `ConfigPath` nessa chave aparece na própria documentação (exemplo `readRegString("HKEY_LOCAL_MACHINE\\SOFTWARE\\EqualizerAPO", "ConfigPath")`). **É a pasta `config` que o Lotus Sound usa.**
- A documentação não cita `InstallPath` nem versão no registro. Regra: se `InstallPath` existir é usado; senão a pasta de instalação é a pasta-mãe de `ConfigPath`. Versão: lida do arquivo `Editor.exe`/`EqualizerAPO.dll` da pasta de instalação quando existir; senão "indisponível".
- Sem `ConfigPath` → `NÃO VERIFICADO` ("instalação incompleta"), nunca um caminho chutado.

## 2. Em quais dispositivos o APO está registrado
- Cada saída fica em `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{id}\FxProperties`. A documentação cita os valores `{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},1/2` (antigos) e `,5/6` (Windows 8.1+), que guardam o CLSID dos efeitos.
- Lido neste PC sem administrador: as saídas Realtek usam também `,13`, `,14`, `,15`, `,19`, `,20` (efeitos compostos dos drivers novos); a NVIDIA usa `,3`, `,5`, `,6`.
- **Método do Lotus Sound (sem CLSID fixo):** ler todos os valores `{d04e05a6-…},N` da saída, procurar cada CLSID em `HKLM\SOFTWARE\Classes\CLSID\{clsid}\InprocServer32` e conferir se a DLL fica **dentro da pasta de instalação do APO**. Se sim → registrado nesta saída. Assim funciona com qualquer versão do APO e não depende de chutar identificadores.
- `HKLM\SOFTWARE\EqualizerAPO\Child APOs` guarda os efeitos originais (para desinstalar); não é usado para decidir nada.

## 3. Aprimoramentos de áudio
- O guia do usuário diz que o APO não age se "Desativar todos os aprimoramentos" estiver marcado (ou "Habilitar aprimoramentos" desmarcado).
- Lido pela propriedade documentada `PKEY_AudioEndpoint_Disable_SysFx` (`{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5`) no repositório de propriedades da saída: `1` = desligados. Ausente = ligados (estado deste PC em todas as saídas).

## 4. O APO relê o arquivo sozinho?
- O guia do usuário diz que a mudança no `config.txt` vale "imediatamente" ao salvar; a referência diz que arquivos na pasta de configuração são recarregados automaticamente quando mudam.
- Conclusão: **escrever o arquivo basta; não é preciso reiniciar áudio.** Neste PC isso fica `NÃO VERIFICADO` (APO ausente). Escrita atômica (temporário + renomear) para o APO nunca ler arquivo pela metade.

## 5. Formato gerado pelo Lotus Sound
```
# Lotus Sound — gerado automaticamente; edite pelo app
Device: <nome do dispositivo> <nome da conexão>
Preamp: -6.0 dB
Filter 1: ON PK Fc 100 Hz Gain 3.0 dB Q 1.00
Filter 2: ON LSC Fc 105 Hz Gain 4.0 dB Q 0.70
Filter 3: ON HSC Fc 8000 Hz Gain -2.0 dB Q 0.70
Filter 4: ON LPQ Fc 18000 Hz Q 0.71
Filter 5: ON HPQ Fc 25 Hz Q 0.71
```
- `Device:` faz o preset valer só na saída escolhida (palavras procuradas em "nome do dispositivo, nome da conexão, GUID").
- No `config.txt` o Lotus Sound acrescenta **só** a linha `Include: LotusSound.txt`, com cópia de segurança antes e depois.

## 6. Dá para provar que o EQ está agindo?
- Seria preciso tocar um sinal de teste e gravar o retorno (loopback) para comparar o espectro. Se o loopback do Windows inclui ou não o efeito depende de onde o APO foi instalado na cadeia (efeito de stream, de modo ou de saída), e isso **não foi testado** (APO ausente neste PC). Além disso, tocar um sinal de teste sem o usuário pedir fere a regra de não mudar nada sozinho.
- Decisão: o app **nunca** mostra "EQ ativo". Com tudo coerente (instalado, registrado na saída, aprimoramentos ligados, `Include` presente, arquivo válido) mostra `OK` para a **configuração** e `NÃO VERIFICADO` para "processamento", com essa explicação.

## 7. Pasta sem permissão de escrita
- O `config` fica em `Program Files`; normalmente o usuário não pode gravar. Então a gravação vai pelo auxiliar elevado (`write-apo-config`), com um aviso de administrador **uma vez, para aquela ação**, e só dentro de `ConfigPath`.
