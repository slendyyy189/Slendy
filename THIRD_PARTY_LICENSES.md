# Компоненты Slendy 0.3.0

- Microsoft Edge WebView2 SDK 1.0.4370.26. Условия распространения и уведомления находятся в LICENSE.txt и NOTICE.txt рядом с Slendy.exe. Подключается установленный Evergreen Runtime Microsoft.
- WPF и .NET Framework поставляются с Windows. Для текста используется системный Segoe UI.
- Значки команд используют поднабор Microsoft Fluent UI System Icons, лицензия MIT. Шрифт SlendyIcons.ttf содержит 79 позиций. Уведомление включено в assets/Fluent-LICENSE.txt. [Исходный набор](https://github.com/microsoft/fluentui-system-icons).
- Векторные значки сайтов из Simple Icons v11, https://github.com/simple-icons/simple-icons/tree/11.0.0, CC0 1.0 https://creativecommons.org/publicdomain/zero/1.0/. Товарные знаки принадлежат правообладателям. Используются для обозначения переходов. Для публичного распространения потребуется сверить правила брендов.
- Оригинальный логотип и эталон предоставлены заказчиком. Пейзажи созданы с помощью ImageGen, основная сцена реконструирована по эталону. Права на публичную дистрибуцию брендинга отдельно не проверялись.
- Исходные версии Rust зафиксированы в Cargo.lock. Уведомления ниже собраны из корневых файлов пакетов Cargo. Для кода Slendy публичная лицензия не назначена.
- Установщик создан с помощью Inno Setup 7.1.1. Перед коммерческим распространением следует проверить условия Inno Setup.
- Фильтры работают на adblock-rust (пакет adblock, Brave Software), MPL-2.0. Код не изменён, исходники: https://github.com/brave/adblock-rust и https://crates.io/crates/adblock.
- Подписки EasyList, EasyPrivacy, RU AdList и EasyList Germany не входят в поставку. Slendy скачивает их с сайтов авторов после включения пользователем.
