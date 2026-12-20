using System;
using System.Collections.Generic;
using System.IO;

namespace Game.Items.Core
{
    /// <summary>Default schema rules, shared by manual input, JSON and spreadsheets.</summary>
    public sealed class ItemValidator : IItemValidator
    {
        /// <inheritdoc/>
        public IEnumerable<string> Errors(ItemDto item)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || item.Id.Length > 128) yield return "Id должен содержать 1–128 символов";
            if (string.IsNullOrWhiteSpace(item.NameKey)) yield return "Отсутствует NameKey";
            if (!Enum.IsDefined(typeof(ItemCategory), item.Category)) yield return "Неизвестная категория";
            if (!Enum.IsDefined(typeof(ItemRarity), item.Rarity)) yield return "Неизвестная редкость";
            if (item.Price < 0) yield return "Отрицательная цена";
            if (item.Weight < 0 || float.IsNaN(item.Weight) || float.IsInfinity(item.Weight)) yield return "Недопустимый вес";
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var stat in item.Stats)
            {
                if (stat == null || string.IsNullOrWhiteSpace(stat.Key) || stat.Value == null)
                    yield return "Пустой параметр Stats";
                else if (!keys.Add(stat.Key.Trim())) yield return "Повтор параметра " + stat.Key;
            }
        }
    }

    /// <summary>Two-phase batch importer. A fatal parse error cannot leave partial writes.</summary>
    public sealed class ItemImportPipeline
    {
        private readonly IItemValidator validator;

        /// <summary>Use the schema validator unless a custom policy is supplied.</summary>
        public ItemImportPipeline(IItemValidator validator = null) => this.validator = validator ?? new ItemValidator();

        /// <summary>Decode a complete source. The caller controls stream access and lifetime.</summary>
        public ImportReport Run(IItemSourceReader reader, Stream source, IItemSink sink, bool preview = true)
        {
            ItemBatch batch;
            try { batch = reader.Read(source); }
            catch (Exception ex)
            {
                var failed = new ImportReport { Preview = preview };
                failed.Errors.Add("Ошибка источника — " + ex.Message);
                return failed;
            }
            return Run(batch, sink, preview);
        }

        /// <summary>Validate every row before applying. First valid occurrence of each Id wins.</summary>
        public ImportReport Run(ItemBatch batch, IItemSink sink, bool preview = true)
        {
            var report = new ImportReport { Preview = preview };
            report.Warnings.AddRange(batch.Warnings);
            if (batch.Version != ItemBatch.CurrentVersion)
            {
                report.Errors.Add("Неподдерживаемая версия схемы " + batch.Version);
                report.Skipped = batch.Rows.Count;
                return report;
            }
            if (batch.Rows.Count == 0) report.Warnings.Add("Источник не содержит предметов");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var changes = new List<(string label, ItemChange change)>();
            foreach (var row in batch.Rows)
            {
                string label = $"#{row.Number} {row.Item?.Id}";
                try
                {
                    if (row.Error != null || row.Item == null) throw new FormatException(row.Error ?? "Пустая строка");
                    var item = row.Item.Copy();
                    item.Id = item.Id?.Trim();
                    item.NameKey = item.NameKey?.Trim();
                    item.IconKey = item.IconKey?.Trim() ?? "";
                    item.ModelKey = item.ModelKey?.Trim() ?? "";
                    string errors = string.Join(", ", validator.Errors(item));
                    if (errors.Length > 0) throw new FormatException(errors);
                    if (seen.Contains(item.Id)) throw new FormatException("Повтор Id");
                    var change = sink.Prepare(item) ?? throw new InvalidOperationException("Нет плана записи");
                    seen.Add(item.Id);
                    changes.Add((label, change));
                }
                catch (Exception ex) { Reject(label, ex); }
            }
            foreach (var entry in changes)
            {
                try
                {
                    if (!preview) entry.change.Apply();
                    if (entry.change.Exists) report.Updated++;
                    else report.Created++;
                    report.Accepted.Add(entry.label);
                }
                catch (Exception ex) { Reject(entry.label, ex); }
            }
            if (!preview && report.Accepted.Count != 0)
            {
                try { sink.Flush(); }
                catch (Exception ex) { report.Errors.Add("Сохранение не подтверждено — " + ex.Message); }
            }
            return report;

            void Reject(string label, Exception error)
            {
                report.Skipped++;
                report.Errors.Add(label + " — " + error.Message);
            }
        }
    }
}
