using System;
using System.IO;
using Game.Items.Core;
using Game.Items.Unity;
using Game.Items.Xlsx;
using UnityEditor;
using UnityEngine;

namespace Game.Items.Editor
{
    /// <summary>Manual authoring and preview-first batch import for the selected destination folder.</summary>
    public sealed class ItemWorkshopWindow : EditorWindow
    {
        [SerializeField] private string folder = AssetDatabaseItemSink.DefaultFolder;
        [SerializeField] private string sheet = "Items";
        [SerializeField] private ItemDto form = new();
        [SerializeField] private ItemDefinition selected;
        private ImportReport report;
        private ItemBatch pending;
        private string origin;
        private Vector2 scroll;
        private string status;
        private int page;
        private const int PageSize = 12;

        [MenuItem("Tools/Items/Item Workshop")]
        private static void Open()
        {
            var window = GetWindow<ItemWorkshopWindow>("Мастерская предметов");
            window.minSize = new Vector2(450, 440);
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUI.BeginChangeCheck();
            folder = EditorGUILayout.TextField("Папка каталога", folder);
            sheet = EditorGUILayout.TextField("Лист XLSX", sheet);
            if (EditorGUI.EndChangeCheck()) Clear();
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Массовый импорт", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Открыть JSON…")) Preview("json", new JsonItemSourceReader());
                if (GUILayout.Button("Открыть XLSX…")) Preview("xlsx", new XlsxItemSourceReader(sheet));
            }
            if (pending != null)
            {
                EditorGUILayout.HelpBox(origin + " · Будут записаны только прошедшие проверку строки.", MessageType.Info);
                DrawPreview();
                using (new EditorGUI.DisabledScope(report == null || report.Accepted.Count == 0))
                    if (GUILayout.Button("Импортировать проверенные строки"))
                    {
                        var batch = pending;
                        pending = null;
                        Run(batch, false);
                    }
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Один предмет", EditorStyles.boldLabel);
            var picked = (ItemDefinition)EditorGUILayout.ObjectField("Загрузить ассет", selected, typeof(ItemDefinition), false);
            if (picked != selected)
            {
                Clear();
                selected = picked;
                form = picked ? picked.Export() : new ItemDto();
                if (picked) folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(picked)).Replace('\\', '/');
            }
            EditorGUI.BeginChangeCheck();
            string previousId = form.Id;
            using (new EditorGUI.DisabledScope(selected != null))
                form.Id = EditorGUILayout.TextField("Id", form.Id ?? "");
            if (previousId != form.Id && (string.IsNullOrWhiteSpace(form.NameKey) || form.NameKey == "item." + previousId))
                form.NameKey = "item." + form.Id.Trim();
            form.NameKey = EditorGUILayout.TextField("Ключ названия", form.NameKey ?? "");
            form.Category = (ItemCategory)EditorGUILayout.EnumPopup("Категория", form.Category);
            form.Rarity = (ItemRarity)EditorGUILayout.EnumPopup("Редкость", form.Rarity);
            form.Price = EditorGUILayout.IntField("Цена, медь", form.Price);
            form.Weight = EditorGUILayout.FloatField("Вес", form.Weight);
            form.Stackable = EditorGUILayout.Toggle("В стопку", form.Stackable);
            form.IconKey = EditorGUILayout.TextField("Иконка", form.IconKey ?? "");
            form.ModelKey = EditorGUILayout.TextField("Модель", form.ModelKey ?? "");
            EditorGUILayout.LabelField("Ключ Resources без расширения или путь Assets/…", EditorStyles.miniLabel);
            form.Stats ??= new();
            for (int i = 0; i < form.Stats.Count; i++)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                var stat = form.Stats[i] ??= new ItemStat();
                stat.Key = EditorGUILayout.TextField(stat.Key ?? "");
                stat.Value = EditorGUILayout.TextField(stat.Value ?? "");
                if (GUILayout.Button("−", GUILayout.Width(28))) form.Stats.RemoveAt(i--);
            }
            if (GUILayout.Button("+ Параметр")) form.Stats.Add(new ItemStat());
            if (EditorGUI.EndChangeCheck() && pending == null) Clear();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Новый")) { selected = null; form = new ItemDto(); Clear(); }
                if (GUILayout.Button("Проверить")) Manual(true);
                if (GUILayout.Button("Создать / обновить")) Manual(false);
            }
            DrawReport();
            EditorGUILayout.EndScrollView();
        }

        private void Clear() { pending = null; report = null; status = null; page = 0; }

        private void DrawPreview()
        {
            int count = pending.Rows.Count;
            if (count == 0) return;
            int last = (count - 1) / PageSize;
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(page == 0))
                    if (GUILayout.Button("‹", GUILayout.Width(32))) page--;
                GUILayout.Label($"Страница {page + 1} из {last + 1}    ·    Строк {count}");
                using (new EditorGUI.DisabledScope(page >= last))
                    if (GUILayout.Button("›", GUILayout.Width(32))) page++;
            }
            for (int i = page * PageSize; i < Math.Min(count, (page + 1) * PageSize); i++)
            {
                var row = pending.Rows[i];
                var item = row.Item;
                if (item == null) { EditorGUILayout.LabelField($"#{row.Number}  {row.Error}"); continue; }
                var details = new System.Text.StringBuilder(item.NameKey)
                    .Append("  ·  ").Append(item.IconKey).Append("  ·  ").Append(item.ModelKey);
                foreach (var stat in item.Stats) details.AppendLine().Append(stat.Key).Append(" = ").Append(stat.Value);
                string summary = $"#{row.Number}   {item.Id}   ·   {item.Category} / {item.Rarity}   ·   {item.Price} м   ·   {item.Weight} кг";
                EditorGUILayout.LabelField(new GUIContent(summary, details.ToString()), EditorStyles.wordWrappedLabel);
            }
        }

        private void Manual(bool preview)
        {
            Clear();
            var batch = new ItemBatch();
            batch.Rows.Add(new ItemRow { Number = 1, Item = form });
            Run(batch, preview);
        }

        private void Preview(string extension, IItemSourceReader reader)
        {
            string path = EditorUtility.OpenFilePanel("Импорт предметов", "", extension);
            if (string.IsNullOrEmpty(path)) return;
            Clear();
            try
            {
                // Freeze the preview, including when Excel keeps the original open.
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                pending = reader.Read(stream);
                origin = Path.GetFileName(path);
                Run(pending, true);
            }
            catch (Exception ex) { status = ex.Message; }
        }

        private void Run(ItemBatch batch, bool preview)
        {
            try { report = new ItemImportPipeline().Run(batch, new AssetDatabaseItemSink(folder), preview); }
            catch (Exception ex) { report = null; status = ex.Message; }
        }

        private void DrawReport()
        {
            if (status != null) EditorGUILayout.HelpBox(status, MessageType.Error);
            if (report == null) return;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(report.Preview ? "Предпросмотр" : "Результат", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Создание {report.Created}    Обновление {report.Updated}    Пропуск {report.Skipped}");
            foreach (string warning in report.Warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
            for (int i = 0; i < Math.Min(30, report.Errors.Count); i++) EditorGUILayout.HelpBox(report.Errors[i], MessageType.Error);
            if (report.Errors.Count > 30) EditorGUILayout.LabelField("… ещё " + (report.Errors.Count - 30));
            if (pending == null)
                for (int i = 0; i < Math.Min(50, report.Accepted.Count); i++) EditorGUILayout.LabelField(report.Accepted[i]);
            if (GUILayout.Button("Скопировать полный отчёт"))
                EditorGUIUtility.systemCopyBuffer = string.Join("\n", report.Warnings) + "\n" +
                    string.Join("\n", report.Errors) + "\n" + string.Join("\n", report.Accepted);
        }
    }
}
