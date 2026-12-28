using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hollow.HoUnityTools.Choreography
{
    /// <summary>Binary search makes a seek use the same two clips as a linear pass.</summary>
    internal sealed class HoMotionSchedule
    {
        readonly struct Span
        {
            public readonly double Start, End, From, Speed, Last;
            public Span(HoMotionSection s)
            {
                Start = s.start;
                End = s.End;
                From = s.from;
                Speed = s.speed;
                Last = s.TimeAt(End);
            }
            public double Time(double t) => Math.Min(Last, From + Math.Max(0, t - Start) * Speed);
        }

        internal readonly struct Mix
        {
            public readonly int First, Second;
            public readonly double Time, Next;
            public readonly float Blend;
            public Mix(int first, double time, int second = -1, double next = 0, float blend = 0)
            {
                First = first;
                Time = time;
                Second = second;
                Next = next;
                Blend = blend;
            }
        }

        readonly Span[] spans;

        public HoMotionSchedule(IReadOnlyList<HoMotionSection> sections)
        {
            spans = new Span[sections.Count];
            for (int i = 0; i < spans.Length; ++i) spans[i] = new Span(sections[i]);
        }

        public Mix At(double t, bool hold)
        {
            // Resolve exact joins consistently, without offsetting the actual sample.
            double boundary = t + HoMotionSection.TimeTolerance;
            int lo = 0, hi = spans.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (spans[mid].Start <= boundary) lo = mid + 1;
                else hi = mid;
            }
            int index = Math.Max(0, lo - 1);
            var current = spans[index];
            if (!hold && (boundary < current.Start || boundary >= current.End)) return new Mix(-1, 0);
            if (index == 0 || boundary >= spans[index - 1].End) return new Mix(index, current.Time(t));
            var prev = spans[index - 1];
            float u = (float)((t - current.Start) / (prev.End - current.Start));
            return new Mix(index - 1, prev.Time(t), index, current.Time(t), Mathf.SmoothStep(0, 1, u));
        }
    }
}
