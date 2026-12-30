using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace SwitchPack
{
    partial class Shell
    {
        CompanionProfile companion, savedCompanion;
        bool restoringBuddy, companionDamaged;
        int tipNumber;
        string message, messageKind;
        readonly Dictionary<int, Brush> headshots = new Dictionary<int, Brush>();

        void InitCompanion(Func<IAudioOutput> output)
        {
            savedCompanion = CompanionProfile.Load(themeFolder, out companionDamaged);
            companion = savedCompanion.Copy();
            On("MusicRoom", () => Navigate(Section.Companion));
            On("SaveBuddy", SaveBuddy);
            On("RevertBuddy", () => { companion = savedCompanion.Copy(); RestoreBuddy(); CompanionGuide(); });
            On("Dialogues", EditLines);
            On("AvatarPicker", ChoosePortrait);
            On("AnotherLine", () => {
                var line = Label("BuddyLine");
                string previous = line.Text;
                Speak("日常提示", companion.Tip(tipNumber++, DateTime.Now.Hour));
                if (previous != line.Text && !Economy && !Switching) Reveal(line, 8, 0, 0, 190);
            });
            On("SoundHelp", () => Message("陪伴空间", "助手使用本地规则和文字，不是在线聊天服务。设备状态与确认对话框始终以工作台为准。\n\n导入本地 MP3 / WAV 后点击播放。曲目仅在这次使用中保留；移除不会删除原文件。顶栏可暂停，执行写入前音乐自动暂停。频谱只分析所选文件，不录制系统声音。\n\n「保存偏好」只保存助手、头像和声音设置，不会保存歌单、歌曲或路径。"));
            Get<ComboBox>("BuddyFrequency").ItemsSource = new[] { "日常与任务", "仅重点任务", "仅手动查看" };
            Get<ComboBox>("BuddyTone").ItemsSource = new[] { "轻松", "简洁" };
            Get<ComboBox>("AvatarChoice").SelectionChanged += (s, e) =>
            {
                int choice = Get<ComboBox>("AvatarChoice").SelectedIndex;
                if (restoringBuddy || choice < 0) return;
                companion.Avatar = choice;
                DrawBuddy();
            };
            Get<TextBox>("BuddyName").TextChanged += (s, e) =>
            {
                if (restoringBuddy) return;
                companion.Name = Get<TextBox>("BuddyName").Text.Trim();
                Greet();
            };
            Get<ComboBox>("BuddyFrequency").SelectionChanged += (s, e) =>
            {
                if (restoringBuddy) return;
                companion.Frequency = Get<ComboBox>("BuddyFrequency").SelectedIndex;
                Greet();
            };
            Get<ComboBox>("BuddyTone").SelectionChanged += (s, e) =>
            {
                if (restoringBuddy) return;
                companion.Formal = Get<ComboBox>("BuddyTone").SelectedIndex == 1;
                Greet();
            };
            BuddySwitch("BuddyOn", enabled => { companion.Enabled = enabled; Greet(); });
            BuddySwitch("SoundAlerts", enabled => companion.Alerts = enabled);
            InitMusic(output);
            RestoreBuddy();
        }

        void BuddySwitch(string id, Action<bool> apply)
        {
            var toggle = Get<ToggleButton>(id);
            toggle.Click += (s, e) => { if (!Busy && !restoringBuddy) apply(toggle.IsChecked == true); };
        }

        void RestoreBuddy()
        {
            restoringBuddy = true;
            try
            {
                Get<ToggleButton>("BuddyOn").IsChecked = companion.Enabled;
                Get<ToggleButton>("SoundAlerts").IsChecked = companion.Alerts;
                Get<TextBox>("BuddyName").Text = companion.Name;
                Get<ComboBox>("BuddyFrequency").SelectedIndex = companion.Frequency;
                Get<ComboBox>("BuddyTone").SelectedIndex = companion.Formal ? 1 : 0;
                AvatarChoices();
                Get<ToggleButton>("PauseHidden").IsChecked = companion.PauseMinimized;
                Get<ToggleButton>("SpectrumOn").IsChecked = companion.ShowSpectrum;
                Get<ComboBox>("PlayMode").SelectedIndex = deck.Mode = companion.Mode;
                Get<Slider>("Volume").Value = deck.Volume = companion.Volume;
            }
            finally { restoringBuddy = false; }
            Greet();
            PaintCompanion();
            RefreshPlayer();
        }

        void AvatarChoices()
        {
            var choices = new List<string> { "跟随主题" };
            for (int i = 1; i <= 6; ++i) choices.Add(designs[i].Title);
            if (companion.Portrait != null) choices.Add("个人头像");
            var box = Get<ComboBox>("AvatarChoice");
            box.ItemsSource = choices;
            box.SelectedIndex = companion.Avatar;
        }

        void ChoosePortrait()
        {
            var picker = new OpenFileDialog { Title = "本机助手头像 · 居中裁成正方形", Filter = "本机图片|*.png;*.jpg;*.jpeg" };
            modal = true;
            try
            {
                if (picker.ShowDialog(View) != true) return;
                var portrait = CompanionProfile.AvatarFrom(picker.FileName);
                companion.Portrait = portrait;
                companion.Avatar = CompanionProfile.Personal;
                AvatarChoices();
                DrawBuddy();
            }
            catch (Exception) { Status("未能导入头像", "请使用电脑固定盘上不超过 16 MiB 的 PNG 或 JPG 图片。"); }
            finally { modal = false; }
        }

        void EditLines()
        {
            var form = new StackPanel();
            form.Children.Add(Paragraph("可用 {时段} 和 {昵称}，每项最多 60 个字。留空使用默认对白。安全警告不能被替换。"));
            var values = new[] { companion.Greeting, companion.Chatter, companion.Completed };
            var prompts = new[] { "启动问候", "点击「换一句」时", "备份、演练等重点任务完成时" };
            var inputs = new List<TextBox>();
            for (int i = 0; i < prompts.Length; i++)
            {
                var label = Paragraph(prompts[i], true);
                label.Margin = new Thickness(0, 13, 0, 4);
                form.Children.Add(label);
                var box = Field();
                box.MaxLength = 60;
                box.Text = values[i];
                inputs.Add(box);
                form.Children.Add(box);
            }
            if (!Dialog("编辑专属对白", form, "应用预览", 570, 556, label: "DIALOGUE")) return;
            companion.Greeting = inputs[0].Text.Trim();
            companion.Chatter = inputs[1].Text.Trim();
            companion.Completed = inputs[2].Text.Trim();
            Greet();
            CompanionGuide();
        }

        void SaveBuddy()
        {
            if (Busy) return;
            try
            {
                var next = companion.Copy();
                if (next.Avatar != CompanionProfile.Personal) next.Portrait = null;
                next.Save(themeFolder);
                savedCompanion = next;
                companionDamaged = false;
                Status("陪伴偏好已保存", "下次启动沿用助手与声音设置。播放列表和曲目路径不会保存。");
            }
            catch (Exception e) { Status("保存失败，原偏好不变", e is InvalidDataException ? e.Message : "请检查本机应用数据目录的空间与写入权限。"); }
        }

        void CompanionGuide()
        {
            if (companionDamaged) Status("使用默认陪伴设置", "原设置无法读取。可以调整后重新保存，不影响主题设置。");
            else Status("陪伴空间  ·  仅限本机", "调整即时预览，保存后下次沿用。播放列表只保留到关闭程序。");
        }

        void Greet() { Speak("时段问候", companion.Hello(DateTime.Now.Hour)); }

        void Speak(string kind, string line)
        {
            messageKind = kind;
            message = line;
            DrawBuddy();
        }

        void DrawBuddy()
        {
            if (companion == null) return;
            int id = companion.Avatar;
            if (id == 0) id = theme.Style != ThemeProfile.Custom ? theme.Style : 0;
            Brush avatar;
            if (id == CompanionProfile.Personal) avatar = new ImageBrush(companion.Portrait.Source) { Stretch = Stretch.UniformToFill };
            else if (!headshots.TryGetValue(id, out avatar)) headshots[id] = avatar = designs[id].Poster();
            foreach (var key in new[] { "BuddyPortrait", "SidePortrait", "GalleryPortrait" }) Get<Ellipse>(key).Fill = avatar;
            var nickname = companion.Name.Length == 0 ? "助手" : companion.Name;
            Text("BuddyTitle", companion.Enabled ? nickname : "助手已关闭");
            Text("BuddySource", id == CompanionProfile.Personal ? "个人头像" : id == 0 ? "星轨 · 主题配色" : designs[id].Title);
            Text("BuddyContext", companion.Enabled ? messageKind : "助手已暂停");
            Text("BuddyLine", companion.Enabled ? message : "开启角色助手后，可在工作台和工具页查看本地提示。");
            Button("AnotherLine").IsEnabled = companion.Enabled;
            Text("GalleryName", nickname);
            Text("SideName", nickname);
            Text("GalleryLine", message);
            Text("SideLine", message);
            PlaceBuddy();
        }

        void PlaceBuddy()
        {
            if (companion == null) return;
            bool available = companion.Enabled && (companion.Frequency == 0 || (companion.Frequency == 1 && messageKind == "任务提示")) && section != Section.Companion && section != Section.Themes &&
                !Busy && !stale && (card == null || CanWrite || (card.IsCopy && inventory != null && history != null && history.Pending == null));
            double width = Get<Grid>("Gallery").Width;
            bool cover = section == Section.Maintenance;
            bool bubble = available && !cover && width >= 210;
            bool footer = !Busy && section != Section.Home && section != Section.Themes && section != Section.Companion;
            bool side = available && !bubble && footer && Get<Grid>("Stage").ActualWidth > 1060;
            Get<Border>("GalleryBuddy").Visibility = bubble ? Visibility.Visible : Visibility.Collapsed;
            Get<Border>("ArtCaption").Visibility = !bubble && !cover && width > 156 ? Visibility.Visible : Visibility.Collapsed;
            Get<Border>("SideBuddy").Visibility = side ? Visibility.Visible : Visibility.Collapsed;
            Label("LocalLabel").Visibility = footer && !side ? Visibility.Visible : Visibility.Collapsed;
        }

        // This never edits Status/Hint, suppresses a confirmation, or writes a task's path into the dialogue.
        void AfterTask(Operation op, bool success, bool cancelled)
        {
            if (op == Operation.Write || op == Operation.Undo || op == Operation.Pause) return;
            var line = companion.Reaction(op, success, cancelled, DateTime.Now.Hour);
            if (line != null) Speak("任务提示", line);
            if (companion.Alerts && !cancelled && (op == Operation.Backup || op == Operation.Verify || op == Operation.Audit || op == Operation.Export))
            {
                try { (success ? System.Media.SystemSounds.Asterisk : System.Media.SystemSounds.Exclamation).Play(); }
                catch (Exception) { /* The OS may have no sound scheme or endpoint. */ }
            }
        }

        void PaintCompanion()
        {
            if (companion == null) return;
            bool open = section == Section.Companion;
            var viewport = Get<ScrollViewer>("CompanionViewport");
            viewport.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            viewport.IsEnabled = !Busy;
            Get<StackPanel>("CompanionActions").Visibility = open && !Busy ? Visibility.Visible : Visibility.Collapsed;
            Button("MusicRoom").IsEnabled = Button("MiniPlay").IsEnabled = !Busy;
            if (writing) deck.Pause();
            DrawBuddy();
            UpdateAnalysis();
        }
    }
}
