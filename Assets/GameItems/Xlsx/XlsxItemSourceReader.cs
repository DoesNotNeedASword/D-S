using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Game.Items.Core;

namespace Game.Items.Xlsx
{
    /// <summary>Reads Open XML workbooks in memory. No Excel installation, macros or external links.</summary>
    public sealed class XlsxItemSourceReader : IItemSourceReader
    {
        private const int PartLimit = 16 * 1024 * 1024;
        private readonly string sheetName;

        static XlsxItemSourceReader()
        {
            // Unity's .NET Standard reference set does not guarantee this optional assembly.
            // ZIP names and XML in a normal XLSX are Unicode and require no legacy code pages.
            var type = Type.GetType("System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages", false);
            if (type?.GetProperty("Instance")?.GetValue(null) is EncodingProvider provider)
                Encoding.RegisterProvider(provider);
        }

        /// <summary>Prefer the named sheet. Fall back to the first worksheet and report a warning.</summary>
        public XlsxItemSourceReader(string sheetName = "Items") => this.sheetName = sheetName?.Trim();

        /// <inheritdoc/>
        public ItemBatch Read(Stream source)
        {
            using var snapshot = new MemoryStream(ItemInput.Snapshot(source), false);
            using var archive = new ZipArchive(snapshot, ZipArchiveMode.Read, false, Encoding.UTF8);
            var batch = new ItemBatch();
            var book = Load(archive, "xl/workbook.xml");
            var links = Load(archive, "xl/_rels/workbook.xml.rels");
            var paths = links.Elements().Where(e => Attr(e, "TargetMode") != "External" &&
                Attr(e, "Type").EndsWith("/worksheet", StringComparison.Ordinal))
                .ToDictionary(e => Attr(e, "Id"), e => Attr(e, "Target"));
            var sheets = book.Descendants().Where(e => e.Name.LocalName == "sheet" && paths.ContainsKey(Attr(e, "id"))).ToList();
            var sheet = sheets.FirstOrDefault(e => string.Equals(Attr(e, "name"), sheetName, StringComparison.OrdinalIgnoreCase));
            if (sheet == null)
            {
                sheet = sheets.FirstOrDefault() ?? throw new InvalidDataException("Нет рабочих листов");
                batch.Warnings.Add($"Лист «{sheetName}» отсутствует. Выбран «{Attr(sheet, "name")}»");
            }
            string path = paths[Attr(sheet, "id")];
            path = path.StartsWith("/", StringComparison.Ordinal) ? path.Substring(1) : "xl/" + path;
            if (!path.StartsWith("xl/", StringComparison.Ordinal) || path.Contains("..") || path.Contains(":"))
                throw new InvalidDataException("Некорректная ссылка на лист");

            string[] shared = archive.GetEntry("xl/sharedStrings.xml") == null ? Array.Empty<string>() :
                Load(archive, "xl/sharedStrings.xml").Elements().Where(e => e.Name.LocalName == "si").Select(Text).ToArray();
            var table = Load(archive, path).Elements().FirstOrDefault(e => e.Name.LocalName == "sheetData")
                ?? throw new InvalidDataException("Отсутствует sheetData");
            Dictionary<int, string> headers = null;
            int line = 0;
            foreach (var row in table.Elements().Where(e => e.Name.LocalName == "row"))
            {
                if (!int.TryParse(Attr(row, "r"), NumberStyles.None, CultureInfo.InvariantCulture, out int index)) index = line + 1;
                line = index;
                try
                {
                    var cells = ReadCells(row, shared);
                    if (cells.Count == 0) continue;
                    if (headers == null)
                    {
                        headers = Headers(cells);
                        continue;
                    }
                    var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var cell in cells)
                        if (headers.TryGetValue(cell.Key, out var name)) values.Add(name, cell.Value);
                    if (values.TryGetValue("SchemaVersion", out string version) && version.Trim() != "1")
                        throw new InvalidDataException("Неподдерживаемая версия схемы " + version);
                    batch.Rows.Add(new ItemRow { Number = index, Item = ItemFields.Parse(values) });
                }
                catch (Exception ex) when (headers != null && !(ex is InvalidDataException))
                {
                    batch.Rows.Add(new ItemRow { Number = index, Error = ex.Message });
                }
            }
            if (headers == null) throw new InvalidDataException("Нет строки заголовков");
            return batch;
        }

        private static Dictionary<int, string> Headers(Dictionary<int, string> cells)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new Dictionary<int, string>();
            foreach (var pair in cells)
            {
                string name = pair.Value.Trim();
                if (!names.Add(name)) throw new InvalidDataException("Повтор столбца " + name);
                result.Add(pair.Key, name);
            }
            foreach (var required in new[] { "Id", "NameKey", "Category", "Rarity" })
                if (!names.Contains(required)) throw new InvalidDataException("Отсутствует столбец " + required);
            return result;
        }

        private static Dictionary<int, string> ReadCells(XElement row, string[] shared)
        {
            var cells = new Dictionary<int, string>();
            int column = 0;
            foreach (var cell in row.Elements().Where(e => e.Name.LocalName == "c"))
            {
                string address = Attr(cell, "r");
                if (address.Length == 0) column++;
                else
                {
                    column = 0;
                    foreach (char c in address.ToUpperInvariant())
                    {
                        if (c < 'A' || c > 'Z') break;
                        column = checked(column * 26 + c - 'A' + 1);
                    }
                    if (column < 1 || column > 16384) throw new FormatException("Неверный адрес " + address);
                }
                string raw = cell.Elements().FirstOrDefault(e => e.Name.LocalName == "v")?.Value;
                if (raw == null && cell.Elements().Any(e => e.Name.LocalName == "f"))
                    throw new FormatException("Нет сохранённого результата формулы " + address);
                string value = Attr(cell, "t") switch
                {
                    "s" => shared[int.Parse(raw, CultureInfo.InvariantCulture)],
                    "inlineStr" => Text(cell),
                    "e" => throw new FormatException("Ошибка Excel " + address + " " + raw),
                    _ => raw
                };
                if (!string.IsNullOrWhiteSpace(value)) cells.Add(column, value);
            }
            return cells;
        }

        private static string Attr(XElement element, string key) =>
            element.Attributes().FirstOrDefault(a => a.Name.LocalName == key)?.Value ?? "";

        private static string Text(XElement node) =>
            string.Concat(node.Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value));

        private static XElement Load(ZipArchive archive, string path)
        {
            var entry = archive.GetEntry(path) ?? throw new InvalidDataException("Нет части XLSX " + path);
            if (entry.Length > PartLimit) throw new InvalidDataException("Слишком большая часть XLSX");
            using var input = entry.Open();
            using var bounded = new MemoryStream(ItemInput.Snapshot(input, PartLimit), false);
            using var reader = XmlReader.Create(bounded, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = PartLimit
            });
            return XElement.Load(reader);
        }
    }
}
