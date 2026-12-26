using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hollow.HoUnityTools.FaceTracking;

namespace HoFace.Studio
{
    // Use the same channel registry as the runtime. Both presets expose all 52
    // targets so changing to Fixed also clears weights sent by an earlier frame.
    internal static class ArkitPresets
    {
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { WriteIndented = true };

        private static bool Muted(string name) => name is
            "eyeSquintLeft" or "eyeSquintRight" or "noseSneerLeft" or "noseSneerRight";

        internal static (string value, string ir) Create(bool fixedInputs)
        {
            string[] keys = HoFaceTrackingChannels.Names;
            string displayName = fixedInputs ? "ARKit 52 · Fixed" : "ARKit 52 · 直出";
            var flat = new { keys = Array.Empty<object>() };
            var value = new
            {
                format = "ho-face-value", version = 1, displayName,
                notes = fixedInputs ? "双侧 eyeSquint 与 noseSneer 的输入为常数 0。其余 48 路直通。"
                                    : "52 路 ARKit 直通，不校正眨眼幅度。",
                inputs = keys.Select(name => new
                {
                    parameter = name,
                    expression = fixedInputs && Muted(name) ? "0" : char.ToUpperInvariant(name[0]) + name.Substring(1),
                    defaultValue = 0, curve = flat, modifiers = Array.Empty<object>()
                }),
                outputs = keys.Select(name => new
                {
                    parameter = name, expression = name, defaultValue = 0, curve = flat, modifiers = Array.Empty<object>()
                })
            };
            var nodes = keys.Select(name => (object)new
            {
                id = "pose." + name, name, type = "pose", weights = new[] { new { target = name, value = 1 } }
            }).Append(new
            {
                id = "root", name = displayName, type = "direct", normalize = false,
                children = keys.Select(name => new { node = "pose." + name, weight = 1, weightParameter = name })
            });
            var ir = new
            {
                format = "ho-face-ir", version = 2, id = fixedInputs ? "arkit-52-fixed" : "arkit-52-direct",
                displayName, root = "root", nodes,
                parameters = keys.Select(name => new { name, defaultValue = 0, min = 0, max = 1 }),
                targets = keys.Select(name => new { id = name, min = 0, max = 1 })
            };
            return (JsonSerializer.Serialize(value, Json), JsonSerializer.Serialize(ir, Json));
        }

        // Give the normal file editor an editable pair. Reuse an untouched pair,
        // but never reset a document the user has changed or moved in part.
        internal static (string value, string ir) Materialize(string root, bool fixedInputs)
        {
            var template = Create(fixedInputs);
            string label = fixedInputs ? "ARKit 52 Fixed" : "ARKit 52 Direct";
            Directory.CreateDirectory(root);
            for (int n = 1; ; n++)
            {
                string stem = n == 1 ? label : $"{label} ({n})";
                string destination = Path.Combine(root, stem);
                string value = stem + ".hoface.value.json", ir = stem + ".hoface.ir.json";
                var paths = (value: Path.Combine(destination, value), ir: Path.Combine(destination, ir));
                if (Directory.Exists(destination))
                {
                    if (Matches(paths.value, template.value) && Matches(paths.ir, template.ir)) return paths;
                    continue;
                }
                if (File.Exists(destination)) continue;
                // Publish both files together. A second window may pick the same
                // number while this one is preparing its pair.
                string stage = Path.Combine(root, ".new-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
                try
                {
                    File.WriteAllText(Path.Combine(stage, value), template.value);
                    File.WriteAllText(Path.Combine(stage, ir), template.ir);
                    try { Directory.Move(stage, destination); }
                    catch (IOException) when (Directory.Exists(destination)) { continue; }
                    return paths;
                }
                finally
                {
                    if (Directory.Exists(stage))
                    {
                        File.Delete(Path.Combine(stage, value));
                        File.Delete(Path.Combine(stage, ir));
                        Directory.Delete(stage);
                    }
                }
            }
        }

        private static bool Matches(string path, string text) =>
            File.Exists(path) && new FileInfo(path).Length == Encoding.UTF8.GetByteCount(text) &&
            string.Equals(File.ReadAllText(path), text, StringComparison.Ordinal);
    }
}
