using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Game.Items.Core
{
    /// <summary>Bounded input snapshot for untrusted streams and files shared with external tools.</summary>
    public static class ItemInput
    {
        /// <summary>Maximum input bytes, including compressed spreadsheets.</summary>
        public const int MaxBytes = 8 * 1024 * 1024;

        /// <summary>Copy at most the configured limit without relying on Length or seeking.</summary>
        public static byte[] Snapshot(Stream input, int limit = MaxBytes)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int n;
            while ((n = input.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + n > limit) throw new InvalidDataException("Источник превышает лимит байтов " + limit);
                buffer.Write(chunk, 0, n);
            }
            return buffer.ToArray();
        }
    }

    /// <summary>Scalar conversion shared by JSON and worksheet readers. Column names ignore case.</summary>
    public static class ItemFields
    {
        /// <summary>Convert one record with optional Stat.* columns using invariant culture.</summary>
        public static ItemDto Parse(IDictionary<string, string> fields)
        {
            string Get(string name) => fields.TryGetValue(name, out string value) ? value.Trim() : "";
            string Number(string name) => Get(name) == "" ? "0" : Get(name);
            T Named<T>(string name) where T : struct, Enum
            {
                string value = Get(name);
                if (Enum.TryParse(value, true, out T result) &&
                    string.Equals(Enum.GetName(typeof(T), result), value, StringComparison.OrdinalIgnoreCase)) return result;
                throw new FormatException(name + " — " + value);
            }

            if (!int.TryParse(Number("Price"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int price))
                throw new FormatException("Price — " + Get("Price"));
            if (!float.TryParse(Number("Weight"), NumberStyles.Float, CultureInfo.InvariantCulture, out float weight))
                throw new FormatException("Weight — " + Get("Weight"));
            var item = new ItemDto
            {
                Id = Get("Id"), NameKey = Get("NameKey"), Category = Named<ItemCategory>("Category"),
                Rarity = Named<ItemRarity>("Rarity"), Price = price, Weight = weight,
                IconKey = Get("IconKey"), ModelKey = Get("ModelKey"),
                Stackable = Get("Stackable").ToLowerInvariant() switch
                {
                    "true" or "1" => true,
                    "" or "false" or "0" => false,
                    _ => throw new FormatException("Stackable — " + Get("Stackable"))
                }
            };
            foreach (var field in fields)
                if (field.Key.StartsWith("Stat.", StringComparison.OrdinalIgnoreCase))
                    item.Stats.Add(new ItemStat { Key = field.Key.Substring(5).Trim(), Value = field.Value });
            return item;
        }
    }
}
