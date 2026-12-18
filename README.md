# Stadium Duo

**Кооператив для 2–4 игроков в Fire Up the Stadium через Steam.** Откройте стадион для трёх друзей. Каждый может восстанавливать кресла, ставить технику и тратить общие деньги. Покупки применяются у всех без подтверждения хоста.

[Скачать установщик 0.2.2 для Windows x64](https://github.com/Flipperside/StadiumDuo/releases/download/v0.2.2/StadiumDuo-0.2.2-Setup.exe) · [Релиз и контрольные суммы](https://github.com/Flipperside/StadiumDuo/releases/tag/v0.2.2) · [English](#english)

Это неофициальная экспериментальная версия для [Fire Up the Stadium в Steam](https://store.steampowered.com/app/5563270/) версии 1.0.5, сборка 27486494. У каждого игрока должна быть своя копия игры. Каждый гость должен быть в друзьях у хоста в Steam.

## Установка и обновление

1. Закройте игру. Скачайте и запустите **StadiumDuo-0.2.2-Setup.exe** на каждом компьютере. Проверьте путь и нажмите **Установить или обновить**. Если нужно, укажите папку с файлом `Fire Up the Stadium.exe` через кнопку **…**.
2. Установщик включает BepInEx 5.4.23.6 и обновляет сборки 0.1.0, 0.2.0 и 0.2.1 без удаления. **Для кооператива установите 0.2.2 у хоста и всех гостей.** В этой версии изменилась синхронизация заправки.
3. Запустите игру через Steam. В главном меню нажмите **Мультиплеер** под кнопкой **Новая игра**. Это же окно открывается по **F6** во время игры.

## Газ для дронов

Подключите газ к любому разъёму дока. От второго разъёма протяните трубу к следующему доку. Так можно соединить несколько станций подряд. При отключении последнего источника подача прекратится. Работает и в одиночной игре, и в кооперативе.

## Как играть

- **Хост** выбирает **Мультиплеер → Открыть свой стадион → Пригласить через Steam**. Откройте F6 повторно, чтобы пригласить ещё друзей во время игры.
- **Гости** принимают приглашение в Steam и выбирают **Принять приглашение Steam** в меню мода. Также можно выбрать стадион друга по **F6**. Если оверлей выключен, хост нажимает **Копировать номер** и отправляет его гостям. Скопируйте полученный номер и нажмите **Войти по номеру из буфера обмена**.
- **F6** открывает меню с участниками. Цвет рядом с именем соответствует каске и жилету. Нажмите **F6** или **Esc**, чтобы закрыть меню. Во время игры в правом верхнем углу виден только пинг. Гость видит задержку до хоста, хост видит наибольшую задержку среди подключённых гостей.
- Если стадион выглядит по-разному, гость может нажать **F6 → Загрузить стадион заново**. Остальные продолжают играть.
- Перед выходом дождитесь, пока у хоста отобразится последняя покупка или постройка. Гость выбирает **F6 → Выйти из сеанса** и возвращается к личной игре. Хост завершает сеанс кнопкой **Закрыть стадион**. Для продолжения снова откройте стадион у того же хоста.

## Что общее

- Один баланс, дерево улучшений и купленные инструменты. Инструмент в руках и запас топлива у каждого свои. Если два игрока одновременно покупают один и тот же уровень, хост проверяет цену и текущий уровень, чтобы не списать деньги дважды.
- Восстановление кресел, включая частичную обработку, и награды. Итоговое состояние и заработок рассчитывает игра хоста.
- Строительство доступно всем. Мод передаёт изменения рельсов, тележек, роботов и баз, дронов и станций, труб, двигателей и склада. При конфликте правок одной группы действует версия хоста. Повторите размещение, когда отобразится первое изменение.
- Ключи, открытые двери, модули, тайники и стартовые цели передаются со стадионом.

## Сохранение и ограничения

**Играйте с друзьями, которым доверяете.** Свободное место может занять любой друг хоста в Steam. Участники могут тратить общие деньги и менять постройки. Мод доверяет данным о размещении и работе инструментов, которые передают гости.

Хост сохраняет стадион в обычный слот игры. Перед первой передачей стадиона в сеансе мод копирует существующий `save.fus` в `%LOCALAPPDATA%\StadiumDuo\Backups`. Там же установщик сохраняет имеющиеся файлы прогресса. Личные слоты гостей остаются отдельными. Во время визита запись в личный слот и выдача гостю достижений Steam отключены. Обучение и настройки остаются локальными. Менять оформление стадиона, создавать новый стадион и загружать резервные копии следует вне сеанса.

Синхронизация проверена на четырёх экземплярах игры на одном компьютере с тестовым каналом передачи. Игра вчетвером с разными аккаунтами по интернету пока не проверена. Возможны различия в движении техники, особенно с длинными путями и сложными трубами. Не все поздние механики проверены. Совместное прохождение финальной сцены и передача роли хоста не поддерживаются.

## Удаление и диагностика

- Закройте игру, снова запустите установщик и нажмите **Удалить мод**. Если добавлены другие плагины, общий загрузчик останется. Установщик не удаляет прогресс. Папки с журналами и настройками BepInEx могут остаться.
- Если уже установлен совместимый BepInEx 5 x64, можно вручную скопировать [StadiumDuo.dll](https://github.com/Flipperside/StadiumDuo/releases/download/v0.2.2/StadiumDuo.dll) в `BepInEx\plugins`. Для ручного удаления уберите только эту DLL. Изменённые и сторонние загрузчики установщик не заменяет.
- Если не открывается **F6**, проверьте версию игры и файл `BepInEx\LogOutput.log`. При обновлении игры проверка сборки может остановить загрузку мода. В [сообщении об ошибке](https://github.com/Flipperside/StadiumDuo/issues) укажите версии, количество игроков, роль и последовательность действий. Скройте личные пути и идентификаторы перед публикацией логов.

## English

**Stadium Duo adds Steam co-op for 2–4 players to Fire Up the Stadium.** Experimental Windows x64 build for Steam version 1.0.5 (27486494). Each player needs a copy of the game, compatible mod versions and a separate Steam account. Each guest must be a Steam friend of the host.

1. Close the game on all PCs. Run the [installer](https://github.com/Flipperside/StadiumDuo/releases/download/v0.2.2/StadiumDuo-0.2.2-Setup.exe), check the game folder, then select **Install or update**. BepInEx is included. This upgrades 0.1.0, 0.2.0 and 0.2.1 in place. **Everyone must use 0.2.2** because docked drone fuel sync has changed.
2. Launch from Steam. Choose **Multiplayer** directly below **New Game**, or press **F6**. The host selects **Host a stadium**, then **Invite via Steam**. Repeat to invite more people.
3. Guests accept the Steam invitation and select **Accept Steam invite** in the panel. You can also select a friend’s stadium or copy the lobby ID and use **Join with lobby ID from clipboard**.
4. **F6** shows the roster and uniform colours. Close it with **F6** or **Esc**. Guests see their latency to the host in the top right. The host sees the highest connected guest latency.
5. Everyone can restore seats, build and spend shared money. Upgrades and tool ownership are shared automatically. Movement, selected tools and personal fuel are independent.
6. Use **F6 → Leave session** or **Close lobby** when finished. The host saves the shared world in the normal game slot. Guests return to their own save. Steam achievement calls are suppressed for visitors. Backups are under `%LOCALAPPDATA%\StadiumDuo\Backups`.

Connect a gas source to either port of a drone dock, then run a pipe from the other port to the next dock. Chain more docks the same way. Disconnecting the last source cuts the supply. This works solo and in co-op.

Only play with trusted Steam friends. Any friend of the host can fill a free slot, spend money and change the layout. Simultaneous edits to the same group may need a retry. Guests can use **Resync stadium** to reload independently. Machine animation, late game automation and complex layouts are experimental. Customize stadium colours outside co-op. Host migration and a shared finale are unsupported. Four local game processes were tested over a test transport. Four-account internet play is still unverified.

Run setup again to uninstall. Existing compatible loaders can use the standalone [DLL](https://github.com/Flipperside/StadiumDuo/releases/download/v0.2.2/StadiumDuo.dll) in `BepInEx\plugins`. Installer and mod are unsigned. This project is unofficial and has no affiliation with the game developer or Valve.

## Build and verification

See [BUILD.md](BUILD.md) and [the test notes](TESTING.md). Third-party licenses are in [third-party](third-party). No game binaries, assets or player data are distributed.
