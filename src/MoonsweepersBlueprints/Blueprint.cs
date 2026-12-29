using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UnityEngine;

namespace MoonsweepersBlueprints
{
    // Positions and rotations of pieces are stored relative to the anchor platform.
    // Belt ends are stored relative to the piece they attach to, so they follow that piece if it snaps slightly differently.
    public class Blueprint
    {
        public int FormatVersion { get; set; } = 1;
        public string Name { get; set; }
        public string Created { get; set; }
        public int AnchorIndex { get; set; }
        public List<BlueprintPiece> Pieces { get; set; } = new List<BlueprintPiece>();
        public List<BlueprintBelt> Belts { get; set; } = new List<BlueprintBelt>();
        public double CapturedPrice { get; set; }
        public List<KindCalibration> Calibrations { get; set; } = new List<KindCalibration>();

        public int PlatformCount => Pieces.Count(piece => piece.IsPlatform);

        public KindCalibration CalibrationFor(int kind) => Calibrations?.FirstOrDefault(calibration => calibration.Kind == kind);
    }

    public class BlueprintPiece
    {
        public int OriginalId { get; set; }
        public int Kind { get; set; }
        public string DisplayName { get; set; }
        public bool IsPlatform { get; set; }
        public int Style { get; set; }
        // Index of the supporting piece in this blueprint, -1 if it stands outside the blueprint (ground).
        public int SupportIndex { get; set; } = -1;
        // Raw support value of the original, used as "no support" value for pieces on the ground.
        public int OriginalSupport { get; set; }
        public int Depth { get; set; }
        public float[] Position { get; set; }
        public float[] Rotation { get; set; }
        public double Price { get; set; }
    }

    public class BlueprintBelt
    {
        // Only used while capturing, not saved.
        [System.Text.Json.Serialization.JsonIgnore] public Vector3 WorldStart { get; set; }
        [System.Text.Json.Serialization.JsonIgnore] public Vector3 WorldEnd { get; set; }

        public int OriginalId { get; set; }
        public int Kind { get; set; }
        public int Mark { get; set; }
        public BeltEnd Start { get; set; }
        public BeltEnd End { get; set; }
        // Intermediate points, relative to the anchor platform.
        public List<float[]> Via { get; set; } = new List<float[]>();
        public List<float[]> ViaDirections { get; set; } = new List<float[]>();
        public double Price { get; set; }
    }

    // Difference between the pose the game plans for a kind and the pose it stores after building.
    // Measured at capture time on the original pieces.
    public class KindCalibration
    {
        public int Kind { get; set; }
        public float[] Offset { get; set; }
        public float[] RotationOffset { get; set; }
        public float SearchDistance { get; set; }
        public float SearchAngle { get; set; }

        public void ToPlan(Vector3 position, Quaternion rotation, out Vector3 planPosition, out Quaternion planRotation)
        {
            planRotation = rotation * Quaternion.Inverse(VectorData.ReadRotation(RotationOffset));
            planPosition = position - planRotation * VectorData.ReadVector(Offset);
        }

        public void ToPose(Vector3 planPosition, Quaternion planRotation, out Vector3 position, out Quaternion rotation)
        {
            position = planPosition + planRotation * VectorData.ReadVector(Offset);
            rotation = planRotation * VectorData.ReadRotation(RotationOffset);
        }
    }

    public class BeltEnd
    {
        public int PieceIndex { get; set; }
        public bool AtMachine { get; set; }
        // Index of another belt in this blueprint that this end joins, -1 if none.
        public int JoinedBeltIndex { get; set; } = -1;
        public float[] LocalPosition { get; set; }
        public float[] LocalDirection { get; set; }
    }

    internal static class VectorData
    {
        public static float[] Write(Vector3 value) => new[] { value.x, value.y, value.z };
        public static float[] Write(Quaternion value) => new[] { value.x, value.y, value.z, value.w };
        public static Vector3 ReadVector(float[] data) => new Vector3(data[0], data[1], data[2]);
        public static Quaternion ReadRotation(float[] data) => new Quaternion(data[0], data[1], data[2], data[3]);
    }

    internal static class BlueprintStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };

        // An existing blueprint with the same name is never overwritten: the name gets a number instead.
        // ownPath is the file of this blueprint itself, which may be replaced.
        public static string Save(Blueprint blueprint, string ownPath = null)
        {
            var baseName = blueprint.Name;
            var path = PathFor(baseName);
            for (var number = 2; File.Exists(path) && !SamePath(path, ownPath); number++)
            {
                blueprint.Name = $"{baseName} {number}";
                path = PathFor(blueprint.Name);
            }
            File.WriteAllText(path, JsonSerializer.Serialize(blueprint, JsonOptions));
            return path;
        }

        public static string Rename(string path, Blueprint blueprint, string newName)
        {
            blueprint.Name = newName;
            var newPath = Save(blueprint, path);
            if (!SamePath(newPath, path))
                File.Delete(path);
            return newPath;
        }

        private static string PathFor(string name) => Path.Combine(Plugin.BlueprintFolder, MakeSafeFileName(name) + ".json");

        private static bool SamePath(string first, string second) =>
            second != null && string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);

        public static void Delete(string path) => File.Delete(path);

        public static List<string> ListFiles()
        {
            return Directory.GetFiles(Plugin.BlueprintFolder, "*.json")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ToList();
        }

        public static Blueprint Load(string path)
        {
            var blueprint = JsonSerializer.Deserialize<Blueprint>(File.ReadAllText(path), JsonOptions);
            if (blueprint != null && string.IsNullOrEmpty(blueprint.Name))
                blueprint.Name = Path.GetFileNameWithoutExtension(path);
            return blueprint;
        }

        private static string MakeSafeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string(name.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? "blueprint_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") : cleaned;
        }
    }
}
