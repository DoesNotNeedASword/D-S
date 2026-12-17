# Предметы лавки и алхимия

[Витрина](Goods.jpg) · [Склад](Cargo.jpg) · [Касса](Checkout.jpg) · [Рюкзак](Inventory.png) · [Экипировка](../Characters/Guard.jpg) · [Видео из игры](../Characters/PlayMode.mp4)

![Модели с материалами из Unity](Gallery.jpg)

## Что попадает в игру

В `Assets/Prototype/Resources/Atelier` лежат 22 модели OBJ, их атласы в `Maps`, секция полки и два шейдера URP. Для запуска игры достаточно Unity 6000.6.8f1. Сборка не требует Blender, ComfyUI или доступа к сети.

| Группа | Модели |
|---|---|
| Лавка | Ящик, кассовый прилавок, верстак, бочка для утиля, стопка монет |
| Алхимия | Котёл, ступка, пестик, ложка, поднос, флакон |
| Сырьё | Травы, руда, огненное ядро |
| Снаряжение | Меч, двуручный клинок, щит, шлем, плащ, штаны, сапоги, капкан |

Один ящик используется на стеллаже, в руках и после броска. Столешница верстака даёт дополнительную модель полки с тем же материалом. В `AtelierModels.cs` кэшируются модели и материалы. `Enamel.shader` позволяет менять цвет жидкости или монет без копий текстур. Шлем, щит и оружие крепятся к напарнику. Надетая одежда по-прежнему использует скелет и модули [CharacterKit](../Characters/README.md).

[Сырьё на подносе](Workbench.png) · [Измельчение](Mortar.png) · [Варка](Brew.png)

`WorkbenchView` управляет физикой ингредиентов, пестика и ложки. `BrewSurface` передаёт в `Distillate.shader` состав смеси и положение ложки. Подсветка и движение жидкости локальны. На качество результата и сетевую симуляцию они не влияют.

## Как пересобрать предмет

В [Source](../../Tools/Props/Source) сохранены исходные GLB, обработанные файлы Blender со встроенными текстурами и отчёты JSON с габаритами, числом треугольников и SHA-256. Команды ниже выполняются из корня проекта. Для изменения масштаба, положения точки захвата или бюджета поправьте [catalog.json](../../Tools/Props/catalog.json) и запустите Blender 5.2.

```powershell
& 'A:/Blender/blender.exe' -b --factory-startup --disable-autoexec --python-exit-code 2 -P Tools/Props/pack.py -- CargoBox Workbench
```

Без имён после `--` пересобирается весь набор. Скрипт берёт проверенный GLB из `Logs/Props/<имя>`, если он там есть, иначе из `Source`. При обработке `Workbench` создаётся и полка. Повторная сборка перезаписывает соответствующие `.blend`, OBJ и карты. Для ручной доработки сохраните копию `.blend` и экспортируйте выбранную сетку в OBJ с UV, нормалями, осями −Z вперёд и Y вверх, без MTL.

## Как сгенерировать новую модель

1. Добавьте изображение в [Sheets](../../Tools/Props/Sheets) и строку в каталог. Поле `cell` задаёт левый верхний угол, ширину и высоту кадра в пикселях. `size` задаёт габариты в Unity по X, Y, Z. `pivot` задаёт высоту начала координат от низа в долях высоты. `rotation` применяется до нормализации в Blender. `target` задаёт бюджет одной сетки до дублирования парных предметов.
2. Если нужна новая геометрия, запустите [generate.py](../../Tools/Props/generate.py) с локальным UnitPipeline. Скрипт использует Pixal3D в режиме `draft`, отдельный локальный процесс ComfyUI, проверку GLB и кэш по содержимому листа и графа. Исходный UnitPipeline остаётся без изменений.
3. Проверьте `Logs/Props/<имя>/report.json`, выполните команду Blender с именем модели, сверьте размеры и ориентацию в сцене. При добавлении товара внесите его в игровой каталог, локализацию и `MedievalModels.ItemModel`. Для замены существующего товара сохраните имя ресурса и файл `.meta`.

```powershell
$comfy = 'F:/Other/ComfyUI_windows_portable'
$pipeline = Join-Path $HOME 'Documents/Codex/2026-12-15/lkz/outputs/UnitPipeline'
& "$comfy/python_embeded/python.exe" -B Tools/Props/generate.py $pipeline CargoBox --comfy $comfy
```

## Проверка в Unity и обновление иконок

При закрытом редакторе проекта запустите проверку. Она сама завершает Play Mode. Галерея и снимки лавки окажутся в `Logs/Props`. В отдельной тестовой игре для проверки композиции выставлены разные товары и подготовлена оплата тремя номиналами.

```powershell
$editor = 'F:/Coding/C#/Unity/6000.6.8f1/Editor/Unity.exe'
$env:CHARACTER_REVIEW = 'Props'
$argsUnity = @('-batchmode','-projectPath',('"{0}"' -f $PWD),'-executeMethod','DungeonsNShops.CharacterReview.Run','-logFile','Logs/PropsReview.log')
$review = Start-Process -FilePath $editor -ArgumentList $argsUnity -WindowStyle Hidden -Wait -PassThru
if ($review.ExitCode -ne 0 -or !(Select-String -Path Logs/PropsReview.log -SimpleMatch 'REVIEW PASSED Props' -Quiet)) { throw 'Проверьте Logs/PropsReview.log' }
Copy-Item -Path Logs/Props/Icons/*.png -Destination Assets/Prototype/Resources/InventoryArt
```

`PropReview` снимает 15 иконок 256 × 256 и два вертикальных варианта 128 × 256 для клинков в сетке. Прозрачность проверяется по кадрам с чёрным и белым фоном. После обновления иконок запустите **Tools → Prototype → Validate rules, TCP and Play Mode**. Проверка включает работу пестика, перенос отдельных ингредиентов, перемешивание, рюкзак, приседание и блок.

Для 22 разных моделей Unity показала 56 700 треугольников суммарно, от 1 150 у монет до 5 000 у котла. Секция полки добавляет 862 треугольника. Карты 1024 × 1024 в DXT1 с полным набором mip-уровней занимают расчётно 14,7 МиБ. Счётчик Unity `Profiler.GetRuntimeMemorySizeLong` в редакторе показал 29,8 МиБ на объекты текстур и 6,36 МиБ на сетки без полки. Эти числа относятся к ресурсам и не измеряют полную видеопамять процесса.
