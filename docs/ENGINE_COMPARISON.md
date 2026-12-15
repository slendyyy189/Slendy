# Выбор движка · 14.12.2026

Решение для Windows x64 основано на [API WebView2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/overview-features-apis), [модели распространения Evergreen](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution), [CEF](https://github.com/chromiumembedded/cef), [cef-rs](https://github.com/tauri-apps/cef-rs) и [Servo Book](https://book.servo.org/). Сравнение возможностей и стоимости интеграции. Сравнительных измерений трёх сборок нет.

|Критерий|WebView2|CEF|Servo|
|---|---|---|---|
|RAM|Группа процессов Chromium. Сняты Private Bytes|Нужен замер своего хоста|Нужна сопоставимая нагрузка|
|CPU|Замер в BENCHMARKS|Не измерено|Не измерено|
|Холодный запуск|Кэш ОС не сбрасывали|Не измерено|Не измерено|
|Повторный запуск|Откладываем движок до сайта|Зависит от инициализации CEF|Нужен хост|
|Рендеринг|Chromium, без сравнительных тестов|Chromium, зависит от версии|Собственный конвейер|
|HTML5|Blink|Blink|Проверять отдельные API|
|JavaScript|V8|V8|SpiderMonkey|
|Wasm|Доступен в Chromium|Зависит от сборки Chromium|Проверить сборку|
|WebGL, WebGPU|Зависят от адаптера и политик|Проверять конфигурацию GPU|Проверять экспериментальные возможности|
|Медиа|Кодеки платформы и Runtime|Набор кодеков зависит от сборки|Требуется отдельная проверка|
|Декодирование на GPU|Драйвер, формат и Runtime|Драйвер, кодеки и сборка|Не подтверждено|
|Совместимость|Проверены два внешних сайта|Широкая база Chromium|Экспериментальная интеграция|
|Google OAuth|Ограничения embedded UA|То же ограничение|То же ограничение|
|Расширения|API профиля, нужен отдельный интерфейс|Зависимость от API и режима CEF|Совместимость не подтверждена|
|Процессы|GetProcessInfos, не 1 PID на вкладку|Больше возможностей хоста, сложнее жизненный цикл|Собственная интеграция|
|Усыпление|TrySuspendAsync и Resume|Проверить версию и механизм жизненного цикла|Нужен эксперимент|
|Приватность|InPrivate, отдельный каталог|Изоляция через контексты запросов|Нужна проверка хранения|
|Безопасность|Обновления Evergreen, системные политики|Обновления и корректная упаковка sandbox на разработчике|Нужен отдельный аудит|
|Лицензии|Условия Microsoft SDK и Runtime|BSD CEF и лицензии Chromium|MPL и сторонние компоненты|
|Размер|Runtime отдельно от Slendy|Поставлять Chromium и ресурсы|Поставлять сборку с ресурсами|
|Обновления|Канал Microsoft|Собирать и распространять новые версии|Сопровождать сборку|
|Rust|COM или адаптер WPF|Bindings и нативный SDK|Rust API, выше доля Rust|

Google ограничивает OAuth в [embedded user agents](https://developers.google.com/identity/protocols/oauth2/policies). Вход через Google не гарантирован, изменение User-Agent для обхода не применяется. Системный Runtime сокращает состав поставки и позволяет получать исправления независимо от релиза Slendy. Это определило выбор. Из таблицы нельзя вывести превосходство по скорости.

## Остальной стек

[WRY](https://docs.rs/wry/latest/wry/) и [Tao](https://docs.rs/tao/latest/tao/) дают высокоуровневую оболочку и цикл окна. В Windows-проекте использован непосредственно контрол [WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/) с доступом к профилям и событиям WebView2. [Winit](https://docs.rs/winit/latest/winit/) решает задачи окна и ввода. [Slint](https://docs.slint.dev/), [Iced](https://docs.rs/iced/latest/iced/) и [GPUI](https://www.gpui.rs/) потребовали бы отдельного согласования дочернего HWND, фокуса и DPI. Дополнительный рендерер [wgpu](https://docs.rs/wgpu/latest/wgpu/) для статического экрана не понадобился.

[Tokio](https://tokio.rs/) не подключён, сетью занимается движок. Для сохранения используется поток std. [SQLite WAL](https://sqlite.org/wal.html) с [rusqlite](https://docs.rs/rusqlite/latest/rusqlite/) имеет смысл при росте объёмов и индексируемых запросах. Пока есть ограниченный снимок JSON. Для счётчиков Win32 использованы точечные FFI вместо пакета [windows-rs](https://microsoft.github.io/windows-rs/). [adblock-rust](https://docs.rs/adblock/latest/adblock/) рассматривается для списков фильтров. Текущая проверка доменов не понимает синтаксис EasyList.

