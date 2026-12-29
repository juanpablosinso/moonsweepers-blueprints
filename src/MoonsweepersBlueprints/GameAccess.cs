using System;
using Il2CppInterop.Runtime;
using MoonCleaners;
using UnityEngine;

namespace MoonsweepersBlueprints
{
    // Thin layer over the game classes, so the rest of the mod does not depend on how they are found.
    internal class GameAccess
    {
        public MoonWorld World { get; private set; }
        public MoonDepotConstruction Construction { get; private set; }
        public MoonDepotBuilder Builder { get; private set; }
        public MoonWalker Walker { get; private set; }

        private float nextLookup;

        public bool Ready => World != null && Construction != null && Walker != null;

        public void Refresh()
        {
            if (Time.unscaledTime < nextLookup && Ready && World.WasCollected == false)
                return;
            nextLookup = Time.unscaledTime + 2f;

            World = FindFirst<MoonWorld>();
            Construction = FindFirst<MoonDepotConstruction>();
            var camera = Camera.main;
            Builder = camera != null ? MoonDepotBuilder.ForCamera(camera) : null;
            if (Builder == null)
                Builder = FindFirst<MoonDepotBuilder>();
            Walker = Builder != null ? Builder.walker : null;
            if (Walker == null)
                Walker = FindFirst<MoonWalker>();
        }

        private static T FindFirst<T>() where T : UnityEngine.Object
        {
            var found = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<T>(), FindObjectsInactive.Exclude);
            if (found == null || found.Length == 0)
                return null;
            return found[0].TryCast<T>();
        }

        public Camera ViewCamera()
        {
            var camera = Camera.main;
            if (camera == null && Walker != null)
                camera = Walker.viewCamera;
            return camera;
        }

        public bool Aim(float reach, out RaycastHit hit)
        {
            hit = default;
            var camera = ViewCamera();
            if (camera == null)
                return false;
            var ray = new Ray(camera.transform.position, camera.transform.forward);
            if (Builder != null)
            {
                try
                {
                    if (Builder.AimAt(ray, reach, out hit))
                        return true;
                }
                catch (Exception)
                {
                    // Fall back to a plain raycast below.
                }
            }
            return Physics.Raycast(ray, out hit, reach);
        }

        public int StructureAt(Collider collider)
        {
            if (collider == null || Construction == null)
                return int.MinValue;
            return Construction.StructureAt(collider);
        }

        public MoonDepotSnapshot Structure(int id)
        {
            MoonDepotSnapshot record = null;
            return World.TryGetStructure(id, out record) ? record : null;
        }

        public void Pose(MoonDepotSnapshot record, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            World.StructurePose(record, out position, out rotation);
        }

        public bool IsPlatform(int id) => World.IsFoundation(id);

        public MoonDepotBuildDefinition Definition(int kind) => World.BuildDefinition(kind);

        public double StructurePrice(int kind)
        {
            var definition = Definition(kind);
            return definition == null ? 0 : Il2CppSystem.Decimal.ToDouble(World.StructurePrice(definition));
        }

        public double BeltPrice(MoonConveyorSnapshot belt) => Il2CppSystem.Decimal.ToDouble(World.ConveyorPrice(belt));

        // Returns -1 if the wallet cannot be read; the game still checks money when building.
        public double Wallet()
        {
            try
            {
                if (string.IsNullOrEmpty(MoonWorld.LocalPlayer))
                    return -1;
                return Il2CppSystem.Decimal.ToDouble(World.WalletDollars(MoonWorld.LocalPlayer));
            }
            catch (Exception error)
            {
                Plugin.Logger.LogWarning("Could not read wallet: " + error.Message);
                return -1;
            }
        }

        // Half size of a piece on its local x/z plane, used for footprint tests.
        public Vector2 HalfFootprint(int kind)
        {
            var definition = Definition(kind);
            if (definition == null)
                return new Vector2(1f, 1f);
            var half = definition.halfFootprint;
            var module = definition.module;
            if (module != null)
            {
                half.x = Mathf.Max(half.x, module.boundsSize.x * 0.5f);
                half.y = Mathf.Max(half.y, module.boundsSize.z * 0.5f);
            }
            if (half.x < 0.1f) half.x = 1f;
            if (half.y < 0.1f) half.y = 1f;
            return half;
        }

        public bool InsideFootprint(int kind, Vector3 position, Quaternion rotation, Vector3 point, float margin)
        {
            var local = Quaternion.Inverse(rotation) * (point - position);
            var half = HalfFootprint(kind);
            return Mathf.Abs(local.x) <= half.x + margin && Mathf.Abs(local.z) <= half.y + margin;
        }

        public string DisplayName(int kind)
        {
            var definition = Definition(kind);
            if (definition == null)
                return "kind " + kind;
            return string.IsNullOrEmpty(definition.displayName) ? definition.name : definition.displayName;
        }
    }
}
