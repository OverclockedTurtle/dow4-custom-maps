using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DoW4CustomMaps
{
    /// <summary>
    /// A scripted mission kept as changes to one of the game's own missions, so that a download holds nothing of the game: patch.json
    /// names the mission it starts from (its canvas) and is applied to the player's own copy at startup. Made by dow4-campaign's
    /// tools/mission_patch.py, which also describes the format:
    ///   {"=": value} our value; {"o": {key: node}, "-": [keys]} an object with keys changed, added at the end or removed;
    ///   {"l": [n, [from, to], {"@": n, "p": node}, {"=": value}]} a list of canvas entries, changed entries and our own.
    /// No game types here: tools/missioncheck runs the same code offline.
    /// </summary>
    internal sealed class MissionPatch
    {
        internal static readonly string[] Parts = { "scenario", "battlefield", "battleplan" };
        internal string Canvas, Expect;
        readonly Dictionary<string, JsonElement> _parts = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        internal static MissionPatch Parse(string text)
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var p = new MissionPatch { Canvas = root.GetProperty("canvas").GetString() };
            p.Expect = root.TryGetProperty("expect", out var e) ? e.GetString() : null;
            foreach (var part in Parts)
            {
                p._parts[part] = root.GetProperty(part).Clone();
            }

            return p;
        }

        /// <summary>The mission's three configs, in the order of Parts, from the canvas' three in the same order.</summary>
        internal string[] Apply(string[] canvas)
        {
            var result = new string[Parts.Length];
            for (var i = 0; i < Parts.Length; i++)
            {
                result[i] = MapBuilder.ToJson(Node(JsonNode.Parse(MapBuilder.Clean(canvas[i]), null, MapBuilder.DocOptions), _parts[Parts[i]], Parts[i]));
            }

            return result;
        }

        static JsonNode Copy(JsonNode n) => n == null ? null : JsonNode.Parse(n.ToJsonString());

        static JsonNode Literal(JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : JsonNode.Parse(e.GetRawText());

        static JsonNode Node(JsonNode from, JsonElement p, string where)
        {
            if (p.ValueKind == JsonValueKind.Null)
            {
                return Copy(from);
            }

            if (p.TryGetProperty("=", out var own))
            {
                return Literal(own);
            }

            if (p.TryGetProperty("o", out var changes))
            {
                var source = from as JsonObject ?? throw new RecipeException(where + " is not an object in this version of the game");
                var gone = new HashSet<string>(StringComparer.Ordinal);
                if (p.TryGetProperty("-", out var minus))
                {
                    foreach (var k in minus.EnumerateArray())
                    {
                        gone.Add(k.GetString());
                    }
                }

                var made = new JsonObject();
                foreach (var kv in source)
                {
                    if (!gone.Contains(kv.Key))
                    {
                        made[kv.Key] = changes.TryGetProperty(kv.Key, out var c) ? Node(kv.Value, c, where + "." + kv.Key) : Copy(kv.Value);
                    }
                }

                foreach (var c in changes.EnumerateObject())
                {
                    if (!source.ContainsKey(c.Name))
                    {
                        made[c.Name] = Literal(c.Value.GetProperty("="));
                    }
                }

                return made;
            }

            var list = from as JsonArray ?? throw new RecipeException(where + " is not a list in this version of the game");
            var outList = new JsonArray();
            foreach (var x in p.GetProperty("l").EnumerateArray())
            {
                if (x.ValueKind == JsonValueKind.Number)
                {
                    outList.Add(Copy(At(list, x.GetInt32(), where)));
                }
                else if (x.ValueKind == JsonValueKind.Array)
                {
                    for (int i = x[0].GetInt32(), end = x[1].GetInt32(); i <= end; i++)
                    {
                        outList.Add(Copy(At(list, i, where)));
                    }
                }
                else if (x.TryGetProperty("=", out var ours))
                {
                    outList.Add(Literal(ours));
                }
                else
                {
                    var n = x.GetProperty("@").GetInt32();
                    outList.Add(Node(At(list, n, where), x.GetProperty("p"), where + "[" + n + "]"));
                }
            }

            return outList;
        }

        static JsonNode At(JsonArray list, int i, string where) => i >= 0 && i < list.Count ? list[i]
            : throw new RecipeException(where + " has no entry " + i + " in this version of the game");
    }
}
