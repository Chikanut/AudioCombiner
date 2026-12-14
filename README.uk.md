<div align="center">

<img src="docs/logo.png" width="96" alt="">

# Audio Combiner

**Звук з ПК одразу на кілька навушників і колонок.**

[![Release](https://img.shields.io/github/v/release/Chikanut/AudioCombiner?style=flat-square&color=FF7A59&label=%D0%B2%D0%B5%D1%80%D1%81%D1%96%D1%8F)](https://github.com/Chikanut/AudioCombiner/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Chikanut/AudioCombiner/total?style=flat-square&color=4CB8FF&label=%D0%B7%D0%B0%D0%B2%D0%B0%D0%BD%D1%82%D0%B0%D0%B6%D0%B5%D0%BD%D1%8C)](https://github.com/Chikanut/AudioCombiner/releases)
[![Stars](https://img.shields.io/github/stars/Chikanut/AudioCombiner?style=flat-square&color=F4C542&label=%D0%B7%D1%96%D1%80%D0%BE%D0%BA)](https://github.com/Chikanut/AudioCombiner/stargazers)
[![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-45D6A0?style=flat-square)](#завантаження)
[![License](https://img.shields.io/github/license/Chikanut/AudioCombiner?style=flat-square&color=A3AAB6&label=%D0%BB%D1%96%D1%86%D0%B5%D0%BD%D0%B7%D1%96%D1%8F)](LICENSE)

[English](README.md) · **Українська**

### [⬇ Завантажити AudioCombiner.exe](https://github.com/Chikanut/AudioCombiner/releases/latest/download/AudioCombiner.exe)

<img src="docs/running-uk.png" width="31%" alt="Звук іде на дві пари навушників">&nbsp;
<img src="docs/source-uk.png" width="31%" alt="Вибір джерела звуку">&nbsp;
<img src="docs/settings-uk.png" width="31%" alt="Налаштування">

</div>

Двоє Bluetooth-навушників, один фільм. Windows грає звук лише на одному пристрої, а Audio Combiner розсилає його на скільки завгодно й дає підігнати їх так, щоб усі чули ту саму мить.

## Можливості

* **Працює одразу.** Виберіть «Звук комп'ютера» і натисніть «Старт». Жодних віртуальних кабелів і драйверів.
* **Будь-який набір пристроїв.** Bluetooth- і дротові навушники, колонки, телевізори, монітори.
* **Синхронізація на слух.** У кожного пристрою своя затримка, а підігнати її допомагає вбудований метроном.
* **Окрема гучність**, від 0 до 150%, змінюється просто під час прослуховування.
* **Сама за всім стежить.** Перепідключає навушники, що відвалились, вирівнює розбіжність годинників пристроїв і перетворює частоти.
* **Не заважає.** Живе в треї, може запускатися разом з Windows, оновлюється в один клік.
* **Українська та англійська** мови.

## Завантаження

Завантажте [`AudioCombiner.exe`](https://github.com/Chikanut/AudioCombiner/releases/latest/download/AudioCombiner.exe) і запустіть. Встановлення не потрібне.

Потрібні Windows 10 або 11 і [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). Якщо його немає, Windows запропонує встановити під час першого запуску.

## Швидкий старт

1. Під'єднайте навушники.
2. Залиште джерелом **«Звук комп'ютера»**.
3. Увімкніть усі пристрої, на яких має грати звук.
4. Натисніть **«Старт»**.

### Як працює «Звук комп'ютера»

Програмі потрібен один вихід, який ви *не* слухаєте: динаміки ноутбука, монітор тощо. На час роботи вона робить його основним у Windows, глушить і розсилає перехоплений звук на ваші пристрої. Після «Стоп» усе повертається, як було. Якщо програму закрили аварійно, вона відновить налаштування під час наступного запуску.

Не перехоплюються програми, яким ви самі вказали конкретний пристрій, і дзвінки через «пристрій зв'язку за замовчуванням».

### Інші джерела

У списку також є всі мікрофони, входи й виходи ПК. Виберіть вихід, щоб перехопити те, що на ньому грає, або вхід, щоб ретранслювати його. Якщо користуєтесь [VB-Cable](https://vb-audio.com/Cable/), зробіть **CABLE Input** основним пристроєм Windows, а джерелом виберіть **CABLE Output**.

## Як синхронізувати двоє навушників

Bluetooth-навушники мають власну затримку, часто 100–250 мс, і в різних моделей вона різна.

1. Увімкніть **«Метроном»**. Усі пристрої клацатимуть раз на секунду.
2. Притуліть до вух по одному навушнику від кожної пари.
3. Додавайте затримку тій парі, яка клацає **раніше**, доки клацання не зіллються.
4. Вимкніть метроном.

## Варто знати

* Деякі Bluetooth-адаптери не тягнуть двоє стереонавушників одночасно, і звук заїкається. Програмою це не виправити, зазвичай допомагає адаптер Bluetooth 5.x.
* Якщо на картці з'явилося «Телефонна якість», Windows використовує режим Hands-Free. Увімкніть натомість стереопристрій цих самих навушників.
* Налаштування зберігаються в `%APPDATA%\AudioCombiner\settings.json`.
* Програма шукає нову версію на GitHub під час запуску й далі раз на 6 годин. Це можна вимкнути в налаштуваннях. Якщо exe лежить у папці без права запису, наприклад у `Program Files`, вона відкриє сторінку релізу замість самооновлення.

## Збірка з коду

Потрібен [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

Щоб випустити версію, створіть на GitHub реліз з тегом `vX.Y.Z`. Workflow [`release.yml`](.github/workflows/release.yml) збере exe з цією версією і прикріпить його, а встановлені копії запропонують оновлення.

## Ліцензія

[MIT](LICENSE)
