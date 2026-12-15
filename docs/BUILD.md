# Сборка для Windows x64

Нужны Windows PowerShell 5.1 или PowerShell 7, Windows с .NET Framework 4.8, WPF и csc.exe в Framework64, Rust stable x86_64-pc-windows-gnu с rustfmt и clippy, WebView2 Evergreen. Проверено с Rust 1.100.1, SDK 1.0.4370.26, Inno Setup 7.1.1. Node.js, Electron и .NET SDK не нужны.

Из папки Slendy выполните в PowerShell со стандартным rustup

```powershell
$env:RUSTUP_TOOLCHAIN = 'stable-x86_64-pc-windows-gnu'
rustup toolchain install stable-x86_64-pc-windows-gnu --component clippy,rustfmt
cargo fmt --all -- --check
cargo clippy --workspace --all-targets
cargo test --workspace
cargo build --release
./scripts/build.ps1
./bin/Slendy.exe
```

Cargo собирает ядро. Скрипт дополнительно собирает окно и копирует SDK, загрузчик x64 и ресурсы. SDK автоматически берётся из NuGet при отсутствии локального кэша, SHA-256 архива зафиксирован в скрипте. Служебные каталоги sdk и target размещаются в ../../work относительно Slendy. Для распакованного исходного архива используйте структуру project/outputs/Slendy. Не подменяйте кэш SDK непроверенными файлами.

Для дистрибутива закройте тестовое окно, затем выполните команды ниже. Замените путь к компилятору на свой. cargo-deny устанавливается отдельно.

```powershell
cargo deny check licenses bans sources
./scripts/package.ps1 -Compiler 'C:\Tools\Inno Setup 7\ISCC.exe'
```

Результат находится в bin, ZIP, Setup и SHA256SUMS — на уровень выше каталога Slendy. Для тестов измерений см. [BENCHMARKS.md](BENCHMARKS.md). Подпись пакетов не выполняется.

Если путь к проекту длинный, задайте короткий CARGO_TARGET_DIR перед сборкой.

## Проверка окна

Нужен русский язык Windows. Во втором терминале запустите `cargo run --release --example fixture`, затем:

```powershell
powershell -ExecutionPolicy Bypass -File tests/ui.ps1
```

Тест создаёт и удаляет собственный профиль QA…, окно держит за краем экрана и не управляет мышью. Полноэкранная проверка на секунды занимает монитор.
