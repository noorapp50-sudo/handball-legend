using System.Collections.Generic;
using UnityEngine;

namespace Handball.Unity
{
    /// <summary>
    /// Drives a loaded humanoid rig by name. The Rocketbox skeletons are 3ds Max Biped (Bip01 ...),
    /// which Unity's Humanoid mapper does not recognise, so poses are expressed as rotations about
    /// player-space axes and converted into each bone's own space using the rest pose captured at load.
    /// That keeps the animation code readable (pitch / twist / roll) no matter how a bone is oriented.
    /// </summary>
    public sealed class BoneRig
    {
        private readonly Dictionary<string, Transform> _bones = new Dictionary<string, Transform>();
        private readonly Dictionary<string, Quaternion> _restLocal = new Dictionary<string, Quaternion>();
        private readonly Dictionary<string, Quaternion> _restWorld = new Dictionary<string, Quaternion>();
        private readonly Dictionary<string, Quaternion> _invRestWorld = new Dictionary<string, Quaternion>();

        public Transform Root { get; private set; }
        public int BoneCount => _bones.Count;

        public BoneRig(Transform root)
        {
            Root = root;
            var all = root.GetComponentsInChildren<Transform>(true);
            foreach (var t in all)
                if (!_bones.ContainsKey(t.name)) _bones[t.name] = t;
            foreach (var kv in _bones)
            {
                _restLocal[kv.Key] = kv.Value.localRotation;
                _restWorld[kv.Key] = kv.Value.rotation;
                _invRestWorld[kv.Key] = Quaternion.Inverse(kv.Value.rotation);
            }
        }

        public bool Has(string bone) => _bones.ContainsKey(bone);

        public Transform Bone(string bone)
        {
            _bones.TryGetValue(bone, out Transform t);
            return t;
        }

        /// <summary>
        /// Rotate a bone by pitch (x), twist (y) and roll (z) degrees measured in player space, on top
        /// of its rest pose. Called every frame, so it must stay allocation free.
        /// </summary>
        public void Pose(string bone, float pitch, float twist, float roll)
        {
            if (!_bones.TryGetValue(bone, out Transform t)) return;
            Quaternion delta = Quaternion.Euler(pitch, twist, roll);
            t.localRotation = _restLocal[bone] * (_invRestWorld[bone] * delta * _restWorld[bone]);
        }

        /// <summary>Reset every bone to its rest pose (used when a view is recycled).</summary>
        public void Rest()
        {
            foreach (var kv in _bones)
                kv.Value.localRotation = _restLocal[kv.Key];
        }
    }

    /// <summary>The bone names a Biped skeleton exposes, in one place.</summary>
    public static class Biped
    {
        public const string Hips = "Bip01 Pelvis";
        public const string Spine = "Bip01 Spine";
        public const string Chest = "Bip01 Spine2";
        public const string Neck = "Bip01 Neck";
        public const string Head = "Bip01 Head";
        public const string UpperArmL = "Bip01 L UpperArm";
        public const string UpperArmR = "Bip01 R UpperArm";
        public const string ForearmL = "Bip01 L Forearm";
        public const string ForearmR = "Bip01 R Forearm";
        public const string HandL = "Bip01 L Hand";
        public const string HandR = "Bip01 R Hand";
        public const string ThighL = "Bip01 L Thigh";
        public const string ThighR = "Bip01 R Thigh";
        public const string CalfL = "Bip01 L Calf";
        public const string CalfR = "Bip01 R Calf";
        public const string FootL = "Bip01 L Foot";
        public const string FootR = "Bip01 R Foot";
    }
}
