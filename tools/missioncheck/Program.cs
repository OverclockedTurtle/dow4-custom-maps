using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace DoW4CustomMaps
{
    static class Program
    {
        static bool Diff(JsonNode a, JsonNode b, string at)
        {
            if (a is JsonObject x && b is JsonObject y)
            {
                var ka = string.Join(",", x.Select(k => k.Key));
                var kb = string.Join(",", y.Select(k => k.Key));
                if (ka != kb)
                {
                    Console.WriteLine("  " + at + ": keys " + ka + " | " + kb);
                    return true;
                }

                return x.ToList().Any(k => Diff(k.Value, y[k.Key], at + "." + k.Key));
            }

            if (a is JsonArray p && b is JsonArray q)
            {
                if (p.Count != q.Count)
                {
                    Console.WriteLine("  " + at + ": " + p.Count + " | " + q.Count);
                    return true;
                }

                return Enumerable.Range(0, p.Count).Any(i => Diff(p[i], q[i], at + "[" + i + "]"));
            }

            // 1e-06 and 1E-06 are one number written by two programs
            var text = a?.ToJsonString();
            if (string.Equals(text, b?.ToJsonString(), text != null && text[0] != '"' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                return false;
            }

            Console.WriteLine("  " + at + ": " + a?.ToJsonString() + " | " + b?.ToJsonString());
            return true;
        }

        // missioncheck <dump folder> <patches folder> <compiled missions folder>
        static int Main(string[] a)
        {
            var bad = 0;
            foreach (var dir in Directory.GetDirectories(a[1]).OrderBy(d => d, StringComparer.Ordinal))
            {
                var file = Path.Combine(dir, "patch.json");
                var p = MissionPatch.Parse(File.ReadAllText(file));
                var canvas = new[] { "scenarios", "battlefields", "battleplans" }.Select(k => File.ReadAllText(Path.Combine(a[0], k, p.Canvas + ".json"))).ToArray();
                var full = MissionPatch.Parts.Select(k => File.ReadAllText(Path.Combine(a[2], Path.GetFileName(dir), k + ".json"))).ToArray();
                var made = p.Apply(canvas);
                var ok = true;
                for (var i = 0; i < made.Length; i++)
                {
                    ok &= !Diff(JsonNode.Parse(full[i]), JsonNode.Parse(made[i]), MissionPatch.Parts[i]);
                }

                bad += ok ? 0 : 1;

                var o = JsonNode.Parse(File.ReadAllText(file)).AsObject();
                o["expect"] = MapBuilder.Fingerprint(canvas);
                File.WriteAllText(file, o.ToJsonString());
                Console.WriteLine((ok ? "same      " : "DIFFERENT ") + Path.GetFileName(dir) + " (canvas " + o["expect"] + ")");
            }

            return bad;
        }
    }
}
