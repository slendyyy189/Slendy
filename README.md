# Slendy 0.6.1 · Windows x64 · предварительная сборка

Быстрый. Лёгкий. Твой.

[Запустить Slendy](bin/Slendy.exe) · [Руководство](docs/USER_GUIDE.md) · [Сборка](docs/BUILD.md) · [Ограничения](docs/KNOWN_LIMITATIONS.md)

Для установки используйте Slendy-Setup.exe из родительского каталога. Для запуска без установки распакуйте Slendy-Portable.zip полностью. В обоих случаях профиль остаётся в LocalAppData. Если Windows не находит WebView2 Runtime, установите [Evergreen x64](https://developer.microsoft.com/microsoft-edge/webview2/). Нужны Windows x64 и .NET Framework 4.8. Проверено на Windows 11 Pro. Файлы не подписаны.

![Главная](screenshots/launch.png)

**[Что нового в 0.3.0, измерения и проверки](docs/RELEASE_030.md)** · [Мышь и клавиши](docs/CONTROLS.md) · [Соответствие заданию](docs/COMPLIANCE.md)

## Что внутри

Rust управляет вкладками, группами и окнами, адресами и подсказками, сессией, историей, закладками, настройками, статистикой, фильтрами рекламы, правилами сна и сочетаниями. Windows-окно, нативные контролы и адаптер WebView2 реализованы на C# и WPF. Веб-страницы рендерит установленный WebView2. Главная и настройки работают без HTML и JavaScript.

## Проверки и проект

- [Запуски, память и CPU](docs/BENCHMARKS.md), [протокол проверок](docs/TEST_REPORT.md), [снимки окна](screenshots)
- [Устройство приложения](docs/ARCHITECTURE.md), [сравнение движков](docs/ENGINE_COMPARISON.md), [интерфейс](docs/UI_DESIGN.md)
- [Исследование](docs/PERFORMANCE_RESEARCH.md), [управление ресурсами](docs/OPTIMIZATION.md)
- [Безопасность](docs/SECURITY.md), [локальные данные](docs/PRIVACY.md), [компоненты](THIRD_PARTY_LICENSES.md)

Это сборка для проверки. Для чувствительных учётных записей рекомендуем дождаться полноценного аудита, проверки обновлений и совместимости.



