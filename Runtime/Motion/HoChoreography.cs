using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>Shared casting keys and one base take per part. Scene objects belong to the player.</summary>
    [CreateAssetMenu(menuName = "HoUnityTools/Motion/编舞", fileName = "Choreography")]
    public sealed class HoChoreography : ScriptableObject
    {
        [Serializable]
        public sealed class Part
        {
            [InspectorName("演员槽")] public string slot;
            [InspectorName("动作")] public HoMotionClip motion;
        }

        [InspectorName("舞步")] public List<Part> parts = new List<Part>();

        public Part Find(string slot) => parts.Find(x => x != null && x.slot == slot);

        public void Validate()
        {
            if (parts == null || parts.Count == 0) throw new InvalidOperationException("编舞中尚未添加演员槽。");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                if (part == null || string.IsNullOrWhiteSpace(part.slot) || part.slot != part.slot.Trim())
                    throw new InvalidOperationException("演员槽需要非空标识，首尾不能有空格。");
                if (!ids.Add(part.slot)) throw new InvalidOperationException($"演员槽 {part.slot} 重复。");
                if (!part.motion) throw new InvalidOperationException($"演员槽 {part.slot} 缺少动作素材。");
                part.motion.Validate();
            }
        }
    }
}
