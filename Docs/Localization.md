# Тексты и переводы

Встроенные русские и английские тексты лежат в [PrototypeStrings.json](../Assets/Prototype/Resources/PrototypeStrings.json) и [MarketStrings.json](../Assets/Prototype/Resources/MarketStrings.json). Для правки в проекте меняйте значения `ru` и `en`, оставляя ключи и параметры вида `{0}` на месте.

## Правка без пересборки

Создайте папку `%USERPROFILE%\AppData\LocalLow\DefaultCompany\DungeonsNShops\Localization` и сохраните в ней файл `prices.json` в UTF-8.

```json
{
  "code": "ru",
  "entries": [
    { "key": "price.edit", "text": "Изменить цену" },
    { "key": "price.suggest", "text": "Советуем {0}" }
  ]
}
```

Перезапустите игру или Play Mode. Новый код языка, например `de`, добавит вариант в переключатель языка в настройках. Укажите собственное название языка через ключ `settings.locale`. Пропущенные строки нового языка берутся из английского словаря. Проверьте, что шрифт поддерживает выбранный алфавит и подписи помещаются в интерфейсе.

Сначала читаются встроенные таблицы, затем файлы из `Assets/StreamingAssets/Localization` (в Windows-сборке `*_Data/StreamingAssets/Localization`), последними из `Application.persistentDataPath/Localization`. Внутри папки файлы читаются по имени. При совпадении ключей применяется последнее значение. Переводы локальны для каждого игрока.
