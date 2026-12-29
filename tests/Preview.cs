using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwitchPack
{
    // Fixed fictional values for documentation. No device enumeration in the screenshot generator.
    sealed class DemoMedium : Medium
    {
        public DemoMedium() : base(@"S:\")
        {
            Capacity = 128L * 1024 * Safe.MiB;
            Space = 54L * 1024 * Safe.MiB;
            Format = "FAT32";
        }

        public override void Check(bool write)
        {
            throw new InvalidOperationException("Demo never touches a drive");
        }
    }

    partial class Shell
    {
        public void Simulated(bool label)
        {
            card = new DemoMedium();
            cards.Add(card);
            inventory = new Inventory
            {
                Apps = 12,
                Configs = 8,
                Overlays = 6,
                Exports = 2,
                Flags = 3
            };
            history = new History();
            package = new Package
            {
                Name = "Example-Community.zip",
                Version = "1.10.2",
                Build = "02a1b3cd",
                Length = 111149056
            };
            plan = new Plan
            {
                Target = card,
                Input = package,
                Needed = 34603008
            };
            int[] counts =
            {
                16,
                5,
                24,
                12,
                0
            };
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < counts[i]; j++)
                {
                    plan.Items.Add(new Item { Mode = (ActionKind)i });
                    package.Files.Add(new PackageFile());
                }

            Paint();
            Guide();
            if (label)
                Status("示例预览 · 21 项变更", "演示数据，不代表实际设备。请先查看明细。");
        }

        public void BlockDemo()
        {
            card.Block = "卷状态异常，仅可预览。不会执行扫描修复。";
            Paint();
            Guide();
            Safe.Need(!Button("Apply").IsEnabled && !Button("Undo").IsEnabled, "read-only UI");
        }

        public void Draw(string file, int width, int height)
        {
            FrameworkElement pane = (FrameworkElement)View.Content;
            pane.Width = width;
            pane.Height = height;
            ((Border)pane).Background = View.Background;
            pane.Measure(new Size(width, height));
            pane.Arrange(new Rect(0, 0, width, height));
            pane.UpdateLayout();
            View.Dispatcher.Invoke(DispatcherPriority.Render, new Action(() =>
            {
            }));
            pane.UpdateLayout();
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(pane);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file)))
                encoder.Save(fs);
            Console.WriteLine(file + "   scroll=" + Get<ScrollViewer>("Viewport").ScrollableHeight + "   enabled=" + Button("Apply").IsEnabled);
        }

        public void Light()
        {
            Toggle();
        }
    }

    static class Preview
    {
        [STAThread]
        static int Main()
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
                var app = new Application();
                var w = new Shell();
                w.Draw("empty.png", 1080, 776);
                w.Simulated(true);
                w.Draw("overview.png", 1080, 776);
                w.Light();
                w.BlockDemo();
                w.Draw("light.png", 1024, 776);
                GC.KeepAlive(app);
                return 0;
            }
            catch (Exception e)
            {
                Console.WriteLine(e.ToString());
                return 1;
            }
        }
    }
}
