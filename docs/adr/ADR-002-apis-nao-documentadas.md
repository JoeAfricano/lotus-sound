# ADR-002 — APIs não documentadas do Windows

**Status:** aceito (M0); implementação a partir de M1/M5/M6

## Contexto
Trocar o dispositivo padrão (`IPolicyConfig`) e rotear app para dispositivo (`IAudioPolicyConfigFactory`) não têm API pública. O Windows pode mudar essas interfaces entre builds.

## Decisão
- Cada API não documentada vive numa única classe em `LotusSound.Infrastructure/Audio`, atrás de uma interface do Core. Nenhum outro lugar chama a API.
- Interop COM próprio com `[GeneratedComInterface]` (sem código de terceiros GPL).
- Antes de usar: detectar a build do Windows e a presença da interface; se não houver, o recurso aparece como `NÃO VERIFICADO` com motivo, sem quebrar o app.
- Depois de usar: **ler de volta** o estado pelo caminho documentado (ex.: `IMMDeviceEnumerator.GetDefaultAudioEndpoint`). Só é `OK` se a leitura confirmar.
- Chamadas COM com timeout, na thread certa, e `HRESULT` traduzido para mensagem em pt-BR.
