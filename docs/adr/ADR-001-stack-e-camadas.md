# ADR-001 — Stack e camadas (espelhando o Lotus)

**Status:** aceito (M0, 19/12/2026)

## Decisão
- C# / .NET 10 (SDK fixado em `global.json`, igual ao Lotus), app x64, WinUI 3 sem pacote (`WindowsPackageType=None`, Windows App SDK self-contained), mesmos componentes do Windows App SDK que o Lotus usa.
- MVVM com `CommunityToolkit.Mvvm` 8.4.0; DI com `Microsoft.Extensions.DependencyInjection` 10.0.0.
- SQLite com `Microsoft.Data.Sqlite` 10.0.13 + `SQLitePCLRaw.bundle_e_sqlite3` 3.0.5; log com Serilog 4.3 + Sinks.File 7 (JSON por linha, 7 dias, 5 MB) — as mesmas versões do Lotus.
- Camadas: `LotusSound.Core` (regras e ViewModels, `net10.0`, sem Windows), `LotusSound.Infrastructure` (tudo que toca o sistema), `LotusSound.App` (WinUI), `LotusSound.Elevated` (auxiliar UAC). Testes: `LotusSound.Tests` (xUnit), `LotusSound.UiTests` (FlaUI), `LotusSound.HardwareTests` (`HARDWARE=1`).
- Versão só em `Directory.Build.props` (`Version` numérico para o atualizador + `LotusSoundDisplayVersion` livre).

## Divergências do prompt mestre (o padrão do Lotus vence)
- O prompt cita `Microsoft.Extensions.Hosting`; o Lotus usa só `Microsoft.Extensions.DependencyInjection`. Adotado o do Lotus: menos dependências e menos memória, e não há serviços hospedados ainda.
- Os textos ficam em `src/LotusSound.Core/Localization/Strings*.resx` (como no Lotus), não em `LotusSound.App/Strings/`: assim o Core monta os textos dos ViewModels e o teste de chaves roda sem Windows.
- Tabelas do SQLite entram com o marco que as usa (M0: `settings`, `operation_journal`, `events_log`), por migração versionada, em vez de criar todas as 18 de uma vez com colunas chutadas.
