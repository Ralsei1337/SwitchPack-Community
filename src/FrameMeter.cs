using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace SwitchPack
{
    partial class Shell
    {
        // WPF has no 'force hardware' switch. Default allows the compositor to choose
        // acceleration per surface, subject to the driver, system policy and session.
        int RenderTier
        {
            get
            {
                var source = PresentationSource.FromVisual(View) as HwndSource;
                if (RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly ||
                    (source != null && source.CompositionTarget != null && source.CompositionTarget.RenderMode == RenderMode.SoftwareOnly)) return 0;
                return RenderCapability.Tier >> 16;
            }
        }
        string TierText { get { return "WPF T" + RenderTier + (RenderTier == 0 ? " · 软件路径" : " · 硬件可用"); } }

        readonly double[] intervals = new double[600];
        int intervalCount;
        long previousFrame, reportAt;
        TimeSpan lastRendering;
        bool measuring;
        void ToggleMeter()
        {
            if (measuring) { StopMeter(); return; }
            if (!motionSurface || Busy || Switching) return;
            intervalCount = 0;
            measuring = true;
            previousFrame = reportAt = 0;
            lastRendering = TimeSpan.MinValue;
            Label("FrameInfo").Text = TierText + "    /    采样中    F8 关闭";
            Get<Border>("FrameMeter").Visibility = Visibility.Visible;
            CompositionTarget.Rendering += MeasureFrame;
        }
        void StopMeter()
        {
            if (!measuring) return;
            CompositionTarget.Rendering -= MeasureFrame;
            measuring = false;
            Get<Border>("FrameMeter").Visibility = Visibility.Collapsed;
        }
        void MeasureFrame(object sender, EventArgs e)
        {
            // Intervals between distinct dispatcher render callbacks, not GPU present times.
            var rendering = ((RenderingEventArgs)e).RenderingTime;
            if (rendering == lastRendering) return;
            lastRendering = rendering;
            long now = Stopwatch.GetTimestamp();
            if (previousFrame == 0) { previousFrame = reportAt = now; return; }
            double ms = (now - previousFrame) * 1000.0 / Stopwatch.Frequency;
            previousFrame = now;
            intervals[intervalCount++] = ms;
            if (now - reportAt < Stopwatch.Frequency && intervalCount < intervals.Length) return;
            double hz = intervalCount * (double)Stopwatch.Frequency / Math.Max(1, now - reportAt);
            Array.Sort(intervals, 0, intervalCount);
            double p95 = intervals[(int)Math.Ceiling(intervalCount * .95) - 1];
            Label("FrameInfo").Text = String.Format("{0}   /   UI {1:0} Hz   /   P95 {2:0.0} ms    F8", TierText, hz, p95);
            intervalCount = 0;
            reportAt = now;
        }
    }
}
