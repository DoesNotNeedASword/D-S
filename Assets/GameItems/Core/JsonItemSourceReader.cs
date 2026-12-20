using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Xml.Linq;

namespace Game.Items.Core
{
    /// <summary>Reads a UTF JSON array (v1) or a schemaVersion/items object. No Unity dependencies.</summary>
    public sealed class JsonItemSourceReader : IItemSourceReader
    {
        /// <inheritdoc/>
        public ItemBatch Read(Stream source)
        {
            var bytes = ItemInput.Snapshot(source);
            int start = bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191 ? 3 : 0;
            using var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, start, bytes.Length - start,
                new XmlDictionaryReaderQuotas { MaxDepth = 12, MaxStringContentLength = 65536, MaxArrayLength = 100000 });
            var root = XDocument.Load(reader).Root;
            var batch = new ItemBatch();
            XElement array = root;
            if (TypeOf(root) == "object")
            {
                var version = Member(root, "schemaVersion");
                batch.Version = int.Parse(version?.Value ?? "1", CultureInfo.InvariantCulture);
                array = Member(root, "items");
            }
            if (TypeOf(array) != "array") throw new InvalidDataException("Ожидается массив items");
            foreach (var element in array.Elements())
            {
                var row = new ItemRow { Number = batch.Rows.Count + 1 };
                try
                {
                    if (TypeOf(element) != "object") throw new FormatException("Ожидается объект");
                    var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var field in element.Elements())
                    {
                        string name = NameOf(field);
                        if (name.Equals("Stats", StringComparison.OrdinalIgnoreCase))
                        {
                            if (TypeOf(field) != "object") throw new FormatException("Stats должен быть объектом");
                            foreach (var stat in field.Elements()) fields.Add("Stat." + NameOf(stat), Scalar(stat));
                        }
                        else fields.Add(name, Scalar(field));
                    }
                    row.Item = ItemFields.Parse(fields);
                }
                catch (Exception ex) { row.Error = ex.Message; }
                batch.Rows.Add(row);
            }
            return batch;
        }

        private static string TypeOf(XElement element) => (string)element?.Attribute("type");
        private static string NameOf(XElement element) => (string)element.Attribute("item") ?? element.Name.LocalName;
        private static string Scalar(XElement field) => TypeOf(field) is "string" or "number" or "boolean"
            ? field.Value : throw new FormatException("Ожидается скаляр " + NameOf(field));

        private static XElement Member(XElement element, string name)
        {
            XElement value = null;
            foreach (var child in element.Elements())
                if (name.Equals(NameOf(child), StringComparison.OrdinalIgnoreCase))
                {
                    if (value != null) throw new FormatException("Повтор поля " + name);
                    value = child;
                }
            return value;
        }
    }
}
