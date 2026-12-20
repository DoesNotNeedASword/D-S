# Подземелья · волк, лагерь и трофеи

![Повторный импорт игровых OBJ в Blender](../Tools/RaidArt/Preview.jpg)

Верхний ряд показывает шатёр, палатку и сундук. Внизу слева направо видны клык, посох, дубина, меч и кинжал. Масштаб на этом рендере подобран для сравнения деталей. Игровые размеры в метрах и точки хвата перечислены в [models.json](../Tools/RaidArt/models.json).

| Ресурс | Треугольники | Источник |
|---|---:|---|
| Волк | 12 000 | [Wolf/12000, 31 кость](../Tools/RaidArt/Source/Wolf.blend) |
| Большой шатёр | 4 596 | [GoblinHut](../Tools/RaidArt/Source/GoblinHut.blend), 3 × 3 м |
| Палатка | 4 592 | [GoblinTent](../Tools/RaidArt/Source/GoblinTent.blend), 2 × 2 м |
| Сундук | 4 592 | [GoblinChest](../Tools/RaidArt/Source/GoblinChest.blend), 1 × 0,65 м |
| Меч | 2 000 | [SwordAuto](../Tools/RaidArt/Source/Longsword.blend) с обмоткой с обеих сторон |
| Кинжал | 2 000 | [Dagger](../Tools/RaidArt/Source/Dagger.blend) |
| Дубина, посох и клык | 1 046, 1 740 и 66 | [GoblinKit](../Tools/Characters/Goblin/GoblinKit.blend), сетки Hunter_Club, Shaman_Staff и центральный зуб из Hunter_Fangs |

## Подготовка материалов

Для обычной игры достаточно готовых ресурсов из проекта. [Исходные файлы](../Tools/RaidArt/Source) содержат упакованные текстуры и отчёты UnitPipeline. Для лагеря сохранены также исходные GLB до упрощения. Восемь статических моделей в сумме занимают 20 632 треугольника. У зданий и сундука точка привязки расположена на полу, лицевая сторона направлена по +Z. У оружия сдвиг относительно кисти задан в `MedievalModels.Grip`. Старая запись меча исключена из каталога `Tools/Props`, чтобы сборка товаров не затёрла новый меч.

Команды запускаются из корня проекта. Первая сверяет SHA-256 изображений и сырых сеток лагеря. Вторая повторно импортирует OBJ, проверяет замкнутость, отсутствие вырожденных граней, нормали, UV, размеры, текстуры, а также скелет и три действия волка. Третья пересобирает статические модели из локальных файлов Blender, когда исходники менялись.

```powershell
$python = 'F:/Other/ComfyUI_windows_portable/python_embeded/python.exe'
$blender = 'A:/Blender/blender.exe'
& $python -B Tools/RaidArt/prepare.py
& $blender -b --factory-startup --disable-autoexec --python-exit-code 2 -P Tools/RaidArt/pack.py -- --check
& $blender -b --factory-startup --disable-autoexec --python-exit-code 2 -P Tools/RaidArt/pack.py --
```

Для одного предмета после `--` укажите имя из таблицы ресурсов, например `GoblinChest`. Только полная пересборка обновляет общий `models.json`. После неё повторите проверку и [обновите иконки](Props/README.md).

## Как повторить генерацию лагеря

В папке [Reference](../Tools/RaidArt/Reference) лежат три исходных изображения из пользовательских референсов. Для них использован обновлённый UnitPipeline с Pixal3D в режиме draft, профиль Static, seed 42 и цель 4 600 треугольников. Все три задания завершились с PASS. Последующая обработка в Blender выравнивает стойки и исправляет общие рёбра у слипшихся граней, поэтому финальные числа отличаются от отчётов генератора.

```powershell
$outputs = Join-Path $HOME 'Documents/Codex/2026-12-15/lkz/outputs'
& "$outputs/UnitPipeline/Run.ps1" -InputFolder Tools/RaidArt/Reference -Profile Static -Triangles 4600 -Quality draft -OutputRoot (Join-Path $PWD 'Logs/RaidArt/Runs') -StartComfy
$batch = (Get-ChildItem 'Logs/RaidArt/Runs/*/batch.json' | Sort-Object LastWriteTime -Descending | Select-Object -First 1).Directory.FullName
& $python -B Tools/RaidArt/prepare.py --batch $batch --outputs $outputs --write
```

Сначала проверьте `batch.json` и превью. Ключ `--write` заменяет локальные исходники указанными результатами. Без него скрипт только сравнивает файлы. Параметр `--outputs` нужен для загрузки готовых Wolf/12000, SwordAuto, Dagger и сверки исходных PNG и GLB из UnitPipeline/examples. Его можно опустить, когда меняется только лагерь. Для нового результата генерации повторно проверьте поворот входов и опору стоек.

## Волк в Unity

Пункт **Tools → Prototype → Import wolf motion** запускает [WolfImport.Prepare](../Assets/Prototype/Editor/WolfImport.cs) для FBX из `Assets/Prototype/Resources/Wolf/Art`. Импортёр сохраняет материал URP, префаб Base и три клипа Generic с частотой 30 кадров/с. Idle длится 80 кадров, Stride 32, Attack 30. Движение рассчитывается по пройденному расстоянию. В [отчёте](../Tools/RaidArt/Source/Wolf.json) длина цикла равна 0,5453 м для модели высотой около метра. На пике выпада (47 % клипа) воспроизведение синхронизируется с игровой атакой. Урон определяет хост. В этой версии при укусе челюсть остаётся закрытой.

Команда импорта нужна после замены FBX или его атласа. Для других материалов используйте [общий порядок работы с персонажами](Characters/README.md).
