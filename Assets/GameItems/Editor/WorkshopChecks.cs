using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Game.Items.Core;
using Game.Items.Unity;
using Game.Items.Xlsx;
using UnityEditor;
using UnityEngine;

namespace Game.Items.Editor
{
    /// <summary>Repeatable integration checks using isolated, temporary workshop assets.</summary>
    public static class WorkshopChecks
    {
        /// <summary>Batch entry point. Run with -executeMethod Game.Items.Editor.WorkshopChecks.Run.</summary>
        public static void Run()
        {
            if (!Application.isBatchMode) { Validate(); return; }
            try { Validate(); }
            catch (Exception ex) { Debug.LogException(ex); EditorApplication.Exit(1); return; }
            EditorApplication.Exit(0);
        }

        [MenuItem("Tools/Items/Validate Workshop")]
        private static void Validate()
        {
            string folder = "Assets/WorkshopTest_" + Guid.NewGuid().ToString("N");
            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                var pipeline = new ItemImportPipeline();
                CheckCatalogExamples(pipeline, folder);
                var json = new JsonItemSourceReader();
                var xlsx = new XlsxItemSourceReader("FallbackTest");
                var source = File.ReadAllText("Docs/Items/items.json");
                using var stream = Bytes(source);
                var batch = json.Read(stream);
                using var shared = new FileStream("Docs/Items/items.xlsx", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var workbook = new FileStream("Docs/Items/items.xlsx", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var sheet = xlsx.Read(workbook);
                Check(sheet.Warnings.Count == 1 && sheet.Rows.Count == 2 && sheet.Rows[0].Item.Weight == 1.25f &&
                    sheet.Rows[1].Item.Stackable && sheet.Rows[1].Item.Stats.Single(x => x.Key == "maxStack").Value == "30", "XLSX fallback, flags and weights");
                CheckBrokenRow(pipeline);
                ImportReport Import(ItemBatch input, bool preview = false) =>
                    pipeline.Run(input, new AssetDatabaseItemSink(folder), preview);
                var preview = Import(batch, true);
                Check(preview.Created == 2 && !AssetDatabase.IsValidFolder(folder), "preview — " + string.Join(" | ", preview.Errors));
                Check(Import(batch).Created == 2, "first import");
                string[] Ids() => AssetDatabase.FindAssets("t:ItemDefinition", new[] { folder });
                ItemDefinition Get(string id) => AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(id));
                string guid = Ids().Single(id => Get(id).Id == "bow.hunter");
                var bow = Get(guid);
                Check(bow.Icon && bow.Model && bow.TryGetStat("damage", out string damage) && damage == "21", "asset references and stats");
                string path = AssetDatabase.GetAssetPath(bow);
                Check(AssetDatabase.RenameAsset(path, "RenamedBow") == "", "rename");
                sheet.Rows[0].Item.Price = 101;
                sheet.Rows[0].Item.Id = "BOW.HUNTER";
                sheet.Rows[0].Item.IconKey = "Assets/Prototype/Resources/InventoryArt/19.png";
                var update = Import(sheet);
                Check(update.Updated == 2 && Ids().Length == 2 && Get(guid).Price == 101 && Get(guid).Icon, "idempotent GUID update");
                var bad = new ItemBatch();
                ItemDto Add(string id)
                {
                    var item = batch.Rows[0].Item.Copy();
                    item.Id = id;
                    bad.Rows.Add(new ItemRow { Item = item, Number = bad.Rows.Count + 1 });
                    return item;
                }
                Add("  ");
                Add("empty_key").NameKey = "";
                Add("bad_category").Category = (ItemCategory)333;
                Add("bad_rarity").Rarity = (ItemRarity)999;
                Add("bad_icon").IconKey = "Atelier/Bow";
                Add("bad_model").ModelKey = "Assets/missing.prefab";
                Add("bow.hunter").Price = 55;
                Add("BOW.HUNTER").Price = 64;
                Add("../a:b");
                Add("../a?b");
                var result = Import(bad);
                Check(result.Skipped == 7 && result.Created == 2 && result.Updated == 1 && Get(guid).Price == 55 &&
                    Ids().Length == 4 && Ids().All(id => AssetDatabase.GUIDToAssetPath(id).StartsWith(folder + "/")),
                    "partial import and path safety — " + string.Join(" | ", result.Errors));
                using var runtime = new ItemRegistry();
                var sink = new RuntimeItemSink(runtime, new ItemAssetResolver(
                    key => key == "fail" ? throw new IOException("provider") : Resources.Load<Texture2D>(key),
                    Resources.Load<GameObject>, key => key == "fail" || key.StartsWith("InventoryArt/") || key.StartsWith("Atelier/")));
                var first = pipeline.Run(batch, sink, false);
                Check(first.Created == 2 && runtime.Count == 2 && runtime.TryGet("BOW.HUNTER", out var loaded)
                    && loaded.Price == 36 && loaded.Model, "runtime keys — " + string.Join(" | ", first.Errors));
                batch.Rows[0].Item.IconKey = "fail";
                batch.Rows[1].Item.Price = 4;
                var second = pipeline.Run(batch, sink, false);
                Check(second.Skipped == 1 && second.Updated == 1 && runtime.TryGet("ammo.arrow", out var arrow)
                    && arrow.Price == 4 && runtime.TryGet("bow.hunter", out var same) && same.Price == 36, "isolated provider failure");
                ImportReport Raw(string text)
                {
                    using var bytes = Bytes(text);
                    return pipeline.Run(json, bytes, sink, false);
                }
                const string valid = "{\"Id\":\"x\",\"Category\":\"Misc\",\"Rarity\":\"Rare\",\"NameKey\":\"item.herb\"}";
                var array = Raw("[null," + valid.Replace("Rare", "12") + "," + valid + "]");
                Check(array.Created == 1 && array.Skipped == 2, "array and row errors — " + string.Join(" | ", array.Errors));
                Check(Raw(source.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 12")).Errors.Count > 0, "unknown version");
                Check(Raw("[" + valid + ",").Errors.Count > 0, "broken source");
                Debug.Log("ITEM WORKSHOP PASSED: JSON, XLSX, shared access, preview, AssetDatabase upsert, GUID, path safety, runtime, isolated errors");
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
                if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            }
        }

        private static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text), false);

        private static void CheckCatalogExamples(ItemImportPipeline pipeline, string folder)
        {
            using var json = File.OpenRead("Docs/Items/catalog.json");
            using var book = File.OpenRead("Docs/Items/catalog.xlsx");
            var source = new JsonItemSourceReader().Read(json);
            var sheet = new XlsxItemSourceReader().Read(book);
            foreach (var batch in new[] { source, sheet })
            {
                var report = pipeline.Run(batch, new AssetDatabaseItemSink(folder));
                Check(report.Created == 25 && report.Skipped == 0, "stock catalog — " + string.Join(" | ", report.Errors));
            }
            foreach (var row in source.Rows)
            {
                var a = row.Item;
                var b = sheet.Rows.Single(r => r.Item.Id == a.Id).Item;
                Check(b.NameKey == "item." + b.Id && b.NameKey == a.NameKey && b.Price == a.Price &&
                    b.Weight == a.Weight && b.Stackable == a.Stackable && b.Rarity == a.Rarity &&
                    b.Category == a.Category && b.ModelKey == a.ModelKey && b.IconKey == a.IconKey &&
                    b.Stats.Count == a.Stats.Count && a.Stats.All(stat =>
                        b.Stats.Any(other => other.Key == stat.Key && other.Value == stat.Value)), "catalog parity " + a.Id);
            }
        }

        private static void CheckBrokenRow(ItemImportPipeline pipeline)
        {
            // Edit an in-memory copy only. Preserve the valid row after a bad numeric cell.
            using var copy = new MemoryStream();
            using (var file = File.OpenRead("Docs/Items/items.xlsx")) file.CopyTo(copy);
            copy.Position = 0;
            using (var zip = new ZipArchive(copy, ZipArchiveMode.Update, true))
            {
                var entry = zip.GetEntry("xl/worksheets/sheet1.xml");
                XDocument doc;
                using (var input = entry.Open()) doc = XDocument.Load(input);
                var cell = doc.Descendants().Single(e => (string)e.Attribute("r") == "F2");
                cell.Elements().Single().Value = "1,25";
                using var output = entry.Open();
                output.SetLength(0);
                doc.Save(output);
            }
            copy.Position = 0;
            using var registry = new ItemRegistry();
            var sink = new RuntimeItemSink(registry, new ItemAssetResolver(Resources.Load<Texture2D>,
                Resources.Load<GameObject>, key => key == "InventoryArt/24" || key == "Atelier/Arrow"));
            var result = pipeline.Run(new XlsxItemSourceReader(), copy, sink, false);
            Check(result.Skipped == 1 && result.Errors.Single().Contains("Weight") &&
                result.Created == 1 && registry.TryGet("ammo.arrow", out _), "bad XLSX number and subsequent valid row");
        }

        private static void Check(bool value, string context)
        {
            if (!value) throw new InvalidOperationException("Workshop — " + context);
        }
    }
}
