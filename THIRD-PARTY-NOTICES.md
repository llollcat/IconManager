# Сторонние компоненты и лицензии

Icon Manager использует сторонние библиотеки, наборы иконок и инструменты. Ниже перечислены
основные компоненты, их лицензии и примечания по товарным знакам. Полные тексты лицензий
поставляются с соответствующими NuGet-пакетами и доступны в репозиториях проектов.

## Наборы иконок и данные

### Simple Icons

- **Что используется:** индекс иконок (имя, заголовок, HEX-цвет, slug), SVG-файлы
  монохромных логотипов брендов. Версия пакета зафиксирована в коде
  (`SimpleIconsIndexParser.PackageVersion`, 16.41.0).
- **Источники:** `https://cdn.jsdelivr.net/npm/simple-icons@16.41.0/data/simple-icons.json`,
  `https://cdn.simpleicons.org/{slug}/{hex}`, запасной источник —
  `https://cdn.jsdelivr.net/npm/simple-icons@16.41.0/icons/{slug}.svg`.
- **Лицензия иконок и данных:** [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/)
  (общественное достояние).
- **Товарные знаки:** названия и логотипы брендов являются товарными знаками соответствующих
  правообладателей и используются только для обозначения (идентификации) этих брендов.
  Icon Manager не связан с правообладателями и не претендует на права на логотипы. Часть
  брендов может отсутствовать в наборе по требованию правообладателей.
- **Проект:** <https://simpleicons.org>, <https://github.com/simple-icons/simple-icons>.

### Lucide

- **Что используется:** 96 встроенных монохромных SVG-иконок (файлы
  `src/IconManager.BundledIcons/Assets/*.svg`, метаданные — `bundled-icons.json`).
  Источник — `lucide-static` v1.92.0.
- **Лицензия:** [ISC License](https://github.com/lucide-icons/lucide/blob/main/LICENSE).
  Copyright (c) Lucide Contributors (а также участники проекта Feather, чьи иконки вошли в Lucide).
- **Проект:** <https://lucide.dev>, <https://github.com/lucide-icons/lucide>.

При применении иконок к папкам пользовательские копии SVG/ICO сохраняются в локальной
библиотеке пользователя; исходные лицензии наборов остаются в силе.

## Среда выполнения и библиотеки

| Компонент | Версия | Назначение | Лицензия |
| --- | --- | --- | --- |
| .NET Runtime / .NET SDK | 10 | Среда выполнения и сборка (поставляется в self-contained сборке) | MIT |
| Windows App SDK (WinUI 3, `Microsoft.WindowsAppRuntime`, проекции WinRT) | 1.8 | Интерфейс и API Windows App SDK | Лицензия Microsoft (текст в пакете `Microsoft.WindowsAppSDK`, `license.txt`) |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.3231 | Средства сборки для Windows SDK | Лицензия Microsoft (<https://aka.ms/WinSDKLicenseURL>) |
| CommunityToolkit.Mvvm | 8.4.2 | MVVM-хелперы (`ObservableObject`, `RelayCommand`) | MIT |
| CommunityToolkit.WinUI.Controls.SettingsControls | 8.3.261208 | Элементы управления страницей настроек WinUI | MIT |
| CommunityToolkit.Common, .WinUI.Extensions, .WinUI.Helpers, .WinUI.Triggers | 8.3.x | Зависимости SettingsControls | MIT |
| SkiaSharp, ShimSkiaSharp | 4.151.1 | Отрисовка PNG/ICO | MIT |
| Skia | в составе SkiaSharp | Графическая библиотека | BSD-3-Clause |
| HarfBuzzSharp | 14.4.0 | Зависимость SkiaSharp (текст) | MIT |
| HarfBuzz | в составе HarfBuzzSharp | Формирование текста | Old MIT |
| Svg.Skia, Svg.Model, Svg.SceneGraph, Svg.Custom, Svg.Animation | 5.2.5 | Разбор и отрисовка SVG | MIT |
| ExCSS | зависимость Svg.Skia | Разбор CSS в SVG | MIT |

Ссылки на проекты: <https://github.com/dotnet/runtime>,
<https://github.com/microsoft/WindowsAppSDK>, <https://github.com/CommunityToolkit/dotnet>,
<https://github.com/CommunityToolkit/Windows>, <https://github.com/mono/SkiaSharp>,
<https://skia.org>, <https://github.com/wieslawsoltes/Svg.Skia>.

## Инструменты разработки и тестирования

Эти компоненты не входят в состав готового приложения (кроме тестовых сборок):

| Компонент | Назначение | Лицензия |
| --- | --- | --- |
| xUnit.net (`xunit`, `xunit.runner.visualstudio`) | Модульные тесты | Apache-2.0 |
| Microsoft.NET.Test.Sdk | Запуск тестов | MIT |
| Inno Setup | Сборка установщика (`installer/IconManager.iss`) | Inno Setup License (свободное использование, включая коммерческое) |

## Примечание о лицензиях Simple Icons и товарных знаках

Иконки Simple Icons распространяются по CC0, однако товарные знаки брендов не переходят
в общественное достояние. Распространение приложения с возможностью загрузки логотипов
брендов для оформления папок не означает одобрения со стороны правообладателей. Пользователь
самостоятельно отвечает за использование логотипов брендов в своих целях.
