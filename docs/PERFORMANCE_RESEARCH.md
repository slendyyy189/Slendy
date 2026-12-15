# Исследование производительности

Источники проверены 14.12.2026. Числа приложения приведены в [замерах](BENCHMARKS.md). Вклад отдельного механизма без A/B-прогона неизвестен.

|Источник|Принцип и возможный выигрыш|Цена и совместимость|Решение и наблюдение|
|---|---|---|---|
|[WebView2 Performance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/performance)|Отложить создание контролов и использовать одно окружение профиля|Первая внешняя страница инициализирует Chromium|Внедрено. На главной 1 PID, при первой странице 7 в финальном тесте|
|[Edge Sleeping Tabs](https://www.microsoft.com/en-us/edge/features/sleeping-tabs) и [TrySuspendAsync](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2.trysuspendasync)|Скрытая вкладка приостанавливает часть работы|Потенциальная задержка фоновых событий. Требуется скрытый контрол|Состояние IsSuspended подтверждено в Resource Center. Отдельная экономия CPU не измерена|
|[Chrome Memory Saver](https://support.google.com/chrome/answer/12929150)|Освободить ресурсы неактивного сайта и позже загрузить его заново|Потеря динамического состояния|Ручная выгрузка проверена. Автоматическая только с согласием|
|[Firefox Process Model](https://firefox-source-docs.mozilla.org/dom/ipc/process_model.html)|Разные роли процессов, изоляция сайтов|Working Set содержит общие страницы|Не отключаем изоляцию. Считаем уникальные PID, без приписывания вкладке целого процесса|
|[Opera GX](https://www.opera.com/gx)|Ограничить конкуренцию с игрой|Жёсткое ограничение памяти может повредить работе страницы|Мягкий бюджет и более ранний сон. FPS не измерен|
|[Edge](https://www.microsoft.com/en-us/edge/features/sleeping-tabs)|Экономия фоновой работы|Нельзя переносить фирменный режим один к одному|Gaming Mode реже измеряет статистику, не включает системный Efficiency Mode. Отдельного энергозамера нет|
|[Brave Shields](https://brave.com/shields/)|Блокировать запрос до получения ресурса|Ложные срабатывания и расходы фильтрации|Локальный JS-запрос заблокирован и затем пропущен по исключению. Не измерялась нагрузка на рекламных сайтах|
|[Cargo profiles](https://doc.rust-lang.org/cargo/reference/profiles.html)|Thin LTO и strip для release|Дольше компиляция, сложнее анализ сбоя|Собрано для Windows GNU x64, DLL около 2 МиБ. Нет A/B по LTO|
|[Windows Performance Toolkit](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/)|ETW для анализа длительных операций|Трассы могут захватывать другие приложения|В этом прогоне использованы PID, CPU time и UI Automation. Трасса ETW не записывалась|

Принудительный сброс Working Set и завершение процессов не используются. Обои статичны, постоянного цикла отрисовки нет. Sleep, сокращение частоты опроса и полное уничтожение контрола измеряются отдельно от визуальных эффектов.

