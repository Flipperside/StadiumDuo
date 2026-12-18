# Stadium Duo

**Кооператив на двоих для Fire Up the Stadium через Steam.** Играйте на стадионе хоста, восстанавливайте кресла, ставьте технику и вместе выбирайте, куда потратить заработанное.

[Скачать установщик 0.1.0 для Windows x64](https://github.com/Flipperside/StadiumDuo/releases/download/v0.1.0/StadiumDuo-0.1.0-Setup.exe) · [Релиз и контрольные суммы](https://github.com/Flipperside/StadiumDuo/releases/tag/v0.1.0) · [English](#english)

Это экспериментальная версия для [Fire Up the Stadium в Steam](https://store.steampowered.com/app/5563270/), версия 1.0.5, сборка 27486494. Мод неофициальный. У обоих игроков должны быть свои копии игры, одинаковые версии мода и разные аккаунты друзей Steam.

## Начало игры

1. Оба закройте игру. Скачайте и запустите **StadiumDuo-0.1.0-Setup.exe**. Проверьте путь и нажмите **Установить**. BepInEx 5.4.23.6 уже внутри. Если игра стоит в другой библиотеке, выберите папку с `Fire Up the Stadium.exe` через кнопку **…**.
2. Запустите игру через Steam. Хосту стоит сначала загрузить нужный стадион или начать новую игру. Нажмите **F6 → Открыть свой стадион для друга → Пригласить через Steam**.
3. Друг принимает приглашение Steam и выбирает **Принять приглашение Steam** в панели мода. Также можно выбрать друга в списке по **F6** или вставить номер лобби и нажать **Войти**. Если оверлей Steam выключен, используйте номер.
4. Дождитесь загрузки. **F6** открывает и закрывает панель. Над напарником видны его имя и расстояние. Внизу экрана показана задержка.
5. Для выхода гость нажимает **F6 → Вернуться к своей игре**. Хост может нажать **Закрыть стадион**. Для продолжения снова откройте этот стадион у того же хоста.

## Что общее

- Один баланс и дерево улучшений. Любой игрок покупает без запроса хосту. Купленный инструмент появляется у обоих. Сменить его можно независимо.
- Восстановление кресел, включая частичную обработку, и награды. Итоговое состояние и заработок рассчитывает игра хоста.
- Строительство доступно обоим. Мод передаёт изменения рельсов, тележек, роботов и баз, дронов и станций, труб, двигателей и склада. При конфликте правок одной группы приоритет у хоста. Повторите размещение, когда второе изменение отобразится.
- Ключи, открытые двери, модули, тайники и стартовые цели передаются со стадионом. Перемещение и ручной бак у каждого свои.

## Сохранение и ограничения

**Играйте с друзьями, которым доверяете.** Лобби видят друзья Steam, любой из них может занять второе место. Участник может тратить общие деньги и менять постройки. Мод доверяет данным о размещении и работе инструментов, которые передаёт второй клиент.

Хост сохраняет стадион в обычный слот игры. Перед первой передачей стадиона в сеансе мод копирует существующий `save.fus` в `%LOCALAPPDATA%\StadiumDuo\Backups`. Там же установщик сохраняет имеющиеся файлы прогресса. Личный слот гостя остаётся отдельным. Запись стадиона хоста в этот слот и выдача гостю достижений Steam во время визита отключены. Обучение и настройки остаются локальными. Менять оформление стадиона, создавать новый стадион и загружать резервные копии следует вне сеанса.

Версия 0.1.0 прошла локальные тесты двух запущенных экземпляров с тестовым каналом передачи. Отдельно проверены создание лобби Steam и отправка сообщения самому себе через Steam Networking Messages. Подключение двух разных аккаунтов по интернету пока требует проверки. Возможны различия в движении техники, особенно с длинными путями и сложными трубами. Не все поздние механики проверены. Совместное прохождение финальной сцены и передача роли хоста не поддерживаются.

При рассинхронизации гость может выбрать **F6 → Заново загрузить стадион**. Если соединение оборвалось, снова откройте лобби. Дождитесь отображения последней покупки или постройки у хоста перед выходом.

## Удаление и диагностика

- Закройте игру, снова запустите установщик и нажмите **Удалить мод**. Если добавлены другие плагины, общий загрузчик останется. Установщик не удаляет прогресс. Папки с журналами и настройками BepInEx могут остаться.
- Если уже установлен совместимый BepInEx 5 x64, можно вручную скопировать [StadiumDuo.dll](https://github.com/Flipperside/StadiumDuo/releases/download/v0.1.0/StadiumDuo.dll) в `BepInEx\plugins`. Для ручного удаления уберите только эту DLL. Изменённые и сторонние загрузчики установщик не заменяет.
- Если нет панели **F6**, проверьте версию игры и файл `BepInEx\LogOutput.log`. При обновлении игры проверка сборки может остановить загрузку мода. В [сообщении об ошибке](https://github.com/Flipperside/StadiumDuo/issues) укажите версии, роль и последовательность действий. Скройте личные пути и идентификаторы перед публикацией логов.

## English

**Stadium Duo adds two-player Steam co-op to Fire Up the Stadium.** Experimental Windows x64 build for Steam 1.0.5 (27486494). Each player needs a copy of the game, matching mod versions and a separate Steam account. Add each other as friends.

1. Close the game on both PCs. Run the [installer](https://github.com/Flipperside/StadiumDuo/releases/download/v0.1.0/StadiumDuo-0.1.0-Setup.exe), check the game folder, then select **Install**. BepInEx is included.
2. Launch from Steam. The host loads the desired stadium, presses **F6**, selects **Host a stadium for a friend**, then **Invite via Steam**.
3. The guest accepts the Steam invitation and selects **Accept Steam invite** in the panel. You can also use the friends list or paste the lobby ID. **F6** toggles the panel.
4. Both players can restore seats, build and spend shared money. Upgrades and tool ownership are shared automatically. Movement, selected tools and personal fuel are independent.
5. Use **F6 → Return to my game** or **Close lobby** when finished. The host saves the shared world in the normal game slot. Guests return to their own save. Steam achievement calls are suppressed for visitors. Backups are under `%LOCALAPPDATA%\StadiumDuo\Backups`.

Only play with trusted Steam friends. Any friend can fill the second lobby slot. The guest can spend money and change the layout. Simultaneous edits to the same group may need a retry. The guest can use **Resync stadium** to reload. Machine animation, late game automation and complex layouts are experimental. Customize stadium colours outside co-op. Host migration and a shared finale are unsupported. Two local game processes were tested over a test transport. Steam lobby creation and a Steam self-message worked separately. A remote two-account Steam session is still unverified.

Run setup again to uninstall. Existing compatible loaders can use the standalone [DLL](https://github.com/Flipperside/StadiumDuo/releases/download/v0.1.0/StadiumDuo.dll) in `BepInEx\plugins`. Installer and mod are unsigned. This project is unofficial and has no affiliation with the game developer or Valve.

## Build and verification

See [BUILD.md](BUILD.md) and [the test notes](TESTING.md). Third-party licenses are in [third-party](third-party). No game binaries, assets or player data are distributed.
