# Build, testes e execução

Pré-requisito: .NET SDK 10.0.401 (fixado em `global.json`), Windows 10 19041+ x64.

```powershell
# Build (sempre x64)
dotnet build LotusSound.slnx -c Debug -p:Platform=x64

# Testes unitários (sempre com build; nunca --no-build)
dotnet test LotusSound.slnx -c Debug -p:Platform=x64

# Testes de tela (abre uma instância de desenvolvimento com dados descartáveis e salva prints)
powershell -ExecutionPolicy Bypass -File tools\Run-UiTests.ps1

# Testes de hardware (somente leitura até o M3)
$env:HARDWARE = "1"; dotnet test tests\LotusSound.HardwareTests -c Debug -p:Platform=x64

# Abrir a instância de desenvolvimento
src\LotusSound.App\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\LotusSound.App.exe --dev-instance
```

- `--dev-instance`: nome próprio de instância única e dados em `%LOCALAPPDATA%\LotusSound-Dev`.
- `--lang=pt-BR` / `--lang=en-US`: força o idioma.
- `LOTUSSOUND_DATA_DIR`: troca a pasta de dados (testes).
- Logs: `<pasta de dados>\Logs\lotussound-AAAAMMDD.jsonl`.
- Instalador: `powershell -ExecutionPolicy Bypass -File tools\Build-Installer.ps1` (precisa do Inno Setup 6). Gera `artifacts\dist\Lotus-Sound-Setup-<versão>.exe` e o `.sha256`; não instala nada. Usa a saída do build Release (`bin\Release\...`), não o `dotnet publish`.
- Teste de vazamento: `powershell -ExecutionPolicy Bypass -File tools\Test-LotusSoundLeak.ps1` (instância de dev, áudio falso; falha se a memória crescer mais de 3 MB por volta).
- Arte do instalador: `tools\installer\Make-InstallerArt.ps1`.
