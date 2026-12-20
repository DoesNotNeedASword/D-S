# Памятка агенту DungeonsNShops

«Лавка и подземелье» — кооперативная игра от первого лица. Днём игроки торгуют, ночью могут одновременно работать в лавке и исследовать общее подземелье. Общайся с пользователем по-русски.

## С чего начать

1. Проверь `git status -sb` и последние коммиты. Сохрани незакоммиченные правки пользователя.
2. Прочитай раздел «Принятые правила играбельного прототипа» в [диздоке](GameDesign.md) и [краткое руководство](Prototype.md). Поздние уточнения пользователя важнее старых предложений в документе.
3. Открой `Assets/Scenes/Prototype.unity`. Версия редактора указана в [ProjectVersion.txt](../ProjectSettings/ProjectVersion.txt), сейчас Unity 6000.6.8f1, URP, C# 9, .NET Standard 2.1. Лавка, подземелье и UI собираются в рантайме.

## Постоянные требования пользователя

- **Обновляй диздок по ходу разработки.** В той же итерации фиксируй новые требования, изменения механик, управления и баланса. Различай согласованные требования, уже работающие функции и временные настройки. Обновляй также профильный Markdown и эту памятку, если изменился порядок работы.
- **Поддерживай две копии диздока.** В репозитории это `Docs/GameDesign.md`, рядом с корнем проекта — `../Docs/GDD_Lavka_i_Podzemelye_v0_5.md`. Перед правками сравни версии, при расхождении объедини изменения. После синхронизации проверь совпадение через `Get-FileHash`. Если соседняя папка недоступна, обнови репозиторий и сообщи, какая копия осталась несинхронизированной.
- Разбивай крупные задачи на проверяемые этапы и логические коммиты. Текущая ветка — `main`, удалённый репозиторий — `origin`. Перед отправкой проверь состав коммита, включи Unity-файлы `.meta` вместе с ассетами. Не коммить `Library`, `Temp`, `Logs` и локальные сборки.
- Если лимит сессии близок, заверши текущий рабочий этап. В отчёте раздели сделанное, проверенное и оставшееся. Укажи коммиты и статус отправки.

## Где менять код

Основная логика находится в [Assets/Prototype](../Assets/Prototype). Многие классы, включая `GameWorld`, `WorldState` и `PrototypeUi`, разбиты на несколько файлов через `partial`. Ищи по имени метода или действия.

| Задача | Точки входа |
| --- | --- |
| Ввод и интерфейс | `Presentation/PrototypeGame.cs`, `PlayerInput.cs` с заменяемым `IPlayerInput`, `PrototypeUi.cs`, `InteractionPanels.cs`. Для действий в мире предпочитай наведение и контекстную клавишу. |
| Состояние и правила | `Domain/WorldData.cs`, `GameWorld.cs`. Путь команды — `PrototypeGame → GameSession.Command → GameWorld.Execute`. Хост проверяет доступность действия, цель, расстояние и номер операции. Учитывай повторную команду и одновременное действие двух игроков. |
| Сеть и сохранения | `Network/GameSession.cs` ведёт симуляцию хоста с шагом 1/30 с. Сохраняй границу `ISessionTransport` в `Transport.cs`, чтобы TCP можно было заменить на Steam. При изменении формата проверь `WorldSave.cs`, `CatalogSave.cs` и `WorldState.CurrentVersion`. |
| Лавка | `Shop.cs`, `CustomerDemand.cs`, `CustomerRoute.cs`, `PriceAdvice.cs`. [Покупатели](Market.md) забирают товар с полки до оплаты. Деньги поступают после последней стопки монет. Суммы хранятся в медных. |
| Вещи и крафт | `InventoryLayout.cs`, `HandTransfers.cs`, `FurnitureActions.cs`, `Alchemy.cs`, `Crafting.cs`. Пояс хранит реальные предметы. Выбор и применение разделены. Переносы должны сохранять составы зелий и покрытия оружия. См. [мебель и сундуки](Furniture.md). |
| Рейд | `DungeonPlan.cs`, `Expedition.cs`, `RaidSpecies.cs`, `Combat.cs`, `Projectiles.cs`. [Ветка](Dungeon.md) общая до рассвета, ворота босса открываются по желанию. См. [бой](Combat.md) и [модели](Characters/README.md). |

## Предметы и тексты

- [Мастерская](Items/README.md) открывается через **Tools → Items → Item Workshop**. Игра читает `Assets/Resources/GameItems`. Для нового товара достаточно уникального строкового Id. Сохраняй Id штатных предметов и GUID ассетов. Внутренние числовые позиции определяет `Domain/Catalog.cs`. При подключении сверяются каталоги участников.
- В `Assets/GameItems` четыре сборки. Core и Xlsx работают без движка, Unity содержит рантайм-реестр, Editor отвечает за окно и AssetDatabase. Не переноси редакторские зависимости в игровой код.
- Выноси видимый текст в [локализацию](Localization.md) RU/EN. Используй читаемые ключи вида `item.helm.iron`. При изменении штатных определений синхронизируй [JSON](Items/catalog.json) и [XLSX](Items/catalog.xlsx).

## Референсы, модели и инструменты

Локальные пути на ПК пользователя. Эти папки находятся вне Git. На другой машине сначала проверь их наличие.

| Что искать | Где |
| --- | --- |
| Референсы пользователя | `A:\Downloads\chat`. Здесь есть и нумерованные изображения снаряжения гоблинов, и PNG с именами UUID. Просмотри изображения перед выбором. |
| Оригиналы моделей и анимаций | `C:\Users\legen\Documents\Codex\2026-12-15\lkz\outputs`. Внутри есть `CharacterKit`, `GoblinKit`, `Wolf`, `Sword`, `SwordAuto`, `Dagger` и другие заготовки. Сначала проверь готовые работы пользователя. |
| Генерация и риг | Внутри `outputs\UnitPipeline` начни с `AGENT_RU.md`, для предметов см. `PROPS_RU.md`, для четвероногих — `QUADRUPED_RU.md`. Точка запуска — `Run.ps1`. В `tools` находятся обновлённые `pipeline.py`, `props.py`, `weapon.py`, `rig.py`, `quadruped.py` и граф `Pixal.API.json`. |
| ComfyUI и Pixal3D | `F:\Other\ComfyUI_windows_portable`. Запуск через `run_nvidia_gpu.bat`, Python для скриптов — `python_embeded\python.exe`. |
| Blender и Unity | `A:\Blender\blender.exe` и `F:\Coding\C#\Unity\6000.6.8f1\Editor\Unity.exe`. |

Скрипты проекта запускай из корня репозитория. В ссылках ниже есть команды и примеры параметров.

- [Персонажи и анимации](Characters/README.md) — исходники и скрипты `bake_motion.py`, `bake_vortex.py`, `encode_review.py` в [Tools/Characters](../Tools/Characters). Готовые Human, Goblin и Ember лежат в [CharacterKit](../Assets/CharacterKit/Resources), волк — в [Wolf](../Assets/Prototype/Resources/Wolf).
- [Предметы и мебель](Props/README.md) — [Tools/Props](../Tools/Props). В `Sheets` лежат листы референсов, в `Source` — исходные модели. `generate.py` вызывает локальный пайплайн, `pack.py` готовит модели в Blender, `archery.py` создаёт лук и стрелу. Игровые модели и карты — в [Atelier](../Assets/Prototype/Resources/Atelier), иконки — в [InventoryArt](../Assets/Prototype/Resources/InventoryArt).
- [Лагерь, сундуки и трофеи](RaidArt.md) — [Tools/RaidArt](../Tools/RaidArt). Входные изображения в `Reference`, модели в `Source`. Сначала запусти `prepare.py` без `--write` для сравнения. После проверки используй `pack.py` для упаковки.

Новые результаты генерации складывай отдельно в `Logs`. Сверь превью и `batch.json` до замены исходников. Сохраняй ручные правки пользователя и GUID существующих ассетов. После импорта проверь масштаб, материалы и анимации в Unity.

## Проверка перед сдачей

- Для игровых изменений запусти **Tools → Prototype → Validate rules, TCP and Play Mode**. Для каталога дополнительно запусти **Tools → Items → Validate Workshop**. Точки входа для Unity в пакетном режиме — `DungeonsNShops.PrototypeSmoke.RunPlay` и `Game.Items.Editor.WorkshopChecks.Run`. Тестам мастерской нужна папка `Docs/Items`.
- При изменении сборок и рантайм-зависимостей проверь Windows x64 Player. Если проект открыт в Unity, для параллельной проверки используй изолированную копию с актуальными Assets, Packages, ProjectSettings и Docs. Не запускай второй редактор на том же проекте.
- Проверь `git diff --check`, затем `git diff --cached --check` и `git status -sb`. Для правок только в документации проверь ссылки и актуальность упомянутых путей и команд.
