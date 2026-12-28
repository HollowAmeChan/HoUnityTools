using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>Reusable motion and casting keys. Scene objects belong to the player.</summary>
    [CreateAssetMenu(menuName = "HoUnityTools/Motion/编舞", fileName = "Choreography")]
    public sealed class HoChoreography : ScriptableObject
    {
        [Serializable]
        public sealed class Part
        {
            [InspectorName("演员槽")] public string slot;
            [InspectorName("动作")] public HoMotionClip motion;
            [HideInInspector] public List<HoMotionCut> sequence = new List<HoMotionCut>();
            [HideInInspector] public List<HoMotionLayer> layers = new List<HoMotionLayer>();

            public HoMotionClip BaseMotion => sequence.Count == 0 ? motion : sequence[0]?.motion;
            public double Duration
            {
                get
                {
                    double length = sequence.Count == 0 ? motion.Duration : sequence[sequence.Count - 1].End;
                    // Auditioning a layer must not move the loop point or change the external clock.
                    foreach (var layer in layers)
                        length = Math.Max(length, layer.strips[layer.strips.Count - 1].End);
                    return length;
                }
            }

            /// <summary>The first cut replaces the single-take shortcut for this part.</summary>
            public HoMotionCut Cut(HoMotionClip take, double at, double from = 0, double to = -1,
                double speed = 1, bool matchXZ = false)
            {
                var cut = new HoMotionCut { motion = take, start = at, from = from, to = to, speed = speed };
                if (matchXZ)
                {
                    var previous = sequence.Count == 0 ? null : sequence[sequence.Count - 1];
                    if (!take || !take.HasPath || !previous?.motion || !previous.motion.HasPath)
                        throw new InvalidOperationException("对齐接点需要前后两段都已采集走位。");
                    cut.offsetXZ = previous.Position(previous.TimeAt(at)) - take.PositionAt(from);
                }
                sequence.Add(cut);
                return cut;
            }

            public HoMotionLayer Layer(string name, HoMotionMask mask = HoMotionMask.None,
                HoMotionBlend blend = HoMotionBlend.Override)
            {
                var layer = new HoMotionLayer { name = name, mask = mask, blend = blend };
                layers.Add(layer);
                return layer;
            }

            internal void Validate()
            {
                if (sequence == null || layers == null || !BaseMotion)
                    throw new InvalidOperationException($"演员槽 {slot} 缺少动作素材或片段列表。");
                if (sequence.Count == 0) motion.Validate();
                var source = BaseMotion;
                if (source.vmd && (sequence.Count != 0 || layers.Count != 0))
                    throw new InvalidOperationException($"{slot} 的 VMD 可独立预览，编排请先使用原生动画片段。");
                if (sequence.Count != 0)
                {
                    if (!source.clip) throw new InvalidOperationException($"{slot} 的主轨需使用原生动画。");
                    HoMotionSection.Validate(sequence, source.clip.humanMotion, slot);
                    foreach (var cut in sequence)
                    {
                        cut.motion.Validate();
                        if (cut.motion.HasPath != source.HasPath || !float.IsFinite(cut.offsetXZ.x) ||
                            !float.IsFinite(cut.offsetXZ.y) || (!source.HasPath && cut.offsetXZ != Vector2.zero))
                            throw new InvalidOperationException($"{slot} 的主轨需统一使用原生位移或采集走位。偏移只适用于已采集的走位。");
                    }
                }
                foreach (var layer in layers)
                {
                    if (layer == null) throw new InvalidOperationException($"{slot} 有空轨道。");
                    layer.Validate(source.clip.humanMotion, $"{slot} / {layer.name}");
                }
            }
        }

        [InspectorName("舞步")] public List<Part> parts = new List<Part>();

        public Part Find(string slot) => parts.Find(x => x != null && x.slot == slot);

        public Part Add(string slot, HoMotionClip motion = null)
        {
            var part = new Part { slot = slot, motion = motion };
            parts.Add(part);
            return part;
        }

        public void Validate()
        {
            if (parts == null || parts.Count == 0) throw new InvalidOperationException("编舞中尚未添加演员槽。");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                if (part == null || string.IsNullOrWhiteSpace(part.slot) || part.slot != part.slot.Trim())
                    throw new InvalidOperationException("演员槽需要非空标识，首尾不能有空格。");
                if (!ids.Add(part.slot)) throw new InvalidOperationException($"演员槽 {part.slot} 重复。");
                part.Validate();
            }
        }
    }
}
